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
