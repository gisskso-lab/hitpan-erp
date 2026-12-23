# u15a_receive_v2.ps1 - 작4 순서 2 세움 1/5 (T2 판) : ①′ 산출 폴더 받기 , 해시 대조 , pub 로 복사 , C2 (실측 PC)
# 옛 판 = u15a_receive.ps1 (zip 받는 꼴 · T1 , T3) 은 지우지 않고 둠 (헌법 1) . 이 판은 T2 (00_설계메모 8절 Q1) 의 ①′ 뒤에 돈다
# 근거 = 실측계획 3절 C2 , 4절 공통(실행본 해시 , 스키마 해시) , 7절 P2 P8 개정
# 하는 일 : Root\build\bundle\MANIFEST.sha256 을 ①′ 회신 값과 대조 -> Root\pub 새 폴더로 복사 -> 한 줄씩 대조 ->
#           실행본 대표 해시 , 스키마 16 파일 해시 (상수 = 고정 SHA 의 git blob 그대로) , 원본(src) 과 같은지 -> C2
# 안 하는 것 : 설치 , 서비스 , 방화벽 , 레지스트리 , 환경 변수 바꿈 , 네트워크 , DB 접속 , 실행 파일 실행 , exit
# 출력 = 키=값 , 설정 파일은 키 이름 , 개수 , 있음/없음만 (값 0) , 마지막 줄 = DONE exit=0 code=OK|HALT|ERR
param(
    [string]$Root = 'C:\R1\u15',
    [string]$ExpectManifestSha = '',
    [string]$ExpectSelfSha = '',
    [switch]$MockMode
)
$ErrorActionPreference = 'Continue'
$rvErrCount = 0
$rvHalt = $false
$rvHaltWhy = ''
$rvInv = [Globalization.CultureInfo]::InvariantCulture

# 스키마 16 파일 기대 해시 = 고정 SHA 355837e9 의 installer/backoffice/*.sql git blob 바이트 그대로 (core.autocrlf=false) 의 sha256
$rvExpectSchema = [ordered]@{
    '00_backoffice_core.sql' = 'ddc836372239a23076be80d65fd3c583a746f0e3eca0a4ec7d2667c4b5f4b168'
    '10_backoffice_payment.sql' = 'e527361a5274183d0df25f55fb0b97ae55f72c8e2e7efd84a4a2acdef81c4839'
    '11_backoffice_payment_z3_approved_at.sql' = 'bc3644b65ba5cc6296823bb599a2f5d6dcb57dec14c19fdc2408595b81f419c9'
    '20_backoffice_telemetry.sql' = '09c21542d28e64cbefb46e9ea2b1ca0fdc3f4a7b8d78dbff905191bd3190a452'
    '30_backoffice_tenants_extra_accounts.sql' = '528bbdd93b041dafb1dd59897af8fd0b2e15e85f99809130f109d5a0e60fca8e'
    '31_backoffice_z2_landing_signups_tenant_fk.sql' = 'f63b2369f9d65110f464f0c4f2519f468e0a8955d1a5379b884f06ce08d063d0'
    '32_backoffice_s2_owner.sql' = '977ba94ec79c5a4bf824789ad634136bcef3c8219867c1ac5befe2833ec2871d'
    '40_backoffice_cs.sql' = '66f40889db0b4ac2d62997f598421577914d5d907333945166c2ddc4b942ec11'
    '41_backoffice_cs_kb.sql' = '070ae03ae25a3e4031dc6161f6eb273dc46b0c31665019d61b0691cef83d8b56'
    '42_backoffice_cs_stages.sql' = 'e693d15df36a674522177b6e186c7cffc32af02051df48fc9b64c404f3b40fd6'
    '43_backoffice_promotion_legacy_align.sql' = '5f44476062f001a6570e76ae60c2420b397f928e2a0849944fd6194007a9e539'
    '44_backoffice_pricing_plan_columns.sql' = '562388b625147a9a7f41256743cca76b68cd0763d798d537c38d6557dbe339ef'
    '45_backoffice_cs_outbound_retention.sql' = '7fb8e89a93fa119e5cd9719c5c97442fb18483dc3e9ea4d04e10f1eab3ade00c'
    '46_backoffice_email_send_history.sql' = 'ba2f00e24d32118678346e93afc957d2040e1aad3b84970cb07651b3dcd08cc7'
    '90_seed_permissions.sql' = '3f39911270d752db011f6582fac380aa2c6e6097d2a0b43fa90aa6af8ad25c37'
    '91_seed_admin.sql' = 'ad455f53e81884f6740f4a51e71154fbf432a7be08e288418d40a70821df70fb'
}

