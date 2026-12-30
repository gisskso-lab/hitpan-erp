using HitPan.Web.Models;
using Microsoft.AspNetCore.Components.Authorization;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace HitPan.Web.Components.Sales;

// 참고: 지시된 SalesModels.cs는 웹 프로젝트에 없으며, SalesListItem·IsChecked·VatAmount는 DeliveryModels.cs에 정의되어 있다.

/// <summary>
/// 수주서 목록 필터/선택/일괄확정 UI를 제공한다.
/// TransactionList 패턴을 수주 문맥으로 맞춘 컴포넌트다.
/// </summary>
/// <remarks>
/// 상위 SalesOrderPage.SaveAsync는 현재 로컬 채번 스텁이며, 수주 전용 POST API가 생기면 해당 페이지에서 연동해야 한다(추후 API 연동 필요). 이 컴포넌트는 목록 조회·일괄 확정만 담당한다.
/// </remarks>
public partial class SalesOrderList : ComponentBase
{
    // 20261230 결함 97 — 권한 읽기에 쓴다.
    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private ILogger<AccountLinkApi> LinkLog { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthState { get; set; } = default!;

    // 「수주서」 칸(목록 = 조회 · 지우기 = 삭제) · 「거래명세서」 칸(판매로 전환 = 등록 · 일괄 확정 = 수정) — 결함 97
    private MenuAccessModel _order = new();
    private MenuAccessModel _delivery = new();

    // 조회 시작일 (기본: 7일 전)
    private DateTime? _startDate = DateTime.Today.AddDays(-7);

    // 조회 종료일 (기본: 오늘)
    private DateTime? _endDate = DateTime.Today;

    // 선택된 거래처 필터
    private PartnerSearchResult? _partner;

    // 상태 필터 (all/draft/confirmed/cancelled) — 4/29 §20 핫픽스: 기본 '전체'
    private string _status = "all";

    // 목록 행 데이터
    private List<SalesListItem> _rows = new();

    // 체크된 행 컬렉션
    private List<SalesListItem> _selectedRows = new();

    // 헤더 전체선택 체크 상태
    private bool _allSelected;

    // 선택된 행의 공급가 합계
    private decimal _selectedSupply;

    // 선택된 행의 부가세 합계
    private decimal _selectedVat;

    // 선택된 행의 총합계
    private decimal _selectedTotal;

    /// <summary>
    /// 거래명세서 웹 서비스.
    /// 현재 프로젝트에서 수주/거래명세 목록 조회 패턴을 공유한다.
    /// </summary>
    [Inject]
    private DeliveryService DeliveryService { get; set; } = default!;

    /// <summary>
    /// 스낵바 서비스.
    /// </summary>
    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IDialogService DialogService { get; set; } = default!;

    /// <summary>
    /// 다이얼로그 호스트. 행 클릭 시 선택 ID를 결과로 Close한다.
    /// </summary>
    [CascadingParameter]
    private IMudDialogInstance? MudDialog { get; set; }

    /// <summary>
    /// 사용자가 행을 클릭했을 때 선택된 주문 ID를 전달한다(임베드용).
    /// </summary>
    [Parameter]
    public EventCallback<string> OnOrderSelected { get; set; }

    /// <summary>
    /// 외부에서 전달되는 현재 선택 주문 ID.
    /// </summary>
    [Parameter]
    public string? SelectedOrderId { get; set; }

    /// <summary>
    /// 초기 렌더링 시 기본 조건으로 목록을 조회한다.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        var access = await new AccountLinkApi(Http, LinkLog).GetMenuAccessAsync(AuthState, "SALES_ORDER", "DELIVERY");
        (_order, _delivery) = (access[0], access[1]);

        // 초기 로드 시 취소 토큰은 기본값을 사용한다.
        await LoadAsync(CancellationToken.None);
    }

    /// <summary>
    /// 시작일 변경 이벤트.
    /// </summary>
    private async Task OnStartDateChangedAsync(DateTime? value)
    {
        _startDate = value;
        await LoadAsync(CancellationToken.None);
    }

    /// <summary>
    /// 종료일 변경 이벤트.
    /// </summary>
    private async Task OnEndDateChangedAsync(DateTime? value)
    {
        _endDate = value;
        await LoadAsync(CancellationToken.None);
    }

    /// <summary>
    /// 거래처 변경 이벤트.
    /// </summary>
    private async Task OnPartnerChangedAsync(PartnerSearchResult? value)
    {
        _partner = value;
        await LoadAsync(CancellationToken.None);
    }

