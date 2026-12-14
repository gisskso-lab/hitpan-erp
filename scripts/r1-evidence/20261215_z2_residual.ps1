# =====================================================================
#  DF-E-370-6 retest-5 S2 : Z2 residual (after z2_first_cleanup v2 run 2026-12-15 03:20, EXIT=0 but FP deviated)
#  Deviation seen: C:\Program Files\HitPan still present; process HitPan.API still alive (files locked);
#                  1 TEMP\is-*.tmp left; C:\ProgramData\HitPan folder left (registry.json already removed).
#  Basis = retest-5 instruction sec 9-3 C0 / B0 columns. Owner approval needed BEFORE the real run:
#          kill of processes running from C:\Program Files\HitPan (expected: HitPan.API only, max 1) +
#          removal of the 3 leftovers above. NOT touched: C:\Windows\ServiceProfiles\MariaDB (ProfileList
#          entry would dangle), .NET / VC runtimes, services, firewall, registry.
#  Must run ELEVATED for the real run. Appends each line to $OutDir\res.log (outside repo); last line END.
#  Prints no secret values / file names: counts, process names, pids, times, exit codes only.
#  -DryRun : reads only (no OutDir, no kill, no delete).
#  ASCII-only source on purpose (PS 5.1 reads BOM-less files as ANSI).
#  Exit: 0 = done | 2 = not admin / outdir exists | 4 = process under HitPan dir not exactly {HitPan.API x<=1}
#        5 = HitPan.API still alive 15 s after kill
# =====================================================================
param(
    [string]$OutDir = 'C:\R1\private\Z2_20261215_c',
    [switch]$DryRun
)
$ErrorActionPreference = 'Continue'
$PSDefaultParameterValues['Test-Path:ErrorAction'] = 'SilentlyContinue'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$script:logReady = $false
$utf8 = New-Object System.Text.UTF8Encoding($false)
function L([string]$s) { $t = (Get-Date -Format 'HH:mm:ss') + ' ' + $s; Write-Output $t; if ($script:logReady) { [System.IO.File]::AppendAllText((Join-Path $OutDir 'res.log'), $t + "`r`n", $utf8) } }
function Quit([int]$code, [string]$why) { L ("EXIT=$code $why"); if ($script:logReady) { [System.IO.File]::AppendAllText((Join-Path $OutDir 'res.log'), "END`r`n", $utf8) }; exit $code }

L ("RES start dry=$([bool]$DryRun) admin=$isAdmin")
if (-not $DryRun) {
    if (-not $isAdmin) { Write-Output 'FAIL not_admin'; exit 2 }
    if (Test-Path -LiteralPath $OutDir) { Write-Output 'FAIL outdir_exists'; exit 2 }
    New-Item -ItemType Directory -Path $OutDir | Out-Null
    $script:logReady = $true
    L 'log ready (appended line by line; last line END = finished)'
}

$PF = 'C:\Program Files\HitPan'
$PD = 'C:\ProgramData\HitPan'
function Count-Files([string]$d) { if (Test-Path -LiteralPath $d) { @(Get-ChildItem -LiteralPath $d -File -Recurse -Force -ErrorAction SilentlyContinue).Count } else { -1 } }
function HitPan-Procs { @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'HitPan*' -or (($_.ExecutablePath -as [string]) -like "$PF\*") }) }
function Show-Procs([string]$tag) {
    $ps = HitPan-Procs
    L ("$tag hitpan_procs=" + $ps.Count)
    foreach ($p in $ps) {
        $par = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $p.ParentProcessId) -ErrorAction SilentlyContinue
        $under = if ($p.ExecutablePath) { ($p.ExecutablePath -like "$PF\*") } else { 'unknown' }
        $ct = if ($p.CreationDate) { $p.CreationDate.ToString('MM-dd HH:mm:ss') } else { 'n/a' }
        L ("$tag proc name=" + $p.Name + " pid=" + $p.ProcessId + " ppid=" + $p.ParentProcessId + " parent=" + $(if ($par) { $par.Name } else { 'gone' }) + " started=" + $ct + " under_PF_HitPan=" + $under)
    }
    $script:procs = $ps
}

