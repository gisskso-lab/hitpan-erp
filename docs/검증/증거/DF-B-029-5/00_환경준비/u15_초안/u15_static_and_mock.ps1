# u15_static_and_mock.ps1 - 개발 PC 에서만 : u15 덩어리 정적 점검 + 가짜 명령 흉내 실행 1 회
# 실 mariadbd , mariadb , dotnet 실행 0 , 네트워크 0 , DB 접속 0 . 밖 경계(프로세스 , 포트 , HTTP , 서비스 , CIM)는 함수로 가리고
# MariaDB 실행 파일은 흉내 exe (Add-Type 로 만든 콘솔 프로그램) 로 바꿔 흐름 , 출력 꼴만 본다 . u15a 는 실제 zip 으로 실제 대조 (파일 일만)
param(
    [string]$Here = $PSScriptRoot,
    [string]$Zip = '',
    [string]$MockRoot = ''
)
$ErrorActionPreference = 'Continue'
if (-not $MockRoot) { $MockRoot = Join-Path (Split-Path -Parent $Here) 'u15_mock' }
$smChunks = @('u15_0_make_bundle.ps1', 'u15a_receive.ps1', 'u15b_db.ps1', 'u15c_apps.ps1', 'u15d_seed.ps1', 'u15e_teardown.ps1')

# ================= 1 : 정적 점검 =================
Write-Output '### STATIC'
$smStaticBad = 0
foreach ($smC in $smChunks) {
    $smPath = Join-Path $Here $smC
    $smTok = $null
    $smErr = $null
    $smAst = [System.Management.Automation.Language.Parser]::ParseFile($smPath, [ref]$smTok, [ref]$smErr)
    $smVars = @($smAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.VariableExpressionAst] }, $true) | ForEach-Object { $_.VariablePath.UserPath })
    $smCase = @($smVars | Group-Object -Property { $_.ToLowerInvariant() } | Where-Object { @($_.Group | Sort-Object -Unique -CaseSensitive).Count -gt 1 } | ForEach-Object { (@($_.Group | Sort-Object -Unique -CaseSensitive) -join '/') })
    $smMatchOps = @($smTok | Where-Object { @('Imatch', 'Inotmatch', 'Ireplace', 'Isplit') -contains [string]$_.Kind }).Count
    $smEmptyCatch = @($smAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.CatchClauseAst] }, $true) | Where-Object { $_.Body.Statements.Count -eq 0 }).Count
    $smExit = @($smAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.ExitStatementAst] }, $true)).Count
    $smRaw = [IO.File]::ReadAllBytes($smPath)
    $smBom = ($smRaw.Length -ge 3 -and $smRaw[0] -eq 0xEF -and $smRaw[1] -eq 0xBB -and $smRaw[2] -eq 0xBF)
    $smCr = @($smRaw | Where-Object { $_ -eq 13 }).Count
    $smText = [Text.Encoding]::UTF8.GetString($smRaw)
    $smEsc = ([regex]::Matches($smText, '\\u[0-9A-Fa-f]{4}')).Count
    $smCred = ([regex]::Matches($smText, '(?i)(pwd|password)\s*=')).Count
    $smSha = (Get-FileHash -LiteralPath $smPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $smLines = ($smText.Split("`n")).Count - 1
    Write-Output ('S ' + $smC + ' parse_err=' + $smErr.Count + ' case_dup=' + $smCase.Count + ' imatch_ops=' + $smMatchOps + ' empty_catch=' + $smEmptyCatch + ' exit=' + $smExit + ' bom=' + $smBom + ' cr=' + $smCr + ' uesc=' + $smEsc + ' cred_shape=' + $smCred + ' lines=' + $smLines + ' sha256=' + $smSha)
    if ($smCase.Count -gt 0) { Write-Output ('S ' + $smC + ' case_dup_names=' + ($smCase -join ',')) }
    foreach ($smE in $smErr) { Write-Output ('S ' + $smC + ' parse_msg=' + $smE.Message + ' line=' + $smE.Extent.StartLineNumber) }
    $smStaticBad += $smErr.Count + $smCase.Count + $smMatchOps + $smEmptyCatch + $smExit + $smEsc + $smCred + [int](-not $smBom) + $smCr
}
Write-Output ('STATIC_bad_total=' + $smStaticBad)

