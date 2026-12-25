# u15b_fix2_static_and_mock.ps1 - 개발 PC 에서만 : u15b 둘째 HALT(q1 , stderr 0) 고친 판 (u15b_db.ps1 , u15d_seed.ps1 에 --raw) + 되돌림 (u15b_reset.ps1 그대로) 정적 점검 + 흉내 실행
# 앞 판 u15b_fix_static_and_mock.ps1 을 베껴 고침 (그 파일 , 그 결과 파일은 그대로 둠)
# 고침2 : 가짜 클라이언트가 --raw 없으면 값 속 역슬래시를 \\ 두 글자 , 탭을 \t 두 글자로 냄 (개발 PC 11.4.10 실물 : 파이프 출력에서 --batch 유무와 무관 , --raw 면 그대로)
#         + @@skip_networking = OFF , 원격 사용자 수 1 / 목록 PUBLIC@[] (흉내 값) . -OldDir2 = 1c4fb232 판 (u15b eab656dd , u15d 8435c574)
# (아래 첫 줄 = 앞 판 머리글 그대로)
# u15b_fix_static_and_mock.ps1 - 개발 PC 에서만 : u15b 첫 실행 HALT(q1) 고친 판 (u15b_db.ps1 , u15d_seed.ps1) + 되돌림 (u15b_reset.ps1) 정적 점검 + 흉내 실행
# 옛 u15_static_and_mock.ps1 꼴을 따름 (그 파일은 그대로 둠) . 실 C:\R1 쓰기 0 , 실 mariadbd 0 , DB 접속 0 , 네트워크 0
# 흉내 : MariaDB 실행 파일 4 = Add-Type 가짜 콘솔 exe . 클라이언트 , admin 은 stdout 에 값 + stderr 에 11.4 경고 한 줄
#        (U15MOCK_WARN = real : --skip-ssl-verify-server-cert 없을 때만 경고 (개발 PC 11.4.10 실물 관찰과 같은 꼴) , always : 늘 경고 (나눠 받기 시험))
#        밖 경계 (Start-Process , Get-Process , Stop-Process , Get-NetTCPConnection , Invoke-WebRequest , Get-CimInstance , Get-Service , Start-Sleep) = 함수로 가림
# 옛 판 = -OldDir 의 u15b_db.ps1 , u15d_seed.ps1 (git 객체 dd83738a 판 그대로)
param(
    [string]$Here = $PSScriptRoot,
    [string]$OldDir = '',
    [string]$OldDir2 = '',
    [string]$MockRoot = '',
    [string]$BcryptDll = ''
)
$ErrorActionPreference = 'Continue'
if (-not $MockRoot) { $MockRoot = Join-Path $env:TEMP 'claude\s\852571715505\scratchpad\mock_fix2_u15b' }
if (-not $BcryptDll) { $BcryptDll = Join-Path $env:USERPROFILE '.nuget\packages\bcrypt.net-next\4.1.0\lib\net35\BCrypt.Net-Next.dll' }
$fxChunks = @('u15b_db.ps1', 'u15d_seed.ps1', 'u15b_reset.ps1', 'u15b_fix2_static_and_mock.ps1')

# ================= 1 : 정적 점검 =================
Write-Output '### STATIC'
$fxStaticBad = 0
foreach ($fxC in $fxChunks) {
    $fxPath = Join-Path $Here $fxC
    $fxTok = $null
    $fxErr = $null
    $fxAst = [System.Management.Automation.Language.Parser]::ParseFile($fxPath, [ref]$fxTok, [ref]$fxErr)
    $fxVars = @($fxAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.VariableExpressionAst] }, $true) | ForEach-Object { $_.VariablePath.UserPath })
    $fxCase = @($fxVars | Group-Object -Property { $_.ToLowerInvariant() } | Where-Object { @($_.Group | Sort-Object -Unique -CaseSensitive).Count -gt 1 } | ForEach-Object { (@($_.Group | Sort-Object -Unique -CaseSensitive) -join '/') })
    $fxMatchOps = @($fxTok | Where-Object { @('Imatch', 'Inotmatch', 'Ireplace', 'Isplit', 'Icontains', 'Inotcontains', 'Iin', 'Inotin') -ccontains [string]$_.Kind }).Count
    $fxEmptyCatch = @($fxAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.CatchClauseAst] }, $true) | Where-Object { $_.Body.Statements.Count -eq 0 }).Count
    $fxExit = @($fxAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.ExitStatementAst] }, $true)).Count
    $fxRaw = [IO.File]::ReadAllBytes($fxPath)
    $fxBom = ($fxRaw.Length -ge 3 -and $fxRaw[0] -eq 0xEF -and $fxRaw[1] -eq 0xBB -and $fxRaw[2] -eq 0xBF)
    $fxCr = @($fxRaw | Where-Object { $_ -eq 13 }).Count
    $fxText = [Text.Encoding]::UTF8.GetString($fxRaw)
    $fxEsc = ([regex]::Matches($fxText, '\\u[0-9A-Fa-f]{4}')).Count
    $fxCred = ([regex]::Matches($fxText, '(?i)(pwd|password)\s*=')).Count
    $fxStopWord = ([regex]::Matches($fxText, ('ST' + 'OP'))).Count
    $fxSha = (Get-FileHash -LiteralPath $fxPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $fxLines = ($fxText.Split("`n")).Count - 1
    Write-Output ('S ' + $fxC + ' parse_err=' + $fxErr.Count + ' case_dup=' + $fxCase.Count + ' imatch_ops=' + $fxMatchOps + ' empty_catch=' + $fxEmptyCatch + ' exit=' + $fxExit + ' bom=' + $fxBom + ' cr=' + $fxCr + ' uesc=' + $fxEsc + ' cred_shape=' + $fxCred + ' stop_word=' + $fxStopWord + ' lines=' + $fxLines + ' sha256=' + $fxSha)
    if ($fxCase.Count -gt 0) { Write-Output ('S ' + $fxC + ' case_dup_names=' + ($fxCase -join ',')) }
    foreach ($fxE in $fxErr) { Write-Output ('S ' + $fxC + ' parse_msg=' + $fxE.Message + ' line=' + $fxE.Extent.StartLineNumber) }
    $fxStaticBad += $fxErr.Count + $fxCase.Count + $fxMatchOps + $fxEmptyCatch + $fxExit + $fxEsc + $fxCred + $fxStopWord + [int](-not $fxBom) + $fxCr
}
Write-Output ('STATIC_bad_total=' + $fxStaticBad)

