namespace HitPan.Web.Models;

/// <summary>
/// 사원 목록 테이블 행 모델이다.
/// </summary>
public sealed class EmployeeListItemModel
{
    public string EmployeeId { get; set; } = string.Empty;
    public string EmpNo { get; set; } = string.Empty;
    public string EmpName { get; set; } = string.Empty;
    public string? DeptName { get; set; }
    public string? Position { get; set; }
    public string? JobTitle { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string Role { get; set; } = "sales_user";
    public bool IsActive { get; set; }
    public bool HasUserAccount { get; set; }

    // ── 20261005작5 §2-1 — 서버 EmployeeListDto 와 짝(#12) ──
    /// <summary><c>owner</c>(대표) · <c>active</c>(사용중) · <c>suspended</c>(사용중지) · <c>none</c>(미등록). HasUserAccount 와 별개.</summary>
    public string AccountStatus { get; set; } = "none";
    /// <summary>퇴사자인가(<c>is_active=0 OR is_resigned=1</c> · MDB 이관 퇴사자 포함)</summary>
    public bool IsLeaver { get; set; }
    /// <summary>사원계정(로그인 아이디). 없으면 null. 사원 이메일(Email)과 별개.</summary>
    public string? LoginId { get; set; }

    // ── 재직 상태 (작 2026-08-14, 사장님 지시 "퇴사직원 숨김처리") ──
    // 서버 EmployeeListDto 와 짝이다. 한쪽만 고치면 값이 안 실려 온다(헌법 #12).
    /// <summary>퇴사자인가.</summary>
    public bool IsResigned { get; set; }
    /// <summary>퇴사일(소급 퇴사 가능).</summary>
    public DateTime? ResignDate { get; set; }
    /// <summary><c>active</c> · <c>absence</c>(휴직) · <c>leave</c>(연차).</summary>
    public string? WorkStatus { get; set; }

    /// <summary>
    /// 화면에 보여줄 상태 한 마디. 작(2026-08-14).
    /// </summary>
    /// <remarks>
    /// 🔴 종전엔 <c>IsActive ? "재직" : "비활성"</c> 둘뿐이라 <b>퇴사자와 휴직자가 같은 말</b>이었다.
    /// 인사 담당자에게 "비활성"은 아무 정보도 아니다 — 무슨 일이 있었는지를 알려준다.
    /// </remarks>
    public string StatusLabel =>
        IsResigned ? "퇴사"
        : !IsActive ? "비활성"
        : WorkStatus switch
        {
            "absence" => "휴직",
            "leave" => "연차",
            _ => "재직"
        };

    // 작20260429 연차 관리 (사장님 결재): 그리드 인라인 편집·저장
    public decimal AnnualLeaveTotal { get; set; }
    public decimal AnnualLeaveUsed { get; set; }
    public decimal AnnualLeaveRemaining => AnnualLeaveTotal - AnnualLeaveUsed;

    // ── 작20260822작1 G1 결재자 후보 판정 (사장님 결재 2026-08-23) ──
    // 서버 EmployeeListDto 와 짝이다. 한쪽만 고치면 값이 안 실려 온다(헌법 #12).
    // 대표 표시는 결재자 후보와 일반 사원 목록이 모두 채운다(20261230 결함 19). 결재 권한은 후보 조회만 채운다.

    /// <summary>부모계정(대표이사)인가. 서버가 <c>users.is_parent</c> 로 판정해 내려준다.</summary>
    public bool IsParentAccount { get; set; }

    /// <summary>
    /// APPROVAL 권한을 실제로 가졌는가.
    /// 🔴 <b>"결재 가능" 을 이 값 하나로 판정하지 마라</b> — 부모계정은 이 값이 <c>false</c>
    ///    여도 결재한다(권한검사가 user_permissions 를 보기 전에 통과시킨다).
    ///    결재 가능 여부는 <c>IsParentAccount || HasApprovalPermission</c> 이다.
    /// </summary>
    public bool HasApprovalPermission { get; set; }

    /// <summary>
    /// 결재선 <b>마지막</b> 단계에 놓을 수 있는가 = 대표이사인가. 작20260822작1 G1-[A].
    /// 🔴 <c>Position</c> 문자열로 판정하지 않는다 — 실측에서 대표인데도 <c>null</c> 이었다.
    /// </summary>
    public bool CanBeFinalApprover => IsParentAccount;

    /// <summary>이 사람을 결재선 마지막에 놓았을 때 보일 글. 대표면 없다. 저장을 막지는 않는다.</summary>
    public string? FinalApproverNotice => CanBeFinalApprover ? null
        : $"마지막 결재자가 대표님이 아닙니다(현재: {EmpName}). 이대로 저장하면 전결로 보아 이 분의 결재로 끝나고 바로 반영됩니다.";
}

/// <summary>
/// 작20260429 연차 저장 요청 모델 (사장님 결재).
/// </summary>
public sealed class UpdateAnnualLeaveModel
{
    public decimal AnnualLeaveTotal { get; set; }
    public decimal AnnualLeaveUsed { get; set; }
}

/// <summary>
/// 작20260429 (사장님 결재): 대시보드 월간 연차 캘린더 응답 모델.
/// </summary>
public sealed class LeaveCalendarModel
{
    public int Year { get; set; }
    public int Month { get; set; }
    public int DayCount { get; set; }
    public List<LeaveCalendarRowModel> Rows { get; set; } = new();
    public int TotalLeaveCount { get; set; }
    public string? TopUserName { get; set; }
    public decimal TopUserDays { get; set; }
}

public sealed class LeaveCalendarRowModel
{
    public string EmployeeId { get; set; } = string.Empty;
    public string EmpName { get; set; } = string.Empty;
    public string? Position { get; set; }
    public decimal AnnualLeaveTotal { get; set; }
    public decimal AnnualLeaveUsed { get; set; }
    public decimal AnnualLeaveRemaining => AnnualLeaveTotal - AnnualLeaveUsed;
    public List<LeaveCalendarCellModel> Cells { get; set; } = new();
}

public sealed class LeaveCalendarCellModel
{
    public DateTime Date { get; set; }
    public string LeaveType { get; set; } = "annual";
    public decimal LeaveDays { get; set; }
    public string Status { get; set; } = "approved";
}

/// <summary>
/// 사원 입력 그리드 편집 모델이다.
/// </summary>
public sealed class EmployeeEditModel
{
    public string EmpName { get; set; } = string.Empty;
    public string? DeptId { get; set; }
    public string? DeptName { get; set; }
    public string? Position { get; set; }
    public string? JobTitle { get; set; }
    public string EmpType { get; set; } = "regular";

