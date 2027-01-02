using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;

namespace HitPan.Application.Services;

/// <summary>결재 서비스 — 설정·라인·문서·이력 CRUD</summary>
public class ApprovalService : IApprovalService
{
    private readonly IDbConnection _db;

    // 문서유형 라벨 매핑
    private static readonly Dictionary<string, string> DocTypeLabels = new()
    {
        ["quotation"]        = "견적서",
        ["sales_order"]      = "수주서",
        ["delivery"]         = "거래명세서",
        ["purchase_order"]   = "발주서",
        ["receipt"]          = "매입명세서",
        // 14차 P2 봉합: 종전 "return" 단일 라벨은 결재 트리거가 쓰는 docType(sales_return·purchase_return)과
        //   불일치해, 결재선 설정 화면에서 켜도 트리거 조회(doc_type=@DocType)가 lineCount=0 → 반품 결재가
        //   영영 미생성됐다. 트리거 docType 과 1:1 정합하도록 매출·매입반품으로 분리한다.
        ["sales_return"]     = "매출반품",
        ["purchase_return"]  = "매입반품",
        ["expense"]          = "경비",
        ["leave"]            = "휴가",
        ["overtime"]         = "초과근무",
        // 작(2026-08-13) 단계3: 업무보고서 4종(사장님 지시 2026-08-12).
        // 🔴 라벨을 빠뜨리면 결재함에 "report_daily" 같은 영문 코드가 그대로 뜬다
        //    (고객 노출 영역 개발용어 금지). MapLabels 가 GetValueOrDefault(docType) 로
        //    폴백하기 때문에 500 이 안 나고 조용히 영문이 보인다.
        ["report_daily"]     = "일일보고서",
        ["report_weekly"]    = "주간보고서",
        ["report_monthly"]   = "월간보고서",
        ["report_incident"]  = "경위서",
        // 작(2026-08-24) 작3 — 출장·외근보고서. 사장님: "보고서관리 : 출장/외근보고서 추가"
        // 🔴 여기 빠뜨리면 결재 설정 화면에 행이 안 떠서 켤 수 없고 ⇒ 상신이 조용히 죽는다.
        ["report_business"]  = "출장·외근보고서",
        // ── 작20260823작1 [D] 창구 통합 — 필터2 에 있어야 할 2종을 채운다 ──
    //   사장님: "창구 하나로 통합하기 위해서 추가 해야 되는 부분들 추가하고,
    //            뺴야되는 ERP영역은 모두 빼"
    //
    // 🔴 등재가 먼저다. 8/21 휴직 P0 가 정확히 반대였다 —
    //    AbsenceService 는 처음부터 "absence" 로 상신을 불렀는데 이 사전에 없어서
    //    설정 화면에 행이 안 떴고 ⇒ 켤 방법이 없고 ⇒ 상신이 조용히 죽었다.
    //    화면은 결재상신 버튼을 보여주는데 눌러도 아무 일이 없었다.
    //    ⇒ 트리거를 먼저 붙이면 같은 사고가 난다. 사전 등재부터 한다.
    //
    // ⚠️ 이 둘은 아직 상신 트리거가 없다(등재만). 트리거는 뒤 단계다.
    //    resignation    화면·표 신설이 남았다(⑤ 신규 메뉴)
    //                   ※ 퇴사 처리는 이미 멀쩡하다(EmployeeResignDialog·ResignAsync).
    //                     없는 것은 "직원이 올리는 문서" 쪽이다.
    //    labor_contract 화면 3개(Create/List/Sign)와 labor_contracts 표가 이미 있다.
    //                   신규가 아니라 배선이다 — 결재로 넘기는 연결만 없다.
    ["resignation"]      = "사직서",
    ["labor_contract"]   = "전자근로계약서",
    // 🔴 20260826작6 — 급여명세서. 사장님: "급여명세는 **대표이사 결재**로 넘길거임."
    //   ⚠️ 이 표에 없으면 결재선 설정 화면에 「급여명세서」 행이 안 뜬다 ⇒ is_enabled 를
    //     켤 수 없고 ⇒ 트리거가 'if (!setting.IsEnabled) return;' 로 조용히 끝난다.
    //     화면은 상신 버튼을 보여주는데 눌러도 아무 일이 안 일어난다(바로 아래 absence 사고와 같은 자리).
    //   ⚠️ **결재자를 코드로 정하지 않는다** — 사장님(2026-08-26): "회사마다 조직구조가 다르기
    //     때문에 자동으로 정의하지 말것". 대표이사가 결재하는 회사도, 관리이사가 하는 회사도
    //     있다. 누가 결재하는지는 고객이 결재선 설정에서 정한다(헌법 #11).
    ["payslip"]          = "급여명세서",
    // 20261230 결함 69 — 근태 월마감. 결재선의 마지막 결재에서 마감된다.
    ["attendance_closing"] = "근태 마감",
    // 작(2026-08-21) P0 봉합: 휴직(absence) 이 여기 없어서 결재가 구조적으로 불가능했다.
        // 🔴 AbsenceService 는 처음부터 "absence" 로 상신을 불렀는데, 설정 행은 이 사전을
        //    순회해(GetSettingsAsync) 만들어지므로 화면에 "휴직" 행이 아예 뜨지 않았다
        //    → is_enabled 를 켤 방법이 없다 → TryCreateApprovalAsync 가
        //    'if (!setting.IsEnabled) return;' 로 조용히 종료했다.
        //    화면은 "결재상신" 버튼을 보여주는데 눌러도 아무 일이 없었다.
        // ⚠️ 이 항목을 지우면 휴직 결재가 다시 죽는다. 가드시험이 지킨다
        //    (ApprovalDocTypeWiringGuardTests.휴직_상신_docType_이_설정화면_목록에_있다).
        ["absence"]          = "휴직"
    };

    /// <summary>
    /// 업무보고서 결재 문서유형 접두. <c>ReportTypes.DocTypePrefix</c> 와 같은 값이다.
    /// </summary>
    /// <remarks>
    /// ⚠️ Application 계층 안이라 DTO 를 참조할 수 있지만, 이 클래스는 DTO 의존을 최소로 두고 있어
    /// 문자열만 둔다. <b>둘 중 하나를 바꾸면 다른 쪽도 바꿔야 한다</b>(게이트: ReportGuardTests).
    /// </remarks>
    private const string ReportDocTypePrefix = "report_";

    /// <summary>
    /// 원본 표(<c>leave_requests</c>·<c>hr_reports</c>)의 <c>reject_reason</c> 컬럼 폭.
    /// </summary>
    private const int RejectReasonMaxLength = 200;

    /// <summary>
    /// 휴직 승인 시 사원에게 넣는 <c>work_status</c> 값.
    /// </summary>
    /// <remarks>
    /// 🔴 <c>WorkStatusLabels.Absence</c> 와 <b>같은 값이어야 한다.</b> 문자열을 여기서 지어내면
    /// 휴직 화면 경로와 결재 경로가 서로 다른 값을 넣어 조직도·급여 판정이 갈린다.
    /// (게이트: ApprovalDocTypeWiringGuardTests.휴직_결재승인은_원본과_사원상태를_함께_반영한다)
    /// </remarks>
    private const string AbsenceWorkStatus = DTOs.Leave.WorkStatusLabels.Absence;

    /// <summary>
    /// 휴직 결재 승인 시 원본에서 읽어야 하는 값. 시작일로 <c>active</c>/<c>approved</c> 를 가른다.
    /// </summary>
    private sealed class AbsenceSyncRow
    {
        public string EmployeeId { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
    }

    /// <summary>
    /// 반려 사유를 원본 표 컬럼 폭에 맞게 자른다.
    /// </summary>
    /// <remarks>
    /// 🔴 봉합 (2026-08-13, 단계3 검증 P0-2): 결재 의견은 <c>approval_history.comment</c> 가
    /// <b>varchar(500)</b> 인데 원본 표의 <c>reject_reason</c> 은 <b>varchar(200)</b> 이다.
    /// 결재함 입력칸은 자유서술(<c>Lines="3"</c>)이라 201자가 흔히 들어오고, MariaDB 가
    /// <c>STRICT_TRANS_TABLES</c> 라 <c>ERROR 1406 Data too long</c> 이 난다. 이 UPDATE 는
    /// 결재 트랜잭션 <b>안</b>에 있어서 예외가 나면 결재 이력·상태 전이까지 <b>전부 롤백</b>된다
    /// ⇒ <b>사유를 길게 쓸수록 반려를 못 하는</b> 상태였다(실측 재현: ERROR 1406).
    ///
    /// 사유 전문은 <c>approval_history.comment</c> 에 500자 그대로 남으므로 잃는 것이 없다.
    /// 여기 값은 작성자 화면에 바로 보여주기 위한 사본이다.
    ///
    /// ⚠️ 자르는 기준은 <b>글자 수</b>다 — <c>varchar(200)</c> 은 바이트가 아니라 문자 200개이고
    /// (실측: 한글 200자 = CHAR_LENGTH 200 / LENGTH 600) utf8mb4 에서 안전하다.
    /// 다만 이모지 등 서로게이트 쌍은 <c>string</c> 인덱스가 반쪽을 자를 수 있어
    /// <see cref="System.Globalization.StringInfo"/> 로 문자 단위를 지킨다.
    ///
    /// 🔴 연차(<c>leave</c>)도 같은 결함을 갖고 있었다. 내가 만든 보고서 배선이 그것을
    /// 복제한 것이라, 새 자리만 고치지 않고 <b>두 자리를 같은 헬퍼로</b> 봉합한다.
    /// </remarks>
    internal static string? TruncateRejectReason(string? reason)
    {
        if (string.IsNullOrEmpty(reason))
        {
            return reason;
        }

        var si = new System.Globalization.StringInfo(reason);
        return si.LengthInTextElements <= RejectReasonMaxLength
            ? reason
            : si.SubstringByTextElements(0, RejectReasonMaxLength);
    }

    // 상태 라벨 매핑
    private static readonly Dictionary<string, string> StatusLabels = new()
    {
        ["pending"]   = "대기",
        ["approved"]  = "승인",
        ["rejected"]  = "반려",
        ["cancelled"] = "취소"
    };

    // 결재 액션 라벨
    private static readonly Dictionary<string, string> ActionLabels = new()
    {
        ["approved"] = "승인",
        ["rejected"] = "반려"
    };

    // 수금/지급 수단 라벨
    public static readonly Dictionary<string, string> MethodLabels = new()
    {
        ["cash"]          = "현금",
        ["bank_transfer"] = "계좌이체",
        ["check"]         = "수표",
        ["card"]          = "카드",
        ["note"]          = "어음"
    };

    private readonly IAuditService _audit;

    // 작(2026-08-13) 단계2, 검증팀 P0-1 봉합: 결재 알림.
    // 🔴 처음에는 자동 트리거(ApprovalTriggerHelper)에만 알림을 붙였다. 그런데 결재가 도는 경로는
    //    셋이다 — ①자동 트리거 ②수동 상신(CreateApprovalAsync) ③승인 후 다음 결재자(ProcessAsync).
    //    ②③이 비어 있으면 1단계 결재자만 알림을 받고 2·3단계는 아무 신호도 못 받는다.
    //    사이드바 뱃지가 최초 1회 조회뿐이라(이 작업의 출발점) 새로고침 전엔 아무도 모른다
    //    ⇒ 결재선 2단 이상 고객사에서 첫 단계 이후 결재가 조용히 멈춘다(헌법 #20).
    private readonly INotificationService? _notifier;

    /// <summary>
    /// 🔴 <b>ERP 문서종류 — 그룹웨어 결재 창구에서 뺀다</b> (작20260823작1 [A]).
    /// </summary>
    /// <remarks>
    /// <para>
    /// 사장님: <i>"erp와 그룹웨어 결재를 묶으면 안됨. 분리해"</i>
    /// <i>"erp 자료는 '확정' 이라는 단계가 이미 있음"</i>
    /// <i>"이거 넣고 결재 돌리면 난리난다. 하루에 수십수백건씩 견적, 발주, 거래가 잡힐텐데"</i>
    /// </para>
    /// <para>
    /// 🔴 <b>왜 사전에서 지우지 않고 집합으로 거르나.</b>
    /// <see cref="DocTypeLabels"/> 는 <b>두 가지 일</b>을 한다 —
    /// 설정 화면 목록을 만들고(<c>GetSettingsAsync</c>), <b>라벨을 찾아준다</b>
    /// (<c>MapLabels</c> 계열 2곳). 사전에서 지우면 이미 있는 ERP 결재 문서가
    /// <c>GetValueOrDefault(docType)</c> 폴백을 타서 화면에 <b><c>delivery</c> 같은 영문 코드</b>가 뜬다.
    /// 500 이 안 나고 <b>조용히</b> 영문이 보인다(고객 노출 개발용어 금지).
    /// ⇒ <b>사전은 살리고, 목록 만들 때만 거른다.</b>
    /// </para>
    /// <para>
    /// ⚠️ <b>개수를 세지 않는다.</b> 실측상 견적·수주·발주는 상신 트리거가 <b>0건</b>이라
    /// "켜도 아무 일이 안 일어나는" <b>가짜 스위치</b>다. 트리거가 있는 4종은 실제로
    /// 결재함을 덮고, 없는 3종은 거짓말을 한다 — <b>7종 전부 뺀다.</b>
    /// 사장님: <i>"4종이던 1종이던 erp 결재 도는것 자체가 이미 문제"</i>
    /// </para>
    /// <para>
    /// 🔴 <c>expense</c>(경비)는 <b>여기 없다.</b> 경비는 그룹웨어다 —
    /// 사장님 지시대로 영수증 첨부·지출결의서 형태로 결재에 올라간다.
    /// </para>
    /// </remarks>
    private static readonly HashSet<string> ErpDocTypes = new()
    {
        "quotation", "sales_order", "delivery",
        "purchase_order", "receipt",
        "sales_return", "purchase_return"
    };

