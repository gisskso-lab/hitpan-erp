# =====================================================================
#  L2 installer bundle retest-5 (V step 5) : S0 / B0 fingerprint - READ ONLY (2026-12-22 measurement team)
#  Basis = docs/(verification)/(install-deploy)/20261222_L2 installer bundle retest-5 instruction
#          sec 3-1 (B0 columns = DF-E-370-6 retest-5 instruction sec 9-3 table + L2 star columns) + sec 0-2 Z7 (P-6).
#  Reads only: no service / registry / firewall / file writes, except the one -OutFile (outside the repo).
#  Prints NO computer name, user name, path under the user profile, env var value, IP or secret:
#    only fixed key names, present/absent, counts, service state, sha256 of fixed files.
#  Line format : key=value (one per line, sorted by the order below). Lines starting with '#' are not compared.
#  -Compare <fp file> : after printing, compares every key with that file (B0 or a bundle start) and prints
#                       DIFF key ... lines (values here are counts / states only).
#  -TmpIgnore <yyyy-MM-dd HH:mm:ss>[] : is-*.tmp folders with these creation times are not counted
#                       (B0 leftovers that are not HitPan, e.g. the 12-14 editor updater folder).
#  ASCII-only source on purpose (PS 5.1 reads BOM-less files as ANSI); saved with UTF-8 BOM anyway.
#  Runtime columns (dotnet_sharedhost_key / aspnetcore8_shared_dirs / vc_x64_Installed / reboot_pending) are never
#    reverted by C0 (verifier F6): take B0 AFTER the runtimes are installed. They are still compared (sec 3-1).
#  2026-12-22 verifier return fixes: F2 (proc_setup by name) - F3 (temp_is_tmp_dirs_hitpan) - F6 (note above).
#  2026-12-22 (2) trace columns (owner 12-22 "wipe every HitPan trace as the manual says"; run 25 cloudflared service
#    install refused by a left EventLog source key): evtlog_src_* / evtlog_src_HitPan_other_count / svc_regkey_* /
#    dir_systemprofile_HitPan. Basis = CS manual sec 2-3, R1 pre-check B1s + B5, installer iss 6-1-3.
#    An OLDER fingerprint file (B0 taken before this change) has none of these keys, so -Compare prints
#    'DIFF <key> base=<missing>' for each of them ON PURPOSE: B0 is taken again with this version (trace columns in).
#    dir_systemprofile_HitPan = 'noadmin' when not elevated (that folder is unreadable to a normal user; Test-Path
#    would say False there = a false clean).
#  Exit: 0 = printed (and same as -Compare) | 1 = differs from -Compare | 2 = -Compare file missing / -OutFile exists
# =====================================================================
param(
    [string]$OutFile = '',
    [string]$Compare = '',
    [string[]]$TmpIgnore = @(),
    [string]$InDir = 'C:\R1\private\l2r5\in'
)
$ErrorActionPreference = 'Continue'
$PSDefaultParameterValues['Test-Path:ErrorAction'] = 'SilentlyContinue'
$utf8 = New-Object System.Text.UTF8Encoding($false)
if ($OutFile -and (Test-Path -LiteralPath $OutFile)) { Write-Output 'FAIL outfile_exists'; exit 2 }
if ($Compare -and -not (Test-Path -LiteralPath $Compare)) { Write-Output 'FAIL compare_missing'; exit 2 }

