# =====================================================================
#  L2 installer bundle retest-5 (V step 5) : evidence filter (2026-12-22 measurement team)
#  Basis = L2 retest-5 instruction sec 6-1 (path / originals outside repo / >10MB = summary + hash) + sec 6-2
#          (filter rules: regex 0 hits + literal-value 0 hits + files never carried + placeholders + two passes)
#          + test ID L2R5-LEAK. Precedent = 20261215_run_carry_mask.ps1 (same mask shapes, kept).
#  Two modes:
#    Carry (default) : ONE run / C0 folder ($Src, outside repo) -> masked copies in
#                      <Repo>\docs\<verify>\<evidence>\<Report>\<TestId>\<Round>\  (fp_before -> <before>\ ,
#                      fp_after / fp_compare -> <after>\ ; Korean folder names built from code points)
#                      1) literal values loaded from the private source file (+ machine env secrets + -LitReg .reg)
#                      2) raw literal hits counted per file (observation for L2R5-LEAK: a value inside an installer log)
#                      3) mask (literals first, then shapes)  4) scan the MASKED text with the sec 6-2 regex set
#                         + the literals again: any hit = that file is NOT written, the run STOPS (exit 4)
#    ScanOnly        : second pass on the dev PC (PM): sec 6-2 regex set over every text file under -ScanPath
#                      (no literals there) -> file name + hit count only; exit 4 if any hit.
#  Never carried (name / bytes / sha256 only): install-state.txt registry.json db.conf hitpan-keys.conf bootstrap.conf
#    *.json *.reg images binaries. Values are never printed: names, counts, sizes, hashes only.
#  ASCII-only source on purpose (placeholders are written as <NAME> only; no real or real-looking values).
#  2026-12-22 verifier return fixes: F4 (LEAK line + exit 6) - F5 (stage folder outside the repo, moved to the
#    destination only with 0 hits; STOP = stage removed, destination never made) - F12 (source key TENANT_CODE ->
#    literal list as <TENANT>; optional key). F11: the key name env_DB_PASSWORD in fp files becomes env_DB_<PW>
#    (pw_word rule; same in before / after, no value involved).
#  Exit: 0 done | 2 bad args / src missing / dest exists / stage inside repo | 3 a file failed | 4 filter hit after
#        mask (STOP, nothing in the destination) | 5 source file missing or a literal empty
#        6 a value was found in an ORIGINAL file (LEAK line; carrying done; precedence 4 > 6 > 3)
# =====================================================================
param(
    [string]$Src = '',
    [string]$Report = '',
    [string]$TestId = '',
    [string]$Round = '',
    [string]$DestDir = '',
    [string]$Repo = 'C:\R1\hitpan-erp',
    [string]$SrcFile = 'C:\R1\private\l2r5\source.txt',
    [string[]]$LitReg = @(),
    [switch]$ScanOnly,
    [string]$ScanPath = '',
    [string]$StageRoot = ''
)
$ErrorActionPreference = 'Continue'
function U([int[]]$c) { -join ($c | ForEach-Object { [char]$_ }) }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$LIMIT = 10MB
function Get-Sha([string]$p) { try { (Get-FileHash -LiteralPath $p -Algorithm SHA256 -ErrorAction Stop).Hash.ToLower() } catch { 'unreadable(' + $_.Exception.GetType().Name + ')' } }

# ---------- sec 6-2 regex set (scan after mask; must be 0) ----------
$scan = @(
    @('serial_shape', 'HITP-[A-Z0-9]{4}'),
    @('biz_eq', '(?i)\bbiz='),
    @('biznohash', '(?i)bizNoHash'),
    @('parent_pw', '(?i)PARENT_PW'),
    @('input_keys', '(?i)\b(SERIAL|BIZNO|CEO_NAME|PARENT_ID)\s*='),
    @('bizno_shape', '\b\d{3}-?\d{2}-?\d{5}\b'),
    @('pw_eq', '(?i)(Password|Pwd)=[^;<\s]'),
    @('opt_password', '(?i)--password')
)
$textExt = @('.log', '.txt', '.ps1', '.md', '.csv', '.ini', '.cnf')
function Get-ScanHits([string]$t) {
    $h = [ordered]@{}
    foreach ($r in $scan) { $c = [regex]::Matches($t, $r[1]).Count; if ($c) { $h[$r[0]] = $c } }
    return $h
}

