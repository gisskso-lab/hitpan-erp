using System.Data;
using System.Data.Common;
using System.Text.Json;
using Dapper;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;

namespace HitPan.Application.Services;

/// <summary>20261230 결함 71 — 경비 영수증 올리기 · 보기 · 지우기. 권한은 부를 때마다 다시 본다.</summary>
/// <remarks>파일은 고객 PC 의 DB 에만 둔다(#18 · #22). 본사로 가는 자료 · 외부로 내보내는 자료에 이 표를 넣지 않는다.</remarks>
public sealed class ExpenseReceiptService : IExpenseReceiptService
{
    public const int MaxBytes = 3 * 1024 * 1024;
    /// <summary>직원 경비 신청(<c>hr_expense_requests</c>).</summary>
    public const string Hr = "hr";
    /// <summary>회계 경비(<c>expenses</c>).</summary>
    public const string Accounting = "acc";

    private const string WrongKind = "영수증은 jpg · png · pdf 파일만 올릴 수 있습니다.";

    private static readonly Dictionary<string, (string ContentType, byte[] Head)> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = ("image/jpeg", [0xFF, 0xD8, 0xFF]),
        [".jpeg"] = ("image/jpeg", [0xFF, 0xD8, 0xFF]),
        [".png"] = ("image/png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        [".pdf"] = ("application/pdf", "%PDF-"u8.ToArray()),
    };

    private readonly IDbConnection _db;
    private readonly IAuditService? _audit;

    public ExpenseReceiptService(IDbConnection db, IAuditService? audit = null)
    {
        _db = db;
        _audit = audit;
    }

    /// <summary>파일을 받을 수 있는지 보고 형식을 정한다. 이름의 확장자와 파일의 첫 바이트가 같은 형식이어야 한다.</summary>
    internal static (string Name, string ContentType) Check(string? fileName, byte[] content)
    {
        // 브라우저에 따라 길까지 보낸다. 이름만 남긴다.
        var name = (fileName ?? string.Empty).Replace('\\', '/').Split('/')[^1].Trim();
        name = new string(name.Where(c => !char.IsControl(c)).ToArray());
        if (content.Length == 0) throw new InvalidOperationException("빈 파일은 올릴 수 없습니다.");
        if (content.Length > MaxBytes) throw new InvalidOperationException("영수증은 한 장에 3MB까지 올릴 수 있습니다.");
        var ext = Path.GetExtension(name);
        if (!Kinds.TryGetValue(ext, out var kind)) throw new InvalidOperationException(WrongKind);
        if (!content.AsSpan().StartsWith(kind.Head))
            throw new InvalidOperationException("파일 이름과 실제 형식이 다릅니다. " + WrongKind);
        if (name.Length > 255) name = name[..(255 - ext.Length)] + ext;
        return (name, kind.ContentType);
    }