$PF = 'C:\Program Files\HitPan'
$PD = 'C:\ProgramData\HitPan'
$APPID = '{F4E2A1D0-7BC8-4F31-9E5A-6D8C4B1E2F36}_is1'
$UNK = @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall')
$ENVK = 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment'
$fp = New-Object System.Collections.Generic.List[string]
function Add-Fp([string]$k, $v) { $fp.Add($k + '=' + [string]$v) }
function Get-SvcState([string]$n) { $s = Get-Service -Name $n -ErrorAction SilentlyContinue; if ($s) { [string]$s.Status + '/' + [string]$s.StartType } else { 'none' } }
function Get-ShaShort([string]$p) { if (Test-Path -LiteralPath $p -PathType Leaf) { try { (Get-FileHash -LiteralPath $p -Algorithm SHA256 -ErrorAction Stop).Hash.ToLower() } catch { 'unreadable' } } else { 'absent' } }
function Find-AppKeyPath { foreach ($u in $UNK) { $k = Join-Path $u $APPID; if (Test-Path -LiteralPath $k) { return $k } }; return $null }
function Get-MariaKeyCount { @(foreach ($u in $UNK) { Get-ChildItem -LiteralPath $u -ErrorAction SilentlyContinue | Where-Object { ($_.GetValue('DisplayName') -as [string]) -like 'MariaDB*' } }).Count }

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