function Write-RvErr {
    param([string]$ErrKey, $ErrRec)
    $rvMsg = ''
    try { $rvMsg = [string]$ErrRec.Exception.GetType().Name } catch { $rvMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $rvMsg)
    $script:rvErrCount++
}

function Set-RvHalt {
    param([string]$Why)
    if (-not $script:rvHalt) { $script:rvHaltWhy = $Why }
    $script:rvHalt = $true
    Write-Output ('HALT=yes reason=' + $Why)
}

function Get-RvSha256 {
    param([string]$FilePath)
    (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash.ToLowerInvariant()
}

$rvNow = [DateTime]::UtcNow
Write-Output ('U15A2_begin_utc=' + $rvNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $rvInv))
Write-Output ('U15A2_begin_kst=' + $rvNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $rvInv))
Write-Output ('ENV_psver=' + $PSVersionTable.PSVersion.ToString())
Write-Output ('ENV_osver=' + [Environment]::OSVersion.Version.ToString())
Write-Output ('ENV_mock=' + [bool]$MockMode)

# ---- A0 : 자기 sha · 쓰기 범위 ----
try {
    $rvSelf = Get-RvSha256 $PSCommandPath
    Write-Output ('A0_self_sha256=' + $rvSelf)
    if ($ExpectSelfSha) {
        if ($rvSelf -ceq $ExpectSelfSha.ToLowerInvariant()) { Write-Output 'A0_self_sha_match=yes' } else { Write-Output 'A0_self_sha_match=no'; Set-RvHalt 'self_sha' }
    } else { Write-Output 'A0_self_sha_match=not_given' }
    $rvFullRoot = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    if ($MockMode) {
        $rvTempFull = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        if ((-not $rvFullRoot.StartsWith($rvTempFull + '\', [StringComparison]::OrdinalIgnoreCase)) -or $rvFullRoot.StartsWith('C:\R1', [StringComparison]::OrdinalIgnoreCase)) { Set-RvHalt 'mock_root_not_under_temp' } else { Write-Output 'A0_root_ok=mock_under_temp' }
    } else {
        if ($rvFullRoot -cne 'C:\R1\u15') { Set-RvHalt 'root_not_C_R1_u15' } else { Write-Output 'A0_root_ok=yes' }
    }
    if (-not $ExpectManifestSha) { Write-Output 'A0_expect_manifest_given=no'; Set-RvHalt 'expect_manifest_not_given' } else { Write-Output 'A0_expect_manifest_given=yes' }
} catch { Write-RvErr 'A0' $_; Set-RvHalt 'A0' }

$rvBundle = Join-Path $rvFullRoot 'build\bundle'
$rvSrcSchema = Join-Path $rvFullRoot 'src\installer\backoffice'
$rvPub = Join-Path $rvFullRoot 'pub'

# ---- A1 : ①′ 산출 폴더 · MANIFEST 해시 ----
if (-not $rvHalt) {
    try {
        $rvManB = Join-Path $rvBundle 'MANIFEST.sha256'
        if (-not (Test-Path -LiteralPath $rvManB -PathType Leaf)) { Write-Output 'A1_bundle_manifest_found=no'; Set-RvHalt 'bundle_manifest_missing' }
        else {
            Write-Output 'A1_bundle_manifest_found=yes'
            $rvManBSha = Get-RvSha256 $rvManB
            Write-Output ('A1_bundle_manifest_sha256=' + $rvManBSha)
            if ($rvManBSha -ceq $ExpectManifestSha.ToLowerInvariant()) { Write-Output 'A1_bundle_manifest_match=yes' } else { Write-Output 'A1_bundle_manifest_match=no'; Set-RvHalt 'bundle_manifest_sha' }
            Write-Output ('A1_bundle_files=' + @(Get-ChildItem -LiteralPath $rvBundle -Recurse -File).Count)
        }
    } catch { Write-RvErr 'A1' $_; Set-RvHalt 'A1' }
}

# ---- A2 : pub 새 폴더로 복사 (있으면 멈춤 , 덮어쓰기 0) ----
if (-not $rvHalt) {
    try {
        if (Test-Path -LiteralPath $rvPub) { Write-Output 'A2_pub_exists_before=yes'; Set-RvHalt 'pub_exists' }
        else {
            Write-Output 'A2_pub_exists_before=no'
            New-Item -ItemType Directory -Path $rvPub -Force | Out-Null
            Copy-Item -Path (Join-Path $rvBundle '*') -Destination $rvPub -Recurse
            Write-Output ('A2_copied_files=' + @(Get-ChildItem -LiteralPath $rvPub -Recurse -File).Count)
        }
    } catch { Write-RvErr 'A2' $_; Set-RvHalt 'A2' }
}

# ---- A3 : MANIFEST 대조 (pub 안) ----
if (-not $rvHalt) {
    try {
        $rvMan = Join-Path $rvPub 'MANIFEST.sha256'
        $rvManSha = Get-RvSha256 $rvMan
        Write-Output ('A3_manifest_sha256=' + $rvManSha)
        if ($rvManSha -ceq $ExpectManifestSha.ToLowerInvariant()) { Write-Output 'A3_manifest_sha_match=yes' } else { Write-Output 'A3_manifest_sha_match=no'; Set-RvHalt 'manifest_sha' }
        $rvLines = @([IO.File]::ReadAllLines($rvMan, [Text.Encoding]::UTF8) | Where-Object { $_.Contains('  ') })
        $rvOk = 0
        $rvBad = 0
        $rvMissing = 0
        $rvListed = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
        foreach ($rvL in $rvLines) {
            $rvParts = $rvL -csplit '  ', 2
            $rvRel = $rvParts[1]
            [void]$rvListed.Add($rvRel)
            $rvFull = Join-Path $rvPub ($rvRel.Replace('/', '\'))
            if (-not (Test-Path -LiteralPath $rvFull -PathType Leaf)) { $rvMissing++; Write-Output ('A3_missing=' + $rvRel); continue }
            if ((Get-RvSha256 $rvFull) -ceq $rvParts[0]) { $rvOk++ } else { $rvBad++; Write-Output ('A3_mismatch=' + $rvRel) }
        }
        $rvExtra = 0
        foreach ($rvF in @(Get-ChildItem -LiteralPath $rvPub -Recurse -File -Force)) {
            $rvRelF = $rvF.FullName.Substring($rvPub.Length + 1).Replace('\', '/')
            if ($rvRelF -ceq 'MANIFEST.sha256') { continue }
            if (-not $rvListed.Contains($rvRelF)) { $rvExtra++; Write-Output ('A3_extra=' + $rvRelF) }
        }
        Write-Output ('A3_manifest_lines=' + $rvLines.Count)
        Write-Output ('A3_hash_ok=' + $rvOk)
        Write-Output ('A3_hash_mismatch=' + $rvBad)
        Write-Output ('A3_missing_count=' + $rvMissing)
        Write-Output ('A3_extra_count=' + $rvExtra)
        if (($rvBad + $rvMissing + $rvExtra) -gt 0) { Set-RvHalt 'manifest_diff' }
    } catch { Write-RvErr 'A3' $_; Set-RvHalt 'A3' }
}

# ---- A4 : 실행본 대표 해시 , 스키마 16 파일 (상수 대조 + 원본 src 와 같은지) ----
if (-not $rvHalt) {
    try {
        foreach ($rvMain in @('api\HitPan.Backoffice.API.dll', 'web\HitPan.Backoffice.dll', 'tools\BCrypt.Net-Next.dll', 'tools\u15_test_rows.sql')) {
            $rvMainFull = Join-Path $rvPub $rvMain
            if (Test-Path -LiteralPath $rvMainFull -PathType Leaf) { Write-Output ('A4_hash ' + $rvMain.Replace('\', '/') + '=' + (Get-RvSha256 $rvMainFull)) }
            else { Write-Output ('A4_hash ' + $rvMain.Replace('\', '/') + '=missing') }
        }
        $rvSchema = @(Get-ChildItem -LiteralPath (Join-Path $rvPub 'api\installer\backoffice') -File -Filter '*.sql' | Sort-Object -Property Name)
        Write-Output ('A4_schema_count=' + $rvSchema.Count)
        $rvConstOk = 0
        $rvSrcSame = 0
        foreach ($rvS in $rvSchema) {
            $rvSh = Get-RvSha256 $rvS.FullName
            $rvExp = $null
            if ($rvExpectSchema.Contains($rvS.Name)) { $rvExp = $rvExpectSchema[$rvS.Name] }
            $rvCm = $(if ($null -eq $rvExp) { 'not_listed' } elseif ($rvSh -ceq $rvExp) { 'yes' } else { 'no' })
            if ($rvCm -ceq 'yes') { $rvConstOk++ }
            $rvSrcF = Join-Path $rvSrcSchema $rvS.Name
            $rvSm = $(if (-not (Test-Path -LiteralPath $rvSrcF -PathType Leaf)) { 'src_missing' } elseif ((Get-RvSha256 $rvSrcF) -ceq $rvSh) { 'yes' } else { 'no' })
            if ($rvSm -ceq 'yes') { $rvSrcSame++ }
            Write-Output ('A4_schema ' + $rvS.Name + '=' + $rvSh + ' const_match=' + $rvCm + ' src_same=' + $rvSm)
        }
        Write-Output ('A4_schema_const_match_count=' + $rvConstOk + '/' + $rvExpectSchema.Count)
        Write-Output ('A4_schema_src_same_count=' + $rvSrcSame)
        if (($rvSchema.Count -ne $rvExpectSchema.Count) -or ($rvConstOk -ne $rvExpectSchema.Count)) { Set-RvHalt 'schema_const' }
    } catch { Write-RvErr 'A4' $_; Set-RvHalt 'A4' }
}

# ---- 5 : C2 (appsettings*.json : Cloudflare 절 , BaseDomain 키 , 환경 변수 이름 줄 수 , 값 0) ----
if (-not $rvHalt) {
    try {
        $rvCfgs = @(Get-ChildItem -LiteralPath $rvPub -Recurse -File | Where-Object { $_.Name -like 'appsettings*.json' } | Sort-Object -Property FullName)
        Write-Output ('C2_cfg_file_count=' + $rvCfgs.Count)
        $rvEnvNameLines = 0
        $rvBaseDomainKeys = 0
        $rvCfSections = 0
        foreach ($rvC in $rvCfgs) {
            $rvRelC = $rvC.FullName.Substring($rvPub.Length + 1).Replace('\', '/')
            $rvRaw = [IO.File]::ReadAllText($rvC.FullName, [Text.Encoding]::UTF8)
            $rvObj = $null
            try { $rvObj = $rvRaw | ConvertFrom-Json } catch { Write-RvErr ('C2_parse_' + $rvRelC) $_ }
            $rvHasCf = $false
            $rvHasBase = $false
            if ($rvObj) {
                $rvHasCf = (@($rvObj.PSObject.Properties | ForEach-Object { $_.Name }) -ccontains 'Cloudflare')
                if ($rvHasCf) { $rvHasBase = (@($rvObj.Cloudflare.PSObject.Properties | ForEach-Object { $_.Name }) -ccontains 'BaseDomain') }
            }
            if ($rvHasCf) { $rvCfSections++ }
            if ($rvHasBase) { $rvBaseDomainKeys++ }
            $rvN = 0
            foreach ($rvEnvName in @('CLOUDFLARE_API_TOKEN', 'CLOUDFLARE_ZONE_ID', 'CLOUDFLARE_ACCOUNT_ID')) {
                $rvN += @(Select-String -LiteralPath $rvC.FullName -SimpleMatch -CaseSensitive -Pattern $rvEnvName).Count
            }
            $rvEnvNameLines += $rvN
            Write-Output ('C2 ' + $rvRelC + ' Cloudflare_section=' + $rvHasCf + ' BaseDomain_key=' + $rvHasBase + ' cf_env_name_lines=' + $rvN)
            $rvRaw = $null
            $rvObj = $null
        }
        Write-Output ('C2_Cloudflare_section_total=' + $rvCfSections)
        Write-Output ('C2_BaseDomain_key_total=' + $rvBaseDomainKeys)
        Write-Output ('C2_cf_env_name_lines_total=' + $rvEnvNameLines)
    } catch { Write-RvErr 'C2' $_ }
}

$rvCode = 'OK'
if ($rvHalt) { $rvCode = 'HALT' } elseif ($rvErrCount -gt 0) { $rvCode = 'ERR' }
Write-Output ('ERR_count=' + $rvErrCount)
Write-Output ('HALT_final=' + $rvHalt)
Write-Output ('HALT_reason=' + $(if ($rvHaltWhy) { $rvHaltWhy } else { 'none' }))
Write-Output ('DONE exit=0 code=' + $rvCode)
