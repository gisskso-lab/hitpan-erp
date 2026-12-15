$ErrorActionPreference = 'Continue'
$run = 'C:\R1\private\R1_2_fixed_silent\run.txt'
$enc = New-Object System.Text.UTF8Encoding($false)
function Write-RunLine([string]$s) { [System.IO.File]::AppendAllText($run, $s + "`r`n", $enc) }
$t0 = Get-Date
Write-RunLine ('start=' + $t0.ToString('yyyy-MM-dd HH:mm:ss') + ' ui=silent')
try {
    $p = Start-Process -FilePath 'C:\R1\exe\fixed\HitPan-ERP-Setup-1.3.6915.exe' -ArgumentList '/LOG="C:\R1\private\R1_2_fixed_silent\setup.log" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Verb RunAs -Wait -PassThru -ErrorAction Stop
    [System.IO.File]::WriteAllText('C:\R1\private\R1_2_fixed_silent\exitcode.txt', [string]$p.ExitCode, $enc)
    Write-RunLine ('exit=' + $p.ExitCode)
} catch { Write-RunLine ('launch_error=' + $_.Exception.GetType().Name) }
$t1 = Get-Date
Write-RunLine ('end=' + $t1.ToString('yyyy-MM-dd HH:mm:ss') + ' seconds=' + [int]($t1 - $t0).TotalSeconds)
Write-RunLine 'END'