# ================= 2 : 흉내 준비 =================
Write-Output '### MOCK_SETUP'
if (Test-Path -LiteralPath $MockRoot) { Remove-Item -LiteralPath $MockRoot -Recurse -Force }
$smBin = Join-Path $MockRoot 'bin'
$smState = Join-Path $MockRoot 'state'
$smR1 = Join-Path $MockRoot 'R1\u15'
New-Item -ItemType Directory -Path $smBin, $smState, (Join-Path $smR1 'in') -Force | Out-Null
$env:U15MOCK_STATE = $smState
$smFakeSrc = @'
using System; using System.IO; using System.Text.RegularExpressions;
public static class U15Fake {
  public static int Main(string[] a) {
    string me = Path.GetFileNameWithoutExtension(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName).ToLowerInvariant();
    string st = Environment.GetEnvironmentVariable("U15MOCK_STATE");
    File.AppendAllText(Path.Combine(st, "calls.log"), me + " " + string.Join(" | ", a) + "\n");
    string ex = null, dd = null, port = "3317";
    foreach (var x in a) { if (x.StartsWith("--execute=")) ex = x.Substring(10); if (x.StartsWith("--datadir=")) dd = x.Substring(10); if (x.StartsWith("--port=")) port = x.Substring(7); }
    if (me.Contains("install-db")) { Directory.CreateDirectory(dd); File.WriteAllText(Path.Combine(dd, "my.ini"), "[mysqld]\ndatadir=" + dd + "\nport=" + port + "\n[client]\nport=" + port + "\n"); File.WriteAllText(Path.Combine(st, "datadir.txt"), dd); Console.WriteLine("fake install ok"); return 0; }
    if (me.Contains("admin")) { return 0; }
    if (ex == null) return 0;
    bool rows = File.Exists(Path.Combine(st, "rows.flag")), acct = File.Exists(Path.Combine(st, "acct.flag"));
    if (ex.StartsWith("source ")) { if (ex.Contains("u15_test_rows")) File.WriteAllText(Path.Combine(st, "rows.flag"), "1"); if (ex.Contains("accounts_insert")) File.WriteAllText(Path.Combine(st, "acct.flag"), "1"); return 0; }
    if (ex.Contains("VERSION()")) { Console.WriteLine("11.4.4-MariaDB\t" + port + "\t127.0.0.1\t0\tutf8mb4"); return 0; }
    if (ex.Contains("@@datadir")) { Console.WriteLine(File.ReadAllText(Path.Combine(st, "datadir.txt")) + "\\"); return 0; }
    if (ex.Contains("mysql.user")) { Console.WriteLine("0"); return 0; }
    if (ex.StartsWith("CREATE DATABASE")) return 0;
    if (ex.Contains("information_schema.schemata")) { Console.WriteLine("1"); return 0; }
    if (ex.Contains("information_schema.tables")) { Console.WriteLine("0"); return 0; }
    if (ex.Contains("information_schema.columns")) { int i = ex.IndexOf("IN ("); Console.WriteLine(Regex.Matches(ex.Substring(i), "'").Count / 2); return 0; }
    if (ex.Contains("_schema_migrations")) { Console.WriteLine("15"); return 0; }
    if (ex.Contains("WHERE tenant_id='a15a")) { bool act = ex.Contains("000000000001'"); Console.WriteLine(rows ? ("1\t" + (act ? "active" : "trial") + "\t1\t1\t1\t1\t1\t1") : "0\tnone\t0\t0\t0\t0\t0\t0"); return 0; }
    if (ex.Contains("(SELECT COUNT(*) FROM platform_admins),")) { Console.WriteLine((acct ? "1\t1" : "0\t0") + "\t" + (rows ? "1" : "0") + "\t" + (acct ? "1" : "0") + "\t" + (rows ? "2\t1" : "0\t0")); return 0; }
    if (ex.Contains("COUNT(*) FROM platform_admins")) { Console.WriteLine(acct ? "1" : "0"); return 0; }
    if (ex.Contains("COUNT(*) FROM tenants")) { Console.WriteLine(rows ? "2" : "0"); return 0; }
    Console.WriteLine("fake-unknown-query"); return 0;
  }
}
'@
$smFakeExe = Join-Path $smBin 'mariadb.exe'
Add-Type -TypeDefinition $smFakeSrc -OutputAssembly $smFakeExe -OutputType ConsoleApplication
foreach ($smN in @('mariadb-install-db.exe', 'mariadbd.exe', 'mariadb-admin.exe')) { Copy-Item -LiteralPath $smFakeExe -Destination (Join-Path $smBin $smN) }
Write-Output ('MOCK_fake_exes=' + @(Get-ChildItem -LiteralPath $smBin -Filter '*.exe').Count)

