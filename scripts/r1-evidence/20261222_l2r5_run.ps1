# =====================================================================
#  L2 installer bundle retest-5 (V step 5) : ONE run (installer or uninstaller) on the measurement PC
#  (2026-12-22 measurement team). Basis = L2 retest-5 instruction sec 2 (failure paths) + sec 3-2 (run table)
#  + sec 4-1 (args / input file / exit code / 30 min stop limit) + sec 6-1 (originals outside repo).
#  Precedent = 20261215_r5_run.ps1 (Launch / After split; writer names are Verb-Noun, never a 1-letter alias).
#  Owner decisions = PL-252 / PL-255 (unattended = input file) - PL-256 / PL-258 (1) (#29 prior approval incl. the
#  ST-4 block rule, killing the installer at registry.json (RG), stopping a waiting reverted installer) - DC-738.
#
#  Modes (run ELEVATED; the measurement window is elevated for C0 anyway):
#    Launch : admin check - EXE SHA256 = -ExpectSha - input folder empty - no setup process alive - creates the
#             run folder <Root>\<orig>\runNN - fp_before.txt (s0 script) - starts the Runner hidden, returns at once.
#    Runner : (started by Launch) builds the per-run input file from the source file (ASCII, no BOM), runs the EXE,
#             polls every 2 s, writes run.txt line by line (last line END) + exitcode.txt (ExitCode of that very
#             process object). Feed Block adds/removes the one block rule. Feed KillOnRegistry kills the setup tree
#             by PID the moment registry.json appears. Timeout: -KillOnTimeout kills the tree by PID, else leaves it.
#    After  : needs run.txt END; counts setup.log / uninstall.log markers (never prints log text), reads
#             install-state.txt tokens state/code/ver only, fp_after.txt + compare with fp_before.txt, SHA256SUMS.txt.
#  Feed (sec 4-1 / 3-2):  Full (5 fields)  | None (no /HPINPUTFILE)  | WrongSerial (SERIAL = WRONG_SERIAL)
#                         OtherBiz (BIZNO = OTHER_BIZNO) | NoParent (SERIAL + BIZNO only) | Block (Full + block rule)
#                         KillOnRegistry (Full + RG kill) | Uninstall (-Exe = unins000.exe) | Window (person clicks)
#                         Korean (blocked until Z6 = exit 9)
#  Source file (private, outside repo, one key=value per line): SERIAL BIZNO CEO_NAME PARENT_ID PARENT_PW
#    WRONG_SERIAL OTHER_BIZNO. Values are NEVER printed or written anywhere except the per-run input file,
#    which the installer reads and deletes; Runner checks Test-Path after the run (left = overwrite + delete + line).
#  Recorded command line uses <RUN> and <INPUT> instead of paths.
#  2026-12-22 verifier return fixes: F1 (@(Get-SetupProcs)) - F2 (setup by name only + setup EXE name check) -
#    F7 (window counts renamed *_ref) - F8 (uninstall exit = launcher, observation) - F10 (empty sc line = observation).
#  ASCII-only source on purpose (Korean path parts from code points); saved with UTF-8 BOM.
#  Exit: 0 ok | 2 not admin / run folder exists / exe missing / SHA mismatch / bad args | 3 run not finished (After)
#        4 source file missing / key missing / non-ASCII value | 5 input folder not empty / setup process alive
#        9 Feed Korean blocked (Z6)
# =====================================================================
param(
    [Parameter(Mandatory = $true)][ValidateSet('Launch', 'Runner', 'After')][string]$Mode,
    [Parameter(Mandatory = $true)][ValidateRange(1, 30)][int]$RunNo,
    [string]$Exe = '',
    [string]$ExpectSha = '',
    [ValidateSet('E0', 'E1', 'E2', 'E3', 'E4', 'E5', 'NA')][string]$ExeId = 'NA',
    [ValidateSet('Full', 'None', 'WrongSerial', 'OtherBiz', 'NoParent', 'Block', 'KillOnRegistry', 'Uninstall', 'Window', 'Korean')][string]$Feed = 'Full',
    [ValidateRange(1, 120)][int]$TimeoutMin = 30,
    [switch]$KillOnTimeout,
    [string]$Root = 'C:\R1\private\l2r5',
    [string]$SrcFile = '',
    [string[]]$TmpIgnore = @()
)
$ErrorActionPreference = 'Continue'
$PSDefaultParameterValues['Test-Path:ErrorAction'] = 'SilentlyContinue'
function U([int[]]$c) { -join ($c | ForEach-Object { [char]$_ }) }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$kOrig = U 0xC6D0, 0xBCF8
$RunDir = Join-Path (Join-Path $Root $kOrig) ('run{0:D2}' -f $RunNo)
$InDir = Join-Path $Root 'in'
$InFile = Join-Path $InDir ('run{0:D2}.txt' -f $RunNo)
if (-not $SrcFile) { $SrcFile = Join-Path $Root 'source.txt' }
$runTxt = Join-Path $RunDir 'run.txt'
$S0 = Join-Path $PSScriptRoot '20261222_l2r5_s0_fingerprint.ps1'
$PD = 'C:\ProgramData\HitPan'
$RULE = 'L2R5-BLOCK-BACK'
$BACKHOST = 'back.hitpan.kr'
function Write-Stamp([string]$s) { Write-Output ((Get-Date -Format 'HH:mm:ss') + ' ' + $s) }
function Get-Sha([string]$p) { try { (Get-FileHash -LiteralPath $p -Algorithm SHA256 -ErrorAction Stop).Hash.ToUpper() } catch { 'unreadable' } }
function Test-Admin { ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) }
# 2026-12-22 verifier F2: setup processes by NAME only (EXE + Inno temp copy HitPan-ERP-Setup-<ver>.tmp); other
#   programs' Inno .tmp processes are never counted. F1: callers always wrap it, @(Get-SetupProcs) (one match = no .Count in PS 5.1).
function Get-SetupProcs { @(Get-CimInstance Win32_Process -OperationTimeoutSec 20 -ErrorAction SilentlyContinue | Where-Object { ($_.Name -as [string]) -like 'HitPan-ERP-Setup*' }) }
function Get-UninsCount { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '_unins*' -or $_.Name -like '_iu*' -or $_.Name -eq 'unins000' }).Count }

