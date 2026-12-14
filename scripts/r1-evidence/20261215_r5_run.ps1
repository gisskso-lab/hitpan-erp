# =====================================================================
#  DF-E-370-6 retest-5 : one installer run (R5 regression first; reused for R1 / R3 later) on the measurement PC
#  Basis = retest-5 instruction sec 4-2 (exit code = original file from the same process handle, /LOG= into a
#          chosen folder) + sec 4-3 R5 row + sec 9-4 S4 + A8 (owner approval DC-699). Window mode = a person clicks
#          the wizard (owner hand, H11); this script only launches, captures the wizard window, and reads after-state.
#  Modes (run NOT elevated; the installer itself asks UAC):
#    Launch  : creates $OutDir, checks EXE SHA256 = -ExpectSha, writes runner.ps1 and starts it detached.
#              runner: Start-Process <exe> /LOG="$OutDir\setup.log" [silent args] -Verb RunAs -Wait -PassThru
#                      -> exitcode.txt (ExitCode of that very process) + run.txt (start/end, last line END)
#    Capture : PNG of the installer wizard window only (not the whole screen) -> $OutDir\capture_<Tag>.png
#    After   : needs run.txt END; prints exit code, setup.log marker counts, services, HitPan-ERP-* tasks,
#              local web/API status, is-*.tmp count (B0 VS Code one excluded); writes after.txt + SHA256SUMS.txt
#  Prints no secret values: setup.log is only COUNTED here (it may hold serial / subdomain) - never printed.
#  ASCII-only source on purpose (PS 5.1 reads BOM-less files as ANSI).
#  Fix 2026-12-15 (R5_1): the runner line writer was named R = built-in alias r (Invoke-History); aliases win over
#    functions, so every run.txt write failed silently (hidden window) while exitcode.txt (direct write) was kept.
#    Writer renamed Write-RunLine. -LegacyRunnerGate lets After accept that one defective run only: runner.ps1 SHA256
#    must equal the pinned R5_1 runner, exitcode.txt must exist, and no HitPan-ERP-Setup* process may be alive.
#  After also counts the tunnel warning (WarnTunnelFailure W1 ResultCode: -1 no token, -2 cloudflared not RUNNING,
#    other = service install retry code) and P0-1 / P0-3 lines - numbers only, no setup.log text printed.
#  Exit: 0 = ok | 2 = outdir exists / exe missing / SHA mismatch / outdir missing | 3 = run not finished (After)
#        4 = no wizard window found (Capture)
# =====================================================================
param(
    [Parameter(Mandatory = $true)][ValidateSet('Launch', 'Capture', 'After')][string]$Mode,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$Exe,
    [string]$ExpectSha,
    [ValidateSet('window', 'silent')][string]$Ui = 'window',
    [string]$Tag = 'end',
    [switch]$LegacyRunnerGate
)
$ErrorActionPreference = 'Continue'
$utf8 = New-Object System.Text.UTF8Encoding($false)
function O([string]$s) { Write-Output ((Get-Date -Format 'HH:mm:ss') + ' ' + $s) }
$TMP_IGNORE = '2026-12-14 08:21:56'

