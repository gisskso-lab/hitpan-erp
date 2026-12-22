# =====================================================================
#  L2 installer bundle retest-5 (V step 5) : C0 cleanup between runs on the measurement PC (2026-12-22 measurement team)
#  Basis = L2 retest-5 instruction sec 3-5 (C0 L2 additions) on top of DF-E-370-6 retest-5 instruction sec 9-3
#          C0-0 .. C0-8. Precedent = 20261215_c0_between_runs.ps1 (A3Method Policy dropped: L2 sec 2 = service only).
#  Owner approval = PL-256 (C0 incl. stopping the watchdog, service / task / env / firewall delete) + PL-258 (1)
#          (stopping a waiting / stuck reverted installer = -KillSetup only). Do not widen.
#          + PL-261 (12-22 owner "wipe every HitPan trace as the manual says") = EventLog source keys (Cloudflared /
#          HitPanWatchdog / HitPanSetup / other HitPan*), service keys left after the service is gone, the
#          systemprofile AppData\Local\HitPan folder (C0-6b). Nothing else is added.
#  L2 additions (sec 3-5):
#    C0-pre : a setup process still alive (run left it at timeout) -> exit 9 unless -KillSetup (then kill by PID tree)
#    C0-1   : if an uninstaller is already running (E3 run 6), no second one is started; the 3-min wait + one
#             watchdog-uninstall kill path is the rollback (PL-256 "watchdog stop included")
#    C0-2   : bounded stop = sc.exe stop + 30 s polling, then taskkill /PID <service pid> /F (never /IM), 10 s more
#    C0-5   : also L2R5-BLOCK-* rules -> 0 (double check after run 11)
#    C0-6   : install-state.txt removed (left = next run goes branch NA) + input folder leftovers counted first
#             (3V-L2-06 observation), overwritten, deleted
#    C0-8   : s0 fingerprint -> fp_c0.txt, compared with -Baseline (B0 or the bundle start fingerprint)
#  2026-12-22 verifier return fixes F1 (@(Func) at every caller) - F2 (setup by name only) - F3 (TEMP folders with a
#          HitPan-ERP-Setup*.tmp only) - F6 (runtime columns: B0 after runtimes; count shown at C0-8).
#  2026-12-22 (2) after run 25 (cloudflared service install refused: EventLog\Application\Cloudflared key left by an
#          earlier install; known, correct behaviour; C0 / s0 did not look there):
#    C0-1   : K2 (verifier check sheet, K2): before-line shows HitPanWatchdog or cloudflared Running but pf_procs=0
#             -> exit 12 (the process-path check is blind; nothing after it can be trusted)
#    C0-6   : input folder removed when it is empty after the file wipe (an empty folder left by the harness broke
#             the B0 'in_dir_files=nodir' compare = run 25 first try blocked)
#    C0-6b  : traces as the manual lists them (CS manual sec 2-3, R1 pre-check B1s + B5, installer iss 6-1-3):
#             each key is exported with reg.exe to $OutDir first (fixed ASCII file names), then deleted;
#             one 'existed= left=' line each. A service key is deleted only when the service is gone from SCM.
#    s0     : the same trace columns; an older B0 shows them as 'base=<missing>' on purpose (take B0 again).
#  Must run ELEVATED. Every line appended to $OutDir\c0.log (outside repo); last line END.
#  Prints no secret values: fixed names, counts, exit codes, times only.  -DryRun = reads only, writes nothing.
#  ASCII-only source on purpose; saved with UTF-8 BOM.
#  Exit: 0 done + fingerprint same | 2 not admin / outdir exists / baseline missing | 3 C0-0 export 0 files
#        4 watchdog-uninstall count != 1 at 3 min | 5 still not finished 3 min after kill | 6 service not stopped
#        7 msiserver precondition / MariaDB product count | 8 HitPan process still running from Program Files
#        9 setup process alive without -KillSetup (or alive after kill) | 11 fingerprint differs from -Baseline
#        12 K2: service Running but pf_procs=0 (blind process check) | 13 C0-6b a trace is still there after delete
#        14 C0-6b service key present while the service still exists in SCM (not deleted; C0-2 did not finish)
# =====================================================================
param(
    [Parameter(Mandatory = $true)][string]$OutDir,
    [Parameter(Mandatory = $true)][ValidateSet('B0', 'B141', 'B0A3')][string]$NextStart,
    [string]$Baseline = '',
    [switch]$KillSetup,
    [switch]$DryRun,
    [string[]]$TmpIgnore = @(),
    [string]$Root = 'C:\R1\private\l2r5'
)
$ErrorActionPreference = 'Continue'
$PSDefaultParameterValues['Test-Path:ErrorAction'] = 'SilentlyContinue'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$script:logReady = $false
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Write-C0Line([string]$s) { $t = (Get-Date -Format 'HH:mm:ss') + ' ' + $s; Write-Output $t; if ($script:logReady) { [System.IO.File]::AppendAllText((Join-Path $OutDir 'c0.log'), $t + "`r`n", $utf8) } }
function Stop-C0([int]$code, [string]$why) { Write-C0Line ("EXIT=$code $why"); if ($script:logReady) { [System.IO.File]::AppendAllText((Join-Path $OutDir 'c0.log'), "END`r`n", $utf8) }; exit $code }

