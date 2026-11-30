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

    // 🔴 2026-11-29 §20 고침 7 ④ (PR #1058 · [3-V] 고침 6 W-6) — 머리 입고창고가 **사람이 고른 값인가, 화면이
    //   맞춰 둔 값인가**. 거짓이면 사람이 고른 값이다.
    //   왜 필요한가 — 종전에는 「고른 창고가 쉬게 됐으면」 화면이 MAIN(없으면 활성 첫 줄)을 **말없이** 세웠다.
    //   줄 창고가 전부 빈 꼴에서는 쉬는 줄 수가 0 이라(빈 칸은 세지 않는다) 확인창이 **안 뜨고**, 다음 저장이
    //   **사람이 고르지 않은 창고**로 들어가 확정 때 재고 원장(IN)에 쌓였다. 원장은 INSERT ONLY(헌법 #3)라
    //   되돌릴 길이 없고, 제안 → 사람 확정(반자동)도 아니다.
    //   ⇒ 맞춰 둔 값이면 ⓐ 그 자리에서 알리고 ⓑ 저장 전에 **확인창으로 확정받는다**(쉬는 줄이 0 이어도).
    private bool _headerWarehouseAutoSet;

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
        // 🔴 2026-11-29 §18 고침 5 ⑥ (PR #1058 · [4] 재확인 P2-A 꼴②) — 머리값이 「아직 쓸 수 있나」 까지 본다.
        //   ⬛ 낡음: if (_warehouses.Count > 0 && !string.IsNullOrWhiteSpace(_headerWarehouseId)) return;
        //   까닭 — 머리값이 비어 있지 않으면 그대로 돌아갔다. 그래서 목록이 새로 와도 그 머리 창고가 쉬게 된 것을
        //   다시 재지 않고, 쉬는 Id 가 그대로 나가 서버 400 이 됐다(후9 검사 = 회사 + 활성).
        if (_warehouses.Count > 0
            && !string.IsNullOrWhiteSpace(_headerWarehouseId)
            && _warehouses.Any(x => x.IsActive
                && string.Equals(x.WarehouseId, _headerWarehouseId, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        // 목록을 못 읽었는지를 기억한다 — 못 읽은 것과 「쉬는 창고뿐」 은 사용자가 할 일이 다르다.
        var listUnread = false;
        try
        {
            _warehouses = await Http.GetFromJsonAsync<List<WarehouseSimple>>("api/warehouses") ?? new();
        }
        catch (Exception ex)
        {
            // 🔴 2026-11-29 §17 고침 4 ④ (PR #1058 · [4] 재확인 P2-B · 헌법 #15) — 조용한 catch 를 닫는다.
            //   ⬛ 낡음: catch (Exception) { _warehouses = new(); }  ← 로그 0 · 안내 0.
            //   목록을 못 읽으면 머리 입고창고가 빈 칸이 되고 저장은 「모든 라인에 입고창고 Id 가 필요합니다」 로
            //   막히는데, 사용자는 창고 목록이 안 왔다는 사실조차 몰랐다. 발주 쪽(고침 2 ⓓ)과 같은 결로 알린다.
            _logger.LogWarning(ex, "매입명세서: 창고 목록 읽기 실패 — 머리 입고창고 기본값을 정하지 못했다");
            _warehouses = new();
            listUnread = true;
            Snackbar.Add("창고 목록을 읽지 못했습니다. 잠시 뒤 화면을 새로 열거나, 위쪽 입고창고를 직접 고른 뒤 저장해 주세요.", Severity.Warning);
        }

        // 🔴 2026-11-29 §17 고침 4 ③ (PR #1058 · [4] 재확인 P2-A) — 머리 입고창고 대안을 활성 목록에서만 고른다.
        //   ⬛ 낡음: ?? _warehouses.FirstOrDefault();
        //   까닭 — 마지막 대안이 활성을 보지 않아 쉬는 창고가 머리값이 될 수 있었다. 후9 서버 검사는 「회사 + 활성」
        //   이라 그 값은 400 이 되고, 화면 콤보에는 활성만 담겨 그 전표 안에서 바로잡을 길이 0 이었다 = 결함 1 의
        //   막다른 길이 되돌아온다. 이 메서드는 머리값이 빌 때마다 다시 불려 목록을 새로 읽으므로(호출 4자리)
        //   세션 중에 창고가 쉬게 된 경우도 다음 동작에서 다시 잰다.
        // 🔴 2026-11-29 §21 고침 8 ⑤ ([3-V] 고침 7 N-6 · PM 가름) — 갈아끼운 길만 묻기 위해 **먼저 있던 값**을 기억한다.
        var previousHeader = _headerWarehouseId;

        var mainWh = _warehouses.FirstOrDefault(x => x.IsActive && (x.WhCode == "MAIN" || x.WhCode == "WH-MAIN"))
                     ?? _warehouses.FirstOrDefault(x => x.IsActive);
        _headerWarehouseId = mainWh?.WarehouseId ?? string.Empty;

        // 🔴 2026-11-29 §21 고침 8 ⑤ ([3-V] 고침 7 N-6 · PM 가름) — **처음 세운 기본값은 묻지 않는다.**
        //   ⬛ 고침 7 의 꼴(보존): `_headerWarehouseAutoSet = mainWh is not null;`
        //      — 「이 값은 화면이 맞춰 둔 값이다(사람이 고른 값이 아니다). 저장 전에 확인창으로 묻는다.」
        //   까닭 — 이 메서드는 `OnInitializedAsync`(235줄)에서 불리므로 **새 전표를 열 때마다** 표시가 서고,
        //   사람이 콤보를 건드리지 않는 **평상 길(거의 전부)** 에서 **전표마다 첫 저장에 확인창**이 떴다.
        //   🔴 같은 차수에서 스모크 통과 안내를 「20번 → 1번」 으로 줄인 까닭이 「안내가 많으면 사람이 안 읽는다」
        //   였는데 그 까닭이 확인창에는 적용되지 않았다 ⇒ 정작 **갈아끼운 위험 장면**에서 읽지 않고 누른다.
        //   「쓰기가 겁나 쉬웠다」(히트판이 이긴 까닭) 와도 부딪힌다.
        //   ⇒ 묻는 자리를 **사람이 고른(화면에 서 있던) 값을 바꾼 자리**로 좁힌다. 빈 칸 → 기본값은 「바꾼 것」이
        //     아니다. 문구의 세 장면 가름(505 ~ 549줄)은 **그대로 두고 뜨는 조건만** 좁혔다.
        //   🔴 좁혀도 원장이 열리지 않는 근거 — ⓐ 쉬는 창고를 산 창고로 **갈아끼우는** 두 길은 그대로 묻는다
        //     (여기: 먼저 값이 있었고 달라진 때 · `ReloadWarehousesAsync` 182줄: 늘 묻는다) ⓑ 목록을 못 읽은
        //     빈 꼴은 `mainWh` 가 null 이라 머리값이 빈 칸이고, 저장이 492줄 「입고창고를 먼저 골라 주세요」 로
        //     따로 막힌다 ⓒ 쉬는 창고가 **줄**에 있으면 `inactiveLineCount > 0` 로 여전히 묻는다.
        _headerWarehouseAutoSet = mainWh is not null
            && !string.IsNullOrWhiteSpace(previousHeader)
            && !string.Equals(previousHeader, mainWh.WarehouseId, StringComparison.OrdinalIgnoreCase);

        // 🔴 쓸 수 있는 창고가 0 이면 조용히 끝내지 않는다 — 무엇을 해야 하는지 알린다(막다른 길 금지).
        //   목록을 못 읽은 경우는 위에서 이미 알렸으므로 두 번 알리지 않는다.
        if (mainWh is null && !listUnread)
        {
            Snackbar.Add(
                _warehouses.Count == 0
                    ? "입고할 창고가 아직 없습니다. 재고관리 → 창고 관리에서 창고를 먼저 등록해 주세요."
                    : "지금 쓸 수 있는 입고창고가 없습니다. 재고관리 → 창고 관리에서 창고 하나를 사용으로 바꾼 뒤 다시 저장해 주세요.",
                Severity.Warning);
        }
    }

    /// <summary>
    /// 🔴 2026-11-29 §18 고침 5 ⑥ — 창고 목록을 서버에서 <b>다시</b> 읽는다([4] 재확인 P2-A 꼴②).
    /// </summary>
    /// <remarks>
    /// 꼴② — 전표를 열어 둔 사이 머리 입고창고가 「쉬는 창고」 가 되면, 캐시에는 아직 활성으로 남아 있어 화면은
    /// 그 Id 를 계속 내보내고 서버는 후9 검사(회사 + 활성)로 400 을 돌려준다. 콤보에도 낡은 목록이 담겨
    /// <b>다시 골라도 또 400</b> = F5 로만 풀리는 막다른 길이었다. 그래서 저장이 거절되면 목록을 새로 읽는다.
    /// 사람이 고른 창고가 아직 살아 있으면 그 선택을 돌려준다 — 반자동(제안은 하되 사람 선택을 덮지 않는다).
    /// </remarks>
    /// <remarks>
    /// 🔴 2026-11-29 §19 고침 6 ⑤·⑧ ([4] 고침 5 재확인 P2-C · [3-V] V-4) — <b>먼저 비우지 않는다.</b>
    /// <para>⬛ 낡음(고침 5 ⑥ 의 몸통 · 줄 지움 0 으로 여기 보존):</para>
    /// <code>
    ///   var chosen = _headerWarehouseId;
    ///   _warehouses = new();                      // ← 먼저 비웠다
    ///   _headerWarehouseId = string.Empty;
    ///   await EnsureDefaultWarehouseAsync();      // ← 여기서 실패하면 빈 목록이 그대로 남는다
    ///   if (!string.IsNullOrWhiteSpace(chosen) &amp;&amp; _warehouses.Any(x => x.IsActive &amp;&amp; …)) _headerWarehouseId = chosen;
    /// </code>
    /// 🔴 <b>왜 회귀였나</b> — 저장 실패가 망·세션 탓이면(EVF 장애 영역의 기본 꼴 · 헌법 #27) 바로 뒤의
    /// <c>api/warehouses</c> 재읽기도 함께 실패한다. 그러면 목록은 <b>빈 채</b>로 남고 되돌리기 조건
    /// (<c>_warehouses.Any(…)</c>)이 빈 목록이라 거짓이어서 <b>사람이 고른 머리 입고창고가 조용히 지워지고
    /// 콤보가 텅 빈다</b> = 고를 길 0. 고침 전에는 목록이 살아 있어 다시 누르면 됐다.
    /// ⇒ ⓐ 새로 읽어 <b>성공했을 때만</b> 갈아 끼우고 ⓑ 실패하면 <b>쓰던 목록·선택을 그대로 둔다</b>.
    /// 안내도 겹치지 않게, 실패는 「저장하지 못했습니다」 한 줄에 맡기고 여기서는 로그만 남긴다(헌법 #15).
    /// </remarks>
    private async Task ReloadWarehousesAsync()
    {
        var chosen = _headerWarehouseId;

        List<WarehouseSimple>? fresh;
        try
        {
            fresh = await Http.GetFromJsonAsync<List<WarehouseSimple>>("api/warehouses");
        }
        catch (Exception ex)
        {
            // 🔴 못 읽었으면 아무것도 바꾸지 않는다 — 쓰던 목록이 살아 있어야 다시 고르고 다시 누를 수 있다.
            _logger.LogWarning(ex, "매입명세서: 창고 목록 재읽기 실패 — 쓰던 목록·선택을 그대로 둔다");
            return;
        }

        if (fresh is null)
        {
            _logger.LogWarning("매입명세서: 창고 목록 재읽기가 빈 응답 — 쓰던 목록·선택을 그대로 둔다");
            return;
        }

        // 여기서부터는 읽기가 성공했다 = 서버가 말하는 현재 목록이다. 이제 갈아 끼운다.
        _warehouses = fresh;

        // 사람이 고른 창고가 아직 쓸 수 있으면 그 선택을 돌려준다 — 반자동(제안은 하되 사람 선택을 덮지 않는다).
        if (!string.IsNullOrWhiteSpace(chosen)
            && _warehouses.Any(x => x.IsActive
                && string.Equals(x.WarehouseId, chosen, StringComparison.OrdinalIgnoreCase)))
        {
            _headerWarehouseId = chosen;
            // 🔴 §20 고침 7 ④ — 사람이 고른 값을 그대로 돌려줬다 = 맞춰 둔 값이 아니다.
            _headerWarehouseAutoSet = false;
            return;
        }

        // 고른 창고가 정말 쉬게 됐다(= 서버 목록으로 확인) → 활성 가운데서 머리값을 다시 세운다.
        var mainWh = _warehouses.FirstOrDefault(x => x.IsActive && (x.WhCode == "MAIN" || x.WhCode == "WH-MAIN"))
                     ?? _warehouses.FirstOrDefault(x => x.IsActive);
        _headerWarehouseId = mainWh?.WarehouseId ?? string.Empty;

        // 🔴 2026-11-29 §20 고침 7 ④ ([3-V] 고침 6 W-6) — **말없이 갈아끼우지 않는다.**
        //   ⬛ 고침 6 까지의 꼴(보존): 바로 위 두 줄만 있고 사람에게 알리는 자리도, 확정받는 자리도 없었다.
        //   여기서 알리고, 저장 전 확인창에서 한 번 더 확정받는다(아래 _headerWarehouseAutoSet 쓰는 자리).
        _headerWarehouseAutoSet = mainWh is not null;
        if (mainWh is not null)
        {
            var movedTo = string.IsNullOrWhiteSpace(mainWh.WhName) ? mainWh.WarehouseId : mainWh.WhName;
            Snackbar.Add(
                $"고르셨던 입고창고를 지금 쓸 수 없어 「{movedTo}」(으)로 맞춰 두었습니다. "
                + "그대로 저장하시려면 저장할 때 한 번 더 확인해 주시고, 다른 창고로 하시려면 위쪽 입고창고에서 골라 주세요.",
                Severity.Warning);
        }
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
    /// 초기 진입 시 신규 매입명세 초안을 구성한다.
    /// </summary>
    /// <returns>초기화 작업</returns>
    protected override async Task OnInitializedAsync()
    {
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
        // 🔴 §20 고침 7 ④ — 사람이 직접 골랐다 = 더 묻지 않는다.
        _headerWarehouseAutoSet = false;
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

    // 🔴 2026-11-29 §16 고침 3 (PR #1058) — 저장 단추 재진입 막음. 두 클릭 = POST 2건 = 중복 전표였다.
    //   매입은 확정 때 재고에 반영되고(헌법 #20) 수정 API 가 없어 중복 전표를 되돌리기 어렵다.
    //   고침 2 가 넣은 확인창의 await 로 두 클릭 사이 창이 더 커졌다(지시서 §16 ①).
    //   확정 단추 _isConfirming(ConfirmAsync) 과 같은 꼴 — 필드 + 단추 Disabled + try/finally.
    private bool _isSaving;

    /// <summary>
    /// 매입명세를 저장한다. PurchaseService 는 Web 프로젝트에 DI 되지 않으므로 HttpClient 로 동일 계약을 호출한다.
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

            // 🔴 2026-11-29 CTO 전결 3 ⓑ (PR #1058 고침 2) — [복사] · 불러온 전표 다시 저장 길을 여기서 닫는다.
            //   후9 가 서버 W5 를 「회사 + 활성 창고만」 으로 좁혔는데, 복사는 줄 창고를 그대로 물고 와 쉬게 한 창고가
            //   나가 400 이 됐고 화면에는 줄 창고 칸도 줄 지우는 손도 없어 그 문서 안에서 풀 길이 0 이었다(전결 3 §0).
            //   창고 콤보박스는 활성만 받으므로(api/warehouses) 화면이 「쉬는 창고인지」 를 스스로 안다.
            var activeWarehouseIds = _warehouses.Where(x => x.IsActive).Select(x => x.WarehouseId).ToList();

            // 각 라인은 서버에서 WarehouseId 필수이므로 라인 또는 헤더 기본값이 있어야 한다.
            foreach (var line in lines)
            {
                // ⬛ 낡음 (2026-11-29 전결 3 ⓑ) — 줄 창고가 쉬는 창고여도 그대로 통과시켜 서버에서 400 이 됐다.
                //    var wh = string.IsNullOrWhiteSpace(line.Warehouse) ? _headerWarehouseId : line.Warehouse;
                var wh = DocumentLineWarehouseRule.Resolve(line.Warehouse, _headerWarehouseId, activeWarehouseIds);
                if (string.IsNullOrWhiteSpace(wh))
                {
                    // 🔴 2026-11-29 §20 고침 7 ⑤ⓓ ([3-V] 고침 6 W-9 · 헌법 #23) — 따를 수 있는 말로 바꾼다.
                    //   ⬛ 낡음: "모든 라인에 입고창고 Id 가 필요합니다. 헤더 입고창고 또는 라인 창고를 입력하세요."
                    //   까닭 — 「Id」·「헤더」·「라인」 이 개발 용어이고, **그리드에 창고 칸이 없어** 「라인 창고를
                    //   입력」 은 사람이 할 수가 없는 안내였다(바로 아래 주석이 스스로 그렇게 적어 두었다).
                    Snackbar.Add("입고창고를 먼저 골라 주세요. 위쪽 입고창고를 고르면 모든 줄에 함께 적용됩니다. 저장되지 않았습니다.", Severity.Warning);
                    return;
                }
            }

            // 🔴 반자동(사장님 원칙 — 제안 → 사람 확정 · 전결 3 §2 고른 길 (가′)): 쉬는 창고가 든 줄을 조용히 옮기지
            //   않는다. 줄 창고는 화면에 안 보이므로(그리드에 창고 칸 0) 묻지 않고 바꾸면 멀쩡한 줄까지 옮긴 걸 모른다.
            //   쉬는 줄이 0 이면 확인창이 안 뜨고 지금까지와 똑같다.
            var inactiveLineCount = DocumentLineWarehouseRule.CountInactive(
                lines.Select(x => x.Warehouse), activeWarehouseIds);
            // 🔴 2026-11-29 §20 고침 7 ④ ([3-V] 고침 6 W-6) — 쉬는 줄이 0 이어도, 머리 입고창고가 **화면이 맞춰 둔
            //   값**이면 묻는다. ⬛ 낡은 조건(보존): `if (inactiveLineCount > 0)` — 줄 창고가 전부 빈 꼴에서는 쉬는
            //   줄 수가 0 이어서 확인창이 안 뜨고, 사람이 고르지 않은 창고로 재고 원장이 쌓였다.
            if (inactiveLineCount > 0 || _headerWarehouseAutoSet)
            {
                var headerWarehouseName = _warehouses
                    .FirstOrDefault(x => string.Equals(x.WarehouseId, _headerWarehouseId, StringComparison.OrdinalIgnoreCase))
                    ?.WhName;
                if (string.IsNullOrWhiteSpace(headerWarehouseName))
                {
                    headerWarehouseName = _headerWarehouseId;
                }

                // 🔴 §20 고침 7 ⑤ⓔ ([3-V] W-6) — 「**위에서 고른**」 은 사람이 고르지 않았을 때도 그렇게 말했다.
                //   ⬛ 낡은 본문(보존): "지금 쓰지 않는 창고가 든 줄이 {n}개 있습니다. 위에서 고른 입고창고
                //   「{이름}」(으)로 저장할까요?"
                //   ⇒ 세 장면을 가려 말한다: ⓐ 사람이 고른 창고 + 쉬는 줄 있음 ⓑ 맞춰 둔 창고 + 쉬는 줄 없음
                //     ⓒ 맞춰 둔 창고 + 쉬는 줄 있음.
                string body;
                if (inactiveLineCount > 0 && !_headerWarehouseAutoSet)
                {
                    body = $"지금 쓰지 않는 창고가 적힌 줄이 {inactiveLineCount}개 있습니다. "
                         + $"이 줄을 입고창고 「{headerWarehouseName}」(으)로 바꿔 저장할까요?";
                }
                else if (inactiveLineCount > 0)
                {
                    body = $"지금 쓰지 않는 창고가 적힌 줄이 {inactiveLineCount}개 있습니다. "
                         + $"입고창고 「{headerWarehouseName}」 은 직접 고르신 창고가 아니라 화면이 맞춰 둔 창고입니다. "
                         + "이 창고로 바꿔 저장할까요?";
                }
                else
                {
                    body = $"입고창고가 「{headerWarehouseName}」(으)로 맞춰져 있습니다. 직접 고르신 창고가 아닙니다. "
                         + "이 창고로 입고해 저장할까요? 확정하면 이 창고의 재고 기록은 지울 수 없습니다.";
                }

                var go = await DialogService.ShowMessageBoxAsync(
                    "입고창고 확인",
                    body,
                    yesText: "저장", cancelText: "취소");
                if (go != true)
                {
                    Snackbar.Add("저장하지 않았습니다. 입고창고를 고른 뒤 다시 저장해 주세요.", Severity.Warning);
                    return;
                }

                // 🔴 §20 고침 7 ④ — 사람이 「저장」 을 눌러 **확정했다** = 다음 저장에서 다시 묻지 않는다.
                _headerWarehouseAutoSet = false;
            }

            // 추후 PurchaseService 연동 필요: Blazor WebAssembly 가 Application 을 참조하지 않으므로 현재는 JSON DTO 로만 직렬화한다.
            var request = new PurchaseReceiptCreateJsonRequest
            {
                PoId = null,
                PartnerId = _draft.PartnerId!,
                ReceiptDate = _receiptDate.Value,
                Memo = _draft.Memo,
                Items = lines.Select(x =>
                {
                    // ⬛ 낡음 (2026-11-29 전결 3 ⓑ): var warehouseId = string.IsNullOrWhiteSpace(x.Warehouse) ? _headerWarehouseId : x.Warehouse;
                    //   위 빈 칸 검사와 같은 규칙을 써야 두 자리가 어긋나지 않는다. 빈 글자는 위에서 이미 막았다.
                    var warehouseId = DocumentLineWarehouseRule.Resolve(x.Warehouse, _headerWarehouseId, activeWarehouseIds)
                                      ?? string.Empty;
                    return new PurchaseReceiptCreateItemJson
                    {
                        PoItemId = null,
                        ItemId = x.ItemId,
                        WarehouseId = warehouseId,
                        Qty = x.Qty,
                        UnitPrice = x.UnitPrice,
                        SupplyAmount = x.Amount,
                        VatAmount = x.VatAmount
                    };
                }).ToList()
            };

            try
            {
                // 🔴 2026-11-29 §17 고침 4 ① (PR #1058 · [4] 재확인 P1-A) — 저장도 멱등키를 보낸다.
                //   ⬛ 낡음: using var resp = await Http.PostAsJsonAsync("api/purchase/receipts", request);
                //   까닭 — 서버가 전표를 만들고 응답만 잃으면 화면엔 「저장하지 못했습니다」 가 뜨고 _isSaving 은
                //   이미 풀려 있어 사용자가 다시 누르면 전표 2장이 된다. 확정 쪽은 이미 이렇게 막혀 있다.
                //   키 = "rc-save-" + 초안 Id. ① 멱등 캐시의 열쇠는 (회사, 키) 뿐이고 길(endpoint)은 들어가지
                //   않으므로(uk_tenant_key) 확정이 쓰는 생 _draft.Id 와 겹치지 않게 머리말을 붙인다.
                //   ② 머리말 8자라 서버 최소 길이(8)를 Id 가 짧아도 넘긴다. ③ 초안 Id 는 신규·복사·[추가]·
                //   취소초기화마다 새 Guid 라 다른 전표끼리 키가 겹치지 않는다.
                using var content = JsonContent.Create(request);
                using var req = new HttpRequestMessage(HttpMethod.Post, "api/purchase/receipts") { Content = content };
                // 🔴 2026-11-29 §18 고침 5 ⑤ (PR #1058 · [3-V] V-4 · 헌법 #23) — 헤더가 실렸는지 **확인한다**.
                //   ⬛ 낡음: req.Headers.TryAddWithoutValidation("Idempotency-Key", "rc-save-" + _draft.Id);  ← 반환값 버림
                //   까닭 — 못 실으면 서버는 키 없는 요청으로 보고 400 을 돌려주는데 그 문장이 「'Idempotency-Key'
                //   헤더가 필요합니다」 다. ApiErrorText 가 message 를 맨 먼저 꺼내므로 그 개발 용어가 고객 화면에
                //   그대로 뜬다. ⇒ 못 실었으면 보내지 않고 사람 말로 안내하고 끝낸다.
                if (!req.Headers.TryAddWithoutValidation("Idempotency-Key", "rc-save-" + _draft.Id))
                {
                    _logger.LogWarning("매입명세서: 멱등키 헤더를 싣지 못했다 — 저장을 보내지 않았다");
                    Snackbar.Add("지금은 저장을 보낼 수 없습니다. 화면을 새로 열고 다시 저장해 주세요.", Severity.Error);
                    return;
                }

                using var resp = await Http.SendAsync(req);
                // 성공 시 Created 이며 본문에 id 가 온다.
                if (resp.IsSuccessStatusCode)
                {
                    var body = await resp.Content.ReadFromJsonAsync<PurchaseReceiptCreateJsonResponse>();
                    if (!string.IsNullOrWhiteSpace(body?.Id))
                    {
                        _draft.Id = body.Id;
                    }

                    _draft.DocumentNumber ??= $"매-{_receiptDate:yyyyMMdd}-API"; // WO-11 한글 prefix
                    _isNew = false;
                    _hasUnsavedChanges = false;
                    _status = "Draft";
                    if (TabService.ActiveTabId is { } tabId)
                    {
                        TabService.SetTabDirty(tabId, false);
                        TabService.UpdateSubTitle(tabId, _draft.SalesCompany);
                    }

                    Snackbar.Add("매입명세서가 서버에 저장되었습니다.", Severity.Success);
                    return;
                }

                // 봉합 (2026-06-22, 13차 축5 P1 저장실패 위장): 발주서와 동일 — 비-2xx/예외에 fall-through 하여
                //   가짜 채번('매-...-001')·dirty 해제로 미저장을 저장 성공처럼 위장했다. 매입은 확정 시 재고에
                //   반영되는 흐름(헌법 #20)이라 가짜 채번이면 실제 Id 없어 이후 확정도 불가 → 발주보다 위험.
                //   실패는 정직하게 dirty 유지·Error·return. 가짜 채번 제거.
                // 🔴 2026-11-29 CTO 전결 3 ⓒ (PR #1058 고침 2) — 서버가 만든 문장을 버리지 않는다(삭제 길 선례와 같음).
                //   후9 가 새로 만든 창고 거절은 「사용할 수 없는 창고가 들어 있어 … 창고를 다시 골라 주세요」 인데
                //   화면이 「응답 400」 으로 덮어써 사용자는 까닭을 몰랐다.
                // ⬛ 낡음: Snackbar.Add($"매입명세서 저장 실패 (응답 {(int)resp.StatusCode}). 저장되지 않았습니다. 다시 시도해주세요.", Severity.Error);
                // 🔴 2026-11-29 §18 고침 5 ③ (PR #1058 · [4] 재확인 P2-NEW · [3-V] V-1) — 409 는 「이미 저장되었습니다」 다.
                //   장면 — 저장이 서버에는 들어갔는데 응답만 잃었다 → 화면은 「저장하지 못했습니다」 → 사용자가
                //   줄을 고쳐 다시 저장 → 같은 키 + 다른 본문 → 409. 미들웨어 문안은 「동일한 요청 키로 다른 내용이
                //   재시도되었습니다. 새 요청으로 다시 시도해주세요」 인데, 이 화면에서 「새 요청」 을 만드는 손은
                //   [복사](새 Guid = 새 키) 뿐이고 그러면 **둘째 전표가 실제로 생긴다** = 고침 4 ①이 막으려던 바로
                //   그 사고다. [저장] 은 24시간 동안 계속 409 = 막다른 길이었다.
                //   ⇒ 미들웨어 문안은 다른 입구도 쓰므로 손대지 않고 **화면에서 받아** 뜻과 할 일을 갈라 준다.
                //   복사를 권하지 않는다(#23 개발 용어 0 · 막다른 길 금지).
                if (resp.StatusCode == System.Net.HttpStatusCode.Conflict)
                {
                    Snackbar.Add(
                        "이 매입명세서는 이미 저장되었습니다. 매입명세서 목록에서 저장된 내용을 확인한 뒤 고쳐 주세요.",
                        Severity.Info);
                    return;
                }

                var failBody = await resp.Content.ReadAsStringAsync();

                // 🔴 2026-11-29 §18 고침 5 ⑥ — 거절되면 창고 목록을 서버에서 새로 읽는다(꼴② 막다른 길 제거).
                // 🔴 2026-11-29 §19 고침 6 ⑧ⓒ ([3-V] V-4) — 단, **창고와 무관한 실패에서는 읽지 않는다**.
                //   ⬛ 낡음: await ReloadWarehousesAsync();   ← 409 아닌 모든 실패에서 불렀다
                //   까닭 — 꼴②(열어 둔 사이 창고가 쉬게 됨)를 서버가 알리는 길은 후9 검사의 **400** 하나뿐이다.
                //   401(세션 만료) · 403 · 500 · 터널 끊김(408·502)에서 창고를 다시 읽을 까닭이 없고, 그 길에서는
                //   재읽기도 같이 실패한다(#27). 읽지 않으면 쓰던 목록이 그대로 살아 있어 다시 누르면 된다.
                if (resp.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    await ReloadWarehousesAsync();
                }

                Snackbar.Add($"매입명세서를 저장하지 못했습니다. {ApiErrorText.Extract(failBody, (int)resp.StatusCode)}", Severity.Error);
                return;
            }
            catch (Exception ex)
            {
                // 🔴 2026-11-29 §20 고침 7 ⑤ⓒ ([3-V] 고침 6 W-8 · 헌법 #23·#15) — ex.Message 를 화면에 뿌리지 않는다.
                //   ⬛ 낡음: $"매입명세서 저장 실패: {ex.Message}. 저장되지 않았습니다. 다시 시도해주세요."
                //   까닭 — WASM 에서 이 글은 "TypeError: Failed to fetch" 같은 **영문 기계 글**이다. 까닭은 로그로만.
                _logger.LogWarning(ex, "매입명세서 저장 중 오류");
                Snackbar.Add("매입명세서를 저장하지 못했습니다. 인터넷 연결을 확인한 뒤 다시 저장해 주세요. 저장되지 않았습니다.", Severity.Error);
            }
        }
        finally
        {
            // 🔴 §16 고침 3 ② — 성공 · 저장할 줄 0 · 공급처 없음 · 확인창 취소 · 문닫은 상황(400) · 예외,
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
            // P0 #3 — 서버에서 다시 로드
            await ReloadReceiptFromServerAsync(_draft.Id);
        }
        else
        {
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

    // P0 #3 — 매입명세서 단건 상세 조회 후 _draft 복원
    private async Task ReloadReceiptFromServerAsync(string receiptId)
    {
        try
        {
            var detail = await Http.GetFromJsonAsync<PurchaseReceiptDetailResponse>($"api/purchase/receipts/{receiptId}");
            if (detail is null) return;

            _draft = new DeliveryDraftModel
            {
                Id = detail.ReceiptId,
                DocumentNumber = detail.ReceiptNo,
                DocumentType = "매입",
                SalesDate = detail.ReceiptDate,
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
            _receiptDate = detail.ReceiptDate;
            _status = detail.Status;
            RecalculateSummary();
            RefreshWorkflow();
        }
        catch (Exception ex)
        {
            Snackbar.Add($"매입명세서 재로드 실패: {ex.Message}", Severity.Warning);
        }
    }

    private class PurchaseReceiptDetailResponse
    {
        [JsonPropertyName("receiptId")] public string ReceiptId { get; set; } = string.Empty;
        [JsonPropertyName("receiptNo")] public string ReceiptNo { get; set; } = string.Empty;
        [JsonPropertyName("receiptDate")] public DateTime ReceiptDate { get; set; }
        [JsonPropertyName("partnerId")] public string PartnerId { get; set; } = string.Empty;
        [JsonPropertyName("partnerName")] public string PartnerName { get; set; } = string.Empty;
        [JsonPropertyName("status")] public string Status { get; set; } = "Draft";
        [JsonPropertyName("items")] public List<PurchaseReceiptDetailItem> Items { get; set; } = new();
    }

    private class PurchaseReceiptDetailItem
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
            "현재 매입명세서를 삭제하고 새 문서로 초기화하시겠습니까?",
            yesText: "삭제",
            cancelText: "취소");

        if (ok == true)
        {
            await DeleteAsync();
        }
    }

    /// <summary>
    /// 매입명세서를 삭제하고 신규 상태로 재생성한다.
    /// </summary>
    /// <returns>UI 갱신</returns>
    private async Task DeleteAsync()
    {
        if (!_isNew && _draft is not null && !string.IsNullOrWhiteSpace(_draft.Id))
        {
            try
            {
                using var resp = await Http.DeleteAsync($"api/purchase/receipts/{Uri.EscapeDataString(_draft.Id)}");
                if (!resp.IsSuccessStatusCode)
                {
                    // 🔴 20260827작8 W2 — 본문에 연결된 반품전표 번호가 실려 온다. 버리지 않는다.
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
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id) || _isNew)
        {
            Snackbar.Add("저장된 매입명세서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        var confirm = await DialogService.ShowMessageBoxAsync(
            "반품 전환", "현재 매입명세서를 반품으로 전환하시겠습니까?",
            yesText: "전환", cancelText: "취소");
        if (confirm != true) return;

        // 🔴 20260825작18 — 전환하면 그 반품서로 데려간다 (사장님 결재).
        //   종전엔 스낵바만 띄우고 끝나, 담당자는 방금 만든 문서의 번호도 위치도 몰랐다.
        //   전환 직후 문서는 매입 품목을 "전량 복사" 한 미완성품이라(100개 입고 중 3개 불량이어도
        //   100개짜리 반품서) 반드시 사람이 수량·사유를 고쳐야 한다. 그 자리로 보내야
        //   확정 버튼이 눈앞에 있고, 목록에서 자기 문서를 찾아 헤맬 일이 없다.
        var (ok, returnId, returnNo, error) = await DeliveryService.ConvertReceiptToReturnAsync(_draft.Id);
        if (!ok)
        {
            Snackbar.Add($"반품 전환에 실패했습니다. {error}", Severity.Error);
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
        if (_isConfirming) return;
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id) || _isNew)
        {
            Snackbar.Add("먼저 매입명세서를 저장해주세요.", Severity.Warning);
            return;
        }
        _isConfirming = true;
        // 🔴 2026-11-29 §16 고침 3 덧 (PM 결재 — 이 범위만 「다른 단추 손 0」 을 풀었다) —
        //   ⬛ 낡음: try 가 아래 POST 자리에서 열려 `if (confirm != true) return;`(확인창 「취소」)이 try 밖이었다.
        //   ⇒ 취소하면 _isConfirming 이 참으로 굳어 그 화면에서는 확정을 다시 누를 수 없었다(F5 · 다른 전표 전까지).
        //   확정이 막히면 재고 반영이 안 된다 = 워크플로우가 끊기는 자리(헌법 #20).
        //   저장 단추(SaveAsync) 와 같은 모양 — 표시를 켠 뒤의 모든 길을 try 안에 넣고 finally 한 자리에서 푼다.
        //   표시를 켜기 전 길(「먼저 매입명세서를 저장해주세요」)은 그대로 둔다 — 켜지 않았으니 풀 것도 없다.
        try
        {
            // 단추가 바로 회색으로 보이게 한 번 그린다 — 확인창 await 전에 막혀야 다시 눌리지 않는다.
            await InvokeAsync(StateHasChanged);

            var itemCount = _draft.Lines.Count(x => !x.IsPlaceholder);
            var totalQty = _draft.Lines.Where(x => !x.IsPlaceholder).Sum(x => x.Qty);
            var totalAmount = _summary.TotalAmount;

            var confirm = await DialogService.ShowMessageBoxAsync(
                "매입 확정",
                $"공급처: {_draft.SalesCompany}\n문서번호: {_draft.DocumentNumber}\n품목: {itemCount}건 · 수량 {totalQty:N1}\n금액: {totalAmount:N0}원\n\n→ 재고 원장(IN) 기록 + 재고 증가\n→ 거래처 미지급금 증가\n→ 월요약 반영\n\n확정하시겠습니까?",
                yesText: "확정", cancelText: "취소");
            if (confirm != true) return;

            using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            // 🔴 2026-11-29 §19 고침 6 ⑨ (PR #1058 · PM 정적 실측) — 같은 키를 **두 번** 싣지 않는다.
            //   ⬛ 낡음: content.Headers.TryAddWithoutValidation("Idempotency-Key", _draft.Id);
            //   까닭 — 아래 req.Headers 와 **같은 이름·같은 값**이라 서버가 Request.Headers[…].ToString() 으로 읽을 때
            //   ", " 로 합쳐져 36+2+36 = 74자가 된다. 상한이 64 라 「멱등키 길이는 8~64 사이여야 합니다」 400 이
            //   되어 [확정] 이 아예 안 된다. 멱등키는 **요청 헤더**이고 콘텐츠 헤더가 아니다 — 지워도 손해 0.
            //   이 두 줄은 이 PR 이 만든 것이 아니다(origin/main 에도 같은 꼴) · 레포에서 이 자리만 그랬다.
            //   🔴 미측정 — WASM HttpClient 가 콘텐츠 헤더를 fetch 로 옮기는지는 도는 화면에서 확인할 몫이다.
            using var req = new HttpRequestMessage(HttpMethod.Post,
                $"api/purchase/receipts/{Uri.EscapeDataString(_draft.Id)}/confirm") { Content = content };
            req.Headers.TryAddWithoutValidation("Idempotency-Key", _draft.Id);
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync();
                // 🔴 2026-11-29 §19 고침 6 (V-5 · 헌법 #23) — 서버 본문을 날것으로 뿌리지 않는다.
                //   ⬛ 낡음: Snackbar.Add($"확정 실패: {(string.IsNullOrWhiteSpace(body) ? $"HTTP {(int)resp.StatusCode}" : body)}", …);
                //   저장 쪽(§18 고침 5 ③)과 같은 길로 ApiErrorText 가 사람 말만 꺼낸다 — 개발 용어·기계 코드 0.
                // 🔴 2026-11-29 §20 고침 7 ⑤ⓐ ([3-V] 고침 6 W-7 · 헌법 #23) — ApiErrorText 가 꺼내 준 글을 **그대로
                //   믿지 않는다**. [3-V] 가 Extract 를 실제로 불러 쟀더니 ① ASP.NET 기본 영문 보일러플레이트
                //   ② 「멱등키 길이는 8~64」 ③ 「'Idempotency-Key' 헤더가 필요합니다」 ④ 「서버 오류 (401)」
                //   ⑤ 생짜 스택 글자(형식명·클래스·메서드·ORM 이름) ⑥ 생짜 502 HTML(cloudflared) 이 **고객 화면
                //   문장에 그대로 실렸다**. 🔴 ApiErrorText 자체 손질은 **모든 화면 공용**이라 이 PR 밖(대장 W-X-16) —
                //   그래서 이 화면에서 **상태코드별 사람 말**로 가리고, 서버 글은 「사람 말이 맞을 때만」 살린다.
                _logger.LogWarning(
                    "매입 확정 거절 — HTTP {Status} · 서버 본문(화면에는 쓰지 않는다) {Body}",
                    (int)resp.StatusCode,
                    body);
                Snackbar.Add(ConfirmFailMessage(resp.StatusCode, body), Severity.Error);
                return;
            }

            _status = "Confirmed";
            Snackbar.Add("매입 확정 완료 — 재고 반영되었습니다.", Severity.Success);
            RefreshWorkflow();
        }
        catch (Exception ex)
        {
            // 🔴 2026-11-29 §20 고침 7 ⑤ⓑ ([3-V] 고침 6 W-8 · 헌법 #23·#15) — ⬛ 낡음: $"확정 중 오류: {ex.Message}"
            _logger.LogWarning(ex, "매입 확정 중 오류");
            Snackbar.Add("매입을 확정하지 못했습니다. 인터넷 연결을 확인한 뒤 다시 확정해 주세요. 확정되지 않았습니다.", Severity.Error);
        }
        finally
        {
            _isConfirming = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    /// <summary>
    /// 🔴 2026-11-29 §20 고침 7 ⑤ⓐ (PR #1058 · [3-V] 고침 6 W-7) — 확정 실패를 <b>상태코드별 사람 말</b>로 바꾼다.
    /// </summary>
    /// <remarks>
    /// 서버 글을 쓰는 경우는 <b>400 한 곳뿐</b>이고, 그마저 <see cref="IsCustomerSafeReason"/> 를 지난 글만 쓴다.
    /// 🔴 <c>ApiErrorText</c> 는 손대지 않는다 — 모든 화면이 함께 쓰는 자리라 이 PR 밖이다(대장 W-X-16).
    /// </remarks>
    /// <param name="code">서버가 준 상태코드.</param>
    /// <param name="body">서버 본문(화면에는 걸러서만 쓴다).</param>
    /// <returns>고객 화면에 띄울 문장.</returns>
    private static string ConfirmFailMessage(System.Net.HttpStatusCode code, string? body)
    {
        var status = (int)code;
        var reason = ApiErrorText.Extract(body, status);

        return status switch
        {
            401 => "로그인이 풀렸습니다. 다시 로그인한 뒤 확정해 주세요. 확정되지 않았습니다.",
            403 => "이 매입을 확정할 권한이 없습니다. 관리자에게 권한을 요청해 주세요.",
            408 or 502 or 504 => "서버에 연결하지 못해 확정하지 못했습니다. 잠시 뒤 다시 확정해 주세요. 확정되지 않았습니다.",
            400 when IsCustomerSafeReason(reason) => $"매입을 확정하지 못했습니다. {reason}",
            400 => "매입을 확정하지 못했습니다. 입력한 내용 가운데 맞지 않는 값이 있습니다. "
                   + "수량·단가·입고창고를 확인한 뒤 다시 확정해 주세요.",
            _ => "매입을 확정하지 못했습니다. 잠시 뒤 다시 확정해 주세요. 계속 안 되면 화면을 새로 열어 주세요.",
        };
    }

    /// <summary>
    /// 🔴 서버가 준 글이 <b>고객 화면에 띄울 수 있는 사람 말</b>인가(고침 7 ⑤ⓐ · 헌법 #23).
    /// </summary>
    /// <remarks>
    /// [3-V] 실측에서 고객 화면까지 간 것들을 그대로 거른다 — 영문 보일러플레이트 · 개발 용어(멱등키) ·
    /// 내부 헤더 이름 · 예외 형식명과 스택 글자 · HTML 태그 · 인프라 이름 · <c>ApiErrorText</c> 가 본문을
    /// 못 읽었을 때 돌려주는 「서버 오류 (nnn)」.
    /// 🔴 <b>한글 문장이 아니면 쓰지 않는다</b> — 영문 글은 그 자체로 고객 화면에 띄울 말이 아니다.
    /// </remarks>
    /// <param name="text">서버에서 꺼낸 글.</param>
    /// <returns>띄울 수 있으면 참.</returns>
    private static bool IsCustomerSafeReason(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var hasHangul = false;
        foreach (var ch in text)
        {
            if (ch >= '\uAC00' && ch <= '\uD7A3')
            {
                hasHangul = true;
                break;
            }
        }

        if (!hasHangul)
        {
            return false;
        }

        string[] banned =
        {
            "멱등", "Idempotency", "헤더", "서버 오류", "Exception", "Stack", "   at ", "System.", "Microsoft.",
            "HitPan.", "Dapper", "MySql", "SQL", "<", ">", "cloudflared", "localhost", "null",
        };

        foreach (var word in banned)
        {
            if (text.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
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
        var options = new DialogOptions { MaxWidth = MaxWidth.ExtraLarge, FullWidth = true, CloseButton = true };
        var dlg = await DialogService.ShowAsync<PurchaseReceiptList>("매입명세서 목록", options);
        var result = await dlg.Result;
        if (result is null || result.Canceled) return;

        var receiptId = result.Data as string;
        if (string.IsNullOrWhiteSpace(receiptId)) return;

        await LoadReceiptAsync(receiptId);
    }

    /// <summary>
    /// 서버에서 매입명세서 단건을 읽어 편집 화면(_draft)에 주입한다.
    /// 확정 전표도 열람용으로 로드하되 그리드는 _status 로 읽기전용 처리된다.
    /// </summary>
    private async Task LoadReceiptAsync(string receiptId)
    {
        var detail = await DeliveryService.GetPurchaseReceiptDetailAsync(receiptId);
        if (detail is null)
        {
            Snackbar.Add("매입명세서를 불러오지 못했습니다.", Severity.Error);
            return;
        }

        _itemCache ??= await ItemsApi.GetListAsync() ?? new();
        await EnsureDefaultWarehouseAsync();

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
                Warehouse = it.WarehouseId ?? string.Empty,
                IsPlaceholder = false
            });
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
            Lines = lines
        };
        _receiptDate = detail.ReceiptDate;
        _status = string.Equals(detail.Status, "confirmed", StringComparison.OrdinalIgnoreCase)
            ? "Confirmed" : "Draft";
        _isNew = false;
        _hasUnsavedChanges = false;
        _selectedLine = null;

        // 라인별 Warehouse 가 비어 있으면 헤더 기본 창고로 채우는 건 편집 시 적용.
        RecalculateSummary();
        RefreshWorkflow();

        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, false);
            TabService.UpdateSubTitle(tabId, _draft.SalesCompany);
        }

        Snackbar.Add($"[{detail.ReceiptNo}] 불러왔습니다.", Severity.Info);
        await InvokeAsync(StateHasChanged);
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