# ======================= Launch =======================
if ($Mode -eq 'Launch') {
    if (-not (Test-Admin)) { Write-Stamp 'FAIL not_admin'; exit 2 }
    if ($Feed -eq 'Korean') { Write-Stamp 'BLOCKED feed_korean (Z6: input file encoding spec not compared yet)'; exit 9 }
    if ($Feed -eq 'Window' -and $KillOnTimeout) { Write-Stamp 'FAIL window_feed_no_kill'; exit 2 }
    if (Test-Path -LiteralPath $RunDir) { Write-Stamp 'FAIL rundir_exists'; exit 2 }
    if (-not $Exe -or -not (Test-Path -LiteralPath $Exe -PathType Leaf)) { Write-Stamp 'FAIL exe_missing'; exit 2 }
    # F2 follow-up: the setup process watch is by name, so a setup EXE must keep its HitPan-ERP-Setup* name
    if ($Feed -ne 'Uninstall' -and (Split-Path $Exe -Leaf) -notlike 'HitPan-ERP-Setup*.exe') { Write-Stamp 'FAIL exe_name_not_HitPan-ERP-Setup (setup watch is by name)'; exit 2 }
    $h = Get-Sha $Exe
    if ($Feed -eq 'Uninstall' -and $ExpectSha -ceq 'NONE') { Write-Stamp ("UNINSTALLER sha256=$h (no expected value: uninstaller is written by the install of the previous run)") }
    else {
        Write-Stamp ("EXE id=$ExeId sha256=$h match=" + ($h -eq $ExpectSha.ToUpper()))
        if ($h -ne $ExpectSha.ToUpper()) { exit 2 }
    }
    $needFile = @('Full', 'WrongSerial', 'OtherBiz', 'NoParent', 'Block', 'KillOnRegistry') -contains $Feed
    if ($needFile -and -not (Test-Path -LiteralPath $SrcFile -PathType Leaf)) { Write-Stamp 'FAIL source_missing'; exit 4 }
    $inNow = if (Test-Path -LiteralPath $InDir) { @(Get-ChildItem -LiteralPath $InDir -File -Force).Count } else { 0 }
    if ($inNow -ne 0) { Write-Stamp ("FAIL in_dir_not_empty files=$inNow"); exit 5 }
    $sp = @(Get-SetupProcs)
    if ($sp.Count -ne 0) { Write-Stamp ("FAIL setup_process_alive count=" + $sp.Count); exit 5 }
    if ($Feed -eq 'Block' -and @(Get-NetFirewallRule -DisplayName 'L2R5-BLOCK-*' -ErrorAction SilentlyContinue).Count -ne 0) { Write-Stamp 'FAIL block_rule_already_present'; exit 5 }
    New-Item -ItemType Directory -Path $RunDir -Force | Out-Null
    if (-not (Test-Path -LiteralPath $InDir)) { New-Item -ItemType Directory -Path $InDir -Force | Out-Null }
    if (Test-Path -LiteralPath $S0) { & $S0 -OutFile (Join-Path $RunDir 'fp_before.txt') -TmpIgnore $TmpIgnore -InDir $InDir | Out-Null; Write-Stamp ('fp_before written=' + (Test-Path -LiteralPath (Join-Path $RunDir 'fp_before.txt'))) }
    else { Write-Stamp 'WARN s0_script_missing (fp_before not taken)' }
    $prm = @("run=$RunNo", "exe_id=$ExeId", ('exe_name=' + (Split-Path $Exe -Leaf)), "exe_sha256=$h", "feed=$Feed", "timeout_min=$TimeoutMin", ('kill_on_timeout=' + [bool]$KillOnTimeout), ('launched=' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')))
    [System.IO.File]::WriteAllLines((Join-Path $RunDir 'params.txt'), [string[]]$prm, $utf8)
    $al = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '" -Mode Runner -RunNo ' + $RunNo + ' -Exe "' + $Exe + '" -ExeId ' + $ExeId + ' -Feed ' + $Feed + ' -TimeoutMin ' + $TimeoutMin + ' -Root "' + $Root + '" -SrcFile "' + $SrcFile + '"'
    if ($KillOnTimeout) { $al += ' -KillOnTimeout' }
    $rp = Start-Process powershell.exe -WindowStyle Hidden -PassThru -ArgumentList $al
    Write-Stamp ("LAUNCHED runner_pid=" + $rp.Id + " run=$RunNo feed=$Feed exe_id=$ExeId timeout_min=$TimeoutMin")
    Write-Stamp 'NEXT: wait, then -Mode After with the same -RunNo (After refuses until run.txt ends with END)'
    exit 0
}

# ======================= Runner =======================
if ($Mode -eq 'Runner') {
    function Write-RunLine([string]$s) { [System.IO.File]::AppendAllText($runTxt, ((Get-Date -Format 'HH:mm:ss') + ' ' + $s + "`r`n"), $utf8) }
    function Stop-SetupTree([int]$rootId) {
        $all = @(Get-CimInstance Win32_Process -OperationTimeoutSec 20 -ErrorAction SilentlyContinue)
        $ids = New-Object System.Collections.Generic.List[int]
        $ids.Add($rootId)
        $grew = $true
        while ($grew) { $grew = $false; foreach ($x in $all) { $pp = [int]$x.ParentProcessId; $me = [int]$x.ProcessId; if ($ids.Contains($pp) -and -not $ids.Contains($me)) { $ids.Add($me); $grew = $true } } }
        for ($j = $ids.Count - 1; $j -ge 0; $j--) { Stop-Process -Id $ids[$j] -Force -ErrorAction SilentlyContinue }
        $dl = (Get-Date).AddSeconds(30)
        do { Start-Sleep -Seconds 1; $alive = @($ids | Where-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue }).Count } while ($alive -gt 0 -and (Get-Date) -lt $dl)
        return ('tree_ids=' + $ids.Count + ' alive_after_30s=' + $alive)
    }
    function Get-IpSet {
        $ips = @()
        foreach ($t in 'A', 'AAAA') { $ips += @(Resolve-DnsName -Name $BACKHOST -Type $t -DnsOnly -NoHostsFile -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress } | ForEach-Object { [string]$_.IPAddress }) }
        $ips = @($ips | Sort-Object -Unique)
        $hs = [System.BitConverter]::ToString((New-Object System.Security.Cryptography.SHA256Managed).ComputeHash($utf8.GetBytes(($ips -join ',')))).Replace('-', '').Substring(0, 16)
        return , @($ips, $hs)
    }
    function Get-StateToken { $f = Join-Path $PD 'install-state.txt'; if (-not (Test-Path -LiteralPath $f)) { return 'absent' }; $raw = ''; try { $raw = [System.IO.File]::ReadAllText($f) } catch { return 'unreadable' }; foreach ($w in 'started', 'failed', 'done') { if ($raw.Contains('state=' + $w + ' ')) { return $w } }; return 'other' }

    Write-RunLine ("start run=$RunNo feed=$Feed exe_id=$ExeId timeout_min=$TimeoutMin kill_on_timeout=" + [bool]$KillOnTimeout)
    # ---- per-run input file (values never printed) ----
    $fileFeeds = @('Full', 'WrongSerial', 'OtherBiz', 'NoParent', 'Block', 'KillOnRegistry')
    $madeInput = $false
    if ($fileFeeds -contains $Feed) {
        $src = @{}
        foreach ($ln in [System.IO.File]::ReadAllLines($SrcFile)) {
            $q = $ln.IndexOf('='); if ($q -lt 1) { continue }
            $key = $ln.Substring(0, $q).Trim().ToUpperInvariant()
            $val = $ln.Substring($q + 1)
            if ($key -cne 'PARENT_PW') { $val = $val.Trim() }
            $src[$key] = $val
        }
        $want = switch ($Feed) {
            'NoParent' { @(@('SERIAL', 'SERIAL'), @('BIZNO', 'BIZNO')) }
            'WrongSerial' { @(@('SERIAL', 'WRONG_SERIAL'), @('BIZNO', 'BIZNO'), @('CEO_NAME', 'CEO_NAME'), @('PARENT_ID', 'PARENT_ID'), @('PARENT_PW', 'PARENT_PW')) }
            'OtherBiz' { @(@('SERIAL', 'SERIAL'), @('BIZNO', 'OTHER_BIZNO'), @('CEO_NAME', 'CEO_NAME'), @('PARENT_ID', 'PARENT_ID'), @('PARENT_PW', 'PARENT_PW')) }
            default { @(@('SERIAL', 'SERIAL'), @('BIZNO', 'BIZNO'), @('CEO_NAME', 'CEO_NAME'), @('PARENT_ID', 'PARENT_ID'), @('PARENT_PW', 'PARENT_PW')) }
        }
        $outLines = New-Object System.Collections.Generic.List[string]
        foreach ($w in $want) {
            if (-not $src.ContainsKey($w[1]) -or [string]::IsNullOrEmpty([string]$src[$w[1]])) { Write-RunLine ('FAIL source_key_missing ' + $w[1]); Write-RunLine 'END'; exit 4 }
            $v = [string]$src[$w[1]]
            foreach ($ch in $v.ToCharArray()) { if ([int]$ch -lt 0x20 -or [int]$ch -gt 0x7E) { Write-RunLine ('FAIL non_ascii_value key=' + $w[1] + ' (Z6)'); Write-RunLine 'END'; exit 4 } }
            $outLines.Add($w[0] + '=' + $v)
        }
        $bytes = (New-Object System.Text.ASCIIEncoding).GetBytes((($outLines -join "`r`n") + "`r`n"))
        [System.IO.File]::WriteAllBytes($InFile, $bytes)
        $madeInput = $true
        Write-RunLine ('input_file made fields=' + $outLines.Count + ' bytes=' + $bytes.Length + ' ascii_no_bom=True')
        $src.Clear(); $outLines.Clear()
    }
    # ---- ST-4 block rule (one rule, removed at the end) ----
    $ipHash0 = ''
    if ($Feed -eq 'Block') {
        $r0 = Get-IpSet; $ipHash0 = $r0[1]
        if ($r0[0].Count -lt 1) { Write-RunLine 'FAIL block_resolve_zero_ips'; if ($madeInput) { Remove-Item -LiteralPath $InFile -Force }; Write-RunLine 'END'; exit 4 }
        New-NetFirewallRule -DisplayName $RULE -Direction Outbound -Action Block -RemoteAddress $r0[0] -Profile Any | Out-Null
        Write-RunLine ('block_rule added ips=' + $r0[0].Count + ' ipset_sha16=' + $ipHash0 + ' rules_now=' + @(Get-NetFirewallRule -DisplayName 'L2R5-BLOCK-*' -ErrorAction SilentlyContinue).Count)
    }
    # ---- args ----
    if ($Feed -eq 'Uninstall') { $logName = 'uninstall.log' } else { $logName = 'setup.log' }
    $argStr = '/LOG="' + (Join-Path $RunDir $logName) + '"'
    $argRec = '/LOG="<RUN>\' + $logName + '"'
    if ($Feed -ne 'Window') { $argStr = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART ' + $argStr; $argRec = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART ' + $argRec }
    if ($madeInput) { $argStr += ' /HPINPUTFILE="' + $InFile + '"'; $argRec += ' /HPINPUTFILE="<INPUT>"' }
    Write-RunLine ('cmd ' + (Split-Path $Exe -Leaf) + ' ' + $argRec)
    if ($Feed -eq 'KillOnRegistry') { Write-RunLine ('rg_precondition registry_json_exists=' + (Test-Path -LiteralPath (Join-Path $PD 'registry.json')) + ' state=' + (Get-StateToken)) }
    # ---- start (ExitCode from this very process object) ----
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $Exe; $psi.Arguments = $argStr; $psi.UseShellExecute = $false
    $t0 = Get-Date
    try { $proc = [System.Diagnostics.Process]::Start($psi) } catch { Write-RunLine ('launch_error=' + $_.Exception.GetType().Name); $proc = $null }
    Write-RunLine ('started at=' + $t0.ToString('yyyy-MM-dd HH:mm:ss') + ' pid=' + $(if ($proc) { $proc.Id } else { 'none' }))
    $deadline = $t0.AddMinutes($TimeoutMin)
    $rgDone = $false; $timedOut = $false; $winMax = 0; $winFirst = ''; $nextIp = $t0.AddSeconds(60); $ipDrift = 0; $nextWin = $t0
    while ($proc) {
        $exited = $proc.HasExited
        if ($Feed -eq 'Uninstall') { $busy = (-not $exited) -or ((Get-UninsCount) -gt 0) } else { $busy = -not $exited }
        if (-not $busy) { break }
        $now = Get-Date
        if ($Feed -eq 'KillOnRegistry' -and -not $rgDone -and (Test-Path -LiteralPath (Join-Path $PD 'registry.json'))) {
            $tok = Get-StateToken
            Write-RunLine ('rg registry_json_seen after_s=' + [int]($now - $t0).TotalSeconds + ' state_at_seen=' + $tok)
            Write-RunLine ('rg kill ' + (Stop-SetupTree $proc.Id) + ' state_after_kill=' + (Get-StateToken))
            $rgDone = $true
        }
        if ($Feed -eq 'Block' -and $now -ge $nextIp) { $r1 = Get-IpSet; if ($r1[1] -ne $ipHash0) { $ipDrift++ }; $nextIp = $now.AddSeconds(60) }
        if ($now -ge $nextWin) {
            # verifier F7: _ref = reference only. MainWindowHandle misses owned dialogs (message boxes), so 0 is NOT
            #   evidence of "no window"; judgment stays on finished / seconds (instruction sec 4-1).
            $vis = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { ($_.Name -like 'HitPan-ERP-Setup*' -or $_.Name -like '_iu*' -or $_.Name -like '_unins*') -and $_.MainWindowHandle -ne [IntPtr]::Zero }).Count
            if ($vis -gt $winMax) { $winMax = $vis }
            if ($vis -gt 0 -and -not $winFirst) { $winFirst = [string][int]($now - $t0).TotalSeconds; Write-RunLine ('window_visible_ref first_after_s=' + $winFirst + ' count=' + $vis) }
            $nextWin = $now.AddSeconds(60)
        }
        if ($now -ge $deadline) {
            $timedOut = $true
            Write-RunLine ('timeout after_min=' + $TimeoutMin + ' state=' + (Get-StateToken) + ' window_visible_ref_now=' + $vis)
            if ($KillOnTimeout) { Write-RunLine ('timeout kill ' + (Stop-SetupTree $proc.Id)) } else { Write-RunLine 'timeout left_running=1 (no kill; C0 handles it)' }
            break
        }
        Start-Sleep -Seconds 2
    }
    $t1 = Get-Date
    if ($proc -and $proc.HasExited) {
        $ec = $proc.ExitCode
        [System.IO.File]::WriteAllText((Join-Path $RunDir 'exitcode.txt'), [string]$ec, $utf8)
        Write-RunLine ('exit=' + $ec)
        # verifier F8: for Uninstall this is the unins000.exe launcher's code (the work runs in _iu*.tmp) = observation only
        if ($Feed -eq 'Uninstall') { Write-RunLine 'exit_note=uninstaller_launcher_code_observation_only (C2 = seconds + leftovers)' }
    } else { Write-RunLine 'exit=none (process not exited)' }
    Write-RunLine ('end at=' + $t1.ToString('yyyy-MM-dd HH:mm:ss') + ' seconds=' + [int]($t1 - $t0).TotalSeconds + ' timed_out=' + $timedOut + ' window_visible_ref_max=' + $winMax + ' unins_alive=' + (Get-UninsCount))
    # ---- input file must be gone (installer reads then deletes) ----
    if ($madeInput) {
        $left = Test-Path -LiteralPath $InFile
        Write-RunLine ('input_file_left=' + $left)
        if ($left) {
            try { [System.IO.File]::WriteAllBytes($InFile, (New-Object byte[] 256)) } catch { Write-RunLine ('input_overwrite_error=' + $_.Exception.GetType().Name) }
            Remove-Item -LiteralPath $InFile -Force -ErrorAction SilentlyContinue
            Write-RunLine ('input_file_left_after_delete=' + (Test-Path -LiteralPath $InFile))
        }
    }
    # ---- remove the block rule ----
    if ($Feed -eq 'Block') {
        Get-NetFirewallRule -DisplayName $RULE -ErrorAction SilentlyContinue | Remove-NetFirewallRule
        Write-RunLine ('block_rule removed ip_drift_checks=' + $ipDrift + ' rules_left=' + @(Get-NetFirewallRule -DisplayName 'L2R5-BLOCK-*' -ErrorAction SilentlyContinue).Count)
    }
    Write-RunLine 'END'
    exit 0
}