    /// <summary>
    /// 이 문서종류가 <b>ERP</b> 인가 — 그룹웨어 결재 창구에서 뺄 대상인가.
    /// </summary>
    /// <remarks>
    /// 🔴 <c>ApprovalTriggerHelper</c> 가 <b>상신 입구에서</b> 이걸 물어 되돌린다.
    /// 호출부 4곳에서 각각 지우는 대신 <b>문을 하나로 두고 그 문에서 막는다</b> —
    /// 나중에 누가 새 호출을 추가해도 안 샌다.
    /// </remarks>
    public static bool IsErpDocType(string docType) => ErpDocTypes.Contains(docType);

    /// <summary>
    /// 문서종류의 <b>한글 라벨</b>. 사전에 없으면 코드를 그대로 돌려준다(기존 폴백과 동일).
    /// </summary>
    /// <remarks>
    /// 🔴 ERP 를 목록에서 뺀 뒤에도 <b>이 길은 계속 살아 있어야 한다.</b>
    /// 이미 있는 ERP 결재 문서가 화면에 <c>delivery</c> 같은 <b>영문 코드</b>로 뜨면 안 된다
    /// (500 이 안 나고 조용히 영문이 보인다 — 고객 노출 개발용어 금지).
    /// </remarks>
    public static string GetDocTypeLabel(string docType)
        => DocTypeLabels.GetValueOrDefault(docType, docType);

    public ApprovalService(IDbConnection db, IAuditService audit, INotificationService? notifier = null)
    {
        _db = db;
        _audit = audit;
        _notifier = notifier;
    }

    // ═══════════════════════════════════════════
    // 결재 설정
    // ═══════════════════════════════════════════

    public async Task<List<ApprovalSettingDto>> GetSettingsAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        // 모든 문서유형에 대해 설정 반환 (없으면 기본값)
        var existing = (await _db.QueryAsync<ApprovalSettingDto>(new CommandDefinition(
            """
            SELECT setting_id AS SettingId, doc_type AS DocType,
                   is_enabled AS IsEnabled, threshold_amount AS ThresholdAmount,
                   auto_approve_below AS AutoApproveBelow, max_lines AS MaxLines
            FROM approval_settings
            WHERE tenant_id = @TenantId
            """,
            new { TenantId = tenantId }, cancellationToken: ct))).ToList();

        var result = new List<ApprovalSettingDto>();
        foreach (var (docType, label) in DocTypeLabels)
        {
            // 🔴 작20260823작1 [A] — ERP 는 결재 창구에 올리지 않는다.
            //    ERP 워크플로에는 "확정" 이 이미 있고 그것이 승인 자리를 한다.
            //    여기 두면 거래명세서만으로 결재함이 덮여 사람 결재가 안 보인다.
            //    ⚠️ 사전에서 지운 게 아니라 목록에서만 빼는 것이다 — 라벨은 계속 찾아야 한다.
            if (ErpDocTypes.Contains(docType)) continue;

            var s = existing.FirstOrDefault(x => x.DocType == docType);
            result.Add(new ApprovalSettingDto
            {
                SettingId = s?.SettingId ?? string.Empty,
                DocType = docType,
                DocTypeLabel = label,
                IsEnabled = s?.IsEnabled ?? false,
                ThresholdAmount = s?.ThresholdAmount ?? 0,
                AutoApproveBelow = s?.AutoApproveBelow ?? false,
                MaxLines = s?.MaxLines ?? 3
            });
        }
        return result;
    }

