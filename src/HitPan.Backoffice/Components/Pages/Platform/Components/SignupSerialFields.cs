namespace HitPan.Backoffice.Components.Pages.Platform.Components;

/// <summary>
/// 20261225 DF-B-021-⑴ — 가입 신청 목록이 읽는 「시리얼」 칸. 화면 모델 <c>AdminSignups.SignupRow</c> 가 상속한다.
/// <para>시험이 서버 응답을 이 형으로 받아 본다 — 이름이 어긋나면 화면은 말없이 「미발급」이 된다.
/// Blazor 의존 0 순수 C# 이라 시험 프로젝트에 소스로 잇는다(<c>TenantInstallFields</c> 선례).</para>
/// </summary>
public class SignupSerialFields
{
    public bool SerialIssued { get; set; }
}
