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

namespace HitPan.Web.Pages.PurchaseReceiptUi;

/// <summary>
/// 매입명세서 메인 화면을 제공한다.
/// 발주서(PurchaseOrderPage) 레이아웃을 계승하고 입고일·입고창고·입고 저장(CreateReceiptRequest) 흐름을 추가한다.
/// </summary>
public partial class PurchaseReceiptPage : ComponentBase
{
    // 거래처 캐시
    private List<PartnerListRow>? _partnerCache;

    // 품목 캐시
    private List<ItemListModel>? _itemCache;

    // 편집 중인 매입명세 초안(라인 모델은 발주와 동일한 DeliveryLineModel 을 재사용한다).
    private DeliveryDraftModel? _draft;

    // 서버 CreateReceiptRequest.ReceiptDate 에 매핑하는 입고일(DeliveryDraftModel 은 수정 금지이므로 페이지 필드).
    private DateTime? _receiptDate;

    // 라인에 창고가 비어 있을 때 CreateReceiptItemRequest.WarehouseId 에 넣을 헤더 기본 창고 Id.
    private string _headerWarehouseId = string.Empty;

    // 창고 마스터 캐시(ID 자동 선택·라벨 표시용). "MAIN" 하드코딩 대신 실제 warehouse_id 사용.
    private List<WarehouseSimple> _warehouses = new();

    private sealed class WarehouseSimple
    {
        [JsonPropertyName("warehouseId")] public string WarehouseId { get; set; } = string.Empty;
        [JsonPropertyName("whCode")] public string WhCode { get; set; } = string.Empty;
        [JsonPropertyName("whName")] public string WhName { get; set; } = string.Empty;
        [JsonPropertyName("isActive")] public bool IsActive { get; set; }
    }

    private async Task EnsureDefaultWarehouseAsync()
    {
        if (_warehouses.Count > 0 && !string.IsNullOrWhiteSpace(_headerWarehouseId)) return;

        try
        {
            _warehouses = await Http.GetFromJsonAsync<List<WarehouseSimple>>("api/warehouses") ?? new();
        }
        catch (Exception)
        {
            _warehouses = new();
        }

        var mainWh = _warehouses.FirstOrDefault(x => x.IsActive && (x.WhCode == "MAIN" || x.WhCode == "WH-MAIN"))
                     ?? _warehouses.FirstOrDefault(x => x.IsActive)
                     ?? _warehouses.FirstOrDefault();
        _headerWarehouseId = mainWh?.WarehouseId ?? string.Empty;
    }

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

    /// <summary>
    /// 초기 진입 시 신규 매입명세 초안을 구성한다.
    /// </summary>
    /// <returns>초기화 작업</returns>
    // 20261229 결함 3 — 단추를 그릴 판정(막는 것은 서버).
    private MenuAccessModel _purchase = new();

    [Inject] private SettingsService SettingsSvc { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        await SettingsSvc.LoadVatRoundingAsync();   // 화면의 세금 셈을 회사 설정에 맞춘다(20261230 D9 2번)
        _purchase = (await new AccountLinkApi(Http, LinkLog).GetMenuAccessAsync(AuthState, "PURCHASE"))[0];
        if (!_purchase.CanOpen) return;

        _itemCache = await ItemsApi.GetListAsync() ?? new();
        _draft = new DeliveryDraftModel
        {
            Id = Guid.NewGuid().ToString(),
            DocumentType = "매입",
            SalesDate = DateTime.Today,
            ManagerName = "담당자",
            Lines = new List<DeliveryLineModel>
            {
                new() { No = 1, IsPlaceholder = true }
            }
        };

        // 입고일은 당일로 시작한다.
        _receiptDate = DateTime.Today;
        _draft.SalesDate = _receiptDate.Value;

        // 실제 warehouse_id 로딩(§#20 워크플로 끊김 금지 — "MAIN" 문자열 하드코딩 제거).
        await EnsureDefaultWarehouseAsync();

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
            "저장하지 않은 매입명세 내용이 있습니다. 이동하시겠습니까?",
            yesText: "이동",
            noText: "취소");