$S0 = Join-Path $PSScriptRoot '20261222_l2r5_s0_fingerprint.ps1'
$InDir = Join-Path $Root 'in'
Write-C0Line ("C0 start dry=$([bool]$DryRun) admin=$isAdmin next=$NextStart kill_setup=$([bool]$KillSetup)")
if (-not $DryRun) {
    if (-not $isAdmin) { Write-Output 'FAIL not_admin'; exit 2 }
    if (Test-Path -LiteralPath $OutDir) { Write-Output 'FAIL outdir_exists'; exit 2 }
    if (-not $Baseline -or -not (Test-Path -LiteralPath $Baseline)) { Write-Output 'FAIL baseline_missing'; exit 2 }
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
    $script:logReady = $true
    Write-C0Line 'log ready (appended line by line; last line END = finished)'
}

$PF = 'C:\Program Files\HitPan'
$PD = 'C:\ProgramData\HitPan'
$APPID = '{F4E2A1D0-7BC8-4F31-9E5A-6D8C4B1E2F36}_is1'
$UNK = @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall')
function Find-AppKey { foreach ($u in $UNK) { $k = Join-Path $u $APPID; if (Test-Path -LiteralPath $k) { return $k } }; return $null }
function Find-MariaKeys { @(foreach ($u in $UNK) { Get-ChildItem -LiteralPath $u -ErrorAction SilentlyContinue | Where-Object { ($_.GetValue('DisplayName') -as [string]) -like 'MariaDB 11.4*' } }) }
function Get-RegPath([string]$psPath) { $psPath -replace '^HKLM:\\', 'HKLM\' -replace '^Microsoft\.PowerShell\.Core\\Registry::HKEY_LOCAL_MACHINE\\', 'HKLM\' }
function Get-UninsCount { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '_unins*' -or $_.Name -like '_iu*' -or $_.Name -eq 'unins000' }).Count }
function Get-SvcState([string]$n) { $s = Get-Service -Name $n -ErrorAction SilentlyContinue; if ($s) { [string]$s.Status + '/' + [string]$s.StartType } else { 'none' } }
# 2026-12-22 fix (verifier F1): these functions return arrays that PowerShell unrolls on return; with ONE match the
#   caller gets a single object whose .Count is empty in PS 5.1. Every caller therefore wraps the call: @(Func).
# 2026-12-22 fix (verifier F2): setup processes by NAME only ('HitPan-ERP-Setup*' = the EXE and its Inno temp copy
#   is-*.tmp\HitPan-ERP-Setup-<ver>.tmp). Other programs' Inno setups / updaters (is-*.tmp\*.tmp) are never counted or killed.
# 2026-12-22 fix (verifier F3): only %TEMP%\is-*.tmp folders that hold a HitPan-ERP-Setup*.tmp file are ours.
function Get-PfProcs { @(Get-CimInstance Win32_Process -OperationTimeoutSec 20 -ErrorAction SilentlyContinue | Where-Object { ($_.ExecutablePath -as [string]) -like "$PF\*" }) }
function Get-SetupProcs { @(Get-CimInstance Win32_Process -OperationTimeoutSec 20 -ErrorAction SilentlyContinue | Where-Object { ($_.Name -as [string]) -like 'HitPan-ERP-Setup*' }) }
function Get-TmpDirs { @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'is-*.tmp' -Directory -Force -ErrorAction SilentlyContinue | Where-Object { ($TmpIgnore -notcontains $_.CreationTime.ToString('yyyy-MM-dd HH:mm:ss')) -and (@(Get-ChildItem -LiteralPath $_.FullName -Filter 'HitPan-ERP-Setup*.tmp' -File -Force -ErrorAction SilentlyContinue).Count -gt 0) }) }
$RUNTIME_KEYS = @('dotnet_sharedhost_key', 'aspnetcore8_shared_dirs', 'vc_x64_Installed', 'reboot_pending')
function Stop-ByPid([int]$procId, [int]$waitSec) {
    $tk = Start-Process -FilePath taskkill.exe -ArgumentList ('/PID ' + $procId + ' /F') -WindowStyle Hidden -PassThru
    if (-not $tk.WaitForExit(15000)) { Stop-Process -Id $tk.Id -Force -ErrorAction SilentlyContinue }
    $dl = (Get-Date).AddSeconds($waitSec)
    while ((Get-Process -Id $procId -ErrorAction SilentlyContinue) -and (Get-Date) -lt $dl) { Start-Sleep -Seconds 1 }
    return [bool](Get-Process -Id $procId -ErrorAction SilentlyContinue)
}