    /// <summary>
    /// 주당 소정근로시간(약정). <c>null</c> = 미정.
    /// </summary>
    /// <remarks>
    /// 🔴 작(2026-08-13) 단계4. 연차·주휴·4대보험이 이 숫자로 갈린다(주 15시간이 갈림길).
    /// 고용형태만으로는 판정이 안 된다 — 같은 알바라도 주 20시간과 10시간은 법적 취급이 다르다.
    /// ⚠️ 기본값을 40 으로 두지 않는다. 모르는 것을 아는 척 채우면 그 값으로 연차가
    /// 계산되고 틀린 줄도 모른 채 법정 미달이 된다(반자동 원칙, 사장님 2026-08-12).
    /// </remarks>
    public decimal? WeeklyHours { get; set; }

    public DateTime JoinDate { get; set; } = DateTime.Today;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string Role { get; set; } = "sales_user";
}

/// <summary>
/// 고용형태 표시 이름. 화면·명세서가 이걸 쓴다.
/// </summary>
/// <remarks>
/// 🔴 사장님 지시(2026-08-12): <i>"정직원이냐, 알바냐, 계약직이냐, 무기계약직이냐 에 따라서도 달라짐"</i>
/// 종전엔 <c>EmployeePage.razor</c> 마크업에 "정규직"·"파트타임" 이 하드코딩돼 있었고
/// <b>무기계약직이 아예 없었다</b>. 한 곳에서만 정해 다른 화면이 생겨도 말이 안 갈리게 한다.
///
/// <para>
/// ⚠️ 값(<c>regular</c>·<c>part</c> …)은 DB 에 저장된 그대로다. <b>값은 안 바꾸고 보이는 말만 바꿨다</b> —
/// 값을 바꾸면 기존 행이 매칭 실패하는데 <c>EmployeeConfiguration.ParseEmpType</c> 이 그걸
/// 조용히 <c>Regular</c> 로 폴백해 <b>화면엔 정직원으로 보이면서 DB엔 딴 값이 남는다</b>.
/// </para>
///
/// ⚠️ 서버(<c>HitPan.Domain.Enums.EmployeeTypeLabels</c>)에도 같은 표가 있다.
/// Web 이 Domain 을 참조하지 않아(계층 경계) 각자 둔다 — <b>한쪽을 고치면 다른 쪽도 고친다</b>.
/// (게이트: EmployeeTypeLabelGuardTests)
/// </remarks>
public static class EmployeeTypeLabels
{
    public const string Regular = "정직원";
    public const string Contract = "계약직";
    public const string Part = "알바(단시간)";
    public const string Dispatch = "파견";
    public const string Permanent = "무기계약직";
    public const string Daily = "일용직";

