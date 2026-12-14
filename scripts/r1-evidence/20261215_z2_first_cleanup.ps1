# =====================================================================
#  DF-E-370-6 retest-5 S2 : Z2 (b) first cleanup of installed 1.3.69 on the measurement PC (2026-12-15 PM)
#  Basis = docs/(verification)/(installer)/20261214_DF-E-370-6 retest-5 instruction  sec 9-2 S2 + sec 9-3 C0 + sec 9-5 A10
#  Owner approval = DC-699 (2026-12-15 "approve as recommended") - #29 A10 = uninstaller 1x, watchdog kill max 1x,
#                   C0-2..C0-6 1x, MariaDB removal 1x. C0-0 reg export first (no undo for A10).
#  Observation only: DF-E-377-(2) uninstaller hang (O1 times, O5 services left) - not graded.
#
#  Must run ELEVATED (Start-Process -Verb RunAs). Appends each line to $OutDir\z2.log (outside repo); last line END.
#  Prints no secret values: names, counts, exit codes, times only.
#  -DryRun : reads only, prints what it WOULD do (no writes at all, no OutDir).
#  ASCII-only source on purpose (PS 5.1 reads BOM-less files as ANSI).
#  Exit: 0 = done, fingerprint printed | 2 = not admin / outdir exists | 3 = C0-0 export 0 files
#        4 = watchdog-uninstall process count != 1 at 3 min | 5 = still not finished 3 min after kill
#        6 = service not STOPPED in 30 s | 7 = msiserver precondition / MariaDB product code count != 1
# =====================================================================
param(
    [string]$OutDir = 'C:\R1\private\Z2_20261215',
    [switch]$DryRun
)
$ErrorActionPreference = 'Continue'
$PSDefaultParameterValues['Test-Path:ErrorAction'] = 'SilentlyContinue'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$script:logReady = $false
$utf8 = New-Object System.Text.UTF8Encoding($false)
function L([string]$s) { $t = (Get-Date -Format 'HH:mm:ss') + ' ' + $s; Write-Output $t; if ($script:logReady) { [System.IO.File]::AppendAllText((Join-Path $OutDir 'z2.log'), $t + "`r`n", $utf8) } }
function Save { if ($script:logReady) { [System.IO.File]::AppendAllText((Join-Path $OutDir 'z2.log'), "END`r`n", $utf8) } }
function Quit([int]$code, [string]$why) { L ("EXIT=$code $why"); Save; exit $code }

L ("Z2 start dry=$([bool]$DryRun) admin=$isAdmin")
if (-not $DryRun) {
    if (-not $isAdmin) { Write-Output 'FAIL not_admin'; exit 2 }
    if (Test-Path -LiteralPath $OutDir) { Write-Output 'FAIL outdir_exists'; exit 2 }
    New-Item -ItemType Directory -Path $OutDir | Out-Null
    $script:logReady = $true
    L 'log ready (appended line by line; last line END = finished)'
}

$APPID = '{F4E2A1D0-7BC8-4F31-9E5A-6D8C4B1E2F36}_is1'
$UN = @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall')
function Find-AppKey { foreach ($u in $UN) { $p = Join-Path $u $APPID; if (Test-Path -LiteralPath $p) { return $p } }; return $null }
function Find-MariaKeys { @(foreach ($u in $UN) { Get-ChildItem -LiteralPath $u -ErrorAction SilentlyContinue | Where-Object { ($_.GetValue('DisplayName') -as [string]) -like 'MariaDB 11.4*' } }) }
function RegPath([string]$psPath) { $psPath -replace '^HKLM:\\', 'HKLM\' -replace '^Microsoft\.PowerShell\.Core\\Registry::HKEY_LOCAL_MACHINE\\', 'HKLM\' }
function Unins-Alive { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '_unins*' -or $_.Name -like '_iu*' -or $_.Name -eq 'unins000' }).Count }
function Svc-State([string]$n) { $s = Get-Service -Name $n -ErrorAction SilentlyContinue; if ($s) { "$($s.Status)/$($s.StartType)" } else { 'none' } }

