namespace HitPan.Contracts.Idempotency;

/// <summary>재고를 바로 바꾸는 네 가지 일이 원장(stock_ledger)에 적는 <c>source_type</c>.</summary>
public static class StockSources
{
    public const string Assemble = "bom_production";
    public const string Disassemble = "bom_disassemble";
    public const string Transfer = "transfer";
    public const string Adjust = "adjustment";
}
