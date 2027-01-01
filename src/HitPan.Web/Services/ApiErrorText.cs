namespace HitPan.Web.Services;

/// <summary>
/// 서버 실패 응답에서 <b>사람이 읽을 문장</b>만 꺼낸다.
/// </summary>
/// <remarks>
/// 🔴 20260827작8 W3 — 1.3.28 실측 반려의 원인이 여기다.
///
/// <para>
/// 서버 가드는 <c>"매입명세서를 삭제할 수 없습니다. 확정된 반품전표(매반-…)가 연결돼 있습니다"</c>
/// 처럼 <b>전표번호가 실린 문장</b>을 정확히 만들어 보낸다. 그런데 화면이 그 본문을
/// 읽지 않고 <c>"삭제에 실패했습니다"</c> 로 덮어써서 사장님께 도달하지 못했다.
/// 사장님이 요구한 <i>"틀린 데이터를 빠르게 발견"</i> 은 <b>번호가 보여야</b> 성립한다.
/// </para>
///
/// <para>
/// 원래 <c>PurchaseReturnList</c> 안에 private 으로 있던 것을 끌어올렸다.
/// 한 화면에만 있으니 <b>나머지 화면이 각자 다르게</b> 처리했고, 그게 이번 사고다.
/// </para>
/// </remarks>
public static class ApiErrorText
{
    /// <summary>
    /// 20261225 (DF-E-200-⑵) — 서버가 본문 없이 403 만 줄 때 쓰는 글. 권한 알림(HitPanApiAuthHandler)과 같은 글이다.
    /// </summary>
    public const string ForbiddenText = "이 기능에 접근할 권한이 없습니다. 관리자에게 문의하세요.";

    /// <summary>
    /// 20261225 (DF-E-200-⑵) — <b>고쳐 저장</b>이 끊겼을 때 쓰는 글(견적 · 수주 · 거래명세서 같은 글).
    /// 같은 전표를 덮으므로 다시 눌러도 한 장이다. 새로 저장은 <see cref="NewSaveUnknownText"/>.
    /// </summary>
    public const string SaveConnectionText = "저장하지 못했습니다. 인터넷 연결을 확인한 뒤 다시 시도해 주세요.";

    /// <summary>
    /// 20261225 (DF-E-200-⑵) — <b>새로 저장</b>이 끊겼을 때 쓰는 글. 「못 보냈다」와 「저장은 됐는데 답을 못 받았다」를
    /// 화면이 가릴 수 없어 저장이 안 됐다고 단정하지 않는다. 단정하면 다시 눌러 전표가 두 장이 된다.
    /// </summary>
    public const string NewSaveUnknownText = "저장되었는지 확인하지 못했습니다. 목록을 먼저 본 뒤 없을 때만 다시 저장해 주세요.";

    /// <summary>고친 뒤 저장하지 않고 전환을 눌렀을 때. 그대로 넘기면 저장돼 있던 옛 수량과 금액으로 전표가 생긴다.</summary>
    public const string UnsavedBeforeConvertText = "저장하지 않은 내용이 있습니다. 먼저 [저장]을 누른 뒤 다시 눌러 주세요. 고친 것을 버리려면 목록에서 다시 여세요.";

    /// <summary>
    /// 20261230 — <b>매입전환</b>이 끊겼을 때 쓰는 글. 이미 만들어졌을 수 있으므로 목록부터 보게 한다.
    /// </summary>
    public const string ConvertUnknownText = "매입명세서가 만들어졌는지 확인하지 못했습니다. 매입명세서 목록을 먼저 본 뒤 없을 때만 다시 눌러 주세요.";

    /// <summary>20261230 결함 36 — <b>확정</b>이 끊겼을 때 쓰는 글. 이미 확정됐을 수 있으므로 상태부터 보게 한다.</summary>
    public const string ConfirmUnknownText = "확정되었는지 확인하지 못했습니다. 전표를 다시 열어 확정 전일 때만 다시 눌러 주세요.";