# ---------- C0-0 reg export ----------
$app = Find-AppKey
$mk = Find-MariaKeys
L ("C0-0 app_key=" + [bool]$app + " maria_keys=" + $mk.Count)
$exp = @()
if ($app) { $exp += , @((RegPath $app), 'uninstall_app.reg') }
$i = 0; foreach ($k in $mk) { $i++; $exp += , @((RegPath $k.PSPath), "uninstall_maria$i.reg") }
$exp += , @('HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment', 'system_env.reg')
if ($DryRun) { L ("C0-0 would export " + $exp.Count) } else {
    foreach ($e in $exp) { & reg.exe export $e[0] (Join-Path $OutDir $e[1]) /y | Out-Null; L ("C0-0 export " + $e[1] + " rc=$LASTEXITCODE") }
    $n = @(Get-ChildItem -LiteralPath $OutDir -Filter *.reg -File | Where-Object { $_.Length -gt 0 }).Count
    L ("C0-0 exported_files=$n")
    if ($n -lt 1) { Quit 3 'export_zero' }
}

# ---------- C0-1 uninstaller (DF-E-377-(2) observation) ----------
L ("O5-before svc HitPanWatchdog=" + (Svc-State 'HitPanWatchdog') + " cloudflared=" + (Svc-State 'cloudflared') + " MariaDB=" + (Svc-State 'MariaDB'))
if ($app) {
    $us = (Get-ItemProperty -LiteralPath $app).UninstallString -as [string]
    $exe = ($us -replace '^\s*"([^"]+)".*$', '$1').Trim()
    L ("C0-1 uninstaller_exists=" + (Test-Path -LiteralPath $exe) + " name=" + (Split-Path $exe -Leaf))
    if (-not $DryRun) {
        $t0 = Get-Date
        L ("O1 unins_start=" + $t0.ToString('HH:mm:ss'))
        $p = Start-Process -FilePath $exe -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru
        # no unbounded WaitForExit here: on 2026-12-15 Z2 (blob ef6ab10a) unins000 itself never exited while the
        # uninstall watchdog hung, so the 3-min branch below was never reached. unins000 is counted in Unins-Alive.
        $deadline = $t0.AddSeconds(180)
        while ((Unins-Alive) -gt 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 5 }
        if ((Unins-Alive) -gt 0) {
            $wd = @(Get-CimInstance Win32_Process -Filter "Name='HitPan.Watchdog.exe'" | Where-Object { $_.CommandLine -match '(?i)\buninstall\b' })
            L ("O1 not_done_at_3min unins_alive=" + (Unins-Alive) + " watchdog_uninstall_count=" + $wd.Count)
            if ($wd.Count -ne 1) { Quit 4 'watchdog_uninstall_count_not_1' }
            Stop-Process -Id $wd[0].ProcessId -Force -ErrorAction SilentlyContinue
            L ("C0-1 watchdog_killed=1 at " + (Get-Date -Format 'HH:mm:ss'))
            $d2 = (Get-Date).AddSeconds(180)
            while ((Unins-Alive) -gt 0 -and (Get-Date) -lt $d2) { Start-Sleep -Seconds 5 }
            if ((Unins-Alive) -gt 0) { Quit 5 'still_running_3min_after_kill' }
        } else { L 'C0-1 watchdog_killed=0' }
        $t1 = Get-Date
        L ("C0-1 unins000_exited=" + $p.HasExited + " exit=" + $(if ($p.HasExited) { $p.ExitCode } else { 'n/a' }))
        L ("O1 unins_end=" + $t1.ToString('HH:mm:ss') + " seconds=" + [int]($t1 - $t0).TotalSeconds)
        L ("C0-1 app_key_after=" + [bool](Find-AppKey))
    }
} else { L 'C0-1 no_app_key (skip uninstaller)' }
L ("O5-after svc HitPanWatchdog=" + (Svc-State 'HitPanWatchdog') + " cloudflared=" + (Svc-State 'cloudflared') + " MariaDB=" + (Svc-State 'MariaDB'))

# ---------- C0-2 services ----------
foreach ($sn in 'HitPanWatchdog', 'cloudflared') {
    $s = Get-Service -Name $sn -ErrorAction SilentlyContinue
    if (-not $s) { L ("C0-2 $sn none"); continue }
    if ($DryRun) { L ("C0-2 $sn would stop+delete state=" + (Svc-State $sn)); continue }
    if ($s.Status -ne 'Stopped') { & sc.exe stop $sn | Out-Null; $s.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30)) 2>$null }
    $s.Refresh(); if ($s.Status -ne 'Stopped') { Quit 6 "svc_not_stopped_$sn" }
    & sc.exe delete $sn | Out-Null; L ("C0-2 $sn delete rc=$LASTEXITCODE")
}

# ---------- C0-3 scheduled tasks ----------
$tk = @(Get-ScheduledTask -TaskName 'HitPan-ERP-*' -ErrorAction SilentlyContinue)
L ("C0-3 tasks=" + $tk.Count)
if (-not $DryRun) { foreach ($t in $tk) { Unregister-ScheduledTask -TaskName $t.TaskName -TaskPath $t.TaskPath -Confirm:$false }; L ("C0-3 tasks_left=" + @(Get-ScheduledTask -TaskName 'HitPan-ERP-*' -ErrorAction SilentlyContinue).Count) }

