using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.DTOs.Permission;
using HitPan.Application.Interfaces;

namespace HitPan.Application.Services;

public class PermissionService : IPermissionService
{
    private readonly IDbConnection _db;
    private readonly ICurrentTenant _currentTenant;

    // 🔴 ERP 권한 메뉴 진실원.
    //
    // ⚠️ 이 목록을 고칠 때는 반드시 프론트
    //    src/HitPan.Web/Pages/Settings/PermissionPage.razor.cs 의 ErpMenus 를 함께 고친다.
    //    한쪽만 고치면 화면에서 체크·저장해도 권한이 영원히 안 먹는다(2026-08-09 봉합 사고).
    //    CI 스크립트 scripts/check-permission-menu-sync.sh 가 두 목록의 Code 집합을 비교해 막는다.
    private static readonly List<(string Code, string Name)> MenuList =
    [
        ("DELIVERY", "거래명세서"),
        // 20261230 결함 97 — 계산서 발행과 명세서 확정을 다른 사람이 맡을 수 있게 가른 줄. 기본 꺼짐(#11).
        ("TAX_INVOICE", "세금계산서"),
        ("QUOTATION", "견적서"),
        ("PURCHASE_ORDER", "발주서"),
        ("SALES_ORDER", "수주서"),
        ("PURCHASE", "매입명세서"),
        ("ITEM", "상품마스터"),
        ("PARTNER", "업체마스터"),
        ("BOM", "BOM 자재명세서"),
        ("STOCK", "재고현황"),
        ("LEDGER", "원장"),
        ("COLLECTION", "수금"),
        ("PAYMENT", "지급"),
        ("ACCOUNTING", "회계"),
        // 20261229 결함 11 — 급여 담당 직원에게 켜 주는 줄. 서버(PayrollController)는 이미 이 코드로 판정하는데 줄이 없어 켤 수 없었다. 기본 꺼짐(#11).
        ("PAYROLL", "급여"),
        ("APPROVAL", "결재"),
        // 20261229 결함 20 — 남의 결재 차례를 대신 넘기는 권한. 기본 꺼짐, 대표가 켠다(DC-207 「부모계정이 주는 권한까지」).
        ("APPROVAL_OVERRIDE", "직권 결재"),
        ("HR", "인사"),
        // 작(2026-08-21) 작10 A — 남의 근태를 대신 넣는 권한. 사장님: "남의 근퇴 넣는건 권한설정에 넣자."
        // 🔴 HR 5축(view/create/update/delete/export)에 얹지 않는다.
        //    5축은 "내 데이터에 무엇을 하나" 축이고 이것은 "남의 데이터를 건드리나" 축이다.
        //    update 에 얹으면 자기 근태 고치라고 준 권한이 남의 근태까지 연다.
        // 🔴 기본 OFF — 고객사가 켠다. 전원 계정 주는 회사는 안 켜면 그만이다(헌법 #11).
        //    사장님: "이건 고객사 마음이지" / "우리가 정할게 아님"
        ("HR_PROXY", "근태 대리입력"),
        // 작(2026-08-24) 작2 [3] — 연차를 '주는' 권한. 사장님: "권한에 연차부여 권한 추가"
        // 🔴 왜 별도 축인가. 연차 부여 화면이 [사원관리] 안 탭으로 들어가면서 **자기 메뉴 줄이 없어졌다.**
        //    HR 권한에 얹으면 사원 조회만 시키려던 사람에게 **연차를 주는 권한**까지 딸려 간다.
        //    연차는 돈이다(미사용분 수당). 조회 권한과 같은 칸에 두면 안 된다.
        // 🔴 기본 OFF — 고객사가 켠다(헌법 #11).
        ("ANNUAL_LEAVE_GRANT", "연차 부여"),
        // 작(2026-08-24) 작2 [4] — 입사/퇴사 문서. 사장님: "전자근로계약서 = 입사/퇴사 로 메뉴변경"
        // 🔴 근로계약서(입사)와 사직서(퇴사)를 한 권한으로 묶는다 — 같은 메뉴 안의 두 문서다.
        //    다루는 사람이 같다(인사 담당). 쪼개면 한쪽만 켜 둔 채 "왜 안 보이지" 가 된다.
        ("RESIGNATION", "입사/퇴사"),
        ("MONTHLY_CLOSING", "월마감"),
        ("CERTIFICATE", "범용인증서"),
        ("DASHBOARD", "대시보드"),
        ("SETTINGS", "사용환경설정"),
        ("USERS", "사용자관리"),
        // 20261005작5 §5-1 (P-1) — 「직원 계정 관리」 3단계. USERS = 1 조회 · USERS_ACCOUNT = 2 계정설정 · USERS_SEAT = 3 구독계정추가.
        // 🔴 기존 USERS 의 can_create/update 를 2단계로 재해석하지 않는다 — 옛 체크가 몰래 계정 권한으로 승격된다. 새 코드는 0 에서 시작(#11).
        // 판정은 GetUsersLevelAsync 하나(위가 아래를 포함) · 강제는 API [RequireUsersLevel(n)].
        ("USERS_ACCOUNT", "계정설정"),
        ("USERS_SEAT", "구독계정추가")
    ];

