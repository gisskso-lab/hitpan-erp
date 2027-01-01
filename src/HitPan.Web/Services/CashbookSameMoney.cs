using System.Text.Json;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>현금출납장 등록에서 서버가 돌려준 「이미 적힌 돈」 후보를 읽는다(20261229 결함 48).</summary>
public static class CashbookSameMoney
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>거절 응답에서 후보를 꺼낸다. 다른 까닭의 거절이면 빈 목록.</summary>
    public static List<CashbookSameMoneyModel> Read(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return new();
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("candidates", out var list) && list.ValueKind == JsonValueKind.Array
                    ? list.Deserialize<List<CashbookSameMoneyModel>>(Options) ?? new()
                    : new();
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"[CashbookSameMoney.Read] {ex.Message}");   // 서버가 아닌 곳이 답한 글(HTML 등)
            return new();
        }
    }

    /// <summary>거절 응답에서 갚은 직원 경비 · 카드 대금 물음을 꺼낸다(20261231). 다른 까닭의 거절이면 묻는 것이 없다.</summary>
    public static CashbookQuestionModel ReadQuestion(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || body.TrimStart()[0] != '{') return new();
        try { return JsonSerializer.Deserialize<CashbookQuestionModel>(body, Options) ?? new(); }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"[CashbookSameMoney.ReadQuestion] {ex.Message}");
            return new();
        }
    }
}
