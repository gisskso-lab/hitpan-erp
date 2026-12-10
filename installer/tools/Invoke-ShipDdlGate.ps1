<#
  출하 DDL 게이트 입구 (2026-11-30 신설 · 12월 6일 묶음 갈래 ① · 칸 W-X-17 의 입구)

  왜 있나 (지시서 §3 ① 2 · 설계문서 §2 · §5):
    게이트 글은 `build-installer-universal.ps1` 안에만 돌았다. 실출하 두 경로(CI 워크플로)는 그 문을 **안 지났다**.
    워크플로 `run:` 안에 게이트 로직을 베끼면 글이 두 벌이 된다(금지 6) ⇒ **부르는 입구**를 하나 둔다.

  무엇을 하나:
    ① `Get-ShipDdlGateBlock` 으로 게이트 1 ~ 4 블록을 글자 그대로 떼어 온다(게이트 글 손 0).
    ② `-DdlPath` 가 가리키는 DDL 을 `$sql` 로 세우고 그 블록을 돌린다.
    ③ 통과면 끝 코드 0 · 게이트가 던지면 끝 코드 1(fail-closed).
    ④ `$env:GITHUB_STEP_SUMMARY` 가 **있을 때만** 「표이름집합 … / sha256:…」 한 줄을 그 파일에 덧붙인다(W-X-27 의 남기는 자리).
       🔴 env 가 없으면 조용히 넘긴다 — 이 레포에서 「조용히 넘김」이 정상인 **유일한 자리**다(설계 §5 ⒝ 5).
       🔴 표 이름 **목록 자체는 안 찍는다**([3-V] §8-4) — 해시 한 줄뿐이다.

  쓰는 법:
    powershell -NoProfile -ExecutionPolicy Bypass -File installer/tools/Invoke-ShipDdlGate.ps1 -DdlPath installer/hitpan_db_clean.sql
    pwsh -File installer/tools/Invoke-ShipDdlGate.ps1 -DdlPath installer/payload/hitpan_db.sql   # CI · 🔴 구운 payload 를 재는 것이 맞다

  쓰는 파일: 0 (GITHUB_STEP_SUMMARY 가 있을 때 그 파일에 한 줄만 덧붙인다)
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$DdlPath
)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'Get-ShipDdlGateBlock.ps1')

# 🔴 fail-closed — 재야 할 파일이 없으면 「통과」가 아니라 **차단**이다(못 읽으면 허용 아님).
if (-not (Test-Path $DdlPath)) {
    Write-Host ("  ❌ 출하 DDL 게이트: 잴 DDL 이 없다({0}) — 통과로 세지 않는다. 차단." -f $DdlPath) -ForegroundColor Red
    exit 1
}

$info = Get-ShipDdlGateBlock
Write-Host ("  · 게이트 블록 = build-installer-universal.ps1 {0} ~ {1} 행 · 잴 DDL = {2}" -f $info.FromLine, ($info.ToLine - 1), $DdlPath) -ForegroundColor Cyan

$sql      = Get-Content $DdlPath -Raw -Encoding UTF8   # 게이트 블록이 읽는 이름
$captured = ''
try {
    # 🔴 조-2(CTO 전결 조건) — 출력 포획은 **변수 대입** 꼴로만. 그냥 흘리면 이 스크립트의 반환이 배열이 된다.
    $captured = (Invoke-Expression $info.Block 6>&1 | Out-String)
}
catch {
    $msg = ($_.Exception.Message -replace '\s+', ' ')
    if ($captured -ne '') { Write-Host $captured }
    Write-Host ("  ❌ 출하 DDL 게이트 차단 — {0}" -f $msg) -ForegroundColor Red
    exit 1
}

Write-Host $captured

# ── W-X-27 의 남기는 자리 — CI 잡 요약에 해시 한 줄 ──
#   🔴 파일 쓰기를 **블록 안이 아니라 이 입구에** 둔 까닭: 블록은 변이 묶음에서도 돌고, 묶음은 **쓰는 파일 0** 이어야 한다(설계 §5 ⒝ 1).
if ($env:GITHUB_STEP_SUMMARY) {
    $hashLine = @($captured -split "`r?`n" | Where-Object { $_ -match '표이름집합' } | Select-Object -First 1)
    if ($hashLine.Count -gt 0 -and $hashLine[0]) {
        try {
            Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value ($hashLine[0].Trim()) -Encoding UTF8
        }
        catch {
            # 🔴 빈 catch 금지(#15) — 요약 한 줄은 **기록용**이므로 게이트 판정을 뒤집지 않는다. 다만 조용히 넘기지 않고 적는다.
            Write-Warning ("게이트 요약 한 줄을 GITHUB_STEP_SUMMARY 에 못 적었다: {0}" -f ($_.Exception.Message -replace '\s+', ' '))
        }
    }
    else {
        Write-Warning '게이트 출력에서 「표이름집합」 줄을 못 찾았다 — 합격 문구가 바뀌었는지 확인하라(묶음이 같은 표지를 센다).'
    }
}

exit 0
