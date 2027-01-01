namespace HitPan.Web.Services;

/// <summary>재고 이송 한 건을 보내고, 안 됐으면 화면에 보일 글을 돌려준다(20261231 결함 89). 화면마다 하나를 만들어 계속 쓴다.</summary>
public sealed class StockTransferApi(HttpClient http, ILogger logger)
{
    private readonly OneTimePost _post = new(http, logger);

    /// <returns>됐으면 null, 아니면 화면에 보일 글. 앞서 누른 것이 이미 옮겨져 있으면 <see cref="ApiErrorText.AlreadyDoneText"/>.</returns>
    public async Task<string?> SendAsync(object payload, CancellationToken ct = default) =>
        (await _post.SendAsync("api/stock/transfer", payload, ApiErrorText.TransferUnknownText, ct)).Text;
}