# ---------- C0-4 system env (presence only) ----------
foreach ($v in 'HITPAN_SUBDOMAIN', 'DB_PASSWORD', 'JWT_SECRET') {
    $has = [bool][Environment]::GetEnvironmentVariable($v, 'Machine')
    if ($has -and -not $DryRun) { [Environment]::SetEnvironmentVariable($v, $null, 'Machine') }
    L ("C0-4 $v present_before=$has present_after=" + [bool][Environment]::GetEnvironmentVariable($v, 'Machine'))
}

# ---------- C0-5 firewall ----------
$fw = @(Get-NetFirewallRule -DisplayName 'HitPan *' -ErrorAction SilentlyContinue)
L ("C0-5 fw_rules=" + $fw.Count)
if (-not $DryRun -and $fw.Count) { $fw | Remove-NetFirewallRule; L ("C0-5 fw_left=" + @(Get-NetFirewallRule -DisplayName 'HitPan *' -ErrorAction SilentlyContinue).Count) }

# ---------- C0-6 files / shortcuts / leftover uninstall key ----------
$paths = @('C:\Program Files\HitPan', 'C:\ProgramData\HitPan\registry.json', (Join-Path $env:USERPROFILE '.cloudflared'), 'C:\Windows\System32\config\systemprofile\.cloudflared', (Join-Path $env:LOCALAPPDATA 'Temp\hitpan_dbsetup_diag.log'), 'C:\Users\Public\Desktop\HitPan ERP.lnk', 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\HitPan ERP')
$paths += @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'is-*.tmp' -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })
foreach ($p in $paths) {
    $ex = Test-Path -LiteralPath $p
    if ($ex -and -not $DryRun) { Remove-Item -LiteralPath $p -Recurse -Force -ErrorAction SilentlyContinue }
    $nm = if ($p -like "$env:TEMP\is-*") { 'TEMP\is-*.tmp' } else { $p -replace [regex]::Escape($env:USERPROFILE), '<USERPROFILE>' }
    L ("C0-6 $nm existed=$ex left=" + (Test-Path -LiteralPath $p))
}
$pd = 'C:\ProgramData\HitPan'
if ((Test-Path -LiteralPath $pd) -and -not $DryRun -and @(Get-ChildItem -LiteralPath $pd -Force -ErrorAction SilentlyContinue).Count -eq 0) { Remove-Item -LiteralPath $pd -Force }
L ("C0-6 ProgramData\HitPan left=" + (Test-Path -LiteralPath $pd))
$app2 = Find-AppKey
if ($app2 -and -not $DryRun) { Remove-Item -LiteralPath $app2 -Recurse -Force }
L ("C0-6 app_key_before=" + [bool]$app2 + " after=" + [bool](Find-AppKey))

# ---------- C0-7 MariaDB removal (next start = B0) ----------
$msi = Get-Service -Name msiserver -ErrorAction SilentlyContinue
$dis = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer' -Name DisableMSI -ErrorAction SilentlyContinue).DisableMSI
L ("C0-7 msiserver_starttype=" + $msi.StartType + " DisableMSI=" + $(if ($null -eq $dis) { 'absent' } else { $dis }))
if ($msi.StartType -ne 'Manual' -or $null -ne $dis) { Quit 7 'msiserver_precondition' }
$pc = @(Find-MariaKeys | Where-Object { $_.PSChildName -match '^\{[0-9A-Fa-f-]{36}\}$' })
L ("C0-7 maria_product_codes=" + $pc.Count)
if ($pc.Count -ne 1) { Quit 7 'maria_product_code_count_not_1' }
if (-not $DryRun) {
    $ms = Get-Service -Name MariaDB -ErrorAction SilentlyContinue
    if ($ms -and $ms.Status -ne 'Stopped') { & sc.exe stop MariaDB | Out-Null; $ms.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30)) 2>$null; $ms.Refresh(); if ($ms.Status -ne 'Stopped') { Quit 6 'svc_not_stopped_MariaDB' } }
    $m0 = Get-Date
    $mp = Start-Process -FilePath msiexec.exe -ArgumentList ('/x ' + $pc[0].PSChildName + ' /qn /norestart') -Wait -PassThru
    L ("C0-7 msiexec_x_exit=" + $mp.ExitCode + " seconds=" + [int]((Get-Date) - $m0).TotalSeconds)
    $md = 'C:\Program Files\MariaDB 11.4'
    $mdLeft = Test-Path -LiteralPath $md
    if ($mdLeft) { Remove-Item -LiteralPath $md -Recurse -Force -ErrorAction SilentlyContinue }
    L ("C0-7 maria_dir_after_msi=$mdLeft left_now=" + (Test-Path -LiteralPath $md))
    if (Get-Service -Name MariaDB -ErrorAction SilentlyContinue) { & sc.exe delete MariaDB | Out-Null; L ("C0-7 MariaDB svc delete rc=$LASTEXITCODE") } else { L 'C0-7 MariaDB svc none' }
} else { L 'C0-7 would stop MariaDB + msiexec /x + remove dir' }

