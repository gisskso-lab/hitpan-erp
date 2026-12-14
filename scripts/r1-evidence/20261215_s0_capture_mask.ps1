# =====================================================================
#  DF-E-370-6 retest-5 S0 : capture originals before Z2 + masked copies for git (2026-12-15 PM)
#  Basis = docs/(verification)/(installer)/20261214_DF-E-370-6 retest-5 instruction  section 9-2 S0 + 9-2-1 (list / mask / size rules)
#  Owner decision = DC-699 (2026-12-15) - #29 actions in this script = 0 (reads only; writes 2 folders below)
#
#  Writes ONLY:
#    1) $PrivDir  (default C:\R1\private\T-01-4_<orig-ko>\) = byte copies of originals (outside repo, never pushed)
#    2) $DestDir  (default <repo>\docs\...\T-01\4\<measurePC-orig-ko>\) = masked copies + state + sums
#  Does NOT touch services - registry - firewall - HitPan files (copy reads only).
#  Prints no secret values: only file names (ASCII), sizes, counts, exit code.
#  ASCII-only source on purpose (PS 5.1 reads BOM-less files as ANSI) - Korean path parts are built from code points.
#  Exit: 0 = all captured - 2 = dest/priv folder already exists - 3 = a capture step failed (see FAIL lines)
# =====================================================================
param(
    [string]$Repo = 'C:\R1\hitpan-erp',
    [string]$PrivDir = '',
    [string]$DestDir = ''
)
$ErrorActionPreference = 'Continue'
function U([int[]]$c) { -join ($c | ForEach-Object { [char]$_ }) }
$kVer = U 0xac80, 0xc99d
$kEvi = U 0xc99d, 0xac70
$kRep = (U 0xc2dc, 0xd5d8, 0xc131, 0xc801, 0xc11c) + '_R1'
$kDst = (U 0xc2e4, 0xce21) + 'PC' + (U 0xc6d0, 0xbcf8)
$kOrg = U 0xc6d0, 0xbcf8
if (-not $DestDir) { $DestDir = Join-Path $Repo ("docs\$kVer\$kEvi\$kRep\T-01\4\$kDst") }
if (-not $PrivDir) { $PrivDir = "C:\R1\private\T-01-4_$kOrg" }
if (Test-Path -LiteralPath $DestDir) { Write-Output 'FAIL dest_exists'; exit 2 }
if (Test-Path -LiteralPath $PrivDir) { Write-Output 'FAIL priv_exists'; exit 2 }
New-Item -ItemType Directory -Path $DestDir -Force | Out-Null
New-Item -ItemType Directory -Path $PrivDir -Force | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$fail = 0
$LIMIT = 10MB
$hp = 'C:\Program Files\HitPan'
$sums = New-Object System.Collections.Generic.List[string]
$report = New-Object System.Collections.Generic.List[string]

function Get-Sha([string]$p) { try { (Get-FileHash -LiteralPath $p -Algorithm SHA256 -ErrorAction Stop).Hash.ToLower() } catch { 'unreadable(' + $_.Exception.GetType().Name + ')' } }