        // 취소 시에만 네비게이션을 막는다.
        if (leave != true)
        {
            context.PreventNavigation();
        }
    }

    /// <summary>
    /// 입고일 변경 시 초안의 표시용 일자와 워크플로를 맞춘다.
    /// </summary>
    /// <param name="value">선택한 입고일</param>
    /// <returns>UI 갱신</returns>
    private async Task OnReceiptDateChangedAsync(DateTime? value)
    {
        // 날짜 칸은 전표를 열어 값이 바뀌기만 해도 이 함수를 부른다. 같은 값이면 사람이 고친 것이 아니다.
        if (value == _receiptDate) return;

        // null 이면 당일로 두어 DatePicker 가 비지 않게 한다.
        _receiptDate = value ?? DateTime.Today;
        if (_draft is not null)
        {
            _draft.SalesDate = _receiptDate.Value;
        }

        MarkDirty();
        RefreshWorkflow();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 헤더 기본 입고창고 Id 변경을 반영한다.
    /// </summary>
    /// <param name="value">창고 Id</param>
    /// <returns>UI 갱신</returns>
    private async Task OnHeaderWarehouseChangedAsync(string value)
    {
        _headerWarehouseId = value ?? string.Empty;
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
        _receiptDate = DateTime.Today;   // 화면에 보이고 저장되는 입고일
        _draft.SalesDate = _receiptDate.Value;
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
        var row = new DeliveryLineModel { No = next, RowNo = next };
        // 헤더 창고가 있으면 신규 행에 미리 채워 저장 검증을 줄인다.
        if (!string.IsNullOrWhiteSpace(_headerWarehouseId))
        {
            row.Warehouse = _headerWarehouseId;
        }

        _draft.Lines.Add(row);
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 매입명세를 저장한다. PurchaseService 는 Web 프로젝트에 DI 되지 않으므로 HttpClient 로 동일 계약을 호출한다.
    /// </summary>
    /// <returns>HTTP 또는 스텁 처리</returns>
    private async Task SaveAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        // 20270101 — 저장이 끝나기 전에 또 누른 것은 받지 않는다. 안 되고 끝나도 풀린다.
        if (_isSaving) return;
        _isSaving = true;
        try { await SaveReceiptAsync(); }
        finally { _isSaving = false; }
    }

    private bool _isSaving;
    private async Task SaveReceiptAsync()
    {
        if (_draft is null || _receiptDate is null)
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
            // 봉합 (2026-06-22, 13차 1단 교차검증 — 발주서와 대칭): 종전엔 가짜채번·dirty 해제로 저장 위장.
            //   미저장이므로 dirty 유지·Error 표시. 공급처 채워 재저장하게 한다.
            Snackbar.Add("공급처를 선택해야 저장할 수 있습니다. 저장되지 않았습니다.", Severity.Error);
            return;
        }

        // unit_price=0 인 라인이 있으면 확정 시 "합계 0원" 오류가 발생하므로 저장 전에 차단한다.
        var zeroPriceLines = lines.Where(x => x.UnitPrice <= 0).ToList();
        if (zeroPriceLines.Count > 0)
        {
            var names = string.Join(", ", zeroPriceLines.Select(x => x.ItemName ?? x.ItemId));
            Snackbar.Add($"단가가 0원인 품목이 있습니다: {names}\n상품 마스터의 매입단가를 먼저 입력해주세요.", Severity.Warning);
            return;
        }

        // 각 라인은 서버에서 WarehouseId 필수이므로 라인 또는 헤더 기본값이 있어야 한다.
        foreach (var line in lines)
        {
            var wh = string.IsNullOrWhiteSpace(line.Warehouse) ? _headerWarehouseId : line.Warehouse;
            if (string.IsNullOrWhiteSpace(wh))
            {
                Snackbar.Add("모든 라인에 입고창고 Id 가 필요합니다. 헤더 입고창고 또는 라인 창고를 입력하세요.", Severity.Warning);
                return;
            }
        }

        // 보낼 내용은 묻는 창 앞에서 정한다. 창이 떠 있는 사이 화면이 바뀌어도 적던 전표가 그대로 간다.
        var (isNew, receiptId) = (_isNew, _draft.Id);
        // 추후 PurchaseService 연동 필요: Blazor WebAssembly 가 Application 을 참조하지 않으므로 현재는 JSON DTO 로만 직렬화한다.
        var request = new PurchaseReceiptCreateJsonRequest
        {
            PoId = null,
            SaveKey = _draft.SaveKey,
            PartnerId = _draft.PartnerId!,
            ReceiptDate = _receiptDate.Value,
            Memo = _draft.Memo,
            Items = lines.Select(x =>
            {
                var warehouseId = string.IsNullOrWhiteSpace(x.Warehouse) ? _headerWarehouseId : x.Warehouse;
                return new PurchaseReceiptCreateItemJson
                {
                    PoItemId = null,
                    ReceiptItemId = x.DeliveryItemId,
                    ItemId = x.ItemId,
                    WarehouseId = warehouseId,
                    Qty = x.Qty,
                    UnitPrice = x.UnitPrice,
                    SupplyAmount = x.Amount,
                    VatAmount = x.VatAmount
                };
            }).ToList()
        };

        // DC-786 — 발주 없이 저장하면 서버가 발주서를 함께 만든다. 모르고 지나가지 않게 먼저 알린다(판매와 같은 꼴).
        if (isNew && await DialogService.ShowMessageBoxAsync(
                "발주서 자동 생성", "발주서가 없는 거래입니다. 발주서를 자동 생성합니다.", yesText: "저장", noText: "취소") != true)
            return;

        try
        {
            // 20261229 결함 30 — 불러온 전표는 고쳐 저장(PUT)한다. 늘 새로 저장하면 같은 전표가 두 장이 된다.
            using var resp = isNew
                ? await Http.PostAsJsonAsync("api/purchase/receipts", request)
                : await Http.PutAsJsonAsync($"api/purchase/receipts/{Uri.EscapeDataString(receiptId!)}", request);
            if (resp.IsSuccessStatusCode)
            {
                var created = isNew;
                if (isNew)
                {
                    // 새로 저장했을 때만 본문에 id 가 온다.
                    var body = await resp.Content.ReadFromJsonAsync<PurchaseReceiptCreateJsonResponse>();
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
                await LoadReceiptAsync(_draft.Id!, announce: false);
                Snackbar.Add("매입명세서가 서버에 저장되었습니다.", Severity.Success);
                if (created && !string.IsNullOrWhiteSpace(_draft.SourceDocNo))
                    Snackbar.Add($"발주서 {_draft.SourceDocNo} 가 자동 생성되었습니다.", Severity.Info);
                return;
            }

            // 봉합 (2026-06-22, 13차 축5 P1 저장실패 위장): 발주서와 동일 — 비-2xx/예외에 fall-through 하여
            //   가짜 채번('매-...-001')·dirty 해제로 미저장을 저장 성공처럼 위장했다. 매입은 확정 시 재고에
            //   반영되는 흐름(헌법 #20)이라 가짜 채번이면 실제 Id 없어 이후 확정도 불가 → 발주보다 위험.
            //   실패는 정직하게 dirty 유지·Error·return. 가짜 채번 제거.
            // 20261229 결함 30 — 고칠 수 없는 까닭(확정됨 · 마감 · 남은 수량)은 서버 글 그대로 보인다.
            var reason = ApiErrorText.Extract(await resp.Content.ReadAsStringAsync(), (int)resp.StatusCode);
            Snackbar.Add(ApiErrorText.NotSavedNotice("매입명세서 저장 실패", reason), Severity.Error);
            return;
        }
        catch (Exception ex)
        {
            LinkLog.LogWarning(ex, "매입명세서 저장의 답을 받지 못했습니다");
            Snackbar.Add(isNew ? ApiErrorText.NewSaveUnknownText : ApiErrorText.SaveConnectionText, Severity.Error);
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
            // P0 #3 — 서버에서 다시 로드
            if (!await LoadReceiptAsync(_draft.Id, announce: false)) return;   // 못 읽었거나 다른 전표를 골랐으면 고친 표시를 그대로 둔다
        }
        else
        {
            _door.Drop();
            _draft = new DeliveryDraftModel
            {
                Id = Guid.NewGuid().ToString(),
                DocumentType = "매입",
                SalesDate = DateTime.Today,
                ManagerName = "담당자",
                Lines = new List<DeliveryLineModel> { new() { No = 1, IsPlaceholder = true } }
            };
            _receiptDate = DateTime.Today;
            _draft.SalesDate = _receiptDate.Value;
            await EnsureDefaultWarehouseAsync();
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
            "현재 매입명세서를 삭제하고 새 문서로 초기화하시겠습니까?",
            yesText: "삭제",
            cancelText: "취소");

        if (ok == true)
        {
            await DeleteAsync(id);
        }
    }

    /// <summary>
    /// 매입명세서를 삭제하고 신규 상태로 재생성한다.
    /// </summary>
    /// <returns>UI 갱신</returns>
    private async Task DeleteAsync(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            try
            {
                using var resp = await Http.DeleteAsync($"api/purchase/receipts/{Uri.EscapeDataString(id)}");
                if (!resp.IsSuccessStatusCode)
                {
                    // 🔴 20260827작8 W2 — 본문에 연결된 반품전표 번호가 실려 온다. 버리지 않는다.
                    var body = await resp.Content.ReadAsStringAsync();
                    Snackbar.Add(ApiErrorText.Notice("삭제 불가 —", ApiErrorText.ExtractOr(ApiErrorText.DeleteUnknownText, body, (int)resp.StatusCode)),
                        Severity.Error,
                        cfg => { cfg.RequireInteraction = true; cfg.ShowCloseIcon = true; });
                    return;
                }
            }
            catch (Exception ex)
            {
                LinkLog.LogWarning(ex, "매입명세서 삭제의 답을 받지 못했습니다");
                Snackbar.Add(ApiErrorText.DeleteUnknownText, Severity.Error);
                return;
            }
        }

        _draft = new DeliveryDraftModel
        {
            Id = Guid.NewGuid().ToString(),
            DocumentType = "매입",
            SalesDate = DateTime.Today,
            ManagerName = "담당자",
            Lines = new List<DeliveryLineModel> { new() { No = 1, IsPlaceholder = true } }
        };
        _receiptDate = DateTime.Today;
        _draft.SalesDate = _receiptDate.Value;
        await EnsureDefaultWarehouseAsync();
        _isNew = true;
        _selectedLine = null;
        _hasUnsavedChanges = false;
        _status = "Draft";
        RecalculateSummary();
        RefreshWorkflow();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 현재 매입명세서를 반품으로 전환한다 (반품 API 추가 전 스텁).
    /// </summary>
    private async Task ConvertToReturnAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id) || _isNew)
        {
            Snackbar.Add("저장된 매입명세서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        var id = _draft.Id;
        var confirm = await DialogService.ShowMessageBoxAsync(
            "반품 전환", "현재 매입명세서를 반품으로 전환하시겠습니까?",
            yesText: "전환", cancelText: "취소");
        if (confirm != true) return;

        // 🔴 20260825작18 — 전환하면 그 반품서로 데려간다 (사장님 결재).
        //   종전엔 스낵바만 띄우고 끝나, 담당자는 방금 만든 문서의 번호도 위치도 몰랐다.
        //   전환 직후 문서는 매입 품목을 "전량 복사" 한 미완성품이라(100개 입고 중 3개 불량이어도
        //   100개짜리 반품서) 반드시 사람이 수량·사유를 고쳐야 한다. 그 자리로 보내야
        //   확정 버튼이 눈앞에 있고, 목록에서 자기 문서를 찾아 헤맬 일이 없다.
        var (ok, returnId, returnNo, error) = await DeliveryService.ConvertReceiptToReturnAsync(id);
        if (!ok)
        {
            Snackbar.Add(ApiErrorText.Notice("반품으로 전환하지 못했습니다.", error), Severity.Error);
            return;
        }

        Snackbar.Add($"반품 전환 완료 — {returnNo}. 수량·사유를 확인한 뒤 확정해 주세요.", Severity.Success);

        if (!string.IsNullOrWhiteSpace(returnId))
        {
            _hasUnsavedChanges = false;   // 전환은 서버에 이미 커밋됐다 — 이탈 확인창을 띄우지 않는다
            Nav.NavigateTo($"/returns?id={Uri.EscapeDataString(returnId)}");
        }
    }

    /// <summary>
    /// 매입 확정 — 서버 POST /api/purchase/receipts/{id}/confirm 호출.
    /// 서버에서 stock_ledger IN + item_stock 증가 + 월요약 갱신을 원자 트랜잭션으로 처리한다.
    /// </summary>
    private bool _isConfirming;
    private async Task ConfirmAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_isConfirming || _isSaving) return;
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id) || _isNew)
        {
            Snackbar.Add("먼저 매입명세서를 저장해주세요.", Severity.Warning);
            return;
        }
        // 20261230 결함 36 — 확정은 서버에 저장된 줄로 한다. 고친 것이 남아 있으면 먼저 저장하게 한다(반품 확정과 같은 글).
        if (_hasUnsavedChanges)
        {
            Snackbar.Add(ReturnConfirmGuard.UnsavedText, Severity.Warning);
            return;
        }

        var id = _draft.Id;
        var itemCount = _draft.Lines.Count(x => !x.IsPlaceholder);
        var totalQty = _draft.Lines.Where(x => !x.IsPlaceholder).Sum(x => x.Qty);
        var totalAmount = _summary.TotalAmount;

        var confirm = await DialogService.ShowMessageBoxAsync(
            "매입 확정",
            $"공급처: {_draft.SalesCompany}\n문서번호: {_draft.DocumentNumber}\n품목: {itemCount}건 · 수량 {totalQty:N1}\n금액: {totalAmount:N0}원\n\n→ 재고 원장(IN) 기록 + 재고 증가\n→ 거래처 미지급금 증가\n→ 월요약 반영\n\n확정하시겠습니까?",
            yesText: "확정", cancelText: "취소");
        if (confirm != true || _isConfirming) return;

        // 확인 창에서 [취소]하면 위에서 끝난다 — 잠금은 여기부터라 다시 누를 수 있다(결함 36).
        _isConfirming = true;
        try
        {
            var (success, error) = await DeliveryService.ConfirmPurchaseReceiptAsync(id);
            if (!success)
            {
                Snackbar.Add($"매입을 확정하지 못했습니다. {error}", Severity.Error);
                return;
            }

            _status = "Confirmed";
            RefreshWorkflow();
            Snackbar.Add("매입 확정 완료 — 재고에 반영되었습니다.", Severity.Success);
            // 확정하면서 서버가 정한 세금 · 상태를 화면에 담는다.
            await LoadReceiptAsync(id, announce: false);
        }
        finally
        {
            _isConfirming = false;
        }
    }

    /// <summary>브라우저 인쇄 대화상자를 연다.</summary>
    private async Task PrintAsync()
    {
        await PrintPreview.ShowAsync("purchase-receipt", _draft?.Id, "매입명세서");
    }

    /// <summary>
    /// 이메일 발송 다이얼로그를 연다.
    /// </summary>
    private async Task EmailAsync()
    {
        var parameters = new DialogParameters
        {
            ["DocumentType"] = "매입명세서",
            ["DocumentTypeKey"] = "purchase_receipt",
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
            Snackbar.Add("저장된 매입명세서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        // 추후 API 연동 필요: docType 키는 서버 문서 모듈과 맞춰야 한다.
        await DocService.DownloadExcelAsync("purchase-receipt", _draft.Id);
    }

    /// <summary>
    /// PDF 다운로드 요청을 문서 서비스에 위임한다.
    /// </summary>
    /// <returns>다운로드 작업</returns>
    private async Task DownloadPdfAsync()
    {
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id))
        {
            Snackbar.Add("저장된 매입명세서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        // 🔴 W-G1-51 갈래 「옛 /pdf」(대표 §76 · PM 결재 §81) — [인쇄] 미리보기와 같은 전표 인쇄 문 · 같은 종.
        // 종전(#1): await DocService.DownloadPdfAsync("purchase-receipt", _draft.Id);  ← 옛 렌더러(양식 · 스타일 · 워터마크 무시)
        await PrintPreview.DownloadPdfAsync("purchase-receipt", _draft.Id, "매입명세서");
    }

    /// <summary>
    /// 매입명세 목록 다이얼로그를 연다.
    /// </summary>
    /// <returns>다이얼로그 표시</returns>
    private async Task OpenListAsync()
    {
        if (_door.Writing) return;
        var options = new DialogOptions { MaxWidth = MaxWidth.ExtraLarge, FullWidth = true, CloseButton = true };
        var dlg = await DialogService.ShowAsync<PurchaseReceiptList>("매입명세서 목록", options);
        var result = await dlg.Result;
        if (result is null || result.Canceled)
        {
            // 20261230 결함 36 — 목록에서 확정한 것이 지금 연 전표일 수 있다. 고르지 않고 닫아도 다시 읽어 상태와 단추를 맞춘다.
            if (!_isNew && !_hasUnsavedChanges && _status == "Draft" && !string.IsNullOrWhiteSpace(_draft?.Id))
            {
                await LoadReceiptAsync(_draft.Id, announce: false);
            }

            return;
        }

        var receiptId = result.Data as string;
        if (string.IsNullOrWhiteSpace(receiptId)) return;

        await LoadReceiptAsync(receiptId);
    }

    /// <summary>
    /// 서버에서 매입명세서 단건을 읽어 편집 화면(_draft)에 주입한다.
    /// 확정 전표도 열람용으로 로드하되 그리드는 _status 로 읽기전용 처리된다.
    /// </summary>
    private async Task<bool> LoadReceiptAsync(string receiptId, bool announce = true)
    {
        using var open = _door.Open(() => InvokeAsync(StateHasChanged));
        var detail = await DeliveryService.GetPurchaseReceiptDetailAsync(receiptId);
        if (open.Late) return false;
        if (detail is null)
        {
            Snackbar.Add("매입명세서를 불러오지 못했습니다.", Severity.Error);
            return false;
        }

        _itemCache ??= await ItemsApi.GetListAsync() ?? new();
        await EnsureDefaultWarehouseAsync();
        if (open.Late) return false;

        var lines = new List<DeliveryLineModel>();
        var no = 1;
        foreach (var it in detail.Items)
        {
            lines.Add(new DeliveryLineModel
            {
                No = no++,
                ItemId = it.ItemId,
                DeliveryItemId = it.ReceiptItemId,   // 이 전표의 줄 번호 — 고쳐 저장할 때 되돌려 보낸다
                ItemName = it.ItemName,
                Spec = it.Spec ?? string.Empty,
                Unit = string.IsNullOrWhiteSpace(it.Unit) ? "EA" : it.Unit!,
                Quantity = it.Qty,
                UnitPrice = it.UnitPrice,
                TaxType = LineTaxType.OfVoucher(detail.Status, it.VatAmount),
                Warehouse = it.WarehouseId ?? string.Empty,
                IsPlaceholder = false
            }.WithSaved(it.SupplyAmount, it.VatAmount));
        }
        // 편집 편의를 위해 placeholder 한 줄 추가.
        lines.Add(new DeliveryLineModel { No = no, IsPlaceholder = true });

        _draft = new DeliveryDraftModel
        {
            Id = detail.ReceiptId,
            DocumentType = "매입",
            DocumentNumber = detail.ReceiptNo,
            SalesDate = detail.ReceiptDate,
            ManagerName = "담당자",
            PartnerId = detail.PartnerId,
            SalesCompany = detail.PartnerName,
            Memo = detail.Memo,
            Status = detail.Status,
            LinkedPurchaseOrderDocumentNo = detail.SourceDocNo,
            PartnerLocked = detail.PartnerLocked,
            SourceDocNo = detail.SourceDocNo,
            SourcePartnerId = detail.SourcePartnerId,
            Lines = lines
        };
        var aligned = _draft.AlignPartnerToSource(detail.SourcePartnerName);
        _receiptDate = detail.ReceiptDate;
        _status = string.Equals(detail.Status, "confirmed", StringComparison.OrdinalIgnoreCase)
            ? "Confirmed" : "Draft";
        _isNew = false;
        _hasUnsavedChanges = aligned;
        if (aligned) Snackbar.Add("발주서의 업체와 달라 맞췄습니다. 단가를 확인하고 저장해 주세요.", Severity.Warning);
        _selectedLine = null;

        // 라인별 Warehouse 가 비어 있으면 헤더 기본 창고로 채우는 건 편집 시 적용.
        RecalculateSummary();
        RefreshWorkflow();

        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, aligned);
            TabService.UpdateSubTitle(tabId, _draft.SalesCompany);
        }

        if (announce) Snackbar.Add($"[{detail.ReceiptNo}] 불러왔습니다.", Severity.Info);
        await InvokeAsync(StateHasChanged);
        return true;
    }

    /// <summary>
    /// 매입 문맥으로 브레드크럼을 재구성한다.
    /// </summary>
    /// <returns>반환값 없음</returns>
    private void RefreshWorkflow()
    {
        if (_draft is null)
        {
            return;
        }

        _workflowSteps = DeliveryWorkflowFactory.Build("매입", _draft);
    }

    /// <summary>
    /// 라인 합계를 요약 모델에 반영한다.
    /// </summary>
    /// <returns>반환값 없음</returns>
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
    /// <returns>반환값 없음</returns>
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
/// api/purchase/receipts POST 본문(Application 의 CreateReceiptRequest 와 동일 필드)을 Web 프로젝트에서 직렬화하기 위한 DTO.
/// </summary>
public sealed class PurchaseReceiptCreateJsonRequest
{
    // 연동 발주 Id(없으면 직접 입고)
    [JsonPropertyName("poId")]
    public string? PoId { get; set; }

