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

    // 🔴 2026-11-29 CTO 전결 3 ⓓ — api/warehouses 응답 한 줄(매입명세서 화면과 같은 꼴 · 저장 때만 쓰므로 캐시 필드 0).
    private sealed class WarehouseSimple
    {
        [JsonPropertyName("warehouseId")] public string WarehouseId { get; set; } = string.Empty;
        [JsonPropertyName("whCode")] public string WhCode { get; set; } = string.Empty;
        [JsonPropertyName("whName")] public string WhName { get; set; } = string.Empty;
        [JsonPropertyName("isActive")] public bool IsActive { get; set; }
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

    /// <summary>
    /// 초기 진입 시 신규 발주 초안을 구성한다.
    /// </summary>
    /// <returns>초기화 작업</returns>
    protected override async Task OnInitializedAsync()
    {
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
        if (_draft is null)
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
        if (_draft is null) return;
        _draft.Id = Guid.NewGuid().ToString();
        _draft.DocumentNumber = null;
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

    // 🔴 2026-11-29 §16 고침 3 (PR #1058) — 저장 단추 재진입 막음. 두 클릭 = POST 2건 = 중복 전표였다.
    //   발주는 매입전환의 머리라 중복 전표가 그대로 중복 매입·중복 재고로 이어진다(헌법 #20).
    //   매입명세서와 같은 꼴로 닫는다 — 확정 단추 _isConfirming(매입 ConfirmAsync) 꼴: 필드 + Disabled + try/finally.
    private bool _isSaving;

    /// <summary>
    /// 발주를 저장한다. 서버 PurchaseController POST 가 성공하면 Id 를 반영하고, 실패 시 로컬 채번 스텁으로 폴백한다.
    /// </summary>
    /// <returns>HTTP 또는 스텁 처리</returns>
    private async Task SaveAsync()
    {
        // 🔴 §16 고침 3 ① — 두 번째 클릭은 여기서 돌아간다(확정 단추 if (_isConfirming) return; 과 같은 꼴).
        if (_isSaving) return;
        _isSaving = true;
        try
        {
            // 단추가 바로 회색으로 보이게 한 번 그린다 — 확인창 await 전에 막혀야 확인창이 뜨는 사이 다시 눌리지 않는다.
            await InvokeAsync(StateHasChanged);

            if (_draft is null)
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

            // 🔴 2026-11-29 CTO 전결 3 ⓓ (PR #1058 고침 2) — 발주도 [복사] 가 있어 같은 꼴로 걸린다(전결 3 §0).
            //   발주 화면에는 창고 칸이 없어 화면에서 새로 만든 발주는 창고가 null 이라 무사하지만,
            //   레거시 이관 자료(purchase_order_items.warehouse_id)와 API 로 들어온 발주는 옛 창고를 물고 있다.
            //   옮겨 온 고객이 그 창고를 쉬게 하면 복사 저장이 막힌다 → 줄에 창고가 하나라도 있을 때만 목록을 1회 읽는다.
            //   발주는 재고를 만들지 않고 입고 때 서버가 품목 기본창고로 채우므로(PurchaseService) 쉬는 줄은 null 로 둔다
            //   = 화면에서 새로 만든 발주와 같은 길. 확인창을 띄우지 않는 까닭 = 바꿔도 재고·원장에 아무 일이 없다.
            var activeWarehouseIds = new List<string>();
            if (lines.Any(x => !string.IsNullOrWhiteSpace(x.Warehouse)))
            {
                try
                {
                    var rows = await Http.GetFromJsonAsync<List<WarehouseSimple>>("api/warehouses");
                    activeWarehouseIds = (rows ?? new List<WarehouseSimple>())
                        .Where(x => x.IsActive).Select(x => x.WarehouseId).ToList();
                }
                catch (Exception)
                {
                    // 빈 catch 금지(헌법 #15) · 목록을 못 읽으면 줄 값을 그대로 보내고 판정은 서버에 맡긴다.
                    //   빈 목록을 「전부 쉬는 창고」 로 읽으면 멀쩡한 줄까지 지운다(DocumentLineWarehouseRule 주석).
                    Snackbar.Add("창고 목록을 읽지 못했습니다. 줄에 입력된 창고 그대로 저장을 시도합니다.", Severity.Warning);
                }
            }

            var request = new PurchaseOrderCreateJsonRequest
            {
                PartnerId = _draft.PartnerId!,
                EmployeeId = null,
                PoDate = _draft.SalesDate,
                ExpectedDate = _deliveryDueDate,
                Memo = _draft.Memo,
                // ⬛ 낡음 (2026-11-29 전결 3 ⓓ): Items = lines.Select(static x => new PurchaseOrderCreateItemJson
                //   활성 창고 목록을 품으므로 static 람다로는 둘 수 없다(그 밖 손 0).
                Items = lines.Select(x => new PurchaseOrderCreateItemJson
                {
                    ItemId = x.ItemId,
                    OrderedQty = x.Qty,
                    UnitPrice = x.UnitPrice,
                    SupplyAmount = x.Amount,
                    VatAmount = x.VatAmount,
                    // ⬛ 낡음 (2026-11-29 전결 3 ⓓ): WarehouseId = string.IsNullOrWhiteSpace(x.Warehouse) ? null : x.Warehouse
                    WarehouseId = DocumentLineWarehouseRule.Resolve(x.Warehouse, null, activeWarehouseIds)
                }).ToList()
            };

            try
            {
                // 🔴 2026-11-29 §17 고침 4 ① (PR #1058 · [4] 재확인 P1-A) — 저장도 멱등키를 보낸다(매입명세서와 짝).
                //   ⬛ 낡음: using var resp = await Http.PostAsJsonAsync("api/purchase/orders", request);
                //   까닭 — 응답만 잃으면 화면엔 「저장하지 못했습니다」 가 뜨고 _isSaving 은 이미 풀려 있어
                //   다시 누르면 발주 2장 = 중복 매입·중복 재고로 이어진다(헌법 #20).
                //   키 = "po-save-" + 초안 Id. 머리말을 붙이는 까닭은 멱등 캐시 열쇠가 (회사, 키) 뿐이어서
                //   (uk_tenant_key) 다른 길이 같은 Id 를 생 키로 쓰면 겹치기 때문이다. 머리말 8자 = 최소 길이 충족.
                using var content = JsonContent.Create(request);
                using var req = new HttpRequestMessage(HttpMethod.Post, "api/purchase/orders") { Content = content };
                // 🔴 2026-11-29 §18 고침 5 ⑤ (PR #1058 · [3-V] V-4 · 헌법 #23) — 헤더가 실렸는지 **확인한다**(매입명세서와 짝).
                //   ⬛ 낡음: req.Headers.TryAddWithoutValidation("Idempotency-Key", "po-save-" + _draft.Id);  ← 반환값 버림
                //   까닭 — 못 실으면 서버가 키 없는 요청으로 보고 400 「'Idempotency-Key' 헤더가 필요합니다」 를
                //   돌려주고, ApiErrorText 가 그 문장을 맨 먼저 꺼내 고객 화면에 개발 용어가 그대로 뜬다.
                if (!req.Headers.TryAddWithoutValidation("Idempotency-Key", "po-save-" + _draft.Id))
                {
                    Snackbar.Add("지금은 저장을 보낼 수 없습니다. 화면을 새로 열고 다시 저장해 주세요.", Severity.Error);
                    return;
                }

                using var resp = await Http.SendAsync(req);
                // 성공 시 Created 이며 본문에 id 가 온다.
                if (resp.IsSuccessStatusCode)
                {
                    var body = await resp.Content.ReadFromJsonAsync<PurchaseOrderCreateJsonResponse>();
                    if (!string.IsNullOrWhiteSpace(body?.Id))
                    {
                        _draft.Id = body.Id;
                    }

                    _draft.DocumentNumber ??= $"발-{_draft.SalesDate:yyyyMMdd}-API"; // WO-11 한글 prefix
                    _isNew = false;
                    _hasUnsavedChanges = false;
                    _status = "Draft";
                    if (TabService.ActiveTabId is { } tabId)
                    {
                        TabService.SetTabDirty(tabId, false);
                        TabService.UpdateSubTitle(tabId, _draft.SalesCompany);
                    }

                    Snackbar.Add("발주서가 서버에 저장되었습니다.", Severity.Success);
                    return;
                }

                // 봉합 (2026-06-22, 13차 축5 P1 저장실패 위장): 종전엔 비-2xx 응답에도 fall-through 하여
                //   가짜 채번('발-...-001') + dirty 해제 + "로컬 채번으로 저장 상태를 표시" 안내로 서버 미저장을
                //   저장 성공처럼 위장했다(헌법 #15 silent·#20 매입흐름·#33 가짜성공 3중 저촉). 탭을 닫으면
                //   입력이 영구 유실됐다. 실패는 정직하게 — dirty 유지(SetTabDirty 안 함)·_status 미변경·Error
                //   표시·return 으로 사용자가 재시도하게 한다. 가짜 채번 제거.
                // 🔴 2026-11-29 CTO 전결 3 ⓒ (PR #1058 고침 2) — 서버 문장을 버리지 않는다(매입명세서와 짝 · 삭제 길 선례).
                // ⬛ 낡음: Snackbar.Add($"발주서 저장 실패 (응답 {(int)resp.StatusCode}). 저장되지 않았습니다. 다시 시도해주세요.", Severity.Error);
                // 🔴 2026-11-29 §18 고침 5 ③ (PR #1058 · [4] 재확인 P2-NEW · [3-V] V-1) — 409 는 「이미 저장되었습니다」 다.
                //   장면 — 저장이 서버에는 들어갔는데 응답만 잃었다 → 화면은 「저장하지 못했습니다」 → 사용자가 줄을
                //   고쳐 다시 저장 → 같은 키 + 다른 본문 → 409. 미들웨어 문안의 「새 요청으로 다시 시도해주세요」 를
                //   따르는 손은 [복사](새 Guid = 새 키) 뿐이고, 그러면 **둘째 전표가 생긴다** = 고침 4 ①이 막으려던
                //   바로 그 사고다. 미들웨어 문안은 다른 입구도 쓰므로 손대지 않고 화면에서 받아 갈라 준다.
                if (resp.StatusCode == System.Net.HttpStatusCode.Conflict)
                {
                    Snackbar.Add(
                        "이 발주서는 이미 저장되었습니다. 발주서 목록에서 저장된 내용을 확인한 뒤 고쳐 주세요.",
                        Severity.Info);
                    return;
                }

                var failBody = await resp.Content.ReadAsStringAsync();
                Snackbar.Add($"발주서를 저장하지 못했습니다. {ApiErrorText.Extract(failBody, (int)resp.StatusCode)}", Severity.Error);
                return;
            }
            catch (Exception ex)
            {
                // 네트워크·직렬화 오류도 동일 — 저장 실패를 위장하지 않는다. dirty 유지로 입력 보존.
                Snackbar.Add($"발주서 저장 실패: {ex.Message}. 저장되지 않았습니다. 다시 시도해주세요.", Severity.Error);
            }
        }
        finally
        {
            // 🔴 §16 고침 3 ② — 성공 · 저장할 줄 0 · 공급처 없음 · 단가 0 · 문닫은 상황(400) · 예외,
            //   어느 길로 나가도 여기를 지나므로 단추가 막힌 채 굳지 않는다(지시서 §16 ② · 헌법 #20).
            _isSaving = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    /// <summary>
    /// 편집을 취소하고 신규이면 초기화, 기존이면 재로드한다.
    /// </summary>
    /// <returns>비동기 작업</returns>
    private async Task CancelAsync()
    {
        if (!_isNew && _draft is not null && !string.IsNullOrWhiteSpace(_draft.Id))
        {
            // P0 #2 — 서버에서 다시 로드 (취소 시 편집 내용 폐기 + draft 복원)
            await ReloadOrderFromServerAsync(_draft.Id);
        }
        else
        {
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

    // P0 #2 — 발주서 단건 상세 조회 후 _draft 복원
    private async Task ReloadOrderFromServerAsync(string poId)
    {
        try
        {
            var detail = await Http.GetFromJsonAsync<PurchaseOrderDetailResponse>($"api/purchase/orders/{poId}");
            if (detail is null) return;

            _draft = new DeliveryDraftModel
            {
                Id = detail.PoId,
                DocumentNumber = detail.PoNo,
                DocumentType = "발주",
                SalesDate = detail.PoDate,
                PartnerId = detail.PartnerId,
                SalesCompany = detail.PartnerName,
                ManagerName = "담당자",
                Status = detail.Status,
                Lines = detail.Items.Select((it, idx) => new DeliveryLineModel
                {
                    No = idx + 1,
                    ItemId = it.ItemId,
                    ItemName = it.ItemName,
                    Spec = it.Spec ?? string.Empty,
                    Unit = it.Unit ?? "EA",
                    Quantity = it.Qty,
                    UnitPrice = it.UnitPrice
                }).ToList()
            };
            _deliveryDueDate = detail.ExpectedDate;
            _status = detail.Status;
            RecalculateSummary();
            RefreshWorkflow();
        }
        catch (Exception ex)
        {
            Snackbar.Add($"발주서 재로드 실패: {ex.Message}", Severity.Warning);
        }
    }

    private class PurchaseOrderDetailResponse
    {
        [JsonPropertyName("poId")] public string PoId { get; set; } = string.Empty;
        [JsonPropertyName("poNo")] public string PoNo { get; set; } = string.Empty;
        [JsonPropertyName("poDate")] public DateTime PoDate { get; set; }
        [JsonPropertyName("expectedDate")] public DateTime? ExpectedDate { get; set; }
        [JsonPropertyName("partnerId")] public string PartnerId { get; set; } = string.Empty;
        [JsonPropertyName("partnerName")] public string PartnerName { get; set; } = string.Empty;
        [JsonPropertyName("status")] public string Status { get; set; } = "Draft";
        [JsonPropertyName("items")] public List<PurchaseOrderDetailItem> Items { get; set; } = new();
    }

    private class PurchaseOrderDetailItem
    {
        [JsonPropertyName("itemId")] public string ItemId { get; set; } = string.Empty;
        [JsonPropertyName("itemName")] public string ItemName { get; set; } = string.Empty;
        [JsonPropertyName("spec")] public string? Spec { get; set; }
        [JsonPropertyName("unit")] public string? Unit { get; set; }
        [JsonPropertyName("qty")] public decimal Qty { get; set; }
        [JsonPropertyName("unitPrice")] public decimal UnitPrice { get; set; }
        [JsonPropertyName("supplyAmount")] public decimal SupplyAmount { get; set; }
        [JsonPropertyName("vatAmount")] public decimal VatAmount { get; set; }
    }

    /// <summary>
    /// 삭제 확인 후 초기화한다.
    /// </summary>
    /// <returns>다이얼로그 처리</returns>
    private async Task DeleteConfirmAsync()
    {
        var ok = await DialogService.ShowMessageBoxAsync(
            "삭제 확인",
            "현재 발주서를 삭제하고 새 문서로 초기화하시겠습니까?",
            yesText: "삭제",
            cancelText: "취소");

        if (ok == true)
        {
            await DeleteAsync();
        }
    }

    /// <summary>
    /// 발주서를 삭제하고 신규 상태로 재생성한다.
    /// </summary>
    /// <returns>UI 갱신</returns>
    private async Task DeleteAsync()
    {
        if (!_isNew && _draft is not null && !string.IsNullOrWhiteSpace(_draft.Id))
        {
            try
            {
                using var resp = await Http.DeleteAsync($"api/purchase/orders/{Uri.EscapeDataString(_draft.Id)}");
                if (!resp.IsSuccessStatusCode)
                {
                    // 🔴 20260827작8 W2 — 종전엔 본문을 버리고 "삭제에 실패했습니다" 로 덮어썼다.
                    //    서버는 어느 매입전표 때문에 막혔는지 번호까지 담아 보내는데
                    //    그게 사장님께 도달하지 못했다 (1.3.28 실측 반려).
                    var body = await resp.Content.ReadAsStringAsync();
                    Snackbar.Add($"삭제 불가 — {ApiErrorText.Extract(body, (int)resp.StatusCode)}",
                        Severity.Error,
                        cfg => { cfg.RequireInteraction = true; cfg.ShowCloseIcon = true; });
                    return;
                }
            }
            catch (Exception ex)
            {
                Snackbar.Add($"삭제 중 오류: {ex.Message}", Severity.Error);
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
            var result = await DeliveryService.ConvertOrderToReceiptAsync(_draft.Id);
            if (result is null)
            {
                Snackbar.Add("매입전환에 실패했습니다.", Severity.Error);
                return;
            }

            Snackbar.Add($"매입명세서 {result.ReceiptNo} 가 생성되었습니다.", Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add($"매입전환 중 오류: {ex.Message}", Severity.Error);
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
    private async Task LoadOrderAsync(string poId)
    {
        var detail = await DeliveryService.GetPurchaseOrderDetailAsync(poId);
        if (detail is null)
        {
            Snackbar.Add("발주서를 불러오지 못했습니다.", Severity.Error);
            return;
        }

        _itemCache ??= await ItemsApi.GetListAsync() ?? new();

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
                Quantity = it.OrderedQty,
                UnitPrice = it.UnitPrice,
                Warehouse = it.WarehouseId ?? string.Empty,
                IsPlaceholder = false
            });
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
        _status = detail.Status?.ToLowerInvariant() switch
        {
            "confirmed" => "Confirmed",
            "partial"   => "Partial",
            "closed"    => "Closed",
            "cancelled" => "Cancelled",
            _           => "Draft"
        };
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

        Snackbar.Add($"[{detail.PoNo}] 불러왔습니다.", Severity.Info);
        await InvokeAsync(StateHasChanged);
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
