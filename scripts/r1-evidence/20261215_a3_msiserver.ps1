# =====================================================================
#  DF-E-370-6 retest-5 : A3 = Windows Installer service (msiserver) Disabled / back to Manual (2026-12-15 PM)
#  Basis = retest-5 instruction sec 2-3 A3 + sec 9-2 S5 (bundle 2) + sec 9-5 A3 (owner approval DC-699:
#          A3 = set 1 + release 1, measurement PC only). PM fixed: service start type only, DisableMSI policy NOT used.
#  -Action Set     : precondition StartType Manual + DisableMSI absent -> sc config start= disabled -> stop service
#                    -> check StartType Disabled + Status Stopped
#  -Action Release : precondition StartType Disabled -> sc config start= demand -> check StartType Manual
#                    + DisableMSI absent (service is left Stopped = Windows default; it starts on demand)
#  Must run ELEVATED (Start-Process -Verb RunAs; UAC = owner hand). Appends each line to $OutDir\a3.log
#  (outside repo); last line END. Prints start type / status / exit codes / times only.
#  -DryRun : reads only (no OutDir, no writes).
#  ASCII-only source on purpose (PS 5.1 reads BOM-less files as ANSI).
#  Exit: 0 = done | 2 = not admin / outdir exists | 7 = precondition (start type / DisableMSI) not as expected
#        8 = sc config rc != 0 | 9 = after-check failed (start type / status not as expected)
# =====================================================================
param(
    [Parameter(Mandatory = $true)][string]$OutDir,
    [Parameter(Mandatory = $true)][ValidateSet('Set', 'Release')][string]$Action,
    [switch]$DryRun
)
$ErrorActionPreference = 'Continue'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$script:logReady = $false
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Write-A3Line([string]$s) { $t = (Get-Date -Format 'HH:mm:ss') + ' ' + $s; Write-Output $t; if ($script:logReady) { [System.IO.File]::AppendAllText((Join-Path $OutDir 'a3.log'), $t + "`r`n", $utf8) } }
function Stop-A3([int]$code, [string]$why) { Write-A3Line ("EXIT=$code $why"); if ($script:logReady) { [System.IO.File]::AppendAllText((Join-Path $OutDir 'a3.log'), "END`r`n", $utf8) }; exit $code }
function Get-MsiState {
    $s = Get-Service -Name msiserver -ErrorAction SilentlyContinue
    $d = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer' -Name DisableMSI -ErrorAction SilentlyContinue).DisableMSI
    [pscustomobject]@{ StartType = [string]$s.StartType; Status = [string]$s.Status; DisableMSI = $(if ($null -eq $d) { 'absent' } else { [string]$d }) }
}
function Write-MsiState([string]$tag) {
    $m = Get-MsiState
    Write-A3Line ("$tag msiserver StartType=" + $m.StartType + " Status=" + $m.Status + " DisableMSI=" + $m.DisableMSI) | Out-Host
    $q = @(& sc.exe qc msiserver | Where-Object { $_ -match 'START_TYPE' })
    Write-A3Line ("$tag sc_qc " + (($q -join ' ') -replace '\s+', ' ').Trim()) | Out-Host
    $m
}

Write-A3Line ("A3 start action=$Action dry=$([bool]$DryRun) admin=$isAdmin")
if (-not $DryRun) {
    if (-not $isAdmin) { Write-Output 'FAIL not_admin'; exit 2 }
    if (Test-Path -LiteralPath $OutDir) { Write-Output 'FAIL outdir_exists'; exit 2 }
    New-Item -ItemType Directory -Path $OutDir | Out-Null
    $script:logReady = $true
    Write-A3Line 'log ready (appended line by line; last line END = finished)'
}
$m0 = Write-MsiState 'BEFORE'
Write-A3Line ("BEFORE msiexec_procs=" + @(Get-Process -Name msiexec -ErrorAction SilentlyContinue).Count)

if ($Action -eq 'Set') {
    if ($m0.StartType -ne 'Manual' -or $m0.DisableMSI -ne 'absent') { Stop-A3 7 'precondition_Set (need Manual + DisableMSI absent)' }
    if ($DryRun) { Write-A3Line 'would: sc config msiserver start= disabled ; stop msiserver' ; Stop-A3 0 'dry' }
    $out = & sc.exe config msiserver start= disabled; $rc = $LASTEXITCODE
    Write-A3Line ("SET sc_config_disabled rc=$rc")
    if ($rc -ne 0) { Stop-A3 8 'sc_config_failed' }
    $svc = Get-Service -Name msiserver
    if ($svc.Status -ne 'Stopped') {
        & sc.exe stop msiserver | Out-Null; Write-A3Line ("SET sc_stop rc=$LASTEXITCODE")
        $svc.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30)) 2>$null
    } else { Write-A3Line 'SET service already Stopped' }
    $m1 = Write-MsiState 'AFTER'
    if ($m1.StartType -ne 'Disabled' -or $m1.Status -ne 'Stopped' -or $m1.DisableMSI -ne 'absent') { Stop-A3 9 'after_check_Set' }
    Stop-A3 0 'done_Set'
} else {
    if ($m0.StartType -ne 'Disabled') { Stop-A3 7 'precondition_Release (need Disabled)' }
    if ($DryRun) { Write-A3Line 'would: sc config msiserver start= demand' ; Stop-A3 0 'dry' }
    $out = & sc.exe config msiserver start= demand; $rc = $LASTEXITCODE
    Write-A3Line ("RELEASE sc_config_demand rc=$rc")
    if ($rc -ne 0) { Stop-A3 8 'sc_config_failed' }
    $m1 = Write-MsiState 'AFTER'
    if ($m1.StartType -ne 'Manual' -or $m1.DisableMSI -ne 'absent') { Stop-A3 9 'after_check_Release' }
    Stop-A3 0 'done_Release'
}
