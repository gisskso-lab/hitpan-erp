# =====================================================================
#  R1 증거 운반 가지 — 푸시 직전 민감정보 3축 점검 (읽기 전용 · 2026-12-03 · 개정 2026-12-04)
#  근거 = 외부독립검증팀 운영지침 §2-1(공개 전 민감정보 점검) · CTO 전결판정 20261203작2 ① 조건 2 · 3 · 4
#  지시문 = docs/운영기록/20261203작2_R1실측PC_실행전상태_실측지시문.md §6
#  개정 2026-12-04 = 검증팀 재검토 1 R-P1-1(커밋 머리) · R-P1-2(빈칸 낀 전화 · 끝 :: IPv6) · R-P1-4(파일 수 막는 줄) · R-P2-3(자리표 거짓 양성)
#  개정 2 2026-12-04 = 검증팀 재검토 2 R2-P1-1(작업 트리가 아니라 커밋 blob 을 읽음 · 증거 폴더 작업 트리 ≠ 커밋이면 5) · R2-P2-1(한글 이름 조사 · +82 전화 · 8.3 짧은 경로 · 앞 :: IPv6)
#
#  [사용법] 비관리자 PowerShell · 레포 루트 · 운반 가지에 증거 커밋을 한 뒤 · 푸시 전에
#     powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\readonly\20261203_r1_evidence_push_scan.ps1 -Dir <증거 폴더>
#
#  본다:
#   ⑴ 3축 — ① 자격증명 모양 · ② 토큰 · 키 모양 · ③ 이메일 · 전화 · IP · 사용자/컴퓨터 이름 · 8.3 짧은 경로 · 테넌트 도메인
#      커밋 점검(기본) = 밀리는 커밋에 든 파일 전부의 blob(git show HEAD:<경로>)을 읽는다 — 작업 트리 파일이 아니다
#      -FolderOnly = 폴더 안 파일(하위 포함)을 작업 트리에서 읽는다(푸시 근거 아님)
#   ⑵ 커밋 머리 — 작성자 · 커미터의 이름 · 이메일이 공개 이력(origin/main)에 있거나 GitHub noreply 인가 · 메시지의 3축 · 꼬리말(Co-Authored-By 등)
#   ⑶ 커밋 모양 — 가지 이름 · origin/main 위 커밋 1 개(병합 아님) · 그 커밋의 파일 = 폴더 안 기대 파일 3 개뿐 · 증거 폴더 작업 트리 = 커밋(바뀐 · 안 올린 파일 0)
#  - 값은 출력하지 않는다 — 축별 건수 · 「파일:줄」 자리만 낸다. 걸린 줄은 그 PC 에서 눈으로 본다.
#  - IP 거짓 양성으로 인정하는 값 = 0.0.0.0 · 127.0.0.1 · IPv6 :: · ::1 (그 밖은 모두 걸림)
#  - 거짓 양성으로 인정하는 글 = 딱 두 꼴(개정 3 2026-12-24 · u17 실측 걸림 19 건 모두 이 둘): 브라우저 이름표 Chrome/<수>.0.0.0 의 판 번호 ·
#    경고 글 insecure passwordless login 의 낱말. 같은 줄의 다른 걸림은 그대로 센다
#  - 가림 자리표 <USER> · <PC> · <USERPROFILE> 은 대조 전에 지운다(자리표 안 글자가 이름류에 걸리지 않게)
#  - 이름류 = ASCII 이름은 낱말 경계로만 대조(「user」 가 「Users」 에 안 걸리게) · 한글 등 비 ASCII 이름은 경계 없이 대조(「홍길동님」 도 걸리게)
#  - 「0 건」 = 「검사한 패턴에서 탐지 안 됨」일 뿐 부재 증명이 아니다 — 검사한 패턴 이름은 끝에 적는다.
#  끝 코드: 0 = ⑴ ⑵ ⑶ 모두 통과(푸시 가능) · 3 = 하나라도 걸림(→ 푸시 중단 → PM 경유 대표 보고)
#           4 = 입력 파일 없음 · 5 = 커밋 모양 다름(→ 푸시 중단 → PM) · 6 = -FolderOnly(⑴ 만 봄 · 푸시 근거 아님)
# =====================================================================
param(
    [Parameter(Mandatory = $true)][string]$Dir,
    [string]$Branch = 'evidence/20261203-R1-사전점검',
    [string[]]$ExpectFiles = @('00_요약.md', 'raw_probe.txt', 'SHA256SUMS.txt'),
    [switch]$FolderOnly
)
$ErrorActionPreference = 'Continue'
$oldEnc = [Console]::OutputEncoding
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { Write-Output ('출력 인코딩 바꾸기 실패: ' + $_.Exception.Message) }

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
        @('전화', '\b0(1[016789]|[2-6][0-9]?)[-. ]?\d{3,4}[-. ]?\d{4}\b'),
        @('국제 전화 +82', '\+82[-. ]?\(?0?\)?[-. ]?(1[016789]|[2-6][0-9]?)[-. ]?\d{3,4}[-. ]?\d{4}\b'),
        @('IPv4', '\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b'),
        @('IPv6', '(?i)\b[0-9a-f]{1,4}(?::[0-9a-f]{1,4}){7}\b|(?i)\b[0-9a-f]{1,4}::[0-9a-f]{1,4}\b'),
        @('IPv6 끝 ::', '(?i)\b(?:[0-9a-f]{1,4}:){1,7}:(?![0-9a-f:])'),
        @('IPv6 앞 ::', '(?i)(?<![0-9a-f:])::(?:[0-9a-f]{1,4}:)+[0-9a-f]{1,4}\b'),
        @('8.3 짧은 경로', '(?i)\\Users\\[^\\\s~]{1,6}~\d'),
        @('테넌트 도메인', '(?i)\b(?!landing\.|back\.)[a-z0-9-]+\.hitpan\.kr\b')
    )
}
$ids = @()
foreach ($x in @($env:USERNAME, $env:COMPUTERNAME, (Split-Path $env:USERPROFILE -Leaf))) {
    if ($x -and $x.Length -ge 2 -and $ids -notcontains $x) { $ids += $x }
}
$i = 0
foreach ($x in $ids) {
    $i++
    # ASCII 이름 = 낱말 경계(「user」 가 「Users」 에 안 걸리게) · 비 ASCII 이름 = 경계 없음(「홍길동님」 처럼 조사가 붙어도 걸리게 · R2-P2-1)
    $rxName = if ($x -match '^[\x00-\x7F]+$') { '(?i)(?<![\p{L}\p{N}_])' + [regex]::Escape($x) + '(?![\p{L}\p{N}_])' } else { '(?i)' + [regex]::Escape($x) }
    $ax['③ 개인 · 고객'] += , @("이 PC 이름류 $i", $rxName)
}
$ipAllow = @('0.0.0.0', '127.0.0.1')
# 규칙 이름 → 그 규칙에서만 넘기는 글 꼴(걸린 자리가 이 꼴 안에 온전히 들 때만 넘김 · 대소문자 가림)
$textAllow = @{
    'IPv4'          = '(?<![A-Za-z0-9])(?:Headless)?Chrome/[0-9]{1,3}\.0\.0\.0(?![0-9A-Za-z.:/])'
    'PASSWORD 낱말' = '(?<![A-Za-z0-9])insecure passwordless login(?![A-Za-z0-9])'
}

