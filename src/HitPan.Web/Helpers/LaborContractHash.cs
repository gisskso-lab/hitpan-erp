using System.Security.Cryptography;
using System.Text;
using HitPan.Web.Models;

namespace HitPan.Web.Helpers;

/// <summary>
/// 근로계약서 서명에 함께 적는 문서 지문. 20261230 결함 75 — 서명 화면에서 옮겨 왔고 셈은 그대로다.
/// </summary>
/// <remarks>옛 서명과 견주는 값이라 칸이나 차례를 바꾸면 안 된다. 회사 이름은 들어가지 않는다.</remarks>
public static class LaborContractHash
{
    public static string Of(LaborContractDetailModel c)
    {
        var text = $"{c.ContractId}|{c.EmployeeId}|{c.StartDate:yyyy-MM-dd}|" +
                   $"{c.EndDate:yyyy-MM-dd}|{c.Salary}|{c.SalaryType}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