# ---- 밖 경계 가림 (함수가 cmdlet 보다 먼저 잡힘) ----
$global:U15Procs = @{}
$global:U15NextId = 91000
function global:Start-Process {
    param([string]$FilePath, [object[]]$ArgumentList, [string]$WorkingDirectory, [string]$RedirectStandardOutput, [string]$RedirectStandardError, [string]$WindowStyle, [switch]$PassThru)
    $global:U15NextId++
    $smArgs = ($ArgumentList -join ' ')
    $smName = [IO.Path]::GetFileNameWithoutExtension($FilePath)
    $smPort = 0
    if ($smArgs -cmatch '--port=([0-9]+)') { $smPort = [int]$Matches[1] }
    if ($smArgs -cmatch 'http://127\.0\.0\.1:([0-9]+)') { $smPort = [int]$Matches[1] }
    $smObj = [pscustomobject]@{ Id = $global:U15NextId; HasExited = $false; ProcessName = $smName; Port = $smPort; Cmd = ($FilePath + ' ' + $smArgs) }
    $global:U15Procs[$smObj.Id] = $smObj
    if ($RedirectStandardOutput) {
        $smLog = @('info: HitPan.Backoffice.Startup[0]', '      BoGuard registered all')
        if ($smArgs -like '*Backoffice.API.dll*') {
            foreach ($smS in @('00_backoffice_core', '10_backoffice_payment', '11_backoffice_payment_z3_approved_at', '20_backoffice_telemetry', '30_backoffice_tenants_extra_accounts', '31_backoffice_z2_landing_signups_tenant_fk', '32_backoffice_s2_owner', '40_backoffice_cs', '41_backoffice_cs_kb', '42_backoffice_cs_stages', '43_backoffice_promotion_legacy_align', '44_backoffice_pricing_plan_columns', '45_backoffice_cs_outbound_retention', '46_backoffice_email_send_history', '90_seed_permissions')) { $smLog += ('info: HitPan.Backoffice.API.Services.SchemaMigrator[0]'); $smLog += ('      [SchemaMigrator] applied ' + $smS + '.sql') }
            $smLog += 'warn: HitPan.Backoffice.API.Services.SchemaMigrator[0]'
            $smLog += '      [SchemaMigrator] 91_seed_admin.sql env missing - file passed over'
        }
        $smLog += 'warn: Microsoft.AspNetCore.HttpsPolicy.HttpsRedirectionMiddleware[3]'
        [IO.File]::WriteAllLines($RedirectStandardOutput, $smLog)
        [IO.File]::WriteAllText($RedirectStandardError, '')
    }
    if ($PassThru) { return $smObj }
}
function global:Get-Process {
    param([string]$Name, [int]$Id)
    if ($Id) { $smP = $global:U15Procs[$Id]; if ($smP -and -not $smP.HasExited) { return $smP } else { return $null } }
    if ($Name) { return @($global:U15Procs.Values | Where-Object { $_.ProcessName -ceq $Name -and -not $_.HasExited }) }
}
function global:Stop-Process { param([int]$Id, [switch]$Force) $smP = $global:U15Procs[$Id]; if ($smP) { $smP.HasExited = $true } }
function global:Get-NetTCPConnection {
    param([string]$State, [int]$LocalPort)
    if ($LocalPort -eq 3306) { return [pscustomobject]@{ LocalAddress = '0.0.0.0'; LocalPort = 3306; OwningProcess = 4444 } }
    @($global:U15Procs.Values | Where-Object { $_.Port -eq $LocalPort -and -not $_.HasExited } | ForEach-Object { [pscustomobject]@{ LocalAddress = '127.0.0.1'; LocalPort = $LocalPort; OwningProcess = $_.Id } })
}
function global:Invoke-WebRequest {
    param([string]$Uri, [string]$Method, [string]$ContentType, [string]$Body, [switch]$UseBasicParsing, [int]$TimeoutSec, [int]$MaximumRedirection)
    if ($Uri -like '*/admin/tenants') { return [pscustomobject]@{ StatusCode = 302 } }
    return [pscustomobject]@{ StatusCode = 200 }
}
function global:Get-CimInstance { param([string]$ClassName, [string]$Filter) $smId = [int]($Filter.Split('=')[1]); $smP = $global:U15Procs[$smId]; if ($smP) { [pscustomobject]@{ CommandLine = $smP.Cmd } } }
function global:Get-Service { param([string[]]$Name) [pscustomobject]@{ Name = 'MariaDB'; Status = 'Running'; StartType = 'Automatic' } }
function global:Start-Sleep { param([int]$Seconds) }