# ======================= ScanOnly (dev PC second pass) =======================
if ($ScanOnly) {
    if (-not $ScanPath -or -not (Test-Path -LiteralPath $ScanPath -PathType Container)) { Write-Output 'FAIL scanpath_missing'; exit 2 }
    $tot = 0; $nf = 0
    foreach ($f in @(Get-ChildItem -LiteralPath $ScanPath -File -Recurse -Force | Sort-Object FullName)) {
        $nf++
        $rel = $f.FullName.Substring($ScanPath.TrimEnd('\').Length).TrimStart('\')
        if ($textExt -notcontains $f.Extension.ToLower()) { Write-Output ('SKIP_NONTEXT ' + $rel); continue }
        $hh = Get-ScanHits ([System.IO.File]::ReadAllText($f.FullName))
        $sum = 0; foreach ($k in $hh.Keys) { $sum += $hh[$k] }
        $tot += $sum
        Write-Output ('{0} hits={1}{2}' -f $rel, $sum, $(if ($sum) { ' ' + (($hh.Keys | ForEach-Object { "$_=$($hh[$_])" }) -join ' ') } else { '' }))
    }
    Write-Output ('SCAN files={0} total_hits={1}' -f $nf, $tot)
    if ($tot) { exit 4 }
    exit 0
}

# ======================= Carry =======================
if (-not $Src -or -not (Test-Path -LiteralPath $Src -PathType Container)) { Write-Output 'FAIL src_missing'; exit 2 }
if (-not $DestDir) {
    if (-not $Report -or -not $TestId -or -not $Round) { Write-Output 'FAIL need -Report -TestId -Round (or -DestDir)'; exit 2 }
    if ($TestId -notmatch '^[A-Za-z0-9_-]+$' -or $Round -notmatch '^[A-Za-z0-9_-]+$') { Write-Output 'FAIL bad_testid_or_round (ASCII letters digits _ - only)'; exit 2 }
    $rep = if ($Report -ceq 'R1') { (U 0xC2DC, 0xD5D8, 0xC131, 0xC801, 0xC11C) + '_R1' } else { $Report }
    $DestDir = Join-Path $Repo ('docs\' + (U 0xAC80, 0xC99D) + '\' + (U 0xC99D, 0xAC70) + '\' + $rep + '\' + $TestId + '\' + $Round)
}
if (Test-Path -LiteralPath $DestDir) { Write-Output 'FAIL dest_exists'; exit 2 }
# verifier F5: everything is written to a stage folder OUTSIDE the repo first; moved to $DestDir only with 0 filter hits
if (-not $StageRoot) { $StageRoot = $env:TEMP }
$Stage = Join-Path $StageRoot ('l2r5_mask_' + [guid]::NewGuid().ToString('N').Substring(0, 12))
$repoFull = [System.IO.Path]::GetFullPath($Repo).TrimEnd('\') + '\'
if (([System.IO.Path]::GetFullPath($Stage).TrimEnd('\') + '\').StartsWith($repoFull, [System.StringComparison]::OrdinalIgnoreCase)) { Write-Output 'FAIL stage_inside_repo'; exit 2 }
if (Test-Path -LiteralPath $Stage) { Write-Output 'FAIL stage_exists'; exit 2 }
if (-not (Test-Path -LiteralPath $SrcFile -PathType Leaf)) { Write-Output 'FAIL source_file_missing (literal check impossible)'; exit 5 }
$kBefore = U 0xC804
$kAfter = U 0xB4A4

# ---------- literals (values never printed) ----------
$lit = New-Object System.Collections.Generic.List[object]   # @(value, placeholder)
function Add-Lit([string]$v, [string]$ph) {
    if ($null -eq $v) { return }
    if ($ph -cne '<PPW>') { $v = $v.Trim() }
    if ($v.Length -lt 1) { return }
    foreach ($x in $lit) { if ($x[0] -ceq $v) { return } }
    $lit.Add(@($v, $ph))
}
$srcKeys = @{ 'SERIAL' = '<SERIAL>'; 'WRONG_SERIAL' = '<SERIAL>'; 'BIZNO' = '<BIZNO>'; 'OTHER_BIZNO' = '<BIZNO>'; 'CEO_NAME' = '<CEO>'; 'PARENT_ID' = '<ACCT>'; 'PARENT_PW' = '<PPW>'; 'TENANT_CODE' = '<TENANT>' }
$seenKeys = @{}
foreach ($ln in [System.IO.File]::ReadAllLines($SrcFile)) {
    $q = $ln.IndexOf('='); if ($q -lt 1) { continue }
    $key = $ln.Substring(0, $q).Trim().ToUpperInvariant()
    if (-not $srcKeys.ContainsKey($key)) { continue }
    $val = $ln.Substring($q + 1)
    if ([string]::IsNullOrWhiteSpace($val)) { Write-Output ('FAIL literal_empty key=' + $key); exit 5 }
    $seenKeys[$key] = 1
    Add-Lit $val $srcKeys[$key]
    if ($key -like '*BIZNO') {
        $dg = ($val -replace '[^0-9]', '')
        Add-Lit $dg '<BIZNO>'
        if ($dg.Length -eq 10) { Add-Lit ($dg.Substring(0, 3) + '-' + $dg.Substring(3, 2) + '-' + $dg.Substring(5)) '<BIZNO>' }
    }
}
$val = $null
Write-Output ('source_keys_seen=' + (@($seenKeys.Keys | Sort-Object) -join ','))
foreach ($n in 'DB_PASSWORD', 'JWT_SECRET') { Add-Lit ([Environment]::GetEnvironmentVariable($n, 'Machine')) '<SECRET>' }
Add-Lit ([Environment]::GetEnvironmentVariable('HITPAN_SUBDOMAIN', 'Machine')) '<TENANT>'
foreach ($rf in $LitReg) {
    if (-not (Test-Path -LiteralPath $rf)) { Write-Output ('litreg_missing=' + (Split-Path $rf -Leaf)); continue }
    $rt = [System.IO.File]::ReadAllText($rf)
    foreach ($m in [regex]::Matches($rt, '(?im)^\s*"(DB_PASSWORD|JWT_SECRET|HITPAN_SUBDOMAIN)"\s*=\s*"((?:[^"\\]|\\.)*)"')) {
        Add-Lit ($m.Groups[2].Value -replace '\\\\', '\' -replace '\\"', '"') $(if ($m.Groups[1].Value -eq 'HITPAN_SUBDOMAIN') { '<TENANT>' } else { '<SECRET>' })
    }
}
$litSorted = @($lit | Sort-Object { $_[0].Length } -Descending)
$short = @($litSorted | Where-Object { $_[0].Length -lt 4 }).Count
Write-Output ('literals_loaded={0} short_literals_lt4={1}' -f $litSorted.Count, $short)

# ---------- mask rules (precedent shapes + sec 6-2 keys) ----------
$up = $env:USERPROFILE
$rules = @(
    @('userprofile', ('(?i)' + [regex]::Escape($up)), '<USERPROFILE>'),
    @('userprofile_fwd', ('(?i)' + [regex]::Escape($up.Replace('\', '/'))), '<USERPROFILE>'),
    @('r_inpath', '(?i)C:\\R1\\private\\l2r5\\in\\[^\s"]*', '<INPUT>'),
    @('r_biztag', '(?i)\bbiz=\S*', '<BIZTAG>'),
    @('r_bnh', '(?i)bizNoHash', '<BNH>'),
    @('r_ppwkey', '(?i)PARENT_PW', '<PPW_KEY>'),
    @('r_inkeys', '(?i)\b(SERIAL|BIZNO|CEO_NAME|PARENT_ID)\s*=', '<KEY>='),
    @('key_value', '(?i)[\w.\-]*(password|passwd|pwd|secret|token|apikey|api_key)[\w.\-]*\s*[=:]\s*(?!(?:True|False)\b)("[^"]*"|''[^'']*''|[^\s;,&]+)', '<KEY>=<SECRET>'),
    @('opt_value', '(?i)--(password|token)(\s+|=)\S+', '--<OPT> <SECRET>'),
    @('opt_bare', '(?i)--(password|token)\b', '--<OPT>'),
    @('jwt', 'eyJ[A-Za-z0-9_-]{5,}(\.[A-Za-z0-9_-]+)*', '<JWT>'),
    @('private_key', 'BEGIN [A-Z ]*PRIVATE', 'BEGIN <KEYBLOCK>'),
    @('r_serialshape', '(?i)\bHITP-[A-Z0-9-]+', '<SERIAL>'),
    @('r_bizshape', '\b\d{3}-?\d{2}-?\d{5}\b', '<BIZNO>'),
    @('pw_word', '(?i)passw(or)?d', '<PW>'),
    @('pwd_eq', '(?i)pwd(?=\s*=)', '<PW>'),
    @('tt_word', '(?i)tunnel_?token', '<TT>'),
    @('email', '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}', '<EMAIL>'),
    @('phone', '\b0(1[016789]|[2-6][0-9]?)[-. ]?\d{3,4}[-. ]?\d{4}\b', '<PHONE>'),
    @('ipv4', '\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b', '<IP>'),
    @('ipv6_full', '(?i)\b[0-9a-f]{1,4}(?::[0-9a-f]{1,4}){7}\b', '<IP6>'),
    @('ipv6_tail', '(?i)\b(?:[0-9a-f]{1,4}:){1,7}:(?![0-9a-f:])', '<IP6>'),
    @('ipv6_head', '(?i)(?<![0-9a-f:])::(?:[0-9a-f]{1,4}:)+[0-9a-f]{1,4}\b', '<IP6>'),
    @('short83', '(?i)\\Users\\[^\\\s~]{1,6}~\d', '\Users\<SHORT>'),
    @('tenant_domain', '(?i)\b(?!landing\.|back\.)[a-z0-9-]+\.hitpan\.kr\b', '<TENANT>.hitpan.kr')
)
$names = @()
foreach ($x in @(@($env:USERNAME, '<USER>'), @($env:COMPUTERNAME, '<PC>'), @((Split-Path $up -Leaf), '<USER>'))) {
    if ($x[0] -and $x[0].Length -ge 2) {
        $rx = if ($x[0] -match '^[\x00-\x7F]+$') { '(?i)(?<![\p{L}\p{N}_])' + [regex]::Escape($x[0]) + '(?![\p{L}\p{N}_])' } else { '(?i)' + [regex]::Escape($x[0]) }
        $names += , @('name', $rx, $x[1])
    }
}
$ipAllow = @('0.0.0.0', '127.0.0.1')
# F4 + F12: the tenant code is expected in normal logs (tunnel name) -> masked, but not counted as a LEAK (-NoTenant)
function Get-LitHits([string]$t, [switch]$NoTenant) { $s = 0; foreach ($e in $litSorted) { if ($NoTenant -and $e[1] -ceq '<TENANT>') { continue }; $s += [regex]::Matches($t, ('(?i)' + [regex]::Escape($e[0]))).Count }; return $s }
function Get-MaskedText([string]$t) {
    $cnt = [ordered]@{}
    foreach ($e in $litSorted) {
        $rx = '(?i)' + [regex]::Escape($e[0])
        $c = [regex]::Matches($t, $rx).Count
        if ($c) { $t = [regex]::Replace($t, $rx, $e[1].Replace('$', '$$')); $cnt['literal' + $e[1]] = [int]$cnt['literal' + $e[1]] + $c }
    }
    foreach ($r in ($rules + $names)) {
        if ($r[0] -eq 'ipv4') { $t = [regex]::Replace($t, $r[1], { param($m) if ($ipAllow -contains $m.Value) { $m.Value } else { $script:ipc++; '<IP>' } }); continue }
        $c = [regex]::Matches($t, $r[1]).Count
        if ($c) { $t = [regex]::Replace($t, $r[1], $r[2].Replace('$', '$$')); $cnt[$r[0]] = $c }
    }
    $script:lastCounts = $cnt
    return $t
}

$neverCarry = @('install-state.txt', 'registry.json', 'db.conf', 'hitpan-keys.conf', 'bootstrap.conf')
New-Item -ItemType Directory -Path $Stage -Force | Out-Null
$sums = New-Object System.Collections.Generic.List[string]
$maskRep = New-Object System.Collections.Generic.List[string]
$meta = New-Object System.Collections.Generic.List[string]
$scanRep = New-Object System.Collections.Generic.List[string]
$fail = 0; $stop = $false; $leakN = 0
$files = @(Get-ChildItem -LiteralPath $Src -File -Force -ErrorAction SilentlyContinue | Sort-Object Name)
$dirs = @(Get-ChildItem -LiteralPath $Src -Directory -Force -ErrorAction SilentlyContinue)
Write-Output ('src_files={0} src_subdirs={1}' -f $files.Count, $dirs.Count)
foreach ($d in $dirs) { $meta.Add(('{0}\ | subdir | not carried' -f $d.Name)) }
foreach ($f in $files) {
    $nm = $f.Name
    $sub = ''
    if ($nm -ieq 'fp_before.txt') { $sub = $kBefore } elseif ($nm -ieq 'fp_after.txt' -or $nm -ieq 'fp_compare.txt') { $sub = $kAfter }
    $outName = if ($nm -ieq 'SHA256SUMS.txt') { 'src_SHA256SUMS.txt' } else { $nm }
    if ($outName -notmatch '^[A-Za-z0-9_.\-]+$') { $outName = 'file_' + (Get-Sha $f.FullName).Substring(0, 12) + $f.Extension.ToLower() }
    $relOut = if ($sub) { $sub + '\' + $outName } else { $outName }
    try {
        $isText = $textExt -contains $f.Extension.ToLower()
        if (($neverCarry -contains $nm.ToLower()) -or -not $isText) {
            $why = if ($neverCarry -contains $nm.ToLower()) { 'never carried (sec 6-2)' } elseif ($f.Extension -match '(?i)^\.(png|jpe?g|bmp)$') { 'photo (DC-682)' } elseif ($f.Extension -match '(?i)^\.reg$') { 'registry export' } else { 'binary / not text' }
            $meta.Add(('{0} | bytes={1} | sha256={2} | {3} | not carried' -f $nm, $f.Length, (Get-Sha $f.FullName), $why))
            Write-Output ('META {0}' -f $nm)
            continue
        }
        $raw = [System.IO.File]::ReadAllText($f.FullName)
        $rawLit = Get-LitHits $raw -NoTenant
        $rawTen = (Get-LitHits $raw) - $rawLit
        $script:ipc = 0
        $masked = Get-MaskedText $raw
        $raw = $null
        $cnt = $script:lastCounts; if ($script:ipc) { $cnt['ipv4'] = $script:ipc }
        $post = Get-ScanHits $masked
        $postLit = Get-LitHits $masked
        $postSum = $postLit; foreach ($k in $post.Keys) { $postSum += $post[$k] }
        $scanRep.Add(('{0} | raw_literal_hits={1} | raw_tenant_hits={4} | after_mask_regex_hits={2} | after_mask_literal_hits={3}' -f $relOut, $rawLit, ($postSum - $postLit), $postLit, $rawTen))
        # verifier F4: a value inside the ORIGINAL (L2R5-LEAK observation) goes to the screen + exit 6; carrying goes on
        if ($rawLit -gt 0) { $leakN++; Write-Output ('LEAK file={0} raw_literal_hits={1}' -f $relOut, $rawLit) }
        if ($postSum -gt 0) {
            Write-Output ('BLOCKED {0} after_mask_hits={1} (file not written; STOP)' -f $nm, $postSum)
            $stop = $true; break
        }
        $bytes = $utf8.GetBytes($masked)
        $destSub = if ($sub) { Join-Path $Stage $sub } else { $Stage }
        if (-not (Test-Path -LiteralPath $destSub)) { New-Item -ItemType Directory -Path $destSub -Force | Out-Null }
        if ($bytes.Length -gt $LIMIT) {
            $lines = $masked -split "`r?`n"
            $sumTxt = @("# SUMMARY (DC-657 >10MB) masked_bytes=$($bytes.Length) lines=$($lines.Count) HITPAN-INSTALL=" + @($lines | Where-Object { $_ -match 'HITPAN-INSTALL' }).Count, '# ---- head 200 ----') + ($lines | Select-Object -First 200) + @('# ---- tail 200 ----') + ($lines | Select-Object -Last 200)
            $outName = ($outName -replace '\.[^.]+$', '') + '_summary.txt'
            $relOut = if ($sub) { $sub + '\' + $outName } else { $outName }
            [System.IO.File]::WriteAllText((Join-Path $destSub $outName), ($sumTxt -join "`n") + "`n", $utf8)
        } else { [System.IO.File]::WriteAllBytes((Join-Path $destSub $outName), $bytes) }
        $outPath = Join-Path $destSub $outName
        $sums.Add(('{0}  {1}' -f (Get-Sha $outPath), $relOut))
        $sums.Add(('{0}  ORIGINAL-OF:{1}' -f (Get-Sha $f.FullName), $relOut))
        $maskRep.Add(('{0} | orig_bytes={1} | out_bytes={2} | masked: {3}' -f $relOut, $f.Length, (Get-Item -LiteralPath $outPath).Length, $(if ($cnt.Count) { ($cnt.Keys | ForEach-Object { "$_=$($cnt[$_])" }) -join ' ' } else { 'none' })))
        Write-Output ('OK {0}' -f $relOut)
    }
    catch { $fail++; Write-Output ('FAIL {0} {1}' -f $nm, $_.Exception.GetType().Name) }
}
if ($meta.Count) {
    $mp = Join-Path $Stage 'not_carried_meta.txt'
    [System.IO.File]::WriteAllText($mp, ((@('# files NOT carried (sec 6-2 / DC-682): name | bytes | sha256 - originals stay in the private folder') + $meta) -join "`n") + "`n", $utf8)
    $sums.Add(('{0}  not_carried_meta.txt' -f (Get-Sha $mp)))
}
$scanRep.Insert(0, ('# filter scan (sec 6-2 regex set + literal values; counts only, values 0) - literals_loaded={0} - {1}' -f $litSorted.Count, (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')))
$scanRep.Add(('# result: ' + $(if ($stop) { 'STOP - a file had hits after mask; this folder must NOT be committed' } else { 'after-mask hits 0 in every carried file' })))
[System.IO.File]::WriteAllText((Join-Path $Stage 'filter_scan_measurePC.txt'), (($scanRep -join "`n") + "`n"), $utf8)
$sums.Add(('{0}  filter_scan_measurePC.txt' -f (Get-Sha (Join-Path $Stage 'filter_scan_measurePC.txt'))))
$maskRep.Insert(0, ('# mask report (counts only - values 0) - literals_loaded={0} - rules={1} - carried {2}' -f $litSorted.Count, ($rules.Count + $names.Count), (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')))
$maskRep.Add('# note: 4-part version numbers are masked as <IP>; standalone 10-digit runs as <BIZNO>; originals stay in the private folder')
[System.IO.File]::WriteAllText((Join-Path $Stage 'mask_report.txt'), (($maskRep -join "`n") + "`n"), $utf8)
$sums.Add(('{0}  mask_report.txt' -f (Get-Sha (Join-Path $Stage 'mask_report.txt'))))
[System.IO.File]::WriteAllText((Join-Path $Stage 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"), $utf8)
$litSorted = $null; $lit.Clear()
# ---------- verifier F5: the repo destination gets files only when the after-mask filter found 0 ----------
$stN = @(Get-ChildItem -LiteralPath $Stage -File -Recurse -Force).Count
if ($stop) {
    Remove-Item -LiteralPath $Stage -Recurse -Force -ErrorAction SilentlyContinue
    Write-Output ('STAGE_REMOVED staged_files={0} stage_left={1} dest_exists={2} (STOP: nothing written to the repo destination)' -f $stN, (Test-Path -LiteralPath $Stage), (Test-Path -LiteralPath $DestDir))
} else {
    $destParent = Split-Path -Path $DestDir -Parent
    if (-not (Test-Path -LiteralPath $destParent)) { New-Item -ItemType Directory -Path $destParent -Force | Out-Null }
    try { Move-Item -LiteralPath $Stage -Destination $DestDir -ErrorAction Stop; Write-Output 'MOVED stage -> dest' }
    catch {
        Copy-Item -LiteralPath $Stage -Destination $DestDir -Recurse -Force
        Remove-Item -LiteralPath $Stage -Recurse -Force -ErrorAction SilentlyContinue
        Write-Output ('COPIED stage -> dest (move refused: {0}) stage_left={1}' -f $_.Exception.GetType().Name, (Test-Path -LiteralPath $Stage))
    }
    $dN = @(Get-ChildItem -LiteralPath $DestDir -File -Recurse -Force).Count
    Write-Output ('DEST_FILES={0} staged_files={1} same={2}' -f $dN, $stN, ($dN -eq $stN))
    if ($dN -ne $stN) { $fail++ }
}
Write-Output ('FAILS={0} STOP={1} LEAK_FILES={2}' -f $fail, $stop, $leakN)
if ($stop) { exit 4 }
if ($leakN) { exit 6 }
if ($fail) { exit 3 }
exit 0
