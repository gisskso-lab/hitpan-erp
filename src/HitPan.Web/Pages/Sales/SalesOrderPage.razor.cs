using Microsoft.JSInterop;
using System.Security.Claims;
using HitPan.Web.Components.Common;
using HitPan.Web.Components.Sales; // ShowAsync<SalesOrderList> 등 코드비하인드에서 컴포넌트 타입을 인식한다(_Imports.razor 는 .cs 에 적용되지 않음).
using HitPan.Web.Models;
using Microsoft.AspNetCore.Components.Authorization;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor; // Severity, DialogOptions, MaxWidth (스낵바·다이얼로그 API)

// SalesOrderPage.razor 의 @namespace 와 동일해야 한다(Sales.razor 의 클래스 Sales 와 네임스페이스 충돌 방지).
namespace HitPan.Web.Pages.SalesOrderUi;


/// <summary>
/// 수주서 메인 페이지를 제공한다.
/// 거래명세서 페이지 구조를 계승하여 브레드크럼/입력영역/그리드/푸터를 조합한다.
/// </summary>
public partial class SalesOrderPage : ComponentBase
{
    // 20261230 결함 97 — 권한 읽기에 쓴다.
    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private ILogger<AccountLinkApi> LinkLog { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthState { get; set; } = default!;

    // 「수주서」 칸 — 저장 = 등록(새 수주) · 수정, 삭제 = 삭제, 목록 = 조회(결함 97)
    private MenuAccessModel _order = new();

    // 판매전환 — 새 거래명세서를 만드는 일이라 「거래명세서」 등록이다(결함 97)
    private bool _canConvertToDelivery;

    // 거래처 캐시
    private List<PartnerListRow>? _partnerCache;

    // 품목 캐시
    private List<ItemListModel>? _itemCache;

    // 화면에서 편집 중인 수주 초안 데이터
    private DeliveryDraftModel? _draft;

    // 하단 합계 요약 정보
    private DeliverySummaryModel _summary = new();

    // 그리드에서 현재 선택된 라인
    private DeliveryLineModel? _selectedLine;

    // 미저장 변경 여부 (탭 dirty 및 이동 경고에 사용)
    private bool _hasUnsavedChanges;

    // 워크플로 브레드크럼 표시 모델
    private IReadOnlyList<DeliveryWorkflowStepModel> _workflowSteps = Array.Empty<DeliveryWorkflowStepModel>();

    // 화면 상태값 (Draft/Confirmed) — Razor의 Status="@_status"에서 사용
    private string _status = "Draft";

    // 신규 문서 여부다.
    private bool _isNew = true;

    // 마지막에 고른 전표만 연다. 여는 동안과 쓰는 동안에는 다른 쓰는 일을 받지 않는다.
    private readonly HitPan.Web.Helpers.VoucherDoor _door = new();

    // 저장의 답을 기다리는 중이다.
    private bool _isSaving;
    private int _edits;   // 저장하는 사이에 고쳤는지 센다

    [Inject] private SettingsService SettingsSvc { get; set; } = default!;

    /// <summary>
    /// 페이지 초기 진입 시 수주 초안을 만든다.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        await SettingsSvc.LoadVatRoundingAsync();   // 화면의 세금 셈을 회사 설정에 맞춘다(20261230 D9 2번)
        var access = await new AccountLinkApi(Http, LinkLog).GetMenuAccessAsync(AuthState, "SALES_ORDER", "DELIVERY");
        (_order, _canConvertToDelivery) = (access[0], access[1].Actions.Create);
        if (!_order.CanOpen) return;
        _itemCache = await ItemsApi.GetListAsync() ?? new();
        _draft = new DeliveryDraftModel
        {
            Id = Guid.NewGuid().ToString(),
            DocumentType = "수주",
            SalesDate = DateTime.Today,
            ManagerName = "담당자",
            Lines = new List<DeliveryLineModel>
            {
                // 첫 라인은 플레이스홀더로 시작하여 UX를 통일한다.
                new() { No = 1, IsPlaceholder = true }
            }
        };

        RefreshWorkflow();
        RecalculateSummary();
    }

