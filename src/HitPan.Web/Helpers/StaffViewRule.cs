using HitPan.Web.Models;
using HitPan.Web.Services;

namespace HitPan.Web.Helpers;

/// <summary>20261229 DC-773 — 직원 화면 표시 규칙(순수 C# · 시험이 실제로 부른다). 막는 일은 서버가 한다.</summary>
public static class StaffViewRule
{
    /// <summary>
    /// 사원관리를 보여 줄까(결함 10). 대표이거나 「인사」 · 「연차 부여」 조회 가운데 하나가 있으면 연다.
    /// 어느 탭을 그릴지는 <see cref="ShowStaffList"/> · <see cref="ShowLeaveGrant"/> 가 따로 정한다.
    /// <c>null</c> = 권한을 못 읽음(「없음」과 다르다 — 다시 시도를 보인다).
    /// </summary>
    public static bool? CanOpenEmployeePage(bool isOwner, UsersLevelModel? me) =>
        !isOwner && UsersLevelModel.CanViewOrUnknown(me, "HR") is null ? null
        : ShowStaffList(isOwner, me) || ShowLeaveGrant(isOwner, me);

    /// <summary>「사원 목록」 탭 — 대표 또는 「인사」 조회. 서버 <c>EmployeeController.GetList</c> 의 문과 같다. 못 읽었으면 안 그린다.</summary>
    public static bool ShowStaffList(bool isOwner, UsersLevelModel? me) =>
        isOwner || UsersLevelModel.CanViewOrUnknown(me, "HR") == true;

    /// <summary>「연차 부여」 탭 — 대표 또는 그 권한의 조회. 서버 <c>AnnualLeaveController</c> 의 문과 같다. 못 읽었으면 안 그린다.</summary>
    public static bool ShowLeaveGrant(bool isOwner, UsersLevelModel? me) =>
        isOwner || UsersLevelModel.CanViewOrUnknown(me, "ANNUAL_LEAVE_GRANT") == true;

    // ── 권한표의 전체허용 · 전체해제(결함 11 · 20) — 권한 설정과 옛 권한 화면이 함께 쓴다 ──

    /// <summary>전체허용이 건드리지 않는 줄. 대표님이 맡길 직원에게만 그 줄에서 따로 켠다.</summary>
    private static readonly string[] OneByOneMenus = { "PAYROLL", "APPROVAL_OVERRIDE" };

    /// <summary>
    /// 받은 줄을 한 번에 켜거나 끈다. 켤 때 「급여」 · 「직권 결재」는 <b>지금 값을 그대로 둔다</b>(이미 켠 것도 끄지 않음). 끌 때는 모두 끈다.
    /// </summary>
    public static void SetAllMenus(IEnumerable<MenuPermissionModel> rows, bool value)
    {
        foreach (var p in rows)
        {
            if (value && OneByOneMenus.Contains(p.MenuCode, StringComparer.OrdinalIgnoreCase)) continue;
            p.CanView = value;
            p.CanCreate = value;
            p.CanUpdate = value;
            p.CanDelete = value;
            p.CanExport = value;
        }
    }

    /// <summary>전체허용 · 전체해제 단추 아래 글(두 화면).</summary>
    public const string SelectAllNote =
        "「급여」 · 「직권 결재」 · 「직원 계정 관리」는 전체허용으로 켜지지 않습니다. 맡길 직원에게만 그 줄에서 따로 켜 주세요.";

    /// <summary>
    /// 권한표에서 「조회」만 그리는 줄(결함 4). 「인사」의 다른 칸은 서버가 보는 곳이 없다 — 켜도 달라지는 것이 없는 칸은 안 그린다.
    /// 저장된 옛 값은 지우지 않는다.
    /// </summary>
    public static bool ViewOnlyMenu(string? menuCode) =>
        string.Equals(menuCode, "HR", StringComparison.OrdinalIgnoreCase);

    /// <summary>권한표의 한 줄 아래에 보일 글. 없으면 <c>null</c>.</summary>
    public static string? MenuRowNote(string? menuCode) =>
        ViewOnlyMenu(menuCode)
            ? "전 직원의 근태 · 초과근무 · 연차와 사원 목록을 봅니다. 자기 출퇴근과 초과근무 · 경비 신청은 이 칸 없이도 할 수 있습니다."
        : string.Equals(menuCode, "APPROVAL_OVERRIDE", StringComparison.OrdinalIgnoreCase)
            ? "「수정」을 켜야 대신 결재할 수 있습니다(「결재」 조회도 함께). 급여명세서는 「급여」 조회까지 켜야 합니다."
        : string.Equals(menuCode, "PURCHASE", StringComparison.OrdinalIgnoreCase) // 결함 3
            ? "수정 = 고침 · 확정, 삭제 = 지우기 · 반품 취소"
            : null;

    /// <summary>하루 보기 연차 칸의 안내(결함 2). 대표는 전부 보므로 없다.</summary>
    public static string? LeaveNote(bool isOwner) =>
        isOwner ? null : "「인사」 조회 권한이 없으면 내 연차만 보입니다.";

    /// <summary>하루 보기 연차 칸이 비었을 때의 글(결함 2).</summary>
    public static string LeaveEmptyText(bool isOwner) =>
        isOwner ? "연차 없음" : "보여 드릴 연차가 없습니다.";

    /// <summary>
    /// 근로계약서 서명 단추를 보일까(결함 1). 서버 <c>ESignController.Sign</c> 의 조건과 같다 —
    /// 대표이거나, 본인의 발송된 계약서.
    /// </summary>
    public static bool CanSignLaborContract(bool isOwner, string? myEmployeeId, string? contractEmployeeId, string? status) =>
        isOwner
        || (!string.IsNullOrWhiteSpace(myEmployeeId)
            && string.Equals(contractEmployeeId, myEmployeeId, StringComparison.OrdinalIgnoreCase)
            && status == "sent");
}