    // 새 전표마다 하나인 저장 번호 — 같은 저장이 두 번 가도 한 장만 남는다
    [JsonPropertyName("saveKey")]
    public string? SaveKey { get; set; }

    // 공급처 Id
    [JsonPropertyName("partnerId")]
    public string PartnerId { get; set; } = string.Empty;

    // 입고일
    [JsonPropertyName("receiptDate")]
    public DateTime ReceiptDate { get; set; }

    // 비고
    [JsonPropertyName("memo")]
    public string? Memo { get; set; }

    // 입고 라인 목록
    [JsonPropertyName("items")]
    public List<PurchaseReceiptCreateItemJson> Items { get; set; } = new();
}

/// <summary>
/// 입고 라인 항목 JSON DTO(CreateReceiptItemRequest 대응).
/// </summary>
public sealed class PurchaseReceiptCreateItemJson
{
    // 고쳐 저장할 때만 쓰는 줄 번호(불러올 때 받은 값)
    [JsonPropertyName("receiptItemId")]
    public string? ReceiptItemId { get; set; }

    // 발주 라인 Id(직접 입고 시 null)
    [JsonPropertyName("poItemId")]
    public string? PoItemId { get; set; }

    // 품목 Id
    [JsonPropertyName("itemId")]
    public string ItemId { get; set; } = string.Empty;

    // 입고 창고 Id
    [JsonPropertyName("warehouseId")]
    public string WarehouseId { get; set; } = string.Empty;

    // 입고 수량
    [JsonPropertyName("qty")]
    public decimal Qty { get; set; }

    // 단가
    [JsonPropertyName("unitPrice")]
    public decimal UnitPrice { get; set; }

    // 공급가액
    [JsonPropertyName("supplyAmount")]
    public decimal SupplyAmount { get; set; }

    // 부가세
    [JsonPropertyName("vatAmount")]
    public decimal VatAmount { get; set; }
}

/// <summary>
/// 매입명세 생성 응답(본문은 { "id": "..." } 형태).
/// </summary>
public sealed class PurchaseReceiptCreateJsonResponse
{
    // 생성된 매입명세 Id
    [JsonPropertyName("id")]
    public string? Id { get; set; }
}