# ======================= After =======================
if (-not (Test-Path -LiteralPath $RunDir)) { Write-Stamp 'FAIL rundir_missing'; exit 2 }
if (-not (Test-Path -LiteralPath $runTxt) -or ((Get-Content -LiteralPath $runTxt -Tail 1) -cnotmatch ' END$')) { Write-Stamp 'NOT_DONE run.txt has no END'; exit 3 }
$out = New-Object System.Collections.Generic.List[string]
function Add-After([string]$s) { $out.Add($s); Write-Output $s }
foreach ($ln in (Get-Content -LiteralPath $runTxt)) { Add-After ('run ' + $ln) }
$ecf = Join-Path $RunDir 'exitcode.txt'
Add-After ('exitcode_file=' + (Test-Path -LiteralPath $ecf) + ' value=' + $(if (Test-Path -LiteralPath $ecf) { (Get-Content -LiteralPath $ecf -Raw).Trim() } else { 'n/a' }))
$kRe = U 0x005B, 0xC7AC, 0xC124, 0xCE58, 0xC548, 0xC804, 0x005D
$kState = U 0xC0C1, 0xD0DC, 0x003D
$kStopStart = U 0xC815, 0xC9C0, 0x0020, 0xC2DC, 0xC791
$kExitWord = U 0xC885, 0xB8CC, 0xCF54, 0xB4DC
$kNoOutFile = U 0xCD9C, 0xB825, 0x0020, 0xD30C, 0xC77C, 0x0020, 0xC5C6, 0xC74C
$kPidKill = U 0xC9C0, 0xC815, 0x0020, 0xC885, 0xB8CC
foreach ($lg in 'setup.log', 'uninstall.log') {
    $lp = Join-Path $RunDir $lg
    if (-not (Test-Path -LiteralPath $lp)) { Add-After ("$lg missing"); continue }
    $lines = [System.IO.File]::ReadAllText($lp) -split "`r?`n"
    Add-After ("$lg lines=" + $lines.Count + ' bytes=' + (Get-Item -LiteralPath $lp).Length)
    $fl = @($lines | Where-Object { $_.Contains('HITPAN-INSTALL-FAIL code=') })
    Add-After ("$lg FAIL_lines=" + $fl.Count + ' first=' + $(if ($fl.Count) { $fl[0] -replace '^.*(HITPAN-INSTALL-FAIL code=-?\d+ site=[A-Za-z0-9_-]+).*$', '$1' } else { 'none' }))
    $e5 = @($lines | Where-Object { $_.Contains('[L2 W-e5]') })
    $e5n = @($e5 | ForEach-Object { if ($_ -match '\[L2 W-e5\]\D*(\d+)\D*$') { $Matches[1] } })
    Add-After ("$lg W-e5_lines=" + $e5.Count + ' fields_read=' + $(if ($e5n.Count) { $e5n -join ',' } else { 'none' }) + ' W-e2_lines=' + @($lines | Where-Object { $_.Contains('[L2 W-e2]') }).Count)
    $b1 = @($lines | Where-Object { $_.Contains('[L2 W-b1]') } | ForEach-Object { if ($_ -match '= ([a-z]+) code=(-?\d+)') { $Matches[1] + ':' + $Matches[2] } })
    Add-After ("$lg W-b1_states=" + $(if ($b1.Count) { $b1 -join ',' } else { 'none' }))
    $re = @($lines | Where-Object { $_.Contains($kRe) })
    $lab = @($re | Where-Object { $_.Contains($kState) } | ForEach-Object { $at = $_.IndexOf($kState) + $kState.Length; if ($at -ge $_.Length) { 'other'; return }; $c = $_.Substring($at, 1); switch ([int][char]$c) { 0x326E { 'GA_done' } 0x326F { 'NA_partial' } 0x3270 { 'DA_empty' } default { 'other' } } })
    Add-After ("$lg reinstall_lines=" + $re.Count + ' state_labels=' + $(if ($lab.Count) { ($lab | Select-Object -Unique) -join ',' } else { 'none' }))
    # M3: seconds from the stop-start line to the next time-stamped line
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i].Contains($kRe) -and $lines[$i].Contains($kStopStart) -and $lines[$i] -match '^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3})') {
            $ta = [datetime]::ParseExact($Matches[1], 'yyyy-MM-dd HH:mm:ss.fff', $null); $gap = 'no_next_line'
            for ($k = $i + 1; $k -lt $lines.Count; $k++) { if ($lines[$k] -match '^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3})') { $gap = [string][math]::Round(([datetime]::ParseExact($Matches[1], 'yyyy-MM-dd HH:mm:ss.fff', $null) - $ta).TotalSeconds, 1); break } }
            Add-After ("$lg reinstall_stop_start_to_next_s=" + $gap)
        }
    }
    $b4 = @($lines | Where-Object { $_.Contains('[L2 W-b4]') })
    Add-After ("$lg W-b4_lines=" + $b4.Count + ' pid_kill_lines=' + @($b4 | Where-Object { $_.Contains('PID') -and $_.Contains($kPidKill) }).Count + ' taskkill_IM_lines=' + @($lines | Where-Object { $_ -match '(?i)taskkill(\.exe)?\s[^\r\n]*/IM\s' }).Count + ' taskkill_PID_lines=' + @($lines | Where-Object { $_ -match '(?i)taskkill(\.exe)?\s[^\r\n]*/PID\s' }).Count)
    $s62 = @($lines | Where-Object { $_.Contains('[6-2-') })
    $s62c = @($s62 | Where-Object { $_.Contains($kExitWord) } | ForEach-Object { if ($_ -match ([regex]::Escape($kExitWord) + ' (-?\d+)')) { $Matches[1] } })
    Add-After ("$lg step6-2_lines=" + $s62.Count + ' exit_codes=' + $(if ($s62c.Count) { $s62c -join ',' } else { 'none' }) + ' no_output_file_lines=' + @($s62 | Where-Object { $_.Contains($kNoOutFile) }).Count)
    Add-After ("$lg succeeded_line=" + @($lines | Where-Object { $_.Contains('Installation process succeeded') }).Count + ' exception_lines=' + @($lines | Where-Object { $_ -match '(?i)exception|access violation|runtime error' }).Count)
}
$st = Join-Path $PD 'install-state.txt'
if (Test-Path -LiteralPath $st) {
    $raw = [System.IO.File]::ReadAllText($st)
    $tokS = if ($raw -match 'state=([a-z]+)') { $Matches[1] } else { 'none' }
    $tokC = if ($raw -match 'code=(-?\d+)') { $Matches[1] } else { 'none' }
    $tokV = if ($raw -match 'ver=([0-9.]+)') { $Matches[1] } else { 'none' }
    Add-After ("install_state present state=$tokS code=$tokC ver=$tokV (biz/at not read)")
} else { Add-After 'install_state absent' }
foreach ($f in @((Join-Path $PD 'registry.json'), 'C:\Program Files\HitPan\hitpan-keys.conf', 'C:\Program Files\HitPan\db.conf')) {
    $e = Test-Path -LiteralPath $f -PathType Leaf
    Add-After ('file ' + (Split-Path $f -Leaf) + " exists=$e" + $(if ($e) { ' bytes=' + (Get-Item -LiteralPath $f).Length + ' sha256=' + (Get-Sha $f) } else { '' }))
}
foreach ($sn in 'MariaDB', 'HitPanWatchdog', 'cloudflared') { $s = Get-Service -Name $sn -ErrorAction SilentlyContinue; Add-After ("svc $sn=" + $(if ($s) { [string]$s.Status + '/' + [string]$s.StartType } else { 'none' })) }
# verifier F10: if the sc.exe words differ on this Windows the line is empty -> observation only (the svc line above is the state)
$scl = @(& sc.exe query cloudflared | Select-String -Pattern 'STATE|WIN32_EXIT_CODE' | ForEach-Object { ($_.Line -replace '\s+', ' ').Trim() })
Add-After ('sc_cloudflared ' + $(if ($scl.Count) { $scl -join ' | ' } else { 'lines=0 (observation only; state = svc line above)' }))
Add-After ('tasks_HitPan-ERP=' + @(Get-ScheduledTask -TaskName 'HitPan-ERP-*' -ErrorAction SilentlyContinue).Count)
foreach ($url in 'http://localhost:5234/', 'http://localhost:5257/') {
    try { $resp = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 10; Add-After ("web $url status=" + $resp.StatusCode + ' bytes=' + $resp.RawContentLength) }
    catch { $code = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 'none' }; Add-After ("web $url status=$code err=" + $_.Exception.GetType().Name) }
}
Add-After ('proc setup=' + @(Get-SetupProcs).Count + ' uninstaller=' + (Get-UninsCount) + ' watchdog_uninstall=' + @(Get-CimInstance Win32_Process -Filter "Name='HitPan.Watchdog.exe'" -ErrorAction SilentlyContinue | Where-Object { ($_.CommandLine -as [string]) -match '(?i)\buninstall\b' }).Count)
Add-After ('fw L2R5-BLOCK=' + @(Get-NetFirewallRule -DisplayName 'L2R5-BLOCK-*' -ErrorAction SilentlyContinue).Count + ' HitPan=' + @(Get-NetFirewallRule -DisplayName 'HitPan *' -ErrorAction SilentlyContinue).Count)
Add-After ('in_dir_files=' + $(if (Test-Path -LiteralPath $InDir) { @(Get-ChildItem -LiteralPath $InDir -File -Force).Count } else { 'nodir' }))
$fpA = Join-Path $RunDir 'fp_after.txt'
if ((Test-Path -LiteralPath $S0) -and -not (Test-Path -LiteralPath $fpA)) {
    $fpB = Join-Path $RunDir 'fp_before.txt'
    if (Test-Path -LiteralPath $fpB) { $cmp = @(& $S0 -OutFile $fpA -Compare $fpB -TmpIgnore $TmpIgnore -InDir $InDir) } else { $cmp = @(& $S0 -OutFile $fpA -TmpIgnore $TmpIgnore -InDir $InDir) }
    $dl2 = @($cmp | Where-Object { $_ -like 'DIFF *' })
    [System.IO.File]::WriteAllLines((Join-Path $RunDir 'fp_compare.txt'), [string[]]$(if ($dl2.Count) { $dl2 } else { @('no diff (or no fp_before)') }), $utf8)
    Add-After ('fp_after vs fp_before diff_keys=' + $dl2.Count + ' (keys in fp_compare.txt)')
}
[System.IO.File]::WriteAllLines((Join-Path $RunDir 'after.txt'), [string[]]$out, $utf8)
$sums = @(Get-ChildItem -LiteralPath $RunDir -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | Sort-Object Name | ForEach-Object { (Get-Sha $_.FullName).ToLower() + '  ' + $_.Name })
[System.IO.File]::WriteAllLines((Join-Path $RunDir 'SHA256SUMS.txt'), [string[]]$sums, $utf8)
Write-Stamp ('SHA256SUMS files=' + $sums.Count)
exit 0
