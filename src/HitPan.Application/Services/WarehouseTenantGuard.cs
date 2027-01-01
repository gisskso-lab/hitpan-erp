using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>20261231 — 매입 · 판매 전표의 줄에 우리 회사가 지금 쓰는 창고만 들어가게 한다(<see cref="ItemTenantGuard"/> 와 같은 꼴).</summary>
/// <remarks>
/// 빈 값은 건너뛴다. 기본 창고로 채우는 길이고 그 길은 쓰는 창고만 준다.
/// 되돌리는 길(반품 · 취소 · 삭제 · 이송의 보내는 창고)에서는 「지운 창고」를 막지 않는다. 막으면 지운 창고의 전표를 되돌릴 방법이 없다.
/// 반품은 창고를 요청에서 받으므로 우리 회사 창고인지만 본다(<see cref="EnsureBelongsAsync"/>).
/// </remarks>
public static class WarehouseTenantGuard
{
    /// <summary>다른 회사 창고인지 없는 창고인지 가르지 않는다(이름도 보이지 않는다).</summary>
    public const string NotThisTenantMessage = "이 회사에 등록되지 않은 창고가 들어 있습니다. 창고를 다시 골라 주세요.";

    /// <summary>저장 · 고쳐 저장의 첫 쓰기 앞에서 부른다. 잠그지 않는다 — 잠그면 창고 지우기와 서로를 기다리고, 마지막 막이는 확정이다.</summary>
    public static Task EnsureOpenForSaveAsync(IDbConnection db, string tenantId, IEnumerable<string?> warehouseIds, CancellationToken ct)
        => EnsureOpenForSaveAsync(db, null, tenantId, warehouseIds, ct);

    /// <summary>위와 같다. 부르는 쪽이 이미 거래를 연 저장이면 그 거래를 넘긴다.</summary>
    public static Task EnsureOpenForSaveAsync(IDbConnection db, IDbTransaction? tx, string tenantId, IEnumerable<string?> warehouseIds, CancellationToken ct)
        => EnsureAsync(db, tx, tenantId, warehouseIds, "", name => $"「{name}」은(는) 지워진 창고입니다. 그 줄의 창고를 다시 고른 뒤 저장해 주세요.", ct);

    /// <summary>확정 거래 안에서 전표 머리를 잠근 뒤, 재고를 잠그기 전에 부른다. 창고 줄을 나눠 잠가 확정이 끝날 때까지 지워지지 않게 한다.</summary>
    public static Task EnsureOpenForConfirmAsync(IDbConnection db, IDbTransaction tx, string tenantId, IEnumerable<string?> warehouseIds, CancellationToken ct)
        => EnsureAsync(db, tx, tenantId, warehouseIds, " LOCK IN SHARE MODE",
            name => $"「{name}」은(는) 지워진 창고라 확정하지 못했습니다. 전표를 열어 창고를 다시 고르고 저장한 뒤 확정해 주세요.", ct);

    /// <summary>반품에서 부른다. 우리 회사 창고인지만 보고, 지운 창고는 지나간다. 저장은 첫 쓰기 앞, 확정은 줄을 다시 읽은 뒤 재고를 쓰기 앞이다.</summary>
    /// <remarks>잠그지 않는다. 창고는 지워도 줄이 남고 회사가 바뀌지 않아, 본 뒤에 답이 달라질 일이 없다. 잠그면 창고 지우기와 서로를 기다린다.</remarks>
    public static Task EnsureBelongsAsync(IDbConnection db, IDbTransaction? tx, string tenantId, IEnumerable<string?> warehouseIds, CancellationToken ct)
        => EnsureAsync(db, tx, tenantId, warehouseIds, "", closedMessage: null, ct);

    private static async Task EnsureAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, IEnumerable<string?> warehouseIds, string lockClause, Func<string, string>? closedMessage, CancellationToken ct)
    {
        // 표의 비교 규칙이 대소문자 · 끝 빈칸을 같게 보므로 셈도 그렇게 맞춘다. 앞 빈칸은 다른 번호로 본다.
        var ids = warehouseIds.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.TrimEnd(' ')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return;
        if (string.IsNullOrWhiteSpace(tenantId)) throw new InvalidOperationException(NotThisTenantMessage);

        var rows = (await db.QueryAsync<(string Name, bool Open)>(new CommandDefinition(
            "SELECT wh_name, is_active FROM warehouses WHERE tenant_id = @TenantId AND warehouse_id IN @Ids ORDER BY warehouse_id" + lockClause,
            new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();
        if (rows.Count != ids.Count) throw new InvalidOperationException(NotThisTenantMessage);
        if (closedMessage is null) return;
        var closed = rows.Where(x => !x.Open).Select(x => x.Name).FirstOrDefault();
        if (closed is not null) throw new InvalidOperationException(closedMessage(closed));
    }
}
