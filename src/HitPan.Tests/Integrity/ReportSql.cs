using System;
using System.Linq;
using System.Reflection;
using HitPan.Application.Services;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261230 결함 76 — 현황 식의 조건을 상수로 모아, 원본 글자에는 <c>{SalesConfirmed}</c> 만 남는다. 시험은 DB 로 나가는 완성된 식을 읽는다.
/// </summary>
internal static class ReportSql
{
    private static FieldInfo[] Consts => typeof(ReportService).GetFields(BindingFlags.NonPublic | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(string)).ToArray();

    public static string Of(string name) => (string)(Consts.FirstOrDefault(f => f.Name == name) ?? throw new InvalidOperationException($"{name} 상수가 있어야 한다")).GetRawConstantValue()!;

    public static string All() => string.Join("\n", Consts.Select(f => (string)f.GetRawConstantValue()!));
}