# ================= 2 : 흉내 준비 =================
Write-Output '### MOCK_SETUP'
if (Test-Path -LiteralPath $MockRoot) { Remove-Item -LiteralPath $MockRoot -Recurse -Force }
$fxBin = Join-Path $MockRoot 'bin'
$fxBin2 = Join-Path $MockRoot 'bin2'
New-Item -ItemType Directory -Path $fxBin, $fxBin2 -Force | Out-Null
$fxFakeSrc = @'
using System; using System.IO; using System.Text.RegularExpressions;
public static class U15FixFake {
  static bool raw = false;
  static void W(string s) { Console.WriteLine(raw ? s : s.Replace("\\", "\\\\").Replace("\t", "\\t")); }
  public static int Main(string[] a) {
    string me = Path.GetFileNameWithoutExtension(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName).ToLowerInvariant();
    string st = Environment.GetEnvironmentVariable("U15MOCK_STATE");
    string warn = Environment.GetEnvironmentVariable("U15MOCK_WARN");
    File.AppendAllText(Path.Combine(st, "calls.log"), me + " " + string.Join(" | ", a) + "\n");
    string ex = null, dd = null, port = "3317"; bool host = false, skipv = false;
    foreach (var x in a) { if (x.StartsWith("--execute=")) ex = x.Substring(10); if (x.StartsWith("--datadir=")) dd = x.Substring(10); if (x.StartsWith("--port=")) port = x.Substring(7); if (x.StartsWith("--host=")) host = true; if (x == "--skip-ssl-verify-server-cert") skipv = true; if (x == "--raw") raw = true; }
    if (me.Contains("install-db")) { Directory.CreateDirectory(dd); File.WriteAllText(Path.Combine(dd, "my.ini"), "[mysqld]\ndatadir=" + dd + "\nport=" + port + "\n[client]\nport=" + port + "\nplugin-dir=x\n"); File.WriteAllText(Path.Combine(st, "datadir.txt"), dd); Console.WriteLine("fake install ok"); return 0; }
    if (host && (warn == "always" || (warn == "real" && !skipv))) { Console.Error.WriteLine("WARNING: option --ssl-verify-server-cert is disabled, because of an insecure passwordless login."); }
    if (me.Contains("admin")) {
      if (Environment.GetEnvironmentVariable("U15MOCK_ADMIN_FAIL") == "1") { Console.Error.WriteLine("fake-admin: connect failed"); return 1; }
      File.WriteAllText(Path.Combine(st, "shutdown.flag"), port); return 0;
    }
    if (ex == null) return 0;
    bool rows = File.Exists(Path.Combine(st, "rows.flag")), acct = File.Exists(Path.Combine(st, "acct.flag"));
    if (ex.StartsWith("source ")) { if (ex.Contains("u15_test_rows")) File.WriteAllText(Path.Combine(st, "rows.flag"), "1"); if (ex.Contains("accounts_insert")) File.WriteAllText(Path.Combine(st, "acct.flag"), "1"); return 0; }
    if (ex.Contains("VERSION()")) { W("11.4.4-MariaDB\t" + port + "\t127.0.0.1\tOFF\tlatin1"); return 0; }
    if (ex.Contains("@@datadir")) { W(File.ReadAllText(Path.Combine(st, "datadir.txt")) + "\\"); return 0; }
    if (ex.Contains("CONCAT(user")) { W("PUBLIC@[]"); return 0; }
    if (ex.Contains("mysql.user")) { W("1"); return 0; }
    if (ex.StartsWith("CREATE DATABASE")) return 0;
    if (ex.Contains("information_schema.schemata")) { W("1"); return 0; }
    if (ex.Contains("information_schema.tables")) { W("0"); return 0; }
    if (ex.Contains("information_schema.columns")) { int i = ex.IndexOf("IN ("); W((Regex.Matches(ex.Substring(i), "'").Count / 2).ToString()); return 0; }
    if (ex.Contains("_schema_migrations")) { W("15"); return 0; }
    if (ex.Contains("WHERE tenant_id='a15a")) { bool act = ex.Contains("000000000001'"); W(rows ? ("1\t" + (act ? "active" : "trial") + "\t1\t1\t1\t1\t1\t1") : "0\tnone\t0\t0\t0\t0\t0\t0"); return 0; }
    if (ex.Contains("(SELECT COUNT(*) FROM platform_admins),")) { W((acct ? "1\t1" : "0\t0") + "\t" + (rows ? "1" : "0") + "\t" + (acct ? "1" : "0") + "\t" + (rows ? "2\t1" : "0\t0")); return 0; }
    if (ex.Contains("COUNT(*) FROM platform_admins")) { W(acct ? "1" : "0"); return 0; }
    if (ex.Contains("COUNT(*) FROM tenants")) { W(rows ? "2" : "0"); return 0; }
    W("fake-unknown-query"); return 0;
  }
}
'@
$fxFakeExe = Join-Path $fxBin 'mariadb.exe'
Add-Type -TypeDefinition $fxFakeSrc -OutputAssembly $fxFakeExe -OutputType ConsoleApplication
foreach ($fxN in @('mariadb-install-db.exe', 'mariadbd.exe', 'mariadb-admin.exe')) { Copy-Item -LiteralPath $fxFakeExe -Destination (Join-Path $fxBin $fxN) }
foreach ($fxN in @('mariadb.exe', 'mariadb-install-db.exe', 'mariadbd.exe', 'mariadb-admin.exe')) { Copy-Item -LiteralPath $fxFakeExe -Destination (Join-Path $fxBin2 $fxN) }
Write-Output ('MOCK_fake_exes=' + @(Get-ChildItem -LiteralPath $fxBin -Filter '*.exe').Count + ',' + @(Get-ChildItem -LiteralPath $fxBin2 -Filter '*.exe').Count)
Write-Output ('MOCK_bcrypt_dll_exists=' + (Test-Path -LiteralPath $BcryptDll -PathType Leaf))

