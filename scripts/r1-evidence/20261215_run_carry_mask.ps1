# =====================================================================
#  DF-E-370-6 retest-5 : carry ONE run folder (C:\R1\private\<run>) into the repo evidence folder as masked copies
#  (2026-12-15 PM). Basis = retest-5 instruction sec 6 (:190 ~ :191 folder contents, no secrets, >10MB = summary)
#  + sec 9-2-1 (mask rules :251, size :252) + DC-683 (carry branch, text files only) + DC-682 (photos NOT carried:
#  name - bytes - sha256 only) + DC-691 (originals stay outside the repo).
#  Mask rules = same shapes as 20261215_s0_capture_mask.ps1 (+ business-number shape) so the push scan
#  scripts/readonly/20261203_r1_evidence_push_scan.ps1 sees placeholders only.
#
#  Reads  : $Src (a run OutDir: setup.log - exitcode.txt - run.txt - runner.ps1 - after.txt - SHA256SUMS.txt - capture_*.png,
#           or a C0 / A3 OutDir: c0.log - a3.log - *.reg) ; -LitReg .reg files = secret VALUES to mask (never carried, never printed)
#  Writes : ONLY $DestDir = <Repo>\docs\<verify>\<evidence>\<report_R1>\DF370-6\<Sub>\  (fails if it already exists)
#           text files -> masked copy (same name) ; binary (.png .jpg .reg .evtx ...) -> one line in not_carried_meta.txt
#           + mask_report.txt (counts only) + SHA256SUMS.txt (masked copy sha + ORIGINAL-OF sha)
#  #29 actions = 0. Prints no secret values: names, sizes, counts, exit code only.
#  ASCII-only source on purpose (PS 5.1 reads BOM-less files as ANSI) - Korean path parts are built from code points.
#  Exit: 0 = done | 2 = src missing / dest exists / bad Sub | 3 = a file failed (see FAIL lines)
# =====================================================================
param(
    [Parameter(Mandatory = $true)][string]$Src,
    [Parameter(Mandatory = $true)][string]$Sub,
    [string]$Repo = 'C:\R1\hitpan-erp',
    [string[]]$LitReg = @(),
    [string]$DestRoot = ''
)
$ErrorActionPreference = 'Continue'
function U([int[]]$c) { -join ($c | ForEach-Object { [char]$_ }) }
if ($Sub -notmatch '^[A-Za-z0-9_]+(\\[A-Za-z0-9_]+)*$') { Write-Output 'FAIL bad_sub (ASCII letters - digits - _ - backslash only)'; exit 2 }
if (-not $DestRoot) {
    $kVer = U 0xac80, 0xc99d
    $kEvi = U 0xc99d, 0xac70
    $kRep = (U 0xc2dc, 0xd5d8, 0xc131, 0xc801, 0xc11c) + '_R1'
    $DestRoot = Join-Path $Repo ("docs\$kVer\$kEvi\$kRep\DF370-6")
}
$DestDir = Join-Path $DestRoot $Sub
if (-not (Test-Path -LiteralPath $Src -PathType Container)) { Write-Output 'FAIL src_missing'; exit 2 }
if (Test-Path -LiteralPath $DestDir) { Write-Output 'FAIL dest_exists'; exit 2 }
New-Item -ItemType Directory -Path $DestDir -Force | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$LIMIT = 10MB
$fail = 0
$sums = New-Object System.Collections.Generic.List[string]
$report = New-Object System.Collections.Generic.List[string]
$meta = New-Object System.Collections.Generic.List[string]
function Get-Sha([string]$p) { try { (Get-FileHash -LiteralPath $p -Algorithm SHA256 -ErrorAction Stop).Hash.ToLower() } catch { 'unreadable(' + $_.Exception.GetType().Name + ')' } }

# ---------- secret literals (values never printed) ----------
$lit = New-Object System.Collections.Generic.List[object]   # @(value, placeholder)
function Add-Lit([string]$v, [string]$ph) {
    if ($null -eq $v) { return }; $v = $v.Trim().Trim('"').Trim("'")
    if ($v.Length -lt 3) { return }
    foreach ($e in $lit) { if ($e[0] -eq $v) { return } }
    $lit.Add(@($v, $ph))
}
foreach ($n in 'DB_PASSWORD', 'JWT_SECRET') { Add-Lit ([Environment]::GetEnvironmentVariable($n, 'Machine')) '<SECRET>' }
Add-Lit ([Environment]::GetEnvironmentVariable('HITPAN_SUBDOMAIN', 'Machine')) '<TENANT>'
$regSeen = 0
foreach ($rf in $LitReg) {
    if (-not (Test-Path -LiteralPath $rf)) { Write-Output ('litreg_missing=' + (Split-Path $rf -Leaf)); $fail++; continue }
    $rt = [System.IO.File]::ReadAllText($rf)   # .reg export = UTF-16LE with BOM (detected)
    foreach ($m in [regex]::Matches($rt, '(?im)^\s*"(DB_PASSWORD|JWT_SECRET|HITPAN_SUBDOMAIN)"\s*=\s*"((?:[^"\\]|\\.)*)"')) {
        $regSeen++
        $val = $m.Groups[2].Value -replace '\\\\', '\' -replace '\\"', '"'
        Add-Lit $val $(if ($m.Groups[1].Value -eq 'HITPAN_SUBDOMAIN') { '<TENANT>' } else { '<SECRET>' })
    }
    $hexNames = @([regex]::Matches($rt, '(?im)^\s*"(DB_PASSWORD|JWT_SECRET|HITPAN_SUBDOMAIN)"\s*=\s*hex')).Count
    if ($hexNames) { Write-Output ('litreg_hex_values_not_parsed=' + $hexNames); $fail++ }
}
$litSorted = @($lit | Sort-Object { $_[0].Length } -Descending)
Write-Output ('literals_loaded={0} litreg_values_seen={1}' -f $litSorted.Count, $regSeen)