# ---------- C0-pre setup process left by a run (timeout without kill / RG) ----------
$sp = @(Get-SetupProcs)
Write-C0Line ("C0-pre setup_procs=" + $sp.Count)
if ($sp.Count -gt 0) {
    if (-not $KillSetup) { Stop-C0 9 'setup_process_alive (rerun with -KillSetup = PL-258 (1) stopping a waiting installer)' }
    if (-not $DryRun) {
        # deepest first: the Inno temp copy (HitPan-ERP-Setup-<ver>.tmp) before the setup EXE
        $ordered = @($sp | Sort-Object { if (($_.Name -as [string]) -like '*.tmp') { 0 } else { 1 } })
        foreach ($x in $ordered) { $still = Stop-ByPid ([int]$x.ProcessId) 30; Write-C0Line ("C0-pre killed pid_kind=" + $(if (($x.Name -as [string]) -like '*.tmp') { 'tmp' } else { 'exe' }) + " alive_after=$still") }
        $sp2 = @(Get-SetupProcs)
        Write-C0Line ("C0-pre setup_procs_after=" + $sp2.Count)
        if ($sp2.Count -gt 0) { Stop-C0 9 'setup_process_alive_after_kill' }
    }
}

# ---------- C0-0 reg export ----------
$app = Find-AppKey
$mk = @(Find-MariaKeys)
Write-C0Line ("C0-0 app_key=" + [bool]$app + " maria_keys=" + $mk.Count)
$exp = @()
if ($app) { $exp += , @((Get-RegPath $app), 'uninstall_app.reg') }
$i = 0; foreach ($kk in $mk) { $i++; $exp += , @((Get-RegPath $kk.PSPath), "uninstall_maria$i.reg") }
$exp += , @('HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment', 'system_env.reg')
if ($DryRun) { Write-C0Line ("C0-0 would export " + $exp.Count) } else {
    foreach ($e in $exp) { & reg.exe export $e[0] (Join-Path $OutDir $e[1]) /y | Out-Null; Write-C0Line ("C0-0 export " + $e[1] + " rc=$LASTEXITCODE") }
    $n = @(Get-ChildItem -LiteralPath $OutDir -Filter *.reg -File | Where-Object { $_.Length -gt 0 }).Count
    Write-C0Line ("C0-0 exported_files=$n")
    if ($n -lt 1) { Stop-C0 3 'export_zero' }
}

