# u15ap_static_and_mock.ps1 - 개발 PC 에서만 : 덩어리 ①′ (u15a_prime_build.ps1) , u15a_receive_v2.ps1 정적 점검 + 흉내 실행
# 옛 u15_static_and_mock.ps1 꼴을 따름 (그 파일은 그대로 둠) . 실 C:\R1 쓰기 0 , 실 SDK 다운로드 0 , 3306 , DB 접속 0
# 흉내 : SDK zip = 가짜 dotnet.exe (Add-Type 콘솔 · --version 만 8.0.428 로 답하고 나머지는 이 PC 의 실제 dotnet 으로 넘김) 를 담은 작은 zip ,
#        받기 = curl 의 file:/// 주소 , 원본 = 이 PC worktree (길 A) · 로컬 경로 fetch (길 B) · 가짜 GitHub zip (길 C) ,
#        NuGet 복원 = api.nuget.org 실제 (개발 PC 스크래치 아래 꾸러미 폴더) , publish = 실제 (이 PC SDK)
param(
    [string]$Here = $PSScriptRoot,
    [string]$Repo = '',
    [string]$MockRoot = '',
    [switch]$StaticOnly
)
$ErrorActionPreference = 'Continue'
if (-not $Repo) { $Repo = (Resolve-Path (Join-Path $Here '..\..\..\..\..\..')).Path }
if (-not $MockRoot) { $MockRoot = Join-Path $env:TEMP 'claude\s\852571715505\scratchpad\u15ap_mock' }
$apChunks = @('u15a_prime_build.ps1', 'u15a_receive_v2.ps1', 'u15ap_static_and_mock.ps1')
$apSha = '355837e90ecad72aca83ec68d50a646422c9f3e4'

