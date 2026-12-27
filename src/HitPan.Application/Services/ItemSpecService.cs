using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.DTOs.Item;
using HitPan.Application.Interfaces;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace HitPan.Application.Services;

// 상품 규격 1:N 관리 (사장님 작업지시 2026-05-31)
// SOFT DELETE (is_active=0) — 절대원칙 #3 호환
public class ItemSpecService : IItemSpecService
{
    public const string DuplicateSpecMessage = "이미 등록된 규격입니다.";
    public const string DefaultSpecRequiredMessage = "먼저 다른 규격을 기본으로 바꿔 주세요.";
    public const string ItemNotFoundMessage = "상품을 찾을 수 없습니다.";

    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ItemSpecService> _logger;

    public ItemSpecService(IUnitOfWork unitOfWork, ILogger<ItemSpecService> logger)
    {
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ItemSpecDto>> GetByItemAsync(string tenantId, string itemId, bool activeOnly = true, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(tenantId)) throw new ArgumentException("tenant_id required", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(itemId)) throw new ArgumentException("item_id required", nameof(itemId));

        var db = _unitOfWork.GetDbConnection();
        await EnsureOpenAsync(db, ct).ConfigureAwait(false);
        // 진범 #99 봉합 (2026-05-31): DB-76 시드의 UUID() 함수가 MySqlConnector 메타에 Guid 힌트 저장
        // → SELECT 시 Guid 반환 → string DTO 충돌 → CAST AS CHAR 명시로 string 강제 정합
        var sql = activeOnly
            ? @"SELECT CAST(spec_id AS CHAR) AS SpecId, CAST(item_id AS CHAR) AS ItemId, spec_value AS SpecValue,
                       display_order AS DisplayOrder, is_default AS IsDefault, is_active AS IsActive
                FROM item_specs
                WHERE tenant_id = @TenantId AND item_id = @ItemId AND is_active = 1
                ORDER BY is_default DESC, display_order ASC, spec_value ASC"
            : @"SELECT CAST(spec_id AS CHAR) AS SpecId, CAST(item_id AS CHAR) AS ItemId, spec_value AS SpecValue,
                       display_order AS DisplayOrder, is_default AS IsDefault, is_active AS IsActive
                FROM item_specs
                WHERE tenant_id = @TenantId AND item_id = @ItemId
                ORDER BY is_active DESC, is_default DESC, display_order ASC, spec_value ASC";

        var rows = await db.QueryAsync<ItemSpecDto>(new CommandDefinition(sql,
            new { TenantId = tenantId, ItemId = itemId }, cancellationToken: ct));
        return rows.AsList();
    }

