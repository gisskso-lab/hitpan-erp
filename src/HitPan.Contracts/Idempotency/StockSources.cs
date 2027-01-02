namespace HitPan.Contracts.Idempotency;

/// <summary>두 번 되면 안 되는 일의 종류. 앞의 넷은 재고를 바로 바꾸는 일이 원장(stock_ledger)에 적는 <c>source_type</c>, 뒤의 둘은 수금 · 지급 등록이다.</summary>
public static class StockSources
{
    public const string Assemble = "bom_production";
    public const string Disassemble = "bom_disassemble";
    public const string Transfer = "transfer";
    public const string Adjust = "adjustment";

    // 20270101 DF-E-228-⑷ — 장부가 원장이 아니라 collections · payments 다.
    public const string Collection = "collection";
    public const string Payment = "payment";
}