# ================= 1 : 정적 점검 =================
Write-Output '### STATIC'
$apStaticBad = 0
foreach ($apC in $apChunks) {
    $apPath = Join-Path $Here $apC
    $apTok = $null
    $apErr = $null
    $apAst = [System.Management.Automation.Language.Parser]::ParseFile($apPath, [ref]$apTok, [ref]$apErr)
    $apVars = @($apAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.VariableExpressionAst] }, $true) | ForEach-Object { $_.VariablePath.UserPath })
    $apCase = @($apVars | Group-Object -Property { $_.ToLowerInvariant() } | Where-Object { @($_.Group | Sort-Object -Unique -CaseSensitive).Count -gt 1 } | ForEach-Object { (@($_.Group | Sort-Object -Unique -CaseSensitive) -join '/') })
    $apMatchOps = @($apTok | Where-Object { @('Imatch', 'Inotmatch', 'Ireplace', 'Isplit', 'Icontains', 'Inotcontains', 'Iin', 'Inotin') -contains [string]$_.Kind }).Count
    $apEmptyCatch = @($apAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.CatchClauseAst] }, $true) | Where-Object { $_.Body.Statements.Count -eq 0 }).Count
    $apExit = @($apAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.ExitStatementAst] }, $true)).Count
    $apRaw = [IO.File]::ReadAllBytes($apPath)
    $apBom = ($apRaw.Length -ge 3 -and $apRaw[0] -eq 0xEF -and $apRaw[1] -eq 0xBB -and $apRaw[2] -eq 0xBF)
    $apCr = @($apRaw | Where-Object { $_ -eq 13 }).Count
    $apText = [Text.Encoding]::UTF8.GetString($apRaw)
    $apEsc = ([regex]::Matches($apText, '\\u[0-9A-Fa-f]{4}')).Count
    $apCred = ([regex]::Matches($apText, '(?i)(pwd|password)\s*=')).Count
    $apStopWord = ([regex]::Matches($apText, ('ST' + 'OP'))).Count
    $apAmp = ([regex]::Matches($apText, '\s&&\s|\?\?')).Count
    $apFileSha = (Get-FileHash -LiteralPath $apPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $apLines = ($apText.Split("`n")).Count - 1
    Write-Output ('S ' + $apC + ' parse_err=' + $apErr.Count + ' case_dup=' + $apCase.Count + ' i_ops=' + $apMatchOps + ' empty_catch=' + $apEmptyCatch + ' exit=' + $apExit + ' bom=' + $apBom + ' cr=' + $apCr + ' uesc=' + $apEsc + ' cred_shape=' + $apCred + ' STOP_word=' + $apStopWord + ' ps7_ops=' + $apAmp + ' lines=' + $apLines + ' sha256=' + $apFileSha)
    if ($apCase.Count -gt 0) { Write-Output ('S ' + $apC + ' case_dup_names=' + ($apCase -join ',')) }
    foreach ($apE in $apErr) { Write-Output ('S ' + $apC + ' parse_msg=' + $apE.Message + ' line=' + $apE.Extent.StartLineNumber) }
    if ($apC -cne 'u15ap_static_and_mock.ps1') { $apStaticBad += $apErr.Count + $apCase.Count + $apEmptyCatch + $apExit + $apEsc + $apCred + [int](-not $apBom) + $apCr + $apStopWord + $apAmp + $apMatchOps } else { $apStaticBad += $apErr.Count + $apCase.Count + $apEmptyCatch + $apExit + [int](-not $apBom) + $apCr }
}
# 상수 대조 : SDK SHA512 = 공식 releases.json (개발 PC 가 받은 사본) 과 글자 대조
$apRel = Join-Path (Split-Path -Parent $MockRoot) 'u15p_meta\releases-8.0.json'
if (Test-Path -LiteralPath $apRel) {
    $apJ = [IO.File]::ReadAllText($apRel, [Text.Encoding]::UTF8) | ConvertFrom-Json
    $apHit = @($apJ.releases | ForEach-Object { $_.sdks } | Where-Object { $_.version -ceq '8.0.428' } | ForEach-Object { $_.files } | Where-Object { $_.rid -ceq 'win-x64' -and $_.name -clike '*.zip' })
    $apTxt = [IO.File]::ReadAllText((Join-Path $Here 'u15a_prime_build.ps1'), [Text.Encoding]::UTF8)
    $apInScript = ([regex]::Matches($apTxt, [regex]::Escape([string]$apHit[0].hash))).Count
    $apUrlIn = ([regex]::Matches($apTxt, [regex]::Escape([string]$apHit[0].url))).Count
    Write-Output ('S const releases_json_sha256=' + (Get-FileHash -LiteralPath $apRel -Algorithm SHA256).Hash.ToLowerInvariant() + ' hits=' + $apHit.Count + ' sha512_in_script=' + $apInScript + ' url_in_script=' + $apUrlIn)
    if (($apHit.Count -ne 1) -or ($apInScript -lt 2) -or ($apUrlIn -lt 2)) { $apStaticBad++ }
} else { Write-Output 'S const releases_json=absent'; $apStaticBad++ }
Write-Output ('STATIC_bad_total=' + $apStaticBad)
if ($StaticOnly) { return }

