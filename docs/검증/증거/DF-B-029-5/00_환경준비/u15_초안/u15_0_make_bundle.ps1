# u15_0_make_bundle.ps1 - 작4 순서 2 (세움) 운반 묶음 만들기 : 개발 PC 에서 PM 이 돌림 (실측 PC 아님)
# 근거 = 실측계획 7절 P2 (SHA 글자 고정) , P8 (게시본 = 개발 PC 빌드 , SHA + 파일 해시로 묶음)
# 하는 일 : 고정 SHA 를 git archive 로 풀어 두 프로젝트를 프레임워크 의존 win-x64 로 게시 , BCrypt net35 한 개 , 시험 행 SQL 을 더해
#           MANIFEST.sha256 (상대 경로 + sha256) 과 zip 을 만든다 . DB 접속 0 , 3306 접속 0 , 커밋 , 푸시 0
# 출력 = 키=값 , 설정 파일은 키 이름 , 개수 , 빈칸 여부만 (값 0)
param(
    [string]$Sha = '355837e90ecad72aca83ec68d50a646422c9f3e4',
    [string]$RepoDir = 'C:\Users\소순근\Desktop\hitpan-erp',
    [string]$OutDir = '',
    [string]$TestRowsSql = '',
    [string]$BcryptNet35 = ''
)
$ErrorActionPreference = 'Continue'
$mkErrCount = 0
$mkHalt = $false
$mkInv = [Globalization.CultureInfo]::InvariantCulture

function Write-MkErr {
    param([string]$ErrKey, $ErrRec)
    $mkMsg = ''
    try { $mkMsg = [string]$ErrRec.Exception.GetType().Name } catch { $mkMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $mkMsg)
    $script:mkErrCount++
}

function Get-MkSha256 {
    param([string]$FilePath)
    (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash.ToLowerInvariant()
}

if (-not $OutDir) { $OutDir = Join-Path $env:TEMP ('u15_bundle_' + $Sha.Substring(0, 8)) }
if (-not $BcryptNet35) { $BcryptNet35 = Join-Path $env:USERPROFILE '.nuget\packages\bcrypt.net-next\4.1.0\lib\net35\BCrypt.Net-Next.dll' }
$mkExpectBcrypt = '79aba09d60101d7fb5a53964bc710ed616bbbab5a18b86c75c7fb75336be86fa'

Write-Output ('MK_begin_utc=' + [DateTime]::UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $mkInv))
Write-Output ('MK_sha=' + $Sha)

# ---- 0 : SHA 가 원격에 있고 글자 그대로인지 ----
try {
    $mkType = (& git -C $RepoDir cat-file -t $Sha 2>$null)
    Write-Output ('MK_sha_type=' + [string]$mkType)
    if ([string]$mkType -cne 'commit') { $mkHalt = $true; Write-Output 'HALT=yes reason=sha_not_commit' }
    $mkMainNow = (& git -C $RepoDir rev-parse origin/main 2>$null)
    if ([string]$mkMainNow -ceq $Sha) { Write-Output 'MK_sha_is_origin_main_now=yes' } else { Write-Output 'MK_sha_is_origin_main_now=no' }
} catch { Write-MkErr 'MK_sha' $_; $mkHalt = $true }

# ---- 1 : 새 빈 폴더 ----
if (-not $mkHalt) {
    try {
        if (Test-Path -LiteralPath $OutDir) { $mkHalt = $true; Write-Output 'HALT=yes reason=outdir_exists' }
        else {
            New-Item -ItemType Directory -Path (Join-Path $OutDir 'src') -Force | Out-Null
            New-Item -ItemType Directory -Path (Join-Path $OutDir 'bundle\tools') -Force | Out-Null
            Write-Output 'MK_outdir_new=yes'
        }
    } catch { Write-MkErr 'MK_outdir' $_; $mkHalt = $true }
}

