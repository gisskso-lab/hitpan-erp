using Dapper;
using HitPan.Application.DTOs.Partner;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HitPan.Infrastructure.Persistence;

public class PartnerBalanceRepository : IPartnerBalanceRepository
{
    // 20261230 결함 55 — 종전 v_partner_balance 는 수주 · 발주 금액이라 화면마다 숫자가 달랐다. 공용 식으로 읽는다.
    private static readonly string BalanceSql = $"""
        SELECT p.partner_id AS PartnerId, p.partner_name AS PartnerName, p.tenant_id AS TenantId,
               COALESCE(r.billed, 0) AS TotalSales, COALESCE(r.settled, 0) AS TotalReceived, COALESCE(r.amount, 0) AS ReceivableBalance,
               COALESCE(y.billed, 0) AS TotalPurchase, COALESCE(y.settled, 0) AS TotalPaid, COALESCE(y.amount, 0) AS PayableBalance,
               NOW(6) AS CalculatedAt
          FROM partners p
          LEFT JOIN ({PartnerMoneyFormula.ReceivableByPartnerSql(PartnerMoneyFormula.OnePartner)}) r ON r.partner_id = p.partner_id
          LEFT JOIN ({PartnerMoneyFormula.PayableByPartnerSql(PartnerMoneyFormula.OnePartner)}) y ON y.partner_id = p.partner_id
         WHERE p.partner_id = @PartnerId AND p.tenant_id = @TenantId
        """;

    private readonly AppDbContext _dbContext;

    public PartnerBalanceRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<PartnerBalanceDto?> GetBalanceAsync(string tenantId, string partnerId, CancellationToken ct = default)
        => _dbContext.Database.GetDbConnection().QueryFirstOrDefaultAsync<PartnerBalanceDto>(new CommandDefinition(
            BalanceSql, new { TenantId = tenantId, PartnerId = partnerId },
            transaction: _dbContext.Database.CurrentTransaction?.GetDbTransaction(), cancellationToken: ct));
}