    public async Task SaveSettingAsync(SaveApprovalSettingRequest request, string tenantId, string userId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // UPSERT — 있으면 수정, 없으면 생성
        await _db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO approval_settings
              (setting_id, tenant_id, doc_type, is_enabled, threshold_amount, auto_approve_below, max_lines, created_by, updated_by)
            VALUES
              (UUID(), @TenantId, @DocType, @IsEnabled, @ThresholdAmount, @AutoApproveBelow, @MaxLines, @UserId, @UserId)
            ON DUPLICATE KEY UPDATE
              is_enabled = @IsEnabled,
              threshold_amount = @ThresholdAmount,
              auto_approve_below = @AutoApproveBelow,
              max_lines = @MaxLines,
              updated_by = @UserId,
              updated_at = NOW(6)
            """,
            new
            {
                TenantId = tenantId,
                request.DocType,
                IsEnabled = request.IsEnabled ? 1 : 0,
                request.ThresholdAmount,
                AutoApproveBelow = request.AutoApproveBelow ? 1 : 0,
                request.MaxLines,
                UserId = userId
            }, cancellationToken: ct));
    }

    // ═══════════════════════════════════════════
    // 결재 라인
    // ═══════════════════════════════════════════

    public async Task<List<ApprovalLineDto>> GetLinesAsync(string tenantId, string docType, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var rows = await _db.QueryAsync<ApprovalLineDto>(new CommandDefinition(
            """
            SELECT line_id AS LineId, doc_type AS DocType, seq_no AS SeqNo,
                   approver_id AS ApproverId, approver_name AS ApproverName,
                   role_label AS RoleLabel, delegate_id AS DelegateId,
                   delegate_name AS DelegateName, delegate_start AS DelegateStart,
                   delegate_end AS DelegateEnd,
                   (delegate_id IS NOT NULL
                    AND delegate_start IS NOT NULL AND delegate_end IS NOT NULL
                    AND CURDATE() BETWEEN delegate_start AND delegate_end) AS DelegateActive
            FROM approval_doc_lines
            WHERE tenant_id = @TenantId AND doc_type = @DocType AND is_active = 1
            ORDER BY seq_no
            """,
            new { TenantId = tenantId, DocType = docType }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task SaveLinesAsync(SaveApprovalLinesRequest request, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        // 20261231 — 결재자를 안 고른 줄은 문서가 그 차례에서 멈추고, 기간이 없는 위임은 걸리지 않는다. 저장하지 않고 몇 번째 줄인지 알린다.
        // 이미 저장된 옛 줄은 고치지 않는다. 화면에서 다시 저장할 때 여기서 걸린다.
        foreach (var (line, no) in request.Lines.OrderBy(l => l.SeqNo).Select((l, i) => (l, i + 1)))
        {
            if (string.IsNullOrWhiteSpace(line.ApproverId))
                throw new InvalidOperationException($"{no}번째 줄의 결재자를 고르지 않았습니다. 결재자를 고르거나 그 줄을 지운 뒤 저장해 주세요.");
            if (!string.IsNullOrWhiteSpace(line.DelegateId) && (line.DelegateStart is null || line.DelegateEnd is null))
                throw new InvalidOperationException($"{no}번째 줄에 대신 결재할 사람은 있는데 기간이 없습니다. 위임시작일과 위임종료일을 넣어 주세요.");
        }

        // 라인 비활성화 + 신규 추가를 한 트랜잭션으로 묶어, 중간 실패 시 기존 라인이 사라지지 않게 한다.
        // 20261231 — 확인도 같은 거래에서 한다. 확인하고 저장하는 사이에 결재가 올라가거나 결재자가 퇴사하면 결재선과 어긋난다.
        //   잠그는 차례는 퇴사와 같은 「사원 → 결재 문서 → 결재선」이다. 둘 다 나눠 잠금으로 읽어, 먼저 시작한 쪽이 끝날 때까지 기다린 뒤 그 결과를 본다.
        using var tx = _db.BeginTransaction();
        try
        {
            // P1-7 봉합(2026-06-20): 결재자 유효성 검증. 종전엔 존재하지 않거나 퇴직한 사원도
            // 결재자/위임자로 설정 가능해, 결재 진행 시 "현재 결재자 없음"으로 막혔다. 저장 전에
            // 모든 결재자·위임자 ID 가 활성 사원인지 확인한다.
            var ids = request.Lines
                .SelectMany(l => new[] { l.ApproverId, l.DelegateId })
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .Distinct()
                .ToList();

            if (ids.Count > 0)
            {
                var validIds = (await _db.QueryAsync<string>(new CommandDefinition(
                    "SELECT employee_id FROM employees WHERE tenant_id = @TenantId AND is_active = 1 AND employee_id IN @Ids ORDER BY employee_id LOCK IN SHARE MODE",
                    new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct))).ToHashSet();

                var invalid = ids.Where(id => !validIds.Contains(id)).ToList();
                if (invalid.Count > 0)
                {
                    // 20261230 결함 19 — 이 글이 화면에 그대로 보인다. 사원 번호가 아니라 이름으로 알린다.
                    var gone = (await _db.QueryAsync<string>(new CommandDefinition(
                        "SELECT emp_name FROM employees WHERE tenant_id = @TenantId AND employee_id IN @Ids ORDER BY emp_name",
                        new { TenantId = tenantId, Ids = invalid }, transaction: tx, cancellationToken: ct))).ToList();
                    if (gone.Count < invalid.Count) gone.Add($"사원 목록에 없는 사람 {invalid.Count - gone.Count}명");
                    throw new InvalidOperationException(
                        $"퇴사했거나 사원 목록에 없는 사람은 결재자·위임자로 지정할 수 없습니다: {string.Join(", ", gone)}. 다른 분으로 바꾼 뒤 저장해 주세요.");
                }

                // ── 작20260822작1 G1-[B] 서버측 검사 ([3-V] 동시검증 적발) ──
                //
                // 🔴 화면만 거르면 그것은 규칙이 아니라 권유다.
                //    화면은 결재자 후보를 "부모계정 + APPROVAL 권한자" 로 걸러 보여주지만,
                //    이 엔드포인트는 종전에 **활성 사원인지만** 보고 권한은 안 봤다.
                //    ⇒ 화면을 거치지 않는 저장(직접 호출·옛 화면·자동화)이면 권한 없는 사람이
                //       그대로 결재선에 앉는다. 그러면 그 사람은 결재함에 못 들어가고
                //       (RequirePermission("APPROVAL","view")) **그 문서가 영영 안 간다.**
                //
                // ⚠️ 이 자리는 tenant_admin(대표)만 부를 수 있다 — 권한 상승 구멍이 아니라
                //    **대표가 자기 발등을 찍는 자리**다. 그래서 막는다.
                //
                // 🔴🔴 COALESCE 가 없으면 계정 없는 사원이 검사를 통째로 빠져나간다 (터널 실측 적발).
                //    계정이 없으면 LEFT JOIN 이 실패해 u.is_parent 가 NULL 이 된다. 그러면
                //      NOT (NULL = 1 OR NULL IS NOT NULL)  →  NOT (NULL)  →  NULL
                //    이고, WHERE 는 NULL 을 TRUE 로 보지 않으므로 그 사람은 결과에 안 담긴다.
                //    ⇒ "못 막는 사람" 목록에조차 안 잡혀서 저장이 그냥 통과했다.
                //    ⇒ 제일 확실히 막아야 할 사람(로그인 자체가 안 되는 사람)이 제일 잘 빠져나갔다.
                //    실측: 2026-08-23 터널 test1234 에서 계정 없는 사원을 결재선에 저장 → HTTP 200.
                //    ⚠️ 시험DB 는 이 케이스를 안 만들어 놓쳤다 — 조회는 봤는데 저장을 안 봤다.
                //
                // 🔴 §7 "막지 말고 알린다" 와 어긋나지 않는다.
                //    §7 이 지키는 것은 **이미 저장된 결재선**이다(갑자기 막으면 도는 결재가 선다).
                //    여기는 **지금 새로 저장하는 순간**이라, 막아야 잘못된 결재선이 안 생긴다.
                //    바로 위 퇴직자 검사도 똑같이 저장 시점에 막고 있다 — 같은 판단이다.
                var cannotApprove = (await _db.QueryAsync<string>(new CommandDefinition(
                    """
                    SELECT e.employee_id
                    FROM employees e
                    LEFT JOIN users u
                      ON u.user_id = e.user_id
                     AND u.tenant_id = e.tenant_id
                     AND u.is_deleted = 0
                     AND u.is_active = 1
                    LEFT JOIN user_permissions p
                      ON p.user_id = u.user_id
                     AND p.tenant_id = u.tenant_id
                     AND p.menu_code = 'APPROVAL'
                     AND p.can_view = 1
                    WHERE e.tenant_id = @TenantId
                      AND e.employee_id IN @Ids
                      AND NOT (COALESCE(u.is_parent, 0) = 1 OR p.user_id IS NOT NULL)
                    """,
                    new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct))).ToList();

                if (cannotApprove.Count > 0)
                {
                    // 이름으로 알린다 — ID 를 보여주면 담당자가 누군지 모른다.
                    var names = (await _db.QueryAsync<string>(new CommandDefinition(
                        "SELECT emp_name FROM employees WHERE tenant_id = @TenantId AND employee_id IN @Ids",
                        new { TenantId = tenantId, Ids = cannotApprove }, transaction: tx, cancellationToken: ct))).ToList();

                    throw new InvalidOperationException(
                        $"결재 권한이 없는 사람은 결재자·위임자로 지정할 수 없습니다: {string.Join(", ", names)}. "
                        + "권한설정에서 결재 권한을 먼저 주세요.");
                }
            }

            // 봉합 (2026-06-23, 5차 전수조사 APPR-F2 P1, 사장님 결재 B안):
            //   결재라인(approval_doc_lines)은 doc_type 단위 전역 설정인데, ProcessAsync 는 결재 권한을
            //   이 전역 테이블에서 doc_type+seq_no 로 실시간 조회한다. 따라서 진행 중(pending) 결재가 있는
            //   상태에서 라인을 다시 저장하면 ① 진행 중 문서의 결재자가 소급 변경(원 결재자 결재 불가)되거나
            //   ② 라인 개수를 줄이면 current_seq 가 새 라인 범위를 벗어나 영구 결재 불가(헌법 #20 워크플로우 끊김)가 된다.
            //   B안(즉시 안전 가드): 해당 doc_type 에 진행 중 결재가 1건이라도 있으면 라인 변경을 차단한다.
            //   DDL 무변경. 근본 해결(문서 생성 시 결재라인 스냅샷 동결 = A안)은 출하 DDL 변경·ALTER 마이그 동반이라
            //   헌법 #34에 따라 정식 로드맵으로 분리. (설계팀장 승인·검증팀장 PASS)
            var pendingCount = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @TenantId AND doc_type = @DocType AND status = 'pending' LOCK IN SHARE MODE",
                new { TenantId = tenantId, DocType = request.DocType }, transaction: tx, cancellationToken: ct));
            if (pendingCount > 0)
                throw new InvalidOperationException(
                    $"진행 중인 결재가 {pendingCount}건 있어 결재선을 변경할 수 없습니다. 모든 결재가 완료·반려된 뒤 변경하세요.");

            await _db.ExecuteAsync(new CommandDefinition(
                "UPDATE approval_doc_lines SET is_active = 0 WHERE tenant_id = @TenantId AND doc_type = @DocType",
                new { TenantId = tenantId, DocType = request.DocType }, transaction: tx, cancellationToken: ct));

            // 결함 24 — 결재는 1번부터 시작한다. 보낸 번호가 비었거나 건너뛰었어도 순서대로 1번부터 다시 매긴다.
            var seqNo = 0;
            foreach (var line in request.Lines.OrderBy(l => l.SeqNo))
            {
                seqNo++;
                // 20261230 결함 28 — 위임결재자를 비웠으면 이름과 기간도 비운다.
                var delegated = !string.IsNullOrWhiteSpace(line.DelegateId);
                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO approval_doc_lines
                      (line_id, tenant_id, doc_type, seq_no, approver_id, approver_name,
                       role_label, delegate_id, delegate_name, delegate_start, delegate_end, is_active)
                    VALUES
                      (UUID(), @TenantId, @DocType, @SeqNo, @ApproverId, @ApproverName,
                       @RoleLabel, @DelegateId, @DelegateName, @DelegateStart, @DelegateEnd, 1)
                    """,
                    new
                    {
                        TenantId = tenantId,
                        DocType = request.DocType,
                        SeqNo = seqNo,
                        line.ApproverId,
                        line.ApproverName,
                        line.RoleLabel,
                        DelegateId = delegated ? line.DelegateId : null,
                        DelegateName = delegated ? line.DelegateName : null,
                        DelegateStart = delegated ? line.DelegateStart : null,
                        DelegateEnd = delegated ? line.DelegateEnd : null
                    }, transaction: tx, cancellationToken: ct));
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    // ═══════════════════════════════════════════
    // 결재 문서
    // ═══════════════════════════════════════════

    public async Task<string> CreateApprovalAsync(CreateApprovalRequest request, string tenantId, string userId, string userName, CancellationToken ct = default)
    {
        // 20261229 결함 18 — 업무 문서와 이어지는 종류는 업무 화면이 문서를 올릴 때 결재를 만든다(ApprovalTriggerHelper). 손으로는 만들지 않는다.
        //   DB 는 대소문자와 끝 빈칸을 가리지 않으므로 맞춰서 본다.
        request.DocType ??= string.Empty;
        if (ApprovalLinkHelper.HasSource(request.DocType.Trim().ToLowerInvariant()))
            throw new InvalidOperationException("이 종류의 결재는 해당 업무 화면에서 신청해 주세요. 신청하면 결재가 함께 올라갑니다.");

        await EnsureOpenAsync(ct);

        // 결재라인 조회
        var lines = await GetLinesAsync(tenantId, request.DocType, ct);
        if (lines.Count == 0)
            throw new InvalidOperationException("결재 라인이 설정되지 않았습니다. 결재 설정에서 라인을 먼저 구성해주세요.");

        var approvalId = Guid.NewGuid().ToString();

        // 🔴 작(2026-08-24) 작4 ① — 기준금액 미만 자동승인을 **껐다.** 사장님 지시.
        //
        //   종전 동작:
        //       if (AutoApproveBelow && Amount < ThresholdAmount) status = "approved";
        //     ⇒ 금액이 기준 미만이면 **결재선을 통째로 건너뛰고** 그 자리에서 승인됐다.
        //
        //   왜 껐나 — 반자동 원칙(사장님 헌법)과 정면으로 부딪힌다.
        //     결재는 **사람이 판단하는 자리**다. 금액이 작다고 시스템이 대신 승인하면
        //     **결재선에 이름이 올라간 사람이 보지도 못한 문서가 승인된 것으로 남는다.**
        //     실무에서는 "내가 결재한 적 없는데 내 이름으로 승인돼 있다" 가 된다 — 감사 추적이 깨진다.
        //
        //   ⇒ 이제 금액과 무관하게 **항상 pending** 으로 시작한다. 결재선이 그대로 돈다.
        //
        // 🔴 threshold_amount · auto_approve_below **컬럼과 DTO 는 지우지 않았다**(헌법 #37 —
        //    "안 읽힌다 ≠ 잔재"). 이미 값을 넣어 둔 고객사의 기록이고, 되돌릴 때 필요하다.
        //    여기서 **읽지 않을 뿐**이다. 지우려면 별도 결재를 받는다.
        const string status = "pending";

        // 봉합 (2026-06-23, 5차 전수조사 APPR-F1 P1):
        //   종전엔 approval_documents INSERT 와 자동승인 approval_history INSERT 가 트랜잭션 없이 분리돼,
        //   문서가 status='approved' 로 커밋된 뒤 이력 INSERT 가 실패하면(연결 끊김·순간 장애) "승인됐다는
        //   이력이 없는 승인 문서"가 남아 감사 추적·결재 무결성이 깨졌다(헌법 #24 책임 추적). 같은 클래스
        //   SaveLinesAsync(178)·ProcessAsync(456)는 이미 트랜잭션으로 묶여 있는데 자동승인 경로만 누락.
        //   두 INSERT 를 한 트랜잭션으로 묶어 원자화한다(SaveLinesAsync 의 검증된 패턴 복제).
        //   pending 경로는 INSERT 1건만 커밋되어 동작 동일 — 회귀 없음. (검증팀장 PASS·설계팀장 승인)
        using var tx = _db.BeginTransaction();
        try
        {
            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO approval_documents
                  (approval_id, tenant_id, doc_type, ref_id, ref_no, title, amount,
                   status, current_seq, total_lines, requester_id, requester_name, memo, created_by)
                VALUES
                  (@ApprovalId, @TenantId, @DocType, @RefId, @RefNo, @Title, @Amount,
                   @Status, 1, @TotalLines, @RequesterId, @RequesterName, @Memo, @UserId)
                """,
                new
                {
                    ApprovalId = approvalId,
                    TenantId = tenantId,
                    request.DocType,
                    request.RefId,
                    request.RefNo,
                    request.Title,
                    request.Amount,
                    Status = status,
                    TotalLines = lines.Count,
                    RequesterId = userId,
                    RequesterName = userName,
                    request.Memo,
                    UserId = userId
                }, transaction: tx, cancellationToken: ct));

            // 작(2026-08-24) 작4 ① — 자동승인 이력 INSERT 를 뺐다.
            //   status 가 항상 "pending" 이 되어 이 블록은 **도달할 수 없는 코드**가 됐다
            //   (빌드 warning CS0162 — 헌법 #19 는 경고 0 을 요구한다).
            //   종전엔 여기서 approver_name='시스템', comment='기준금액 미만 자동승인' 이력을 남겼다.
            //   자동승인이 사라졌으니 남길 이력도 없다.
            //
            // ⚠️ 트랜잭션(tx)은 **그대로 둔다.** 문서 INSERT 하나만 커밋되는 형태라 동작은 같고,
            //    2026-06-23 APPR-F1 봉합이 만든 원자성 구조를 되돌리지 않는다(헌법 #1).

            // 20261231 — 결재 단계 수는 문서를 적은 뒤에 다시 센다. 업무 화면에서 올릴 때와 같은 함수다. 앞에서 센 뒤 결재선이 바뀌었을 수 있다.
            if (await ApprovalLinkHelper.CountStepsAsync(_db, tx, tenantId, request.DocType, request.RefId, ct) == 0)
                throw new InvalidOperationException("결재 라인이 설정되지 않았습니다. 결재 설정에서 라인을 먼저 구성해주세요.");

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        // 작(2026-08-13) 검증팀 P0-1 봉합: 수동 상신 경로에도 알림을 붙인다.
        // 알림 실패가 이미 커밋된 결재를 되돌리면 안 되므로 트랜잭션 밖에서 부른다.
        //
        // 작(2026-08-24) 작4 ① — 종전 조건 `&& status == "pending"` 을 뺐다.
        //   자동승인이 사라져 status 는 **항상 pending** 이다(위 const 참조).
        //   종전 주석의 취지("자동승인 건엔 알림을 보내지 않는다 — 눌러도 대기함이 비어 헛걸음")는
        //   자동승인 자체가 없어져 해당 사례가 생기지 않는다.
        if (_notifier is not null)
        {
            await ApprovalTriggerHelper.NotifyApproverAsync(
                _db, request.DocType, tenantId, request.Title, seqNo: 1, _notifier, ct)
                .ConfigureAwait(false);
        }

        return approvalId;
    }

    /// <summary>
    /// 신청자 이름 — 사원 표의 지금 이름을 먼저, 없으면 결재 문서에 적힌 이름을 보인다(20261230 결함 23).
    /// </summary>
    /// <remarks>옛 결재 문서에는 「경비신청자」처럼 사람 이름이 아닌 글이 적혀 있다. 표는 고치지 않고 읽을 때만 바꾼다.</remarks>
    private const string RequesterNameColumn =
        "COALESCE((SELECT NULLIF(TRIM(rq.emp_name), '') FROM employees rq WHERE rq.tenant_id = ad.tenant_id AND rq.employee_id = ad.requester_id), ad.requester_name) AS RequesterName";

    public async Task<List<ApprovalDocumentDto>> GetPendingAsync(string tenantId, string employeeId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // 현재 결재 순서의 결재자가 나인 문서 (위임결재 포함)
        var rows = await _db.QueryAsync<ApprovalDocumentDto>(new CommandDefinition(
            $"""
            SELECT ad.approval_id AS ApprovalId, ad.doc_type AS DocType, ad.ref_id AS RefId,
                   ad.ref_no AS RefNo, ad.title AS Title, ad.amount AS Amount,
                   ad.status AS Status, ad.current_seq AS CurrentSeq, ad.total_lines AS TotalLines,
                   ad.requester_id AS RequesterId, {RequesterNameColumn},
                   ad.requested_at AS RequestedAt, ad.memo AS Memo,
                   al.approver_name AS CurrentApproverName
            FROM approval_documents ad
            INNER JOIN approval_doc_lines al
              ON al.tenant_id = ad.tenant_id
              AND al.doc_type = ad.doc_type
              AND al.seq_no = ad.current_seq
              AND al.is_active = 1
            WHERE ad.tenant_id = @TenantId
              AND ad.status = 'pending'
              AND (al.approver_id = @EmployeeId
                   OR (al.delegate_id = @EmployeeId
                       AND CURDATE() BETWEEN al.delegate_start AND al.delegate_end))
            ORDER BY ad.requested_at DESC
            """,
            new { TenantId = tenantId, EmployeeId = employeeId }, cancellationToken: ct));

        return MapLabels(rows);
    }

    public async Task<List<ApprovalDocumentDto>> GetSentAsync(string tenantId, string employeeId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // 내가 기안한 결재 문서
        var rows = await _db.QueryAsync<ApprovalDocumentDto>(new CommandDefinition(
            $"""
            SELECT approval_id AS ApprovalId, doc_type AS DocType, ref_id AS RefId,
                   ref_no AS RefNo, title AS Title, amount AS Amount,
                   status AS Status, current_seq AS CurrentSeq, total_lines AS TotalLines,
                   requester_id AS RequesterId, {RequesterNameColumn},
                   requested_at AS RequestedAt, completed_at AS CompletedAt, memo AS Memo
            FROM approval_documents ad
            WHERE tenant_id = @TenantId AND requester_id = @EmployeeId
            ORDER BY requested_at DESC
            """,
            new { TenantId = tenantId, EmployeeId = employeeId }, cancellationToken: ct));

        return MapLabels(rows);
    }

    public async Task<List<ApprovalDocumentDto>> GetCompletedAsync(string tenantId, string employeeId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // 내가 결재한 문서 (이력에 내 기록이 있는 것)
        var rows = await _db.QueryAsync<ApprovalDocumentDto>(new CommandDefinition(
            $"""
            SELECT DISTINCT ad.approval_id AS ApprovalId, ad.doc_type AS DocType, ad.ref_id AS RefId,
                   ad.ref_no AS RefNo, ad.title AS Title, ad.amount AS Amount,
                   ad.status AS Status, ad.current_seq AS CurrentSeq, ad.total_lines AS TotalLines,
                   ad.requester_id AS RequesterId, {RequesterNameColumn},
                   ad.requested_at AS RequestedAt, ad.completed_at AS CompletedAt, ad.memo AS Memo
            FROM approval_documents ad
            INNER JOIN approval_history ah
              ON ah.approval_id = ad.approval_id AND ah.tenant_id = ad.tenant_id
            WHERE ad.tenant_id = @TenantId AND ah.approver_id = @EmployeeId
            ORDER BY ad.requested_at DESC
            """,
            new { TenantId = tenantId, EmployeeId = employeeId }, cancellationToken: ct));

        return MapLabels(rows);
    }

    public async Task<ApprovalDetailDto?> GetDetailAsync(string approvalId, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        var doc = await _db.QueryFirstOrDefaultAsync<ApprovalDocumentDto>(new CommandDefinition(
            $"""
            SELECT approval_id AS ApprovalId, doc_type AS DocType, ref_id AS RefId,
                   ref_no AS RefNo, title AS Title, amount AS Amount,
                   status AS Status, current_seq AS CurrentSeq, total_lines AS TotalLines,
                   requester_id AS RequesterId, {RequesterNameColumn},
                   requested_at AS RequestedAt, completed_at AS CompletedAt, memo AS Memo
            FROM approval_documents ad
            WHERE approval_id = @ApprovalId AND tenant_id = @TenantId
            """,
            new { ApprovalId = approvalId, TenantId = tenantId }, cancellationToken: ct));

        if (doc is null) return null;

        doc.DocTypeLabel = DocTypeLabels.GetValueOrDefault(doc.DocType, doc.DocType);
        doc.StatusLabel = StatusLabels.GetValueOrDefault(doc.Status, doc.Status);

        // 결재 이력
        var history = (await _db.QueryAsync<ApprovalHistoryDto>(new CommandDefinition(
            """
            SELECT history_id AS HistoryId, seq_no AS SeqNo, approver_id AS ApproverId,
                   approver_name AS ApproverName, is_delegated AS IsDelegated,
                   original_approver_id AS OriginalApproverId,
                   action AS Action, comment AS Comment, acted_at AS ActedAt
            FROM approval_history
            WHERE approval_id = @ApprovalId AND tenant_id = @TenantId
            -- P1-6 봉합(2026-06-20): 종전 'ORDER BY seq_no'는 기준금액 자동승인 이력(seq_no=0)을
            -- 맨 앞으로 올려 실제 처리 순서와 어긋났다. 이력은 시간순이 정본이므로 acted_at 우선.
            ORDER BY acted_at, seq_no
            """,
            new { ApprovalId = approvalId, TenantId = tenantId }, cancellationToken: ct))).ToList();

        foreach (var h in history)
            h.ActionLabel = ActionLabels.GetValueOrDefault(h.Action, h.Action);

        // 결재 라인
        var lines = await GetLinesAsync(tenantId, doc.DocType, ct);

        return new ApprovalDetailDto { Document = doc, History = history, Lines = lines };
    }

    /// <summary>
    /// 결재 결과를 알릴 신청자. 결재 문서가 있으면 올린 사람, 없으면(결재를 안 쓰는 회사) 업무 문서의 사원이다(20261230 결함 22).
    /// </summary>
    public async Task<ApprovalResultTarget?> GetResultTargetAsync(string tenantId, string docType, string refId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var doc = await _db.QueryFirstOrDefaultAsync<(string? ApprovalId, string? RequesterId, string? Title)>(new CommandDefinition(
            "SELECT approval_id AS ApprovalId, requester_id AS RequesterId, title AS Title FROM approval_documents WHERE tenant_id = @TenantId AND doc_type = @DocType AND ref_id = @RefId",
            new { TenantId = tenantId, DocType = docType, RefId = refId }, cancellationToken: ct));

        // 휴직은 관리자가 대신 올릴 수 있다. 결재를 올린 사람이 아니라 휴직하는 직원에게 알린다(20261231).
        var employeeId = doc.ApprovalId is null || docType == "absence"
            ? await ApprovalLinkHelper.FindSourceEmployeeAsync(_db, tenantId, docType, refId, ct)
            : doc.RequesterId;
        if (string.IsNullOrWhiteSpace(employeeId)) return null;

        var name = DocTypeLabels.GetValueOrDefault(docType);
        if (string.IsNullOrWhiteSpace(name)) name = string.IsNullOrWhiteSpace(doc.Title) ? "결재 문서" : doc.Title;
        // 받는 분이 올린 문서가 아니면 그분의 「내가 보낸 결재」에 없다. 누를 곳을 빼고 결재를 안 쓰는 회사와 같은 글을 보낸다.
        var isRequester = string.Equals(doc.RequesterId, employeeId, StringComparison.OrdinalIgnoreCase);
        return new ApprovalResultTarget(isRequester ? doc.ApprovalId : null, employeeId, name);
    }

    /// <summary>
    /// 결재 상세 창. 업무 문서의 내용까지 싣는다(20261229 결함 18 · 권한 확인).
    /// </summary>
    /// <returns>볼 수 있는 사람이 아니면 null. 없는 문서와 같은 답을 준다.</returns>
    public async Task<ApprovalDetailDto?> GetDetailForViewerAsync(
        string approvalId, string tenantId, string viewerEmployeeId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        if (!await CanViewAsync(approvalId, tenantId, viewerEmployeeId, ct)) return null;

        var detail = await GetDetailAsync(approvalId, tenantId, ct);
        if (detail is null) return null;

        var doc = detail.Document;
        detail.Contents = await ApprovalContentReader.ReadAsync(_db, tenantId, doc.DocType, doc.RefId, ct);
        // 경비가 아니면 맞는 영수증이 없어 null 이다.
        detail.ReceiptSource = await ExpenseReceiptService.FindViewableSourceAsync(_db, tenantId, doc.RefId, viewerEmployeeId, ct);

        if (doc.Status is "pending" or "cancelled" && ApprovalLinkHelper.HasSource(doc.DocType))
        {
            var source = await ApprovalLinkHelper.GetSourceStateAsync(_db, null, tenantId, doc.DocType, doc.RefId, ct);
            if (doc.Status == "pending" && source != ApprovalLinkState.Pending)
                detail.Notice = ApprovalLinkHelper.DescribeSource(source);
            detail.CanResubmit = doc.Status == "cancelled" && source == ApprovalLinkState.Pending
                && (doc.RequesterId == viewerEmployeeId || await IsOwnerEmployeeAsync(tenantId, viewerEmployeeId, ct));
        }
        return detail;
    }

    /// <summary>신청자, 이 종류 결재선의 결재자와 기간 안 위임자, 이 문서를 결재한 사람, 대표, 직권 결재 권한자(대신 결재할 수 있는 문서만)가 본다.</summary>
    private async Task<bool> CanViewAsync(string approvalId, string tenantId, string viewerEmployeeId, CancellationToken ct)
    {
        var related = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            $"""
            SELECT COUNT(*) FROM approval_documents ad
             WHERE ad.tenant_id = @TenantId AND ad.approval_id = @ApprovalId
               AND (ad.requester_id = @EmployeeId
                    OR {MyHistoryExists}
                    OR EXISTS (SELECT 1 FROM approval_doc_lines al
                                WHERE al.tenant_id = ad.tenant_id AND al.doc_type = ad.doc_type AND al.is_active = 1
                                  AND (al.approver_id = @EmployeeId
                                       OR (al.delegate_id = @EmployeeId
                                           AND CURDATE() BETWEEN al.delegate_start AND al.delegate_end))))
            """,
            new { TenantId = tenantId, ApprovalId = approvalId, EmployeeId = viewerEmployeeId }, cancellationToken: ct));
        if (related > 0 || await IsOwnerEmployeeAsync(tenantId, viewerEmployeeId, ct)) return true;

        // 직권 결재 권한자는 대신 결재할 수 있는 대기 문서만 읽는다. 마지막 자리는 대표만 하므로 열지 않는다. 처리한 뒤에는 이력이 있어 위에서 통과한다.
        var waitingDocType = await _db.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT doc_type FROM approval_documents WHERE tenant_id = @TenantId AND approval_id = @ApprovalId AND status = 'pending' AND current_seq < total_lines",
            new { TenantId = tenantId, ApprovalId = approvalId }, cancellationToken: ct));
        return waitingDocType is not null
            && await GetOverrideRightAsync(tenantId, viewerEmployeeId, waitingDocType, ct) == OverrideRight.Allowed;
    }

    /// <summary>
    /// 취소된 결재를 같은 문서로 첫 결재자부터 다시 올린다(20261229 결함 18).
    /// </summary>
    /// <remarks>반려된 것은 여기서 받지 않는다. 업무 화면에서 고쳐 다시 내면 그 길에서 다시 열린다.</remarks>
    public async Task ResubmitAsync(string approvalId, string tenantId, string actorEmployeeId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var doc = (await GetDetailAsync(approvalId, tenantId, ct))?.Document
            ?? throw new InvalidOperationException("결재 문서를 찾을 수 없습니다.");
        if (doc.RequesterId != actorEmployeeId && !await IsOwnerEmployeeAsync(tenantId, actorEmployeeId, ct))
            throw new InvalidOperationException("신청한 사람이나 대표만 다시 올릴 수 있습니다.");

        var blocker = await ApprovalTriggerHelper.DescribeApprovalBlockerAsync(_db, tenantId, doc.DocType, ct);
        if (blocker is not null) throw new InvalidOperationException(blocker);

        using (var tx = _db.BeginTransaction())
        {
            try
            {
                if (await ApprovalLinkHelper.GetStateAsync(_db, tx, tenantId, doc.DocType, doc.RefId, ct) != ApprovalLinkState.Cancelled)
                    throw new InvalidOperationException("취소된 결재만 다시 올릴 수 있습니다.");
                var source = await ApprovalLinkHelper.GetSourceStateAsync(_db, tx, tenantId, doc.DocType, doc.RefId, ct);
                if (source != ApprovalLinkState.Pending)
                    throw new InvalidOperationException(ApprovalLinkHelper.DescribeSource(source) + " 다시 올릴 수 없습니다.");

                await ApprovalLinkHelper.ReopenAsync(_db, tx,
                    new ApprovalReopenValues(tenantId, doc.DocType, doc.RefId, doc.RefNo, doc.Title, doc.Amount, doc.RequesterId, doc.RequesterName), ct);
                if (await ApprovalLinkHelper.CountStepsAsync(_db, tx, tenantId, doc.DocType, doc.RefId, ct) == 0)
                    throw new InvalidOperationException(ApprovalTriggerHelper.NoLineMessage);
                tx.Commit();
            }
            catch (Exception)
            {
                try { tx.Rollback(); }
                catch (Exception rbex) { Console.Error.WriteLine($"[ApprovalService] rollback failed: {rbex.Message}"); }
                throw;
            }
        }

        await _audit.LogAsync("state_change", "approval", approvalId, afterJson: "{\"action\":\"resubmitted\"}", ct: ct);
        if (_notifier is not null)
            await ApprovalTriggerHelper.NotifyApproverAsync(_db, doc.DocType, tenantId, doc.Title, seqNo: 1, _notifier, ct);
    }

    public async Task<ProcessApprovalResult> ProcessAsync(string approvalId, ProcessApprovalRequest request, string tenantId,
        string employeeId, string employeeName, CancellationToken ct = default)
    {
        // 20261231 — 화면만 막던 것을 서버도 막는다. 까닭이 없으면 올린 사람이 무엇을 고칠지 모른다(경비 화면과 같은 글).
        if (request.Action == "rejected" && string.IsNullOrWhiteSpace(request.Comment))
            throw new InvalidOperationException("반려 사유를 입력해 주세요.");

        await EnsureOpenAsync(ct);

        // 20270102 — 문서를 잠그고 나서 확인한다. 확인과 쓰기 사이에 거두고 다시 올리면 옛 확인으로 새 내용이 승인되던 틈을 막는다.
        //   결재선은 잠그지 않는다(퇴사 처리와 서로 기다릴 수 있다). 확인에서 거절되면 거래가 닫히며 되돌아간다.
        using var tx = _db.BeginTransaction();

        // 현재 문서 조회 (RefId 추가 — NEW-A1: doc_type='leave' 최종처리 시 원본 leave_requests 동기화용)
        // 작(2026-08-13) 단계2: Title 추가 — 다음 결재자 알림 본문에 "무엇에 대한 결재인가" 를 담는다.
        var doc = await _db.QueryFirstOrDefaultAsync<(string Status, int CurrentSeq, int TotalLines, string DocType, string RefId, string Title, string RequesterId, DateTime RequestedAt)>(
            new CommandDefinition(
                "SELECT status AS Status, current_seq AS CurrentSeq, total_lines AS TotalLines, doc_type AS DocType, ref_id AS RefId, title AS Title, requester_id AS RequesterId, requested_at AS RequestedAt FROM approval_documents WHERE approval_id = @ApprovalId AND tenant_id = @TenantId FOR UPDATE",
                new { ApprovalId = approvalId, TenantId = tenantId }, transaction: tx, cancellationToken: ct));

        // 봉합 (2026-06-20, APPR-02): 문서 미존재(QueryFirstOrDefault → default 튜플, Status=null)를
        //   "이미 처리됨"으로 뭉뚱그리지 않고 분리 안내(CS 추적성). 그 다음에 상태 가드.
        if (doc.Status is null)
            throw new InvalidOperationException("결재 문서를 찾을 수 없습니다.");
        if (doc.Status != "pending")
            throw new InvalidOperationException("이미 처리된 결재입니다.");
        if (request.ExpectedSeq is { } seen && seen != doc.CurrentSeq)
            throw new InvalidOperationException("그 사이 결재 차례가 바뀌었습니다. 목록을 다시 열어 확인해 주세요.");
        if (request.ExpectedRequestedAt is { } seenAt && !IsSameRequestedAt(seenAt, doc.RequestedAt))
            throw new InvalidOperationException("그 사이 다시 올라온 문서입니다. 목록을 다시 열어 바뀐 내용을 확인해 주세요.");

        // 결재 권한 확인 (현재 순서의 결재자 또는 위임자인지)
        // 봉합 (2026-06-23, 19차 P2 위임날짜 시간원 불일치): 종전엔 위임 유효기간을 C# DateTime.Today
        //   로 판정했는데, 목록 조회(GetPendingAsync)는 SQL CURDATE() 로 판정해 두 시간원이 갈렸다.
        //   자정 경계 + 위임 시작/종료 당일에 DB와 .NET 호스트 날짜가 어긋나면 "목록엔 위임 결재가
        //   떴는데 누르면 결재 권한이 없습니다"(또는 그 반대)로 워크플로우가 끊긴다(헌법 #20). 위임
        //   유효 판정을 SQL CURDATE() BETWEEN 으로 옮겨 GetPendingAsync 와 단일 시간원(DB)으로 통일한다.
        var line = await _db.QueryFirstOrDefaultAsync<(string ApproverId, string? DelegateId, bool DelegateActive)>(
            new CommandDefinition(
                """
                SELECT approver_id AS ApproverId, delegate_id AS DelegateId,
                       (delegate_id IS NOT NULL
                        AND delegate_start IS NOT NULL AND delegate_end IS NOT NULL
                        AND CURDATE() BETWEEN delegate_start AND delegate_end) AS DelegateActive
                FROM approval_doc_lines
                WHERE tenant_id = @TenantId AND doc_type = @DocType AND seq_no = @SeqNo AND is_active = 1
                """,
                new { TenantId = tenantId, DocType = doc.DocType, SeqNo = doc.CurrentSeq }, transaction: tx, cancellationToken: ct));

        var isDelegated = false;
        string? originalApproverId = null;

        // 20261229 결함 20 — 직권. 대표는 지금 차례부터 끝까지, 권한을 받은 사람은 지금 자리만 넘긴다(DC-207).
        var isOwner = request.Override && await IsOwnerEmployeeAsync(tenantId, employeeId, ct, tx);
        List<OverrideSeat>? overrideSeats = null;

        if (isOwner)
        {
            overrideSeats = await ReadSeatsAsync(tenantId, doc.DocType, employeeId, doc.CurrentSeq,
                request.Action == "approved" ? doc.TotalLines : doc.CurrentSeq, tx, ct);
        }
        else if (line.ApproverId == employeeId)
        {
            // 정상 결재자
        }
        else if (line.DelegateId == employeeId && line.DelegateActive)
        {
            // 위임결재자 (위임 유효기간을 SQL CURDATE() 로 판정 — 목록 조회와 동일 시간원)
            isDelegated = true;
            originalApproverId = line.ApproverId;
        }
        else if (request.Override && await GetOverrideRightAsync(tenantId, employeeId, doc.DocType, ct, tx) is var right and not OverrideRight.None)
        {
            if (right == OverrideRight.PayrollViewNeeded)
                throw new InvalidOperationException("급여명세서는 「급여」 조회 권한이 있어야 대신 결재할 수 있습니다. 대표님께 요청해 주세요.");
            // 직권은 남의 자리를 대신하는 일이다. 올린 사람이 자기 문서의 확인을 스스로 넘기지 못한다. 자기 차례의 보통 결재는 위에서 지나간다.
            if (doc.RequesterId == employeeId)
                throw new InvalidOperationException("본인이 올린 문서는 직권으로 처리할 수 없습니다. 결재 차례를 기다리거나 대표님께 요청해 주세요.");
            if (doc.CurrentSeq >= doc.TotalLines)
                throw new InvalidOperationException("마지막 결재는 대표만 할 수 있습니다.");
            overrideSeats = await ReadSeatsAsync(tenantId, doc.DocType, employeeId, doc.CurrentSeq, doc.CurrentSeq, tx, ct);
        }
        else
        {
            throw new InvalidOperationException("결재 권한이 없습니다.");
        }

        // 위에서 연 거래로 이력 INSERT + 상태 UPDATE 원자적 처리
        try
        {
            // 결재 이력 INSERT (INSERT ONLY 원칙). 직권이면 넘긴 자리마다 한 줄씩 원래 결재자를 함께 남긴다.
            var seats = overrideSeats
                ?? [new OverrideSeat(doc.CurrentSeq, originalApproverId, isDelegated, null)];
            foreach (var seat in seats)
            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO approval_history
                  (history_id, tenant_id, approval_id, seq_no, approver_id, approver_name,
                   is_delegated, original_approver_id, action, comment)
                VALUES
                  (UUID(), @TenantId, @ApprovalId, @SeqNo, @ApproverId, @ApproverName,
                   @IsDelegated, @OriginalApproverId, @Action, @Comment)
                """,
                new
                {
                    TenantId = tenantId,
                    ApprovalId = approvalId,
                    seat.SeqNo,
                    ApproverId = employeeId,
                    ApproverName = employeeName,
                    IsDelegated = seat.IsDelegated ? 1 : 0,
                    seat.OriginalApproverId,
                    Action = request.Action,
                    Comment = seat.Note is null ? request.Comment : JoinComment(seat.Note, request.Comment)
                }, transaction: tx, cancellationToken: ct));

            // 상태 업데이트
            // P1-4 봉합(2026-06-20): 동시 중복 승인 방지. 모든 상태 전이 UPDATE 에 'AND status=pending'
            // 과 'AND current_seq=@SeqNo' 를 걸고 affected rows 를 확인한다. 두 결재자가 동시에
            // 같은 건을 처리해도, 먼저 커밋한 쪽만 1행을 갱신하고 늦은 쪽은 0행 → 예외로 차단된다.
            int affected;
            if (request.Action == "rejected")
            {
                affected = await _db.ExecuteAsync(new CommandDefinition(
                    "UPDATE approval_documents SET status = 'rejected', completed_at = NOW(6), updated_at = NOW(6) WHERE approval_id = @ApprovalId AND tenant_id = @TenantId AND status = 'pending' AND current_seq = @SeqNo",
                    new { ApprovalId = approvalId, TenantId = tenantId, SeqNo = doc.CurrentSeq }, transaction: tx, cancellationToken: ct));
            }
            else if (request.Action == "approved")
            {
                if (isOwner)
                {
                    // 직권으로 끝까지. 차례도 마지막으로 올려, 아래 업무 반영이 보통의 마지막 승인과 같은 길을 지난다.
                    affected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE approval_documents SET status = 'approved', current_seq = total_lines, completed_at = NOW(6), updated_at = NOW(6) WHERE approval_id = @ApprovalId AND tenant_id = @TenantId AND status = 'pending' AND current_seq = @SeqNo",
                        new { ApprovalId = approvalId, TenantId = tenantId, SeqNo = doc.CurrentSeq }, transaction: tx, cancellationToken: ct));
                    doc.CurrentSeq = doc.TotalLines;
                }
                else if (doc.CurrentSeq >= doc.TotalLines)
                {
                    affected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE approval_documents SET status = 'approved', completed_at = NOW(6), updated_at = NOW(6) WHERE approval_id = @ApprovalId AND tenant_id = @TenantId AND status = 'pending' AND current_seq = @SeqNo",
                        new { ApprovalId = approvalId, TenantId = tenantId, SeqNo = doc.CurrentSeq }, transaction: tx, cancellationToken: ct));
                }
                else
                {
                    affected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE approval_documents SET current_seq = current_seq + 1, updated_at = NOW(6) WHERE approval_id = @ApprovalId AND tenant_id = @TenantId AND status = 'pending' AND current_seq = @SeqNo",
                        new { ApprovalId = approvalId, TenantId = tenantId, SeqNo = doc.CurrentSeq }, transaction: tx, cancellationToken: ct));
                }
            }
            else
            {
                throw new InvalidOperationException($"알 수 없는 결재 동작입니다: {request.Action}");
            }

            if (affected == 0)
            {
                // 다른 결재자가 먼저 처리해 상태/순서가 이미 바뀐 경우. 이력 INSERT 까지 롤백해야 한다.
                // 봉합 (2026-06-20, APPR-01): 여기서 명시 Rollback 하지 않는다 — throw 만 하면 아래 catch 가
                //   단일 롤백을 수행한다. 종전엔 여기서 롤백 후 throw → catch 가 완료된 tx 에 재롤백 시도 →
                //   매 동시충돌마다 무의미한 "rollback failed" 에러 로그로 운영 로그를 오염시켰다.
                throw new InvalidOperationException("이미 처리된 결재입니다. (동시 처리 감지)");
            }

            // 봉합 (2026-06-23, 6차 전수조사 NEW-A1, 사장님 결재 "연차도 결재선 + A·B 둘다"):
            //   연차(doc_type='leave')는 결재선을 타고 결재함에서 처리된다. 결재함 최종 처리 시 원본
            //   leave_requests 와 잔여연차를 ★같은 트랜잭션(tx)★에서 동기화해, "결재함서 승인했는데 연차 미반영"
            //   끊김(헌법 #20)을 제거한다. ApprovalService→LeaveRequestService 의존을 만들지 않고 공통 헬퍼로 처리.
            //   - 최종 단계 승인(approved && current_seq>=total_lines): leave_requests='approved' + 잔여차감.
            //     중간 단계 승인(current_seq++)은 아직 미확정이라 건드리지 않음(헌법 #6 confirmed 시점).
            //   - 반려: leave_requests='rejected'. (status='pending' 가드로 멱등 — HR 화면이 먼저 처리했으면 0행.)
            // 20261229 결함 17 — 아래 갈래마다 업무 문서가 몇 줄 바뀌었는지 담는다. null 이면 업무 문서를 바꿀 차례가 아니다(중간 단계).
            //   0줄이면 업무 화면이 먼저 처리한 것이므로, 저장하기 전에 결과가 같은지 본다.
            int? sourceAffected = null;

            if (doc.DocType == "leave" && !string.IsNullOrEmpty(doc.RefId))
            {
                if (request.Action == "rejected")
                {
                    sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE leave_requests SET status='rejected', approved_by=@Who, approved_at=NOW(6), reject_reason=@Reason, updated_at=NOW(6) WHERE tenant_id=@TenantId AND request_id=@RefId AND status='pending'",
                        new { Who = employeeId, Reason = TruncateRejectReason(request.Comment), TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));
                }
                else if (request.Action == "approved" && doc.CurrentSeq >= doc.TotalLines)
                {
                    var leaveAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE leave_requests SET status='approved', approved_by=@Who, approved_at=NOW(6), reject_reason=NULL, updated_at=NOW(6) WHERE tenant_id=@TenantId AND request_id=@RefId AND status='pending'",
                        new { Who = employeeId, TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));
                    // 실제로 pending→approved 전이된 경우만 차감(HR 화면이 먼저 승인했으면 0행 → 이중차감 방지).
                    sourceAffected = leaveAffected;
                    if (leaveAffected > 0)
                        await LeaveBalanceHelper.DeductAsync(_db, tx, tenantId, doc.RefId, ct);
                }
            }

            // ── 휴직(absence) 원본 반영 ──────────────────────────────────────────
            // 작(2026-08-21) 사장님 지시: "영향 없다면 결재승인 작업해".
            //
            // 🔴 휴직은 다른 문서와 다르다. 원본 표만 바꾸면 부족하고 ★사원 work_status 까지★
            //    함께 바뀌어야 한다. 결재 경로가 그 처리를 안 타고 있어서, 결재함에서 승인하면
            //    휴직 신청서는 '대기중', 사원은 '재직' 으로 남았다
            //    (= 결재는 갔는데 아무것도 안 바뀐 상태).
            //
            // ⚠️ 사장님 못박음(2026-08-21): "급여는 수동입력 원칙이야. 그래서 급여가 휴직을 모르고
            //    사원만 알면 됨" / "사원마스터에 상태처리, 급여는 수동설정으로 고객이 알아서".
            //    ⇒ 여기서 바꾸는 것은 ★사원 상태(work_status)까지★ 다. 급여 금액은 건드리지 않는다.
            //    급여 명세는 고객이 직접 넣는다(PayrollService 는 absence_id 로 '어느 명세가
            //    휴직분인지' 잇기만 하고 금액을 자동 계산하지 않는다 — 그 구조를 그대로 둔다).
            //
            // ⚠️ 시작일 판정을 AbsenceService 와 ★같은 규칙★ 으로 맞춘다. 승인 시점에 이미
            //    시작일이 지났으면 'active'(휴직중), 아직이면 'approved'(시작 전).
            //    두 경로가 다른 값을 넣으면 사원 상태가 경로에 따라 갈린다.
            //
            // ⚠️ status='pending' 가드로 멱등 — 휴직 화면(AbsenceService)이 먼저 처리했으면
            //    0행이라 무해하다. leave 블록이 쓰는 방식과 같다.
            if (doc.DocType == "absence" && !string.IsNullOrEmpty(doc.RefId))
            {
                if (request.Action == "rejected")
                {
                    sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE employee_leave_of_absence SET status='rejected', approved_by=@Who, approved_at=NOW(6), reject_reason=@Reason, updated_at=NOW(6) WHERE tenant_id=@TenantId AND absence_id=@RefId AND status='pending'",
                        new { Who = employeeId, Reason = TruncateRejectReason(request.Comment), TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));
                }
                else if (request.Action == "approved" && doc.CurrentSeq >= doc.TotalLines)
                {
                    // 시작일을 읽어 'active'(이미 시작) / 'approved'(시작 전) 를 가른다.
                    var absence = await _db.QueryFirstOrDefaultAsync<AbsenceSyncRow>(new CommandDefinition(
                        "SELECT employee_id AS EmployeeId, start_date AS StartDate FROM employee_leave_of_absence WHERE tenant_id=@TenantId AND absence_id=@RefId AND status='pending'",
                        new { TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));

                    sourceAffected = 0;
                    if (absence is not null)
                    {
                        var started = absence.StartDate.Date <= DateTime.Today;
                        var nextStatus = started ? "active" : "approved";

                        var absenceAffected = await _db.ExecuteAsync(new CommandDefinition(
                            "UPDATE employee_leave_of_absence SET status=@Status, approved_by=@Who, approved_at=NOW(6), reject_reason=NULL, updated_at=NOW(6) WHERE tenant_id=@TenantId AND absence_id=@RefId AND status='pending'",
                            new { Status = nextStatus, Who = employeeId, TenantId = tenantId, RefId = doc.RefId },
                            transaction: tx, cancellationToken: ct));

                        sourceAffected = absenceAffected;

                        // 🔴 실제 전이된 경우에만 사원 상태를 바꾼다. 그리고 시작일이 지난 건만이다 —
                        //    아직 시작 전인 휴직으로 사원을 '휴직' 으로 바꾸면 재직 중인 사람이 빠진다.
                        if (absenceAffected > 0 && started)
                        {
                            await _db.ExecuteAsync(new CommandDefinition(
                                "UPDATE employees SET work_status=@WorkStatus, updated_at=NOW(6) WHERE tenant_id=@TenantId AND employee_id=@EmployeeId",
                                new { WorkStatus = AbsenceWorkStatus, TenantId = tenantId, EmployeeId = absence.EmployeeId },
                                transaction: tx, cancellationToken: ct));
                        }
                    }
                }
            }

            // 20261230 결함 69 — 근태 마감. 반려는 바로, 승인은 마지막 결재에서만 반영한다.
            if (doc.DocType == AttendanceClosingService.DocType && !string.IsNullOrEmpty(doc.RefId)
                && (request.Action == "rejected" || doc.CurrentSeq >= doc.TotalLines))
            {
                sourceAffected = await AttendanceClosingService.ApplyDecisionAsync(
                    _db, tx, tenantId, doc.RefId, request.Action, employeeId, request.Comment, ct);
            }

            // ── 초과근무(overtime) 원본 반영 ────────────────────────────────────
            // 작(2026-08-21) V2 — 사장님 결재: "결재로 일원화".
            //
            // 🔴 상신만 배선하고 여기를 빠뜨리면 "결재는 승인됐는데 신청서는 대기중" 이 된다.
            //    화면(HrOvertimePage)이 overtime.status 로 칩을 그리므로 사용자에게는
            //    계속 "대기" 로 보인다 — 전형적인 "고쳤는데 안 갔다".
            //
            // ⚠️ overtime 표에는 reject_reason 컬럼이 ★없다★ (leave_requests·hr_reports 와 다르다).
            //    반려 사유는 approval_history.comment 에 전문이 남으므로 잃는 것은 없다.
            //    없는 컬럼에 쓰면 런타임 500 이고, 이 UPDATE 는 결재 트랜잭션 안이라
            //    결재 이력·상태 전이까지 전부 롤백된다(2026-08-13 에 겪은 ERROR 1406 과 같은 자리).
            //
            // ⚠️ 급여는 건드리지 않는다 — 사장님 못박음: "급여는 수동입력원칙".
            //    승인은 status 만 바꾼다. 수당 계산·급여 반영 없다. hours 는 이미 저장돼 있고
            //    급여 명세는 고객이 직접 넣는다.
            //
            // ⚠️ status='pending' 가드로 멱등 — 화면 자체 승인이 먼저 처리했으면 0행이라 무해하다.
            if (doc.DocType == "overtime" && !string.IsNullOrEmpty(doc.RefId))
            {
                if (request.Action == "rejected")
                {
                    sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE overtime SET status='rejected', approved_by=@Who, approved_at=NOW(6), updated_at=NOW(6) WHERE tenant_id=@TenantId AND overtime_id=@RefId AND status='pending'",
                        new { Who = employeeId, TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));
                }
                else if (request.Action == "approved" && doc.CurrentSeq >= doc.TotalLines)
                {
                    sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE overtime SET status='approved', approved_by=@Who, approved_at=NOW(6), updated_at=NOW(6) WHERE tenant_id=@TenantId AND overtime_id=@RefId AND status='pending'",
                        new { Who = employeeId, TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));

                    // 20261230 결함 66 — 이번에 승인된 것만 회계장부에 적는다(급여 명세는 여전히 안 건드린다).
                    if (sourceAffected == 1)
                        await OvertimeJournalHelper.PostApprovedAsync(_db, tx, tenantId, doc.RefId, employeeId, ct);
                }
            }

            // 작(2026-08-13) 단계3: 업무보고서(일일·주간·월간·경위서) 원본 반영.
            // 🔴 이 배선이 없으면 결재함에서 승인해도 보고서는 "결재중" 에 머문다 — "되는 척" 이다.
            //    연차(위)와 같은 원칙으로 ★같은 트랜잭션★ 에서 동기화한다(헌법 #20 워크플로우 끊김 방지).
            //    - 반려: 즉시 rejected + 사유 기록(사유가 없으면 작성자가 왜 반려됐는지 모른다)
            //    - 승인: 최종 단계에서만 approved. 중간 단계는 아직 미확정이다(헌법 #6)
            //    status='pending' 가드로 멱등 — 두 번 처리돼도 0행이라 무해하다.
            else if (doc.DocType.StartsWith(ReportDocTypePrefix, StringComparison.Ordinal)
                     && !string.IsNullOrEmpty(doc.RefId))
            {
                if (request.Action == "rejected")
                {
                    sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE hr_reports SET status='rejected', reject_reason=@Reason, updated_at=NOW(6) WHERE tenant_id=@TenantId AND report_id=@RefId AND status='pending'",
                        new { Reason = TruncateRejectReason(request.Comment), TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));
                }
                else if (request.Action == "approved" && doc.CurrentSeq >= doc.TotalLines)
                {
                    sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE hr_reports SET status='approved', approved_by=@Who, approved_at=NOW(6), reject_reason=NULL, updated_at=NOW(6) WHERE tenant_id=@TenantId AND report_id=@RefId AND status='pending'",
                        new { Who = employeeId, TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));
                }
            }

            // ── 경비(expense) 원본 반영 ─────────────────────────────────────────
            // 작(2026-08-21) 작8 B1 — 사장님 전결. [3-V] 병렬이슈2 적발분 봉합.
            //
            // 🔴 이 배선이 통째로 없어서 "결재함에서 승인해도 경비는 대기중" 이었다.
            //    연차·휴직·초과근무·보고서는 다 있는데 경비만 빠졌고, 그 상태로 이미 출하됐다.
            //    빌드 0/0 · 시험 전부 통과 상태에서 이 결함이 살아 있었다 — 가드시험이
            //    "상신을 부르는가" 라는 글자만 보고 "승인이 원본에 갔는가" 라는 동작을 안 봤다.
            //
            // 🔴 경비는 다른 문서와 달리 ★들어오는 표가 둘★ 이다. 정본을 하나 고르면 안 된다
            //    (사장님 2026-08-21: "경리없이 대표가 직접 경리업무 보는 소규모 회사도 있고,
            //     경리팀이나 회계팀 조직을 빌딩할 정도로 큰 회사도 있고 이건 케바케라").
            //      · 직원 신청  HrService.cs      → hr_expense_requests.request_id
            //      · 경리 등록  FinanceService.cs → expenses.expense_id
            //    둘 다 doc_type='expense' 로 상신하고 RefId 만 다르다. 어느 표를 가리키는지
            //    승인 시점에 알 수 없으므로 ★두 표 모두 시도★ 한다.
            //    FinanceService.ApproveExpenseAsync 가 쓰는 방식(updated==0 이면 다른 표)과 같다.
            //
            // ⚠️ 두 표는 컬럼이 다르다 — 한쪽 SQL 을 복사해 쓰면 런타임 500 이 난다(헌법 #13).
            //      · hr_expense_requests : status      + approved_by/approved_at/reject_reason
            //      · expenses            : approval_status + approval_id (승인자·사유 칸 ★없음★)
            //
            // ⚠️ status='pending' 가드로 멱등 — 화면이 먼저 처리했으면 0행이라 무해하다.
            //    leave·absence 블록이 쓰는 방식과 같다.
            else if (doc.DocType == "expense" && !string.IsNullOrEmpty(doc.RefId))
            {
                var nextStatus = request.Action == "rejected" ? "rejected" : "approved";

                // 중간 단계 승인은 아직 미확정이라 원본을 건드리지 않는다(헌법 #6).
                if (request.Action == "rejected" || doc.CurrentSeq >= doc.TotalLines)
                {
                    // 20261229 결함 17 — 지출한 달이 마감됐으면 승인을 막는다(반려는 된다). 업무 문서를 바꾸기 전에 본다.
                    if (nextStatus == "approved")
                    {
                        // D9 3번 — 경비 승인 권한 확인. 경비가 「승인」으로 바뀌는 마지막 단계에서만 본다.
                        await ExpenseApproverGuard.EnsureAsync(_db, tx, tenantId, doc.RefId, employeeId, ct);
                        await EnsureExpenseMonthOpenAsync(tx, tenantId, doc.RefId, ct);
                    }

                    // ① 직원 신청 표
                    var hrAffected = await _db.ExecuteAsync(new CommandDefinition(
                        """
                        UPDATE hr_expense_requests
                           SET status = @Status, approved_by = @Who, approved_at = NOW(6),
                               reject_reason = @Reason, updated_at = NOW(6)
                         WHERE tenant_id = @TenantId AND request_id = @RefId AND status = 'pending'
                        """,
                        new
                        {
                            Status = nextStatus,
                            Who = employeeId,
                            Reason = request.Action == "rejected" ? TruncateRejectReason(request.Comment) : null,
                            TenantId = tenantId,
                            RefId = doc.RefId
                        },
                        transaction: tx, cancellationToken: ct));

                    // ② 경리 등록 표 — ①에서 안 잡혔을 때만. 두 표에 같은 id 가 있을 수 없다.
                    if (hrAffected == 0)
                    {
                        sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                            """
                            UPDATE expenses
                               SET approval_status = @Status, approval_id = @ApprovalId, updated_at = NOW(6)
                             WHERE tenant_id = @TenantId AND expense_id = @RefId
                               AND approval_status = 'pending' AND is_active = 1
                            """,
                            new { Status = nextStatus, ApprovalId = approvalId, TenantId = tenantId, RefId = doc.RefId },
                            transaction: tx, cancellationToken: ct));
                    }
                    else sourceAffected = hrAffected;

                    // 20261229 결함 17 — 이번에 승인된 경비만 회계장부에 적는다. 회계 화면 승인과 같은 함수를 부르고, 실패하면 승인도 되돌아간다.
                    if (nextStatus == "approved" && sourceAffected > 0)
                    {
                        await ExpenseJournalPoster.PostExpenseAsync(_db, tx, tenantId,
                            hrAffected > 0 ? ExpenseSource.EmployeeRequest : ExpenseSource.Finance,
                            doc.RefId, employeeId, ct);
                    }
                }
            }

            // ── 사직서(resignation) 원본 반영 ───────────────────────────────────
            // 20261229 결함 17 — 결재가 끝나면 사직서를 「승인 · 반려」로 바꾼다. 퇴사 처리는 하지 않는다.
            //   퇴사는 회사가 실제 퇴사일을 정해 수리할 때 한다(DC-211).
            else if (doc.DocType == "resignation" && !string.IsNullOrEmpty(doc.RefId))
            {
                if (request.Action == "rejected")
                {
                    sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE resignation_letters SET status='rejected', reject_reason=@Reason, updated_by=@Who, updated_at=NOW(6) WHERE tenant_id=@TenantId AND resignation_id=@RefId AND status='pending'",
                        new { Reason = TruncateRejectReason(request.Comment), Who = employeeId, TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));
                }
                else if (request.Action == "approved" && doc.CurrentSeq >= doc.TotalLines)
                {
                    sourceAffected = await _db.ExecuteAsync(new CommandDefinition(
                        "UPDATE resignation_letters SET status='approved', reject_reason=NULL, updated_by=@Who, updated_at=NOW(6) WHERE tenant_id=@TenantId AND resignation_id=@RefId AND status='pending'",
                        new { Who = employeeId, TenantId = tenantId, RefId = doc.RefId },
                        transaction: tx, cancellationToken: ct));
                }
            }

            // 업무 화면이 먼저 처리한 문서면 결과가 같을 때만 결재를 맞춰 닫는다. 다르면 예외 → 아래에서 전부 되돌린다.
            if (sourceAffected == 0)
                await ApprovalLinkHelper.EnsureSameOutcomeAsync(_db, tx, tenantId, doc.DocType, doc.RefId, request.Action, ct);

            tx.Commit();

            // 감사로그 — 결재 승인/반려
            var afterJson = $"{{\"action\":\"{request.Action}\",\"seq\":{doc.CurrentSeq},\"approver\":\"{employeeName}\",\"override\":{(overrideSeats is null ? "false" : "true")}}}";
            await _audit.LogAsync("state_change", "approval", approvalId,
                afterJson: afterJson, reason: request.Comment, ct: ct);

            // 🔴 작(2026-08-13) 검증팀 P0-1 봉합: 다음 결재자에게 알린다.
            //
            // 이 자리가 빠져 있으면 1단계 결재자만 알림을 받고 2·3단계는 아무 신호도 못 받는다.
            // 사이드바 뱃지는 최초 1회 조회뿐이라(이 작업의 출발점) 새로고침 전엔 아무도 모른다
            // ⇒ 결재선이 2단 이상인 고객사에서 첫 단계 이후 결재가 조용히 멈춘다(헌법 #20).
            //
            // 중간 승인일 때만 보낸다:
            //  - 반려면 흐름이 끝났으니 다음 결재자가 없다
            //  - 최종 승인(current_seq >= total_lines)도 다음이 없다
            // current_seq 는 위에서 +1 됐으므로 다음 단계 번호는 doc.CurrentSeq + 1 이다.
            //
            // 알림 실패가 이미 커밋된 결재를 되돌리면 안 되므로 트랜잭션 밖에서 부른다.
            if (_notifier is not null
                && request.Action == "approved"
                && doc.CurrentSeq < doc.TotalLines)
            {
                await ApprovalTriggerHelper.NotifyApproverAsync(
                    _db, doc.DocType, tenantId, doc.Title ?? string.Empty,
                    seqNo: doc.CurrentSeq + 1, _notifier, ct).ConfigureAwait(false);
            }

            // 🔴 20260826작6 W3 — 이 처리로 문서가 **최종 승인까지 갔는지** 를 화면에 알려준다.
            //
            //    판정은 위 leave·absence·overtime 블록이 쓰는 조건과 ★똑같다★.
            //    새 규칙을 만들면 두 판정이 갈려서, 원본은 반영됐는데 화면은 모르는(또는 그 반대)
            //    상태가 생긴다. 조건을 바꿀 일이 있으면 여기와 위 블록들을 ★같이★ 바꿔야 한다.
            //
            //    ⚠️ doc.CurrentSeq 는 승인 전 값이다(위 UPDATE 는 DB 의 current_seq 만 올렸고
            //       이 지역변수는 그대로다). 그래서 ">= TotalLines" 가 "내가 마지막 단계였나" 를
            //       뜻한다 — 위 블록들이 같은 변수를 같은 뜻으로 쓴다.
            return new ProcessApprovalResult
            {
                IsFinalApproved = request.Action == "approved" && doc.CurrentSeq >= doc.TotalLines,
                DocType = doc.DocType ?? string.Empty,
                RefId = doc.RefId ?? string.Empty
            };
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[ApprovalService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    // ═══════════════════════════════════════════
    // 헬퍼
    // ═══════════════════════════════════════════

    /// <summary>화면이 보던 「올린 때」가 지금 문서의 것과 같은가(20261229 결함 18).</summary>
    /// <remarks>
    /// 화면을 오가며 소수 자리가 깎일 수 있어 1초 안의 차이는 같은 것으로 본다. DB 에는 이 PC 의 시각이 적히므로,
    /// 세계 표준시로 온 값은 이 PC 의 시각으로 바꿔 견준다. 다른 시간대 표시가 붙은 값은 읽을 때 이미 이 PC 의 시각으로 바뀌어 있다.
    /// </remarks>
    internal static bool IsSameRequestedAt(DateTime seen, DateTime stored)
    {
        if (seen.Kind == DateTimeKind.Utc) seen = seen.ToLocalTime();
        return (seen - stored).Duration() < TimeSpan.FromSeconds(1);
    }

    /// <summary>직권으로 넘기는 자리 하나. <c>Note</c> 가 null 이면 누른 사람 자신의 자리다.</summary>
    private sealed record OverrideSeat(int SeqNo, string? OriginalApproverId, bool IsDelegated, string? Note);

    /// <summary>
    /// 직권으로 넘길 자리들을 읽는다. 원래 결재자가 퇴사 · 휴직 · 휴가 중이면 「부장공석 — 직권결재(퇴사)」처럼 적고, 아니면 「직권결재」만 적는다.
    /// </summary>
    /// <remarks>공석이 아닌데 공석이라 적으면 거짓 기록이 된다(DC-274). 퇴사한 결재자의 줄은 꺼져 있으므로 꺼진 줄까지 본다.</remarks>
    private async Task<List<OverrideSeat>> ReadSeatsAsync(
        string tenantId, string docType, string actorEmployeeId, int fromSeq, int toSeq, IDbTransaction tx, CancellationToken ct)
    {
        var rows = (await _db.QueryAsync<SeatRow>(new CommandDefinition(
            """
            SELECT al.seq_no AS SeqNo, al.approver_id AS ApproverId,
                   COALESCE(NULLIF(al.role_label, ''), NULLIF(e.position, ''), al.approver_name) AS RoleName,
                   CASE WHEN e.is_resigned = 1 OR e.is_active = 0 THEN '퇴사'
                        WHEN e.work_status = 'absence' THEN '휴직'
                        WHEN e.work_status = 'leave' OR EXISTS (
                             SELECT 1 FROM leave_requests lr
                              WHERE lr.tenant_id = al.tenant_id AND lr.employee_id = al.approver_id
                                AND lr.status = 'approved' AND CURDATE() BETWEEN lr.start_date AND lr.end_date) THEN '휴가'
                   END AS AwayReason
              FROM approval_doc_lines al
              LEFT JOIN employees e ON e.tenant_id = al.tenant_id AND e.employee_id = al.approver_id
             WHERE al.tenant_id = @TenantId AND al.doc_type = @DocType AND al.seq_no BETWEEN @From AND @To
             ORDER BY al.seq_no, al.is_active DESC, al.updated_at DESC
            """,
            new { TenantId = tenantId, DocType = docType, From = fromSeq, To = toSeq }, transaction: tx, cancellationToken: ct))).ToList();

        var seats = new List<OverrideSeat>();
        for (var seq = fromSeq; seq <= toSeq; seq++)
        {
            var row = rows.FirstOrDefault(r => r.SeqNo == seq);
            seats.Add(row?.ApproverId == actorEmployeeId
                ? new OverrideSeat(seq, null, false, null)
                : new OverrideSeat(seq, row?.ApproverId, true,
                    row?.AwayReason is { } why ? $"{row.RoleName}공석 — 직권결재({why})" : "직권결재"));
        }
        return seats;
    }

    private sealed class SeatRow
    {
        public int SeqNo { get; set; }
        public string ApproverId { get; set; } = string.Empty;
        public string? RoleName { get; set; }
        public string? AwayReason { get; set; }
    }

    private static string JoinComment(string note, string? comment)
    {
        var text = string.IsNullOrWhiteSpace(comment) ? note : $"{note} — {comment.Trim()}";
        return text.Length <= 500 ? text : text[..500];
    }

    /// <summary>대표가 아닌 사람이 이 종류의 문서를 직권으로 다룰 수 있는가.</summary>
    private enum OverrideRight
    {
        None,
        /// <summary>직권 결재 권한은 있으나 급여명세서라서 「급여」 조회 권한이 더 있어야 한다.</summary>
        PayrollViewNeeded,
        Allowed,
    }

    private const string PayslipDocType = "payslip";

    /// <summary>직권 결재 권한자의 판정 한 자리(20261229 결함 20 · 권한 확인). 상세와 처리가 함께 부르고, 목록은 같은 조건을 조회문에 넣는다.</summary>
    private async Task<OverrideRight> GetOverrideRightAsync(string tenantId, string employeeId, string docType, CancellationToken ct, IDbTransaction? tx = null)
    {
        if (!await HasOverridePermissionAsync(tenantId, employeeId, ct, tx)) return OverrideRight.None;
        return docType != PayslipDocType || await HasPayrollViewAsync(tenantId, employeeId, ct, tx)
            ? OverrideRight.Allowed
            : OverrideRight.PayrollViewNeeded;
    }

    /// <summary>「급여」 조회 권한이 있는가. 메뉴 코드는 <c>PayrollController</c> · 권한 설정과 같은 <c>PAYROLL</c> 이다.</summary>
    private async Task<bool> HasPayrollViewAsync(string tenantId, string employeeId, CancellationToken ct, IDbTransaction? tx = null)
        => await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*)
              FROM employees e
              INNER JOIN users u ON u.user_id = e.user_id AND u.tenant_id = e.tenant_id AND u.is_deleted = 0 AND u.is_active = 1
              INNER JOIN user_permissions p ON p.tenant_id = e.tenant_id AND p.user_id = e.user_id
             WHERE e.tenant_id = @TenantId AND e.employee_id = @EmployeeId
               AND p.menu_code = 'PAYROLL' AND p.can_view = 1
            """,
            new { TenantId = tenantId, EmployeeId = employeeId }, transaction: tx, cancellationToken: ct)) > 0;

    /// <summary>대표가 준 「직권 결재」 권한이 있는가(20261229 결함 20 · 권한 확인).</summary>
    private Task<bool> HasOverridePermissionAsync(string tenantId, string employeeId, CancellationToken ct, IDbTransaction? tx = null)
        => HasOverridePermissionAsync(_db, tenantId, employeeId, ct, tx);

    /// <summary>같은 판정. 영수증 보기도 이것을 쓴다.</summary>
    internal static async Task<bool> HasOverridePermissionAsync(IDbConnection db, string tenantId, string employeeId, CancellationToken ct, IDbTransaction? tx = null)
        => await db.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*)
              FROM employees e
              INNER JOIN users u ON u.user_id = e.user_id AND u.tenant_id = e.tenant_id AND u.is_deleted = 0 AND u.is_active = 1
              INNER JOIN user_permissions p ON p.tenant_id = e.tenant_id AND p.user_id = e.user_id
             WHERE e.tenant_id = @TenantId AND e.employee_id = @EmployeeId
               AND p.menu_code = 'APPROVAL_OVERRIDE' AND p.can_update = 1
            """,
            new { TenantId = tenantId, EmployeeId = employeeId }, transaction: tx, cancellationToken: ct)) > 0;

    /// <summary>경비를 지출한 달이 마감됐으면 예외. 승인 거래 안에서 부른다(20261229 결함 17).</summary>
    /// <remarks>
    /// 아직 「대기」인 경비만 본다. 회계 화면에서 이미 승인된 옛 경비는 이번 승인이 장부에 아무것도 안 적고 결재만 닫으므로 마감과 상관없다.
    /// </remarks>
    private async Task EnsureExpenseMonthOpenAsync(IDbTransaction tx, string tenantId, string expenseId, CancellationToken ct)
    {
        var spentOn = await _db.QueryFirstOrDefaultAsync<DateTime?>(new CommandDefinition(
            """
            SELECT request_date FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id = @Id AND status = 'pending'
            UNION ALL
            SELECT expense_date FROM expenses WHERE tenant_id = @TenantId AND expense_id = @Id AND is_active = 1 AND approval_status = 'pending'
            """,
            new { TenantId = tenantId, Id = expenseId }, transaction: tx, cancellationToken: ct));
        if (spentOn is { } date)
            await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, date, ct);
    }

    private static List<ApprovalDocumentDto> MapLabels(IEnumerable<ApprovalDocumentDto> rows)
    {
        var list = rows.ToList();
        foreach (var d in list)
        {
            d.DocTypeLabel = DocTypeLabels.GetValueOrDefault(d.DocType, d.DocType);
            d.StatusLabel = StatusLabels.GetValueOrDefault(d.Status, d.Status);
        }
        return list;
    }

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State == ConnectionState.Open) return;
        if (_db is DbConnection c) { await c.OpenAsync(ct); return; }
        _db.Open();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  작20260824작1 ② — 결재관리 필터 (콤보박스 2개)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// 이 사원이 <b>대표이사(부모계정)</b> 인가 — <c>users.is_parent = 1</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 🔴 <b>새 축을 만들지 않는다.</b> G1(작20260822작1)이 결재선 후보를 뽑을 때 쓴
    /// 바로 그 판정이다(<c>EmployeeService.GetApproverCandidatesAsync</c>).
    /// </para>
    /// <para>
    /// 🔴 <c>account_type = 'tenant_admin'</c> 으로 판정하면 <b>안 된다.</b> 그건 로그인 축이고,
    /// 결재는 <c>employee_id</c> 축으로 돈다. 2026-06-21 A-P0-1 봉합이 정확히 이 자리였다 —
    /// <c>user_id</c> 를 넘겨서 대기함이 빈 목록이 됐었다.
    /// </para>
    /// <para>
    /// 계정이 죽었으면(<c>is_deleted=1</c> · <c>is_active=0</c>) 대표가 아니다.
    /// 로그인 못 하는 계정은 없는 계정과 같다.
    /// </para>
    /// </remarks>
    private Task<bool> IsOwnerEmployeeAsync(string tenantId, string employeeId, CancellationToken ct, IDbTransaction? tx = null)
        => ExpenseApproverGuard.IsOwnerEmployeeAsync(_db, tx, tenantId, employeeId, ct);

    /// <summary>
    /// 결재관리 목록 — <b>필터1(scope) × 필터2(docType)</b>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 사장님 지시(2026-08-24): <i>"결재관리 메뉴에 필터링1(결재대기, 결재완료, 반려),
    /// 필터링2(각 결재들) 만들어."</i>
    /// </para>
    /// <para>
    /// 🔴 <b>기존 3개(GetPending·GetSent·GetCompleted)를 대체하지 않는다.</b> 헌법 #1 —
    /// 사이드바 대기 배지와 8/23 실측 스크립트가 그 셋을 부른다. 여기에 <b>추가</b>한다.
    /// </para>
    /// <para>
    /// 🔴 <b>「모든 결재」 범위</b> — 사장님 결재(2026-08-24):
    /// <i>"내가 보낸결재는 보낸이가 볼수 있어야 하고, 결재자, 대표이사도 볼 수 있어야 함."</i>
    /// ⇒ 대표는 <b>회사 전체</b>, 그 외는 <b>보낸이 + 결재자</b> 합집합.
    /// 갈래를 <b>C# 에서 눈에 보이게</b> 가른다 — SQL 안에 <c>OR (SELECT is_parent…)</c> 로
    /// 섞으면 조건 하나 빠뜨렸을 때 <b>전 직원에게 회사 전체가 샌다.</b>
    /// </para>
    /// </remarks>
    public async Task<List<ApprovalDocumentDto>> GetDocumentsAsync(
        string tenantId, string employeeId, string scope, string? docType, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        // 🔴 대표 판정은 all · pending 갈래에서만 쓴다. 여기서 한 번만 물어본다.
        var isOwner = scope is "all" or "pending" && await IsOwnerEmployeeAsync(tenantId, employeeId, ct);
        // 20261229 결함 20 — 대표와 직권 권한자의 「대기」에는 회사의 대기 문서가 모두 보인다. 옆 메뉴 숫자(GetPendingAsync)는 내 차례만 센다.
        var canOverride = scope == "pending" && (isOwner || await HasOverridePermissionAsync(tenantId, employeeId, ct));
        // 급여명세서는 「급여」 조회 권한이 있어야 직권 대상이다. 없으면 내 차례인 것만 남긴다.
        var payslipHidden = canOverride && !isOwner && !await HasPayrollViewAsync(tenantId, employeeId, ct);

        // ── 필터1(scope) → WHERE 조건 ──
        // 🔴 completed 는 status='approved' 를 본다. 종전 GetCompletedAsync 는 이걸 안 봐서
        //    반려건과 아직 도는 중인 건까지 "완료" 에 섞였다(실측 확인). 그 결함의 봉합이다.
        var scopeSql = scope switch
        {
            "pending" => payslipHidden ? OverridePendingWithoutPayslip
                : canOverride ? "ad.status = 'pending'"
                : PendingCondition,
            "completed" => CompletedCondition,
            // 🔴 requester_id 를 OR 로 넣는다. 1차에서 반려되면 내 이력이 없다 —
            //    신청자에게 안 보이면 "왜 안 오는지 모른다" 가 그대로 남는다.
            "rejected" => RejectedCondition,
            "sent" => "ad.requester_id = @EmployeeId",
            // 대표면 조건이 통째로 빠진다(회사 전체). 아니면 관여 3갈래의 OR.
            "all" => isOwner ? "1 = 1" : InvolvedCondition,
            _ => throw new ArgumentException($"알 수 없는 결재 필터입니다: {scope}", nameof(scope))
        };

        // ── 필터2(docType) ──
        // 🔴 ERP 7종은 목록에 안 뜬다. ① 과 같은 기준(ErpDocTypes)을 쓴다.
        //    ⚠️ 사전(DocTypeLabels)은 건드리지 않는다 — 옛 ERP 문서의 라벨은 계속 찾아야 한다.
        var erpExclusion = string.Join(", ", ErpDocTypes.Select(t => $"'{t}'"));

        // 🔴 콤보 밖의 값이 오면 조건을 만들지 않고 빈 목록을 돌려준다.
        //    파라미터 바인딩이라 주입은 안 되지만, 없는 종류로 조회하는 길 자체를 막는다.
        if (!string.IsNullOrEmpty(docType) &&
            (!DocTypeLabels.ContainsKey(docType) || ErpDocTypes.Contains(docType)))
        {
            return new List<ApprovalDocumentDto>();
        }

        var docTypeSql = string.IsNullOrEmpty(docType) ? string.Empty : " AND ad.doc_type = @DocType";

        var sql = $"""
            SELECT ad.approval_id AS ApprovalId, ad.doc_type AS DocType, ad.ref_id AS RefId,
                   ad.ref_no AS RefNo, ad.title AS Title, ad.amount AS Amount,
                   ad.status AS Status, ad.current_seq AS CurrentSeq, ad.total_lines AS TotalLines,
                   ad.requester_id AS RequesterId, {RequesterNameColumn},
                   ad.requested_at AS RequestedAt, ad.completed_at AS CompletedAt, ad.memo AS Memo,
                   (SELECT l.approver_name FROM approval_doc_lines l
                     WHERE l.tenant_id = ad.tenant_id AND l.doc_type = ad.doc_type AND l.seq_no = ad.current_seq
                     ORDER BY l.is_active DESC, l.updated_at DESC LIMIT 1) AS CurrentApproverName,
                   (ad.status = 'pending' AND {MyTurnExists}) AS IsMyTurn
            FROM approval_documents ad
            WHERE ad.tenant_id = @TenantId
              AND ad.doc_type NOT IN ({erpExclusion})
              {docTypeSql}
              AND ({scopeSql})
            ORDER BY ad.requested_at DESC
            """;

        var rows = await _db.QueryAsync<ApprovalDocumentDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, EmployeeId = employeeId, DocType = docType }, cancellationToken: ct));

        var list = MapLabels(rows);
        foreach (var d in list.Where(d => canOverride && !d.IsMyTurn))
        {
            d.OverrideFinishes = isOwner;
            d.CanOverride = isOwner || (d.CurrentSeq < d.TotalLines && d.RequesterId != employeeId);   // 마지막 결재는 대표만, 자기가 올린 것은 못 넘긴다
        }
        return list;
    }

    /// <summary>지금 <b>내 차례</b>인가 — 위임 포함. <c>GetPendingAsync</c> 와 같은 판정.</summary>
    private const string MyTurnExists = """
        EXISTS (SELECT 1 FROM approval_doc_lines al
                WHERE al.tenant_id = ad.tenant_id
                  AND al.doc_type = ad.doc_type
                  AND al.seq_no = ad.current_seq
                  AND al.is_active = 1
                  AND (al.approver_id = @EmployeeId
                       OR (al.delegate_id = @EmployeeId
                           AND CURDATE() BETWEEN al.delegate_start AND al.delegate_end)))
        """;

    /// <summary>내가 <b>결재한 이력</b>이 있는가.</summary>
    private const string MyHistoryExists = """
        EXISTS (SELECT 1 FROM approval_history ah
                WHERE ah.approval_id = ad.approval_id
                  AND ah.tenant_id = ad.tenant_id
                  AND ah.approver_id = @EmployeeId)
        """;

    private const string PendingCondition = "ad.status = 'pending' AND " + MyTurnExists;
    private const string OverridePendingWithoutPayslip =
        "ad.status = 'pending' AND (ad.doc_type <> '" + PayslipDocType + "' OR " + MyTurnExists + ")";
    private const string CompletedCondition = "ad.status = 'approved' AND " + MyHistoryExists;
    private const string RejectedCondition =
        "ad.status = 'rejected' AND (ad.requester_id = @EmployeeId OR " + MyHistoryExists + ")";
    private const string InvolvedCondition =
        "(ad.requester_id = @EmployeeId OR " + MyHistoryExists + " OR " + MyTurnExists + ")";

    /// <summary>
    /// 필터2 콤보에 넣을 <b>문서종류 목록</b> — 그룹웨어 것만.
    /// </summary>
    /// <remarks>
    /// 🔴 <b>사전(DocTypeLabels)을 순회해 만든다.</b> 화면에 목록을 손으로 적으면
    /// ③④⑤ 에서 문서종류가 늘 때 <b>필터2만 조용히 옛 목록으로 남는다.</b>
    /// 사전에 한 줄 넣으면 필터2가 따라오게 둔다 — 결재 설정 화면이 쓰는 방식과 같다.
    /// </remarks>
    public List<ApprovalDocTypeDto> GetFilterDocTypes()
        => DocTypeLabels
            .Where(kv => !ErpDocTypes.Contains(kv.Key))
            .Select(kv => new ApprovalDocTypeDto { DocType = kv.Key, DocTypeName = kv.Value })
            .ToList();
}
