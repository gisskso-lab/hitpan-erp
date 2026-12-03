# =====================================================================
#  R1 증거 운반 가지 — 푸시 직전 민감정보 3축 점검 (읽기 전용 · 2026-12-03)
#  근거 = 외부독립검증팀 운영지침 §2-1(공개 전 민감정보 점검) · CTO 전결판정 20261203작2 ① 조건 2 · 3 · 4
#  지시문 = docs/운영기록/20261203작2_R1실측PC_실행전상태_실측지시문.md §6
#
#  [사용법] 비관리자 PowerShell · 레포 루트에서
#     powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\readonly\20261203_r1_evidence_push_scan.ps1 -Dir <증거 폴더>
#   폴더 안 파일 전부(하위 포함)를 본다.
#
#  - 값은 출력하지 않는다 — 축별 건수 · 「파일:줄」 자리만 낸다. 걸린 줄은 그 PC 에서 눈으로 본다.
#  - 축 ① 자격증명 모양 · ② 토큰 · 키 모양 · ③ 이메일 · 전화 · IP · 사용자/컴퓨터 이름 · 테넌트 도메인
#  - IP 거짓 양성으로 인정하는 값 = 0.0.0.0 · 127.0.0.1 (그 밖은 모두 걸림)
#  - 커밋 작성자(git var GIT_AUTHOR_IDENT)의 이메일이 이 레포 공개 이력에 있거나 GitHub noreply 인지도 본다(값은 안 적음)
#  - 「0 건」 = 「검사한 패턴에서 탐지 안 됨」일 뿐 부재 증명이 아니다 — 검사한 패턴 이름은 끝에 적는다.
#  끝 코드: 0 = 전 축 0 건 · 3 = 하나라도 걸림(→ 푸시 중단 → PM 경유 대표 보고) · 4 = 입력 파일 없음
# =====================================================================
param([Parameter(Mandatory = $true)][string]$Dir)
$ErrorActionPreference = 'Continue'

$ax = [ordered]@{
    '① 자격증명' = @(
        @('password=/pwd= 류', '(?i)\b(password|passwd|pwd)\s*[=:]'),
        @('PASSWORD 낱말', '(?i)password'),
        @('--token', '--token'),
        @('JWT 머리 eyJ', 'eyJ[A-Za-z0-9_-]{5,}'),
        @('TUNNEL_TOKEN/TunnelToken', '(?i)tunnel_?token')
    )
    '② 토큰 · 키' = @(
        @('ghp_', 'ghp_[A-Za-z0-9]{10,}'),
        @('github_pat_', 'github_pat_[A-Za-z0-9_]{10,}'),
        @('sk-', '\bsk-[A-Za-z0-9_-]{10,}'),
        @('AKIA', '\bAKIA[0-9A-Z]{16}\b'),
        @('BEGIN PRIVATE', 'BEGIN [A-Z ]*PRIVATE'),
        @('api_key=', '(?i)api_key\s*='),
        @('secret=', '(?i)secret\s*=')
    )
    '③ 개인 · 고객' = @(
        @('이메일', '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}'),
        @('전화', '\b0(1[016789]|[2-6][0-9]?)-?\d{3,4}-?\d{4}\b'),
        @('IPv4', '\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b'),
        @('IPv6', '(?i)\b[0-9a-f]{1,4}(?::[0-9a-f]{1,4}){7}\b|(?i)\b[0-9a-f]{1,4}::[0-9a-f]{1,4}\b'),
        @('테넌트 도메인', '(?i)\b(?!landing\.|back\.)[a-z0-9-]+\.hitpan\.kr\b')
    )
}
$ids = @()
foreach ($x in @($env:USERNAME, $env:COMPUTERNAME, (Split-Path $env:USERPROFILE -Leaf))) {
    if ($x -and $x.Length -ge 2 -and $ids -notcontains $x) { $ids += $x }
}
$i = 0
foreach ($x in $ids) { $i++; $ax['③ 개인 · 고객'] += , @("이 PC 이름류 $i", ('(?i)' + [regex]::Escape($x))) }
$ipAllow = @('0.0.0.0', '127.0.0.1')

$files = @()
if (Test-Path -LiteralPath $Dir -PathType Container) { $files = @(Get-ChildItem -LiteralPath $Dir -File -Recurse | ForEach-Object { $_.FullName }) }
if ($files.Count -eq 0) { Write-Output "입력 파일 없음(폴더 없음 또는 빈 폴더)"; exit 4 }

$total = 0
$out = New-Object System.Collections.Generic.List[string]
foreach ($axis in $ax.Keys) {
    $n = 0; $where = New-Object System.Collections.Generic.List[string]
    foreach ($f in $files) {
        $lines = [System.IO.File]::ReadAllLines($f, [System.Text.Encoding]::UTF8)
        for ($k = 0; $k -lt $lines.Length; $k++) {
            foreach ($p in $ax[$axis]) {
                $ms = [regex]::Matches($lines[$k], $p[1])
                foreach ($m in $ms) {
                    if ($p[0] -eq 'IPv4' -and $ipAllow -contains $m.Value) { continue }
                    $n++; $where.Add(('{0}:{1}({2})' -f (Split-Path $f -Leaf), ($k + 1), $p[0]))
                }
            }
        }
    }
    $total += $n
    $out.Add(('{0} = {1} 건{2}' -f $axis, $n, $(if ($n) { ' · 자리 ' + (($where | Select-Object -Unique) -join ' ; ') } else { '' })))
}

# 커밋 작성자 — 이메일 값은 출력하지 않는다
$ident = (& git var GIT_AUTHOR_IDENT 2>$null)
$mail = if ($ident -match '<([^>]+)>') { $Matches[1] } else { '' }
$known = @(& git log --all --format='%ae' 2>$null | Select-Object -Unique)
$authorOk = $mail -and (($known -contains $mail) -or ($mail -match '@users\.noreply\.github\.com$'))
$out.Add(('커밋 작성자 이메일 = {0}' -f $(if (-not $mail) { '읽지 못함' } elseif ($authorOk) { '공개 이력에 있음(또는 noreply)' } else { '공개 이력에 없음' })))
if (-not $authorOk) { $total++ }

$out.Add(('검사한 패턴 = ' + (($ax.Keys | ForEach-Object { $a = $_; ($ax[$a] | ForEach-Object { $_[0] }) -join '/' }) -join ' · ') + ' · IP 거짓 양성 인정 = 0.0.0.0 · 127.0.0.1'))
$out.Add(('파일 {0} 개 · 걸림 합계 {1} · {2}' -f $files.Count, $total, $(if ($total) { '🔴 푸시 중단 → PM 경유 대표 보고' } else { '검사한 패턴에서 탐지 안 됨(부재 증명 아님)' })))
$out | ForEach-Object { Write-Output $_ }
if ($total -gt 0) { exit 3 }
exit 0