    /// <summary>20261230 — <b>삭제</b>가 끊겼을 때 쓰는 글.</summary>
    public const string DeleteUnknownText = "삭제되었는지 확인하지 못했습니다. 목록에 남아 있는지 본 뒤 남아 있을 때만 다시 시도해 주세요.";

    /// <summary>20261230 — <b>판매전환</b>(수주 → 거래명세서)이 끊겼을 때 쓰는 글.</summary>
    public const string ConvertDeliveryUnknownText = "거래명세서가 만들어졌는지 확인하지 못했습니다. 거래명세서 목록을 먼저 본 뒤 없을 때만 다시 눌러 주세요.";

    /// <summary>20261230 — <b>반품전환</b>(매입명세서 → 매입반품)이 끊겼을 때 쓰는 글.</summary>
    public const string ConvertReturnUnknownText = "반품이 만들어졌는지 확인하지 못했습니다. 반품 목록을 먼저 본 뒤 없을 때만 다시 눌러 주세요.";

    /// <summary>20261230 — 확정한 전표의 <b>취소</b>가 끊겼을 때 쓰는 글.</summary>
    public const string CancelUnknownText = "취소되었는지 확인하지 못했습니다. 전표를 다시 열어 아직 확정 상태일 때만 다시 눌러 주세요.";

    /// <summary>20261231 — <b>재고 이송</b>이 끊겼을 때 쓰는 글. 두 번 옮기지 않도록 이력부터 보게 한다.</summary>
    public const string TransferUnknownText = "재고가 옮겨졌는지 확인하지 못했습니다. 이송 이력을 먼저 본 뒤 없을 때만 다시 눌러 주세요.";

    /// <summary>20270101 — <b>재고 실사</b>가 끊겼을 때 쓰는 글.</summary>
    public const string AdjustUnknownText = "재고가 조정되었는지 확인하지 못했습니다. 조정 이력을 먼저 본 뒤 없을 때만 다시 눌러 주세요.";

    /// <summary>20270101 — <b>BOM 생산</b>이 끊겼을 때 쓰는 글.</summary>
    public const string ProduceUnknownText = "생산되었는지 확인하지 못했습니다. 재고를 먼저 본 뒤 그대로일 때만 다시 눌러 주세요.";

    /// <summary>20270101 — <b>BOM 해체</b>가 끊겼을 때 쓰는 글.</summary>
    public const string DisassembleUnknownText = "해체되었는지 확인하지 못했습니다. 재고를 먼저 본 뒤 그대로일 때만 다시 눌러 주세요.";

    /// <summary>20270101 — 답이 끊긴 뒤 다시 눌렀는데 앞의 것이 이미 돼 있을 때 쓰는 글.</summary>
    public const string AlreadyDoneText = "앞서 누른 것이 이미 반영돼 있어 다시 하지 않았습니다. 한 번 더 하려면 다시 눌러 주세요.";

    /// <summary>자동 발주 · 매입까지 된 뒤 생산이 안 된 알림 한 줄.</summary>
    public static string ProduceAfterBuyNotice(string? error) => error == ProduceUnknownText
        ? $"자재는 들어왔습니다. {error}"
        : $"자재 입고는 완료됐으나 BOM 생산 단계에서 실패: {error}\n발주·매입 발자국은 남아있으니 BOM 생산을 다시 시도해주세요.";

    /// <summary>20261231 — <b>자동발주</b>(알림의 발주 포함)가 끊겼을 때 쓰는 글.</summary>
    public const string AutoOrderUnknownText = "발주서가 만들어졌는지 확인하지 못했습니다. 발주서 목록을 먼저 본 뒤 없을 때만 다시 눌러 주세요.";

    /// <summary>20261231 — <b>메일 · 팩스 보내기</b>가 끊겼을 때 쓰는 글. 두 번 보내지 않도록 받는 분께 먼저 확인하게 한다.</summary>
    public const string SendUnknownText = "보냈는지 확인하지 못했습니다. 받는 분께 먼저 확인하고, 못 받으셨을 때만 다시 보내 주세요.";

