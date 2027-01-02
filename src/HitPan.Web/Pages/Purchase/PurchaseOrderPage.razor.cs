using Microsoft.JSInterop;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using HitPan.Web.Components.Common;
using HitPan.Web.Components.Purchase;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace HitPan.Web.Pages.PurchaseOrderUi;

/// <summary>
/// 발주서 메인 화면을 제공한다.
/// 수주서(SalesOrderPage) 레이아웃을 계승하고 납기일·발주 저장 흐름을 추가한다.
/// </summary>
public partial class PurchaseOrderPage : ComponentBase
{
    // 거래처 캐시
    private List<PartnerListRow>? _partnerCache;

    // 품목 캐시
    private List<ItemListModel>? _itemCache;

    // 편집 중인 발주 초안(라인·문서번호 등은 거래명세와 동일한 Draft 모델을 재사용한다).
    private DeliveryDraftModel? _draft;

    // 발주 전용 납기일(서버 CreatePurchaseOrderRequest.ExpectedDate 에 매핑). DeliveryDraftModel 은 수정 금지이므로 페이지 필드로 둔다.
    private DateTime? _deliveryDueDate;

    // 푸터 합계
    private DeliverySummaryModel _summary = new();

    // 그리드 선택 라인
    private DeliveryLineModel? _selectedLine;

    // 탭·이탈 경고용 더티 플래그
    private bool _hasUnsavedChanges;

    // 워크플로 단계 표시
    private IReadOnlyList<DeliveryWorkflowStepModel> _workflowSteps = Array.Empty<DeliveryWorkflowStepModel>();

    // Draft / Confirmed 등 그리드 읽기 전용 전환용
    private string _status = "Draft";

    // 신규 문서 여부다.
    private bool _isNew = true;

    // 마지막에 고른 전표만 연다. 여는 동안과 쓰는 동안에는 다른 쓰는 일을 받지 않는다.
    private readonly HitPan.Web.Helpers.VoucherDoor _door = new();

    // 저장의 답을 기다리는 중이다.
    private bool _isSaving;

    /// <summary>
    /// 초기 진입 시 신규 발주 초안을 구성한다.
    /// </summary>
    /// <returns>초기화 작업</returns>
    // 20261229 결함 3 — 단추를 그릴 판정(막는 것은 서버). 매입전환은 매입이 새로 생기는 일이라 「매입명세서」 등록을 본다.
    private MenuAccessModel _order = new();
    private MenuAccessModel _purchase = new();

    [Inject] private SettingsService SettingsSvc { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        await SettingsSvc.LoadVatRoundingAsync();   // 화면의 세금 셈을 회사 설정에 맞춘다(20261230 D9 2번)
        var access = await new AccountLinkApi(Http, LinkLog).GetMenuAccessAsync(AuthState, "PURCHASE_ORDER", "PURCHASE");
        (_order, _purchase) = (access[0], access[1]);
        if (!_order.CanOpen) return;

        _itemCache = await ItemsApi.GetListAsync() ?? new();
        _draft = new DeliveryDraftModel
        {
            Id = Guid.NewGuid().ToString(),
            DocumentType = "발주",
            SalesDate = DateTime.Today,
            ManagerName = "담당자",
            Lines = new List<DeliveryLineModel>
            {
                new() { No = 1, IsPlaceholder = true }
            }
        };

        // 납기일 기본값: 발주일 기준 7일 후(사용자가 변경 가능).
        _deliveryDueDate = DateTime.Today.AddDays(7);

        RefreshWorkflow();
        RecalculateSummary();
    }

    /// <summary>
    /// 공급처 자동완성 검색을 수행한다.
    /// </summary>
    private async Task<IEnumerable<string>> SearchPartnerAsync(string value, CancellationToken ct)
    {
        _partnerCache ??= await PartnersApi.GetListAsync() ?? new();
        if (string.IsNullOrWhiteSpace(value)) return _partnerCache.Select(p => p.PartnerName).Distinct();
        return _partnerCache.Where(p => p.PartnerName.Contains(value, StringComparison.OrdinalIgnoreCase)).Select(p => p.PartnerName).Distinct();
    }