    /// <summary>DB 값(소문자) → 사람이 읽는 이름.</summary>
    public static string Of(string? empType) => empType?.ToLowerInvariant() switch
    {
        "regular" => Regular,
        "contract" => Contract,
        "part" => Part,
        "dispatch" => Dispatch,
        "permanent" => Permanent,
        "daily" => Daily,
        // 모르는 값은 감추지 않고 그대로 보여준다 — 조용히 "정직원" 으로 보이면
        // 오염을 영영 못 찾는다.
        _ => string.IsNullOrWhiteSpace(empType) ? "-" : empType!
    };
}

/// <summary>
/// 부서 드롭다운 모델이다.
/// </summary>
public sealed class DepartmentModel
{
    public string DeptId { get; set; } = string.Empty;
    public string DeptName { get; set; } = string.Empty;
}

/// <summary>
/// 연차 신청 목록 모델이다.
/// </summary>
public sealed class LeaveRequestModel
{
    public string RequestId { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string LeaveType { get; set; } = "annual";
    public decimal LeaveDays { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string Status { get; set; } = "pending";
    public string? Reason { get; set; }
    public string? RejectReason { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>대기 중인 결재 문서가 걸려 있는가(서버가 내려준다).</summary>
    public bool InApproval { get; set; }
    /// <summary>결재 중이어도 이 화면에서 처리할 수 있는가(서버가 내려준다).</summary>
    public bool CanProcess { get; set; }
    /// <summary>승인 · 반려 단추 대신 「결재 중」으로 보일 줄인가. 막는 것은 서버다.</summary>
    public bool ShowInApproval => Status == "pending" && InApproval && !CanProcess;
}

/// <summary>
/// 사원 상세 패널 표시 모델이다.
/// </summary>
public sealed class EmployeeDetailModel
{
    public string EmployeeId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string? UserId { get; set; }
    public string EmpNo { get; set; } = string.Empty;
    public string EmpName { get; set; } = string.Empty;
    public string? DeptId { get; set; }
    public string? DeptName { get; set; }
    public string? Position { get; set; }
    public string? JobTitle { get; set; }
    public string EmpType { get; set; } = "regular";

    /// <summary>주당 소정근로시간(약정). <c>null</c> = 미정. 작(2026-08-13) 단계4.</summary>
    public decimal? WeeklyHours { get; set; }

    /// <summary>고용형태를 사람이 읽는 말로. 모르는 값은 감추지 않고 그대로 보여준다.</summary>
    public string EmpTypeLabel => EmployeeTypeLabels.Of(EmpType);

    public DateTime JoinDate { get; set; }
    public DateTime? ResignDate { get; set; }
    public string? BirthDate { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string Role { get; set; } = "sales_user";
    public bool IsActive { get; set; }
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    // ── 20261005작5 §2-1 — 서버 EmployeeDetailDto 와 짝(#12) ──
    /// <summary><c>owner</c>(대표) · <c>active</c>(사용중) · <c>suspended</c>(사용중지) · <c>none</c>(미등록)</summary>
    public string AccountStatus { get; set; } = "none";
    /// <summary>퇴사자인가(<c>is_active=0 OR is_resigned=1</c>)</summary>
    public bool IsLeaver { get; set; }
    /// <summary>사원계정(로그인 아이디). 없으면 null.</summary>
    public string? LoginId { get; set; }
}

/// <summary>
/// 연차 신청 생성 요청 모델이다.
/// </summary>
public sealed class CreateLeaveRequestModel
{
    public string EmployeeId { get; set; } = string.Empty;
    public string LeaveType { get; set; } = "annual";
    public decimal LeaveDays { get; set; } = 1.0m;
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime EndDate { get; set; } = DateTime.Today;
    public string? Reason { get; set; }
}

/// <summary>
/// 퇴사 처리 결과 모델이다. 작(2026-08-12) 단계0, 검증팀 P1-5 봉합.
/// </summary>
/// <remarks>
/// 화면이 <b>실제로 일어난 일만</b> 말하게 하려고 결과를 받는다.
/// 앞서는 성공하면 무조건 "로그인 계정도 함께 차단됐습니다" 라고 안내했는데,
/// 계정이 없는 사원(실측 12명 중 11명)에게도 같은 문구가 떴다 — 되는 척이다.
/// </remarks>
public sealed class EmployeeResignResultModel
{
    /// <summary>로그인 계정을 실제로 차단했는가. 계정이 없거나 대표계정이면 false.</summary>
    public bool AccountBlocked { get; set; }
}

/// <summary>
/// 퇴사 처리 사전 점검 결과 모델이다. 작(2026-08-12) 그룹웨어 단계0 P0-B.
/// </summary>
/// <remarks>
/// 퇴사를 <b>막지 않는다.</b> 무슨 일이 벌어지는지 알려주고 사람이 판단한다(반자동 원칙).
/// </remarks>
public sealed class EmployeeResignPrecheckModel
{
    /// <summary>이 사원이 결재자·대결자로 걸려 있는 결재선 수.</summary>
    public int ApprovalLineCount { get; set; }

    /// <summary>이 사원이 올린 진행 중 결재 건수.</summary>
    public int PendingRequestCount { get; set; }

    /// <summary>이 사원이 결재자로 든 종류의 진행 중 결재 건수(결함 24). 퇴사하면 회수된다.</summary>
    public int PendingToApproveCount { get; set; }

    /// <summary>이 사원이 빠진 뒤의 결재선(결함 24).</summary>
    public List<ResignApprovalLineModel> ApprovalLines { get; set; } = new();

    /// <summary>퇴사 창에 보이는 회수 안내. 회수될 문서가 없으면 null.</summary>
    public string? RecallNotice => PendingToApproveCount == 0 ? null
        : $"이 사람이 결재할 문서 {PendingToApproveCount}건은 회수됩니다. 신청자가 다시 올려야 합니다.";

    /// <summary>퇴사한 뒤 묻는 글(결함 24 · DC-267). 결재자로 든 결재선이 없었으면 null.</summary>
    /// <remarks>누가 마지막 결재자가 됐는지 보이고, 바꿀지 그대로 둘지는 대표가 고른다. 자동으로 바꾸지 않는다.</remarks>
    public string? ApprovalLineQuestion => ApprovalLines.Count == 0 ? null
        : "결재자가 퇴사했습니다. 결재선을 변경하시겠습니까? 유지하시겠습니까?\n\n"
          + string.Join("\n", ApprovalLines.GroupBy(l => l.AfterText)
              .Select(g => $"· {string.Join(", ", g.Select(l => l.DocTypeLabel))} — {g.Key}"));

    /// <summary>로그인 계정 보유 여부. 있으면 퇴사 시 함께 차단된다.</summary>
    public bool HasUserAccount { get; set; }

    /// <summary>알릴 것이 있는가.</summary>
    public bool HasWarning => ApprovalLineCount > 0 || PendingRequestCount > 0;
}

/// <summary>결재자가 퇴사한 뒤 결재선 하나의 모습(결함 24). 서버 ResignApprovalLineDto 와 짝(#12).</summary>
public sealed class ResignApprovalLineModel
{
    public string DocTypeLabel { get; set; } = string.Empty;
    public string? FinalApproverName { get; set; }
    public bool FinalIsOwner { get; set; }

    public string AfterText => string.IsNullOrWhiteSpace(FinalApproverName)
        ? "남은 결재자가 없습니다. 결재자를 정해야 새 문서를 결재에 올릴 수 있습니다."
        : $"이제 마지막 결재자는 {FinalApproverName}입니다."
          + (FinalIsOwner ? "" : " 대표님이 아니므로, 유지하면 이 분의 결재로 끝나고 바로 반영됩니다.");
}

/// <summary>내 연차 한 줄(GET api/employees/me · 20261229 결함 5). 서버 MyLeaveSummaryDto 와 짝(#12).</summary>
public sealed class MyLeaveSummaryModel
{
    public string EmpNo { get; set; } = string.Empty;
    public string EmpName { get; set; } = string.Empty;
    public string? DeptName { get; set; }
    public decimal AnnualLeaveTotal { get; set; }
    public decimal AnnualLeaveUsed { get; set; }
    public decimal AnnualLeaveRemaining => AnnualLeaveTotal - AnnualLeaveUsed;
}
