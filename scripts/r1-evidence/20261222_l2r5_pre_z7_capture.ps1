# L2R5 Z7-2 pre-removal capture (PM 2026-12-22) - COPY / READ ONLY. No delete, no service / registry / firewall change.
# Basis: L2R5 PM decision Z7/Z11 sec 2 + DF-E-370-6 retest-5 instruction sec 9-2-1 (7 items).
# Raw copies stay under C:\R1\private (outside the repo). Secret files: name / size / sha256 only (never copied).
# Prints only relative names, counts, sizes, short hashes. No user name, PC name, path under the profile, value.
param(
  [string]$ParamFile = 'C:\R1\private\l2r5\pre_z7_params.txt',
  [string]$OutRoot = 'C:\R1\private\l2r5\pre_z7',
  [string]$PfDir = 'C:\Program Files\HitPan',
  [string]$PdDir = 'C:\ProgramData\HitPan',
  [string]$SysCf = 'C:\Windows\System32\config\systemprofile\.cloudflared'
)
$ErrorActionPreference = 'Continue'
$utf8 = New-Object System.Text.UTF8Encoding($true)
if (Test-Path -LiteralPath $OutRoot) { Write-Output 'STOP outroot_exists'; exit 2 }
if (-not (Test-Path -LiteralPath $ParamFile)) { Write-Output 'STOP paramfile_missing'; exit 2 }
$prm = @{}
foreach ($ln in [System.IO.File]::ReadAllLines($ParamFile)) { $i = $ln.IndexOf('='); if ($i -gt 0) { $prm[$ln.Substring(0, $i)] = $ln.Substring($i + 1) } }
$uTemp = [string]$prm['USER_TEMP']; $uLocal = [string]$prm['USER_LOCALAPPDATA']; $uProf = [string]$prm['USER_PROFILE']
$rawDir = Join-Path $OutRoot 'raw'
New-Item -ItemType Directory -Force -Path $rawDir | Out-Null
$logFile = Join-Path $OutRoot 'capture_log.txt'
$lines = New-Object System.Collections.Generic.List[string]
function Say([string]$t) { $lines.Add($t); Write-Output $t }
function Get-Sha([string]$p) { try { (Get-FileHash -LiteralPath $p -Algorithm SHA256 -ErrorAction Stop).Hash.ToLower() } catch { 'unreadable' } }
function Sha16([string]$p) { $h = Get-Sha $p; if ($h.Length -ge 16) { $h.Substring(0, 16) } else { $h } }
function Copy-Shared([string]$src, [string]$dst) {
  try {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
    $fsIn = [System.IO.File]::Open($src, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete)
    try { $fsOut = [System.IO.File]::Create($dst); try { $fsIn.CopyTo($fsOut) } finally { $fsOut.Close() } } finally { $fsIn.Close() }
    return $true
  } catch { return $false }
}
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
Say ('CAP START at=' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' admin=' + $isAdmin + ' params=' + $prm.Count)
$failCount = 0
function Cap-Item([string]$tag, [string]$src, [string]$rel) {
  $dst = Join-Path $rawDir $rel
  if (Copy-Shared $src $dst) {
    $a = (Get-Item -LiteralPath $src).Length; $b = (Get-Item -LiteralPath $dst).Length
    Say ('CAP ' + $tag + ' rel=' + $rel + ' bytes=' + $b + ' src_bytes=' + $a + ' sha16=' + (Sha16 $dst))
  } else { $script:failCount++; Say ('FAIL ' + $tag + ' rel=' + $rel) }
}
# 1 Inno setup logs (user TEMP)
$sl = @(); if ($uTemp -and (Test-Path -LiteralPath $uTemp)) { $sl = @(Get-ChildItem -LiteralPath $uTemp -Filter 'Setup Log *.txt' -File -Force -ErrorAction SilentlyContinue) }
Say ('ITEM1 setup_logs=' + $sl.Count)
foreach ($x in $sl) { Cap-Item 'item1' $x.FullName ('1_setuplog\' + $x.Name) }
# 2 DB setup diag log
$dg = ''; if ($uLocal) { $dg = Join-Path $uLocal 'Temp\hitpan_dbsetup_diag.log' }
if ($dg -and (Test-Path -LiteralPath $dg)) { Cap-Item 'item2' $dg '2_dbsetup\hitpan_dbsetup_diag.log' } else { Say 'ITEM2 dbsetup_diag=absent' }
# 3 API / web logs under {app} (*.log, keep relative path)
$al = @(); if (Test-Path -LiteralPath $PfDir) { $al = @(Get-ChildItem -LiteralPath $PfDir -Filter '*.log' -File -Recurse -Force -ErrorAction SilentlyContinue) }
Say ('ITEM3 app_logs=' + $al.Count)
foreach ($x in $al) { Cap-Item 'item3' $x.FullName ('3_applogs\' + $x.FullName.Substring($PfDir.Length).TrimStart('\')) }
# 4 watchdog event log (Application, provider HitPanWatchdog): text lines + evtx original
$evTxt = Join-Path $rawDir '4_watchdog\watchdog_events.txt'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $evTxt) | Out-Null
$ev = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'HitPanWatchdog' } -ErrorAction SilentlyContinue)
$evLines = @($ev | Sort-Object TimeCreated | ForEach-Object { $_.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss') + ' id=' + $_.Id + ' lvl=' + $_.LevelDisplayName + ' | ' + (([string]$_.Message) -replace "`r?`n", ' / ') })
[System.IO.File]::WriteAllLines($evTxt, [string[]]$evLines, $utf8)
Say ('CAP item4 rel=4_watchdog\watchdog_events.txt events=' + $ev.Count + ' sha16=' + (Sha16 $evTxt))
$evx = Join-Path $rawDir '4_watchdog\watchdog_events.evtx'
& wevtutil.exe epl Application $evx "/q:*[System[Provider[@Name='HitPanWatchdog']]]" 2>$null
if (Test-Path -LiteralPath $evx) { Say ('CAP item4 rel=4_watchdog\watchdog_events.evtx bytes=' + (Get-Item -LiteralPath $evx).Length + ' (not carried)') } else { $failCount++; Say 'FAIL item4 evtx' }
# 5 cloudflared logs (*.log only); credential files -> item7 meta
$cfDirs = @(); if ($uProf) { $cfDirs += (Join-Path $uProf '.cloudflared') }; $cfDirs += $SysCf
$k = 0
foreach ($cd in $cfDirs) {
  $k++
  if (-not (Test-Path -LiteralPath $cd)) { Say ('ITEM5 cfdir' + $k + '=absent'); continue }
  $cl = @(Get-ChildItem -LiteralPath $cd -Filter '*.log' -File -Recurse -Force -ErrorAction SilentlyContinue)
  Say ('ITEM5 cfdir' + $k + ' logs=' + $cl.Count)
  foreach ($x in $cl) { Cap-Item 'item5' $x.FullName ('5_cloudflared\cfdir' + $k + '\' + $x.Name) }
}
# 6 state right before removal (no values)
$st = New-Object System.Collections.Generic.List[string]
foreach ($sn in 'MariaDB', 'HitPanWatchdog', 'cloudflared', 'msiserver') { $sv = Get-Service -Name $sn -ErrorAction SilentlyContinue; $st.Add('svc_' + $sn + '=' + $(if ($sv) { [string]$sv.Status + '/' + [string]$sv.StartType } else { 'none' })) }
foreach ($pt in 3306, 5234, 5257) { $st.Add('listen_' + $pt + '=' + @(Get-NetTCPConnection -LocalPort $pt -State Listen -ErrorAction SilentlyContinue).Count) }
foreach ($u in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall') {
  Get-ChildItem -LiteralPath $u -ErrorAction SilentlyContinue | ForEach-Object { $dn = [string]$_.GetValue('DisplayName'); if ($dn -like 'HitPan*' -or $dn -like 'MariaDB*') { $st.Add('uninstall_entry=' + $dn + ' | ' + [string]$_.GetValue('DisplayVersion')) } }
}
if (Test-Path -LiteralPath $PfDir) { $st.Add('app_top=' + ((@(Get-ChildItem -LiteralPath $PfDir -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }) | Sort-Object) -join ',')) }
$st.Add('tasks_HitPan=' + ((@(Get-ScheduledTask -ErrorAction SilentlyContinue | Where-Object { $_.TaskName -like 'HitPan*' } | ForEach-Object { $_.TaskName + ':' + [string]$_.State }) | Sort-Object) -join ','))
$st.Add('fw_HitPan=' + ((@(Get-NetFirewallRule -DisplayName 'HitPan *' -ErrorAction SilentlyContinue | ForEach-Object { $_.DisplayName }) | Sort-Object) -join ','))
foreach ($v in 'HITPAN_SUBDOMAIN', 'DB_PASSWORD', 'JWT_SECRET') { $st.Add('env_' + $v.Replace('PASSWORD', 'PW') + '_present=' + [bool][Environment]::GetEnvironmentVariable($v, 'Machine')) }
$procs = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)
$pf = @($procs | Where-Object { ($_.ExecutablePath -as [string]) -like ($PfDir + '\*') })
$st.Add('pf_procs=' + $pf.Count + ' names=' + ((@($pf | ForEach-Object { $_.Name }) | Sort-Object) -join ','))
foreach ($x in @($al + $sl)) { $st.Add('logfile ' + $x.Name + ' bytes=' + $x.Length + ' lastwrite=' + $x.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')) }
$stFile = Join-Path $rawDir '6_state\state_before_removal.txt'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $stFile) | Out-Null
[System.IO.File]::WriteAllLines($stFile, [string[]]$st, $utf8)
Say ('CAP item6 lines=' + $st.Count + ' pf_procs=' + $pf.Count + ' sha16=' + (Sha16 $stFile))
# 7 secret files: name / size / sha256 only
$meta = New-Object System.Collections.Generic.List[string]
$sec = @()
if (Test-Path -LiteralPath $PfDir) { $sec += @(Get-ChildItem -LiteralPath $PfDir -File -Recurse -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -in @('db.conf', 'hitpan-keys.conf', 'bootstrap.conf') }) }
if (Test-Path -LiteralPath (Join-Path $PdDir 'registry.json')) { $sec += Get-Item -LiteralPath (Join-Path $PdDir 'registry.json') }
foreach ($cd in $cfDirs) { if (Test-Path -LiteralPath $cd) { $sec += @(Get-ChildItem -LiteralPath $cd -File -Recurse -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '*.json' -or $_.Name -eq 'cert.pem' -or $_.Name -like 'config.y*ml' }) } }
foreach ($x in $sec) { $meta.Add('secret_meta name=' + $x.Name + ' bytes=' + $x.Length + ' sha256=' + (Get-Sha $x.FullName)) }
$metaFile = Join-Path $rawDir '7_secret_meta\not_carried_meta.txt'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $metaFile) | Out-Null
[System.IO.File]::WriteAllLines($metaFile, [string[]]$meta, $utf8)
Say ('CAP item7 secret_files=' + $sec.Count + ' (meta only)')
# manifest
$all = @(Get-ChildItem -LiteralPath $rawDir -File -Recurse -Force)
$man = @($all | ForEach-Object { (Get-Sha $_.FullName) + '  ' + $_.FullName.Substring($rawDir.Length).TrimStart('\') + '  ' + $_.Length })
[System.IO.File]::WriteAllLines((Join-Path $OutRoot 'SHA256SUMS_raw.txt'), [string[]]$man, $utf8)
Say ('CAP files=' + $all.Count + ' total_bytes=' + (($all | Measure-Object Length -Sum).Sum) + ' fail=' + $failCount)
Say ('CAP END rc=' + $(if ($failCount -eq 0) { 0 } else { 3 }))
[System.IO.File]::WriteAllLines($logFile, [string[]]$lines, $utf8)
if ($failCount -ne 0) { exit 3 }
exit 0
