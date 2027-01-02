using System.Reflection;
using System.Text.Json;
using HitPan.API.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>두 처리가 맞물려 데이터베이스가 한쪽을 되돌렸을 때(교착 1213), 따로 받지 않는 화면에도 쉬운 글이 나가는가. DB 를 쓰지 않는다.</summary>
public sealed class DeadlockMiddlewareGateTests
{
    private const string Busy = "다른 사람이 같은 자료를 처리하는 중입니다. 잠시 뒤 다시 눌러 주세요.";

    [Theory(DisplayName = "맞물려 되돌아간 처리 🔴 오류번호 대신 「잠시 뒤 다시 눌러 주세요」(409)")]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Deadlock_Returns409(int wraps)
    {
        Exception ex = Db(MySqlErrorCode.LockDeadlock);
        for (var i = 0; i < wraps; i++) ex = new InvalidOperationException("transient", ex);
        Assert.Equal((409, Busy), await RunAsync(ex));
    }

    [Fact(DisplayName = "맞물림이 아닌 오류는 전과 같다")]
    public async Task OtherErrors_Unchanged()
    {
        var (status, text) = await RunAsync(Db(MySqlErrorCode.LockWaitTimeout));
        Assert.Equal(500, status);
        Assert.Contains("오류번호", text);
        Assert.Equal((400, "까닭"), await RunAsync(new InvalidOperationException("까닭")));
        Assert.Equal(409, (await RunAsync(Db(MySqlErrorCode.RowIsReferenced2))).Status);
    }

    private static async Task<(int Status, string Text)> RunAsync(Exception ex)
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        await new GlobalExceptionMiddleware(_ => Task.FromException(ex), NullLogger<GlobalExceptionMiddleware>.Instance).InvokeAsync(http);
        http.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(http.Response.Body);
        return (http.Response.StatusCode, body.RootElement.GetProperty("error").GetString()!);
    }

    private static MySqlException Db(MySqlErrorCode code)
        => (MySqlException)typeof(MySqlException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(MySqlErrorCode), typeof(string)], null)!.Invoke([code, "db"]);
}