# ---------- R-0 state before ----------
Show-Procs 'R-0'
$ps0 = $script:procs
L ("R-0 PF_HitPan exists=" + (Test-Path -LiteralPath $PF) + " files=" + (Count-Files $PF))
L ("R-0 PD_HitPan exists=" + (Test-Path -LiteralPath $PD) + " files=" + (Count-Files $PD))
$tmp0 = @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'is-*.tmp' -Force -ErrorAction SilentlyContinue)
L ("R-0 temp is-*.tmp=" + $tmp0.Count + " files_inside=" + @($tmp0 | ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -File -Recurse -Force -ErrorAction SilentlyContinue }).Count)
L ("R-0 ServiceProfiles\MariaDB=" + (Test-Path 'C:\Windows\ServiceProfiles\MariaDB') + " (observation only, not touched)")
# .NET 8 ASP.NET Core runtime by three readings (FP aspnetcore8_versions=0 looked odd next to sharedhost=True)
$k = 'HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.AspNetCore.App'
$rv = @(Get-ItemProperty -LiteralPath $k -ErrorAction SilentlyContinue | ForEach-Object { $_.PSObject.Properties.Name } | Where-Object { $_ -like '8.*' }).Count
$rk = @(Get-ChildItem -LiteralPath $k -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like '8.*' }).Count
$fd = @(Get-ChildItem -LiteralPath 'C:\Program Files\dotnet\shared\Microsoft.AspNetCore.App' -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '8.*' }).Count
$nd = @(Get-ChildItem -LiteralPath 'C:\Program Files\dotnet\shared\Microsoft.NETCore.App' -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '8.*' }).Count
L ("R-0 aspnetcore8 reg_values=$rv reg_subkeys=$rk shared_dirs=$fd netcore8_shared_dirs=$nd")

# ---------- R-1 kill: only processes running from C:\Program Files\HitPan, only HitPan.API, max 1 ----------
$under = @($ps0 | Where-Object { ($_.ExecutablePath -as [string]) -like "$PF\*" })
$other = @($under | Where-Object { $_.Name -ne 'HitPan.API.exe' })
$api = @($under | Where-Object { $_.Name -eq 'HitPan.API.exe' })
L ("R-1 under_PF=" + $under.Count + " api=" + $api.Count + " other=" + $other.Count)
if ($DryRun) {
    L ("R-1 would kill api=" + $api.Count + " (dry: ExecutablePath of SYSTEM procs may read empty when not elevated)")
} else {
    if ($other.Count -ne 0 -or $api.Count -gt 1) { Quit 4 'unexpected_process_under_PF_HitPan' }
    if ($api.Count -eq 1) {
        Stop-Process -Id $api[0].ProcessId -Force -ErrorAction SilentlyContinue
        L ("R-1 killed HitPan.API pid=" + $api[0].ProcessId + " at " + (Get-Date -Format 'HH:mm:ss'))
        $d = (Get-Date).AddSeconds(15)
        while ((Get-Process -Id $api[0].ProcessId -ErrorAction SilentlyContinue) -and (Get-Date) -lt $d) { Start-Sleep -Seconds 1 }
        if (Get-Process -Id $api[0].ProcessId -ErrorAction SilentlyContinue) { Quit 5 'api_still_alive_15s' }
    } else { L 'R-1 killed=0 (none running)' }
}

# ---------- R-2 remove leftovers ----------
$targets = @($PF, $PD) + @($tmp0 | ForEach-Object { $_.FullName })
foreach ($t in $targets) {
    $ex = Test-Path -LiteralPath $t
    if ($ex -and -not $DryRun) { Remove-Item -LiteralPath $t -Recurse -Force -ErrorAction SilentlyContinue }
    $nm = if ($t -like "$env:TEMP\is-*") { 'TEMP\is-*.tmp' } else { $t }
    L ("R-2 $nm existed=$ex left=" + (Test-Path -LiteralPath $t) + " files_left=" + (Count-Files $t))
}

# ---------- R-3 fingerprint after ----------
Show-Procs 'R-3'
L ("FP2 dir ProgramFiles\HitPan=" + (Test-Path -LiteralPath $PF) + " ProgramData\HitPan=" + (Test-Path -LiteralPath $PD) + " temp_is-*.tmp=" + @(Get-ChildItem -LiteralPath $env:TEMP -Filter 'is-*.tmp' -Force -ErrorAction SilentlyContinue).Count)
L ("FP2 svc MariaDB=" + $(if (Get-Service MariaDB -ErrorAction SilentlyContinue) { 'present' } else { 'none' }) + " HitPanWatchdog=" + $(if (Get-Service HitPanWatchdog -ErrorAction SilentlyContinue) { 'present' } else { 'none' }) + " cloudflared=" + $(if (Get-Service cloudflared -ErrorAction SilentlyContinue) { 'present' } else { 'none' }) + " fw_HitPan=" + @(Get-NetFirewallRule -DisplayName 'HitPan *' -ErrorAction SilentlyContinue).Count + " MariaDB11.4=" + (Test-Path 'C:\Program Files\MariaDB 11.4'))
Quit 0 'done'