    /// <summary>
    /// 상태 변경 이벤트.
    /// </summary>
    private async Task OnStatusChangedAsync(string value)
    {
        _status = value;
        await LoadAsync(CancellationToken.None);
    }

    /// <summary>
    /// 거래처 자동완성 검색.
    /// </summary>
    /// <param name="keyword">검색어</param>
    /// <param name="ct">취소 토큰</param>
    /// <returns>거래처 후보 목록</returns>
    private async Task<IEnumerable<PartnerSearchResult>> SearchPartnersAsync(string keyword, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return Array.Empty<PartnerSearchResult>();
        }

        return await DeliveryService.SearchPartnersAsync(keyword, ct);
    }

    /// <summary>
    /// 필터 조건으로 목록을 조회한다.
    /// </summary>
    /// <param name="ct">HTTP 요청 취소용 토큰</param>
    private async Task LoadAsync(CancellationToken ct = default)
    {
        if (!_order.CanView) return;

        // 수주서 전용 API를 호출한다.
        // 4/29 §20 핫픽스: 'all' 은 서버 미전송으로 변환 (전체 조회)
        _rows = await DeliveryService.GetOrderListAsync(
            from: _startDate,
            to: _endDate,
            status: _status == "all" ? null : _status,
            ct: ct);

        foreach (var row in _rows)
        {
            // 조회 직후 체크 상태를 초기화해 의도치 않은 일괄 작업을 방지한다.
            row.IsChecked = false;
        }

        _selectedRows.Clear();
        _allSelected = false;
        RecalculateSelectionSummary();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>출고완료·취소 수주는 선택 대상에서 제외.</summary>
    private static bool IsSelectable(SalesListItem row) =>
        !string.Equals(row.Status, "closed", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(row.Status, "cancelled", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 전체선택 체크 토글.
    /// </summary>
    private async Task ToggleAllAsync(bool value)
    {
        var selectable = _rows.Where(IsSelectable).ToList();
        _allSelected = value && selectable.Count > 0;
        foreach (var row in selectable)
            row.IsChecked = value;

        _selectedRows = _rows.Where(x => x.IsChecked).ToList();
        RecalculateSelectionSummary();
        // 외부 툴바의 "판매로 전환" / "일괄 확정" 버튼 Disabled 상태 즉시 갱신.
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 단일 행 체크 토글.
    /// </summary>
    private async Task ToggleOneAsync(SalesListItem row, bool value)
    {
        if (!IsSelectable(row)) return;
        row.IsChecked = value;
        _selectedRows = _rows.Where(x => x.IsChecked).ToList();
        _allSelected = _rows.Count > 0 && _rows.Where(IsSelectable).All(x => x.IsChecked);
        RecalculateSelectionSummary();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 선택 행을 일괄 확정 처리한다.
    /// </summary>
    private async Task BulkConfirmAsync()
    {
        var ids = _selectedRows
            .Where(x => !string.IsNullOrWhiteSpace(x.OrderId))
            .Select(x => x.OrderId)
            .ToList();

        if (ids.Count == 0)
        {
            return;
        }

        // 배치 확정 API 응답에서 성공 ID를 기준으로 상태를 갱신한다.
        var result = await DeliveryService.BulkConfirmAsync(ids);
        var successSet = result.Success.ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var row in _rows)
        {
            if (successSet.Contains(row.OrderId))
            {
                row.Status = "confirmed";
                row.IsChecked = false;
            }
        }

        // 20261230 결함 97 — 종전엔 안 된 건을 아무 데도 알리지 않았다.
        if (result.Failed.Count > 0)
        {
            Snackbar.Add($"{result.Failed.Count}건을 확정하지 못했습니다. {result.Failed[0].Reason}", Severity.Error);
        }

        _selectedRows = _rows.Where(x => x.IsChecked).ToList();
        _allSelected = _rows.Count > 0 && _rows.All(x => x.IsChecked);
        RecalculateSelectionSummary();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 선택된 수주서를 일괄 판매(거래명세서)로 전환한다.
    /// </summary>
    private async Task BulkConvertToDeliveryAsync()
    {
        if (_selectedRows.Count == 0)
        {
            Snackbar.Add("전환할 수주서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        var orders = _selectedRows.Where(x => !string.IsNullOrWhiteSpace(x.OrderId)).ToList();

        if (orders.Count == 0)
        {
            // 선택은 있는데 OrderId가 빈 문자열 — 서버 응답 매핑 오류. 과거 회귀 방지용 진단.
            Snackbar.Add("선택된 행의 수주 ID를 읽지 못했습니다. 목록을 새로고침한 후 다시 시도해주세요.", Severity.Error);
            return;
        }

        var successCount = 0;
        var failures = new List<string>();

        foreach (var order in orders)
        {
            var (result, err) = await DeliveryService.ConvertOrderToDeliveryWithErrorAsync(order.OrderId);
            if (result is not null)
            {
                successCount++;
            }
            else
            {
                failures.Add($"수주 {order.OrderNo}: {err ?? "알 수 없는 오류"}");   // 20261230 — 사람이 아는 번호로
            }
        }

        if (successCount > 0)
        {
            Snackbar.Add($"{successCount}건 판매전환 완료", Severity.Success);
        }

        if (failures.Count > 0)
        {
            Snackbar.Add($"{failures.Count}건을 거래명세서로 전환하지 못했습니다. {ApiErrorText.Few(failures)}", Severity.Error);
        }

        // 목록 새로고침
        await LoadAsync(CancellationToken.None);
    }

    /// <summary>
    /// 선택된 행 합계를 재계산한다.
    /// </summary>
    private void RecalculateSelectionSummary()
    {
        // SalesListItem은 TotalAmount·VatAmount를 제공한다. 공급가는 합계에서 부가세를 뺀 값으로 산출한다.
        _selectedTotal = _selectedRows.Sum(x => x.TotalAmount);
        _selectedVat = _selectedRows.Sum(x => x.VatAmount);

        _selectedSupply = _selectedTotal - _selectedVat;
    }

    /// <summary>
    /// 행 클릭 시 상위 페이지에 주문 ID를 전달한다.
    /// </summary>
    private async Task SelectRowAsync(SalesListItem row)
    {
        if (string.IsNullOrWhiteSpace(row.OrderId))
        {
            return;
        }

        if (MudDialog is not null)
        {
            MudDialog.Close(DialogResult.Ok(row.OrderId));
            return;
        }

        await OnOrderSelected.InvokeAsync(row.OrderId);
    }

    /// <summary>단건 삭제 — draft만.</summary>
    private async Task DeleteOneAsync(SalesListItem row)
    {
        if (string.IsNullOrWhiteSpace(row.OrderId)) return;

        var confirm = await DialogService.ShowMessageBoxAsync(
            "수주서 삭제",
            $"[{row.OrderNo}] 을(를) 삭제하시겠습니까?\n(판매전환된 라인이 있으면 삭제할 수 없습니다.)",
            yesText: "삭제", cancelText: "취소");
        if (confirm != true) return;

        var (ok, error) = await DeliveryService.DeleteSalesOrderAsync(row.OrderId);
        if (ok)
        {
            Snackbar.Add($"[{row.OrderNo}] 삭제되었습니다.", Severity.Success);
            await LoadAsync();
        }
        else
        {
            Snackbar.Add(ApiErrorText.Notice("삭제하지 못했습니다.", error), Severity.Error);
        }
    }

    /// <summary>선택 행 일괄 삭제 — draft만 대상.</summary>
    private async Task BulkDeleteAsync()
    {
        var targets = _selectedRows
            .Where(x => !string.IsNullOrWhiteSpace(x.OrderId)
                        && string.Equals(x.Status, "draft", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (targets.Count == 0)
        {
            Snackbar.Add("고른 것 가운데 임시저장 상태인 수주서가 없습니다.", Severity.Warning);
            return;
        }

        var confirm = await DialogService.ShowMessageBoxAsync(
            "수주서 일괄 삭제",
            $"선택한 것 가운데 임시저장 상태인 {targets.Count}건을 삭제하시겠습니까?",
            yesText: "삭제", cancelText: "취소");
        if (confirm != true) return;

        var success = 0;
        var failed = new List<(string No, string Reason)>();
        foreach (var row in targets)
        {
            var (ok, error) = await DeliveryService.DeleteSalesOrderAsync(row.OrderId);
            if (ok) success++;
            else failed.Add((row.OrderNo, error ?? "알 수 없는 오류"));
        }

        if (failed.Count == 0)
        {
            Snackbar.Add($"{success}건 삭제 완료.", Severity.Success);
        }
        else
        {
            Snackbar.Add($"성공 {success}건 / 실패 {failed.Count}건. 첫 실패: {failed[0].No} — {failed[0].Reason[..Math.Min(150, failed[0].Reason.Length)]}", Severity.Warning);
        }

        await LoadAsync();
    }

    /// <summary>
    /// 선택 상태인 주문번호에 강조 CSS를 부여한다.
    /// </summary>
    private string GetSelectedClass(SalesListItem row)
    {
        return string.Equals(row.OrderId, SelectedOrderId, StringComparison.OrdinalIgnoreCase)
            ? "font-weight-bold text-primary"
            : string.Empty;
    }
}