    /// <summary>서버 PC 가 꺼졌거나 중간에서 끊겨, 서버가 아닌 곳이 답했을 때 쓰는 글.</summary>
    public const string ServerUnreachableText = "서버에 연결하지 못했습니다. 잠시 뒤 다시 시도해 주세요.";

    /// <summary>서버 기본 검사에 걸렸는데 어느 칸인지 모를 때 쓰는 글.</summary>
    public const string CheckInputText = "빠진 칸이 없는지 확인해 주세요.";

    /// <summary>약관에 동의하지 않아 서버가 거절했을 때 쓰는 글. 약관 화면으로 보내는 일은 여기서 하지 않는다.</summary>
    public const string TermsRequiredText = "약관 동의가 필요합니다. 약관에 동의한 뒤 다시 시도해 주세요.";

    /// <summary>서버가 문장 없이 영문 이름표만 주는 거절 → 화면 글.</summary>
    private static readonly Dictionary<string, string> CodeTexts = new(StringComparer.Ordinal)
    {
        ["forbidden_terms_consent"] = TermsRequiredText
    };

    /// <summary>서버 기본 검사가 알려 주는 칸 이름(영문) → 화면에서 부르는 이름.</summary>
    private static readonly Dictionary<string, string> FieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PartnerId"] = "거래처",
        ["EmployeeId"] = "담당자",
        ["QuoteDate"] = "일자",
        ["OrderDate"] = "일자",
        ["DeliveryDate"] = "일자",
        ["ValidUntil"] = "유효기간",
        ["Items"] = "품목",
        ["ItemId"] = "품목",
        ["ItemName"] = "품목",
        ["Qty"] = "수량",
        ["OrderedQty"] = "수량",
        ["UnitPrice"] = "단가",
        ["DiscountRate"] = "할인율",
        ["Amount"] = "공급가액",
        ["SupplyAmount"] = "공급가액",
        ["VatAmount"] = "부가세",
        ["WarehouseId"] = "창고",
        ["Memo"] = "비고"
    };

    /// <summary>
    /// 서버 기본 검사 응답의 <c>errors</c>(칸 → 글 목록)를 한글 한 줄로. 서버가 한글로 적은 글은 그대로 쓰고,
    /// 영어 글이면 칸 이름만 옮긴다. 아는 칸이 하나도 없으면 <see cref="CheckInputText"/>.
    /// </summary>
    private static string ValidationText(System.Text.Json.JsonElement errors)
    {
        const int Shown = 3;   // 품목이 수십 줄이면 알림이 화면을 덮는다
        var sentences = new List<string>();
        var fields = new List<string>();

        foreach (var entry in errors.EnumerateObject())
        {
            // 「Items[2].Qty」 · 「$.items[2].qty」 → 3번째 줄 · Qty
            var row = System.Text.RegularExpressions.Regex.Match(entry.Name, @"\[(\d{1,6})\]");
            var line = row.Success ? $"{int.Parse(row.Groups[1].Value) + 1}번째 줄 " : "";
            var name = entry.Name[(entry.Name.LastIndexOf('.') + 1)..];
            var bracket = name.IndexOf('[');
            if (bracket >= 0) name = name[..bracket];

            var korean = entry.Value.ValueKind == System.Text.Json.JsonValueKind.Array
                ? entry.Value.EnumerateArray()
                    .Where(m => m.ValueKind == System.Text.Json.JsonValueKind.String)
                    .Select(m => m.GetString()!.Trim())
                    .FirstOrDefault(HasHangul)
                : null;

            if (korean is not null) sentences.Add(line + korean);
            else if (FieldNames.TryGetValue(name, out var label)) fields.Add(line + label);
        }

        sentences = sentences.Distinct().ToList();
        fields = fields.Distinct().ToList();
        if (sentences.Count == 0 && fields.Count == 0) return CheckInputText;

        var parts = new List<string>();
        if (fields.Count > 0)
            parts.Add(string.Join(" · ", fields.Take(Shown)) + (fields.Count > Shown ? " 칸 등을" : " 칸을") + " 확인해 주세요.");
        parts.AddRange(sentences.Take(Shown));
        return string.Join(" ", parts);
    }

    private static bool HasHangul(string text) => text.Any(c => c is >= '가' and <= '힣');

    /// <summary>본문에 보여 줄 한글이 없을 때 상태 숫자로 고르는 글.</summary>
    private static string NoReadableText(int? statusCode) => statusCode switch
    {
        null => "요청을 처리하지 못했습니다.",
        403 => ForbiddenText,   // 20261230 결함 97 — 권한 거절인데 읽을 까닭이 없으면 늘 쓰던 글(빈 객체 · 영문 이름표 포함)
        502 or 503 or 504 or (>= 520 and <= 530) => ServerUnreachableText,
        _ => $"요청을 처리하지 못했습니다. ({statusCode})"
    };

    /// <summary>
    /// 중간(터널)이 대신 답했지만 요청은 서버에 닿았을 수 있는 상태인가. 502 · 520 은 답을 받기 전에 끊긴 것,
    /// 504 · 524 는 답이 늦은 것이라 서버가 일을 끝냈을 수 있다. 521 · 522 · 523 · 530 은 서버에 못 닿은 것이라 뺀다.
    /// </summary>
    public static bool MayHaveReachedServer(int statusCode) => statusCode is 502 or 504 or 520 or 524;

    /// <summary>
    /// <b>새로 저장</b>의 실패 본문 → 표시 문장. 서버가 저장을 끝냈을 수 있으면(<see cref="MayHaveReachedServer"/>)
    /// <see cref="NewSaveUnknownText"/>, 나머지는 <see cref="Extract"/> 와 같다.
    /// </summary>
    public static string ExtractNewSave(string? body, int statusCode) =>
        ExtractOr(NewSaveUnknownText, body, statusCode);

    /// <summary>
    /// 20261231 — <b>돈 기록 새로 등록</b>(현금출납장 · 경비 · 어음 · 카드 · 은행)의 실패 본문 → 표시 문장. <see cref="ExtractNewSave"/> 와 같고,
    /// 읽을 까닭이 없는 503 도 「모름」으로 본다. 두 건이 되면 돈이 두 번 적히므로 다시 누르라고 하지 않는다.
    /// </summary>
    public static string ExtractNewMoney(string? body, int statusCode)
    {
        if (statusCode != 503) return ExtractNewSave(body, statusCode);
        var said = Extract(body, statusCode);
        return said == ServerUnreachableText || string.IsNullOrWhiteSpace(body) ? NewSaveUnknownText : said;
    }

    /// <summary>실패 본문 → 표시 문장. 서버가 일을 끝냈을 수 있으면(<see cref="MayHaveReachedServer"/>) 안 됐다고 하지 않고 <paramref name="unknown"/> 을 준다.</summary>
    public static string ExtractOr(string unknown, string? body, int statusCode) =>
        MayHaveReachedServer(statusCode) ? unknown : Extract(body, statusCode);

    /// <summary>안 된 알림 한 줄. 됐는지 모르는 글이면 앞에 「못 했습니다」를 붙이지 않는다.</summary>
    public static string Notice(string failedTitle, string? error) =>
        error is NewSaveUnknownText or ConvertUnknownText or ConvertDeliveryUnknownText or ConvertReturnUnknownText
            or ConfirmUnknownText or CancelUnknownText or DeleteUnknownText
            or TransferUnknownText or AdjustUnknownText or ProduceUnknownText or DisassembleUnknownText
            or AutoOrderUnknownText or SendUnknownText
            ? error
            : $"{failedTitle} {error ?? "알 수 없는 오류"}";

    /// <summary>여러 건의 까닭을 앞의 몇 건만 잇고 나머지는 「외 N건」으로 줄인다.</summary>
    public static string Few(IReadOnlyCollection<string> reasons, int shown = 3) =>
        string.Join(" / ", reasons.Take(shown)) + (reasons.Count > shown ? $" 외 {reasons.Count - shown}건" : "");

    /// <summary>같은 저장이 이미 끝나 있을 때 서버가 주는 글(AutoSourceDoc). 답이 끊긴 뒤 다시 누르면 온다.</summary>
    public const string AlreadySavedText = "이미 저장한 전표입니다. 목록에서 확인해 주세요.";

    /// <summary>저장이 안 된 알림 한 줄. 이미 저장된 것이면 「저장되지 않았습니다」를 붙이지 않는다 — 또 쓰면 두 장이 된다.</summary>
    public static string NotSavedNotice(string failedTitle, string reason) =>
        reason == AlreadySavedText ? reason : $"{failedTitle} — {reason} 저장되지 않았습니다.";

    /// <summary>새로 저장이 안 된 알림 한 줄. 됐는지 모를 때는 앞에 「저장 실패」를 붙이지 않는다.</summary>
    public static string NewSaveNotice(string failedTitle, string? error) =>
        error == NewSaveUnknownText ? error : $"{failedTitle}: {error ?? "알 수 없는 오류"}";

    /// <summary>
    /// 실패 본문 → 표시 문장. 서버는 <c>{"message":"…"}</c> 또는 <c>{"error":"…"}</c> 로 준다.
    /// </summary>
    /// <param name="body">응답 본문</param>
    /// <param name="statusCode">HTTP 상태(본문이 비었을 때 대체 표시용)</param>
    public static string Extract(string? body, int? statusCode = null)
    {
        // 권한 거절은 서버가 본문 없이 403 만 준다 — 「서버 오류 (403)」으로 읽히지 않게(DF-E-200-⑵).
        if (string.IsNullOrWhiteSpace(body) && statusCode == 403)
            return ForbiddenText;

        if (string.IsNullOrWhiteSpace(body))
            return statusCode is null ? "알 수 없는 오류" : $"서버 오류 ({statusCode})";

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                foreach (var key in new[] { "message", "error", "title", "detail" })
                {
                    // 서버 기본 검사 응답의 title 은 늘 같은 영어 한 줄이다 → 그 앞에서 칸별 까닭을 읽는다(DF-E-200-⑵).
                    if (key == "title"
                        && doc.RootElement.TryGetProperty("errors", out var errors)
                        && errors.ValueKind == System.Text.Json.JsonValueKind.Object)
                        return ValidationText(errors);

                    if (doc.RootElement.TryGetProperty(key, out var v)
                        && v.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        var s = v.GetString();
                        if (string.IsNullOrWhiteSpace(s)) continue;
                        if (CodeTexts.TryGetValue(s.Trim(), out var known)) return known;
                        // 한글이 없는 글(영문 이름표 · 영어 글)은 화면에 보이지 않고 다음 칸을 본다(DF-E-200-⑵).
                        if (HasHangul(s)) return s.Trim();
                    }
                }
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // JSON 이 아니면 아래에서 원문을 본다 — 한글로 적힌 글이면 그대로 쓴다.
        }

        // 🔴 파싱 실패 본문이 JSON 모양이면 그대로 뿌리지 않는다.
        //    고객 화면에 개발 흔적이 보이면 안 된다(헌법 #23 계열).
        var raw = body.Trim();
        // 20261225 (DF-E-200-⑵) — 중간에서 답한 화면글(HTML)과 한글이 없는 글도 뿌리지 않는다.
        if (raw.StartsWith('{') || raw.StartsWith('[') || raw.StartsWith('<'))
            return NoReadableText(statusCode);
        if (!HasHangul(raw))
            return NoReadableText(statusCode);

        return raw.Length > 200 ? raw[..200] : raw;
    }
}
