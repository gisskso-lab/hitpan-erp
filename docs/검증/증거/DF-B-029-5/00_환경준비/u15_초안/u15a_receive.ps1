# u15a_receive.ps1 - 작4 순서 2 세움 1/5 : 운반 묶음 받기 , 해시 대조 , 풀기 , C2 (실측 PC)
# 근거 = 실측계획 3절 C2 , 4절 공통(실행본 해시 , 스키마 해시) , 7절 P2 P8
# 하는 일 : zip sha256 대조 -> Root\pub 로 풀기 -> MANIFEST.sha256 한 줄씩 대조 -> 스키마 16 파일 해시 -> C2
# 안 하는 것 : 설치 , 서비스 , 방화벽 , 레지스트리 , 환경 변수 바꿈 , 네트워크 , DB 접속 , 실행 파일 실행 , exit
# 출력 = 키=값 , 설정 파일은 키 이름 , 개수 , 있음/없음만 (값 0)
param(
    [string]$BundleZip = 'C:\R1\u15\in\u15_bundle_355837e9.zip',
    [string]$ExpectZipSha = '3620c44289bbf88a75d846dbde4e69eb4a9e7d686cd83cf74b04c5284d0de8f0',
    [string]$ExpectManifestSha = '19e925234a515b6d0f3092b503bafa2559b96caaf99676ac5be0478f886107f5',
    [string]$Root = 'C:\R1\u15'
)
$ErrorActionPreference = 'Continue'
$raErrCount = 0
$raHalt = $false
$raInv = [Globalization.CultureInfo]::InvariantCulture

function Write-RaErr {
    param([string]$ErrKey, $ErrRec)
    $raMsg = ''
    try { $raMsg = [string]$ErrRec.Exception.GetType().Name } catch { $raMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $raMsg)
    $script:raErrCount++
}

function Get-RaSha256 {
    param([string]$FilePath)
    (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash.ToLowerInvariant()
}

$raNow = [DateTime]::UtcNow
Write-Output ('U15A_begin_utc=' + $raNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $raInv))
Write-Output ('U15A_begin_kst=' + $raNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $raInv))
Write-Output ('ENV_psver=' + $PSVersionTable.PSVersion.ToString())
Write-Output ('ENV_osver=' + [Environment]::OSVersion.Version.ToString())

$raPub = Join-Path $Root 'pub'

# ---- 1 : zip 해시 ----
try {
    if (-not (Test-Path -LiteralPath $BundleZip -PathType Leaf)) { $raHalt = $true; Write-Output 'A1_zip_found=no'; Write-Output 'HALT=yes reason=zip_missing' }
    else {
        Write-Output 'A1_zip_found=yes'
        Write-Output ('A1_zip_bytes=' + (Get-Item -LiteralPath $BundleZip).Length)
        $raZipSha = Get-RaSha256 $BundleZip
        Write-Output ('A1_zip_sha256=' + $raZipSha)
        if ($raZipSha -ceq $ExpectZipSha) { Write-Output 'A1_zip_sha_match=yes' }
        else { $raHalt = $true; Write-Output 'A1_zip_sha_match=no'; Write-Output 'HALT=yes reason=zip_sha' }
    }
} catch { Write-RaErr 'A1_zip' $_; $raHalt = $true }

# ---- 2 : 새 폴더에 풀기 (있으면 멈춤 , 덮어쓰기 0) ----
if (-not $raHalt) {
    try {
        if (Test-Path -LiteralPath $raPub) { $raHalt = $true; Write-Output 'A2_pub_exists_before=yes'; Write-Output 'HALT=yes reason=pub_exists' }
        else {
            Write-Output 'A2_pub_exists_before=no'
            New-Item -ItemType Directory -Path $raPub -Force | Out-Null
            Expand-Archive -LiteralPath $BundleZip -DestinationPath $raPub
            $raCount = @(Get-ChildItem -LiteralPath $raPub -Recurse -File).Count
            Write-Output ('A2_expanded_files=' + $raCount)
        }
    } catch { Write-RaErr 'A2_expand' $_; $raHalt = $true }
}