if ($Mode -eq 'Launch') {
    if (Test-Path -LiteralPath $OutDir) { O 'FAIL outdir_exists'; exit 2 }
    if (-not (Test-Path -LiteralPath $Exe)) { O 'FAIL exe_missing'; exit 2 }
    $h = (Get-FileHash -Algorithm SHA256 -LiteralPath $Exe).Hash
    O ("EXE SHA256=$h match=" + ($h -eq $ExpectSha))
    if ($h -ne $ExpectSha) { exit 2 }
    New-Item -ItemType Directory -Path $OutDir | Out-Null
    $log = Join-Path $OutDir 'setup.log'
    $args0 = '/LOG="' + $log + '"'
    if ($Ui -eq 'silent') { $args0 += ' /VERYSILENT /SUPPRESSMSGBOXES /NORESTART' }
    $runner = @"
`$ErrorActionPreference = 'Continue'
`$run = '$OutDir\run.txt'
`$enc = New-Object System.Text.UTF8Encoding(`$false)
function Write-RunLine([string]`$s) { [System.IO.File]::AppendAllText(`$run, `$s + "``r``n", `$enc) }
`$t0 = Get-Date
Write-RunLine ('start=' + `$t0.ToString('yyyy-MM-dd HH:mm:ss') + ' ui=$Ui')
try {
    `$p = Start-Process -FilePath '$Exe' -ArgumentList '$($args0 -replace "'", "''")' -Verb RunAs -Wait -PassThru -ErrorAction Stop
    [System.IO.File]::WriteAllText('$OutDir\exitcode.txt', [string]`$p.ExitCode, `$enc)
    Write-RunLine ('exit=' + `$p.ExitCode)
} catch { Write-RunLine ('launch_error=' + `$_.Exception.GetType().Name) }
`$t1 = Get-Date
Write-RunLine ('end=' + `$t1.ToString('yyyy-MM-dd HH:mm:ss') + ' seconds=' + [int](`$t1 - `$t0).TotalSeconds)
Write-RunLine 'END'
"@
    [System.IO.File]::WriteAllText((Join-Path $OutDir 'runner.ps1'), $runner, (New-Object System.Text.UTF8Encoding($true)))
    $rp = Start-Process powershell.exe -WindowStyle Hidden -PassThru -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $OutDir 'runner.ps1') + '"')
    O ("LAUNCHED runner_pid=" + $rp.Id + " ui=$Ui args=/LOG=<OutDir>\setup.log" + $(if ($Ui -eq 'silent') { ' /VERYSILENT /SUPPRESSMSGBOXES /NORESTART' } else { '' }))
    O 'NEXT: owner answers UAC; window mode = owner clicks the wizard'
    exit 0
}

if (-not (Test-Path -LiteralPath $OutDir)) { O 'FAIL outdir_missing'; exit 2 }

if ($Mode -eq 'Capture') {
    Add-Type -AssemblyName System.Drawing
    Add-Type @'
using System; using System.Runtime.InteropServices;
public static class W32 {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
'@
    [void][W32]::SetProcessDPIAware()
    $w = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'HitPan-ERP-Setup*' -and $_.MainWindowHandle -ne [IntPtr]::Zero })
    O ("wizard_windows=" + $w.Count)
    if ($w.Count -lt 1) { exit 4 }
    $hw = $w[0].MainWindowHandle
    [void][W32]::SetForegroundWindow($hw); Start-Sleep -Milliseconds 700
    $r = New-Object W32+RECT
    [void][W32]::GetWindowRect($hw, [ref]$r)
    $wd = $r.R - $r.L; $ht = $r.B - $r.T
    $bmp = New-Object System.Drawing.Bitmap($wd, $ht)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size)
    $png = Join-Path $OutDir ("capture_" + $Tag + ".png")
    $bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
    O ("CAPTURE tag=$Tag size=${wd}x${ht} bytes=" + (Get-Item -LiteralPath $png).Length + " sha256=" + (Get-FileHash -Algorithm SHA256 -LiteralPath $png).Hash)
    exit 0
}

# ---------- After ----------
$run = Join-Path $OutDir 'run.txt'
$LEGACY_RUNNER_SHA = '26FE7D8DA2855D3723999899A3DCDDDA1DAB73DABD8B77B6202132B64AAA4AD4'
$ec = Join-Path $OutDir 'exitcode.txt'
$gate = $null
if ((Test-Path -LiteralPath $run) -and ((Get-Content -LiteralPath $run -Tail 1) -eq 'END')) { $gate = 'run_txt_END' }
elseif ($LegacyRunnerGate) {
    $rs = Join-Path $OutDir 'runner.ps1'
    $rsh = if (Test-Path -LiteralPath $rs) { (Get-FileHash -Algorithm SHA256 -LiteralPath $rs).Hash } else { 'none' }
    $sp = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'HitPan-ERP-Setup*' }).Count
    O ("legacy_gate runner_sha_match=" + ($rsh -eq $LEGACY_RUNNER_SHA) + " exitcode_file=" + (Test-Path -LiteralPath $ec) + " setup_procs=" + $sp)
    if (($rsh -eq $LEGACY_RUNNER_SHA) -and (Test-Path -LiteralPath $ec) -and ($sp -eq 0)) { $gate = 'legacy_exitcode_file (runner R-alias defect, run.txt never written)' }
}
if (-not $gate) { O 'NOT_DONE run.txt has no END'; exit 3 }
$out = New-Object System.Collections.Generic.List[string]
function A([string]$s) { $out.Add($s); O $s }
A ("gate=" + $gate)
if (Test-Path -LiteralPath $run) { foreach ($ln in (Get-Content -LiteralPath $run)) { A ("run " + $ln) } } else { A 'run.txt missing' }
A ("exitcode_file_mtime=" + $(if (Test-Path -LiteralPath $ec) { (Get-Item -LiteralPath $ec).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss') } else { 'n/a' }))
A ("exitcode_file=" + (Test-Path -LiteralPath $ec) + " value=" + $(if (Test-Path -LiteralPath $ec) { (Get-Content -LiteralPath $ec -Raw).Trim() } else { 'n/a' }))
$sl = Join-Path $OutDir 'setup.log'
if (Test-Path -LiteralPath $sl) {
    $txt = [System.IO.File]::ReadAllText($sl)
    $lines = $txt -split "`r?`n"
    $burn = '[DF-E-370-6 ' + [char]0xC18C + [char]0xAC01 + ']'
    A ("setup_log lines=" + $lines.Count + " bytes=" + (Get-Item -LiteralPath $sl).Length)
    A ("setup_log FAIL_lines=" + @($lines | Where-Object { $_ -match 'HITPAN-INSTALL-FAIL code=' }).Count + " FOLLOWUP_lines=" + @($lines | Where-Object { $_ -match 'HITPAN-INSTALL-FOLLOWUP' }).Count + " P4_lines=" + @($lines | Where-Object { $_.Contains('[DF-E-370-6 P4]') }).Count + " burn_lines=" + @($lines | Where-Object { $_.Contains($burn) }).Count)
    foreach ($f in @($lines | Where-Object { $_ -match 'HITPAN-INSTALL-FAIL code=' })) { A ("setup_log FAIL " + ($f -replace '^.*(HITPAN-INSTALL-FAIL code=\d+ site=[A-Za-z0-9_-]+).*$', '$1')) }
    $w1 = @($lines | Where-Object { $_ -match '\[20260714.{1,4} W1\] ' })
    A ("setup_log tunnel_warn W1_lines=" + $w1.Count + " W1_codes=" + ((@($w1 | ForEach-Object { if ($_ -match 'ResultCode=(-?\d+)') { $Matches[1] } })) -join ',') + " W1-2_lines=" + @($lines | Where-Object { $_ -match '\[20260714.{1,4} W1-2\]' }).Count + " P0-1_lines=" + @($lines | Where-Object { $_ -match '\[20260730.{1,4} P0-1\]' }).Count + " P0-1_running_ok=" + @($lines | Where-Object { $_ -match '\[20260730.{1,4} P0-1\] cloudflared RUNNING' }).Count + " P0-3_lines=" + @($lines | Where-Object { $_ -match '\[20260730.{1,4} P0-3\]' }).Count)
    A ("setup_log observe succeeded_line=" + @($lines | Where-Object { $_ -match 'Installation process succeeded' }).Count + " unhandled_exception_lines=" + @($lines | Where-Object { $_ -match '(?i)exception|access violation|runtime error' }).Count)
} else { A 'setup_log missing' }
foreach ($sn in 'MariaDB', 'HitPanWatchdog', 'cloudflared') { $s = Get-Service -Name $sn -ErrorAction SilentlyContinue; A ("svc $sn=" + $(if ($s) { "$($s.Status)/$($s.StartType)" } else { 'none' })) }
A ("sc_cloudflared " + ((@(sc.exe query cloudflared | Select-String -Pattern 'STATE|WIN32_EXIT_CODE|SERVICE_EXIT_CODE' | ForEach-Object { ($_.Line -replace '\s+', ' ').Trim() })) -join ' | '))
$tk = @(Get-ScheduledTask -TaskName 'HitPan-ERP-*' -ErrorAction SilentlyContinue)
A ("tasks_HitPan-ERP=" + $tk.Count + " (non-elevated view)")
foreach ($t in $tk) { A ("task " + $t.TaskName + " state=" + $t.State) }
foreach ($u in 'http://localhost:5234/', 'http://localhost:5257/') {
    try { $r = Invoke-WebRequest -Uri $u -UseBasicParsing -TimeoutSec 10; $ti = if ($r.Content -match '<title>([^<]*)</title>') { $Matches[1] } else { '' }; A ("web $u status=" + $r.StatusCode + " bytes=" + $r.RawContentLength + " title_has_ERP=" + ($ti -match "ERP")) }
    catch { $code = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 'none' }; A ("web $u status=$code err=" + $_.Exception.GetType().Name) }
}
A ("dir ProgramFiles\HitPan=" + (Test-Path 'C:\Program Files\HitPan') + " db.conf=" + (Test-Path 'C:\Program Files\HitPan\db.conf') + " registry.json=" + (Test-Path 'C:\ProgramData\HitPan\registry.json') + " MariaDB11.4=" + (Test-Path 'C:\Program Files\MariaDB 11.4'))
A ("temp is-*.tmp(excl B0 one)=" + @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'is-*.tmp' -Force -ErrorAction SilentlyContinue | Where-Object { $_.CreationTime.ToString('yyyy-MM-dd HH:mm:ss') -ne $TMP_IGNORE }).Count + " dbsetup_diag=" + (Test-Path (Join-Path $env:LOCALAPPDATA 'Temp\hitpan_dbsetup_diag.log')))
A ("fw_HitPan=" + @(Get-NetFirewallRule -DisplayName 'HitPan *' -ErrorAction SilentlyContinue).Count)
[System.IO.File]::WriteAllLines((Join-Path $OutDir 'after.txt'), $out, $utf8)
$sums = @(Get-ChildItem -LiteralPath $OutDir -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | Sort-Object Name | ForEach-Object { (Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash.ToLower() + '  ' + $_.Name })
[System.IO.File]::WriteAllLines((Join-Path $OutDir 'SHA256SUMS.txt'), $sums, $utf8)
O ("SHA256SUMS files=" + $sums.Count)
exit 0
