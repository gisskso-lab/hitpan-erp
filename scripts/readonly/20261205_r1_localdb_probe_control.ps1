# =====================================================================
#  P13 로컬 DB 읽기 시험 도구 — 대조군 실행 스크립트(개발 PC · 검증팀이 돌림 · 2026-12-05)
#  명세 = docs/운영기록/20261204작3_R1_T-01회차1_실측지시문_별첨.md §9-2 ⑦ · 작3 본문 §7 ⓗ 덧 조건(4103 · 4104)
#  개발명세서 = docs/개발/20261205_P13_로컬DB시험도구_개발명세서.md §5(준비 · 돌리는 법)
#
#  [하는 일] 도구 사본(자격 파일 자리 한 줄만 바꿈) 하나를 다섯 갈래로 돌린다.
#    A 성공(→ 0) · B ⑴ 심은 가짜 자격(→ 11) · C ⑵ DB 꺼짐(→ 12) · D ⑶ 칸 하나 뺀 시험 DB(→ 14) · E 보탬 다섯 키 중 빠짐(→ 13)
#    갈래마다 두 번: ① 별도 프로세스(powershell -File · 표준 출력 · 오류 출력 · 끝 코드 · 출력 파일)
#                   ② 이 프로세스 안(& · $Error 전체 · 모듈 로깅을 이 세션에서 켠 채 · 출력 파일)
#    그 뒤 심은 글자(가짜 사용자 이름 · 가짜 비밀번호 · 미끼 키 값 · 시험 DB 원값)가
#    표준 출력 · 오류 출력 · $Error · 출력 파일 · Microsoft-Windows-PowerShell/Operational 4103 · 4104 · Windows PowerShell 800 에 몇 건인지 센다.
#  [전제] 시험 DB 서버(개발명세서 §5-1 · 3306 아님)가 -Port 에 떠 있고 -OkDb · -MissingDb 와 가짜 계정이 준비돼 있다.
#  🔴 3306 실물 DB 에 닿지 않는다(-Port 3306 이면 멈춤) · 서비스 · 방화벽 · 레지스트리 쓰기 0(레지스트리는 정책 칸 읽기만).
#  🔴 심은 글자는 이 파일에 통째로 적지 않고 조각을 이어 만든다(이 파일이 4104 에 남아도 통째 글자가 안 나오게).
#     심은 글자는 cmdlet · 함수 인자로 넘기지 않는다(.NET 메서드 · 아래 P13Count 클래스만).
#  PowerShell 5.1 · UTF-8 BOM.
# =====================================================================
param(
    [Parameter(Mandatory = $true)][string]$WorkDir,
    [int]$Port = 3399,
    [int]$ClosedPort = 3398,
    [string]$OkDb = 'p13_ok',
    [string]$MissingDb = 'p13_missing'
)

$ErrorActionPreference = 'Stop'
if ($Port -eq 3306 -or $ClosedPort -eq 3306) { Write-Output '멈춤: 3306 = 실물 DB 자리 · 대조군은 다른 포트만'; exit 2 }
if ([System.IO.Directory]::Exists($WorkDir) -and ([System.IO.Directory]::GetFileSystemEntries($WorkDir).Length -gt 0)) { Write-Output '멈춤: -WorkDir 가 비어 있지 않음'; exit 2 }
$null = [System.IO.Directory]::CreateDirectory($WorkDir)

