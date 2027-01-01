using System.Security.Cryptography;
using System.Text;

namespace HitPan.Contracts.Idempotency;

/// <summary>화면이 보낸 키로 전표나 재고 일의 번호를 짓는다(20270101). 같은 키는 늘 같은 번호라, 키 기록이 없어져도 장부가 두 번째를 알아본다.</summary>
/// <remarks>키를 그대로 번호로 쓰지 않는다. 화면은 확정할 때 전표 번호를 키로 보내는데, 저장의 키와 같으면 「내용이 다른 같은 키」로 거절된다.</remarks>
public static class KeyedId
{
    /// <param name="kind">일의 종류. 같은 키를 다른 일에 써도 번호가 겹치지 않는다.</param>
    public static string Of(string kind, string tenantId, string? key)
        => string.IsNullOrWhiteSpace(key) ? Guid.NewGuid().ToString()
         : new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}|{tenantId}|{key.Trim().ToLowerInvariant()}")).AsSpan(0, 16)).ToString();
}