# ---------- C0-1 uninstaller (3 min, then one watchdog-uninstall kill, 3 min) ----------
$pfBefore = @(Get-PfProcs).Count
$runSvc = @(foreach ($rn in 'HitPanWatchdog', 'cloudflared') { if ((Get-SvcState $rn) -like 'Running/*') { $rn } }).Count
Write-C0Line ("C0-1 before svc HitPanWatchdog=" + (Get-SvcState 'HitPanWatchdog') + " cloudflared=" + (Get-SvcState 'cloudflared') + " MariaDB=" + (Get-SvcState 'MariaDB') + " pf_procs=" + $pfBefore + " unins_alive=" + (Get-UninsCount))
# 2026-12-22 (2) K2: a Running HitPan service always has a process under Program Files\HitPan. 0 = the window cannot
#   see service process paths (blind) -> every later pf_procs=0 would be a false clean. Stop before touching anything.
Write-C0Line ("C0-1 k2 running_hitpan_svcs=$runSvc pf_procs=$pfBefore")
if ($runSvc -gt 0 -and $pfBefore -eq 0) { Stop-C0 12 'k2_service_running_but_pf_procs_0 (process check blind; PM -> verifier)' }
$already = (Get-UninsCount) -gt 0
if ($app -or $already) {
    if (-not $DryRun) {
        $t0 = Get-Date
        $up = $null
        if ($already) { Write-C0Line 'C0-1 uninstaller already running (run left it) - no second uninstaller started' }
        else {
            $us = (Get-ItemProperty -LiteralPath $app).UninstallString -as [string]
            $uexe = ($us -replace '^\s*"([^"]+)".*$', '$1').Trim()
            Write-C0Line ("C0-1 uninstaller_exists=" + (Test-Path -LiteralPath $uexe) + " name=" + (Split-Path $uexe -Leaf))
            $up = Start-Process -FilePath $uexe -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru
        }
        Write-C0Line ("C0-1 unins_start=" + $t0.ToString('HH:mm:ss'))
        Start-Sleep -Seconds 3
        $deadline = $t0.AddSeconds(180)
        while ((Get-UninsCount) -gt 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 5 }
        if ((Get-UninsCount) -gt 0) {
            $wd = @(Get-CimInstance Win32_Process -Filter "Name='HitPan.Watchdog.exe'" -ErrorAction SilentlyContinue | Where-Object { ($_.CommandLine -as [string]) -match '(?i)\buninstall\b' })
            Write-C0Line ("C0-1 not_done_at_3min unins_alive=" + (Get-UninsCount) + " watchdog_uninstall_count=" + $wd.Count)
            if ($wd.Count -ne 1) { Stop-C0 4 'watchdog_uninstall_count_not_1' }
            $still = Stop-ByPid ([int]$wd[0].ProcessId) 10
            Write-C0Line ("C0-1 watchdog_killed=1 alive_after=$still at " + (Get-Date -Format 'HH:mm:ss'))
            $d2 = (Get-Date).AddSeconds(180)
            while ((Get-UninsCount) -gt 0 -and (Get-Date) -lt $d2) { Start-Sleep -Seconds 5 }
            if ((Get-UninsCount) -gt 0) { Stop-C0 5 'still_running_3min_after_kill' }
        } else { Write-C0Line 'C0-1 watchdog_killed=0' }
        $t1 = Get-Date
        Write-C0Line ("C0-1 launched_here=" + [bool]$up + " exit=" + $(if ($up -and $up.HasExited) { $up.ExitCode } else { 'n/a' }))
        Write-C0Line ("C0-1 unins_end=" + $t1.ToString('HH:mm:ss') + " seconds=" + [int]($t1 - $t0).TotalSeconds + " app_key_after=" + [bool](Find-AppKey))
    } else { Write-C0Line ("C0-1 would run uninstaller (already_running=$already)") }
} else { Write-C0Line 'C0-1 no_app_key and no uninstaller running (skip)' }
Write-C0Line ("C0-1 after svc HitPanWatchdog=" + (Get-SvcState 'HitPanWatchdog') + " cloudflared=" + (Get-SvcState 'cloudflared') + " MariaDB=" + (Get-SvcState 'MariaDB') + " pf_procs=" + @(Get-PfProcs).Count)

# ---------- C0-2 services: bounded stop (30 s) -> PID kill (never /IM) -> delete ----------
foreach ($sn in 'HitPanWatchdog', 'cloudflared') {
    $s = Get-Service -Name $sn -ErrorAction SilentlyContinue
    if (-not $s) { Write-C0Line ("C0-2 $sn none"); continue }
    if ($DryRun) { Write-C0Line ("C0-2 $sn would stop+delete state=" + (Get-SvcState $sn)); continue }
    if ([string]$s.Status -ne 'Stopped') {
        & sc.exe stop $sn | Out-Null
        $dl = (Get-Date).AddSeconds(30)
        do { Start-Sleep -Seconds 1; $s.Refresh() } while ([string]$s.Status -ne 'Stopped' -and (Get-Date) -lt $dl)
        if ([string]$s.Status -ne 'Stopped') {
            $svcPid = [int](Get-CimInstance Win32_Service -Filter ("Name='" + $sn + "'") -ErrorAction SilentlyContinue).ProcessId
            Write-C0Line ("C0-2 $sn not_stopped_30s state=" + $s.Status + " pid_present=" + ($svcPid -gt 0))
            if ($svcPid -gt 0) { $still = Stop-ByPid $svcPid 10; Write-C0Line ("C0-2 $sn pid_killed alive_after=$still") }
            $s.Refresh()
            if ([string]$s.Status -ne 'Stopped') { Stop-C0 6 "svc_not_stopped_$sn" }
        }
    }
    & sc.exe delete $sn | Out-Null; Write-C0Line ("C0-2 $sn delete rc=$LASTEXITCODE")
}

