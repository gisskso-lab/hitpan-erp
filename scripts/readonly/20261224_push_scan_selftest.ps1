# 푸시 점검 개정 3 자체 시험 — 넘길 두 꼴은 0 건, 비슷한 다른 꼴은 전부 걸림(값은 모두 가짜)
# 쓰기 = 임시 폴더 하나(끝에 지움). 끝 코드 0 = 어긋남 0 · 1 = 어긋남 있음
param([string]$Scan = (Join-Path $PSScriptRoot '20261203_r1_evidence_push_scan.ps1'))
$ErrorActionPreference = 'Stop'
$pw = 'pass' + 'word'
$cases = @(
    @('ua', 0, 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/147.0.0.0 Safari/537.36'),
    @('ua_headless', 0, 'x HeadlessChrome/151.0.0.0 Safari/537.36'),
    @('ua_end', 0, 'browser=Chrome/151.0.0.0'),
    @('warn', 0, ('option is on: insecure ' + $pw + 'less login.')),
    @('ip_plain', 1, 'host 10.20.30.40'),
    @('ip_net', 1, 'route 10.0.0.0'),
    @('ua_and_ip', 1, 'Chrome/147.0.0.0 from 10.20.30.40'),
    @('ua_same_ip_again', 1, 'Chrome/147.0.0.0 from 147.0.0.0'),
    @('ua_real_ip', 1, 'Chrome/10.20.30.40'),
    @('ua_port', 1, 'Chrome/10.0.0.0:3306'),
    @('ua_path', 1, 'Chrome/10.0.0.0/24'),
    @('other_name', 1, 'MyChrome/10.0.0.0'),
    @('lower_name', 1, 'chrome/10.0.0.0'),
    @('pw_word', 1, ('the ' + $pw + ' is here')),
    @('pw_value', 2, ($pw + '=abc')),
    @('warn_and_value', 2, ('insecure ' + $pw + 'less login ' + $pw + '=abc')),
    @('pw_less_other', 1, ($pw + 'less mode')),
    @('warn_glued', 1, ('insecure ' + $pw + 'less login1')),
    @('warn_colon', 1, ('insecure ' + $pw + 'less login: Fake1234!')),
    @('warn_space', 1, ('insecure ' + $pw + 'less login Fake1234!')),
    @('warn_slash', 1, ('insecure ' + $pw + 'less login/Fake1234!')),
    @('warn_dot_val', 1, ('insecure ' + $pw + 'less login. Fake1234!')),
    @('warn_upper', 1, ('INSECURE ' + $pw + 'less login')),
    @('ua_two_real', 1, 'Chrome/147.12.0.0'),
    @('ua_last_real', 1, 'Chrome/147.0.0.12'),
    @('mail', 1, ('a' + '@' + 'example.com')),
    @('gh_token', 1, ('ghp' + '_' + 'FAKEFAKEFAKE1234'))
)
$root = Join-Path ([IO.Path]::GetTempPath()) ('scan_selftest_' + [Guid]::NewGuid().ToString('N'))
$bad = 0
try {
    foreach ($c in $cases) {
        $d = Join-Path $root $c[0]
        [void](New-Item -ItemType Directory -Path $d -Force)
        [IO.File]::WriteAllText((Join-Path $d 'a.txt'), $c[2], (New-Object Text.UTF8Encoding($false)))
    }
    # 파일 하나 = 경우 하나. 한 번에 훑어 파일마다 건수를 셈
    foreach ($c in $cases) { Move-Item -LiteralPath (Join-Path (Join-Path $root $c[0]) 'a.txt') -Destination (Join-Path $root ($c[0] + '.txt')); Remove-Item -LiteralPath (Join-Path $root $c[0]) }
    $o = (& powershell -NoProfile -ExecutionPolicy Bypass -File $Scan -Dir $root -FolderOnly) -join "`n"
    if ($LASTEXITCODE -ne 3 -and $LASTEXITCODE -ne 6) { Write-Output ('SCAN_exit=' + $LASTEXITCODE); $bad++ }
    foreach ($c in $cases) {
        $n = [regex]::Matches($o, '(?<![A-Za-z0-9_])' + [regex]::Escape($c[0] + '.txt') + ':1\(').Count
        $r = 'ok'; if ($n -ne $c[1]) { $r = 'NOT_OK'; $bad++ }
        Write-Output ('{0} {1} got={2} want={3}' -f $r, $c[0], $n, $c[1])
    }
} finally { if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force } }
Write-Output ('SELFTEST cases={0} not_ok={1}' -f $cases.Count, $bad)
if ($bad -gt 0) { exit 1 }
exit 0
