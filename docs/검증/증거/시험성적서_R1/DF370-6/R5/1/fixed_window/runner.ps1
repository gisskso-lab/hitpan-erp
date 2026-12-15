$ErrorActionPreference = 'Continue'
$run = 'C:\R1\private\R5_1_fixed\run.txt'
$enc = New-Object System.Text.UTF8Encoding($false)
function R([string]$s) { [System.IO.File]::AppendAllText($run, $s + "`r`n", $enc) }
$t0 = Get-Date
R ('start=' + $t0.ToString('yyyy-MM-dd HH:mm:ss') + ' ui=window')
try {
    $p = Start-Process -FilePath 'C:\R1\exe\fixed\HitPan-ERP-Setup-1.3.6915.exe' -ArgumentList '/LOG="C:\R1\private\R5_1_fixed\setup.log"' -Verb RunAs -Wait -PassThru -ErrorAction Stop
    [System.IO.File]::WriteAllText('C:\R1\private\R5_1_fixed\exitcode.txt', [string]$p.ExitCode, $enc)
    R ('exit=' + $p.ExitCode)
} catch { R ('launch_error=' + $_.Exception.GetType().Name) }
$t1 = Get-Date
R ('end=' + $t1.ToString('yyyy-MM-dd HH:mm:ss') + ' seconds=' + [int]($t1 - $t0).TotalSeconds)
R 'END'