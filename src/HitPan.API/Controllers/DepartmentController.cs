using HitPan.Application.DTOs.Department;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>
/// 부서 마스터 CRUD API. 작(2026-08-13) 그룹웨어 단계4 토대.
/// </summary>
/// <remarks>
/// 🔴 종전엔 <c>GET api/employees/departments</c> 조회 하나뿐이라
/// <b>부서를 만들 방법이 없었다</b>. 등록·수정·삭제를 여기서 연다.
/// 권한은 직급(<see cref="PositionController"/>)과 같다 — 조직 편성은 관리자 일이다(헌법 #11).
/// </remarks>
[ApiController]
[Route("api/departments")]
// 20261225 DC-753 · DF-E-009-⑤ — 클래스 「대표만」 + 함수 「직원도」는 둘 다 지나야 해서 조회까지 막혔다. 클래스는 회사 직원, 쓰기는 함수마다 대표만
// ⬛ 이전 클래스 문: [Authorize(Policy = "TenantAdminOnly")]
[Authorize(Policy = "TenantOnly")]
public sealed class DepartmentController : ControllerBase
{
    private readonly IDepartmentService _service;

    public DepartmentController(IDepartmentService service)
    {
        _service = service;
    }

    // 🔴 봉합 (2026-08-14, 1.2.74 실사용 P0): 조회는 직원에게 연다.
    //    사장님: "부모계정으로 자식계정에게 권한설정으로 모든걸 풀었지만, 클라이언트 pc에서
    //    첫 접속시 권한설정으로 막혀, 아무것도 못함."
    //    클래스 레벨 TenantAdminOnly 가 조회까지 막고 있었는데, 부서 목록은
    //    **메신저 부서방과 결재선**의 선행조건이라 직원도 읽어야 한다.
    //    ⚠️ 만들기·고치기·지우기는 그대로 관리자 전용이다(클래스 정책 유지).
    [Authorize(Policy = "TenantOnly")]
    [HttpGet]
    public async Task<IActionResult> GetList(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var list = await _service.GetListAsync(tenantId, ct).ConfigureAwait(false);
        return Ok(list);
    }

    [HttpPost]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Create([FromBody] CreateDepartmentRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        try
        {
            var deptId = await _service.CreateAsync(tenantId, request, ct).ConfigureAwait(false);
            return Ok(new { deptId });
        }
        catch (InvalidOperationException ex)
        {
            // 🔴 "이미 있는 부서" · "상위 부서 없음" 같은 사유를 그대로 전한다.
            //    그냥 실패라고만 하면 고객이 같은 걸 다시 눌러 본다.
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateDepartmentRequest request,
        CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        try
        {
            var ok = await _service.UpdateAsync(tenantId, id, request, ct).ConfigureAwait(false);
            return ok
                ? Ok()
                : BadRequest(new { message = "부서를 찾을 수 없습니다." });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _service.DeleteAsync(tenantId, id, ct).ConfigureAwait(false);

        // 🔴 지운 것과 비활성으로 돌린 것을 가른다 — 화면이 사실대로 말해야 한다.
        //    "삭제했습니다" 라고 해놓고 목록에 그대로 남아 있으면 되는 척이다.
        return Ok(new
        {
            deleted = result.Deleted,
            deactivated = result.Deactivated,
            message = result.Message
        });
    }
}