    public async Task<ItemSpecDto> CreateAsync(string tenantId, string itemId, CreateItemSpecRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.SpecValue))
            throw new InvalidOperationException("규격값은 비어있을 수 없습니다.");

        // 20261227 (DF-E-044-⑵) — 겹침 확인 → 넣기(또는 꺼진 줄 다시 켜기) → 기본 옮기기 → items.spec 맞추기를 한 묶음으로.
        //   종전에는 기본을 먼저 풀고 넣다 실패하면 기본이 사라졌고, 같은 값이면 DB 오류가 그대로 나갔다.
        var specId = await InItemLockAsync(tenantId, itemId, async (db, tx) =>
        {
            // 같은 값인지는 DB 비교로 본다(유일 색인 uk_item_specs_value 와 같은 잣대 — 대소문자 · 끝 공백).
            var same = await db.QueryFirstOrDefaultAsync<SpecRow>(new CommandDefinition(
                @"SELECT CAST(spec_id AS CHAR) AS SpecId, spec_value AS SpecValue, is_default AS IsDefault, is_active AS IsActive
                  FROM item_specs
                  WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_value = @SpecValue",
                new { TenantId = tenantId, ItemId = itemId, request.SpecValue }, tx, cancellationToken: ct));

            if (same is { IsActive: true })
                throw new InvalidOperationException(DuplicateSpecMessage);

            var id = same?.SpecId ?? Guid.NewGuid().ToString();
            if (request.IsDefault)
                await ReleaseOtherDefaultsAsync(db, tx, tenantId, itemId, id, ct);

            // 꺼진 줄을 다시 켤 때 is_default 는 요청 값으로 덮는다. 옛 끄기는 is_active 만 내려서
            // 기본이던 줄이 is_default = 1 로 남아 있고, 그대로 켜면 기본이 둘이 된다.
            await db.ExecuteAsync(new CommandDefinition(
                same is null
                    ? @"INSERT INTO item_specs
                          (spec_id, tenant_id, item_id, spec_value, display_order, is_default, is_active)
                        VALUES
                          (@SpecId, @TenantId, @ItemId, @SpecValue, @DisplayOrder, @IsDefault, 1)"
                    : @"UPDATE item_specs
                        SET spec_value = @SpecValue,
                            display_order = @DisplayOrder,
                            is_default = @IsDefault,
                            is_active = 1
                        WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id = @SpecId",
                new
                {
                    SpecId = id,
                    TenantId = tenantId,
                    ItemId = itemId,
                    request.SpecValue,
                    request.DisplayOrder,
                    IsDefault = request.IsDefault ? 1 : 0
                },
                tx,
                cancellationToken: ct));

            if (request.IsDefault)
                await SyncItemsSpecColumnAsync(db, tx, tenantId, itemId, request.SpecValue, ct);

            return id;
        }, ct).ConfigureAwait(false);

        // [종전 줄 · 20261227 DF-E-044-⑵]
        // var specId = Guid.NewGuid().ToString();
        // var db = _unitOfWork.GetDbConnection();
        // await EnsureOpenAsync(db, ct).ConfigureAwait(false);
        //
        // // is_default=1 신규 시 기존 default 해제 (1:N 중 default 1개만)
        // if (request.IsDefault)
        // {
        //     await db.ExecuteAsync(new CommandDefinition(
        //         @"UPDATE item_specs SET is_default = 0
        //           WHERE tenant_id = @TenantId AND item_id = @ItemId AND is_default = 1",
        //         new { TenantId = tenantId, ItemId = itemId }, cancellationToken: ct));
        // }
        //
        // await db.ExecuteAsync(new CommandDefinition(
        //     @"INSERT INTO item_specs
        //         (spec_id, tenant_id, item_id, spec_value, display_order, is_default, is_active)
        //       VALUES
        //         (@SpecId, @TenantId, @ItemId, @SpecValue, @DisplayOrder, @IsDefault, 1)",
        //     new
        //     {
        //         SpecId = specId,
        //         TenantId = tenantId,
        //         ItemId = itemId,
        //         request.SpecValue,
        //         request.DisplayOrder,
        //         IsDefault = request.IsDefault ? 1 : 0
        //     },
        //     cancellationToken: ct));
        //
        // // 작지 #4 동기화 정책 (사장님 작업지시 2026-05-31)
        // // is_default=1로 신규 저장 시 items.spec도 동일값으로 sync
        // if (request.IsDefault)
        // {
        //     await SyncItemsSpecColumnAsync(db, tenantId, itemId, request.SpecValue, ct);
        // }

        _logger.LogInformation("ItemSpec created: tenant={Tenant} item={Item} spec={Spec}",
            tenantId, itemId, request.SpecValue);

        return new ItemSpecDto
        {
            SpecId = specId,
            ItemId = itemId,
            SpecValue = request.SpecValue,
            DisplayOrder = request.DisplayOrder,
            IsDefault = request.IsDefault,
            IsActive = true
        };
    }

    public async Task<ItemSpecDto> UpdateAsync(string tenantId, string itemId, string specId, UpdateItemSpecRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.SpecValue))
            throw new InvalidOperationException("규격값은 비어있을 수 없습니다.");

        // 20261227 (DF-E-044-⑵) — 넣기와 같은 한 묶음 · 같은 겹침 안내. 끄는 요청은 기본일 수 없다.
        var becomesDefault = request.IsDefault && request.IsActive;
        await InItemLockAsync(tenantId, itemId, async (db, tx) =>
        {
            var row = await FindSpecAsync(db, tx, tenantId, itemId, specId, ct)
                ?? throw new InvalidOperationException($"해당 규격을 찾을 수 없습니다. spec_id={specId}");

            var sameValueElsewhere = await db.ExecuteScalarAsync<int>(new CommandDefinition(
                @"SELECT COUNT(*) FROM item_specs
                  WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_value = @SpecValue AND spec_id <> @SpecId",
                new { TenantId = tenantId, ItemId = itemId, request.SpecValue, SpecId = specId }, tx, cancellationToken: ct));
            if (sameValueElsewhere > 0)
                throw new InvalidOperationException(DuplicateSpecMessage);

            var losesDefault = row.IsActive && row.IsDefault && !becomesDefault;
            if (losesDefault)
                await RequireNoOtherActiveSpecAsync(db, tx, tenantId, itemId, specId, ct);

            if (becomesDefault)
                await ReleaseOtherDefaultsAsync(db, tx, tenantId, itemId, specId, ct);

            await db.ExecuteAsync(new CommandDefinition(
                @"UPDATE item_specs
                  SET spec_value = @SpecValue,
                      display_order = @DisplayOrder,
                      is_default = @IsDefault,
                      is_active = @IsActive
                  WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id = @SpecId",
                new
                {
                    SpecId = specId,
                    TenantId = tenantId,
                    ItemId = itemId,
                    request.SpecValue,
                    request.DisplayOrder,
                    IsDefault = becomesDefault ? 1 : 0,
                    IsActive = request.IsActive ? 1 : 0
                },
                tx,
                cancellationToken: ct));

            if (becomesDefault)
                await SyncItemsSpecColumnAsync(db, tx, tenantId, itemId, request.SpecValue, ct);
            else if (losesDefault || (row.IsActive && !request.IsActive))
                await ClearItemsSpecColumnAsync(db, tx, tenantId, itemId, row.SpecValue, ct);

            return specId;
        }, ct).ConfigureAwait(false);

        // [종전 줄 · 20261227 DF-E-044-⑵]
        // var db = _unitOfWork.GetDbConnection();
        // await EnsureOpenAsync(db, ct).ConfigureAwait(false);
        //
        // if (request.IsDefault)
        // {
        //     await db.ExecuteAsync(new CommandDefinition(
        //         @"UPDATE item_specs SET is_default = 0
        //           WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id <> @SpecId AND is_default = 1",
        //         new { TenantId = tenantId, ItemId = itemId, SpecId = specId }, cancellationToken: ct));
        // }
        //
        // var rows = await db.ExecuteAsync(new CommandDefinition(
        //     @"UPDATE item_specs
        //       SET spec_value = @SpecValue,
        //           display_order = @DisplayOrder,
        //           is_default = @IsDefault,
        //           is_active = @IsActive
        //       WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id = @SpecId",
        //     new
        //     {
        //         SpecId = specId,
        //         TenantId = tenantId,
        //         ItemId = itemId,
        //         request.SpecValue,
        //         request.DisplayOrder,
        //         IsDefault = request.IsDefault ? 1 : 0,
        //         IsActive = request.IsActive ? 1 : 0
        //     },
        //     cancellationToken: ct));
        //
        // if (rows == 0)
        // {
        //     throw new InvalidOperationException($"해당 규격을 찾을 수 없습니다. spec_id={specId}");
        // }
        //
        // // 작지 #4 동기화 (사장님 작업지시 2026-05-31)
        // if (request.IsDefault && request.IsActive)
        // {
        //     await SyncItemsSpecColumnAsync(db, tenantId, itemId, request.SpecValue, ct);
        // }

        return new ItemSpecDto
        {
            SpecId = specId,
            ItemId = itemId,
            SpecValue = request.SpecValue,
            DisplayOrder = request.DisplayOrder,
            // IsDefault = request.IsDefault,   ← [종전] 끄면서 기본이라고 온 요청은 기본이 아니다
            IsDefault = becomesDefault,
            IsActive = request.IsActive
        };
    }

    public async Task DeactivateAsync(string tenantId, string itemId, string specId, CancellationToken ct = default)
    {
        // 20261227 (DF-E-044-⑵) — 다른 켜진 규격이 있는데 기본을 끄려 하면 막는다. 마지막 하나면 끄고 기본도 내린다.
        await InItemLockAsync(tenantId, itemId, async (db, tx) =>
        {
            var row = await FindSpecAsync(db, tx, tenantId, itemId, specId, ct);
            if (row is null)
            {
                // 종전에도 없는 규격을 끄면 바뀌는 줄 없이 성공으로 답했다 — 그대로 둔다.
                _logger.LogWarning("ItemSpec deactivate: 규격 없음 tenant={Tenant} item={Item} spec={Spec}", tenantId, itemId, specId);
                return specId;
            }

            if (row.IsActive && row.IsDefault)
                await RequireNoOtherActiveSpecAsync(db, tx, tenantId, itemId, specId, ct);

            await db.ExecuteAsync(new CommandDefinition(
                @"UPDATE item_specs SET is_active = 0, is_default = 0
                  WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id = @SpecId",
                new { TenantId = tenantId, ItemId = itemId, SpecId = specId }, tx, cancellationToken: ct));

            await ClearItemsSpecColumnAsync(db, tx, tenantId, itemId, row.SpecValue, ct);
            return specId;
        }, ct).ConfigureAwait(false);

        // [종전 줄 · 20261227 DF-E-044-⑵]
        // var db = _unitOfWork.GetDbConnection();
        // await EnsureOpenAsync(db, ct).ConfigureAwait(false);
        // await db.ExecuteAsync(new CommandDefinition(
        //     @"UPDATE item_specs SET is_active = 0
        //       WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id = @SpecId",
        //     new { TenantId = tenantId, ItemId = itemId, SpecId = specId }, cancellationToken: ct));

        _logger.LogInformation("ItemSpec deactivated: tenant={Tenant} item={Item} spec={Spec}",
            tenantId, itemId, specId);
    }

    // EF Core Lazy connection 봉합 (진범 #99, 사장님 결재 2026-05-31)
    // UnitOfWork.GetDbConnection()은 Closed 상태로 반환될 수 있음 → 명시 OPEN 보장
    private static async Task EnsureOpenAsync(IDbConnection db, CancellationToken ct)
    {
        if (db.State == ConnectionState.Open) return;
        if (db is DbConnection c)
        {
            await c.OpenAsync(ct).ConfigureAwait(false);
            return;
        }
        db.Open();
    }

    // 작지 #4 동기화 정책 (사장님 작업지시 2026-05-31)
    // item_specs(is_default=1) 변경 시 → items.spec 컬럼에 자동 sync
    // 기존 코드(items.spec 단일 컬럼 사용)와 신규 코드(item_specs 1:N) 호환 보장
    // 20261227 (DF-E-044-⑵) — 오류를 삼키지 않고 던진다. 삼키면 기본만 바뀌고 상품 값은 옛것으로 남는다.
    private static Task SyncItemsSpecColumnAsync(DbConnection db, DbTransaction tx, string tenantId, string itemId, string specValue, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition(
            @"UPDATE items SET spec = @Spec
              WHERE tenant_id = @TenantId AND item_id = @ItemId AND COALESCE(spec, '') <> @Spec",
            new { TenantId = tenantId, ItemId = itemId, Spec = specValue },
            tx,
            cancellationToken: ct));

    // [종전 줄 · 20261227 DF-E-044-⑵]
    // private async Task SyncItemsSpecColumnAsync(IDbConnection db, string tenantId, string itemId, string specValue, CancellationToken ct)
    // {
    //     try
    //     {
    //         await db.ExecuteAsync(new CommandDefinition(
    //             @"UPDATE items SET spec = @Spec
    //               WHERE tenant_id = @TenantId AND item_id = @ItemId AND COALESCE(spec, '') <> @Spec",
    //             new { TenantId = tenantId, ItemId = itemId, Spec = specValue },
    //             cancellationToken: ct));
    //     }
    //     catch (Exception ex)
    //     {
    //         // items 테이블 spec 컬럼 미존재 등 = silent OK (헌법 #15 정합 log만)
    //         _logger.LogWarning(ex, "items.spec sync failed: tenant={Tenant} item={Item}", tenantId, itemId);
    //     }
    // }

    /// <summary>끈 규격이 상품의 규격 칸에 남지 않게 비운다. 손으로 적은 다른 값은 그대로 둔다.</summary>
    private static Task ClearItemsSpecColumnAsync(DbConnection db, DbTransaction tx, string tenantId, string itemId, string specValue, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition(
            @"UPDATE items SET spec = NULL
              WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec = @Spec",
            new { TenantId = tenantId, ItemId = itemId, Spec = specValue },
            tx,
            cancellationToken: ct));

    private static Task ReleaseOtherDefaultsAsync(DbConnection db, DbTransaction tx, string tenantId, string itemId, string specId, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition(
            @"UPDATE item_specs SET is_default = 0
              WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id <> @SpecId AND is_default = 1",
            new { TenantId = tenantId, ItemId = itemId, SpecId = specId }, tx, cancellationToken: ct));

    private static Task<SpecRow?> FindSpecAsync(DbConnection db, DbTransaction tx, string tenantId, string itemId, string specId, CancellationToken ct) =>
        db.QueryFirstOrDefaultAsync<SpecRow>(new CommandDefinition(
            @"SELECT CAST(spec_id AS CHAR) AS SpecId, spec_value AS SpecValue, is_default AS IsDefault, is_active AS IsActive
              FROM item_specs
              WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id = @SpecId",
            new { TenantId = tenantId, ItemId = itemId, SpecId = specId }, tx, cancellationToken: ct));

    private static async Task RequireNoOtherActiveSpecAsync(DbConnection db, DbTransaction tx, string tenantId, string itemId, string specId, CancellationToken ct)
    {
        var others = await db.ExecuteScalarAsync<int>(new CommandDefinition(
            @"SELECT COUNT(*) FROM item_specs
              WHERE tenant_id = @TenantId AND item_id = @ItemId AND spec_id <> @SpecId AND is_active = 1",
            new { TenantId = tenantId, ItemId = itemId, SpecId = specId }, tx, cancellationToken: ct));
        if (others > 0)
            throw new InvalidOperationException(DefaultSpecRequiredMessage);
    }

    /// <summary>
    /// 한 트랜잭션. 첫 줄에서 상품 줄을 잠가, 같은 상품의 규격을 동시에 고쳐도 차례로 처리된다(상품 저장 · 삭제도 같은 줄을 잠근다).
    /// 실패하면 모두 되돌아간다.
    /// </summary>
    private async Task<string> InItemLockAsync(string tenantId, string itemId, Func<DbConnection, DbTransaction, Task<string>> work, CancellationToken ct)
    {
        await using var shared = await _unitOfWork.BeginTransactionAsync(ct).ConfigureAwait(false);
        var tx = shared.DbTransaction;
        var db = _unitOfWork.GetDbConnection();
        try
        {
            var locked = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
                @"SELECT item_id FROM items
                  WHERE tenant_id = @TenantId AND item_id = @ItemId AND (is_deleted = 0 OR is_deleted IS NULL)
                  FOR UPDATE",
                new { TenantId = tenantId, ItemId = itemId }, tx, cancellationToken: ct)).ConfigureAwait(false);
            if (locked is null)
                throw new InvalidOperationException(ItemNotFoundMessage);

            var result = await work(db, tx).ConfigureAwait(false);
            await shared.CommitAsync(ct).ConfigureAwait(false);
            return result;
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            _logger.LogWarning(ex, "ItemSpec duplicate: tenant={Tenant} item={Item}", tenantId, itemId);
            throw new InvalidOperationException(DuplicateSpecMessage, ex);
        }
    }

    private sealed class SpecRow
    {
        public string SpecId { get; set; } = string.Empty;
        public string SpecValue { get; set; } = string.Empty;
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; }
    }
}