# ---- 밖 경계 가림 (함수가 cmdlet 보다 먼저 잡힘) ----
$global:U15Procs = @{}
$global:U15NextId = 91000
$global:U15ExtraListen = @()
function global:Start-Process {
    param([string]$FilePath, [object[]]$ArgumentList, [string]$WorkingDirectory, [string]$RedirectStandardOutput, [string]$RedirectStandardError, [string]$WindowStyle, [switch]$PassThru)
    $global:U15NextId++
    $fxArgs = ($ArgumentList -join ' ')
    $fxName = [IO.Path]::GetFileNameWithoutExtension($FilePath)
    $fxPort = 0
    if ($fxArgs -cmatch '--port=([0-9]+)') { $fxPort = [int]$Matches[1] }
    $fxObj = [pscustomobject]@{ Id = $global:U15NextId; HasExited = $false; ProcessName = $fxName; Port = $fxPort; Exe = $FilePath; Cmd = ('"' + $FilePath + '" ' + $fxArgs) }
    $global:U15Procs[$fxObj.Id] = $fxObj
    if ($PassThru) { return $fxObj }
}
function global:Get-Process {
    param([string]$Name, [int]$Id)
    $fxFlag = Join-Path $env:U15MOCK_STATE 'shutdown.flag'
    if (Test-Path -LiteralPath $fxFlag) {
        $fxFp = [int](([IO.File]::ReadAllText($fxFlag)).Trim())
        foreach ($fxV in @($global:U15Procs.Values)) { if ($fxV.ProcessName -ceq 'mariadbd' -and $fxV.Port -eq $fxFp) { $fxV.HasExited = $true } }
        Remove-Item -LiteralPath $fxFlag -Force
    }
    if ($Id) { $fxP = $global:U15Procs[$Id]; if ($fxP -and -not $fxP.HasExited) { return $fxP } else { return $null } }
    if ($Name) { return @($global:U15Procs.Values | Where-Object { $_.ProcessName -ceq $Name -and -not $_.HasExited }) }
}
function global:Stop-Process { param([int]$Id, [switch]$Force) $fxP = $global:U15Procs[$Id]; if ($fxP) { $fxP.HasExited = $true } }
function global:Get-NetTCPConnection {
    param([string]$State, [int]$LocalPort)
    if ($LocalPort -eq 3306) { return @([pscustomobject]@{ LocalAddress = '0.0.0.0'; LocalPort = 3306; OwningProcess = 4444 }, [pscustomobject]@{ LocalAddress = '::'; LocalPort = 3306; OwningProcess = 4444 }) }
    $fxL = @($global:U15Procs.Values | Where-Object { $_.Port -eq $LocalPort -and -not $_.HasExited } | ForEach-Object { [pscustomobject]@{ LocalAddress = '127.0.0.1'; LocalPort = $LocalPort; OwningProcess = $_.Id } })
    $fxL += @($global:U15ExtraListen | Where-Object { $_.LocalPort -eq $LocalPort })
    return $fxL
}
function global:Invoke-WebRequest {
    param([string]$Uri, [string]$Method, [string]$ContentType, [string]$Body, [switch]$UseBasicParsing, [int]$TimeoutSec, [int]$MaximumRedirection)
    return [pscustomobject]@{ StatusCode = 200 }
}
function global:Get-CimInstance { param([string]$ClassName, [string]$Filter) $fxId = [int]($Filter.Split('=')[1]); $fxP = $global:U15Procs[$fxId]; if ($fxP -and -not $fxP.HasExited) { [pscustomobject]@{ Name = ($fxP.ProcessName + '.exe'); ExecutablePath = $fxP.Exe; CommandLine = $fxP.Cmd } } }
function global:Get-Service { param([string[]]$Name) [pscustomobject]@{ Name = 'MariaDB'; Status = 'Running'; StartType = 'Automatic' } }
function global:Start-Sleep { param([int]$Seconds) }

