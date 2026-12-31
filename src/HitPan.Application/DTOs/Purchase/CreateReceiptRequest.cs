using System.ComponentModel.DataAnnotations;

namespace HitPan.Application.DTOs.Purchase;

public class CreateReceiptRequest
{
    public string? PoId { get; set; }

    /// <summary>화면이 새 전표마다 지은 저장 번호(GUID, DC-786). 같은 저장이 두 번 와도 한 장만 남기는 데 쓰고 전표에는 적지 않는다. 비면 서버가 짓는다.</summary>
    public string? SaveKey { get; set; }

    [Required]
    public string PartnerId { get; set; } = string.Empty;

    public DateTime ReceiptDate { get; set; }
    public string? Memo { get; set; }

    [Required]
    [MinLength(1)]
    public List<CreateReceiptItemRequest> Items { get; set; } = new();
}

public class CreateReceiptItemRequest
{
    public string? PoItemId { get; set; }

    [Required]
    public string ItemId { get; set; } = string.Empty;

    [Required]
    public string WarehouseId { get; set; } = string.Empty;

    [Range(0.0001, double.MaxValue, ErrorMessage = "수량은 0보다 커야 합니다.")]
    public decimal Qty { get; set; }

    [Range(0.0001, double.MaxValue, ErrorMessage = "단가는 0보다 커야 합니다.")]
    public decimal UnitPrice { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "공급가액은 음수일 수 없습니다.")]
    public decimal SupplyAmount { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "부가세는 음수일 수 없습니다.")]
    public decimal VatAmount { get; set; }
}

// 20261229 결함 30 — 임시저장 매입명세서를 고쳐 저장할 때 화면이 보내는 것. 번호 · 만든 사람 · 발주 연결은 바꾸지 않는다.
public class UpdateReceiptRequest
{
    [Required]
    public string PartnerId { get; set; } = string.Empty;

    public DateTime ReceiptDate { get; set; }
    public string? Memo { get; set; }

    [Required]
    [MinLength(1)]
    public List<UpdateReceiptItemRequest> Items { get; set; } = new();
}

// 물려받은 PoItemId 는 읽지 않는다 — 발주 줄과의 이음은 서버가 옛 줄에서 되살린다(DocumentLineLink).
public class UpdateReceiptItemRequest : CreateReceiptItemRequest
{
    // 불러올 때 받은 줄 번호. 새로 더한 줄은 비어 있다.
    public string? ReceiptItemId { get; set; }
}