# ---------- secret literals (values never printed) ----------
$script:confDenied = 0
$lit = New-Object System.Collections.Generic.List[object]   # @(value, placeholder)
function Add-Lit([string]$v, [string]$ph) {
    if ($null -eq $v) { return }; $v = $v.Trim().Trim('"').Trim("'")
    if ($v.Length -lt 3) { return }
    foreach ($e in $lit) { if ($e[0] -eq $v) { return } }
    $lit.Add(@($v, $ph))
}
foreach ($n in 'DB_PASSWORD', 'JWT_SECRET') { Add-Lit ([Environment]::GetEnvironmentVariable($n, 'Machine')) '<SECRET>' }
Add-Lit ([Environment]::GetEnvironmentVariable('HITPAN_SUBDOMAIN', 'Machine')) '<TENANT>'
$allow = @('localhost', 'hitpan', 'hitpan_erp', 'true', 'false', 'major', 'normal', 'emergency', 'production', 'root', 'utf8mb4', 'mariadb', 'mysql')
foreach ($cf in @("$hp\db.conf", "$hp\hitpan-keys.conf", "$hp\bootstrap.conf", 'C:\ProgramData\HitPan\registry.json')) {
    if (-not (Test-Path -LiteralPath $cf)) { continue }
    try { $txt = [System.IO.File]::ReadAllText($cf, $utf8) } catch { $script:confDenied++; continue }
    $vals = @()
    foreach ($m in [regex]::Matches($txt, '(?m)^\s*[\w.\-]+\s*[=:]\s*(.+?)\s*$')) { $vals += $m.Groups[1].Value }
    foreach ($m in [regex]::Matches($txt, '"[^"]*"\s*:\s*"([^"]*)"')) { $vals += $m.Groups[1].Value }
    foreach ($v in $vals) {
        $t = $v.Trim().Trim(',').Trim().Trim('"').Trim("'")
        if ($t.Length -lt 6) { continue }
        if ($allow -contains $t.ToLower()) { continue }
        if ($t -match '[\\/ ]') { continue }                       # paths / sentences are not secrets
        if ($t -match '^[\d.:\-TZ+]+$') { continue }                # numbers - versions - dates
        Add-Lit $t '<SECRET>'
    }
}
Write-Output ('conf_unreadable={0} (not elevated = env + regex masking only)' -f $script:confDenied)
$litSorted = @($lit | Sort-Object { $_[0].Length } -Descending)