    public async Task SaveAsync(
        string tenantId, string source, string expenseId, ExpenseReceiptActor actor, string fileName, byte[] content, CancellationToken ct = default)
    {
        var (name, contentType) = Check(fileName, content);
        await EnsureOpenAsync(ct);
        using (var tx = await BeginAsync(ct))
        {
            await EnsureCanChangeAsync(tx, tenantId, source, expenseId, actor, ct);
            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO expense_receipts
                    (receipt_id, tenant_id, source, expense_id, original_name, content_type, file_size, content, uploaded_by, uploaded_at)
                VALUES (@Id, @TenantId, @Source, @ExpenseId, @Name, @ContentType, @Size, @Content, @Who, NOW(6))
                ON DUPLICATE KEY UPDATE original_name = VALUES(original_name), content_type = VALUES(content_type), file_size = VALUES(file_size),
                    content = VALUES(content), uploaded_by = VALUES(uploaded_by), uploaded_at = VALUES(uploaded_at)
                """,
                new
                {
                    Id = Guid.NewGuid().ToString(), TenantId = tenantId, Source = source, ExpenseId = expenseId, Name = name,
                    ContentType = contentType, Size = content.Length, Content = content, Who = actor.EmployeeId ?? string.Empty
                }, tx, cancellationToken: ct));
            tx.Commit();
        }
        if (_audit is not null)
            await _audit.LogAsync("update", "expense_receipt", expenseId,
                afterJson: JsonSerializer.Serialize(new { file = name, size = content.Length }), ct: ct);
    }

    public async Task DeleteAsync(string tenantId, string source, string expenseId, ExpenseReceiptActor actor, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        using (var tx = await BeginAsync(ct))
        {
            await EnsureCanChangeAsync(tx, tenantId, source, expenseId, actor, ct);
            if (await _db.ExecuteAsync(new CommandDefinition(
                    "DELETE FROM expense_receipts WHERE tenant_id = @TenantId AND source = @Source AND expense_id = @Id",
                    new { TenantId = tenantId, Source = source, Id = expenseId }, tx, cancellationToken: ct)) == 0)
                throw new KeyNotFoundException("올린 영수증이 없습니다.");
            tx.Commit();
        }
        if (_audit is not null) await _audit.LogAsync("delete", "expense_receipt", expenseId, ct: ct);
    }

    public async Task<ExpenseReceiptFile> GetAsync(
        string tenantId, string source, string expenseId, ExpenseReceiptActor viewer, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var expense = await FindExpenseAsync(null, tenantId, source, expenseId, ct);
        if (!viewer.CanViewAccounting && !await CanViewAsync(_db, tenantId, expenseId, expense.EmployeeId, viewer.EmployeeId, ct))
            throw new UnauthorizedAccessException("이 영수증을 볼 권한이 없습니다.");
        return await _db.QueryFirstOrDefaultAsync<ExpenseReceiptFile>(new CommandDefinition(
            """
            SELECT original_name AS OriginalName, content_type AS ContentType, content AS Content
              FROM expense_receipts WHERE tenant_id = @TenantId AND source = @Source AND expense_id = @Id
            """,
            new { TenantId = tenantId, Source = source, Id = expenseId }, cancellationToken: ct))
            ?? throw new KeyNotFoundException("올린 영수증이 없습니다.");
    }

    /// <summary>결재 상세에 [영수증 보기]를 보일지. 파일이 있고 이 사람이 볼 수 있으면 어느 경비 표의 것인지 돌려준다.</summary>
    internal static async Task<string?> FindViewableSourceAsync(
        IDbConnection db, string tenantId, string expenseId, string viewerEmployeeId, CancellationToken ct)
    {
        var row = await db.QueryFirstOrDefaultAsync<(string? Source, string? EmployeeId)>(new CommandDefinition(
            """
            SELECT r.source AS Source, COALESCE(h.employee_id, e.employee_id) AS EmployeeId
              FROM expense_receipts r
              LEFT JOIN hr_expense_requests h ON r.source = 'hr' AND h.tenant_id = r.tenant_id AND h.request_id = r.expense_id
              LEFT JOIN expenses e ON r.source = 'acc' AND e.tenant_id = r.tenant_id AND e.expense_id = r.expense_id
             WHERE r.tenant_id = @TenantId AND r.expense_id = @Id
            """,
            new { TenantId = tenantId, Id = expenseId }, cancellationToken: ct));
        return row.Source is not null && await CanViewAsync(db, tenantId, expenseId, row.EmployeeId, viewerEmployeeId, ct) ? row.Source : null;
    }

    /// <summary>신청한 본인, 그 결재 문서의 결재자(기간 안 위임자 · 이미 결재한 사람), 대표. 「회계」 조회는 부르는 쪽이 따로 본다.</summary>
    private static async Task<bool> CanViewAsync(
        IDbConnection db, string tenantId, string expenseId, string? expenseEmployeeId, string? viewer, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(viewer) || viewer == "unknown") return false;
        if (string.Equals(expenseEmployeeId, viewer, StringComparison.OrdinalIgnoreCase)) return true;
        var approver = await db.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM approval_documents ad
             WHERE ad.tenant_id = @TenantId AND ad.doc_type = 'expense' AND ad.ref_id = @Id
               AND (EXISTS (SELECT 1 FROM approval_history h
                             WHERE h.tenant_id = ad.tenant_id AND h.approval_id = ad.approval_id AND h.approver_id = @Viewer)
                    OR EXISTS (SELECT 1 FROM approval_doc_lines al
                                WHERE al.tenant_id = ad.tenant_id AND al.doc_type = ad.doc_type AND al.is_active = 1
                                  AND (al.approver_id = @Viewer
                                       OR (al.delegate_id = @Viewer AND CURDATE() BETWEEN al.delegate_start AND al.delegate_end))))
            """,
            new { TenantId = tenantId, Id = expenseId, Viewer = viewer }, cancellationToken: ct));
        return approver > 0 || await ExpenseApproverGuard.IsOwnerEmployeeAsync(db, null, tenantId, viewer, ct);
    }

    /// <summary>올리고 바꾸고 지우는 것은 「대기」일 때만. 직원 신청은 본인만, 회계 경비는 「회계」 수정 권한만.</summary>
    private async Task EnsureCanChangeAsync(
        IDbTransaction tx, string tenantId, string source, string expenseId, ExpenseReceiptActor actor, CancellationToken ct)
    {
        var expense = await FindExpenseAsync(tx, tenantId, source, expenseId, ct);
        var allowed = source == Hr
            ? !string.IsNullOrWhiteSpace(actor.EmployeeId) && string.Equals(expense.EmployeeId, actor.EmployeeId, StringComparison.OrdinalIgnoreCase)
            : actor.CanUpdateAccounting;
        if (!allowed) throw new UnauthorizedAccessException("이 경비의 영수증을 바꿀 권한이 없습니다.");
        if (expense.Status != "pending") throw new InvalidOperationException("처리가 끝난 경비의 영수증은 바꿀 수 없습니다.");
    }

    /// <summary>우리 회사의 경비 줄. 거래 안이면 잠근다(보는 사이에 승인되지 않게).</summary>
    private async Task<(string? EmployeeId, string? Status)> FindExpenseAsync(
        IDbTransaction? tx, string tenantId, string source, string expenseId, CancellationToken ct)
    {
        var sql = source switch
        {
            Hr => "SELECT employee_id AS EmployeeId, status AS Status FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id = @Id",
            Accounting => "SELECT employee_id AS EmployeeId, approval_status AS Status FROM expenses WHERE tenant_id = @TenantId AND expense_id = @Id AND is_active = 1",
            _ => throw new KeyNotFoundException("경비를 찾을 수 없습니다."),
        };
        var row = await _db.QueryFirstOrDefaultAsync<(string? EmployeeId, string? Status)>(new CommandDefinition(
            sql + (tx is null ? string.Empty : " FOR UPDATE"), new { TenantId = tenantId, Id = expenseId }, tx, cancellationToken: ct));
        return row.Status is null ? throw new KeyNotFoundException("경비를 찾을 수 없습니다.") : row;
    }

    private async Task<IDbTransaction> BeginAsync(CancellationToken ct)
        => _db is DbConnection c ? await c.BeginTransactionAsync(ct) : _db.BeginTransaction();

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State == ConnectionState.Open) return;
        if (_db is DbConnection c) { await c.OpenAsync(ct); return; }
        _db.Open();
    }
}