    /// <summary>
    /// SPA 내부 라우팅 직전 미저장 여부를 확인한다.
    /// </summary>
    /// <param name="context">라우팅 컨텍스트</param>
    /// <returns>다이얼로그 대기 작업</returns>
    private async Task OnBeforeInternalNavigationAsync(LocationChangingContext context)
    {
        // 더티가 아니면 확인 없이 이동한다.
        if (!_hasUnsavedChanges)
        {
            return;
        }

        var leave = await DialogService.ShowMessageBoxAsync(
            "확인",
            "저장하지 않은 발주 내용이 있습니다. 이동하시겠습니까?",
            yesText: "이동",
            noText: "취소");

        // 취소 시에만 네비게이션을 막는다.
        if (leave != true)
        {
            context.PreventNavigation();
        }
    }

    /// <summary>
    /// 발주일 변경 시 초안과 워크플로를 갱신한다.
    /// </summary>
    /// <param name="value">선택한 일자</param>
    /// <returns>UI 갱신</returns>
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
    /// 납기일 변경 시 페이지 상태만 갱신한다(별도 Draft 필드 없음).
    /// </summary>
    /// <param name="value">납기일</param>
    /// <returns>UI 갱신</returns>
    private async Task OnDeliveryDueDateChangedAsync(DateTime? value)
    {
        // 날짜 칸은 전표를 열어 값이 바뀌기만 해도 이 함수를 부른다. 같은 값이면 사람이 고친 것이 아니다.
        if (value == _deliveryDueDate)
        {
            return;
        }

        // null 이면 당일로 두어 DatePicker 가 비지 않게 한다.
        _deliveryDueDate = value ?? DateTime.Today;
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 공급처명 변경 시 탭 부제목과 초안을 맞춘다.
    /// </summary>
    /// <param name="value">공급처명</param>
    /// <returns>UI 갱신</returns>
    private async Task OnPartnerNameChangedAsync(string value)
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

        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.UpdateSubTitle(tabId, value);
        }

        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 메모 변경을 반영한다.
    /// </summary>
    /// <param name="value">메모</param>
    /// <returns>UI 갱신</returns>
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
    /// 그리드 변경 후 합계·더티를 반영한다.
    /// </summary>
    /// <returns>UI 갱신</returns>
    private async Task OnGridChangedAsync()
    {
        RecalculateSummary();
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 그리드에서 선택된 라인을 보관한다.
    /// </summary>
    /// <param name="line">선택 라인</param>
    /// <returns>완료된 작업</returns>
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
    /// 툴바에서 빈 라인을 추가한다.
    /// </summary>
    /// <returns>UI 갱신</returns>
    private async Task AddNewAsync()
    {
        if (_draft is null)
        {
            return;
        }

        _draft.Lines.RemoveAll(x => x.IsPlaceholder);
        var next = _draft.Lines.Count + 1;
        _draft.Lines.Add(new DeliveryLineModel { No = next, RowNo = next });
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 발주를 저장한다. 새 발주는 POST, 불러온 발주는 PUT 이다(20261229 결함 30).
    /// </summary>
    /// <returns>HTTP 또는 스텁 처리</returns>
    private async Task SaveAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null || _isSaving)
        {
            return;
        }

        var lines = _draft.Lines.Where(x => !x.IsPlaceholder).ToList();
        // 저장 가능한 라인이 없으면 API 호출을 하지 않는다.
        if (lines.Count == 0)
        {
            Snackbar.Add("저장할 라인이 없습니다.", Severity.Warning);
            return;
        }

        // PartnerId 없이는 서버 검증에 걸릴 수 있으므로 먼저 차단한다.
        if (string.IsNullOrWhiteSpace(_draft.PartnerId))
        {
            // 봉합 (2026-06-22, 13차 축5 P1): 종전엔 PartnerId 미입력 시 가짜 채번·dirty 해제로 저장 위장.
            //   미저장이므로 dirty 유지(SetTabDirty 안 함)·Error 표시. 사용자가 공급처를 채워 재저장하게 한다.
            Snackbar.Add("공급처를 선택해야 저장할 수 있습니다. 저장되지 않았습니다.", Severity.Error);
            return;
        }

        var request = new PurchaseOrderCreateJsonRequest
        {
            PartnerId = _draft.PartnerId!,
            EmployeeId = null,
            PoDate = _draft.SalesDate,
            ExpectedDate = _deliveryDueDate,
            Memo = _draft.Memo,
            Items = lines.Select(static x => new PurchaseOrderCreateItemJson
            {
                PoItemId = x.DeliveryItemId,
                ItemId = x.ItemId,
                OrderedQty = x.Qty,
                UnitPrice = x.UnitPrice,
                SupplyAmount = x.Amount,
                VatAmount = x.VatAmount,
                WarehouseId = string.IsNullOrWhiteSpace(x.Warehouse) ? null : x.Warehouse
            }).ToList()
        };

        _isSaving = true;   // 답이 오기 전에 다시 누르면 같은 발주서가 두 장 된다
        try
        {
            // 20261229 결함 30 — 불러온 전표는 고쳐 저장(PUT)한다. 늘 새로 저장하면 같은 전표가 두 장이 된다.
            using var resp = _isNew
                ? await Http.PostSaveAsync("api/purchase/orders", request, _draft.SaveKey)
                : await Http.PutAsJsonAsync($"api/purchase/orders/{Uri.EscapeDataString(_draft.Id!)}", request);
            if (resp.IsSuccessStatusCode)
            {
                if (_isNew)
                {
                    // 새로 저장했을 때만 본문에 id 가 온다.
                    var body = await resp.Content.ReadFromJsonAsync<PurchaseOrderCreateJsonResponse>();
                    if (!string.IsNullOrWhiteSpace(body?.Id))
                    {
                        _draft.Id = body.Id;
                    }
                }

                _isNew = false;
                _hasUnsavedChanges = false;
                _status = "Draft";
                if (TabService.ActiveTabId is { } tabId)
                {
                    TabService.SetTabDirty(tabId, false);
                    TabService.UpdateSubTitle(tabId, _draft.SalesCompany);
                }

                // 서버가 정한 번호 · 줄 번호 · 세금을 화면에 담는다. 다시 저장해도 이 전표를 고친다.
                await LoadOrderAsync(_draft.Id!, announce: false);
                Snackbar.Add("발주서가 서버에 저장되었습니다.", Severity.Success);
                return;
            }

            // 봉합 (2026-06-22, 13차 축5 P1 저장실패 위장): 종전엔 비-2xx 응답에도 fall-through 하여
            //   가짜 채번('발-...-001') + dirty 해제 + "로컬 채번으로 저장 상태를 표시" 안내로 서버 미저장을
            //   저장 성공처럼 위장했다(헌법 #15 silent·#20 매입흐름·#33 가짜성공 3중 저촉). 탭을 닫으면
            //   입력이 영구 유실됐다. 실패는 정직하게 — dirty 유지(SetTabDirty 안 함)·_status 미변경·Error
            //   표시·return 으로 사용자가 재시도하게 한다. 가짜 채번 제거.
            // 20261229 결함 30 — 고칠 수 없는 까닭(확정됨 · 마감 · 남은 수량)은 서버 글 그대로 보인다.
            var reason = ApiErrorText.Extract(await resp.Content.ReadAsStringAsync(), (int)resp.StatusCode);
            Snackbar.Add($"발주서 저장 실패 — {reason} 저장되지 않았습니다.", Severity.Error);
            return;
        }
        catch (Exception ex)
        {
            // 네트워크·직렬화 오류도 동일 — 저장 실패를 위장하지 않는다. dirty 유지로 입력 보존.
            LinkLog.LogWarning(ex, "발주서 저장의 답을 받지 못했습니다");
            Snackbar.Add(_isNew ? ApiErrorText.NewSaveUnknownText : ApiErrorText.SaveConnectionText, Severity.Error);
        }
        finally
        {
            _isSaving = false;
        }
    }