# ================= 3 : 흉내 실행 (차례 a -> b -> c -> d -> e) =================
if (-not $Zip) { $Zip = Join-Path (Split-Path -Parent $Here) 'u15_bundle_run1\u15_bundle_355837e9.zip' }
Copy-Item -LiteralPath $Zip -Destination (Join-Path $smR1 'in')
$smSecret = Join-Path $MockRoot 'secret'
$smRuns = @(
    @{ C = 'u15a_receive.ps1'; A = @{ Root = $smR1; BundleZip = (Join-Path (Join-Path $smR1 'in') (Split-Path -Leaf $Zip)) } },
    @{ C = 'u15b_db.ps1'; A = @{ Root = $smR1; MariaBin = $smBin } },
    @{ C = 'u15c_apps.ps1'; A = @{ Root = $smR1 } },
    @{ C = 'u15d_seed.ps1'; A = @{ Root = $smR1; MariaBin = $smBin; SecretDir = $smSecret } },
    @{ C = 'u15e_teardown.ps1'; A = @{ Root = $smR1; MariaBin = $smBin; SecretDir = $smSecret } }
)
$smMockErr = 0
$smMockHalt = 0
foreach ($smRun in $smRuns) {
    Write-Output ('### MOCK ' + $smRun.C)
    $smArgsTbl = $smRun.A
    $smOut = @(& (Join-Path $Here $smRun.C) @smArgsTbl 2>&1 | ForEach-Object { [string]$_ })
    $smOut
    $smMockErr += @($smOut | Where-Object { $_ -like 'ERR *' }).Count
    $smMockHalt += @($smOut | Where-Object { $_ -like 'HALT=yes*' }).Count
    $smDone = @($smOut | Where-Object { $_ -ceq 'DONE exit=0' }).Count
    Write-Output ('MOCK_' + $smRun.C + '_lines=' + $smOut.Count + ' done=' + $smDone)
}
Write-Output ('### MOCK_calls_log_lines=' + @(Get-Content -LiteralPath (Join-Path $smState 'calls.log')).Count)
Write-Output ('MOCK_secret_dir_left=' + (Test-Path -LiteralPath $smSecret))
Write-Output ('MOCK_ERR_total=' + $smMockErr)
Write-Output ('MOCK_HALT_total=' + $smMockHalt)
foreach ($smF in @('Start-Process', 'Get-Process', 'Stop-Process', 'Get-NetTCPConnection', 'Invoke-WebRequest', 'Get-CimInstance', 'Get-Service', 'Start-Sleep')) { Remove-Item -LiteralPath ('function:' + $smF) -ErrorAction SilentlyContinue }
Write-Output 'MOCK_DONE'