# ---------- C0-3 scheduled tasks: stop then unregister ----------
$tks = @(Get-ScheduledTask -TaskName 'HitPan-ERP-*' -ErrorAction SilentlyContinue)
Write-C0Line ("C0-3 tasks=" + $tks.Count + " running=" + @($tks | Where-Object { [string]$_.State -eq 'Running' }).Count)
if (-not $DryRun) {
    foreach ($t in $tks) { Stop-ScheduledTask -TaskName $t.TaskName -TaskPath $t.TaskPath -ErrorAction SilentlyContinue }
    foreach ($t in $tks) { Unregister-ScheduledTask -TaskName $t.TaskName -TaskPath $t.TaskPath -Confirm:$false -ErrorAction SilentlyContinue }
    Write-C0Line ("C0-3 tasks_left=" + @(Get-ScheduledTask -TaskName 'HitPan-ERP-*' -ErrorAction SilentlyContinue).Count)
    $d3 = (Get-Date).AddSeconds(15)
    while (@(Get-PfProcs).Count -gt 0 -and (Get-Date) -lt $d3) { Start-Sleep -Seconds 1 }
    $leftP = @(Get-PfProcs)
    Write-C0Line ("C0-3 pf_procs_left=" + $leftP.Count + " names=" + (@($leftP | ForEach-Object { $_.Name }) -join ','))
    if ($leftP.Count -gt 0) { Stop-C0 8 'hitpan_process_still_running_from_PF' }
}

