using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>권한 확인 — 권한 저장이 안 된 까닭을 화면까지.</summary>
public sealed partial class ScreenWordsGateTests
{
    [Fact(DisplayName = "권한 저장 🔴 서버가 거절한 까닭이 화면까지 온다 — 세 화면 모두 그 글을 띄운다")]
    public async Task 권한_저장_까닭()
    {
        const string changed = "그 사이 계정이 바뀌었습니다. 화면을 다시 열어 주세요.";
        async Task<(bool, string?)> SaveAsync(int status, string body) =>
            await new PermissionService(Http(status, body), NullLogger<PermissionService>.Instance).SaveAsync(new SavePermissionsModel { UserId = "U" });

        Assert.Equal((false, changed), await SaveAsync(400, $"{{\"error\":\"{changed}\"}}"));
        Assert.Equal((true, null), await SaveAsync(200, "{\"message\":\"권한이 저장됐습니다.\"}"));
        Assert.Equal((false, ApiErrorText.ServerUnreachableText), await SaveAsync(0, ""));
        foreach (var page in new[] { Web("Pages", "Settings", "PermissionPage.razor.cs"), Web("Pages", "Settings", "EmployeePage.razor.cs"), Web("Pages", "UserPermissions.razor") })
        {
            Assert.Matches(@"var \(ok, message\) = await PermSvc\.SaveAsync\(", page);
            Assert.Matches(@"Snackbar\.Add\([^;]*message \?\? ""권한 저장 실패\.""", page);
        }
    }
}