# ================= 3 : 흉내 실행 =================
$fxResults = @()
function Invoke-FxCase {
    param([string]$CaseId, [string]$Script, [hashtable]$ArgsTbl, [string]$Warn, [string]$StateDir, [string[]]$MustHave, [string]$AdminFail = '0')
    Write-Output ('### CASE ' + $CaseId + ' script=' + (Split-Path -Leaf (Split-Path -Parent $Script)) + '\' + (Split-Path -Leaf $Script) + ' warn=' + $Warn)
    $env:U15MOCK_WARN = $Warn
    $env:U15MOCK_STATE = $StateDir
    $env:U15MOCK_ADMIN_FAIL = $AdminFail
    $fxOut = @(& $Script @ArgsTbl 2>&1 | ForEach-Object { [string]$_ })
    $fxOut
    $fxMiss = @($MustHave | Where-Object { -not ($fxOut -ccontains $_) })
    $fxDone = @($fxOut | Where-Object { $_.StartsWith('DONE exit=0', [StringComparison]::Ordinal) }).Count
    $fxErrN = @($fxOut | Where-Object { $_.StartsWith('ERR ', [StringComparison]::Ordinal) }).Count
    Write-Output ('CASE_RESULT ' + $CaseId + ' lines=' + $fxOut.Count + ' done=' + $fxDone + ' err_lines=' + $fxErrN + ' expected_lines_missing=' + $fxMiss.Count + $(if ($fxMiss.Count -gt 0) { ' missing=' + ($fxMiss -join ' | ') } else { '' }))
}
function New-FxRoot {
    param([string]$Name)
    $fxR = Join-Path $MockRoot ($Name + '\R1\u15')
    $fxS = Join-Path $MockRoot ($Name + '\state')
    New-Item -ItemType Directory -Path $fxR, $fxS -Force | Out-Null
    foreach ($fxK in @('pub\tools', 'build', 'sdk')) { New-Item -ItemType Directory -Path (Join-Path $fxR $fxK) -Force | Out-Null }
    Copy-Item -LiteralPath (Join-Path $Here 'u15_test_rows.sql') -Destination (Join-Path $fxR 'pub\tools\u15_test_rows.sql')
    if (Test-Path -LiteralPath $BcryptDll -PathType Leaf) { Copy-Item -LiteralPath $BcryptDll -Destination (Join-Path $fxR 'pub\tools\BCrypt.Net-Next.dll') }
    return @($fxR, $fxS)
}
function Write-FxPost {
    param([string]$CaseId, [string]$Root)
    $fxPidF = Join-Path $Root 'run\mariadbd.pid'
    $fxAlive = 'no_pid_file'
    if (Test-Path -LiteralPath $fxPidF) { $fxPt = ([IO.File]::ReadAllText($fxPidF)).Trim(); $fxAlive = 'pid_not_number'; if ($fxPt -cmatch '^[0-9]+$') { $fxP = $global:U15Procs[[int]$fxPt]; $fxAlive = $(if ($fxP -and -not $fxP.HasExited) { 'yes' } else { 'no' }) } }
    Write-Output ('POST ' + $CaseId + ' dbdir_exists=' + (Test-Path -LiteralPath (Join-Path $Root 'db')) + ' pidfile_exists=' + (Test-Path -LiteralPath $fxPidF) + ' db_proc_alive=' + $fxAlive + ' keep_pub_build_sdk=' + (Test-Path -LiteralPath (Join-Path $Root 'pub')) + ',' + (Test-Path -LiteralPath (Join-Path $Root 'build')) + ',' + (Test-Path -LiteralPath (Join-Path $Root 'sdk')))
}

$fxOldB = Join-Path $OldDir 'u15b_db.ps1'
$fxOldD = Join-Path $OldDir 'u15d_seed.ps1'
$fxOld2B = Join-Path $OldDir2 'u15b_db.ps1'
$fxOld2D = Join-Path $OldDir2 'u15d_seed.ps1'
$fxNewB = Join-Path $Here 'u15b_db.ps1'
$fxNewD = Join-Path $Here 'u15d_seed.ps1'
$fxReset = Join-Path $Here 'u15b_reset.ps1'
$fxResetSha = (Get-FileHash -LiteralPath $fxReset -Algorithm SHA256).Hash.ToLowerInvariant()

# 차례 = 실측 PC 가 밟을 차례 그대로 : 옛 u15b HALT (시험 DB 남음) -> 되돌림 -> 고친 u15b -> u15d -> ... (u15b 는 다른 mariadbd 가 살아 있으면 B0 에서 멈추므로 한 번에 하나)
# A1 : 옛 u15b + 실물 꼴 경고 -> 실측 PC 관찰 재현 (q1 , datadir HALT , 사용자 수 칸에 경고 글자 , 시험 DB 프로세스 남음)
$fxA1 = New-FxRoot 'A1'
Invoke-FxCase 'A1_old_u15b_warn_real' $fxOldB @{ Root = $fxA1[0]; MariaBin = $fxBin } 'real' $fxA1[1] @('B3_q1_exit=0', 'B3_q1_parse=no', 'HALT=yes reason=q1', 'B3_datadir_is_u15=no', 'HALT=yes reason=datadir', 'B3_nonlocal_user_count=WARNING: option --ssl-verify-server-cert is disabled, because of an insecure passwordless login.', 'HALT_final=True', 'DONE exit=0')
Write-FxPost 'A1' $fxA1[0]
# A1x : 되돌림 없이 고친 u15b 를 바로 다시 돌리면 -> B0 에서 멈춤 (남은 시험 DB 때문)
Invoke-FxCase 'A1x_new_u15b_without_reset' $fxNewB @{ Root = $fxA1[0]; MariaBin = $fxBin } 'real' $fxA1[1] @('B0_proc_mariadbd_before=1', 'HALT=yes reason=mariadbd_already_running', 'HALT=yes reason=port_busy', 'HALT=yes reason=dbdir_exists', 'HALT_final=True', 'DONE exit=0')
# R1 : 되돌림 정상 길 (A1 이 남긴 상태 = 실측 PC 지금 상태 꼴 , 자기 sha 맞음)
Invoke-FxCase 'R1_reset_ok_after_old_halt' $fxReset @{ Root = $fxA1[0]; MariaBin = $fxBin; ExpectSelfSha = $fxResetSha; MockMode = $true } 'real' $fxA1[1] @('R0_self_sha_match=yes', 'R1_3306_listen_count=2', 'R1_port_listen_count=1', 'R1_dbdir_exists=yes', 'R1_pidfile_exists=yes', 'R1_keep=pub:yes,build:yes,sdk:yes,dl:no,src:no,repo:no', 'R2_state=own', 'R2_port_other_owner_count=0', 'R2_port_nonloopback_count=0', 'R3_admin_shutdown_exit=0', 'R3_admin_stdout_lines=0 stderr_lines=0 first=none', 'R3_db_gone_after_sec=1', 'R4_port_listen_after=0', 'R5_dbdir_removed=yes', 'R5_pidfile_removed=yes', 'R6_3306_same=yes', 'R6_svc_same=yes', 'R6_keep=pub:yes,build:yes,sdk:yes,dl:no,src:no,repo:no', 'R6_keep_same=yes', 'R6_dbdir_exists=no', 'R6_pidfile_exists=no', 'R6_port_listen_count=0', 'R6_proc_mariadbd_count=0', 'HALT_final=False reasons=none', 'DONE exit=0 code=OK')
Write-FxPost 'R1' $fxA1[0]
# R2 : 다시 돌림 = pid 파일 없음 -> HALT , 지우기 0
Invoke-FxCase 'R2_reset_again_no_pid_file' $fxReset @{ Root = $fxA1[0]; MariaBin = $fxBin; MockMode = $true } 'real' $fxA1[1] @('R0_self_sha_match=not_given', 'HALT=yes reason=no_pid_file', 'R5_remove=skipped', 'R6_keep_same=yes', 'DONE exit=0 code=HALT')
# A2 : 되돌린 같은 Root 에서 고친 u15b + 실물 꼴 (옵션이 경고를 없앰) -> 끝까지
Invoke-FxCase 'A2_new_u15b_warn_real_after_reset' $fxNewB @{ Root = $fxA1[0]; MariaBin = $fxBin } 'real' $fxA1[1] @('B0_proc_mariadbd_before=0', 'B0_port_listen_before=0', 'B0_3306_listen_count=2', 'B0_dbdir_exists_before=False', 'B3_q1_exit=0', 'B3_q1_stderr_lines=0 first=none', 'B3_q1_stdout_lines=1', 'B3_version=11.4.4-MariaDB', 'B3_port=3317', 'B3_skip_networking=OFF', 'B3_datadir_is_u15=yes', 'B3_nonlocal_user_count=1', 'B3_nonlocal_users=PUBLIC@[]', 'B3_create_db_exit=0', 'B3_db_exists=1', 'B3_db_table_count=0', 'B9_3306_same_as_B0=yes', 'B9_client_stderr_lines_total=0 first_words=none', 'ERR_count=0', 'HALT_final=False', 'DONE exit=0')
# A4 : 옛 u15d + 실물 꼴 경고 -> 같은 꼴로 멈춤 재현 (A2 의 시험 DB 위 , 쓰기 전 D0 에서 멈춤)
Invoke-FxCase 'A4_old_u15d_warn_real' $fxOldD @{ Root = $fxA1[0]; MariaBin = $fxBin; SecretDir = (Join-Path $MockRoot 'A1\secret_old') } 'real' $fxA1[1] @('D0_schema_migrations_rows=WARNING: option --ssl-verify-server-cert is disabled, because of an insecure passwordless login.', 'HALT=yes reason=db_not_empty', 'HALT_final=True', 'DONE exit=0')
# A5b : 고친 u15d + 실물 꼴 (A2 의 시험 DB 위 , 끝까지)
Invoke-FxCase 'A5b_new_u15d_warn_real' $fxNewD @{ Root = $fxA1[0]; MariaBin = $fxBin; SecretDir = (Join-Path $MockRoot 'A1\secret') } 'real' $fxA1[1] @('D0_schema_migrations_rows=15', 'D0_platform_admins_rows=0', 'D1_columns_found=69', 'D2_rows_sql_exit=0', 'D2_rows_sql_out_lines=0', 'D3_accounts_sql_exit=0', 'D4_accounts platform_admins=1 super_admin_active=1 resellers=1 reseller_accounts_active=1 tenants_total=2 tenants_trial=1', 'D9_client_stderr_lines_total=0 first_words=none', 'HALT_final=False', 'DONE exit=0')
# R3 : admin shutdown 실패 -> 같은 pid 재확인 뒤 그 pid 만 강제 (A2 의 시험 DB)
Invoke-FxCase 'R3_reset_admin_fail_forced' $fxReset @{ Root = $fxA1[0]; MariaBin = $fxBin; MockMode = $true } 'real' $fxA1[1] @('R2_state=own', 'R3_admin_shutdown_exit=1', 'R3_admin_stdout_lines=0 stderr_lines=1 first=fake-admin:', 'R3_state_before_force=own', 'R3_db_forced=yes gone=True', 'R5_dbdir_removed=yes', 'R5_pidfile_removed=yes', 'R6_keep_same=yes', 'DONE exit=0 code=OK') '1'
Write-FxPost 'R3' $fxA1[0]
# A3 : 고친 u15b + 늘 경고 (옵션이 안 먹는 클라이언트라도 나눠 받기로 끝까지)
$fxA3 = New-FxRoot 'A3'
Invoke-FxCase 'A3_new_u15b_warn_always' $fxNewB @{ Root = $fxA3[0]; MariaBin = $fxBin } 'always' $fxA3[1] @('B3_q1_stderr_lines=1 first=WARNING:', 'B3_q1_stdout_lines=1', 'B3_version=11.4.4-MariaDB', 'B3_port=3317', 'B3_skip_networking=OFF', 'B3_datadir_is_u15=yes', 'B3_nonlocal_user_count=1', 'B3_nonlocal_users=PUBLIC@[]', 'B3_create_db_exit=0', 'B3_db_exists=1', 'B3_db_table_count=0', 'B9_client_stderr_lines_total=7 first_words=WARNING:', 'HALT_final=False', 'DONE exit=0')
# A5 : 고친 u15d + 늘 경고 (A3 의 시험 DB 위 , 끝까지)
Invoke-FxCase 'A5_new_u15d_warn_always' $fxNewD @{ Root = $fxA3[0]; MariaBin = $fxBin; SecretDir = (Join-Path $MockRoot 'A3\secret') } 'always' $fxA3[1] @('D0_schema_migrations_rows=15', 'D0_platform_admins_rows=0', 'D1_columns_expected=69', 'D1_columns_found=69', 'D2_rows_sql_exit=0', 'D2_rows_sql_out_lines=0', 'D3_accounts_sql_exit=0', 'D4_ACT01 tenants=1 status=active devices=1 etax=1 rewards=1 serial_attempts=1 payments=1 signups=1', 'D4_accounts platform_admins=1 super_admin_active=1 resellers=1 reseller_accounts_active=1 tenants_total=2 tenants_trial=1', 'D5_admin_login_code=200', 'HALT_final=False', 'DONE exit=0')
# R1b : 되돌림 + 늘 경고 (admin stderr 를 나눠 셈)
Invoke-FxCase 'R1b_reset_ok_warn_always' $fxReset @{ Root = $fxA3[0]; MariaBin = $fxBin; MockMode = $true } 'always' $fxA3[1] @('R2_state=own', 'R3_admin_shutdown_exit=0', 'R3_admin_stdout_lines=0 stderr_lines=1 first=WARNING:', 'R3_db_gone_after_sec=1', 'R5_dbdir_removed=yes', 'DONE exit=0 code=OK')
Write-FxPost 'R1b' $fxA3[0]
# R4 ~ R8 : 멈춤 길 (C : 새 시험 DB 하나를 띄워 두고 조건만 바꿈) - 끄기 0 , 지우기 0 이어야 함
$fxRc = New-FxRoot 'C'
Invoke-FxCase 'C0_new_u15b_for_halt_cases' $fxNewB @{ Root = $fxRc[0]; MariaBin = $fxBin } 'real' $fxRc[1] @('HALT_final=False', 'DONE exit=0')
Invoke-FxCase 'R4_reset_exe_differs' $fxReset @{ Root = $fxRc[0]; MariaBin = $fxBin2; MockMode = $true } 'real' $fxRc[1] @('R2_state=exe_differs', 'R2_exe_case_only_diff=no', 'HALT=yes reason=not_own_db_exe_differs', 'R5_remove=skipped', 'DONE exit=0 code=HALT')
Write-FxPost 'R4' $fxRc[0]
$fxCPid = [int](([IO.File]::ReadAllText((Join-Path $fxRc[0] 'run\mariadbd.pid'))).Trim())
$fxCSaveCmd = $global:U15Procs[$fxCPid].Cmd
$global:U15Procs[$fxCPid].Cmd = ('"' + $global:U15Procs[$fxCPid].Exe + '" --datadir=D:\other\data --port=3317')
Invoke-FxCase 'R5_reset_cmdline_differs' $fxReset @{ Root = $fxRc[0]; MariaBin = $fxBin; MockMode = $true } 'real' $fxRc[1] @('R2_state=cmdline_differs', 'HALT=yes reason=not_own_db_cmdline_differs', 'R5_remove=skipped', 'DONE exit=0 code=HALT')
Write-FxPost 'R5' $fxRc[0]
$global:U15Procs[$fxCPid].Cmd = $fxCSaveCmd
$global:U15ExtraListen = @([pscustomobject]@{ LocalAddress = '127.0.0.1'; LocalPort = 3317; OwningProcess = 4545 })
Invoke-FxCase 'R6_reset_port_other_owner' $fxReset @{ Root = $fxRc[0]; MariaBin = $fxBin; MockMode = $true } 'real' $fxRc[1] @('R2_state=own', 'R2_port_other_owner_count=1', 'HALT=yes reason=port_listened_by_other_process', 'R5_remove=skipped', 'DONE exit=0 code=HALT')
Write-FxPost 'R6' $fxRc[0]
$global:U15ExtraListen = @()
Invoke-FxCase 'R7_reset_self_sha_wrong' $fxReset @{ Root = $fxRc[0]; MariaBin = $fxBin; ExpectSelfSha = ('0' * 64); MockMode = $true } 'real' $fxRc[1] @('R0_self_sha_match=no', 'HALT=yes reason=self_sha', 'R5_remove=skipped', 'DONE exit=0 code=HALT')
Write-FxPost 'R7' $fxRc[0]
$global:U15Procs[$fxCPid].HasExited = $true
Invoke-FxCase 'R8_reset_pid_gone' $fxReset @{ Root = $fxRc[0]; MariaBin = $fxBin; MockMode = $true } 'real' $fxRc[1] @('R2_state=gone', 'HALT=yes reason=not_own_db_gone', 'R5_remove=skipped', 'DONE exit=0 code=HALT')
Write-FxPost 'R8' $fxRc[0]
[IO.File]::WriteAllText((Join-Path $fxRc[0] 'run\mariadbd.pid'), 'abc')
Invoke-FxCase 'R9_reset_pid_not_number' $fxReset @{ Root = $fxRc[0]; MariaBin = $fxBin; MockMode = $true } 'real' $fxRc[1] @('HALT=yes reason=pid_file_not_number', 'R5_remove=skipped', 'DONE exit=0 code=HALT')
Write-FxPost 'R9' $fxRc[0]
# R10 : 흉내 모드인데 Root = 실측 PC 경로 -> 가드 HALT (이 PC 의 C:\R1 은 읽기만)
Invoke-FxCase 'R10_reset_mock_guard' $fxReset @{ Root = 'C:\R1\u15'; MariaBin = $fxBin; MockMode = $true } 'real' $fxRc[1] @('HALT=yes reason=mock_root_not_under_temp', 'R5_remove=skipped', 'DONE exit=0 code=HALT')
# ---- 고침2 E : 실측 PC 둘째 실행이 밟은 길 = 앞 판 1c4fb232 (u15b eab656dd) + 실물 꼴 (옵션으로 경고 0 , --raw 없으면 값 escape) ----
# E1 : 실측 PC 둘째 실행 재현 (stderr 0 , stdout 1 줄 , q1 parse no , datadir 거짓 no , 시험 DB 남음)
$fxE = New-FxRoot 'E'
Invoke-FxCase 'E1_old2_u15b_eab656dd_warn_real' $fxOld2B @{ Root = $fxE[0]; MariaBin = $fxBin } 'real' $fxE[1] @('B0_3306_listen_addrs=::,0.0.0.0', 'B2_listen_after_sec=1', 'B2_listen_addr=127.0.0.1', 'B3_q1_exit=0', 'B3_q1_stderr_lines=0 first=none', 'B3_q1_stdout_lines=1', 'B3_q1_parse=no', 'HALT=yes reason=q1', 'B3_datadir_is_u15=no', 'HALT=yes reason=datadir', 'B3_nonlocal_user_count=1', 'B9_3306_same_as_B0=yes', 'B9_client_stderr_lines_total=0 first_words=none', 'ERR_count=0', 'HALT_final=True', 'DONE exit=0')
Write-FxPost 'E1' $fxE[0]
# E2 : 되돌림 (u15b_reset 그대로 , 자기 sha) -> code=OK
Invoke-FxCase 'E2_reset_ok_after_old2_halt' $fxReset @{ Root = $fxE[0]; MariaBin = $fxBin; ExpectSelfSha = $fxResetSha; MockMode = $true } 'real' $fxE[1] @('R0_self_sha_match=yes', 'R2_state=own', 'R3_admin_shutdown_exit=0', 'R4_port_listen_after=0', 'R5_dbdir_removed=yes', 'R5_pidfile_removed=yes', 'R6_3306_same=yes', 'R6_keep_same=yes', 'HALT_final=False reasons=none', 'DONE exit=0 code=OK')
Write-FxPost 'E2' $fxE[0]
# E3 : 새 판 u15b (--raw) + 실물 꼴 -> 끝까지
Invoke-FxCase 'E3_new_u15b_raw_warn_real_after_reset' $fxNewB @{ Root = $fxE[0]; MariaBin = $fxBin } 'real' $fxE[1] @('B0_proc_mariadbd_before=0', 'B0_dbdir_exists_before=False', 'B3_q1_exit=0', 'B3_q1_stderr_lines=0 first=none', 'B3_q1_stdout_lines=1', 'B3_version=11.4.4-MariaDB', 'B3_port=3317', 'B3_bind_address=127.0.0.1', 'B3_skip_networking=OFF', 'B3_charset_server=latin1', 'B3_datadir_is_u15=yes', 'B3_nonlocal_user_count=1', 'B3_nonlocal_users=PUBLIC@[]', 'B3_create_db_exit=0', 'B3_db_exists=1', 'B3_db_table_count=0', 'B9_3306_same_as_B0=yes', 'B9_client_stderr_lines_total=0 first_words=none', 'ERR_count=0', 'HALT_final=False', 'DONE exit=0')
# E4 : 앞 판 u15d (8435c574) + 실물 꼴 -> D4 두 줄 parse_no 인데 HALT 0 (조용히 지나가는 꼴 재현)
Invoke-FxCase 'E4_old2_u15d_8435c574_warn_real' $fxOld2D @{ Root = $fxE[0]; MariaBin = $fxBin; SecretDir = (Join-Path $MockRoot 'E\secret_old2') } 'real' $fxE[1] @('D0_schema_migrations_rows=15', 'D2_rows_sql_exit=0', 'D3_accounts_sql_exit=0', 'D4_ACT01=parse_no', 'D4_TRL01=parse_no', 'D9_client_stderr_lines_total=0 first_words=none', 'HALT_final=False', 'DONE exit=0')
# E5 : 되돌림 -> code=OK
Invoke-FxCase 'E5_reset_ok_after_e4' $fxReset @{ Root = $fxE[0]; MariaBin = $fxBin; ExpectSelfSha = $fxResetSha; MockMode = $true } 'real' $fxE[1] @('R0_self_sha_match=yes', 'R2_state=own', 'R5_dbdir_removed=yes', 'R5_pidfile_removed=yes', 'R6_keep_same=yes', 'DONE exit=0 code=OK')
Write-FxPost 'E5' $fxE[0]

foreach ($fxF in @('Start-Process', 'Get-Process', 'Stop-Process', 'Get-NetTCPConnection', 'Invoke-WebRequest', 'Get-CimInstance', 'Get-Service', 'Start-Sleep')) { Remove-Item -LiteralPath ('function:' + $fxF) -ErrorAction SilentlyContinue }
Remove-Item -LiteralPath 'env:U15MOCK_WARN', 'env:U15MOCK_STATE', 'env:U15MOCK_ADMIN_FAIL' -ErrorAction SilentlyContinue
Write-Output 'MOCK_DONE'