function Get-Hits([string[]]$Lines, [string]$Where) {
    # 축별 걸림 자리 목록을 돌려준다(값은 안 냄)
    $r = [ordered]@{}
    foreach ($axis in $ax.Keys) { $r[$axis] = New-Object System.Collections.Generic.List[string] }
    for ($k = 0; $k -lt $Lines.Length; $k++) {
        $ln = $Lines[$k] -replace '<(USER|PC|USERPROFILE)>', ''
        foreach ($axis in $ax.Keys) {
            foreach ($p in $ax[$axis]) {
                $okSpans = @()
                if ($textAllow.ContainsKey($p[0])) { $okSpans = @([regex]::Matches($ln, $textAllow[$p[0]])) }
                foreach ($m in [regex]::Matches($ln, $p[1])) {
                    if ($p[0] -eq 'IPv4' -and $ipAllow -contains $m.Value) { continue }
                    if (@($okSpans | Where-Object { $m.Index -ge $_.Index -and ($m.Index + $m.Length) -le ($_.Index + $_.Length) }).Count -gt 0) { continue }
                    $r[$axis].Add(('{0}:{1}({2})' -f $Where, ($k + 1), $p[0]))
                }
            }
        }
    }
    return $r
}

$files = @()
if (Test-Path -LiteralPath $Dir -PathType Container) { $files = @(Get-ChildItem -LiteralPath $Dir -File -Recurse | ForEach-Object { $_.FullName }) }
if ($files.Count -eq 0) { Write-Output "입력 파일 없음(폴더 없음 또는 빈 폴더)"; [Console]::OutputEncoding = $oldEnc; exit 4 }

