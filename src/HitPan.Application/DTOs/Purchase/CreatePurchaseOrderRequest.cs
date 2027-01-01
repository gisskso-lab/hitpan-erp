using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace HitPan.Application.DTOs.Purchase;

public class CreatePurchaseOrderRequest
{
    /// <summary>화면이 헤더로 보낸 저장 키(20270101). 본문으로는 받지 않고 문이 채운다. 비면 번호를 새로 짓는다.</summary>
    [JsonIgnore]
    public string? SaveKey { get; set; }

    [Required]
    public string PartnerId { get; set; } = string.Empty;

    public string? EmployeeId { get; set; }
    public DateTime PoDate { get; set; }
    public DateTime? ExpectedDate { get; set; }
    public string? Memo { get; set; }

    [Required]
    [MinLength(1)]
    public List<CreatePurchaseOrderItemRequest> Items { get; set; } = new();
}

public class CreatePurchaseOrderItemRequest
{
    [Required]
    public string ItemId { get; set; } = string.Empty;

    [Range(0.0001, double.MaxValue, ErrorMessage = "수량은 0보다 커야 합니다.")]
    public decimal OrderedQty { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "단가는 음수일 수 없습니다.")]
    public decimal UnitPrice { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "공급가액은 음수일 수 없습니다.")]
    public decimal SupplyAmount { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "부가세는 음수일 수 없습니다.")]
    public decimal VatAmount { get; set; }

    public string? WarehouseId { get; set; }
}

// 20261229 결함 30 — 임시저장 발주서를 고쳐 저장할 때 화면이 보내는 것. 번호 · 만든 사람 · 담당자는 바꾸지 않는다.
public class UpdatePurchaseOrderRequest
{
    [Required]
    public string PartnerId { get; set; } = string.Empty;

    public DateTime PoDate { get; set; }
    public DateTime? ExpectedDate { get; set; }
    public string? Memo { get; set; }

    [Required]
    [MinLength(1)]
    public List<UpdatePurchaseOrderItemRequest> Items { get; set; } = new();
}

public class UpdatePurchaseOrderItemRequest : CreatePurchaseOrderItemRequest
{
    // 불러올 때 받은 줄 번호. 새로 더한 줄은 비어 있다.
    public string? PoItemId { get; set; }
}