    /// <summary>20261230 결함 97 — 권한 줄의 이름(「권한 설정」 화면과 같은 이름). 없는 코드면 <c>null</c>.</summary>
    public static string? MenuNameOf(string code) => MenuList.FirstOrDefault(m => m.Code == code).Name;

    /// <summary>20261005작5 — 「직원 계정 관리」 단계 코드(단계 1·2·3 순).</summary>
    public static readonly string[] UsersLevelCodes = ["USERS", "USERS_ACCOUNT", "USERS_SEAT"];

    // ⬛ [틀린 설명 · 20261225 고침] 「네 칸은 전체허용 단추만 켠다. 그래서 따로 골라 준 직원은 여기에 걸리지 않는다」
    //    — 전체허용을 누른 뒤에 단계를 고르면 옛 화면은 보기 칸만 바꿔 네 칸이 그대로 남았다. 이 표시 하나로는 판정하지 않는다.
    /// <summary>
    /// 20261225 직원 권한 갈래 B §3-1 (대표 결재 DC-753) — <c>USERS</c> 줄에 <b>「전체허용」을 누른 자국</b>이 있나.
    /// 등록 · 수정 · 삭제 · 내보내기 네 칸이 <b>모두</b> 켜져 있으면 참. 단계 판정은 <see cref="UsersLevelFromRows"/> 가 한다.
    /// </summary>
    public static bool IsUsersRowFromSelectAll(MenuPermissionDto? usersRow) =>
        usersRow is not null
        && usersRow.CanCreate && usersRow.CanUpdate && usersRow.CanDelete && usersRow.CanExport;