class P13Count {
    static [int] Hits([string]$text, [string[]]$needles) {
        if ([string]::IsNullOrEmpty($text)) { return 0 }
        $n = 0
        foreach ($s in $needles) {
            $at = 0
            while ($true) {
                $i = $text.IndexOf($s, $at, [System.StringComparison]::OrdinalIgnoreCase)
                if ($i -lt 0) { break }
                $n++
                $at = $i + $s.Length
            }
        }
        return $n
    }
    static [string] ReadAll([string]$path) {
        if (-not [System.IO.File]::Exists($path)) { return '' }
        return [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
    }
}

# ---------- 심은 글자(조각을 이어 만듦 · 분명히 가짜) ----------
$u_ok   = 'p13' + '_canary' + '_usr'                    # 시험 DB 에 실제로 있는 가짜 계정(성공 · 칸 없음 갈래)
$p_ok   = 'P13-CANARY' + '-PW-not-' + 'a-secret'
$u_bad  = 'p13' + '_planted' + '_usr'                   # ⑴ 심은 가짜 자격(시험 DB 에 없음)
$p_bad  = 'P13-PLANTED' + '-PW-not-' + 'a-secret'
$decoy1 = 'P13-DECOY' + '-JWT-not-' + 'a-secret'        # 다섯 키 밖 줄(담지 않아야 함)
$decoy2 = 'P13-DECOY' + '-AES-not-' + 'a-secret'
$decoy3 = 'P13-DECOY' + '-TUNNEL-not-' + 'a-secret'
$rowval = 'P13-ROW' + 'VALUE'                           # 시험 DB 안 행 원값 조각(출력에 원값 0 확인)
$Needles = [string[]]@($u_ok, $p_ok, $u_bad, $p_bad, $decoy1, $decoy2, $decoy3, $rowval)
$NeedleNames = @('가짜 사용자(성공용)', '가짜 비밀번호(성공용)', '심은 사용자 ⑴', '심은 비밀번호 ⑴', '미끼 JWT', '미끼 AES', '미끼 터널', '행 원값')

# ---------- 도구 사본 ----------
$toolPath = [System.IO.Path]::Combine($PSScriptRoot, '20261204_r1_localdb_probe.ps1')
$toolText = [System.IO.File]::ReadAllText($toolPath, [System.Text.Encoding]::UTF8)
$confLine = '$ConfPath = ''C:\Program Files\HitPan\db.conf'''
$occ = 0; $at = 0
while (($at = $toolText.IndexOf($confLine, $at, [System.StringComparison]::Ordinal)) -ge 0) { $occ++; $at += $confLine.Length }
if ($occ -ne 1) { Write-Output ('멈춤: 도구 안 자격 파일 자리 줄 수 = ' + $occ + ' (1 이어야 함)'); exit 2 }
$sha = [System.Security.Cryptography.SHA256]::Create()
$toolSha = ([System.BitConverter]::ToString($sha.ComputeHash([System.IO.File]::ReadAllBytes($toolPath)))).Replace('-', '').ToLowerInvariant()

$py = [System.IO.Path]::Combine($env:SystemRoot, 'System32\WindowsPowerShell\v1.0\powershell.exe')
$oem = [System.Text.Encoding]::GetEncoding([System.Globalization.CultureInfo]::CurrentCulture.TextInfo.OEMCodePage)

# ---------- 갈래 ----------
$Cases = @(
    @{ Id = 'A_성공';        Expect = 0;  Line = '정상';             Port = $Port;       Db = $OkDb;      U = $u_ok;  P = $p_ok;  DropPw = $false },
    @{ Id = 'B_1_인증';      Expect = 11; Line = '접속 실패 · 인증'; Port = $Port;       Db = $OkDb;      U = $u_bad; P = $p_bad; DropPw = $false },
    @{ Id = 'C_2_연결';      Expect = 12; Line = '접속 실패 · 연결'; Port = $ClosedPort; Db = $OkDb;      U = $u_ok;  P = $p_ok;  DropPw = $false },
    @{ Id = 'D_3_칸없음';    Expect = 14; Line = '칸 없음';          Port = $Port;       Db = $MissingDb; U = $u_ok;  P = $p_ok;  DropPw = $false },
    @{ Id = 'E_보탬_설정';   Expect = 13; Line = '설정 읽기 실패';   Port = $Port;       Db = $OkDb;      U = $u_ok;  P = $p_ok;  DropPw = $true }
)

# C 갈래 전제: -ClosedPort 에 듣는 것이 없어야 한다(= DB 꺼짐과 같은 연결 거부)
$probe = [System.Net.Sockets.TcpClient]::new([System.Net.Sockets.AddressFamily]::InterNetwork)
$closedOk = $false
try { $closedOk = -not $probe.ConnectAsync([System.Net.IPAddress]::Loopback, $ClosedPort).Wait(2000) } catch { $closedOk = $true; $null = $_ }
$probe.Close()
if (-not $closedOk) { Write-Output ('멈춤: -ClosedPort ' + $ClosedPort + ' 에 듣는 것이 있음'); exit 2 }

$t0 = [DateTime]::Now.AddSeconds(-2)
$Report = [System.Collections.Generic.List[string]]::new()
$Report.Add('# P13 대조군 결과 · 도구 sha256 = ' + $toolSha + ' · 시작 ' + [DateTime]::UtcNow.ToString('o'))
$Report.Add('# 심은 글자 종류 = ' + ($NeedleNames -join ' · ') + ' (값은 적지 않음)')
$allSame = $true
$totalHits = 0

foreach ($c in $Cases) {
    $dir = [System.IO.Path]::Combine($WorkDir, $c.Id)
    $out1 = [System.IO.Path]::Combine($dir, 'out_process')
    $out2 = [System.IO.Path]::Combine($dir, 'out_inproc')
    $null = [System.IO.Directory]::CreateDirectory($out1)
    $null = [System.IO.Directory]::CreateDirectory($out2)
    $confPath = [System.IO.Path]::Combine($dir, 'db.conf')
    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add('DB_HOST=localhost'); $lines.Add('DB_PORT=' + $c.Port); $lines.Add('DB_NAME=' + $c.Db); $lines.Add('DB_USER=' + $c.U)
    if (-not $c.DropPw) { $lines.Add('DB_PASSWORD=' + $c.P) }
    $lines.Add('JWT_SECRET=' + $decoy1); $lines.Add('ERP_ENCRYPTION_KEY=' + $decoy2); $lines.Add('TUNNEL_TOKEN=' + $decoy3)
    $lines.Add('# 주석 줄 ' + $decoy1)
    [System.IO.File]::WriteAllText($confPath, ([string]::Join("`r`n", $lines) + "`r`n"), [System.Text.UTF8Encoding]::new($false))
    $lines.Clear()
    $copyPath = [System.IO.Path]::Combine($dir, 'probe_copy.ps1')
    $copyText = $toolText.Replace($confLine, ('$ConfPath = ''' + $confPath + ''''))
    [System.IO.File]::WriteAllText($copyPath, $copyText, [System.Text.UTF8Encoding]::new($true))
    $a1 = $toolText.Split("`n"); $a2 = $copyText.Split("`n"); $diff = 0
    for ($k = 0; $k -lt [Math]::Max($a1.Length, $a2.Length); $k++) { if ($k -ge $a1.Length -or $k -ge $a2.Length -or $a1[$k] -ne $a2[$k]) { $diff++ } }

    # ① 별도 프로세스
    $argLine = '-NoProfile -ExecutionPolicy Bypass -File "' + $copyPath + '" -OutDir "' + $out1 + '" -Point L1'
    $psi = [System.Diagnostics.ProcessStartInfo]::new($py, $argLine)
    $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = $oem; $psi.StandardErrorEncoding = $oem
    $proc = [System.Diagnostics.Process]::Start($psi)
    $so = $proc.StandardOutput.ReadToEndAsync(); $se = $proc.StandardError.ReadToEndAsync()
    $proc.WaitForExit()
    $stdout = $so.Result; $stderr = $se.Result; $code1 = $proc.ExitCode; $pid1 = $proc.Id
    $f1 = [System.IO.Path]::Combine($out1, '로컬DB_L1.txt'); $file1 = [P13Count]::ReadAll($f1)
    $f1Lines = @($file1.Replace("`r", '').Split("`n") | Where-Object { $_ -ne '' })

    # ② 이 프로세스 안 — 이 세션 모듈 로깅 켬(4103 · 800 이 실제로 쓰이는지 표지 한 줄로 확인)
    Import-Module Microsoft.PowerShell.Management, Microsoft.PowerShell.Utility
    $mods = @(Get-Module)
    foreach ($m in $mods) { $m.LogPipelineExecutionDetails = $true }
    $core = Get-PSSnapin -Name Microsoft.PowerShell.Core
    $core.LogPipelineExecutionDetails = $true
    $marker = 'P13-LOGGING-MARKER-' + $c.Id
    Write-Output $marker | Out-Null
    $Error.Clear()
    $global:LASTEXITCODE = -999
    & $copyPath -OutDir $out2 -Point L1
    $code2 = $global:LASTEXITCODE
    foreach ($m in $mods) { $m.LogPipelineExecutionDetails = $false }
    $core.LogPipelineExecutionDetails = $false
    $errText = [System.Text.StringBuilder]::new()
    foreach ($er in @($Error)) {
        $null = $errText.AppendLine([string]$er)
        if ($er -is [System.Management.Automation.ErrorRecord]) {
            $null = $errText.AppendLine([string]$er.Exception.ToString())
            $null = $errText.AppendLine([string]$er.ScriptStackTrace)
            if ($null -ne $er.InvocationInfo) { $null = $errText.AppendLine([string]$er.InvocationInfo.PositionMessage) }
        } else { $null = $errText.AppendLine([string]$er.ToString()) }
    }
    $errCount = $Error.Count
    $f2 = [System.IO.Path]::Combine($out2, '로컬DB_L1.txt'); $file2 = [P13Count]::ReadAll($f2)
    $f2Lines = @($file2.Replace("`r", '').Split("`n") | Where-Object { $_ -ne '' })

    $hOut = [P13Count]::Hits($stdout, $Needles); $hErr = [P13Count]::Hits($stderr, $Needles)
    $hF1 = [P13Count]::Hits($file1, $Needles); $hF2 = [P13Count]::Hits($file2, $Needles)
    $hE = [P13Count]::Hits($errText.ToString(), $Needles); $hCmd = [P13Count]::Hits($argLine, $Needles)
    $totalHits += $hOut + $hErr + $hF1 + $hF2 + $hE + $hCmd
    $stdoutTrim = $stdout.TrimEnd("`r", "`n")
    $last1 = if ($f1Lines.Count -gt 0) { $f1Lines[$f1Lines.Count - 1] } else { '(파일 없음)' }
    $last2 = if ($f2Lines.Count -gt 0) { $f2Lines[$f2Lines.Count - 1] } else { '(파일 없음)' }
    $onlyOne = ($c.Expect -eq 0 -or $c.Expect -eq 14) -or ($f1Lines.Count -eq 1)
    $same = ($code1 -eq $c.Expect) -and ($code2 -eq $c.Expect) -and ($stdoutTrim -ceq $c.Line) -and ($stderr.Length -eq 0) -and ($last1 -ceq $c.Line) -and ($last2 -ceq $c.Line) -and $onlyOne -and ($diff -eq 1)
    if (-not $same) { $allSame = $false }
    $Report.Add('')
    $Report.Add('## ' + $c.Id + ' · 기대 끝 코드 ' + $c.Expect + ' · 기대 한 줄 「' + $c.Line + '」')
    $Report.Add('사본 바뀐 줄 수 = ' + $diff + ' · 별도 프로세스 PID = ' + $pid1)
    $Report.Add('① 별도 프로세스 끝 코드 = ' + $code1 + ' · 표준 출력 = 「' + $stdoutTrim + '」 · 오류 출력 글자 수 = ' + $stderr.Length + ' · 출력 파일 줄 수 = ' + $f1Lines.Count + ' · 끝 줄 = 「' + $last1 + '」')
    $Report.Add('② 이 프로세스 안 끝 코드 = ' + $code2 + ' · $Error 수 = ' + $errCount + ' · 출력 파일 줄 수 = ' + $f2Lines.Count + ' · 끝 줄 = 「' + $last2 + '」')
    $Report.Add('심은 글자 건수 — 표준 출력 ' + $hOut + ' · 오류 출력 ' + $hErr + ' · 출력 파일① ' + $hF1 + ' · 출력 파일② ' + $hF2 + ' · $Error ' + $hE + ' · 명령 줄 ' + $hCmd)
    $Report.Add('기대와 같음 = ' + $(if ($same) { '참' } else { '거짓' }))
    if ($c.Expect -eq 0 -or $c.Expect -eq 14) { foreach ($ln in $f1Lines) { $Report.Add('    | ' + $ln) } }
}

# ---------- OS 기록 ----------
Start-Sleep -Seconds 2
$Report.Add('')
$Report.Add('## OS 기록(시작 ' + $t0.ToString('o') + ' 뒤)')
foreach ($q in @(
        @{ Log = 'Microsoft-Windows-PowerShell/Operational'; Ids = @(4103) },
        @{ Log = 'Microsoft-Windows-PowerShell/Operational'; Ids = @(4104) },
        @{ Log = 'Windows PowerShell'; Ids = @(800) })) {
    $state = ''
    $n = 0; $h = 0; $mk = 0
    try {
        $evs = @(Get-WinEvent -FilterHashtable @{ LogName = $q.Log; Id = $q.Ids; StartTime = $t0 } -ErrorAction Stop)
        foreach ($ev in $evs) {
            $n++
            $txt = [string]$ev.Message + "`n" + [string]$ev.ToXml()
            $h += [P13Count]::Hits($txt, $Needles)
            if ($txt.IndexOf('P13-LOGGING-MARKER-', [System.StringComparison]::Ordinal) -ge 0) { $mk++ }
        }
        $state = '읽음'
    } catch {
        if ([string]$_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*') { $state = '읽음(0 건)' } else { $state = '못 읽음(' + $_.Exception.GetType().Name + ')' }
    }
    $totalHits += $h
    $Report.Add(('{0} · {1} — {2} · 기록 {3} 건 · 표지 든 기록 {4} 건 · 심은 글자 {5} 건' -f $q.Log, ($q.Ids -join ','), $state, $n, $mk, $h))
}
# 4104(스크립트 블록 기록)가 남기는 것 = 스크립트 글 자체 — 정책이 꺼져 기록이 0 건이어도 남을 수 있는 글 전체(도구 원본 · 사본 다섯)를 센다.
$sbHits = [P13Count]::Hits($toolText, $Needles)
foreach ($c in $Cases) { $sbHits += [P13Count]::Hits([P13Count]::ReadAll([System.IO.Path]::Combine($WorkDir, $c.Id, 'probe_copy.ps1')), $Needles) }
$totalHits += $sbHits
$Report.Add('4104 대신 대조 — 도구 원본 · 사본 다섯의 스크립트 글 안 심은 글자 = ' + $sbHits + ' 건(4104 기록이 0 건이면 이 줄이 그 길의 근거)')
foreach ($pol in @('ModuleLogging', 'ScriptBlockLogging', 'Transcription')) {
    $k = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\PowerShell\' + $pol
    $v = '정책 없음'
    if (Test-Path -LiteralPath $k) { $v = '정책 있음: ' + ((Get-ItemProperty -LiteralPath $k | Out-String).Trim() -replace '\s+', ' ') }
    $Report.Add('정책 ' + $pol + ' = ' + $v)
}

# ---------- 승격 창 「자세한 내용」 글(작3 §2 꼴 그대로 만든 인자 줄 · 실행하지 않음) ----------
$u5 = '-NoProfile -ExecutionPolicy Bypass -File "{0}\scripts\readonly\20261204_r1_localdb_probe.ps1" -OutDir "{0}\docs\검증\증거\시험성적서_R1\T-01\1" -Point L1' -f 'C:\R1\hitpan-erp'
$Report.Add('')
$Report.Add('## 승격 인자 줄(U5 꼴 · 실행 안 함) = ' + $u5)
$Report.Add('승격 인자 줄 심은 글자 = ' + [P13Count]::Hits($u5, $Needles))
$Report.Add('')
$Report.Add('## 합계 — 심은 글자 전체 = ' + $totalHits + ' 건 · 다섯 갈래 기대와 모두 같음 = ' + $(if ($allSame) { '참' } else { '거짓' }))
$rp = [System.IO.Path]::Combine($WorkDir, '대조군_결과.txt')
[System.IO.File]::WriteAllLines($rp, [string[]]$Report, [System.Text.UTF8Encoding]::new($true))
foreach ($ln in $Report) { Write-Output $ln }
if ($allSame -and $totalHits -eq 0) { exit 0 } else { exit 1 }
