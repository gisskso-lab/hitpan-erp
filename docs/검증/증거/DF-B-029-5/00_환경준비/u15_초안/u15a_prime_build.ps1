# u15a_prime_build.ps1 - 작4 순서 2 세움 1'/5 : 실측 PC 가 고정 SHA 를 스스로 빌드 (덩어리 ①′ · T2)
# 근거 = 00_설계메모.md 8절 Q1 = T2 (PM 12-23 밤) , 실측계획 7절 P2 (SHA 글자 고정) , P8 개정 (실측 PC 빌드 , SHA + 산출 해시)
# 하는 일 : (1) 마이크로소프트 공식 .NET 8 SDK zip (판 고정) 받기 -> 공개 SHA512 대조 -> Root\sdk 풀기 (설치 관리자 0)
#           (2) 고정 SHA 원본 얻기 (A 실측 PC 레포 사본 git archive / B Root\repo 에 그 SHA 만 fetch / C git 없으면 GitHub zip)
#               -> 원본 목록 해시 (233 파일) 를 상수와 대조
#           (3) Backoffice.API , Backoffice 를 Release 폴더형 publish (프레임워크 의존 win-x64) -> errors , warnings 셈
#           (4) BCrypt net35 (복원된 꾸러미) , 시험 행 SQL 을 tools 에 더함 -> MANIFEST.sha256 -> 산출 해시 목록
# 산출 = Root\build\bundle\{api,web,tools} + MANIFEST.sha256  (u15a_receive_v2.ps1 이 받음)
# 안 하는 것 : PATH , 레지스트리 , 시스템/사용자 환경 변수 영구 변경 , 서비스 , 방화벽 , DNS , 3306 , 히트판 서비스 , cloudflared , DB 접속 ,
#              앱 실행 , 설치 관리자 (msi/exe) , 레포 사본 쓰기 (fetch , checkout 0) , exit
# 쓰기 범위 = Root (기본 C:\R1\u15) 아래뿐 . 환경 변수는 이 프로세스 안에서만 바꾸고 끝에 되돌림
# 출력 = 키=값 , 설정 파일은 키 이름 , 개수만 (값 0) , 예외는 형식 이름만 , 마지막 줄 = DONE exit=0 code=OK|HALT|ERR
param(
    [string]$Root = 'C:\R1\u15',
    [string]$Sha = '355837e90ecad72aca83ec68d50a646422c9f3e4',
    [string]$RepoDir = 'C:\R1\hitpan-erp',
    [string]$SourceRoute = 'auto',
    [string]$RepoUrl = 'https://github.com/gisskso-lab/hitpan-erp.git',
    [string]$ZipUrlBase = 'https://codeload.github.com/gisskso-lab/hitpan-erp/zip/',
    [string]$SdkVersion = '8.0.428',
    [string]$SdkUrl = 'https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.428/dotnet-sdk-8.0.428-win-x64.zip',
    [string]$SdkSha512 = 'cce1dc5cfb2c5b73ddd9d3658f6009deb85be3a58dbec44a6dfe3910bb32b044ad2fc6bb28c77aded70c73270a204d207fe790dcb82ffca6c7b42c1335b51c21',
    [string]$TestRowsSql = '',
    [string]$ExpectSelfSha = '',
    [switch]$MockMode,
    [string]$MockStopAfter = '',
    [switch]$NoFullManifest
)
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
$pbErrCount = 0
$pbHalt = $false
$pbHaltWhy = ''
$pbInv = [Globalization.CultureInfo]::InvariantCulture

# ---- 상수 (글자 고정 · 출처는 기대출력 md 머리 표) ----
$pbConstSdkVersion = '8.0.428'
$pbConstSdkUrl = 'https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.428/dotnet-sdk-8.0.428-win-x64.zip'
$pbConstSdkSha512 = 'cce1dc5cfb2c5b73ddd9d3658f6009deb85be3a58dbec44a6dfe3910bb32b044ad2fc6bb28c77aded70c73270a204d207fe790dcb82ffca6c7b42c1335b51c21'
$pbConstRuntime = '8.0.34'
$pbConstSha = '355837e90ecad72aca83ec68d50a646422c9f3e4'
$pbSrcPaths = @('Directory.Build.props', 'src/HitPan.Backoffice.API', 'src/HitPan.Backoffice', 'installer/backoffice')
$pbExpectSrcCount = 233
$pbExpectSrcManifestSha = '8af5d4345d1a324d16ff55bbd23aca9eeeffd1f54b79238442aac3d206a5fc93'
$pbExpectBcryptSha = '79aba09d60101d7fb5a53964bc710ed616bbbab5a18b86c75c7fb75336be86fa'
# 옛 줄 (12-23 PM 점검 지적 : 이 값은 개발 PC autocrlf=true 작업 사본의 CRLF 판 해시 · git 원본 LF 판이 아님 · 지우지 않음) :
# $pbExpectTestRowsSha = 'a8b57e8cafb3b281da5080c82eeb362c715e9a5366c463b41da08b0de12a1a7b'
# 시험 행 SQL : git 원본 (LF) 이 정본 (u15d_seed 기대 3e4b04fc) . 실측 PC 레포 사본의 autocrlf 를 모르므로 CRLF 판도 받아 LF 로 바꿔 tools 에 씀
$pbExpectTestRowsShaLf = '3e4b04fcb4c75009ae02c3fca0fe8542d75e4f0dca0770da2dd3e7652c14210d'
$pbExpectTestRowsShaCrlf = 'a8b57e8cafb3b281da5080c82eeb362c715e9a5366c463b41da08b0de12a1a7b'
$pbBcryptRel = 'bcrypt.net-next\4.1.0\lib\net35\BCrypt.Net-Next.dll'

function Write-PbErr {
    param([string]$ErrKey, $ErrRec)
    $pbMsg = ''
    try { $pbMsg = [string]$ErrRec.Exception.GetType().Name } catch { $pbMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $pbMsg)
    $script:pbErrCount++
}

function Set-PbHalt {
    param([string]$Why)
    if (-not $script:pbHalt) { $script:pbHaltWhy = $Why }
    $script:pbHalt = $true
    Write-Output ('HALT=yes reason=' + $Why)
}