$total = 0
$shapeBad = 0
$out = New-Object System.Collections.Generic.List[string]

# ⑴ 3축 — -FolderOnly 면 작업 트리 파일 · 아니면 밀리는 커밋의 blob(R2-P1-1)
$all = [ordered]@{}
foreach ($axis in $ax.Keys) { $all[$axis] = New-Object System.Collections.Generic.List[string] }
$scanned = 0
if ($FolderOnly) {
    foreach ($f in $files) {
        $h = Get-Hits ([System.IO.File]::ReadAllLines($f, [System.Text.Encoding]::UTF8)) (Split-Path $f -Leaf)
        foreach ($axis in $ax.Keys) { foreach ($w in $h[$axis]) { $all[$axis].Add($w) } }
        $scanned++
    }
}
else {
    $cf = @(& git -c core.quotepath=false diff --name-only 'HEAD~1' HEAD 2>$null | Where-Object { $_ })
    foreach ($q in $cf) {
        $blob = @(& git -c core.quotepath=false show ('HEAD:' + $q) 2>$null)
        if ($LASTEXITCODE -ne 0) { $shapeBad++; $out.Add(('커밋 모양: 커밋 파일 blob 을 읽지 못함 — {0}' -f (Split-Path $q -Leaf))); continue }
        $h = Get-Hits ([string[]]$blob) ('커밋:' + (Split-Path $q -Leaf))
        foreach ($axis in $ax.Keys) { foreach ($w in $h[$axis]) { $all[$axis].Add($w) } }
        $scanned++
    }
}

