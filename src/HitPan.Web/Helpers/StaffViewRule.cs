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
    /// 결함 97 — 켤 때는 <see cref="ShowCell"/> 이 그리는 칸만 켠다. 안 그리는 칸의 저장된 값은 바꾸지 않는다.
    /// </summary>
    public static void SetAllMenus(IEnumerable<MenuPermissionModel> rows, bool value)
    {
        foreach (var p in rows)
        {
            if (value && OneByOneMenus.Contains(p.MenuCode, StringComparer.OrdinalIgnoreCase)) continue;
            if (!value || ShowCell(p.MenuCode, "view")) p.CanView = value;
            if (!value || ShowCell(p.MenuCode, "create")) p.CanCreate = value;
            if (!value || ShowCell(p.MenuCode, "update")) p.CanUpdate = value;
            if (!value || ShowCell(p.MenuCode, "delete")) p.CanDelete = value;
            if (!value || ShowCell(p.MenuCode, "export")) p.CanExport = value;
        }
    }

    /// <summary>전체허용 · 전체해제 단추 아래 글(두 화면).</summary>
    public const string SelectAllNote =
        "「급여」 · 「직권 결재」 · 「직원 계정 관리」는 전체허용으로 켜지지 않습니다. 맡길 직원에게만 그 줄에서 따로 켜 주세요.";

    /// <summary>
    /// 권한표의 다섯 칸 가운데 <b>일부만</b> 그리는 줄과 그 칸. 여기 없는 줄은 다섯 칸을 모두 그린다.
    /// 뺀 칸은 서버가 보는 곳이 없다 — 켜도 달라지는 것이 없는 칸은 안 그린다. 저장된 옛 값은 지우지 않는다.
    /// </summary>
    private static readonly Dictionary<string, string[]> DrawnCells = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HR"] = new[] { "view" },                                // 결함 4
        ["PARTNER"] = new[] { "update", "delete" },               // 결함 97 — 업체 특별단가만. 업체 등록 · 고침은 대표 계정만
        ["TAX_INVOICE"] = new[] { "view", "create", "delete", "export" },   // 결함 97 · 98
        ["STOCK"] = new[] { "view", "create" }                    // 결함 97
    };

    /// <summary>
    /// 결함 98 — 「출력」 칸을 그리는 줄. 서버가 문서를 내보낼 때 보는 줄뿐이고 다른 줄에는 안 그린다.
    /// <c>USERS</c> 는 문서가 아니다 — 옛 권한 화면의 「전체허용」이 이 줄에 남기는 자국(네 칸)으로 서버가 단계를 가르므로 그대로 둔다.
    /// </summary>
    private static readonly HashSet<string> ExportMenus = new(StringComparer.OrdinalIgnoreCase)
    {
        "QUOTATION", "SALES_ORDER", "DELIVERY", "TAX_INVOICE", "PURCHASE_ORDER", "PURCHASE", "USERS"
    };

    /// <summary>권한표에서 이 줄의 이 칸을 그리는가. <paramref name="action"/> = view · create · update · delete · export. 권한 화면 셋이 이것으로만 가른다.</summary>
    public static bool ShowCell(string? menuCode, string action) =>
        (action != "export" || ExportMenus.Contains(menuCode ?? ""))
        && (!DrawnCells.TryGetValue(menuCode ?? "", out var cells) || cells.Contains(action, StringComparer.Ordinal));

    /// <summary>권한표의 한 줄 아래에 보일 글. 없으면 <c>null</c>.</summary>
    public static string? MenuRowNote(string? menuCode) =>
        string.Equals(menuCode, "HR", StringComparison.OrdinalIgnoreCase) // 결함 4
            ? "전 직원의 근태 · 초과근무 · 연차와 사원 목록을 봅니다. 자기 출퇴근과 초과근무 · 경비 신청은 이 칸 없이도 할 수 있습니다."
        : string.Equals(menuCode, "APPROVAL_OVERRIDE", StringComparison.OrdinalIgnoreCase)
            ? "「수정」을 켜야 대신 결재할 수 있습니다(「결재」 조회도 함께). 급여명세서는 「급여」 조회까지 켜야 합니다."
        : string.Equals(menuCode, "PURCHASE", StringComparison.OrdinalIgnoreCase) // 결함 3
            ? "수정 = 고침 · 확정, 삭제 = 지우기 · 반품 취소"
        : string.Equals(menuCode, "PARTNER", StringComparison.OrdinalIgnoreCase) // 결함 97 — 아래 네 줄
            ? "업체 특별단가를 맡길 때 켭니다. 수정 = 저장, 삭제 = 지우기. 업체 등록 · 고침 · 삭제는 대표 계정만 합니다."
        : string.Equals(menuCode, "TAX_INVOICE", StringComparison.OrdinalIgnoreCase)
            ? "등록 = 발행 · 마이너스 계산서, 삭제 = 발행 취소. 발행하려면 「거래명세서」 조회도 함께 켜 주세요."
        : string.Equals(menuCode, "DELIVERY", StringComparison.OrdinalIgnoreCase)
            ? "판매반품 포함. 수정 = 고침 · 확정, 삭제 = 지우기 · 취소. 취소하면 국세청에 보내기 전인 계산서도 함께 취소됩니다."
        : string.Equals(menuCode, "STOCK", StringComparison.OrdinalIgnoreCase)
            ? "등록 = 실사 조정 · 이송"
            : null;

    /// <summary>
    /// 20261230 결함 97 — 업데이트 안내. 권한 설정 화면 위에 펼쳐 보인다(접을 수 있음). 이 글 없이 내보내지 않는다(시험이 막는다).
    /// 끝 문장(인쇄 · 메일)은 결함 98.
    /// </summary>
    public const string UpdateGuide =
        "판매 · 매입 · 재고 권한을 이제 「권한 설정」에서 사람마다 정합니다. "
        + "업데이트한 뒤 맡은 직원에게 「견적서 · 수주서 · 거래명세서(판매반품 포함) · 세금계산서 · 발주서 · 매입명세서 · 재고현황」 칸을 켜 주세요. "
        + "켜기 전에는 그 화면을 쓸 수 없습니다. "
        + "「등록」을 켤 때는 같은 줄의 「조회」도 함께 켜 주세요. "
        + "「세금계산서」는 새로 생긴 칸이라 전에 「전체허용」한 직원도 꺼져 있습니다. "
        + "계산서를 발행할 직원은 「세금계산서」의 조회 · 등록과 「거래명세서」의 조회를 함께 켜 주세요. "
        + "업체 특별단가는 「업체마스터」의 수정(저장) · 삭제(지우기)를 켠 직원도 할 수 있습니다. "
        + "예전에 켜 둔 칸은 그대로 적용되니 함께 확인해 주세요. "
        + "문서를 인쇄하거나 엑셀 · PDF로 받거나 메일 · 팩스로 보낼 직원은 그 문서의 「조회」와 「출력」을 함께 켜 주세요.";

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
