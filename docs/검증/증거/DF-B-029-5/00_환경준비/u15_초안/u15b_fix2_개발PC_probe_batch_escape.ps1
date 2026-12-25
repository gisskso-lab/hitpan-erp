param([int]$Port = 3391, [string]$Bin = 'C:\Program Files\MariaDB 11.4\bin')
$ErrorActionPreference = 'Continue'
$base = Join-Path $env:TEMP 'claude\s\852571715505\scratchpad\fix2_probe\db'
$outFile = Join-Path $env:TEMP 'claude\s\852571715505\scratchpad\fix2_probe\probe_out.txt'
$data = Join-Path $base 'data'
$log = New-Object 'System.Collections.Generic.List[string]'
function Add-L([string]$s) { $log.Add($s) }
$cli = Join-Path $Bin 'mariadb.exe'
Add-L ('client_version=' + ((& $cli --version) -join ' '))
Add-L ('port=' + $Port + ' listen_before=' + @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue).Count)
$l3307b = (@(Get-NetTCPConnection -State Listen -LocalPort 3307 -ErrorAction SilentlyContinue | ForEach-Object { [string]$_.LocalAddress + '/' + $_.OwningProcess } | Sort-Object) -join ',')
$l3306b = @(Get-NetTCPConnection -State Listen -LocalPort 3306 -ErrorAction SilentlyContinue).Count
$pb = (@(Get-Process mariadbd -ErrorAction SilentlyContinue | ForEach-Object { $_.Id } | Sort-Object) -join ',')
Add-L ('before 3306_listen=' + $l3306b + ' 3307_listen=' + $l3307b + ' mariadbd_pids=' + $pb)
Add-L ('base_exists_before=' + (Test-Path -LiteralPath $base))
New-Item -ItemType Directory -Path $base -Force | Out-Null
& (Join-Path $Bin 'mariadb-install-db.exe') ('--datadir=' + $data) ('--port=' + $Port) *> (Join-Path $base 'install.log')
Add-L ('installdb_exit=' + $LASTEXITCODE)
$ini = Join-Path $data 'my.ini'
Add-L ('myini_exists=' + (Test-Path -LiteralPath $ini))
$p = Start-Process -FilePath (Join-Path $Bin 'mariadbd.exe') -ArgumentList @(('"--defaults-file=' + $ini + '"'), ('"--datadir=' + $data + '"'), ('--port=' + $Port), '--bind-address=127.0.0.1', '--skip-name-resolve', ('"--log-error=' + (Join-Path $base 'err.log') + '"')) -WindowStyle Hidden -PassThru
Add-L ('server_pid=' + $p.Id)
$up = $false
for ($i = 1; $i -le 40; $i++) { Start-Sleep -Seconds 1; if (@(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue | Where-Object { $_.OwningProcess -eq $p.Id }).Count -gt 0) { $up = $true; Add-L ('listen_after_sec=' + $i); break }; if ($p.HasExited) { break } }
Add-L ('up=' + $up + ' listen_addr=' + (@(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue | ForEach-Object { [string]$_.LocalAddress }) -join ','))