    /// <summary>
    /// 편집을 취소하고 신규이면 초기화, 기존이면 재로드한다.
    /// </summary>
    /// <returns>비동기 작업</returns>
    private async Task CancelAsync()
    {
        if (_door.Writing) return;
        if (!_isNew && _draft is not null && !string.IsNullOrWhiteSpace(_draft.Id))
        {
            // P0 #2 — 서버에서 다시 로드 (취소 시 편집 내용 폐기 + draft 복원)
            if (!await LoadOrderAsync(_draft.Id, announce: false)) return;   // 못 읽었거나 다른 전표를 골랐으면 고친 표시를 그대로 둔다
        }
        else
        {
            _door.Drop();
            _draft = new DeliveryDraftModel
            {
                Id = Guid.NewGuid().ToString(),
                DocumentType = "발주",
                SalesDate = DateTime.Today,
                ManagerName = "담당자",
                Lines = new List<DeliveryLineModel> { new() { No = 1, IsPlaceholder = true } }
            };
            _deliveryDueDate = DateTime.Today.AddDays(7);
            _isNew = true;
            RecalculateSummary();
            RefreshWorkflow();
        }

        _hasUnsavedChanges = false;
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, false);
        }

        Snackbar.Add("변경사항을 취소했습니다.", Severity.Info);
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 삭제 확인 후 초기화한다.
    /// </summary>
    /// <returns>다이얼로그 처리</returns>
    private async Task DeleteConfirmAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        var id = _isNew ? null : _draft?.Id;   // 창 앞에서 적어 둔 번호를 지운다
        var ok = await DialogService.ShowMessageBoxAsync(
            "삭제 확인",
            "현재 발주서를 삭제하고 새 문서로 초기화하시겠습니까?",
            yesText: "삭제",
            cancelText: "취소");

        if (ok == true)
        {
            await DeleteAsync(id);
        }
    }

    /// <summary>
    /// 발주서를 삭제하고 신규 상태로 재생성한다.
    /// </summary>
    /// <returns>UI 갱신</returns>
    private async Task DeleteAsync(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            try
            {
                using var resp = await Http.DeleteAsync($"api/purchase/orders/{Uri.EscapeDataString(id)}");
                if (!resp.IsSuccessStatusCode)
                {
                    // 🔴 20260827작8 W2 — 종전엔 본문을 버리고 "삭제에 실패했습니다" 로 덮어썼다.
                    //    서버는 어느 매입전표 때문에 막혔는지 번호까지 담아 보내는데
                    //    그게 사장님께 도달하지 못했다 (1.3.28 실측 반려).
                    var body = await resp.Content.ReadAsStringAsync();
                    Snackbar.Add(ApiErrorText.Notice("삭제 불가 —", ApiErrorText.ExtractOr(ApiErrorText.DeleteUnknownText, body, (int)resp.StatusCode)),
                        Severity.Error,
                        cfg => { cfg.RequireInteraction = true; cfg.ShowCloseIcon = true; });
                    return;
                }
            }
            catch (Exception ex)
            {
                LinkLog.LogWarning(ex, "발주서 삭제의 답을 받지 못했습니다");
                Snackbar.Add(ApiErrorText.DeleteUnknownText, Severity.Error);
                return;
            }
        }

        _draft = new DeliveryDraftModel
        {
            Id = Guid.NewGuid().ToString(),
            DocumentType = "발주",
            SalesDate = DateTime.Today,
            ManagerName = "담당자",
            Lines = new List<DeliveryLineModel> { new() { No = 1, IsPlaceholder = true } }
        };
        _deliveryDueDate = DateTime.Today.AddDays(7);
        _isNew = true;
        _selectedLine = null;
        _hasUnsavedChanges = false;
        _status = "Draft";
        RecalculateSummary();
        RefreshWorkflow();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 현재 발주서를 매입명세서(입고)로 전환한다.
    /// </summary>
    private async Task ConvertToReceiptAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id) || _isNew)
        {
            Snackbar.Add("저장된 발주서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        if (_status == "Closed")
        {
            Snackbar.Add("이미 입고 완료된 발주서입니다. 매입전환이 불가합니다.", Severity.Warning);
            return;
        }

        if (_hasUnsavedChanges)
        {
            Snackbar.Add(ApiErrorText.UnsavedBeforeConvertText, Severity.Warning);
            return;
        }

        var id = _draft.Id;
        var confirm = await DialogService.ShowMessageBoxAsync(
            "매입전환 확인",
            "현재 발주서를 매입명세서로 전환하시겠습니까?",
            yesText: "전환",
            cancelText: "취소");

        if (confirm != true)
        {
            return;
        }

        try
        {
            var (result, error) = await DeliveryService.ConvertOrderToReceiptWithErrorAsync(id);
            if (result is null)
            {
                Snackbar.Add($"매입명세서로 전환하지 못했습니다. {error}", Severity.Error); // 결함 35 — 까닭을 버리지 않는다
                return;
            }

            Snackbar.Add($"매입명세서 {result.ReceiptNo} 가 생성되었습니다.", Severity.Success);
        }
        catch (Exception ex)
        {
            LinkLog.LogWarning(ex, "매입전환 처리 중 오류");
            Snackbar.Add(ApiErrorText.ConvertUnknownText, Severity.Error);
        }
    }

    /// <summary>브라우저 인쇄 대화상자를 연다.</summary>
    private async Task PrintAsync()
    {
        await PrintPreview.ShowAsync("purchase-order", _draft?.Id, "발주서");
    }

    /// <summary>
    /// 이메일 발송 다이얼로그를 연다.
    /// </summary>
    private async Task EmailAsync()
    {
        var parameters = new DialogParameters
        {
            ["DocumentType"] = "발주서",
            ["DocumentTypeKey"] = "purchase_order",
            ["DocumentNo"] = _draft?.DocumentNumber ?? "신규",
            ["DocumentId"] = _draft?.Id ?? "",
            ["PartnerId"] = _draft?.PartnerId ?? ""
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseButton = true };
        await DialogService.ShowAsync<EmailSendDialog>("이메일 발송", parameters, options);
    }

    /// <summary>
    /// 엑셀 다운로드 요청을 문서 서비스에 위임한다.
    /// </summary>
    /// <returns>다운로드 작업</returns>
    private async Task DownloadExcelAsync()
    {
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id))
        {
            Snackbar.Add("저장된 발주서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        // 추후 API 연동 필요: docType 키는 서버 문서 모듈과 맞춰야 한다.
        await DocService.DownloadExcelAsync("purchase-order", _draft.Id);
    }

    /// <summary>
    /// PDF 다운로드 요청을 문서 서비스에 위임한다.
    /// </summary>
    /// <returns>다운로드 작업</returns>
    private async Task DownloadPdfAsync()
    {
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id))
        {
            Snackbar.Add("저장된 발주서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        // 🔴 W-G1-51 갈래 「옛 /pdf」(대표 §76 · PM 결재 §81) — [인쇄] 미리보기와 같은 전표 인쇄 문 · 같은 종.
        // 종전(#1): await DocService.DownloadPdfAsync("purchase-order", _draft.Id);  ← 옛 렌더러(양식 · 스타일 · 워터마크 무시)
        await PrintPreview.DownloadPdfAsync("purchase-order", _draft.Id, "발주서");
    }

    /// <summary>
    /// 발주 목록 다이얼로그를 연다.
    /// </summary>
    /// <returns>다이얼로그 표시</returns>
    private async Task OpenListAsync()
    {
        if (_door.Writing) return;
        var options = new DialogOptions { MaxWidth = MaxWidth.ExtraLarge, FullWidth = true, CloseButton = true };
        var dlg = await DialogService.ShowAsync<PurchaseOrderList>("발주서 목록", options);
        var result = await dlg.Result;
        if (result is null || result.Canceled) return;

        var poId = result.Data as string;
        if (string.IsNullOrWhiteSpace(poId)) return;

        await LoadOrderAsync(poId);
    }

    /// <summary>
    /// 서버에서 발주서 단건을 읽어 편집 화면(_draft)에 주입한다.
    /// </summary>
    private async Task<bool> LoadOrderAsync(string poId, bool announce = true)
    {
        using var open = _door.Open(() => InvokeAsync(StateHasChanged));
        var detail = await DeliveryService.GetPurchaseOrderDetailAsync(poId);
        if (open.Late) return false;
        if (detail is null)
        {
            Snackbar.Add("발주서를 불러오지 못했습니다.", Severity.Error);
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
                DeliveryItemId = it.PoItemId,   // 이 전표의 줄 번호 — 고쳐 저장할 때 되돌려 보낸다
                ItemName = it.ItemName,
                Spec = it.Spec ?? string.Empty,
                Unit = string.IsNullOrWhiteSpace(it.Unit) ? "EA" : it.Unit!,
                Quantity = it.OrderedQty,
                UnitPrice = it.UnitPrice,
                TaxType = LineTaxType.OfVoucher(detail.Status, it.VatAmount),
                Warehouse = it.WarehouseId ?? string.Empty,
                IsPlaceholder = false
            }.WithSaved(it.SupplyAmount, it.VatAmount));
        }
        lines.Add(new DeliveryLineModel { No = no, IsPlaceholder = true });

        _draft = new DeliveryDraftModel
        {
            Id = detail.PoId,
            DocumentType = "발주",
            DocumentNumber = detail.PoNo,
            SalesDate = detail.PoDate,
            ManagerName = "담당자",
            PartnerId = detail.PartnerId,
            SalesCompany = detail.PartnerName,
            Memo = detail.Memo,
            Status = detail.Status,
            Lines = lines
        };
        _deliveryDueDate = detail.ExpectedDate;
        _status = HitPan.Web.Helpers.StatusLabel.PurchaseOrderPageStatus(detail.Status);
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

        if (announce) Snackbar.Add($"[{detail.PoNo}] 불러왔습니다.", Severity.Info);
        await InvokeAsync(StateHasChanged);
        return true;
    }

    /// <summary>
    /// 발주 문맥으로 브레드크럼을 재구성한다.
    /// </summary>
    private void RefreshWorkflow()
    {
        if (_draft is null)
        {
            return;
        }

        _workflowSteps = DeliveryWorkflowFactory.Build("발주", _draft);
    }

    /// <summary>
    /// 라인 합계를 요약 모델에 반영한다.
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
    /// 더티 플래그와 탭 서비스를 동기화한다.
    /// </summary>
    private void MarkDirty()
    {
        _hasUnsavedChanges = true;
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, true);
        }
    }
}