# ---------- mask rules (shapes of the push scan + s0 mask script; bizno added) ----------
$up = $env:USERPROFILE
$rules = @(
    @('userprofile', ('(?i)' + [regex]::Escape($up)), '<USERPROFILE>'),
    @('userprofile_fwd', ('(?i)' + [regex]::Escape($up.Replace('\', '/'))), '<USERPROFILE>'),
    @('key_value', '(?i)[\w.\-]*(password|passwd|pwd|secret|token|apikey|api_key)[\w.\-]*\s*[=:]\s*(?!(?:True|False)\b)("[^"]*"|''[^'']*''|[^\s;,&]+)', '<KEY>=<SECRET>'),
    @('opt_value', '(?i)--(password|token)(\s+|=)\S+', '--<OPT> <SECRET>'),
    @('opt_bare', '(?i)--(password|token)\b', '--<OPT>'),
    @('jwt', 'eyJ[A-Za-z0-9_-]{5,}(\.[A-Za-z0-9_-]+)*', '<JWT>'),
    @('ghp', 'ghp_[A-Za-z0-9]{10,}', '<SECRET>'),
    @('github_pat', 'github_pat_[A-Za-z0-9_]{10,}', '<SECRET>'),
    @('sk', '\bsk-[A-Za-z0-9_-]{10,}', '<SECRET>'),
    @('akia', '\bAKIA[0-9A-Z]{16}\b', '<SECRET>'),
    @('private_key', 'BEGIN [A-Z ]*PRIVATE', 'BEGIN <KEYBLOCK>'),
    @('serial', '(?i)\bHITP-[A-Z0-9-]+', '<SERIAL>'),
    @('bizno', '(?<![0-9A-Fa-f])\d{3}-\d{2}-\d{5}(?![0-9A-Fa-f])|(?<![0-9A-Fa-f.])\d{10}(?![0-9A-Fa-f.])', '<BIZNO>'),
    @('pw_word', '(?i)passw(or)?d', '<PW>'),
    @('tt_word', '(?i)tunnel_?token', '<TT>'),
    @('secret_eq', '(?i)secret(?=\s*=)', '<SK>'),
    @('api_key_eq', '(?i)api_key(?=\s*=)', '<AK>'),
    @('email', '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}', '<EMAIL>'),
    @('phone_intl', '\+82[-. ]?\(?0?\)?[-. ]?(1[016789]|[2-6][0-9]?)[-. ]?\d{3,4}[-. ]?\d{4}\b', '<PHONE>'),
    @('phone', '\b0(1[016789]|[2-6][0-9]?)[-. ]?\d{3,4}[-. ]?\d{4}\b', '<PHONE>'),
    @('ipv4', '\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b', '<IP>'),
    @('ipv6_full', '(?i)\b[0-9a-f]{1,4}(?::[0-9a-f]{1,4}){7}\b|(?i)\b[0-9a-f]{1,4}::[0-9a-f]{1,4}\b', '<IP6>'),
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

function Get-MaskedText([string]$t) {
    $cnt = [ordered]@{}
    $i = 0
    foreach ($e in $litSorted) {
        $i++
        $rx = '(?i)' + [regex]::Escape($e[0])
        $c = [regex]::Matches($t, $rx).Count
        if ($c) { $t = [regex]::Replace($t, $rx, $e[1].Replace('$', '$$')); $cnt["literal$i"] = $c }
    }
    foreach ($r in ($rules + $names)) {
        if ($r[0] -eq 'ipv4') {
            $t = [regex]::Replace($t, $r[1], { param($m) if ($ipAllow -contains $m.Value) { $m.Value } else { $script:ipc++; '<IP>' } })
            continue
        }
        $c = [regex]::Matches($t, $r[1]).Count
        if ($c) { $t = [regex]::Replace($t, $r[1], $r[2].Replace('$', '$$')); $cnt[$r[0]] = $c }
    }
    $script:lastCounts = $cnt
    return $t
}

$textExt = @('.log', '.txt', '.ps1', '.md', '.csv', '.json', '.ini', '.cnf', '.conf')
$files = @(Get-ChildItem -LiteralPath $Src -File -Force -ErrorAction SilentlyContinue | Sort-Object Name)
$dirs = @(Get-ChildItem -LiteralPath $Src -Directory -Force -ErrorAction SilentlyContinue)
Write-Output ('src_files={0} src_subdirs={1}' -f $files.Count, $dirs.Count)
foreach ($d in $dirs) { $meta.Add(('{0}\ | subdir | not carried' -f $d.Name)) }
foreach ($f in $files) {
    $nm = $f.Name
    $outName = if ($nm -eq 'SHA256SUMS.txt') { 'src_SHA256SUMS.txt' } else { $nm }
    if ($outName -notmatch '^[A-Za-z0-9_.\-]+$') { $outName = 'file_' + (Get-Sha $f.FullName).Substring(0, 12) + $f.Extension.ToLower() }
    try {
        if ($textExt -notcontains $f.Extension.ToLower()) {
            $why = if ($f.Extension -match '(?i)^\.(png|jpe?g|bmp)$') { 'photo (DC-682)' } elseif ($f.Extension -match '(?i)^\.reg$') { 'registry export (may hold secret values)' } else { 'binary / not text' }
            $meta.Add(('{0} | bytes={1} | sha256={2} | {3} | not carried' -f $nm, $f.Length, (Get-Sha $f.FullName), $why))
            Write-Output ('META {0}' -f $nm)
            continue
        }
        $script:ipc = 0
        $raw = [System.IO.File]::ReadAllText($f.FullName)   # BOM detected; default UTF-8
        $masked = Get-MaskedText $raw
        $cnt = $script:lastCounts; if ($script:ipc) { $cnt['ipv4'] = $script:ipc }
        $bytes = $utf8.GetBytes($masked)
        $out = Join-Path $DestDir $outName
        if ($bytes.Length -gt $LIMIT) {
            $lines = $masked -split "`r?`n"
            $k1 = @($lines | Where-Object { $_ -match 'HITPAN-INSTALL' }).Count
            $k2 = @($lines | Where-Object { $_ -match '(?i)error' }).Count
            $k3 = @($lines | Where-Object { $_ -match '(?i)fail' }).Count
            $sumTxt = @("# SUMMARY (DC-657 >10MB) masked_bytes=$($bytes.Length) lines=$($lines.Count) HITPAN-INSTALL=$k1 ERROR=$k2 FAIL=$k3", '# ---- head 200 ----') + ($lines | Select-Object -First 200) + @('# ---- tail 200 ----') + ($lines | Select-Object -Last 200)
            $outName = ($outName -replace '\.[^.]+$', '') + '_summary.txt'
            $out = Join-Path $DestDir $outName
            [System.IO.File]::WriteAllText($out, ($sumTxt -join "`n") + "`n", $utf8)
        }
        else { [System.IO.File]::WriteAllBytes($out, $bytes) }
        $sums.Add(('{0}  {1}' -f (Get-Sha $out), $outName))
        $sums.Add(('{0}  ORIGINAL-OF:{1}' -f (Get-Sha $f.FullName), $outName))
        $report.Add(('{0} | orig_bytes={1} | out_bytes={2} | masked: {3}' -f $outName, $f.Length, (Get-Item -LiteralPath $out).Length, $(if ($cnt.Count) { ($cnt.Keys | ForEach-Object { "$_=$($cnt[$_])" }) -join ' ' } else { 'none' })))
        Write-Output ('OK {0}' -f $outName)
    }
    catch { $fail++; Write-Output ('FAIL {0} {1}' -f $nm, $_.Exception.GetType().Name) }
}
if ($meta.Count) {
    $mp = Join-Path $DestDir 'not_carried_meta.txt'
    [System.IO.File]::WriteAllText($mp, ((@('# files NOT carried (DC-682 photos / registry exports / binary): name | bytes | sha256 - originals stay in the private folder') + $meta) -join "`n") + "`n", $utf8)
    $sums.Add(('{0}  not_carried_meta.txt' -f (Get-Sha $mp)))
}
$report.Insert(0, ('# mask report (counts only - values 0) - literals_loaded={0} - rules={1} - carried {2}' -f $litSorted.Count, ($rules.Count + $names.Count), (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')))
$report.Add('# note: 4-part version numbers (a.b.c.d <= 255) are masked as <IP>; 10-digit runs as <BIZNO>; originals stay in the private folder')
[System.IO.File]::WriteAllText((Join-Path $DestDir 'mask_report.txt'), (($report -join "`n") + "`n"), $utf8)
$sums.Add(('{0}  mask_report.txt' -f (Get-Sha (Join-Path $DestDir 'mask_report.txt'))))
[System.IO.File]::WriteAllText((Join-Path $DestDir 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"), $utf8)
$outFiles = @(Get-ChildItem -LiteralPath $DestDir -File | Sort-Object Name)
Write-Output ('DEST_FILES={0}' -f $outFiles.Count)
Write-Output ('EXPECT=' + (($outFiles | ForEach-Object { $Sub + '\' + $_.Name }) -join ','))
Write-Output ('FAILS={0}' -f $fail)
if ($fail) { exit 3 }
exit 0