$common = @('--no-defaults', '--host=127.0.0.1', ('--port=' + $Port), '--protocol=TCP', '--user=root', '--skip-ssl-verify-server-cert')
$variants = [ordered]@{
  'V1_eab656dd_batch_skipcol'      = @('--batch', '--skip-column-names')
  'V2_batch_skipcol_raw'           = @('--batch', '--skip-column-names', '--raw')
  'V3_nobatch_skipcol'             = @('--skip-column-names')
  'V4_nobatch_skipcol_raw'         = @('--skip-column-names', '--raw')
}
$tail = @('--default-character-set=utf8mb4', '--connect-timeout=5')
$queries = [ordered]@{
  'Q1_u15b'   = 'SELECT CONCAT_WS(0x09, VERSION(), @@port, @@bind_address, @@skip_networking, @@character_set_server)'
  'QDD_u15b'  = 'SELECT @@datadir'
  'QD4_u15d_shape' = "SELECT CONCAT_WS(0x09,(SELECT COUNT(*) FROM mysql.db),(SELECT IFNULL(MAX(user),'none') FROM mysql.db WHERE 1=0),(SELECT COUNT(*) FROM information_schema.schemata),(SELECT COUNT(*) FROM mysql.db),(SELECT COUNT(*) FROM mysql.db),(SELECT COUNT(*) FROM mysql.db),(SELECT COUNT(*) FROM mysql.db),(SELECT COUNT(*) FROM mysql.db))"
  'QNL_count' = "SELECT COUNT(*) FROM mysql.user WHERE host NOT IN ('localhost','127.0.0.1','::1')"
}
function Get-Q([string[]]$a) {
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  $psi.FileName = $cli
  $psi.Arguments = (($a | ForEach-Object { if ($_ -match ' ') { '"' + $_ + '"' } else { $_ } }) -join ' ')
  $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
  $pr = [System.Diagnostics.Process]::Start($psi)
  $ms = New-Object System.IO.MemoryStream
  $pr.StandardOutput.BaseStream.CopyTo($ms)
  $er = $pr.StandardError.ReadToEnd()
  $pr.WaitForExit()
  return @{ B = $ms.ToArray(); E = $er; X = $pr.ExitCode }
}
foreach ($vk in $variants.Keys) {
  foreach ($qk in $queries.Keys) {
    $a = @($common + $variants[$vk] + $tail + @('--execute=' + $queries[$qk]))
    $r = Get-Q $a
    $b = $r.B
    $nTab = @($b | Where-Object { $_ -eq 9 }).Count
    $nBs = @($b | Where-Object { $_ -eq 92 }).Count
    $nLf = @($b | Where-Object { $_ -eq 10 }).Count
    $hex = (($b | Select-Object -First 96 | ForEach-Object { $_.ToString('x2') }) -join ' ')
    Add-L ('BYTES ' + $vk + ' ' + $qk + ' exit=' + $r.X + ' stderr_len=' + $r.E.Length + ' len=' + $b.Length + ' tab09=' + $nTab + ' bslash5c=' + $nBs + ' lf0a=' + $nLf)
    if ($qk -ne 'QDD_u15b') { Add-L ('HEX   ' + $vk + ' ' + $qk + ' ' + $hex) }
    # same call the way u15b does it (PS 5.1 & exe 2>&1 , ErrorRecord split)
    $so = New-Object 'System.Collections.Generic.List[string]'; $se = 0
    & $cli @a 2>&1 | ForEach-Object { if ($_ -is [System.Management.Automation.ErrorRecord]) { $se++ } else { $so.Add([string]$_) } }
    $first = [string]($so | Select-Object -First 1)
    $split = $first.Split("`t").Count
    $nBsS = ($first.ToCharArray() | Where-Object { $_ -eq [char]92 }).Count
    $extra = ''
    if ($qk -eq 'QDD_u15b') { $dd = $first.TrimEnd('\', '/'); $extra = ' like_datadir=' + ($dd.Replace('/', '\') -like ($data + '*')) + ' expected_bslash_in_path=' + (($data + '\').ToCharArray() | Where-Object { $_ -eq [char]92 }).Count }
    if ($qk -eq 'QNL_count') { $extra = ' value=' + $first }
    Add-L ('PS    ' + $vk + ' ' + $qk + ' stdout_lines=' + $so.Count + ' stderr_lines=' + $se + ' split_tab_fields=' + $split + ' bslash_chars=' + $nBsS + $extra)
  }
}
# nonlocal identity (user , host , is_role only ; no password column)
$a = @($common + @('--batch', '--raw') + $tail + @("--execute=SELECT user, CONCAT('[', host, ']') AS host_br, is_role FROM mysql.user ORDER BY user, host"))
$r = Get-Q $a
foreach ($ln in ([Text.Encoding]::UTF8.GetString($r.B)).Split("`n")) { if ($ln.Length -gt 0) { Add-L ('USERS ' + $ln.Replace("`t", ' | ')) } }
$a = @($common + @('--batch', '--raw', '--skip-column-names') + $tail + @("--execute=SELECT CONCAT(user, '@[', host, '] is_role=', is_role) FROM mysql.user WHERE host NOT IN ('localhost','127.0.0.1','::1')"))
$r = Get-Q $a
foreach ($ln in ([Text.Encoding]::UTF8.GetString($r.B)).Split("`n")) { if ($ln.Length -gt 0) { Add-L ('NONLOCAL ' + $ln) } }

# teardown : only this pid
$ad = Join-Path $Bin 'mariadb-admin.exe'
& $ad --no-defaults --host=127.0.0.1 ('--port=' + $Port) --protocol=TCP --user=root --skip-ssl-verify-server-cert shutdown *> $null
Add-L ('admin_shutdown_exit=' + $LASTEXITCODE)
$gone = $false
for ($i = 1; $i -le 30; $i++) { Start-Sleep -Seconds 1; if (-not (Get-Process -Id $p.Id -ErrorAction SilentlyContinue)) { $gone = $true; Add-L ('server_gone_after_sec=' + $i); break } }
if (-not $gone) { Stop-Process -Id $p.Id -Force; Start-Sleep -Seconds 2; Add-L ('server_forced=yes gone=' + (-not (Get-Process -Id $p.Id -ErrorAction SilentlyContinue))) }
Remove-Item -LiteralPath $base -Recurse -Force
Add-L ('base_removed=' + (-not (Test-Path -LiteralPath $base)))
Add-L ('after port_listen=' + @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue).Count)
$l3307a = (@(Get-NetTCPConnection -State Listen -LocalPort 3307 -ErrorAction SilentlyContinue | ForEach-Object { [string]$_.LocalAddress + '/' + $_.OwningProcess } | Sort-Object) -join ',')
$pa = (@(Get-Process mariadbd -ErrorAction SilentlyContinue | ForEach-Object { $_.Id } | Sort-Object) -join ',')
Add-L ('after 3306_listen=' + @(Get-NetTCPConnection -State Listen -LocalPort 3306 -ErrorAction SilentlyContinue).Count + ' 3307_listen=' + $l3307a + ' mariadbd_pids=' + $pa + ' same_as_before=' + (($l3307a -ceq $l3307b) -and ($pa -ceq $pb)))
[IO.File]::WriteAllLines($outFile, $log.ToArray(), (New-Object System.Text.UTF8Encoding($false)))
Write-Output ('lines=' + $log.Count)