# ---- 3 : MANIFEST 대조 ----
if (-not $raHalt) {
    try {
        $raMan = Join-Path $raPub 'MANIFEST.sha256'
        $raManSha = Get-RaSha256 $raMan
        Write-Output ('A3_manifest_sha256=' + $raManSha)
        if ($raManSha -ceq $ExpectManifestSha) { Write-Output 'A3_manifest_sha_match=yes' }
        else { $raHalt = $true; Write-Output 'A3_manifest_sha_match=no'; Write-Output 'HALT=yes reason=manifest_sha' }
        $raLines = @([IO.File]::ReadAllLines($raMan, [Text.Encoding]::UTF8) | Where-Object { $_ -like '*  *' })
        $raOk = 0
        $raBad = 0
        $raMissing = 0
        $raListed = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
        foreach ($raL in $raLines) {
            $raParts = $raL -csplit '  ', 2
            $raRel = $raParts[1]
            [void]$raListed.Add($raRel)
            $raFull = Join-Path $raPub ($raRel.Replace('/', '\'))
            if (-not (Test-Path -LiteralPath $raFull -PathType Leaf)) { $raMissing++; Write-Output ('A3_missing=' + $raRel); continue }
            if ((Get-RaSha256 $raFull) -ceq $raParts[0]) { $raOk++ } else { $raBad++; Write-Output ('A3_mismatch=' + $raRel) }
        }
        $raExtra = 0
        foreach ($raF in @(Get-ChildItem -LiteralPath $raPub -Recurse -File)) {
            $raRelF = $raF.FullName.Substring($raPub.Length + 1).Replace('\', '/')
            if ($raRelF -ceq 'MANIFEST.sha256') { continue }
            if (-not $raListed.Contains($raRelF)) { $raExtra++; Write-Output ('A3_extra=' + $raRelF) }
        }
        Write-Output ('A3_manifest_lines=' + $raLines.Count)
        Write-Output ('A3_hash_ok=' + $raOk)
        Write-Output ('A3_hash_mismatch=' + $raBad)
        Write-Output ('A3_missing_count=' + $raMissing)
        Write-Output ('A3_extra_count=' + $raExtra)
        if (($raBad + $raMissing + $raExtra) -gt 0) { $raHalt = $true; Write-Output 'HALT=yes reason=manifest_diff' }
    } catch { Write-RaErr 'A3_manifest' $_; $raHalt = $true }
}

# ---- 4 : 실행본 대표 해시 , 스키마 16 파일 해시 ----
if (-not $raHalt) {
    try {
        foreach ($raMain in @('api\HitPan.Backoffice.API.dll', 'web\HitPan.Backoffice.dll', 'tools\BCrypt.Net-Next.dll', 'tools\u15_test_rows.sql')) {
            $raMainFull = Join-Path $raPub $raMain
            if (Test-Path -LiteralPath $raMainFull -PathType Leaf) { Write-Output ('A4_hash ' + $raMain.Replace('\', '/') + '=' + (Get-RaSha256 $raMainFull)) }
            else { Write-Output ('A4_hash ' + $raMain.Replace('\', '/') + '=missing') }
        }
        $raSchema = @(Get-ChildItem -LiteralPath (Join-Path $raPub 'api\installer\backoffice') -File -Filter '*.sql' | Sort-Object -Property Name)
        Write-Output ('A4_schema_count=' + $raSchema.Count)
        foreach ($raS in $raSchema) { Write-Output ('A4_schema ' + $raS.Name + '=' + (Get-RaSha256 $raS.FullName)) }
    } catch { Write-RaErr 'A4_hash' $_ }
}

# ---- 5 : C2 (appsettings*.json : Cloudflare 절 , BaseDomain 키 , 환경 변수 이름 줄 수 , 값 0) ----
if (-not $raHalt) {
    try {
        $raCfgs = @(Get-ChildItem -LiteralPath $raPub -Recurse -File | Where-Object { $_.Name -like 'appsettings*.json' } | Sort-Object -Property FullName)
        Write-Output ('C2_cfg_file_count=' + $raCfgs.Count)
        $raEnvNameLines = 0
        $raBaseDomainKeys = 0
        $raCfSections = 0
        foreach ($raC in $raCfgs) {
            $raRelC = $raC.FullName.Substring($raPub.Length + 1).Replace('\', '/')
            $raRaw = [IO.File]::ReadAllText($raC.FullName, [Text.Encoding]::UTF8)
            $raObj = $null
            try { $raObj = $raRaw | ConvertFrom-Json } catch { Write-RaErr ('C2_parse_' + $raRelC) $_ }
            $raHasCf = $false
            $raHasBase = $false
            if ($raObj) {
                $raHasCf = (@($raObj.PSObject.Properties | ForEach-Object { $_.Name }) -ccontains 'Cloudflare')
                if ($raHasCf) { $raHasBase = (@($raObj.Cloudflare.PSObject.Properties | ForEach-Object { $_.Name }) -ccontains 'BaseDomain') }
            }
            if ($raHasCf) { $raCfSections++ }
            if ($raHasBase) { $raBaseDomainKeys++ }
            $raN = 0
            foreach ($raEnvName in @('CLOUDFLARE_API_TOKEN', 'CLOUDFLARE_ZONE_ID', 'CLOUDFLARE_ACCOUNT_ID')) {
                $raN += @(Select-String -LiteralPath $raC.FullName -SimpleMatch -CaseSensitive -Pattern $raEnvName).Count
            }
            $raEnvNameLines += $raN
            Write-Output ('C2 ' + $raRelC + ' Cloudflare_section=' + $raHasCf + ' BaseDomain_key=' + $raHasBase + ' cf_env_name_lines=' + $raN)
            $raRaw = $null
            $raObj = $null
        }
        Write-Output ('C2_Cloudflare_section_total=' + $raCfSections)
        Write-Output ('C2_BaseDomain_key_total=' + $raBaseDomainKeys)
        Write-Output ('C2_cf_env_name_lines_total=' + $raEnvNameLines)
    } catch { Write-RaErr 'C2' $_ }
}

Write-Output ('ERR_count=' + $raErrCount)
Write-Output ('HALT_final=' + $raHalt)
Write-Output 'DONE exit=0'