# ---------- C0-8 fingerprint (sec 9-3 B0 columns) ----------
$my = @('C:\Program Files\MariaDB 11.4\bin\mysql.exe', 'C:\Program Files\MariaDB 10.11\bin\mysql.exe', 'C:\Program Files\MySQL\MySQL Server 8.4\bin\mysql.exe')
L ("FP mysql_exe_3paths=" + @($my | Where-Object { Test-Path -LiteralPath $_ }).Count)
L ("FP svc MariaDB=" + (Svc-State 'MariaDB') + " HitPanWatchdog=" + (Svc-State 'HitPanWatchdog') + " cloudflared=" + (Svc-State 'cloudflared'))
L ("FP tasks_HitPan-ERP=" + @(Get-ScheduledTask -TaskName 'HitPan-ERP-*' -ErrorAction SilentlyContinue).Count)
L ("FP env present HITPAN_SUBDOMAIN=" + [bool][Environment]::GetEnvironmentVariable('HITPAN_SUBDOMAIN', 'Machine') + " DB_PASSWORD=" + [bool][Environment]::GetEnvironmentVariable('DB_PASSWORD', 'Machine') + " JWT_SECRET=" + [bool][Environment]::GetEnvironmentVariable('JWT_SECRET', 'Machine'))
L ("FP dir ProgramFiles\HitPan=" + (Test-Path 'C:\Program Files\HitPan') + " registry.json=" + (Test-Path 'C:\ProgramData\HitPan\registry.json') + " app_key=" + [bool](Find-AppKey))
$dis2 = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer' -Name DisableMSI -ErrorAction SilentlyContinue).DisableMSI
L ("FP msiserver=" + (Get-Service msiserver).StartType + " DisableMSI=" + $(if ($null -eq $dis2) { 'absent' } else { $dis2 }))
$sh = Test-Path 'HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost'
$asp = @(Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.AspNetCore.App' -ErrorAction SilentlyContinue | ForEach-Object { $_.PSObject.Properties.Name } | Where-Object { $_ -like '8.*' })
$vc = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64' -Name Installed -ErrorAction SilentlyContinue).Installed
L ("FP dotnet sharedhost=$sh aspnetcore8_versions=" + $asp.Count + " vc_x64_Installed=" + $vc)
L ("FP fw_HitPan=" + @(Get-NetFirewallRule -DisplayName 'HitPan *' -ErrorAction SilentlyContinue).Count)
$cf = 0; foreach ($c in @((Join-Path $env:USERPROFILE '.cloudflared'), 'C:\Windows\System32\config\systemprofile\.cloudflared')) { if (Test-Path -LiteralPath $c) { $cf += @(Get-ChildItem -LiteralPath $c -File -Recurse -Force -ErrorAction SilentlyContinue).Count } }
L ("FP cloudflared_cfg_files=$cf")
L ("FP dir MariaDB11.4=" + (Test-Path 'C:\Program Files\MariaDB 11.4'))
L ("FP temp is-*.tmp=" + @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'is-*.tmp' -Force -ErrorAction SilentlyContinue).Count + " dbsetup_diag=" + (Test-Path (Join-Path $env:LOCALAPPDATA 'Temp\hitpan_dbsetup_diag.log')) + " desktop_lnk=" + (Test-Path 'C:\Users\Public\Desktop\HitPan ERP.lnk') + " startmenu=" + (Test-Path 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\HitPan ERP'))
L ("FP maria_uninstall_keys_left=" + (Find-MariaKeys).Count + " ServiceProfiles\MariaDB=" + (Test-Path 'C:\Windows\ServiceProfiles\MariaDB'))
$rp = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or ($null -ne (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name PendingFileRenameOperations -ErrorAction SilentlyContinue))
L ("FP reboot_pending=$rp")
Quit 0 'done'