# ---- 2 : git archive (고정 SHA , 필요한 길만) ----
if (-not $mkHalt) {
    try {
        $mkTar = Join-Path $OutDir 'src.tar'
        & git -C $RepoDir archive --format=tar -o $mkTar $Sha Directory.Build.props src/HitPan.Backoffice.API src/HitPan.Backoffice installer/backoffice
        Write-Output ('MK_archive_exit=' + $LASTEXITCODE)
        & tar -x -f $mkTar -C (Join-Path $OutDir 'src')
        Write-Output ('MK_untar_exit=' + $LASTEXITCODE)
        Write-Output ('MK_archive_tar_sha256=' + (Get-MkSha256 $mkTar))
        if ($LASTEXITCODE -ne 0) { $mkHalt = $true; Write-Output 'HALT=yes reason=untar' }
    } catch { Write-MkErr 'MK_archive' $_; $mkHalt = $true }
}

# ---- 3 : dotnet publish x2 (프레임워크 의존 , win-x64) ----
if (-not $mkHalt) {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    try {
        $mkSdk = (& dotnet --version 2>$null)
        Write-Output ('MK_sdk_version=' + [string]$mkSdk)
        $mkProjects = @(
            @{ Key = 'api'; Proj = 'src\HitPan.Backoffice.API\HitPan.Backoffice.API.csproj' },
            @{ Key = 'web'; Proj = 'src\HitPan.Backoffice\HitPan.Backoffice.csproj' }
        )
        foreach ($mkP in $mkProjects) {
            $mkLog = Join-Path $OutDir ('publish_' + $mkP.Key + '.log')
            $mkOut = Join-Path $OutDir ('bundle\' + $mkP.Key)
            & dotnet publish (Join-Path (Join-Path $OutDir 'src') $mkP.Proj) -c Release -r win-x64 --self-contained false -o $mkOut *> $mkLog
            $mkExit = $LASTEXITCODE
            $mkWarn = @(Select-String -LiteralPath $mkLog -SimpleMatch -CaseSensitive -Pattern ': warning ').Count
            $mkErrL = @(Select-String -LiteralPath $mkLog -SimpleMatch -CaseSensitive -Pattern ': error ').Count
            Write-Output ('MK_publish_' + $mkP.Key + '_exit=' + $mkExit + ' warn_lines=' + $mkWarn + ' err_lines=' + $mkErrL)
            if ($mkExit -ne 0) { $mkHalt = $true; Write-Output ('HALT=yes reason=publish_' + $mkP.Key) }
        }
    } catch { Write-MkErr 'MK_publish' $_; $mkHalt = $true }
}

# ---- 4 : tools (BCrypt net35 , 시험 행 SQL) ----
if (-not $mkHalt) {
    try {
        $mkBh = Get-MkSha256 $BcryptNet35
        if ($mkBh -ceq $mkExpectBcrypt) { Write-Output 'MK_bcrypt_net35_hash_match=yes' } else { $mkHalt = $true; Write-Output 'MK_bcrypt_net35_hash_match=no'; Write-Output 'HALT=yes reason=bcrypt_hash' }
        Copy-Item -LiteralPath $BcryptNet35 -Destination (Join-Path $OutDir 'bundle\tools\BCrypt.Net-Next.dll')
        if ($TestRowsSql) {
            Copy-Item -LiteralPath $TestRowsSql -Destination (Join-Path $OutDir 'bundle\tools\u15_test_rows.sql')
            Write-Output ('MK_test_rows_sql_sha256=' + (Get-MkSha256 $TestRowsSql))
        } else { Write-Output 'MK_test_rows_sql=none' }
    } catch { Write-MkErr 'MK_tools' $_; $mkHalt = $true }
}

# ---- 5 : 설정 파일 점검 (키 이름 , 개수 , 빈칸 여부만) ----
if (-not $mkHalt) {
    try {
        $mkCfgs = @(Get-ChildItem -LiteralPath (Join-Path $OutDir 'bundle') -Recurse -File | Where-Object { $_.Name -like 'appsettings*.json' })
        Write-Output ('CFG_file_count=' + $mkCfgs.Count)
        foreach ($mkC in $mkCfgs) {
            $mkRel = $mkC.FullName.Substring((Join-Path $OutDir 'bundle').Length + 1)
            $mkRaw = [IO.File]::ReadAllText($mkC.FullName, [Text.Encoding]::UTF8)
            $mkObj = $null
            try { $mkObj = $mkRaw | ConvertFrom-Json } catch { Write-MkErr ('CFG_parse_' + $mkRel) $_ }
            if ($mkObj) {
                $mkTop = @($mkObj.PSObject.Properties | ForEach-Object { $_.Name })
                Write-Output ('CFG ' + $mkRel + ' top_keys=' + ($mkTop -join ','))
                $mkHasCf = $mkTop -ccontains 'Cloudflare'
                Write-Output ('CFG ' + $mkRel + ' Cloudflare_section=' + $mkHasCf)
                if ($mkObj.PSObject.Properties.Name -ccontains 'ConnectionStrings') {
                    foreach ($mkCs in $mkObj.ConnectionStrings.PSObject.Properties) {
                        $mkSegNames = @(([string]$mkCs.Value).Split(';') | Where-Object { $_ -like '*=*' } | ForEach-Object { $_.Split('=')[0].Trim() })
                        $mkSecretSeg = @(([string]$mkCs.Value).Split(';') | Where-Object { $_ -like '*=*' } | Where-Object { @('pwd', 'password') -contains $_.Split('=')[0].Trim().ToLowerInvariant() } | Where-Object { -not [string]::IsNullOrWhiteSpace(($_ -csplit '=', 2)[1]) }).Count
                        Write-Output ('CFG ' + $mkRel + ' cs_' + $mkCs.Name + '_seg_count=' + $mkSegNames.Count + ' secret_seg_nonempty=' + $mkSecretSeg)
                    }
                }
            }
            $mkRaw = $null
            $mkObj = $null
        }
        $mkCfLines = 0
        foreach ($mkC in $mkCfgs) { $mkCfLines += @(Select-String -LiteralPath $mkC.FullName -SimpleMatch -CaseSensitive -Pattern 'CLOUDFLARE_').Count }
        Write-Output ('CFG_CLOUDFLARE_env_name_lines=' + $mkCfLines)
    } catch { Write-MkErr 'CFG' $_ }
}

# ---- 6 : MANIFEST + zip ----
if (-not $mkHalt) {
    try {
        $mkB = Join-Path $OutDir 'bundle'
        $mkFiles = @(Get-ChildItem -LiteralPath $mkB -Recurse -File | Sort-Object FullName)
        $mkLines = New-Object System.Collections.Generic.List[string]
        foreach ($mkF in $mkFiles) {
            $mkRelF = $mkF.FullName.Substring($mkB.Length + 1).Replace('\', '/')
            $mkLines.Add((Get-MkSha256 $mkF.FullName) + '  ' + $mkRelF)
        }
        $mkMan = Join-Path $mkB 'MANIFEST.sha256'
        [IO.File]::WriteAllText($mkMan, (($mkLines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
        Write-Output ('MK_manifest_files=' + $mkLines.Count)
        Write-Output ('MK_manifest_sha256=' + (Get-MkSha256 $mkMan))
        $mkMB = [math]::Round((($mkFiles | Measure-Object -Property Length -Sum).Sum) / 1MB, 1)
        Write-Output ('MK_bundle_MB=' + $mkMB.ToString($mkInv))
        $mkZip = Join-Path $OutDir ('u15_bundle_' + $Sha.Substring(0, 8) + '.zip')
        Compress-Archive -Path (Join-Path $mkB '*') -DestinationPath $mkZip
        Write-Output ('MK_zip_name=' + (Split-Path -Leaf $mkZip))
        Write-Output ('MK_zip_MB=' + ([math]::Round((Get-Item -LiteralPath $mkZip).Length / 1MB, 1)).ToString($mkInv))
        Write-Output ('MK_zip_sha256=' + (Get-MkSha256 $mkZip))
        $mkSchema = @(Get-ChildItem -LiteralPath (Join-Path $mkB 'api\installer\backoffice') -File -Filter '*.sql' | Sort-Object Name)
        Write-Output ('MK_schema_count=' + $mkSchema.Count)
        foreach ($mkS in $mkSchema) { Write-Output ('MK_schema ' + $mkS.Name + '=' + (Get-MkSha256 $mkS.FullName)) }
    } catch { Write-MkErr 'MK_zip' $_ }
}

Write-Output ('ERR_count=' + $mkErrCount)
Write-Output ('HALT_final=' + $mkHalt)
Write-Output 'DONE exit=0'