/// <summary>
/// api/purchase/orders POST 본문(Application 의 CreatePurchaseOrderRequest 와 동일 필드)을 Web 프로젝트에서 직렬화하기 위한 DTO.
/// </summary>
public sealed class PurchaseOrderCreateJsonRequest
{
    // 공급처 Id
    [JsonPropertyName("partnerId")]
    public string PartnerId { get; set; } = string.Empty;

    // 담당 직원 Id
    [JsonPropertyName("employeeId")]
    public string? EmployeeId { get; set; }

    // 발주일
    [JsonPropertyName("poDate")]
    public DateTime PoDate { get; set; }

    // 납기 예정일
    [JsonPropertyName("expectedDate")]
    public DateTime? ExpectedDate { get; set; }

    // 비고
    [JsonPropertyName("memo")]
    public string? Memo { get; set; }

    // 발주 라인 목록
    [JsonPropertyName("items")]
    public List<PurchaseOrderCreateItemJson> Items { get; set; } = new();
}

/// <summary>
/// 발주 라인 항목 JSON DTO(CreatePurchaseOrderItemRequest 대응).
/// </summary>
public sealed class PurchaseOrderCreateItemJson
{
    // 고쳐 저장할 때만 쓰는 줄 번호(불러올 때 받은 값)
    [JsonPropertyName("poItemId")]
    public string? PoItemId { get; set; }

    // 품목 Id
    [JsonPropertyName("itemId")]
    public string ItemId { get; set; } = string.Empty;

    // 발주 수량
    [JsonPropertyName("orderedQty")]
    public decimal OrderedQty { get; set; }

    // 단가
    [JsonPropertyName("unitPrice")]
    public decimal UnitPrice { get; set; }

    // 공급가액
    [JsonPropertyName("supplyAmount")]
    public decimal SupplyAmount { get; set; }

    // 부가세
    [JsonPropertyName("vatAmount")]
    public decimal VatAmount { get; set; }

    // 입고 창고 Id
    [JsonPropertyName("warehouseId")]
    public string? WarehouseId { get; set; }
}

/// <summary>
/// 발주 생성 응답(본문은 { "id": "..." } 형태).
/// </summary>
public sealed class PurchaseOrderCreateJsonResponse
{
    // 생성된 발주 Id
    [JsonPropertyName("id")]
    public string? Id { get; set; }
}