# ---------- mask rules (same shapes as scripts/readonly/20261203_r1_evidence_push_scan.ps1) ----------
$up = $env:USERPROFILE
$rules = @(
    @('userprofile', ('(?i)' + [regex]::Escape($up)), '<USERPROFILE>'),
    @('userprofile_fwd', ('(?i)' + [regex]::Escape($up.Replace('\', '/'))), '<USERPROFILE>'),
    @('key_value', '(?i)[\w.\-]*(password|passwd|pwd|secret|token|apikey|api_key)[\w.\-]*\s*[=:]\s*("[^"]*"|''[^'']*''|[^\s;,&]+)', '<KEY>=<SECRET>'),
    @('opt_value', '(?i)--(password|token)(\s+|=)\S+', '--<OPT> <SECRET>'),
    @('opt_bare', '(?i)--(password|token)\b', '--<OPT>'),
    @('jwt', 'eyJ[A-Za-z0-9_-]{5,}(\.[A-Za-z0-9_-]+)*', '<JWT>'),
    @('ghp', 'ghp_[A-Za-z0-9]{10,}', '<SECRET>'),
    @('github_pat', 'github_pat_[A-Za-z0-9_]{10,}', '<SECRET>'),
    @('sk', '\bsk-[A-Za-z0-9_-]{10,}', '<SECRET>'),
    @('akia', '\bAKIA[0-9A-Z]{16}\b', '<SECRET>'),
    @('private_key', 'BEGIN [A-Z ]*PRIVATE', 'BEGIN <KEYBLOCK>'),
    @('serial', '(?i)\bHITP-[A-Z0-9-]+', '<SERIAL>'),
    @('pw_word', '(?i)passw(or)?d', '<PW>'),
    @('tt_word', '(?i)tunnel_?token', '<TT>'),   # rule NAME must not itself match the scan patterns (mask_report lists names; try1 scan exit 3)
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

function Mask-Text([string]$t, [string]$label) {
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
            $c = 0
            $t = [regex]::Replace($t, $r[1], { param($m) if ($ipAllow -contains $m.Value) { $m.Value } else { $script:ipc++; '<IP>' } })
            continue
        }
        $c = [regex]::Matches($t, $r[1]).Count
        if ($c) { $t = [regex]::Replace($t, $r[1], $r[2].Replace('$', '$$')); $cnt[$r[0]] = $c }
    }
    $script:lastCounts = $cnt
    return $t
}

function Emit([string]$origPath, [string]$name, [string]$textOverride) {
    # origPath = file already copied into $PrivDir (byte original) ; name = ASCII output name
    $script:ipc = 0
    $raw = if ($null -ne $textOverride -and $textOverride -ne '') { $textOverride } else { [System.IO.File]::ReadAllText($origPath, $utf8) }
    $masked = Mask-Text $raw $name
    $cnt = $script:lastCounts; if ($script:ipc) { $cnt['ipv4'] = $script:ipc }
    $out = Join-Path $DestDir $name
    $bytes = $utf8.GetBytes($masked)
    if ($bytes.Length -gt $LIMIT) {
        $lines = $masked -split "`r?`n"
        $head = $lines | Select-Object -First 200
        $tail = $lines | Select-Object -Last 200
        $k1 = @($lines | Where-Object { $_ -match 'HITPAN-INSTALL' }).Count
        $k2 = @($lines | Where-Object { $_ -match '(?i)error' }).Count
        $k3 = @($lines | Where-Object { $_ -match '(?i)fail' }).Count
        $sumTxt = @("# SUMMARY (DC-657 >10MB) masked_bytes=$($bytes.Length) lines=$($lines.Count) HITPAN-INSTALL=$k1 ERROR=$k2 FAIL=$k3", '# ---- head 200 ----') + $head + @('# ---- tail 200 ----') + $tail
        $name = $name -replace '\.txt$|\.log$', '' ; $name = $name + '_summary.txt'
        $out = Join-Path $DestDir $name
        [System.IO.File]::WriteAllText($out, ($sumTxt -join "`n") + "`n", $utf8)
    }
    else { [System.IO.File]::WriteAllBytes($out, $bytes) }
    $sums.Add(('{0}  {1}' -f (Get-Sha $out), $name))
    $sums.Add(('{0}  ORIGINAL-OF:{1}' -f (Get-Sha $origPath), $name))
    $report.Add(('{0} | orig_bytes={1} | out_bytes={2} | masked: {3}' -f $name, (Get-Item -LiteralPath $origPath).Length, (Get-Item -LiteralPath $out).Length, $(if ($cnt.Count) { ($cnt.Keys | ForEach-Object { "$_=$($cnt[$_])" }) -join ' ' } else { 'none' })))
    Write-Output ('OK {0}' -f $name)
}

function Take([string]$src, [string]$name) {
    try {
        $p = Join-Path $PrivDir $name
        Copy-Item -LiteralPath $src -Destination $p -ErrorAction Stop
        Emit $p $name $null
    }
    catch { $script:fail++; Write-Output ('FAIL {0} {1}' -f $name, $_.Exception.GetType().Name) }
}

# ---------- 1 Inno setup logs (12-14) ----------
$sl = @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'Setup Log 2026-12-14 *.txt' -File -ErrorAction SilentlyContinue | Sort-Object Name)
Write-Output ('setuplog_count={0}' -f $sl.Count)
foreach ($f in $sl) { $n = ($f.Name -replace '^Setup Log ', 'setuplog_' -replace ' #', '_' -replace '-', ''); Take $f.FullName $n }
# ---------- 2 db setup diag ----------
$dd = Join-Path $env:LOCALAPPDATA 'Temp\hitpan_dbsetup_diag.log'
if (Test-Path -LiteralPath $dd) { Take $dd 'hitpan_dbsetup_diag.log' } else { Write-Output 'ABSENT hitpan_dbsetup_diag.log' }
# ---------- 3 API / web logs (*.log under Program Files\HitPan) ----------
if (Test-Path -LiteralPath $hp) {
    $lg = @(Get-ChildItem -LiteralPath $hp -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -eq '.log' })
    Write-Output ('hitpan_log_count={0}' -f $lg.Count)
    foreach ($f in $lg) { $rel = $f.FullName.Substring($hp.Length).TrimStart('\') -replace '[\\/ ]', '_'; Take $f.FullName ('app_' + $rel) }
}
else { Write-Output 'ABSENT program_files_hitpan' }
# ---------- 4 watchdog event log (Application - provider HitPanWatchdog) ----------
try {
    $evtx = Join-Path $PrivDir 'watchdog_events.evtx'
    & wevtutil.exe epl Application $evtx "/q:*[System[Provider[@Name='HitPanWatchdog']]]"
    Write-Output ('evtx_export_exit={0}' -f $LASTEXITCODE)
    $ev = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'HitPanWatchdog' } -ErrorAction Stop | Sort-Object TimeCreated)
    $sb = New-Object System.Text.StringBuilder
    foreach ($e in $ev) {
        $msg = if ($e.Message) { ($e.Message -replace "`r?`n", ' / ') } else { '(no message text)' }
        [void]$sb.Append(('{0:yyyy-MM-dd HH:mm:ss.fff} | {1} | {2} | {3}' -f $e.TimeCreated, $e.Id, $e.LevelDisplayName, $msg)).Append("`n")
    }
    $wtxt = Join-Path $PrivDir 'watchdog_events.txt'
    [System.IO.File]::WriteAllText($wtxt, $sb.ToString(), $utf8)
    Write-Output ('watchdog_event_count={0}' -f $ev.Count)
    Emit $wtxt 'watchdog_events.txt' $null
    $sums.Add(('{0}  ORIGINAL-EVTX-OF:watchdog_events.txt' -f (Get-Sha $evtx)))
}
catch { $fail++; Write-Output ('FAIL watchdog_events {0}' -f $_.Exception.GetType().Name) }
# ---------- 5 cloudflared logs ----------
foreach ($d in @((Join-Path $up '.cloudflared'), 'C:\Windows\System32\config\systemprofile\.cloudflared')) {
    $tag = if ($d -like '*systemprofile*') { 'sys' } else { 'user' }
    if (Test-Path -LiteralPath $d -ErrorAction SilentlyContinue) { foreach ($f in @(Get-ChildItem -LiteralPath $d -File -Filter '*.log' -ErrorAction SilentlyContinue)) { Take $f.FullName ("cloudflared_${tag}_" + $f.Name) } }
    else { Write-Output "ABSENT cloudflared_$tag" }
}
# ---------- 6 Z2-before state (names - status - counts only - no values) ----------
try {
    $st = New-Object System.Collections.Generic.List[string]
    $st.Add('# Z2-before state (S0 - item 6) - captured ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))
    $st.Add('## services')
    foreach ($s in @(Get-Service -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '(?i)hitpan|mariadb|mysql|cloudflared' })) { $st.Add(('{0} | {1} | {2}' -f $s.Name, $s.Status, $s.StartType)) }
    $st.Add('## listening ports (port | process)')
    foreach ($c in @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Sort-Object LocalPort -Unique)) {
        $pn = try { (Get-Process -Id $c.OwningProcess -ErrorAction Stop).ProcessName } catch { '?' }
        if (($pn -match '(?i)hitpan|mysqld|mariadb|cloudflared') -or (@(80, 443, 3306, 5234, 5257) -contains $c.LocalPort)) { $st.Add(('{0} | {1}' -f $c.LocalPort, $pn)) }
    }
    $st.Add('## port3306_listen=' + @(Get-NetTCPConnection -State Listen -LocalPort 3306 -ErrorAction SilentlyContinue).Count)
    $st.Add('## uninstall entries (hitpan - mariadb - .net 8 runtime/hosting - vc 2015+)')
    foreach ($k in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*') {
        foreach ($i in @(Get-ItemProperty $k -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -match '(?i)hitpan|mariadb|asp\.net core.* 8\.|hosting|\.net runtime - 8\.|visual c\+\+ 20(15|17|19|22)' })) { $st.Add(('{0} | {1} | {2}' -f $i.PSChildName, $i.DisplayName, $i.DisplayVersion)) }
    }
    $st.Add('## folders')
    foreach ($p in @($hp, 'C:\Program Files\MariaDB 11.4', 'C:\ProgramData\HitPan', (Join-Path $up '.cloudflared'), 'C:\Windows\System32\config\systemprofile\.cloudflared')) { $st.Add(('{0} | exists={1}' -f $p, (Test-Path -LiteralPath $p -ErrorAction SilentlyContinue))) }
    $st.Add('## mysql.exe under Program Files\MariaDB* = ' + @(Get-ChildItem 'C:\Program Files\MariaDB*\bin\mysql.exe' -ErrorAction SilentlyContinue).Count)
    $st.Add('## scheduled tasks HitPan*')
    foreach ($t in @(Get-ScheduledTask -ErrorAction SilentlyContinue | Where-Object { $_.TaskName -like 'HitPan*' })) { $st.Add(('{0} | {1}' -f $t.TaskName, $t.State)) }
    $st.Add('## firewall rules HitPan*')
    foreach ($r in @(Get-NetFirewallRule -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like 'HitPan*' })) { $st.Add(('{0} | {1} | {2}' -f $r.DisplayName, $r.Direction, $r.Enabled)) }
    $st.Add('## system env presence only')
    foreach ($n in 'HITPAN_SUBDOMAIN', 'DB_PASSWORD', 'JWT_SECRET') { $st.Add(('{0} | present={1}' -f ($n -replace 'PASSWORD', 'PW' -replace 'SECRET', 'SK'), [bool][Environment]::GetEnvironmentVariable($n, 'Machine'))) }
    $st.Add('## msiserver')
    $ms = Get-CimInstance Win32_Service -Filter "Name='msiserver'" -ErrorAction SilentlyContinue
    $st.Add(('msiserver | {0} | {1}' -f $ms.State, $ms.StartMode))
    $dm = (Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer' -ErrorAction SilentlyContinue).DisableMSI
    $st.Add(('DisableMSI | {0}' -f $(if ($null -eq $dm) { 'absent' } else { $dm })))
    $st.Add('## temp leftovers')
    $st.Add('is-*.tmp count=' + @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'is-*.tmp' -ErrorAction SilentlyContinue).Count)
    $st.Add('## log files (name | bytes | time)')
    foreach ($f in $sl) { $st.Add(('{0} | {1} | {2:yyyy-MM-dd HH:mm:ss}' -f $f.Name, $f.Length, $f.LastWriteTime)) }
    $sp = Join-Path $PrivDir 'z2_before_state.txt'
    [System.IO.File]::WriteAllText($sp, (($st -join "`n") + "`n"), $utf8)
    Emit $sp 'z2_before_state.txt' $null
}
catch { $fail++; Write-Output ('FAIL z2_before_state {0}' -f $_.Exception.GetType().Name) }
# ---------- 7 secret-bearing files: name - size - sha256 only (no copy to repo) ----------
try {
    $sf = New-Object System.Collections.Generic.List[string]
    $sf.Add('# secret-bearing files: name | bytes | sha256 (content NOT carried - sec 9-2-1 item 7)')
    $cands = @("$hp\db.conf", "$hp\hitpan-keys.conf", "$hp\bootstrap.conf", 'C:\ProgramData\HitPan\registry.json')
    foreach ($d in @((Join-Path $up '.cloudflared'), 'C:\Windows\System32\config\systemprofile\.cloudflared')) { if (Test-Path -LiteralPath $d -ErrorAction SilentlyContinue) { $cands += @(Get-ChildItem -LiteralPath $d -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.json', '.pem', '.yml' } | ForEach-Object { $_.FullName }) } }
    foreach ($p in $cands) { if (Test-Path -LiteralPath $p) { $sf.Add(('{0} | {1} | {2}' -f (Split-Path $p -Leaf), (Get-Item -LiteralPath $p).Length, (Get-Sha $p))) } else { $sf.Add(('{0} | absent' -f (Split-Path $p -Leaf))) } }
    $sp2 = Join-Path $PrivDir 'secret_files_meta.txt'
    [System.IO.File]::WriteAllText($sp2, (($sf -join "`n") + "`n"), $utf8)
    Emit $sp2 'secret_files_meta.txt' $null
}
catch { $fail++; Write-Output ('FAIL secret_files_meta {0}' -f $_.Exception.GetType().Name) }
# ---------- report - sums ----------
$report.Insert(0, ('# mask report (counts only - values 0) - literals_loaded={0} - rules={1} - captured {2}' -f $litSorted.Count, ($rules.Count + $names.Count), (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')))
$report.Add('# note: 4-part version numbers (a.b.c.d <= 255) are masked as <IP> by the ipv4 rule; originals stay in the private folder')
[System.IO.File]::WriteAllText((Join-Path $DestDir 'mask_report.txt'), (($report -join "`n") + "`n"), $utf8)
$sums.Add(('{0}  mask_report.txt' -f (Get-Sha (Join-Path $DestDir 'mask_report.txt'))))
[System.IO.File]::WriteAllText((Join-Path $DestDir 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"), $utf8)
$outFiles = @(Get-ChildItem -LiteralPath $DestDir -File | Sort-Object Name)
Write-Output ('DEST_FILES={0}' -f $outFiles.Count)
Write-Output ('EXPECT=' + (($outFiles | ForEach-Object { $_.Name }) -join ','))
Write-Output ('PRIV_FILES={0}' -f @(Get-ChildItem -LiteralPath $PrivDir -File).Count)
Write-Output ('FAILS={0}' -f $fail)
if ($fail) { exit 3 }
exit 0