    /// <summary>
    /// 20261225 §3-1 — 세 줄 → 단계(0~3). <b>판정 · 저장 · 화면에 내려 주는 값이 모두 이 함수 하나를 쓴다.</b>
    /// 전체허용에 딸려 켜진 꼴이면 0, 아니면 보기가 켜진 가장 높은 단계.
    /// 아래 단계 줄이 없어도 위가 포함된다(20261005작5 판정 그대로).
    /// </summary>
    /// <remarks>
    /// 전체허용을 누른 자국(네 칸)이 있어도 <b>2단계 보기 켜짐 + 3단계 보기 꺼짐</b>이면 고른 단계 그대로 2다 —
    /// 전체허용은 두 줄을 함께 켜므로 이 꼴은 대표님이 그 뒤에 따로 골라야만 생긴다(DC-753 「막지 않음」).
    /// 전체허용 뒤에 고른 1 · 3단계는 자료가 전체허용만 누른 것과 똑같아 가를 수 없다(3 = 세 줄 모두 보기 ·
    /// 1 = 단계가 생기기 전에 전체허용을 받고 그 뒤 다시 저장한 직원, 또는 옛 권한 화면의 전체 허용 — 두 줄이 꺼져 있다). 막는 쪽(0)으로 둔다(CTO 판정 12-25). 대표님이 다시 고르면 네 칸이 지워져 그 뒤로는 모호하지 않다.
    /// 🔴 고치면 바로 아래 <see cref="HasUsersLevelSql"/> 도 같이 고친다.
    /// </remarks>
    public static int UsersLevelFromRows(IEnumerable<MenuPermissionDto> rows)
    {
        var list = rows as IReadOnlyCollection<MenuPermissionDto> ?? rows.ToList();
        bool ViewOn(int i) =>
            list.Any(r => string.Equals(r.MenuCode, UsersLevelCodes[i], StringComparison.OrdinalIgnoreCase) && r.CanView);

        // ⬛ [낡은 조건 · 20261225 고침] 네 칸만 보고 0 — 전체허용 뒤에 2단계를 따로 고른 직원까지 0이 됐다.
        // ⬛ if (list.Any(r => string.Equals(r.MenuCode, UsersLevelCodes[0], …) && IsUsersRowFromSelectAll(r))) return 0;
        var selectAllMark = list.Any(r => string.Equals(r.MenuCode, UsersLevelCodes[0], StringComparison.OrdinalIgnoreCase)
                                          && IsUsersRowFromSelectAll(r));
        if (selectAllMark && !(ViewOn(1) && !ViewOn(2))) return 0;

        var level = 0;
        for (var i = 0; i < UsersLevelCodes.Length; i++)
        {
            if (ViewOn(i)) level = i + 1;
        }
        return level;
    }

    /// <summary>
    /// 20261225 — <see cref="UsersLevelFromRows"/> 의 「단계가 1 이상인가」를 SQL 로 옮긴 참/거짓 식(별칭 <c>u</c> = users).
    /// 바꾸기(UPDATE)의 조건 안에서 판정해야 하는 자리(<c>UserService</c>)가 쓴다 — 읽고 나서 바꾸면 그 사이가 벌어진다.
    /// </summary>
    public const string HasUsersLevelSql =
        "COALESCE((SELECT MAX(CASE WHEN p.can_view = 1 THEN 1 ELSE 0 END) = 1 "
        + "AND (MAX(CASE WHEN p.menu_code = 'USERS' AND p.can_create = 1 AND p.can_update = 1 AND p.can_delete = 1 AND p.can_export = 1 THEN 1 ELSE 0 END) = 0 "
        + "OR (MAX(CASE WHEN p.menu_code = 'USERS_ACCOUNT' AND p.can_view = 1 THEN 1 ELSE 0 END) = 1 "
        + "AND MAX(CASE WHEN p.menu_code = 'USERS_SEAT' AND p.can_view = 1 THEN 1 ELSE 0 END) = 0)) "
        + "FROM user_permissions p WHERE p.user_id = u.user_id AND p.tenant_id = u.tenant_id "
        + "AND p.menu_code IN ('USERS', 'USERS_ACCOUNT', 'USERS_SEAT')), 0) = 1";

    public PermissionService(IDbConnection db, ICurrentTenant currentTenant)
    {
        _db = db;
        _currentTenant = currentTenant;
    }