function Invoke-PbExe {
    param([string]$Exe, [string[]]$ArgList, [string]$LogFile)
    $pbQ = @($ArgList | ForEach-Object { if ($_ -cmatch '[\s"]') { '"' + $_.Replace('"', '\"') + '"' } else { $_ } }) -join ' '
    $pbProc = Start-Process -FilePath $Exe -ArgumentList $pbQ -NoNewWindow -PassThru -RedirectStandardOutput $LogFile -RedirectStandardError ($LogFile + '.err')
    $pbHandle = $pbProc.Handle
    $pbProc.WaitForExit()
    $pbHandle = $null
    return [int]$pbProc.ExitCode
}

function Get-PbLineCount {
    param([string[]]$Files, [string]$Needle)
    $pbSet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($pbLf in $Files) {
        if (Test-Path -LiteralPath $pbLf -PathType Leaf) {
            foreach ($pbHit in @(Select-String -LiteralPath $pbLf -SimpleMatch -CaseSensitive -Pattern $Needle)) { [void]$pbSet.Add($pbHit.Line.Trim()) }
        }
    }
    return $pbSet.Count
}

function Get-PbLogLines {
    param([string]$LogFile)
    if (-not (Test-Path -LiteralPath $LogFile -PathType Leaf)) { return 0 }
    return @(Get-Content -LiteralPath $LogFile).Count
}

function Get-PbSha256 {
    param([string]$FilePath)
    (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-PbShort {
    param([string]$Text)
    if ($null -eq $Text) { return 'null' }
    $pbSh = [Security.Cryptography.SHA256]::Create()
    $pbBytes = $pbSh.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))
    (-join ($pbBytes | ForEach-Object { $_.ToString('x2') })).Substring(0, 12)
}