# ================= 2 : 흉내 준비 =================
Write-Output '### MOCK_SETUP'
if (Test-Path -LiteralPath $MockRoot) { Remove-Item -LiteralPath $MockRoot -Recurse -Force }
$apBin = Join-Path $MockRoot 'bin'
$apFakeSdkDir = Join-Path $MockRoot 'fakesdk'
$apZips = Join-Path $MockRoot 'zips'
$apOut = Join-Path $MockRoot 'out'
New-Item -ItemType Directory -Path $apBin, (Join-Path $apFakeSdkDir 'sdk\8.0.428'), $apZips, $apOut -Force | Out-Null
$apRealDotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
$apFakeSrc = @'
using System; using System.Diagnostics; using System.Text;
public static class U15pFakeDotnet {
  static string Q(string s) { if (s.Length > 0 && s.IndexOfAny(new char[] {' ', '"', '\t'}) < 0) return s; return "\"" + s.Replace("\"", "\\\"") + "\""; }
  public static int Main(string[] a) {
    if (a.Length == 1 && a[0] == "--version") { Console.WriteLine("8.0.428"); return 0; }
    string mode = Environment.GetEnvironmentVariable("U15P_FAKE_MODE") ?? "";
    if (mode == "fail_publish" && a.Length > 0 && a[0] == "publish") { Console.WriteLine("C:\\fake\\X.cs(1,1): error CS0000: fake failure [x.csproj]"); return 1; }
    var sb = new StringBuilder(); foreach (var x in a) { if (sb.Length > 0) sb.Append(' '); sb.Append(Q(x)); }
    var psi = new ProcessStartInfo(Environment.GetEnvironmentVariable("U15P_REAL_DOTNET"), sb.ToString());
    psi.UseShellExecute = false;
    var p = Process.Start(psi); p.WaitForExit(); return p.ExitCode;
  }
}
'@
Add-Type -TypeDefinition $apFakeSrc -OutputAssembly (Join-Path $apFakeSdkDir 'dotnet.exe') -OutputType ConsoleApplication
[IO.File]::WriteAllText((Join-Path $apFakeSdkDir 'sdk\8.0.428\fake.txt'), 'fake sdk for mock')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$apFakeZip = Join-Path $apZips 'dotnet-sdk-8.0.428-win-x64.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($apFakeSdkDir, $apFakeZip)
$apFake512 = (Get-FileHash -LiteralPath $apFakeZip -Algorithm SHA512).Hash.ToLowerInvariant()
$apFakeUrl = 'file:///' + $apFakeZip.Replace('\', '/')
$env:U15P_REAL_DOTNET = $apRealDotnet
Write-Output ('M fake_sdk_zip_bytes=' + (Get-Item -LiteralPath $apFakeZip).Length + ' real_dotnet=' + (Test-Path -LiteralPath $apRealDotnet))
# 길 C 용 가짜 GitHub zip (고정 SHA , 필요한 길 + 걸러야 할 남의 파일 2)
$apCzip = Join-Path $apZips $apSha
& git -c core.autocrlf=false -c core.eol=lf -C $Repo archive --format=zip ('--prefix=hitpan-erp-' + $apSha + '/') -o $apCzip $apSha Directory.Build.props src/HitPan.Backoffice.API src/HitPan.Backoffice installer/backoffice README.md CLAUDE.md
Write-Output ('M route_c_zip_exit=' + $LASTEXITCODE)
$apCbase = 'file:///' + $apZips.Replace('\', '/') + '/'

$apPrime = Join-Path $Here 'u15a_prime_build.ps1'
$apRecv = Join-Path $Here 'u15a_receive_v2.ps1'
function Invoke-ApRun {
    param([string]$Name, [string]$Script, [string[]]$RunArgs)
    $apLog = Join-Path $apOut ($Name + '.txt')
    $apLines = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $Script @RunArgs 2>&1 | ForEach-Object { [string]$_ })
    [IO.File]::WriteAllLines($apLog, $apLines, (New-Object System.Text.UTF8Encoding($false)))
    $apDone = [string](@($apLines | Where-Object { $_.StartsWith('DONE ') }) | Select-Object -Last 1)
    $apWhy = [string](@($apLines | Where-Object { $_.StartsWith('HALT_reason=') }) | Select-Object -Last 1)
    $apErrN = [string](@($apLines | Where-Object { $_.StartsWith('ERR_count=') }) | Select-Object -Last 1)
    $script:apRunLine = ('RUN ' + $Name + ' lines=' + $apLines.Count + ' ' + $apErrN + ' ' + $apWhy + ' last=' + $apDone)
    return $apLines
}
function Select-ApKeys {
    param([string[]]$Lines, [string[]]$Prefixes)
    Write-Output $script:apRunLine
    foreach ($apL in $Lines) { foreach ($apP in $Prefixes) { if ($apL.StartsWith($apP)) { Write-Output ('   ' + $apL); break } } }
}

# ================= 3 : 흉내 실행 =================
Write-Output '### MOCK_RUNS'
$apRootA = Join-Path $MockRoot 'A\R1\u15'
$apCommon = @('-MockMode', '-RepoDir', $Repo, '-SdkUrl', $apFakeUrl, '-SdkSha512', $apFake512)

# 시험 행 SQL 입력 두 판 (12-23 PM 점검 지적 반영) : 이 PC 작업 사본 바이트에서 CR 을 빼 LF 판 , LF 앞에 CR 을 넣어 CRLF 판을 만들고 각 해시를 상수와 대조
$apTrLfConst = '3e4b04fcb4c75009ae02c3fca0fe8542d75e4f0dca0770da2dd3e7652c14210d'
$apTrCrlfConst = 'a8b57e8cafb3b281da5080c82eeb362c715e9a5366c463b41da08b0de12a1a7b'
$apInDir = Join-Path $MockRoot 'inputs'
New-Item -ItemType Directory -Path $apInDir -Force | Out-Null
$apTrRaw = [IO.File]::ReadAllBytes((Join-Path $Here 'u15_test_rows.sql'))
$apTrLfList = New-Object 'System.Collections.Generic.List[byte]'
foreach ($apB8 in $apTrRaw) { if ($apB8 -ne 13) { $apTrLfList.Add($apB8) } }
$apTrCrlfList = New-Object 'System.Collections.Generic.List[byte]'
foreach ($apB8 in $apTrLfList) { if ($apB8 -eq 10) { $apTrCrlfList.Add([byte]13) }; $apTrCrlfList.Add($apB8) }
$apLfIn = Join-Path $apInDir 'u15_test_rows_lf.sql'
$apCrlfIn = Join-Path $apInDir 'u15_test_rows_crlf.sql'
$apOddIn = Join-Path $apInDir 'u15_test_rows_odd.sql'
[IO.File]::WriteAllBytes($apLfIn, $apTrLfList.ToArray())
[IO.File]::WriteAllBytes($apCrlfIn, $apTrCrlfList.ToArray())
[IO.File]::WriteAllBytes($apOddIn, [byte[]]($apTrLfList.ToArray() + [byte[]](32)))
$apLfInSha = (Get-FileHash -LiteralPath $apLfIn -Algorithm SHA256).Hash.ToLowerInvariant()
$apCrlfInSha = (Get-FileHash -LiteralPath $apCrlfIn -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Output ('M input_lf_sha256=' + $apLfInSha + ' const_match=' + ($apLfInSha -ceq $apTrLfConst))
Write-Output ('M input_crlf_sha256=' + $apCrlfInSha + ' const_match=' + ($apCrlfInSha -ceq $apTrCrlfConst))
Write-Output ('M input_odd_sha256=' + (Get-FileHash -LiteralPath $apOddIn -Algorithm SHA256).Hash.ToLowerInvariant())

# A : 길 A 끝까지 (실제 restore , publish) · 시험 행 = LF 판
$apA = Invoke-ApRun 'A_full' $apPrime (@('-Root', $apRootA, '-TestRowsSql', $apLfIn) + $apCommon)
Select-ApKeys $apA @('G1_', 'C1_HALT', 'P1_git_found', 'P1_test_rows', 'B1_', 'B2_dotnet', 'B2_runtime', 'B3_', 'B4_', 'B5_', 'CFG', 'B7_manifest', 'B7_bundle', 'B7_hash tools/u15_test_rows.sql', 'Z_', 'HALT=')

# A3 : 길 A 끝까지 · 시험 행 = CRLF 판 (autocrlf=true 레포 사본 흉내) -> code=OK 이고 tools 판 = LF 해시여야 함
$apRootA3 = Join-Path $MockRoot 'A3\R1\u15'
$apA3 = Invoke-ApRun 'A3_crlf_input_full' $apPrime (@('-Root', $apRootA3, '-TestRowsSql', $apCrlfIn) + $apCommon)
Select-ApKeys $apA3 @('P1_test_rows', 'B4_build_', 'B5_', 'B7_hash tools/u15_test_rows.sql', 'HALT=')
$apA3Tools = Join-Path $apRootA3 'build\bundle\tools\u15_test_rows.sql'
$apA3ToolsSha = $(if (Test-Path -LiteralPath $apA3Tools -PathType Leaf) { (Get-FileHash -LiteralPath $apA3Tools -Algorithm SHA256).Hash.ToLowerInvariant() } else { 'missing' })
$apA3ToolsCr = $(if (Test-Path -LiteralPath $apA3Tools -PathType Leaf) { @([IO.File]::ReadAllBytes($apA3Tools) | Where-Object { $_ -eq 13 }).Count } else { -1 })
Write-Output ('   A3_tools_test_rows_sha256=' + $apA3ToolsSha + ' lf_const_match=' + ($apA3ToolsSha -ceq $apTrLfConst) + ' cr_bytes=' + $apA3ToolsCr)

# H5 : 시험 행 = 두 판 어느 것도 아님 -> SDK 받기 전 멈춤
$apH5 = Invoke-ApRun 'H5_test_rows_neither' $apPrime (@('-Root', (Join-Path $MockRoot 'H5\R1\u15'), '-TestRowsSql', $apOddIn) + $apCommon)
Select-ApKeys $apH5 @('P1_test_rows', 'B1_', 'HALT=')
Write-Output ('   H5_dl_created=' + (Test-Path -LiteralPath (Join-Path $MockRoot 'H5\R1\u15\dl')))
$apManSha = ([string](@($apA | Where-Object { $_.StartsWith('B7_manifest_sha256=') }) | Select-Object -First 1)).Replace('B7_manifest_sha256=', '')
if (-not $apManSha) { $apManSha = 'none' }

# A 다시 : 이미 있음 멈춤 (zip , sdk 다시 씀 · src , build 있으면 멈춤)
$apA2 = Invoke-ApRun 'A_rerun_exists' $apPrime (@('-Root', $apRootA) + $apCommon)
Select-ApKeys $apA2 @('HALT=')

# B : 길 B (로컬 경로에서 그 SHA 만 fetch) · B3 뒤 멈춤
$apB = Invoke-ApRun 'B_route_stopB3' $apPrime (@('-Root', (Join-Path $MockRoot 'B\R1\u15'), '-SourceRoute', 'B', '-RepoUrl', $Repo, '-MockStopAfter', 'B3') + $apCommon)
Select-ApKeys $apB @('B3_', 'HALT=')

# C : 길 C (가짜 GitHub zip) · B3 뒤 멈춤
$apCr = Invoke-ApRun 'C_route_stopB3' $apPrime (@('-Root', (Join-Path $MockRoot 'C\R1\u15'), '-SourceRoute', 'C', '-ZipUrlBase', $apCbase, '-MockStopAfter', 'B3') + $apCommon)
Select-ApKeys $apCr @('B3_', 'HALT=')

# 멈춤 길 4
$apH1 = Invoke-ApRun 'H1_sha512_wrong' $apPrime @('-Root', (Join-Path $MockRoot 'H1\R1\u15'), '-MockMode', '-RepoDir', $Repo, '-SdkUrl', $apFakeUrl, '-SdkSha512', ('0' * 128))
Select-ApKeys $apH1 @('B1_sha512_match', 'HALT=')
$apH2Root = Join-Path $MockRoot 'H2\R1\u15'
$apH2 = Invoke-ApRun 'H2_root_guard_no_mock' $apPrime @('-Root', $apH2Root, '-RepoDir', $Repo)
Select-ApKeys $apH2 @('G1_root_ok', 'HALT=')
Write-Output ('   H2_root_created=' + (Test-Path -LiteralPath $apH2Root))
$apH3 = Invoke-ApRun 'H3_test_rows_missing' $apPrime (@('-Root', (Join-Path $MockRoot 'H3\R1\u15'), '-TestRowsSql', (Join-Path $MockRoot 'none.sql')) + $apCommon)
Select-ApKeys $apH3 @('P1_test_rows', 'B1_', 'HALT=')
Write-Output ('   H3_dl_created=' + (Test-Path -LiteralPath (Join-Path $MockRoot 'H3\R1\u15\dl')))
$env:U15P_FAKE_MODE = 'fail_publish'
$apH4 = Invoke-ApRun 'H4_publish_fail' $apPrime (@('-Root', (Join-Path $MockRoot 'H4\R1\u15')) + $apCommon)
$env:U15P_FAKE_MODE = ''
Select-ApKeys $apH4 @('B4_', 'Z_process_env', 'HALT=')

# u15a v2 : 받기 · 다시 (pub 있음) · 틀린 기대 값
$apR1 = Invoke-ApRun 'V2_receive' $apRecv @('-Root', $apRootA, '-MockMode', '-ExpectManifestSha', $apManSha)
Select-ApKeys $apR1 @('A0_', 'A1_', 'A2_', 'A3_', 'A4_schema_', 'A4_hash', 'C2', 'HALT=')
$apR2 = Invoke-ApRun 'V2_rerun_pub_exists' $apRecv @('-Root', $apRootA, '-MockMode', '-ExpectManifestSha', $apManSha)
Select-ApKeys $apR2 @('HALT=')
$apR3 = Invoke-ApRun 'V2_wrong_expect' $apRecv @('-Root', (Join-Path $MockRoot 'A\R1\u15'), '-MockMode', '-ExpectManifestSha', ('0' * 64))
Select-ApKeys $apR3 @('A1_bundle_manifest_match', 'HALT=')
Write-Output ('M parent_env_DOTNET_CLI_HOME_set=' + (-not [string]::IsNullOrEmpty($env:DOTNET_CLI_HOME)))
Write-Output 'MOCK_DONE'