    public async Task<List<UserPermissionDto>> GetAllUsersPermissionsAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // ERP 내부 권한은 employees 테이블 기준 (SaaS 계층 혼용 금지)
        var employees = (await _db.QueryAsync<EmployeeRow>(new CommandDefinition(
            """
            SELECT
                e.employee_id AS EmployeeId,
                e.user_id AS UserId,
                e.emp_name AS EmpName,
                e.emp_no AS EmpNo,
                e.position AS Position,
                e.role AS Role
            FROM employees e
            WHERE e.tenant_id = @TenantId
              AND e.is_active = 1
            ORDER BY
              CASE e.role
                WHEN 'TenantAdmin' THEN 1
                WHEN 'Manager' THEN 2
                ELSE 3
              END,
              e.emp_name
            """,
            new { TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false)).ToList();

        var result = new List<UserPermissionDto>();
        foreach (var emp in employees)
        {
            var permKey = PermKeyOf(emp);
            var dto = await GetByKeyAsync(permKey, tenantId, ct).ConfigureAwait(false);

            result.Add(new UserPermissionDto
            {
                UserId = permKey,
                UserName = emp.EmpNo,
                EmpName = emp.EmpName,
                Role = emp.Role,
                Permissions = dto?.Permissions ?? BuildDefaultMenus()
            });
        }

        return result;
    }

    public async Task<UserPermissionDto?> GetAsync(string userId, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // employees 기준으로 먼저 조회 (user_id 또는 employee_id)
        var emp = await _db.QueryFirstOrDefaultAsync<EmployeeRow>(new CommandDefinition(
            """
            SELECT
                e.employee_id AS EmployeeId,
                e.user_id AS UserId,
                e.emp_name AS EmpName,
                e.emp_no AS EmpNo,
                e.position AS Position,
                e.role AS Role
            FROM employees e
            WHERE e.tenant_id = @TenantId
              AND e.is_active = 1
              AND (e.user_id = @Key OR e.employee_id = @Key)
            """,
            new { Key = userId, TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false);

        if (emp is null)
        {
            return null;
        }

        var permKey = PermKeyOf(emp);
        var dto = await GetByKeyAsync(permKey, tenantId, ct).ConfigureAwait(false);

        return new UserPermissionDto
        {
            UserId = permKey,
            UserName = emp.EmpNo,
            EmpName = emp.EmpName,
            Role = emp.Role,
            Permissions = dto?.Permissions ?? BuildDefaultMenus()
        };
    }

    /// <summary>권한 줄의 주인 — 계정이 있으면 계정번호, 없으면(빈 글자 포함) 사원번호.</summary>
    private static string PermKeyOf(EmployeeRow emp) =>
        string.IsNullOrEmpty(emp.UserId) ? emp.EmployeeId : emp.UserId;

    /// <summary>권한 화면을 열어 둔 사이 그 직원의 계정이 없어졌을 때 알리는 글.</summary>
    internal const string AccountChangedText = "그 사이 계정이 바뀌었습니다. 화면을 다시 열어 주세요.";

    /// <summary>
    /// 결함 12 — 저장 직전에 주인을 다시 푼다. 권한 화면을 열어 둔 사이 계정이 생겼으면 화면은 옛 사원번호를 보낸다.
    /// 사원 줄을 잠가, 계정 만들기(<c>UserService.CreateForEmployeeAsync</c>)와 겹쳐도 어느 한쪽이 먼저 끝난 뒤 이어진다.
    /// </summary>
    private async Task<string> ResolveSaveKeyAsync(string key, string tenantId, IDbTransaction tx, CancellationToken ct)
    {
        var accountId = await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            """
            SELECT e.user_id
            FROM employees e
            WHERE e.tenant_id = @TenantId
              AND e.employee_id = @Key
            FOR UPDATE
            """,
            new { TenantId = tenantId, Key = key },
            transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(accountId)) return accountId;

        // 화면이 들고 있던 계정이 그 사이 없어졌으면 저장하지 않는다. 저장된 것처럼 알리면 안 된다.
        var gone = await _db.QueryFirstOrDefaultAsync<int?>(new CommandDefinition(
            """
            SELECT 1
            FROM users
            WHERE tenant_id = @TenantId AND user_id = @Key AND is_deleted = 1
              AND NOT EXISTS (SELECT 1 FROM employees WHERE tenant_id = @TenantId AND user_id = @Key)
            """,
            new { TenantId = tenantId, Key = key },
            transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return gone is null ? key : throw new InvalidOperationException(AccountChangedText);
    }

    private async Task<UserPermissionDto?> GetByKeyAsync(string permKey, string tenantId, CancellationToken ct)
    {
        var saved = (await _db.QueryAsync<MenuPermissionDto>(new CommandDefinition(
            """
            SELECT
                menu_code AS MenuCode,
                can_view AS CanView,
                can_create AS CanCreate,
                can_update AS CanUpdate,
                can_delete AS CanDelete,
                can_export AS CanExport
            FROM user_permissions
            WHERE user_id = @UserId
              AND tenant_id = @TenantId
            """,
            new { UserId = permKey, TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false)).ToDictionary(x => x.MenuCode, StringComparer.OrdinalIgnoreCase);

        // ⬛ [낡은 줄 · 20261225 고침] 네 칸만 보고 세 줄을 껐다 → 아래에서 판정 함수 하나로 맞춘다.
        // ⬛ if (saved.TryGetValue(UsersLevelCodes[0], out var usersRow) && IsUsersRowFromSelectAll(usersRow))
        // ⬛     foreach (var code in UsersLevelCodes) if (saved.TryGetValue(code, out var levelRow)) TurnOffRow(levelRow);

        var perms = MenuList.Select(m =>
        {
            if (saved.TryGetValue(m.Code, out var p))
            {
                p.MenuName = m.Name;
                return p;
            }

            return new MenuPermissionDto
            {
                MenuCode = m.Code,
                MenuName = m.Name
            };
        }).ToList();

        // 20261225 직원 권한 갈래 B §3-1 — 「직원 계정 관리」 세 줄은 판정(GetUsersLevelAsync)과 같은 단계로 맞춰 내려 준다.
        //   권한설정 · 사원관리 · 옛 권한 화면이 고침 없이 같은 단계를 보인다. 네 칸을 끄므로 받은 값을 그대로 다시 저장해도 단계가 안 바뀐다.
        ApplyUsersLevel(perms, UsersLevelFromRows(perms));

        return new UserPermissionDto
        {
            UserId = permKey,
            Permissions = perms
        };
    }

    private List<MenuPermissionDto> BuildDefaultMenus()
    {
        return MenuList.Select(m => new MenuPermissionDto
        {
            MenuCode = m.Code,
            MenuName = m.Name
        }).ToList();
    }

    public async Task SaveAsync(SavePermissionsDto dto, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 🔴 20261005작5 §5-1 · [3-V] V5-05 — 「직원 계정 관리」 세 줄은 늘 함께 저장한다(위→아래 채움).
        //   세 줄 중 하나라도 왔으면 단계를 하나로 정하고 세 줄을 다시 만든다. 하나도 안 왔으면 손대지 않는다.
        NormalizeUsersLevelRows(dto);

        // 20261227 DF-E-009-② — 한 번의 저장은 한 거래다. 모든 줄이 저장되거나 하나도 바뀌지 않는다(실패 · 취소면 확정 전에 끝나 되돌아간다).
        using var tx = _db.BeginTransaction();
        var permKey = await ResolveSaveKeyAsync(dto.UserId, tenantId, tx, ct).ConfigureAwait(false);

        foreach (var p in dto.Permissions)
        {
            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO user_permissions (
                  perm_id, tenant_id, user_id,
                  menu_code, can_view,
                  can_create, can_update,
                  can_delete, can_export,
                  created_at, updated_at)
                VALUES (
                  UUID(), @TenantId, @UserId,
                  @MenuCode, @CanView,
                  @CanCreate, @CanUpdate,
                  @CanDelete, @CanExport,
                  NOW(6), NOW(6))
                ON DUPLICATE KEY UPDATE
                  can_view   = @CanView,
                  can_create = @CanCreate,
                  can_update = @CanUpdate,
                  can_delete = @CanDelete,
                  can_export = @CanExport,
                  updated_at = NOW(6)
                """,
                new
                {
                    TenantId = tenantId,
                    UserId = permKey,
                    MenuCode = p.MenuCode,
                    CanView = p.CanView ? 1 : 0,
                    CanCreate = p.CanCreate ? 1 : 0,
                    CanUpdate = p.CanUpdate ? 1 : 0,
                    CanDelete = p.CanDelete ? 1 : 0,
                    CanExport = p.CanExport ? 1 : 0
                },
                transaction: tx,
                cancellationToken: ct)).ConfigureAwait(false);
        }

        tx.Commit();
    }

    public async Task<bool> HasPermissionAsync(string userId, string tenantId, string menuCode, string action, CancellationToken ct = default)
    {
        // Layer 0 — 부모계정(tenant_admin)은 항상 전권 (락아웃 방지)
        //   platform_admin 절 제거 (보안 격벽 2026-06-18): 본사 계층은 백오피스 전용 — ERP가 발급 안 함.
        if (userId == _currentTenant.UserId &&
            _currentTenant.AccountType == "tenant_admin")
        {
            return true;
        }

        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var col = action.ToLowerInvariant() switch
        {
            "view" => "can_view",
            "create" => "can_create",
            "update" => "can_update",
            "delete" => "can_delete",
            "export" => "can_export",
            _ => "can_view"
        };

        var result = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            $"""
            SELECT COALESCE({col}, 0)
            FROM user_permissions
            WHERE user_id = @UserId
              AND tenant_id = @TenantId
              AND menu_code = @MenuCode
            """,
            new { UserId = userId, TenantId = tenantId, MenuCode = menuCode },
            cancellationToken: ct)).ConfigureAwait(false);

        return result == 1;
    }

    /// <summary>
    /// 20261005작5 §5-1 — 「직원 계정 관리」 단계. 대표·관리자(Layer 0 · <see cref="HasPermissionAsync"/> 와 같은 조건) = 3 ·
    /// 아니면 저장된 세 코드 중 <c>can_view=1</c> 인 가장 높은 단계(USERS_SEAT 3 · USERS_ACCOUNT 2 · USERS 1 · 없음 0).
    /// 아래 단계 행이 없어도 위가 포함된다(판정이 보장 — 저장이 어긋나도 안전).
    /// </summary>
    public async Task<int> GetUsersLevelAsync(string userId, string tenantId, CancellationToken ct = default)
    {
        if (userId == _currentTenant.UserId &&
            _currentTenant.AccountType == "tenant_admin")
        {
            return 3;
        }

        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // ⬛ [낡은 조회 · 20261225 직원 권한 갈래 B §3-1] 보기 칸만 봐서 「전체허용」에 딸려 켜진 세 줄도 3단계가 됐다.
        // ⬛ var level = await _db.ExecuteScalarAsync<int?>(
        // ⬛     SELECT MAX(CASE menu_code WHEN 'USERS_SEAT' THEN 3 WHEN 'USERS_ACCOUNT' THEN 2 WHEN 'USERS' THEN 1 ELSE 0 END)
        // ⬛     FROM user_permissions WHERE user_id = @UserId AND tenant_id = @TenantId
        // ⬛       AND menu_code IN ('USERS', 'USERS_ACCOUNT', 'USERS_SEAT') AND can_view = 1);
        // ⬛ return level ?? 0;
        // 20261225 §3-1 — 세 줄을 칸까지 읽어 같은 판정 함수로 센다(이미 저장된 직원 · 백업에서 되살아난 줄까지 막힘 · 다시 저장할 것 없음).
        var rows = await _db.QueryAsync<MenuPermissionDto>(new CommandDefinition(
            """
            SELECT
                menu_code AS MenuCode,
                can_view AS CanView,
                can_create AS CanCreate,
                can_update AS CanUpdate,
                can_delete AS CanDelete,
                can_export AS CanExport
            FROM user_permissions
            WHERE user_id = @UserId
              AND tenant_id = @TenantId
              AND menu_code IN ('USERS', 'USERS_ACCOUNT', 'USERS_SEAT')
            """,
            new { UserId = userId, TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false);

        return UsersLevelFromRows(rows);
    }

    /// <summary>
    /// 20261225 직원 권한 갈래 B §3-2 — 내가 볼 수 있는 메뉴 코드. 대표(Layer 0 · <see cref="HasPermissionAsync"/> 와 같은 조건) = <c>MenuList</c> 전부 ·
    /// 직원 = <c>can_view=1</c> 인 메뉴. 「직원 계정 관리」 세 코드는 <see cref="GetUsersLevelAsync"/> 결과로 넣고 뺀다(전체허용에 딸려 켜진 것은 빠진다).
    /// </summary>
    /// <remarks>화면이 「무엇을 그릴지」 고르는 재료일 뿐이다 — 막는 것은 서버 문(<c>[RequirePermission]</c>)이 한다.</remarks>
    public async Task<List<string>> GetViewableMenusAsync(string userId, string tenantId, CancellationToken ct = default)
    {
        if (userId == _currentTenant.UserId &&
            _currentTenant.AccountType == "tenant_admin")
        {
            return MenuList.Select(m => m.Code).ToList();
        }

        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var viewable = (await _db.QueryAsync<string>(new CommandDefinition(
            """
            SELECT menu_code
            FROM user_permissions
            WHERE user_id = @UserId
              AND tenant_id = @TenantId
              AND can_view = 1
            """,
            new { UserId = userId, TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        viewable.ExceptWith(UsersLevelCodes);
        var level = await GetUsersLevelAsync(userId, tenantId, ct).ConfigureAwait(false);
        viewable.UnionWith(UsersLevelCodes.Take(level));

        // 메뉴 목록에 있는 코드만 목록 순서 · 목록 글자로 돌려준다(옛 이름으로 남은 줄은 메뉴가 아니다).
        return MenuList.Where(m => viewable.Contains(m.Code)).Select(m => m.Code).ToList();
    }

    /// <summary>
    /// 20261229 결함 13 · 15 — 메뉴 코드 → 등록 · 수정 · 삭제 · 출력. 대표(Layer 0)는 모든 메뉴가 참, 직원은 저장된 칸 그대로다.
    /// 하나도 안 켠 메뉴는 넣지 않는다. 「직원 계정 관리」 세 코드는 「보기」만 뜻이 있어 넣지 않는다.
    /// </summary>
    /// <remarks>화면이 단추를 그릴지 고르는 재료다. 막는 것은 서버 문이 한다.</remarks>
    public async Task<Dictionary<string, MenuActionsDto>> GetMenuActionsAsync(string userId, string tenantId, CancellationToken ct = default)
    {
        var menus = MenuList.Select(m => m.Code).Except(UsersLevelCodes, StringComparer.OrdinalIgnoreCase);
        if (userId == _currentTenant.UserId &&
            _currentTenant.AccountType == "tenant_admin")
        {
            return menus.ToDictionary(code => code, _ => new MenuActionsDto(true, true, true, true), StringComparer.Ordinal);
        }

        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var saved = (await _db.QueryAsync<MenuPermissionDto>(new CommandDefinition(
            """
            SELECT
                menu_code AS MenuCode,
                can_view AS CanView,
                can_create AS CanCreate,
                can_update AS CanUpdate,
                can_delete AS CanDelete,
                can_export AS CanExport
            FROM user_permissions
            WHERE user_id = @UserId
              AND tenant_id = @TenantId
            """,
            new { UserId = userId, TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false)).ToDictionary(x => x.MenuCode, StringComparer.OrdinalIgnoreCase);

        var result = new Dictionary<string, MenuActionsDto>(StringComparer.Ordinal);
        foreach (var code in menus)
        {
            if (saved.TryGetValue(code, out var p) && (p.CanCreate || p.CanUpdate || p.CanDelete || p.CanExport))
                result[code] = new MenuActionsDto(p.CanCreate, p.CanUpdate, p.CanDelete, p.CanExport);
        }
        return result;
    }

    /// <summary>20261225 §3-1 — 한 줄의 다섯 칸을 모두 끈다.</summary>
    private static void TurnOffRow(MenuPermissionDto row)
    {
        row.CanView = false;
        row.CanCreate = false;
        row.CanUpdate = false;
        row.CanDelete = false;
        row.CanExport = false;
    }

    /// <summary>20261225 — 「직원 계정 관리」 세 줄을 단계 하나로 맞춘다(보기 칸만 뜻을 가짐 · 나머지 네 칸은 늘 끔). 다른 메뉴 줄은 손대지 않는다.</summary>
    private static void ApplyUsersLevel(IEnumerable<MenuPermissionDto> rows, int level)
    {
        foreach (var row in rows)
        {
            var i = Array.FindIndex(UsersLevelCodes, c => string.Equals(c, row.MenuCode, StringComparison.OrdinalIgnoreCase));
            if (i < 0) continue;
            row.MenuCode = UsersLevelCodes[i];
            TurnOffRow(row);
            row.CanView = level >= i + 1;
        }
    }

    // ⬛ [낡은 설명 · 20261225 갈래 B §3-1] 세 줄을 단계 하나로 맞춘다. USERS 줄의 나머지 칸(create 등 · 옛 값)은 온 그대로 둔다.
    /// <summary>
    /// 20261005작5 V5-05 — 세 줄을 단계 하나로 맞춘다. 20261225 §3-1 — 전체허용에 딸려 켜진 꼴이면 0단계로 저장하고,
    /// <c>USERS</c> 를 포함한 세 줄의 나머지 네 칸은 늘 0(보기 칸만 뜻을 가진다).
    /// </summary>
    internal static void NormalizeUsersLevelRows(SavePermissionsDto dto)
    {
        var rows = dto.Permissions
            .Where(p => UsersLevelCodes.Contains(p.MenuCode, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (rows.Count == 0) return;

        // ⬛ [낡은 줄 · 20261225 갈래 B §3-1] 보기 칸만으로 단계를 정했다(전체허용이 3단계로 저장됨) → 판정 함수 하나로
        // ⬛ var level = 0;
        // ⬛ for (var i = 0; i < UsersLevelCodes.Length; i++)
        // ⬛ {
        // ⬛     if (rows.Any(r => string.Equals(r.MenuCode, UsersLevelCodes[i], StringComparison.OrdinalIgnoreCase) && r.CanView))
        // ⬛         level = i + 1;
        // ⬛ }
        var level = UsersLevelFromRows(rows);

        foreach (var code in UsersLevelCodes)
        {
            if (!rows.Any(r => string.Equals(r.MenuCode, code, StringComparison.OrdinalIgnoreCase)))
                dto.Permissions.Add(new MenuPermissionDto { MenuCode = code });
        }
        // ⬛ [낡은 줄 · 20261225 갈래 B §3-1] if (i > 0) { 네 칸 끔 } — USERS 줄만 네 칸을 온 그대로 뒀다. 이제 세 줄 모두 끈다
        //   (남겨 두면 대표님이 따로 고른 단계가 다음에 읽을 때 「전체허용에 딸려 켜진 것」으로 잘못 읽힌다).
        // 세 코드는 「보기」 한 칸만 뜻을 가진다 — 나머지 칸은 늘 0(안 먹는 값을 남기지 않는다).
        ApplyUsersLevel(dto.Permissions, level);
    }

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State == ConnectionState.Open)
        {
            return;
        }

        if (_db is DbConnection dbConnection)
        {
            await dbConnection.OpenAsync(ct).ConfigureAwait(false);
            return;
        }

        _db.Open();
    }

    private sealed class EmployeeRow
    {
        public string EmployeeId { get; set; } = "";
        public string? UserId { get; set; }
        public string EmpName { get; set; } = "";
        public string EmpNo { get; set; } = "";
        public string? Position { get; set; }
        public string Role { get; set; } = "";
    }
}