    /// <summary>
    /// 내부 라우팅 이동 전 미저장 데이터 확인 다이얼로그를 띄운다.
    /// </summary>
    /// <param name="context">라우팅 이동 컨텍스트</param>
    private async Task OnBeforeInternalNavigationAsync(LocationChangingContext context)
    {
        // 저장되지 않은 내용이 없으면 바로 이동 허용
        if (!_hasUnsavedChanges)
        {
            return;
        }

        var leave = await DialogService.ShowMessageBoxAsync(
            "확인",
            "저장하지 않은 수주 내용이 있습니다. 이동하시겠습니까?",
            yesText: "이동",
            noText: "취소");

        // 사용자가 취소를 선택하면 이동을 막는다.
        if (leave != true)
        {
            context.PreventNavigation();
        }
    }

    /// <summary>
    /// 주문일자가 변경될 때 초안 값을 갱신한다.
    /// </summary>
    /// <param name="value">사용자가 선택한 주문일</param>
    private async Task OnOrderDateChangedAsync(DateTime? value)
    {
        // 날짜 칸은 전표를 열어 값이 바뀌기만 해도 이 함수를 부른다. 같은 값이면 사람이 고친 것이 아니다.
        if (_draft is null || value == _draft.SalesDate)
        {
            return;
        }

        _draft.SalesDate = value ?? DateTime.Today;
        MarkDirty();
        RefreshWorkflow();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 거래처 자동완성 검색을 수행한다.
    /// </summary>
    private async Task<IEnumerable<string>> SearchPartnerAsync(string value, CancellationToken ct)
    {
        _partnerCache ??= await PartnersApi.GetListAsync() ?? new();
        if (string.IsNullOrWhiteSpace(value)) return _partnerCache.Select(p => p.PartnerName).Distinct();
        return _partnerCache.Where(p => p.PartnerName.Contains(value, StringComparison.OrdinalIgnoreCase)).Select(p => p.PartnerName).Distinct();
    }

    /// <summary>
    /// 거래처명이 변경될 때 탭 부제목과 초안을 갱신한다.
    /// </summary>
    /// <param name="value">거래처명</param>
    private async Task OnSalesCompanyChangedAsync(string value)
    {
        if (_draft is null)
        {
            return;
        }

        _draft.SalesCompany = value;

        // 거래처명으로 PartnerId 매핑
        _partnerCache ??= await PartnersApi.GetListAsync() ?? new();
        var matched = _partnerCache.FirstOrDefault(p => p.PartnerName == value);
        if (matched is not null)
        {
            _draft.PartnerId = matched.PartnerId;
        }

        MarkDirty();

        // 활성 탭이 있으면 거래처명으로 부제목을 동기화한다.
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.UpdateSubTitle(tabId, value);
        }

        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 메모 변경을 반영한다.
    /// </summary>
    /// <param name="value">메모 문자열</param>
    private async Task OnMemoChangedAsync(string value)
    {
        if (_draft is null)
        {
            return;
        }

        _draft.Memo = value;
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 그리드 변경 이벤트를 받아 합계와 더티 상태를 갱신한다.
    /// </summary>
    private async Task OnGridChangedAsync()
    {
        RecalculateSummary();
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 그리드 선택 라인 변경을 반영한다.
    /// </summary>
    /// <param name="line">선택된 라인</param>
    private Task OnSelectedLineChangedAsync(DeliveryLineModel? line)
    {
        _selectedLine = line;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 현재 문서를 복사해서 새 문서를 만든다.
    /// </summary>
    private async Task CopyAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null) return;
        _draft.ResetForCopy();
        _draft.SalesDate = DateTime.Today;
        _isNew = true;
        _hasUnsavedChanges = true;
        _status = "Draft";
        RefreshWorkflow();
        Snackbar.Add("문서가 복사되었습니다. 수정 후 저장해주세요.", Severity.Success);
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 툴바 "추가" 동작으로 새 빈 라인을 추가한다.
    /// </summary>
    private async Task AddNewAsync()
    {
        if (_draft is null)
        {
            return;
        }

        // 플레이스홀더는 실제 입력 시작 시 제거한다.
        _draft.Lines.RemoveAll(x => x.IsPlaceholder);
        var next = _draft.Lines.Count + 1;
        _draft.Lines.Add(new DeliveryLineModel { No = next, RowNo = next });
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 수주서를 저장 처리한다.
    /// </summary>
    private async Task SaveAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null || _isSaving)
        {
            return;
        }

        _draft.DocumentType = "수주";

        var sent = _edits;
        _isSaving = true;   // 답이 오기 전에 다시 누르면 같은 수주서가 두 장 된다
        try
        {
            if (_isNew)
            {
                // 봉합 (2026-06-22, 10차 P0-1): 종전 DeliveryService.SaveAsync 는 api/sales/deliveries 로 보내
                //   수주서가 거래명세서로 둔갑 저장됐다(헌법 #20 흐름 끊김). 수주 전용 CreateOrderAsync(api/sales/orders)
                //   로 교체해 sales_orders 로 정확히 저장한다.
                var result = await DeliveryService.CreateOrderAsync(_draft);
                if (!result.Success || string.IsNullOrWhiteSpace(result.DocumentNumber))
                {
                    Snackbar.Add(ApiErrorText.NewSaveNotice("수주서 생성 실패", result.Error), Severity.Error);
                    return;
                }

                _isNew = false;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(_draft.Id))
                {
                    Snackbar.Add("수주서 저장 실패: 문서 ID가 없습니다.", Severity.Error);
                    return;
                }

                // 봉합 (2026-06-22, 11차전 수주재편집): 종전 DeliveryService.UpdateAsync(PUT api/sales/deliveries)
                //   는 sales_order_id 로 거래명세서를 조회해 항상 실패했다. 백엔드 신설 PUT api/sales/orders/{id}
                //   를 호출하는 수주 전용 UpdateOrderAsync 로 교체한다(draft 수주만 수정).
                var result = await DeliveryService.UpdateOrderAsync(_draft.Id, _draft);
                if (!result.Success)
                {
                    Snackbar.Add($"수주서 저장에 실패했습니다: {result.Error ?? "알 수 없는 오류"}", Severity.Error);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            // ⬛ [낡은 줄 · 20261225 고침] 예외 글(영어)을 그대로 띄웠다 → 까닭은 기록에, 화면에는 한글 안내만(DF-E-200-⑵).
            Logger.LogWarning(ex, "수주서 저장 중 오류");
            Snackbar.Add(_isNew ? ApiErrorText.NewSaveUnknownText : ApiErrorText.SaveConnectionText, Severity.Error);
            return;
        }
        finally
        {
            _isSaving = false;
        }

        _hasUnsavedChanges = _edits != sent;   // 답을 기다리는 사이에 고친 것은 아직 저장 안 됐다
        _status = "Draft";

        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, _hasUnsavedChanges);
            TabService.UpdateSubTitle(tabId, _draft.SalesCompany);
        }

        RefreshWorkflow();
        RecalculateSummary();
        Snackbar.Add("수주서 저장이 완료되었습니다.", Severity.Success);
    }

    /// <summary>
    /// 편집 내용을 취소하고 더티 플래그를 해제한다.
    /// </summary>
    private async Task CancelAsync()
    {
        if (_door.Writing) return;
        if (!_isNew && _draft is not null && !string.IsNullOrWhiteSpace(_draft.Id))
        {
            // 저장된 수주서는 목록에서 열 때와 같은 길로 다시 읽는다. 못 읽으면 고치던 내용을 그대로 둔다.
            await LoadOrderAsync(_draft.Id, "변경사항을 취소했습니다.");
            return;
        }

        // 신규 상태로 초기화한다.
        _door.Drop();
        _draft = new DeliveryDraftModel
        {
            Id = Guid.NewGuid().ToString(),
            DocumentType = "수주",
            SalesDate = DateTime.Today,
            ManagerName = "담당자",
            Lines = new List<DeliveryLineModel> { new() { No = 1, IsPlaceholder = true } }
        };
        _isNew = true;

        _hasUnsavedChanges = false;
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, false);
        }