# ---------- C0-4 system env (presence only) ----------
foreach ($v in 'HITPAN_SUBDOMAIN', 'DB_PASSWORD', 'JWT_SECRET') {
    $has = [bool][Environment]::GetEnvironmentVariable($v, 'Machine')
    if ($has -and -not $DryRun) { [Environment]::SetEnvironmentVariable($v, $null, 'Machine') }
    Write-C0Line ("C0-4 $v present_before=$has present_after=" + [bool][Environment]::GetEnvironmentVariable($v, 'Machine'))
}
$envLeft = @((Get-Item -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment').GetValueNames() | Where-Object { $_ -like 'HITPAN_*' }).Count
Write-C0Line ("C0-4 other_HITPAN_star_names_left=$envLeft (not deleted here; fingerprint decides)")

# ---------- C0-5 firewall: HitPan * and L2R5-BLOCK-* ----------
foreach ($pat in 'HitPan *', 'L2R5-BLOCK-*') {
    $fw = @(Get-NetFirewallRule -DisplayName $pat -ErrorAction SilentlyContinue)
    if (-not $DryRun -and $fw.Count) { $fw | Remove-NetFirewallRule }
    Write-C0Line ("C0-5 '$pat' before=" + $fw.Count + " left=" + @(Get-NetFirewallRule -DisplayName $pat -ErrorAction SilentlyContinue).Count)
}

# ---------- C0-6 files: install-state.txt, input folder leftovers, HitPan folders, shortcuts, leftover key ----------
$stf = Join-Path $PD 'install-state.txt'
$stEx = Test-Path -LiteralPath $stf
if ($stEx -and -not $DryRun) { Remove-Item -LiteralPath $stf -Force -ErrorAction SilentlyContinue }
Write-C0Line ("C0-6 install-state.txt existed=$stEx left=" + (Test-Path -LiteralPath $stf))
$inLeft = if (Test-Path -LiteralPath $InDir) { @(Get-ChildItem -LiteralPath $InDir -File -Force -ErrorAction SilentlyContinue) } else { @() }
Write-C0Line ("C0-6 input_dir_leftover_files=" + $inLeft.Count + " (3V-L2-06 observation)")
if ($DryRun -and (Test-Path -LiteralPath $InDir)) { Write-C0Line ("C0-6 input_dir would_remove_if_empty_after_wipe other_entries=" + @(Get-ChildItem -LiteralPath $InDir -Force -ErrorAction SilentlyContinue | Where-Object { $_.PSIsContainer }).Count) }
if (-not $DryRun) {
    foreach ($f in $inLeft) {
        try { [System.IO.File]::WriteAllBytes($f.FullName, (New-Object byte[] 256)) } catch { Write-C0Line ('C0-6 input_overwrite_error=' + $_.Exception.GetType().Name) }
        Remove-Item -LiteralPath $f.FullName -Force -ErrorAction SilentlyContinue
    }
    # 2026-12-22 (2): an empty input folder is removed too (B0 shape = 'nodir'); a folder with anything left stays
    if (Test-Path -LiteralPath $InDir) {
        $inAll = @(Get-ChildItem -LiteralPath $InDir -Force -ErrorAction SilentlyContinue).Count
        if ($inAll -eq 0) {
            try { Remove-Item -LiteralPath $InDir -Force -ErrorAction Stop } catch { Write-C0Line ('C0-6 input_dir_remove_error=' + $_.Exception.GetType().Name) }
        }
        Write-C0Line ("C0-6 input_dir_entries_after_wipe=$inAll removed_empty=" + (-not (Test-Path -LiteralPath $InDir)))
    }
    Write-C0Line ("C0-6 input_dir_files_now=" + $(if (Test-Path -LiteralPath $InDir) { @(Get-ChildItem -LiteralPath $InDir -File -Force).Count } else { 'nodir' }))
}
$paths = @($PF, $PD, (Join-Path $env:USERPROFILE '.cloudflared'), 'C:\Windows\System32\config\systemprofile\.cloudflared', (Join-Path $env:LOCALAPPDATA 'Temp\hitpan_dbsetup_diag.log'), 'C:\Users\Public\Desktop\HitPan ERP.lnk', 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\HitPan ERP')
$paths += @(Get-TmpDirs | ForEach-Object { $_.FullName })
foreach ($p in $paths) {
    $ex = Test-Path -LiteralPath $p
    if ($ex -and -not $DryRun) { Remove-Item -LiteralPath $p -Recurse -Force -ErrorAction SilentlyContinue }
    $nm = if ($p -like "$env:TEMP\is-*") { 'TEMP\is-*.tmp' } else { $p -replace [regex]::Escape($env:USERPROFILE), '<USERPROFILE>' }
    Write-C0Line ("C0-6 $nm existed=$ex left=" + (Test-Path -LiteralPath $p))
}
$app2 = Find-AppKey
if ($app2 -and -not $DryRun) { Remove-Item -LiteralPath $app2 -Recurse -Force }
Write-C0Line ("C0-6 app_key_before=" + [bool]$app2 + " after=" + [bool](Find-AppKey))

# ---------- C0-6b traces as the manual lists them (2026-12-22 (2), owner "wipe every HitPan trace") ----------
#   CS manual sec 2-3 / installer iss 6-1-3: cloudflared decides "already installed" by its OWN EventLog source key,
#   not by SCM; sc delete leaves that key and every later service install is refused. R1 pre-check B5 (3 source keys)
#   and B1s (systemprofile AppData\Local\HitPan). Keys: reg.exe export to $OutDir first, then delete. Folder: file
#   count only (it can hold a pre-update DB dump: never copied).
$EVA = 'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application'
$SPH = 'C:\Windows\System32\config\systemprofile\AppData\Local\HitPan'
$script:trLeft = 0
function Remove-TraceKey([string]$label, [string]$psKey, [string]$file) {
    if (-not (Test-Path -LiteralPath $psKey)) { Write-C0Line ("C0-6b $label existed=False left=False"); return }
    if ($DryRun) { Write-C0Line ("C0-6b $label existed=True would export $file then delete"); return }
    $expPath = Join-Path $OutDir $file
    & reg.exe export (Get-RegPath $psKey) $expPath /y | Out-Null
    $rc = $LASTEXITCODE
    $expOk = ($rc -eq 0) -and (Test-Path -LiteralPath $expPath)
    if ($expOk) {
        try { Remove-Item -LiteralPath $psKey -Recurse -Force -ErrorAction Stop } catch { Write-C0Line ("C0-6b $label delete_error=" + $_.Exception.GetType().Name) }
    }
    $trL = [bool](Test-Path -LiteralPath $psKey)
    if ($trL) { $script:trLeft++ }
    Write-C0Line ("C0-6b $label existed=True export_rc=$rc delete_tried=$expOk left=$trL")
}
foreach ($evN in 'Cloudflared', 'HitPanWatchdog', 'HitPanSetup') { Remove-TraceKey ('evtlog_' + $evN) (Join-Path $EVA $evN) ('trace_evtlog_' + $evN + '.reg') }
$evOther = @(Get-ChildItem -LiteralPath $EVA -ErrorAction SilentlyContinue | Where-Object { ([string]$_.PSChildName) -like 'HitPan*' -and @('HitPanWatchdog', 'HitPanSetup') -notcontains ([string]$_.PSChildName) })
Write-C0Line ("C0-6b evtlog_HitPan_other_count=" + $evOther.Count)
$evJ = 0
foreach ($evO in $evOther) { $evJ++; Remove-TraceKey ('evtlog_other' + $evJ) (Join-Path $EVA ([string]$evO.PSChildName)) ('trace_evtlog_other' + $evJ + '.reg') }
foreach ($svN in 'cloudflared', 'HitPanWatchdog') {
    $svKey = 'HKLM:\SYSTEM\CurrentControlSet\Services\' + $svN
    if (-not (Test-Path -LiteralPath $svKey)) { Write-C0Line ("C0-6b svc_$svN existed=False left=False"); continue }
    if (-not $DryRun) {
        # 'marked for deletion' clears when the last handle closes: give it 10 s after C0-2
        $svDl = (Get-Date).AddSeconds(10)
        while ((Get-Service -Name $svN -ErrorAction SilentlyContinue) -and (Get-Date) -lt $svDl) { Start-Sleep -Seconds 1 }
    }
    if (Get-Service -Name $svN -ErrorAction SilentlyContinue) {
        if ($DryRun) { Write-C0Line ("C0-6b svc_$svN existed=True service_present=True would_skip (C0-2 deletes the service first)"); continue }
        Stop-C0 14 "svc_regkey_with_service_present_$svN (not deleted; C0-2 did not finish)"
    }
    Remove-TraceKey ('svc_' + $svN) $svKey ('trace_svc_' + $svN + '.reg')
}
if (-not $isAdmin) { Write-C0Line 'C0-6b systemprofile_HitPan existed=noadmin (unreadable without elevation)' }
else {
    $spEx = Test-Path -LiteralPath $SPH
    $spFiles = if ($spEx) { @(Get-ChildItem -LiteralPath $SPH -File -Recurse -Force -ErrorAction SilentlyContinue).Count } else { 0 }
    if ($spEx -and $DryRun) { Write-C0Line ("C0-6b systemprofile_HitPan existed=True files=$spFiles would delete") }
    else {
        if ($spEx) { try { Remove-Item -LiteralPath $SPH -Recurse -Force -ErrorAction Stop } catch { Write-C0Line ('C0-6b systemprofile_HitPan delete_error=' + $_.Exception.GetType().Name) } }
        $spL = [bool](Test-Path -LiteralPath $SPH)
        if ($spL) { $script:trLeft++ }
        Write-C0Line ("C0-6b systemprofile_HitPan existed=$spEx files=$spFiles left=$spL")
    }
}
Write-C0Line ("C0-6b traces_left=" + $script:trLeft)
if ($script:trLeft -gt 0) { Stop-C0 13 'trace_left_after_delete (next install would be refused; PM)' }

# ---------- C0-7 MariaDB (B0 = remove, B141 = keep, B0A3 = msiserver Disabled, product must be 0) ----------
$msi = Get-Service -Name msiserver -ErrorAction SilentlyContinue
$dis = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer' -Name DisableMSI -ErrorAction SilentlyContinue).DisableMSI
Write-C0Line ("C0-7 next=$NextStart msiserver_starttype=" + [string]$msi.StartType + " DisableMSI=" + $(if ($null -eq $dis) { 'absent' } else { $dis }))
$pc = @(Find-MariaKeys | Where-Object { $_.PSChildName -match '^\{[0-9A-Fa-f-]{36}\}$' })
Write-C0Line ("C0-7 maria_product_codes=" + $pc.Count)
if ($NextStart -eq 'B0') {
    if ([string]$msi.StartType -ne 'Manual' -or $null -ne $dis) { Stop-C0 7 'msiserver_precondition_B0' }
    if ($pc.Count -gt 1) { Stop-C0 7 'maria_product_code_count_gt_1' }
    if ($pc.Count -eq 1 -and -not $DryRun) {
        $ms = Get-Service -Name MariaDB -ErrorAction SilentlyContinue
        if ($ms -and [string]$ms.Status -ne 'Stopped') {
            & sc.exe stop MariaDB | Out-Null
            $dl = (Get-Date).AddSeconds(30)
            do { Start-Sleep -Seconds 1; $ms.Refresh() } while ([string]$ms.Status -ne 'Stopped' -and (Get-Date) -lt $dl)
            if ([string]$ms.Status -ne 'Stopped') { Stop-C0 6 'svc_not_stopped_MariaDB' }
        }
        $m0 = Get-Date
        $mp = Start-Process -FilePath msiexec.exe -ArgumentList ('/x ' + $pc[0].PSChildName + ' /qn /norestart') -Wait -PassThru
        Write-C0Line ("C0-7 msiexec_x_exit=" + $mp.ExitCode + " seconds=" + [int]((Get-Date) - $m0).TotalSeconds)
    }
    if (-not $DryRun) {
        $md = 'C:\Program Files\MariaDB 11.4'
        $mdLeft = Test-Path -LiteralPath $md
        if ($mdLeft) { Remove-Item -LiteralPath $md -Recurse -Force -ErrorAction SilentlyContinue }
        Write-C0Line ("C0-7 maria_dir_after_msi=$mdLeft left_now=" + (Test-Path -LiteralPath $md))
        if (Get-Service -Name MariaDB -ErrorAction SilentlyContinue) { & sc.exe delete MariaDB | Out-Null; Write-C0Line ("C0-7 MariaDB svc delete rc=$LASTEXITCODE") } else { Write-C0Line 'C0-7 MariaDB svc none' }
    }
} elseif ($NextStart -eq 'B0A3') {
    if ([string]$msi.StartType -ne 'Disabled' -or $null -ne $dis) { Stop-C0 7 'msiserver_precondition_B0A3' }
    if ($pc.Count -ge 1) { Stop-C0 7 'maria_product_present_B0A3' }
    Write-C0Line ("C0-7 B0A3 no MariaDB product (skip) dir=" + (Test-Path 'C:\Program Files\MariaDB 11.4') + " svc=" + [bool](Get-Service -Name MariaDB -ErrorAction SilentlyContinue))
} else { Write-C0Line 'C0-7 skipped (next start B141: MariaDB stays)' }

# ---------- C0-8 fingerprint vs baseline ----------
if ($DryRun) { Write-C0Line 'C0-8 dry: fingerprint not written'; exit 0 }
if (-not (Test-Path -LiteralPath $S0)) { Stop-C0 11 's0_script_missing' }
$cmp = @(& $S0 -OutFile (Join-Path $OutDir 'fp_c0.txt') -Compare $Baseline -TmpIgnore $TmpIgnore -InDir $InDir)
$diffs = @($cmp | Where-Object { $_ -like 'DIFF *' })
foreach ($d in $diffs) { Write-C0Line ("C0-8 " + $d) }
# verifier F6: C0 never reverts the runtime columns (.NET hosting / ASP.NET 8 / VC / reboot pending). They stay
#   compared (instruction sec 3-1: one differing column = blocked); B0 must be taken AFTER the runtimes are installed.
#   The count below only tells PM whether the block came from those columns alone.
$rtDiffs = @($diffs | Where-Object { $RUNTIME_KEYS -contains (([string]$_).Split(' ')[1]) })
Write-C0Line ("C0-8 diff_keys=" + $diffs.Count + " runtime_cols=" + $rtDiffs.Count)
if ($diffs.Count -gt 0 -and $rtDiffs.Count -eq $diffs.Count) { Stop-C0 11 'fingerprint_differs_runtime_cols_only (B0 taken before runtimes? next run = blocked; PM)' }
if ($diffs.Count -gt 0) { Stop-C0 11 'fingerprint_differs_from_baseline (next run = blocked; 2 in a row = stop, PM -> CTO)' }
Stop-C0 0 'done'