function Get-PbManifest {
    param([string]$Dir, [string]$OutFile)
    $pbAll = @(Get-ChildItem -LiteralPath $Dir -Recurse -File -Force)
    $pbRels = New-Object 'System.Collections.Generic.List[string]'
    $pbMap = @{}
    foreach ($pbF in $pbAll) {
        $pbRel = $pbF.FullName.Substring($Dir.Length + 1).Replace('\', '/')
        if ($pbRel -ceq 'MANIFEST.sha256') { continue }
        $pbRels.Add($pbRel)
        $pbMap[$pbRel] = $pbF.FullName
    }
    $pbArr = $pbRels.ToArray()
    [Array]::Sort($pbArr, [StringComparer]::Ordinal)
    $pbLines = New-Object 'System.Collections.Generic.List[string]'
    foreach ($pbR in $pbArr) { $pbLines.Add((Get-PbSha256 $pbMap[$pbR]) + '  ' + $pbR) }
    [IO.File]::WriteAllText($OutFile, (($pbLines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
    return $pbLines.Count
}

$pbNow = [DateTime]::UtcNow
Write-Output ('U15AP_begin_utc=' + $pbNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $pbInv))
Write-Output ('U15AP_begin_kst=' + $pbNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $pbInv))
Write-Output ('ENV_psver=' + $PSVersionTable.PSVersion.ToString())
Write-Output ('ENV_osver=' + [Environment]::OSVersion.Version.ToString())
Write-Output ('ENV_mock=' + [bool]$MockMode)

# ---- P0 : 자기 sha 확인 (PM 이 알려 준 값과 대조 · 비어 있으면 찍기만) ----
try {
    $pbSelf = Get-PbSha256 $PSCommandPath
    Write-Output ('P0_self_sha256=' + $pbSelf)
    if ($ExpectSelfSha) {
        if ($pbSelf -ceq $ExpectSelfSha.ToLowerInvariant()) { Write-Output 'P0_self_sha_match=yes' }
        else { Write-Output 'P0_self_sha_match=no'; Set-PbHalt 'self_sha' }
    } else { Write-Output 'P0_self_sha_match=not_given' }
} catch { Write-PbErr 'P0_self' $_; Set-PbHalt 'self_sha_read' }

# ---- G1 : 쓰기 범위 가드 (Root 밖 쓰기 0) ----
$pbFullRoot = ''
try {
    $pbFullRoot = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    Write-Output ('G1_root=' + $(if ($MockMode) { '<mock>' } else { $pbFullRoot }))
    if ($MockMode) {
        $pbTempFull = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        $pbUnderTemp = $pbFullRoot.StartsWith($pbTempFull + '\', [StringComparison]::OrdinalIgnoreCase)
        $pbUnderR1 = $pbFullRoot.StartsWith('C:\R1', [StringComparison]::OrdinalIgnoreCase)
        if ((-not $pbUnderTemp) -or $pbUnderR1) { Set-PbHalt 'mock_root_not_under_temp' } else { Write-Output 'G1_root_ok=mock_under_temp' }
    } else {
        if ($pbFullRoot -cne 'C:\R1\u15') { Set-PbHalt 'root_not_C_R1_u15' } else { Write-Output 'G1_root_ok=yes' }
        $pbOver = @()
        if ($SdkVersion -cne $pbConstSdkVersion) { $pbOver += 'SdkVersion' }
        if ($SdkUrl -cne $pbConstSdkUrl) { $pbOver += 'SdkUrl' }
        if ($SdkSha512 -cne $pbConstSdkSha512) { $pbOver += 'SdkSha512' }
        if ($Sha -cne $pbConstSha) { $pbOver += 'Sha' }
        Write-Output ('G1_const_override_count=' + $pbOver.Count)
        if ($pbOver.Count -gt 0) { Write-Output ('G1_const_override=' + ($pbOver -join ',')); Set-PbHalt 'const_override_outside_mock' }
    }
} catch { Write-PbErr 'G1' $_; Set-PbHalt 'guard' }

$pbDl = Join-Path $pbFullRoot 'dl'
$pbSdk = Join-Path $pbFullRoot 'sdk'
$pbSdkOk = Join-Path $pbFullRoot 'sdk.ok'
$pbHome = Join-Path $pbFullRoot 'home'
$pbNuget = Join-Path $pbFullRoot 'nuget'
$pbNugetHttp = Join-Path $pbFullRoot 'nuget-http'
$pbNugetPlug = Join-Path $pbFullRoot 'nuget-plugins'
$pbTmp = Join-Path $pbFullRoot 'tmp'
$pbSrc = Join-Path $pbFullRoot 'src'
$pbRepo = Join-Path $pbFullRoot 'repo'
$pbBuild = Join-Path $pbFullRoot 'build'
$pbBundle = Join-Path $pbBuild 'bundle'
$pbLogs = Join-Path $pbBuild 'logs'
$pbNugetCfg = Join-Path $pbFullRoot 'nuget.config'
$pbDotnet = Join-Path $pbSdk 'dotnet.exe'
$pbZip = Join-Path $pbDl ('dotnet-sdk-' + $SdkVersion + '-win-x64.zip')
if (-not $TestRowsSql) { $TestRowsSql = Join-Path $RepoDir 'docs\검증\증거\DF-B-029-5\00_환경준비\u15_초안\u15_test_rows.sql' }

if (-not $pbHalt) {
    $pbBad = 0
    foreach ($pbP in @($pbDl, $pbSdk, $pbSdkOk, $pbHome, $pbNuget, $pbNugetHttp, $pbNugetPlug, $pbTmp, $pbSrc, $pbRepo, $pbBuild, $pbBundle, $pbLogs, $pbNugetCfg, $pbZip)) {
        if (-not ([IO.Path]::GetFullPath($pbP)).StartsWith($pbFullRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { $pbBad++ }
    }
    Write-Output ('G1_paths_outside_root=' + $pbBad)
    if ($pbBad -gt 0) { Set-PbHalt 'path_outside_root' }
}

# ---- P1 : 미리 보기 (C1 9 줄 · 디스크 · 도구 · 이전 산출 · 바깥 흔적 · PATH 지문) ----
$pbC1Set = 0
$pbGit = $null
$pbTar = Join-Path $env:SystemRoot 'System32\tar.exe'
$pbCurl = Join-Path $env:SystemRoot 'System32\curl.exe'
$pbTrace = @{}
$pbPathUserBefore = ''
$pbPathMachBefore = ''
if (-not $pbHalt) {
    try {
        foreach ($pbN in @('CLOUDFLARE_API_TOKEN', 'CLOUDFLARE_ZONE_ID', 'CLOUDFLARE_ACCOUNT_ID')) {
            foreach ($pbScope in @('Process', 'User', 'Machine')) {
                $pbV = [Environment]::GetEnvironmentVariable($pbN, $pbScope)
                if ([string]::IsNullOrEmpty($pbV)) { Write-Output ('C1_' + $pbN + '_' + $pbScope + '=unset') } else { Write-Output ('C1_' + $pbN + '_' + $pbScope + '=set'); $pbC1Set++ }
                $pbV = $null
            }
        }
        Write-Output ('C1_set_count=' + $pbC1Set)
        if ($pbC1Set -gt 0) { Write-Output 'C1_HALT=yes'; Set-PbHalt 'C1_cloudflare_name_set' } else { Write-Output 'C1_HALT=no' }
    } catch { Write-PbErr 'C1' $_; Set-PbHalt 'C1_read' }
}
if (-not $pbHalt) {
    try {
        $pbDrive = [IO.Path]::GetPathRoot($pbFullRoot)
        $pbFree = [math]::Floor((New-Object IO.DriveInfo($pbDrive)).AvailableFreeSpace / 1GB)
        Write-Output ('P1_disk_free_GB=' + $pbFree)
        if ($pbFree -lt 6) { Set-PbHalt 'disk_lt_6GB' }
        $pbGitCmd = Get-Command -Name 'git' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($pbGitCmd) { $pbGit = $pbGitCmd.Source; Write-Output 'P1_git_found=yes'; Write-Output ('P1_git_version=' + [string](& $pbGit --version 2>$null)) } else { Write-Output 'P1_git_found=no' }
        Write-Output ('P1_tar_found=' + $(if (Test-Path -LiteralPath $pbTar -PathType Leaf) { 'yes' } else { 'no' }))
        Write-Output ('P1_curl_found=' + $(if (Test-Path -LiteralPath $pbCurl -PathType Leaf) { 'yes' } else { 'no' }))
        Write-Output ('P1_repo_dir=' + $(if (Test-Path -LiteralPath (Join-Path $RepoDir '.git')) { 'yes' } else { 'no' }))
        Write-Output ('P1_root_exists_before=' + $(if (Test-Path -LiteralPath $pbFullRoot) { 'yes' } else { 'no' }))
        foreach ($pbX in @(@('dl', $pbDl), @('sdk', $pbSdk), @('src', $pbSrc), @('repo', $pbRepo), @('build', $pbBuild), @('pub', (Join-Path $pbFullRoot 'pub')))) {
            Write-Output ('P1_' + $pbX[0] + '_exists_before=' + $(if (Test-Path -LiteralPath $pbX[1]) { 'yes' } else { 'no' }))
        }
        if (Test-Path -LiteralPath $pbSrc) { Set-PbHalt 'src_exists' }
        if (Test-Path -LiteralPath $pbRepo) { Set-PbHalt 'repo_exists' }
        if (Test-Path -LiteralPath $pbBuild) { Set-PbHalt 'build_exists' }
        if ((Test-Path -LiteralPath $pbSdk) -and (-not (Test-Path -LiteralPath $pbSdkOk))) { Set-PbHalt 'sdk_exists_without_ok_mark' }
        # 시험 행 SQL (빌드 전에 미리 봄 · 없으면 200 MB 받기 전에 멈춤)
        if (Test-Path -LiteralPath $TestRowsSql -PathType Leaf) {
            $pbTr = Get-PbSha256 $TestRowsSql
            Write-Output ('P1_test_rows_sha256=' + $pbTr)
            # 옛 줄 (CRLF 판 한 값만 받던 꼴 · 지우지 않음) :
            # if ($pbTr -ceq $pbExpectTestRowsSha) { Write-Output 'P1_test_rows_match=yes' } else { Write-Output 'P1_test_rows_match=no'; Set-PbHalt 'test_rows_sha' }
            $pbTrEol = 'unknown'
            if ($pbTr -ceq $pbExpectTestRowsShaLf) { $pbTrEol = 'lf' } elseif ($pbTr -ceq $pbExpectTestRowsShaCrlf) { $pbTrEol = 'crlf' }
            Write-Output ('P1_test_rows_eol=' + $pbTrEol)
            if ($pbTrEol -cne 'unknown') { Write-Output 'P1_test_rows_match=yes' } else { Write-Output 'P1_test_rows_match=no'; Set-PbHalt 'test_rows_sha' }
        } else { Write-Output 'P1_test_rows_found=no'; Set-PbHalt 'test_rows_missing' }
        # 바깥 흔적 (있음/없음만 · 쓰지 않음)
        $pbTrace['appdata_nuget_config'] = Join-Path $env:APPDATA 'NuGet\NuGet.Config'
        $pbTrace['profile_dotnet'] = Join-Path $env:USERPROFILE '.dotnet'
        $pbTrace['profile_nuget'] = Join-Path $env:USERPROFILE '.nuget'
        $pbTrace['localappdata_nuget'] = Join-Path $env:LOCALAPPDATA 'NuGet'
        $pbTrace['localappdata_msbuild'] = Join-Path $env:LOCALAPPDATA 'Microsoft\MSBuild'
        foreach ($pbK in @($pbTrace.Keys | Sort-Object)) { Write-Output ('P1_trace_' + $pbK + '_before=' + $(if (Test-Path -LiteralPath $pbTrace[$pbK]) { 'yes' } else { 'no' })) }
        $pbPathUserBefore = [Environment]::GetEnvironmentVariable('Path', 'User')
        $pbPathMachBefore = [Environment]::GetEnvironmentVariable('Path', 'Machine')
        Write-Output ('P1_path_user_fp=' + (Get-PbShort $pbPathUserBefore))
        Write-Output ('P1_path_machine_fp=' + (Get-PbShort $pbPathMachBefore))
    } catch { Write-PbErr 'P1' $_; Set-PbHalt 'P1' }
}

# ---- 프로세스 범위 환경 변수 (끝에 되돌림) ----
$pbEnvNames = @('DOTNET_CLI_HOME', 'DOTNET_ROOT', 'NUGET_PACKAGES', 'NUGET_HTTP_CACHE_PATH', 'NUGET_PLUGINS_CACHE_PATH', 'NUGET_SCRATCH', 'TEMP', 'TMP',
    'DOTNET_CLI_TELEMETRY_OPTOUT', 'DOTNET_NOLOGO', 'DOTNET_SKIP_FIRST_TIME_EXPERIENCE', 'DOTNET_ADD_GLOBAL_TOOLS_TO_PATH', 'DOTNET_GENERATE_ASPNET_CERTIFICATE',
    'DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE', 'DOTNET_MULTILEVEL_LOOKUP', 'MSBUILDDISABLENODEREUSE', 'DOTNET_CLI_UI_LANGUAGE', 'DOTNET_CLI_USE_MSBUILD_SERVER')
$pbEnvOld = @{}
foreach ($pbE in $pbEnvNames) { $pbEnvOld[$pbE] = [Environment]::GetEnvironmentVariable($pbE, 'Process') }

try {
    # ---- B1 : SDK zip 받기 + SHA512 대조 ----
    if (-not $pbHalt) {
        try {
            New-Item -ItemType Directory -Path $pbDl, $pbTmp -Force | Out-Null
            $env:TEMP = $pbTmp
            $env:TMP = $pbTmp
            Write-Output ('B1_sdk_version=' + $SdkVersion)
            Write-Output ('B1_sdk_url=' + $(if ($MockMode) { '<mock>' } else { $SdkUrl }))
            if (Test-Path -LiteralPath $pbZip -PathType Leaf) { Write-Output 'B1_zip_reused=yes' }
            else {
                Write-Output 'B1_zip_reused=no'
                $pbDlLog = Join-Path $pbTmp 'sdk_download.log'
                if (Test-Path -LiteralPath $pbCurl -PathType Leaf) {
                    # 옛 줄 : & $pbCurl -fsSL --retry 2 --connect-timeout 30 -o $pbZip $SdkUrl *> $pbDlLog
                    Write-Output ('B1_download_tool=curl exit=' + (Invoke-PbExe $pbCurl @('-fsSL', '--retry', '2', '--connect-timeout', '30', '-o', $pbZip, $SdkUrl) $pbDlLog))
                } else {
                    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
                    Invoke-WebRequest -UseBasicParsing -Uri $SdkUrl -OutFile $pbZip
                    Write-Output 'B1_download_tool=iwr'
                }
            }
            if (-not (Test-Path -LiteralPath $pbZip -PathType Leaf)) { Write-Output 'B1_zip_found=no'; Set-PbHalt 'sdk_download' }
            else {
                Write-Output ('B1_zip_bytes=' + (Get-Item -LiteralPath $pbZip).Length)
                $pb512 = (Get-FileHash -LiteralPath $pbZip -Algorithm SHA512).Hash.ToLowerInvariant()
                Write-Output ('B1_zip_sha512=' + $pb512)
                if ($pb512 -ceq $SdkSha512.ToLowerInvariant()) { Write-Output 'B1_sha512_match=yes' } else { Write-Output 'B1_sha512_match=no'; Set-PbHalt 'sdk_sha512' }
            }
        } catch { Write-PbErr 'B1' $_; Set-PbHalt 'B1' }
    }

    # ---- B2 : 풀기 (Root\sdk · 있으면 ok 표지와 판 확인 뒤 다시 씀) ----
    if (-not $pbHalt) {
        try {
            if (Test-Path -LiteralPath $pbSdkOk) {
                $pbOkText = [IO.File]::ReadAllText($pbSdkOk).Trim()
                if ($pbOkText -ceq $SdkSha512.ToLowerInvariant()) { Write-Output 'B2_sdk_reused=yes' } else { Write-Output 'B2_sdk_reused=no_mark_mismatch'; Set-PbHalt 'sdk_ok_mark_mismatch' }
            } else {
                Add-Type -AssemblyName System.IO.Compression.FileSystem
                [IO.Compression.ZipFile]::ExtractToDirectory($pbZip, $pbSdk)
                [IO.File]::WriteAllText($pbSdkOk, $SdkSha512.ToLowerInvariant())
                Write-Output 'B2_sdk_reused=no'
                Write-Output ('B2_sdk_files=' + @(Get-ChildItem -LiteralPath $pbSdk -Recurse -File).Count)
            }
            if (-not $pbHalt) {
                if (-not (Test-Path -LiteralPath $pbDotnet -PathType Leaf)) { Write-Output 'B2_dotnet_exe=no'; Set-PbHalt 'sdk_no_dotnet_exe' }
                else {
                    Write-Output 'B2_dotnet_exe=yes'
                    $env:DOTNET_CLI_HOME = $pbHome
                    $env:DOTNET_ROOT = $pbSdk
                    $env:NUGET_PACKAGES = $pbNuget
                    $env:NUGET_HTTP_CACHE_PATH = $pbNugetHttp
                    $env:NUGET_PLUGINS_CACHE_PATH = $pbNugetPlug
                    $env:NUGET_SCRATCH = Join-Path $pbTmp 'nuget-scratch'
                    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
                    $env:DOTNET_NOLOGO = '1'
                    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
                    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
                    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
                    $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
                    $env:DOTNET_MULTILEVEL_LOOKUP = '0'
                    $env:MSBUILDDISABLENODEREUSE = '1'
                    $env:DOTNET_CLI_UI_LANGUAGE = 'en-US'
                    $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
                    New-Item -ItemType Directory -Path $pbHome, $pbNuget, $pbNugetHttp, $pbNugetPlug, $env:NUGET_SCRATCH -Force | Out-Null
                    $pbVer = [string](@(& $pbDotnet --version 2>$null) | Select-Object -First 1)
                    if ($null -eq $pbVer) { $pbVer = '' }
                    Write-Output ('B2_dotnet_version=' + $pbVer.Trim())
                    if ($pbVer.Trim() -cne $SdkVersion) { Set-PbHalt 'sdk_version' }
                    $pbRts = @(& $pbDotnet --list-runtimes 2>$null)
                    Write-Output ('B2_runtime_count=' + $pbRts.Count)
                    Write-Output ('B2_runtime_aspnet_' + $pbConstRuntime + '=' + @($pbRts | Where-Object { $_ -clike ('Microsoft.AspNetCore.App ' + $pbConstRuntime + ' *') }).Count)
                    Write-Output ('B2_runtime_netcore_' + $pbConstRuntime + '=' + @($pbRts | Where-Object { $_ -clike ('Microsoft.NETCore.App ' + $pbConstRuntime + ' *') }).Count)
                }
            }
        } catch { Write-PbErr 'B2' $_; Set-PbHalt 'B2' }
    }

    # ---- B3 : 고정 SHA 원본 (A 레포 사본 읽기 / B Root\repo 에 그 SHA 만 / C GitHub zip) ----
    $pbRoute = ''
    if (-not $pbHalt) {
        try {
            $pbHasSha = $false
            if ($pbGit -and (Test-Path -LiteralPath (Join-Path $RepoDir '.git'))) {
                $pbType = [string](@(& $pbGit -C $RepoDir cat-file -t ($Sha + '^{commit}') 2>$null) | Select-Object -First 1)
                if ($null -eq $pbType) { $pbType = '' }
                if ($pbType.Trim() -ceq 'commit') { $pbHasSha = $true }
            }
            Write-Output ('B3_repo_has_sha=' + $(if ($pbHasSha) { 'yes' } else { 'no' }))
            if ($SourceRoute -ceq 'auto') {
                if ($pbHasSha) { $pbRoute = 'A' } elseif ($pbGit) { $pbRoute = 'B' } else { $pbRoute = 'C' }
            } else { $pbRoute = $SourceRoute }
            Write-Output ('B3_route=' + $pbRoute)
            if (@('A', 'B', 'C') -cnotcontains $pbRoute) { Set-PbHalt 'route_unknown' }
            if (($pbRoute -ceq 'A') -and (-not $pbHasSha)) { Set-PbHalt 'route_A_sha_absent' }
            if ((@('A', 'B') -ccontains $pbRoute) -and (-not $pbGit)) { Set-PbHalt 'route_needs_git' }
            if ((-not $pbHalt) -and ($pbRoute -ceq 'B')) {
                New-Item -ItemType Directory -Path $pbRepo -Force | Out-Null
                $pbGitLog = Join-Path $pbTmp 'git_fetch.log'
                # 옛 줄 : & $pbGit -C $pbRepo init -q *> $pbGitLog  /  & $pbGit -C $pbRepo fetch -q --depth 1 --no-tags $RepoUrl $Sha *>> $pbGitLog
                Write-Output ('B3_B_init_exit=' + (Invoke-PbExe $pbGit @('-C', $pbRepo, 'init', '-q') $pbGitLog))
                Write-Output ('B3_B_fetch_exit=' + (Invoke-PbExe $pbGit @('-C', $pbRepo, 'fetch', '-q', '--depth', '1', '--no-tags', $RepoUrl, $Sha) (Join-Path $pbTmp 'git_fetch2.log')))
                $pbType = [string](@(& $pbGit -C $pbRepo cat-file -t ($Sha + '^{commit}') 2>$null) | Select-Object -First 1)
                if ($null -eq $pbType) { $pbType = '' }
                Write-Output ('B3_B_sha_type=' + $pbType.Trim())
                if ($pbType.Trim() -cne 'commit') { Set-PbHalt 'route_B_fetch' }
            }
            if ((-not $pbHalt) -and (@('A', 'B') -ccontains $pbRoute)) {
                $pbFrom = $(if ($pbRoute -ceq 'A') { $RepoDir } else { $pbRepo })
                New-Item -ItemType Directory -Path $pbSrc -Force | Out-Null
                $pbTarFile = Join-Path $pbTmp 'src.tar'
                $pbArchArgs = @('-c', 'core.autocrlf=false', '-c', 'core.eol=lf', '-C', $pbFrom, 'archive', '--format=tar', '-o', $pbTarFile, $Sha) + $pbSrcPaths
                # 옛 줄 : & $pbGit @pbArchArgs *> (Join-Path $pbTmp 'git_archive.log')
                $pbAx = Invoke-PbExe $pbGit $pbArchArgs (Join-Path $pbTmp 'git_archive.log')
                Write-Output ('B3_archive_exit=' + $pbAx)
                if ($pbAx -ne 0) { Set-PbHalt 'git_archive' }
                else {
                    Write-Output ('B3_archive_tar_sha256=' + (Get-PbSha256 $pbTarFile))
                    # 옛 줄 : & $pbTar -x -f $pbTarFile -C $pbSrc *> (Join-Path $pbTmp 'untar.log')
                    $pbUx = Invoke-PbExe $pbTar @('-x', '-f', $pbTarFile, '-C', $pbSrc) (Join-Path $pbTmp 'untar.log')
                    Write-Output ('B3_untar_exit=' + $pbUx)
                    if ($pbUx -ne 0) { Set-PbHalt 'untar' }
                }
            }
            if ((-not $pbHalt) -and ($pbRoute -ceq 'C')) {
                $pbSrcZip = Join-Path $pbDl ('hitpan-erp-' + $Sha + '.zip')
                $pbZipUrl = $ZipUrlBase + $Sha
                if (Test-Path -LiteralPath $pbCurl -PathType Leaf) {
                    # 옛 줄 : & $pbCurl -fsSL --retry 2 --connect-timeout 30 -o $pbSrcZip $pbZipUrl *> (Join-Path $pbTmp 'src_download.log')
                    Write-Output ('B3_C_download_exit=' + (Invoke-PbExe $pbCurl @('-fsSL', '--retry', '2', '--connect-timeout', '30', '-o', $pbSrcZip, $pbZipUrl) (Join-Path $pbTmp 'src_download.log')))
                } else {
                    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
                    Invoke-WebRequest -UseBasicParsing -Uri $pbZipUrl -OutFile $pbSrcZip
                    Write-Output 'B3_C_download_exit=iwr'
                }
                if (-not (Test-Path -LiteralPath $pbSrcZip -PathType Leaf)) { Set-PbHalt 'route_C_download' }
                else {
                    Write-Output ('B3_C_zip_sha256=' + (Get-PbSha256 $pbSrcZip))
                    Add-Type -AssemblyName System.IO.Compression.FileSystem
                    $pbZa = [IO.Compression.ZipFile]::OpenRead($pbSrcZip)
                    try {
                        $pbTop = 'hitpan-erp-' + $Sha + '/'
                        $pbTaken = 0
                        foreach ($pbEnt in $pbZa.Entries) {
                            if (-not $pbEnt.FullName.StartsWith($pbTop, [StringComparison]::Ordinal)) { continue }
                            $pbIn = $pbEnt.FullName.Substring($pbTop.Length)
                            if ($pbIn.Length -eq 0 -or $pbIn.EndsWith('/')) { continue }
                            $pbWant = $false
                            foreach ($pbSp in $pbSrcPaths) { if (($pbIn -ceq $pbSp) -or $pbIn.StartsWith($pbSp + '/', [StringComparison]::Ordinal)) { $pbWant = $true } }
                            if (-not $pbWant) { continue }
                            $pbDest = [IO.Path]::GetFullPath((Join-Path $pbSrc ($pbIn.Replace('/', '\'))))
                            if (-not $pbDest.StartsWith($pbSrc + '\', [StringComparison]::OrdinalIgnoreCase)) { Set-PbHalt 'route_C_entry_outside'; break }
                            New-Item -ItemType Directory -Path (Split-Path -Parent $pbDest) -Force | Out-Null
                            [IO.Compression.ZipFileExtensions]::ExtractToFile($pbEnt, $pbDest, $false)
                            $pbTaken++
                        }
                        Write-Output ('B3_C_entries_taken=' + $pbTaken)
                    } finally { $pbZa.Dispose() }
                }
            }
            if (-not $pbHalt) {
                New-Item -ItemType Directory -Path $pbLogs -Force | Out-Null
                $pbSrcMan = Join-Path $pbLogs 'SRC_MANIFEST.sha256'
                $pbSrcN = Get-PbManifest $pbSrc $pbSrcMan
                $pbSrcManSha = Get-PbSha256 $pbSrcMan
                Write-Output ('B3_src_files=' + $pbSrcN)
                Write-Output ('B3_src_manifest_sha256=' + $pbSrcManSha)
                if (($pbSrcN -eq $pbExpectSrcCount) -and ($pbSrcManSha -ceq $pbExpectSrcManifestSha)) { Write-Output 'B3_src_match=yes' }
                else { Write-Output 'B3_src_match=no'; Set-PbHalt 'src_manifest' }
            }
        } catch { Write-PbErr 'B3' $_; Set-PbHalt 'B3' }
    }

    if ((-not $pbHalt) -and $MockMode -and ($MockStopAfter -ceq 'B3')) { Set-PbHalt 'mock_stop_after_B3' }

    # ---- B4 : restore + publish x2 (Release , 폴더형 , 프레임워크 의존 win-x64) ----
    if (-not $pbHalt) {
        try {
            $pbCfgXml = '<?xml version="1.0" encoding="utf-8"?>' + "`n" + '<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" /></packageSources></configuration>' + "`n"
            [IO.File]::WriteAllText($pbNugetCfg, $pbCfgXml, (New-Object System.Text.UTF8Encoding($false)))
            $pbProjects = @(
                @{ Key = 'api'; Proj = 'src\HitPan.Backoffice.API\HitPan.Backoffice.API.csproj' },
                @{ Key = 'web'; Proj = 'src\HitPan.Backoffice\HitPan.Backoffice.csproj' }
            )
            $pbWarnTotal = 0
            $pbErrTotal = 0
            foreach ($pbPj in $pbProjects) {
                if ($pbHalt) { break }
                $pbProjFull = Join-Path $pbSrc $pbPj.Proj
                $pbRlog = Join-Path $pbLogs ('restore_' + $pbPj.Key + '.log')
                # (흉내 실행이 찾은 것 1 : PS 5.1 의 *> 는 로그를 UTF-16 으로 써서 UTF8 로 읽으면 경고 0 이 거짓으로 나옴 -> Start-Process 로 바꾸고 Select-String 으로 셈)
                # 옛 줄 : & $pbDotnet restore $pbProjFull -r win-x64 --configfile $pbNugetCfg -nodeReuse:false *> $pbRlog
                $pbRexit = Invoke-PbExe $pbDotnet @('restore', $pbProjFull, '-r', 'win-x64', '--configfile', $pbNugetCfg, '-nodeReuse:false') $pbRlog
                $pbRw = Get-PbLineCount @($pbRlog, ($pbRlog + '.err')) ': warning '
                $pbRe = Get-PbLineCount @($pbRlog, ($pbRlog + '.err')) ': error '
                Write-Output ('B4_restore_' + $pbPj.Key + '_exit=' + $pbRexit + ' log_lines=' + (Get-PbLogLines $pbRlog) + ' warn=' + $pbRw + ' err=' + $pbRe)
                if ($pbRexit -ne 0) { Set-PbHalt ('restore_' + $pbPj.Key); break }
                $pbOut = Join-Path $pbBundle $pbPj.Key
                $pbPlog = Join-Path $pbLogs ('publish_' + $pbPj.Key + '.log')
                # 옛 줄 : & $pbDotnet publish $pbProjFull -c Release -r win-x64 --self-contained false --no-restore -o $pbOut -nodeReuse:false -p:UseSharedCompilation=false *> $pbPlog
                $pbPexit = Invoke-PbExe $pbDotnet @('publish', $pbProjFull, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false', '--no-restore', '-o', $pbOut, '-nodeReuse:false', '-p:UseSharedCompilation=false') $pbPlog
                $pbWarn = Get-PbLineCount @($pbPlog, ($pbPlog + '.err')) ': warning '
                $pbErrL = Get-PbLineCount @($pbPlog, ($pbPlog + '.err')) ': error '
                $pbSumW = [string](@(Select-String -LiteralPath $pbPlog -CaseSensitive -Pattern '^\s*\d+ Warning\(s\)' | ForEach-Object { $_.Line }) | Select-Object -Last 1)
                if ($null -eq $pbSumW) { $pbSumW = '' }
                $pbSumE = [string](@(Select-String -LiteralPath $pbPlog -CaseSensitive -Pattern '^\s*\d+ Error\(s\)' | ForEach-Object { $_.Line }) | Select-Object -Last 1)
                if ($null -eq $pbSumE) { $pbSumE = '' }
                Write-Output ('B4_publish_' + $pbPj.Key + '_exit=' + $pbPexit + ' log_lines=' + (Get-PbLogLines $pbPlog) + ' warn_lines=' + $pbWarn + ' err_lines=' + $pbErrL + ' summary_warn=' + $pbSumW.Trim() + ' summary_err=' + $pbSumE.Trim())
                $pbWarnTotal += $pbRw + $pbWarn
                $pbErrTotal += $pbRe + $pbErrL
                if ($pbPexit -ne 0) { Set-PbHalt ('publish_' + $pbPj.Key) }
            }
            Write-Output ('B4_build_errors_total=' + $pbErrTotal)
            Write-Output ('B4_build_warnings_total=' + $pbWarnTotal)
            # 옛 줄 : & $pbDotnet build-server shutdown *> (Join-Path $pbLogs 'build_server_shutdown.log')
            Write-Output ('B4_build_server_shutdown_exit=' + (Invoke-PbExe $pbDotnet @('build-server', 'shutdown') (Join-Path $pbLogs 'build_server_shutdown.log')))
        } catch { Write-PbErr 'B4' $_; Set-PbHalt 'B4' }
    }

    # ---- B5 : tools (BCrypt net35 = 복원된 꾸러미 , 시험 행 SQL) ----
    if (-not $pbHalt) {
        try {
            $pbTools = Join-Path $pbBundle 'tools'
            New-Item -ItemType Directory -Path $pbTools -Force | Out-Null
            $pbBc = Join-Path $pbNuget $pbBcryptRel
            if (-not (Test-Path -LiteralPath $pbBc -PathType Leaf)) { Write-Output 'B5_bcrypt_net35_found=no'; Set-PbHalt 'bcrypt_missing' }
            else {
                $pbBh = Get-PbSha256 $pbBc
                Write-Output ('B5_bcrypt_net35_sha256=' + $pbBh)
                if ($pbBh -ceq $pbExpectBcryptSha) { Write-Output 'B5_bcrypt_net35_match=yes' } else { Write-Output 'B5_bcrypt_net35_match=no'; Set-PbHalt 'bcrypt_sha' }
                Copy-Item -LiteralPath $pbBc -Destination (Join-Path $pbTools 'BCrypt.Net-Next.dll')
            }
            # 옛 줄 (작업 사본 바이트 그대로 복사 · CRLF 판이면 뒤 u15d 의 LF 기대 해시와 어긋남 · 지우지 않음) :
            # Copy-Item -LiteralPath $TestRowsSql -Destination (Join-Path $pbTools 'u15_test_rows.sql')
            # Write-Output ('B5_test_rows_copied_sha256=' + (Get-PbSha256 (Join-Path $pbTools 'u15_test_rows.sql')))
            # 새 꼴 : 바이트를 다시 읽어 해시 -> LF 판이면 그대로 , CRLF 판이면 메모리에서 CR LF -> LF , 둘 다 아니면 멈춤 -> 쓴 뒤 LF 해시 확인
            $pbTrDst = Join-Path $pbTools 'u15_test_rows.sql'
            $pbTrBytes = [IO.File]::ReadAllBytes($TestRowsSql)
            $pbTrHasher = [Security.Cryptography.SHA256]::Create()
            $pbTrSrcSha = ([BitConverter]::ToString($pbTrHasher.ComputeHash($pbTrBytes))).Replace('-', '').ToLowerInvariant()
            $pbTrHasher.Dispose()
            $pbTrOut = $null
            if ($pbTrSrcSha -ceq $pbExpectTestRowsShaLf) { $pbTrOut = $pbTrBytes; Write-Output 'B5_test_rows_src_eol=lf' }
            elseif ($pbTrSrcSha -ceq $pbExpectTestRowsShaCrlf) {
                $pbTrList = New-Object 'System.Collections.Generic.List[byte]' ($pbTrBytes.Length)
                for ($pbTrIdx = 0; $pbTrIdx -lt $pbTrBytes.Length; $pbTrIdx++) {
                    if (($pbTrBytes[$pbTrIdx] -eq 13) -and (($pbTrIdx + 1) -lt $pbTrBytes.Length) -and ($pbTrBytes[$pbTrIdx + 1] -eq 10)) { continue }
                    $pbTrList.Add($pbTrBytes[$pbTrIdx])
                }
                $pbTrOut = $pbTrList.ToArray()
                Write-Output 'B5_test_rows_src_eol=crlf'
            }
            else { Write-Output 'B5_test_rows_src_eol=unknown'; Set-PbHalt 'test_rows_sha_b5' }
            if ($null -ne $pbTrOut) {
                [IO.File]::WriteAllBytes($pbTrDst, [byte[]]$pbTrOut)
                $pbTrDstSha = Get-PbSha256 $pbTrDst
                Write-Output ('B5_test_rows_copied_sha256=' + $pbTrDstSha)
                if ($pbTrDstSha -ceq $pbExpectTestRowsShaLf) { Write-Output 'B5_test_rows_lf_match=yes' } else { Write-Output 'B5_test_rows_lf_match=no'; Set-PbHalt 'test_rows_lf_b5' }
            }
        } catch { Write-PbErr 'B5' $_; Set-PbHalt 'B5' }
    }

    # ---- B6 : 설정 파일 (키 이름 , 개수 , 빈칸 여부만 · 값 0) ----
    if (-not $pbHalt) {
        try {
            $pbCfgs = @(Get-ChildItem -LiteralPath $pbBundle -Recurse -File | Where-Object { $_.Name -like 'appsettings*.json' } | Sort-Object -Property FullName)
            Write-Output ('CFG_file_count=' + $pbCfgs.Count)
            $pbCfLines = 0
            foreach ($pbC in $pbCfgs) {
                $pbRelC = $pbC.FullName.Substring($pbBundle.Length + 1).Replace('\', '/')
                $pbRaw = [IO.File]::ReadAllText($pbC.FullName, [Text.Encoding]::UTF8)
                $pbObj = $null
                try { $pbObj = $pbRaw | ConvertFrom-Json } catch { Write-PbErr ('CFG_parse_' + $pbRelC) $_ }
                if ($pbObj) {
                    $pbTopKeys = @($pbObj.PSObject.Properties | ForEach-Object { $_.Name })
                    Write-Output ('CFG ' + $pbRelC + ' top_key_count=' + $pbTopKeys.Count + ' top_keys=' + ($pbTopKeys -join ','))
                    Write-Output ('CFG ' + $pbRelC + ' Cloudflare_section=' + ($pbTopKeys -ccontains 'Cloudflare'))
                    if ($pbTopKeys -ccontains 'ConnectionStrings') {
                        foreach ($pbCs in $pbObj.ConnectionStrings.PSObject.Properties) {
                            $pbSegs = @(([string]$pbCs.Value).Split(';') | Where-Object { $_.Contains('=') })
                            $pbSecret = @($pbSegs | Where-Object { @('pwd', 'password') -ccontains $_.Split('=')[0].Trim().ToLowerInvariant() } | Where-Object { -not [string]::IsNullOrWhiteSpace(($_ -csplit '=', 2)[1]) }).Count
                            Write-Output ('CFG ' + $pbRelC + ' cs_' + $pbCs.Name + '_seg_count=' + $pbSegs.Count + ' secret_seg_nonempty=' + $pbSecret)
                            $pbSegs = $null
                        }
                    }
                }
                $pbCfLines += @(Select-String -LiteralPath $pbC.FullName -SimpleMatch -CaseSensitive -Pattern 'CLOUDFLARE_').Count
                $pbRaw = $null
                $pbObj = $null
            }
            Write-Output ('CFG_CLOUDFLARE_env_name_lines=' + $pbCfLines)
        } catch { Write-PbErr 'CFG' $_ }
    }

    # ---- B7 : MANIFEST.sha256 + 산출 해시 목록 ----
    if (-not $pbHalt) {
        try {
            $pbMan = Join-Path $pbBundle 'MANIFEST.sha256'
            $pbManN = Get-PbManifest $pbBundle $pbMan
            Write-Output ('B7_manifest_files=' + $pbManN)
            Write-Output ('B7_manifest_sha256=' + (Get-PbSha256 $pbMan))
            $pbSum = (@(Get-ChildItem -LiteralPath $pbBundle -Recurse -File) | Measure-Object -Property Length -Sum).Sum
            Write-Output ('B7_bundle_MB=' + ([math]::Round($pbSum / 1MB, 1)).ToString($pbInv))
            foreach ($pbMain in @('api/HitPan.Backoffice.API.dll', 'web/HitPan.Backoffice.dll', 'tools/BCrypt.Net-Next.dll', 'tools/u15_test_rows.sql')) {
                $pbMf = Join-Path $pbBundle ($pbMain.Replace('/', '\'))
                Write-Output ('B7_hash ' + $pbMain + '=' + $(if (Test-Path -LiteralPath $pbMf -PathType Leaf) { Get-PbSha256 $pbMf } else { 'missing' }))
            }
            if (-not $NoFullManifest) {
                foreach ($pbML in [IO.File]::ReadAllLines($pbMan, [Text.Encoding]::UTF8)) { if ($pbML.Length -gt 0) { Write-Output ('MAN ' + $pbML) } }
            }
        } catch { Write-PbErr 'B7' $_; Set-PbHalt 'B7' }
    }
} finally {
    foreach ($pbE in $pbEnvNames) { [Environment]::SetEnvironmentVariable($pbE, $pbEnvOld[$pbE], 'Process') }
}

# ---- Z : 끝 확인 (바깥 흔적 · PATH 지문 · 남은 프로세스 · 환경 되돌림) ----
try {
    foreach ($pbK in @($pbTrace.Keys | Sort-Object)) { Write-Output ('Z_trace_' + $pbK + '_after=' + $(if (Test-Path -LiteralPath $pbTrace[$pbK]) { 'yes' } else { 'no' })) }
    if ($pbTrace.Count -gt 0) {
        $pbPu = [Environment]::GetEnvironmentVariable('Path', 'User')
        $pbPm = [Environment]::GetEnvironmentVariable('Path', 'Machine')
        Write-Output ('Z_path_user_same=' + $(if ($pbPu -ceq $pbPathUserBefore) { 'yes' } else { 'no' }))
        Write-Output ('Z_path_machine_same=' + $(if ($pbPm -ceq $pbPathMachBefore) { 'yes' } else { 'no' }))
        $pbPu = $null
        $pbPm = $null
    }
    $pbLeft = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($pbSdk + '\', [StringComparison]::OrdinalIgnoreCase) })
    Write-Output ('Z_sdk_processes_left=' + $pbLeft.Count)
    $pbEnvBack = 0
    foreach ($pbE in $pbEnvNames) { if ([Environment]::GetEnvironmentVariable($pbE, 'Process') -cne $pbEnvOld[$pbE]) { $pbEnvBack++ } }
    Write-Output ('Z_process_env_not_restored=' + $pbEnvBack)
} catch { Write-PbErr 'Z' $_ }

$pbCode = 'OK'
if ($pbHalt) { $pbCode = 'HALT' } elseif ($pbErrCount -gt 0) { $pbCode = 'ERR' }
Write-Output ('ERR_count=' + $pbErrCount)
Write-Output ('HALT_final=' + $pbHalt)
Write-Output ('HALT_reason=' + $(if ($pbHaltWhy) { $pbHaltWhy } else { 'none' }))
Write-Output ('DONE exit=0 code=' + $pbCode)
