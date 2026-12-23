param([string]$Here, [string]$OutFile, [int]$Port = 3392)
$s = Join-Path $env:TEMP 'claude\s\852571715505\scratchpad\fix2_probe'
$root = Join-Path $s 'realrun\R1\u15'
$bin = 'C:\Program Files\MariaDB 11.4\bin'
$log = New-Object 'System.Collections.Generic.List[string]'
$log.Add('real_root_exists_before=' + (Test-Path -LiteralPath $root))
$o = @(& (Join-Path $Here 'u15b_db.ps1') -Root $root -MariaBin $bin -Port $Port 2>&1 | ForEach-Object { [string]$_ })
foreach ($l in $o) { $log.Add('U15B ' + $l) }
# teardown : only the pid this run wrote , after checking it is our scratch server
$pidFile = Join-Path $root 'run\mariadbd.pid'
if (Test-Path -LiteralPath $pidFile) {
  $pidN = [int](([IO.File]::ReadAllText($pidFile)).Trim())
  $ci = Get-CimInstance -ClassName Win32_Process -Filter ('ProcessId=' + $pidN)
  $own = ($ci -and ([string]$ci.Name -ceq 'mariadbd.exe') -and ([string]$ci.CommandLine).Contains($root))
  $log.Add('teardown pid_is_own_scratch_server=' + $own)
  if ($own) {
    & (Join-Path $bin 'mariadb-admin.exe') --no-defaults --host=127.0.0.1 ('--port=' + $Port) --protocol=TCP --user=root --skip-ssl-verify-server-cert shutdown *> $null
    $log.Add('teardown admin_exit=' + $LASTEXITCODE)
    $gone = $false
    for ($i = 1; $i -le 30; $i++) { Start-Sleep -Seconds 1; if (-not (Get-Process -Id $pidN -ErrorAction SilentlyContinue)) { $gone = $true; break } }
    if (-not $gone) { Stop-Process -Id $pidN -Force; Start-Sleep -Seconds 2 }
    $log.Add('teardown gone=' + (-not (Get-Process -Id $pidN -ErrorAction SilentlyContinue)))
  }
}
Remove-Item -LiteralPath (Join-Path $s 'realrun') -Recurse -Force
$log.Add('teardown realrun_removed=' + (-not (Test-Path -LiteralPath (Join-Path $s 'realrun'))) + ' port_listen_after=' + @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue).Count)
[IO.File]::WriteAllText($OutFile, (($log.ToArray() -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
Write-Output ('lines=' + $log.Count)
