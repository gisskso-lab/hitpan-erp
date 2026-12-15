$ErrorActionPreference = 'Continue'
$run = 'C:\R1\private\R1_3_revert_window\run.txt'
$enc = New-Object System.Text.UTF8Encoding($false)
function Write-RunLine([string]$s) { [System.IO.File]::AppendAllText($run, $s + "`r`n", $enc) }
$t0 = Get-Date
Write-RunLine ('start=' + $t0.ToString('yyyy-MM-dd HH:mm:ss') + ' ui=window')
try {
    $p = Start-Process -FilePath 'C:\R1\exe\revert\HitPan-ERP-Setup-1.3.6915.exe' -ArgumentList '/LOG="C:\R1\private\R1_3_revert_window\setup.log"' -Verb RunAs -Wait -PassThru -ErrorAction Stop
    [System.IO.File]::WriteAllText('C:\R1\private\R1_3_revert_window\exitcode.txt', [string]$p.ExitCode, $enc)
    Write-RunLine ('exit=' + $p.ExitCode)
} catch { Write-RunLine ('launch_error=' + $_.Exception.GetType().Name) }
$t1 = Get-Date
Write-RunLine ('end=' + $t1.ToString('yyyy-MM-dd HH:mm:ss') + ' seconds=' + [int]($t1 - $t0).TotalSeconds)
Write-RunLine 'END'