# ---- sec 9-3 columns ----
$my = @('C:\Program Files\MariaDB 11.4\bin\mysql.exe', 'C:\Program Files\MariaDB 10.11\bin\mysql.exe', 'C:\Program Files\MySQL\MySQL Server 8.4\bin\mysql.exe')
Add-Fp 'mysql_exe_3paths' @($my | Where-Object { Test-Path -LiteralPath $_ }).Count
Add-Fp 'svc_MariaDB' (Get-SvcState 'MariaDB')
Add-Fp 'svc_HitPanWatchdog' (Get-SvcState 'HitPanWatchdog')
Add-Fp 'svc_cloudflared' (Get-SvcState 'cloudflared')
Add-Fp 'tasks_HitPan-ERP' @(Get-ScheduledTask -TaskName 'HitPan-ERP-*' -ErrorAction SilentlyContinue).Count
foreach ($v in 'HITPAN_SUBDOMAIN', 'DB_PASSWORD', 'JWT_SECRET') { Add-Fp ('env_' + $v) ([bool][Environment]::GetEnvironmentVariable($v, 'Machine')) }
# star: every machine env name starting HITPAN_ (count only; names/values not printed)
$envNames = @((Get-Item -LiteralPath $ENVK -ErrorAction SilentlyContinue).GetValueNames() | Where-Object { $_ -like 'HITPAN_*' })
Add-Fp 'env_HITPAN_star_count' $envNames.Count
Add-Fp 'dir_ProgramFiles_HitPan' (Test-Path -LiteralPath $PF)
Add-Fp 'file_db.conf' (Test-Path -LiteralPath (Join-Path $PF 'db.conf'))
Add-Fp 'file_registry.json' (Test-Path -LiteralPath (Join-Path $PD 'registry.json'))
Add-Fp 'uninstall_app_key' ([bool](Find-AppKeyPath))
$msi = Get-Service -Name msiserver -ErrorAction SilentlyContinue
Add-Fp 'msiserver_starttype' $(if ($msi) { [string]$msi.StartType } else { 'none' })
$dis = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer' -Name DisableMSI -ErrorAction SilentlyContinue).DisableMSI
Add-Fp 'DisableMSI' $(if ($null -eq $dis) { 'absent' } else { [string]$dis })
Add-Fp 'dotnet_sharedhost_key' (Test-Path -LiteralPath 'HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost')
Add-Fp 'aspnetcore8_shared_dirs' @(Get-ChildItem -LiteralPath 'C:\Program Files\dotnet\shared\Microsoft.AspNetCore.App' -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '8.*' }).Count
$vc = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64' -Name Installed -ErrorAction SilentlyContinue).Installed
Add-Fp 'vc_x64_Installed' $(if ($null -eq $vc) { 'absent' } else { [string]$vc })
Add-Fp 'fw_HitPan_rules' @(Get-NetFirewallRule -DisplayName 'HitPan *' -ErrorAction SilentlyContinue).Count
$cf = 0
foreach ($c in @((Join-Path $env:USERPROFILE '.cloudflared'), 'C:\Windows\System32\config\systemprofile\.cloudflared')) { if (Test-Path -LiteralPath $c) { $cf += @(Get-ChildItem -LiteralPath $c -File -Recurse -Force -ErrorAction SilentlyContinue).Count } }
Add-Fp 'cloudflared_cfg_files' $cf
$md = 'C:\Program Files\MariaDB 11.4'
Add-Fp 'dir_MariaDB11.4' (Test-Path -LiteralPath $md)
Add-Fp 'MariaDB11.4_data_subdirs' @(Get-ChildItem -LiteralPath (Join-Path $md 'data') -Directory -ErrorAction SilentlyContinue).Count
Add-Fp 'MariaDB11.4_my.ini_sha256' (Get-ShaShort (Join-Path $md 'data\my.ini'))
Add-Fp 'maria_uninstall_keys' (Get-MariaKeyCount)
# 2026-12-22 verifier F3: only is-*.tmp folders that hold a HitPan-ERP-Setup*.tmp file (same rule as c0 C0-6;
#   other programs' Inno updater folders are neither deleted by C0 nor counted here). Key renamed so an older
#   fingerprint is never compared silently.
$tmpDirs = @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'is-*.tmp' -Directory -Force -ErrorAction SilentlyContinue | Where-Object { ($TmpIgnore -notcontains $_.CreationTime.ToString('yyyy-MM-dd HH:mm:ss')) -and (@(Get-ChildItem -LiteralPath $_.FullName -Filter 'HitPan-ERP-Setup*.tmp' -File -Force -ErrorAction SilentlyContinue).Count -gt 0) })
Add-Fp 'temp_is_tmp_dirs_hitpan' $tmpDirs.Count
Add-Fp 'temp_dbsetup_diag' (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Temp\hitpan_dbsetup_diag.log'))
Add-Fp 'desktop_lnk' (Test-Path -LiteralPath 'C:\Users\Public\Desktop\HitPan ERP.lnk')
Add-Fp 'startmenu_dir' (Test-Path -LiteralPath 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\HitPan ERP')

# ---- L2 star columns (sec 3-1) ----
$st = Join-Path $PD 'install-state.txt'
Add-Fp 'file_install-state.txt' (Test-Path -LiteralPath $st)
$stTok = 'absent'
if (Test-Path -LiteralPath $st) {
    $raw = ''
    try { $raw = [System.IO.File]::ReadAllText($st) } catch { $raw = '' }
    # state token only (started / failed / done); code, at, ver, biz NOT read into the fingerprint
    $stTok = 'other'
    foreach ($w in 'started', 'failed', 'done') { if ($raw.Contains('state=' + $w + ' ')) { $stTok = $w } }
}
Add-Fp 'install-state_state' $stTok
Add-Fp 'in_dir_files' $(if (Test-Path -LiteralPath $InDir) { @(Get-ChildItem -LiteralPath $InDir -File -Force -ErrorAction SilentlyContinue).Count } else { 'nodir' })
Add-Fp 'fw_L2R5-BLOCK_rules' @(Get-NetFirewallRule -DisplayName 'L2R5-BLOCK-*' -ErrorAction SilentlyContinue).Count
# old LOCAL install shape (P-6 / Z7): {app} present and registry.json absent
Add-Fp 'old_local_shape' ((Test-Path -LiteralPath $PF) -and -not (Test-Path -LiteralPath (Join-Path $PD 'registry.json')))
Add-Fp 'file_hitpan-keys.conf_sha256' (Get-ShaShort (Join-Path $PF 'hitpan-keys.conf'))
Add-Fp 'file_registry.json_sha256' (Get-ShaShort (Join-Path $PD 'registry.json'))

# ---- traces as the manual lists them (2026-12-22 (2); presence / count only, names of 'other' keys not printed) ----
$EVA = 'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application'
foreach ($n in 'Cloudflared', 'HitPanWatchdog', 'HitPanSetup') { Add-Fp ('evtlog_src_' + $n) (Test-Path -LiteralPath (Join-Path $EVA $n)) }
$evOther = @(Get-ChildItem -LiteralPath $EVA -ErrorAction SilentlyContinue | Where-Object { ([string]$_.PSChildName) -like 'HitPan*' -and @('HitPanWatchdog', 'HitPanSetup') -notcontains ([string]$_.PSChildName) })
Add-Fp 'evtlog_src_HitPan_other_count' $evOther.Count
# service key left after the service is gone from SCM ('marked for deletion' / half removed)
foreach ($n in 'cloudflared', 'HitPanWatchdog') { Add-Fp ('svc_regkey_' + $n) (Test-Path -LiteralPath ('HKLM:\SYSTEM\CurrentControlSet\Services\' + $n)) }
$SPH = 'C:\Windows\System32\config\systemprofile\AppData\Local\HitPan'
Add-Fp 'dir_systemprofile_HitPan' $(if ($isAdmin) { Test-Path -LiteralPath $SPH } else { 'noadmin' })

# ---- processes (counts only) ----
$procs = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)
Add-Fp 'proc_from_ProgramFiles_HitPan' @($procs | Where-Object { ($_.ExecutablePath -as [string]) -like "$PF\*" }).Count
# 2026-12-22 verifier F2: by NAME only (the EXE and its Inno temp copy HitPan-ERP-Setup-<ver>.tmp); other Inno .tmp = not ours
Add-Fp 'proc_setup' @($procs | Where-Object { ($_.Name -as [string]) -like 'HitPan-ERP-Setup*' }).Count
Add-Fp 'proc_watchdog_uninstall' @($procs | Where-Object { ($_.Name -as [string]) -eq 'HitPan.Watchdog.exe' -and ($_.CommandLine -as [string]) -match '(?i)\buninstall\b' }).Count
Add-Fp 'proc_uninstaller' @($procs | Where-Object { ($_.Name -as [string]) -like '_unins*' -or ($_.Name -as [string]) -like '_iu*' -or ($_.Name -as [string]) -eq 'unins000.exe' }).Count
$rp = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired')
Add-Fp 'reboot_pending' $rp

$head = '# l2r5 fp at=' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' admin=' + $isAdmin + ' keys=' + $fp.Count
Write-Output $head
foreach ($ln in $fp) { Write-Output $ln }
if ($OutFile) { [System.IO.File]::WriteAllLines($OutFile, ([string[]](@($head) + $fp)), $utf8); Write-Output ('# written sha256=' + (Get-ShaShort $OutFile)) }

if ($Compare) {
    $base = @{}
    foreach ($ln in [System.IO.File]::ReadAllLines($Compare)) {
        if ($ln.StartsWith('#') -or $ln.IndexOf('=') -lt 1) { continue }
        $i = $ln.IndexOf('='); $base[$ln.Substring(0, $i)] = $ln.Substring($i + 1)
    }
    $diff = 0; $seen = @{}
    foreach ($ln in $fp) {
        $i = $ln.IndexOf('='); $k = $ln.Substring(0, $i); $v = $ln.Substring($i + 1); $seen[$k] = 1
        if (-not $base.ContainsKey($k)) { $diff++; Write-Output ('DIFF ' + $k + ' base=<missing> now=' + $v) }
        elseif (-not ([string]$base[$k]).Equals($v, [System.StringComparison]::Ordinal)) { $diff++; Write-Output ('DIFF ' + $k + ' base=' + $base[$k] + ' now=' + $v) }
    }
    foreach ($k in $base.Keys) { if (-not $seen.ContainsKey($k)) { $diff++; Write-Output ('DIFF ' + $k + ' base=' + $base[$k] + ' now=<missing>') } }
    Write-Output ('COMPARE diff_keys=' + $diff)
    if ($diff -gt 0) { exit 1 }
}
exit 0