if (-not $FolderOnly) {
    # ⑶-0 증거 폴더 작업 트리 = 커밋 — 바뀐 · 안 올린 파일이 있으면 점검한 것(커밋)과 사람이 본 것(작업 트리)이 다르다(R2-P1-1)
    $dirty = @(& git status --porcelain --untracked-files=all -- $Dir 2>$null | Where-Object { $_ }).Count
    if ($dirty -gt 0) { $shapeBad++; $out.Add(('커밋 모양: 증거 폴더 작업 트리가 커밋과 다름(바뀜 · 안 올린 파일 {0} 개)' -f $dirty)) }
    # ⑶ 커밋 모양
    $br = (& git rev-parse --abbrev-ref HEAD 2>$null)
    if ($br -ne $Branch) { $shapeBad++; $out.Add('커밋 모양: 지금 가지가 운반 가지 이름과 다름') }
    & git rev-parse --verify --quiet origin/main *> $null
    if ($LASTEXITCODE -ne 0) { $shapeBad++; $out.Add('커밋 모양: origin/main 을 읽지 못함') }
    else {
        $ahead = [int](& git rev-list --count 'origin/main..HEAD' 2>$null)
        $parents = @((& git rev-list --parents -n 1 HEAD 2>$null) -split ' ').Count - 1
        if ($ahead -ne 1 -or $parents -ne 1) { $shapeBad++; $out.Add(('커밋 모양: origin/main 위 커밋 {0} 개 · 부모 {1} 개(기대 1 · 1)' -f $ahead, $parents)) }
        $inCommit = @(& git diff --name-only 'HEAD~1' HEAD 2>$null | Where-Object { $_ }).Count
        $okEach = 0
        foreach ($e in $ExpectFiles) {
            $c = @(& git diff --name-only 'HEAD~1' HEAD -- (Join-Path (Resolve-Path -LiteralPath $Dir).Path $e) 2>$null | Where-Object { $_ }).Count
            if ($c -eq 1) { $okEach++ }
        }
        if ($inCommit -ne $ExpectFiles.Count -or $okEach -ne $ExpectFiles.Count) {
            $shapeBad++; $out.Add(('커밋 모양: 커밋 파일 {0} 개 · 기대 파일 중 들어 있음 {1} 개(기대 {2} · {2})' -f $inCommit, $okEach, $ExpectFiles.Count))
        }
    }

    # ⑵ 커밋 머리 — 값은 출력하지 않는다
    $meta = @(& git log -1 --format='%an%n%ae%n%cn%n%ce' HEAD 2>$null)
    $msg = @(& git log -1 --format='%B' HEAD 2>$null)
    $knownMail = @(& git log origin/main --format='%ae%n%ce' 2>$null | Select-Object -Unique)
    $knownName = @(& git log origin/main --format='%an%n%cn' 2>$null | Select-Object -Unique)
    $headBad = 0
    if ($meta.Count -lt 4) { $headBad++; $out.Add('커밋 머리: 읽지 못함') }
    else {
        foreach ($j in 0, 2) { if ($knownName -notcontains $meta[$j]) { $headBad++; $out.Add(('커밋 머리: {0} 이름이 공개 이력에 없음' -f $(if ($j) { '커미터' } else { '작성자' }))) } }
        foreach ($j in 1, 3) {
            if (-not (($knownMail -contains $meta[$j]) -or ($meta[$j] -match '@users\.noreply\.github\.com$'))) { $headBad++; $out.Add(('커밋 머리: {0} 이메일이 공개 이력에 없음' -f $(if ($j -eq 3) { '커미터' } else { '작성자' }))) }
        }
    }
    $mh = Get-Hits $msg '커밋 메시지'
    foreach ($axis in $ax.Keys) { foreach ($w in $mh[$axis]) { $all[$axis].Add($w) } }
    for ($k = 0; $k -lt $msg.Count; $k++) {
        if ($msg[$k] -match '(?i)co-authored-by|generated with|signed-off-by') { $headBad++; $out.Add(('커밋 메시지:{0}(꼬리말)' -f ($k + 1))) }
    }
    if ($headBad -eq 0) { $out.Add('커밋 머리 = 작성자 · 커미터 이름 · 이메일 공개 이력에 있음(또는 noreply) · 꼬리말 없음') }
    $total += $headBad
}

$axOut = New-Object System.Collections.Generic.List[string]
foreach ($axis in $ax.Keys) {
    $n = $all[$axis].Count; $total += $n
    $axOut.Add(('{0} = {1} 건{2}' -f $axis, $n, $(if ($n) { ' · 자리 ' + (($all[$axis] | Select-Object -Unique) -join ' ; ') } else { '' })))
}
$axOut | ForEach-Object { Write-Output $_ }
$out | ForEach-Object { Write-Output $_ }
Write-Output ('검사한 패턴 = ' + (($ax.Keys | ForEach-Object { $a = $_; ($ax[$a] | ForEach-Object { $_[0] }) -join '/' }) -join ' · ') + ' · IP 거짓 양성 인정 = 0.0.0.0 · 127.0.0.1 · :: · ::1')
Write-Output ('알려진 한계 = 패턴 밖 모양(예: 글자로 쓴 번호 · 띄어 쓴 이메일)은 못 잡는다 · 이름류는 이 PC 환경 변수 셋만 · ASCII 이름에 영문 · 숫자가 바로 붙은 꼴(예 user1)은 낱말 경계로 안 잡힌다')
$verdict = if ($total) { '🔴 푸시 중단 → PM 경유 대표 보고' } elseif ($shapeBad) { '🔴 커밋 모양 다름 → 푸시 중단 → PM' } elseif ($FolderOnly) { '폴더만 봄(커밋 점검 안 함) → 푸시 근거 아님' } else { '검사한 패턴에서 탐지 안 됨(부재 증명 아님) · 커밋 모양 맞음' }
Write-Output ('읽은 곳 = {0} · 파일 {1} 개 · 걸림 합계 {2} · 모양 어긋남 {3} · {4}' -f $(if ($FolderOnly) { '작업 트리 폴더' } else { '커밋 blob' }), $scanned, $total, $shapeBad, $verdict)
[Console]::OutputEncoding = $oldEnc
if ($total -gt 0) { exit 3 }
if ($shapeBad -gt 0) { exit 5 }
if ($FolderOnly) { exit 6 }
exit 0