        RecalculateSummary();
        RefreshWorkflow();
        Snackbar.Add("변경사항을 취소했습니다.", Severity.Info);
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 삭제 확인 다이얼로그를 띄운다.
    /// </summary>
    private async Task DeleteConfirmAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        var id = _isNew ? null : _draft?.Id;   // 창 앞에서 적어 둔 번호를 지운다
        var ok = await DialogService.ShowMessageBoxAsync(
            "삭제 확인",
            "현재 수주서를 삭제하시겠습니까?",
            yesText: "삭제",
            cancelText: "취소");

        if (ok == true)
        {
            await DeleteAsync(id);
        }
    }

    /// <summary>
    /// 수주서를 삭제하고 신규 문서 상태로 되돌린다.
    /// </summary>
    private async Task DeleteAsync(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            // 봉합 (2026-06-23, 17차 P0-2): 종전엔 DeliveryService.DeleteAsync(거래명세서 API
            //   DELETE api/sales/deliveries/{id})를 수주 ID로 호출해, 수주가 삭제되지 않고(다른 PK 공간)
            //   엉뚱한 거래명세서가 우연히 삭제될 위험까지 있었다. 수주 전용 DeleteSalesOrderAsync
            //   (DELETE api/sales/orders/{id}, 활성 거래명세서 있으면 백엔드가 차단)로 교체한다.
            var (ok, error) = await DeliveryService.DeleteSalesOrderAsync(id);
            if (!ok)
            {
                Snackbar.Add(string.IsNullOrWhiteSpace(error) ? "삭제에 실패했습니다." : error, Severity.Error);
                return;
            }
        }

        _draft = new DeliveryDraftModel
        {
            Id = Guid.NewGuid().ToString(),
            DocumentType = "수주",
            SalesDate = DateTime.Today,
            ManagerName = "담당자",
            Lines = new List<DeliveryLineModel> { new() { No = 1, IsPlaceholder = true } }
        };
        _isNew = true;
        _selectedLine = null;
        _hasUnsavedChanges = false;
        _status = "Draft";
        RecalculateSummary();
        RefreshWorkflow();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 현재 수주서를 거래명세서(판매)로 전환한다.
    /// </summary>
    private async Task ConvertToDeliveryAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id) || _isNew)
        {
            Snackbar.Add("저장된 수주서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        if (_hasUnsavedChanges)
        {
            Snackbar.Add(ApiErrorText.UnsavedBeforeConvertText, Severity.Warning);
            return;
        }

        var id = _draft.Id;
        var confirm = await DialogService.ShowMessageBoxAsync(
            "판매전환 확인",
            "현재 수주서를 거래명세서로 전환하시겠습니까?",
            yesText: "전환",
            cancelText: "취소");

        if (confirm != true)
        {
            return;
        }

        try
        {
            var (result, error) = await DeliveryService.ConvertOrderToDeliveryWithErrorAsync(id);
            if (result is null)
            {
                Snackbar.Add(ApiErrorText.Notice("거래명세서로 전환하지 못했습니다.", error), Severity.Error); // 결함 97 — 까닭을 버리지 않는다
                return;
            }

            Snackbar.Add($"거래명세서 {result.DocumentNumber} 가 생성되었습니다.", Severity.Success);
        }
        catch (Exception ex)
        {
            LinkLog.LogWarning(ex, "판매전환 중 오류");
            Snackbar.Add(ApiErrorText.ConvertDeliveryUnknownText, Severity.Error);
        }
    }

    /// <summary>브라우저 인쇄 대화상자를 연다.</summary>
    private async Task PrintAsync()
    {
        await PrintPreview.ShowAsync("sales-order", _draft?.Id, "수주서");
    }

    /// <summary>
    /// 이메일 발송 다이얼로그를 연다.
    /// </summary>
    private async Task EmailAsync()
    {
        var parameters = new DialogParameters
        {
            ["DocumentType"] = "수주서",
            ["DocumentTypeKey"] = "sales_order",
            ["DocumentNo"] = _draft?.DocumentNumber ?? "신규",
            ["DocumentId"] = _draft?.Id ?? "",
            ["PartnerId"] = _draft?.PartnerId ?? ""
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseButton = true };
        await DialogService.ShowAsync<EmailSendDialog>("이메일 발송", parameters, options);
    }

    /// <summary>
    /// 엑셀 다운로드를 수행한다.
    /// </summary>
    private async Task DownloadExcelAsync()
    {
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id))
        {
            Snackbar.Add("저장된 수주서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        await DocService.DownloadExcelAsync("sales-order", _draft.Id);
    }

    /// <summary>
    /// PDF 다운로드를 수행한다.
    /// </summary>
    private async Task DownloadPdfAsync()
    {
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id))
        {
            Snackbar.Add("저장된 수주서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        await DocService.DownloadPdfAsync("sales-order", _draft.Id);
    }

    /// <summary>
    /// 목록 팝업을 연다.
    /// </summary>
    private async Task OpenListAsync()
    {
        if (_door.Writing) return;
        var options = new DialogOptions { MaxWidth = MaxWidth.ExtraLarge, FullWidth = true, CloseButton = true };
        var dlg = await DialogService.ShowAsync<SalesOrderList>("수주서 목록", options);
        var result = await dlg.Result;
        if (result is null || result.Canceled) return;

        var orderId = result.Data as string;
        if (string.IsNullOrWhiteSpace(orderId)) return;

        await LoadOrderAsync(orderId);
    }

    /// <summary>
    /// 서버에서 수주서 단건을 읽어 편집 화면(_draft)에 주입한다.
    /// </summary>
    /// <param name="done">다 읽은 뒤 알릴 글. 비우면 「불러왔습니다」.</param>
    private async Task<bool> LoadOrderAsync(string orderId, string? done = null)
    {
        using var open = _door.Open(() => InvokeAsync(StateHasChanged));
        var detail = await DeliveryService.GetSalesOrderDetailAsync(orderId);
        if (open.Late) return false;
        if (detail is null)
        {
            Snackbar.Add("수주서를 불러오지 못했습니다.", Severity.Error);
            return false;
        }

        _itemCache ??= await ItemsApi.GetListAsync() ?? new();
        if (open.Late) return false;

        var lines = new List<DeliveryLineModel>();
        var no = 1;
        foreach (var it in detail.Items)
        {
            lines.Add(new DeliveryLineModel
            {
                No = no++,
                ItemId = it.ItemId,
                ItemName = it.ItemName,
                Spec = it.Spec ?? string.Empty,
                Unit = string.IsNullOrWhiteSpace(it.Unit) ? "EA" : it.Unit!,
                Quantity = it.Qty,
                UnitPrice = it.UnitPrice,
                TaxType = LineTaxType.OfVoucher(detail.Status, it.VatAmount),
                IsPlaceholder = false
            }.WithSaved(it.SupplyAmount, it.VatAmount));
        }
        lines.Add(new DeliveryLineModel { No = no, IsPlaceholder = true });

        _draft = new DeliveryDraftModel
        {
            Id = detail.OrderId,
            DocumentType = "수주",
            DocumentNumber = detail.OrderNo,
            SalesDate = detail.OrderDate,
            ManagerName = "담당자",
            PartnerId = detail.PartnerId,
            SalesCompany = detail.PartnerName,
            Memo = detail.Memo,
            Status = detail.Status,
            PartnerLocked = detail.PartnerLocked,
            SourceDocNo = detail.SourceDocNo,
            SourcePartnerId = detail.SourcePartnerId,
            Lines = lines
        };
        _status = string.Equals(detail.Status, "confirmed", StringComparison.OrdinalIgnoreCase)
            ? "Confirmed" : "Draft";
        _isNew = false;
        _hasUnsavedChanges = false;
        _selectedLine = null;

        RecalculateSummary();
        RefreshWorkflow();

        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, false);
            TabService.UpdateSubTitle(tabId, _draft.SalesCompany);
        }

        Snackbar.Add(done ?? $"[{detail.OrderNo}] 불러왔습니다.", Severity.Info);
        await InvokeAsync(StateHasChanged);
        return true;
    }

    /// <summary>
    /// 수주 워크플로 브레드크럼 모델을 재생성한다.
    /// </summary>
    private void RefreshWorkflow()
    {
        if (_draft is null)
        {
            return;
        }

        _workflowSteps = DeliveryWorkflowFactory.Build("수주", _draft);
    }

    /// <summary>
    /// 라인 기준 합계 정보를 재계산한다.
    /// </summary>
    private void RecalculateSummary()
    {
        if (_draft is null)
        {
            return;
        }

        LineTaxType.Fill(_draft.Lines, _itemCache);   // 20261229 결함 49 — 면세 · 영세 줄의 세금을 0으로
        var lines = _draft.Lines.Where(x => !x.IsPlaceholder).ToList();
        _summary.SupplyAmount = lines.Sum(x => x.Amount);
        _summary.VatAmount = lines.Sum(x => x.VatAmount);
        _summary.TotalAmount = _summary.SupplyAmount + _summary.VatAmount;
        _summary.TodaySales = _summary.TotalAmount;
        _summary.ClaimAmount = _summary.TotalAmount;
    }

    /// <summary>
    /// 더티 상태를 설정하고 탭 dirty 플래그를 동기화한다.
    /// </summary>
    private void MarkDirty()
    {
        _edits++;
        _hasUnsavedChanges = true;
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, true);
        }
    }
}
