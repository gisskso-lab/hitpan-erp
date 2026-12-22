$P = 'C:\R1\private\l2r5'; $B = Join-Path $P 'bin_4198ff85'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $B '20261222_l2r5_c0.ps1') -OutDir (Join-Path $P 'c0_00') -NextStart B0 -Baseline (Join-Path $P 's0_now_20261222_075102.txt') *> (Join-Path $P 'c0_00_console.txt')
$c0x = $LASTEXITCODE
$res = @('C0_EXIT=' + $c0x)
if ($c0x -eq 11) {
  & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $B '20261222_l2r5_s0_fingerprint.ps1') -OutFile (Join-Path $P 'B0.txt') -Compare (Join-Path $P 'c0_00\fp_c0.txt') *> (Join-Path $P 'b0_console.txt')
  $res += ('S0_B0_EXIT=' + $LASTEXITCODE)
} else { $res += 'S0_B0 skipped (C0 exit not 11)' }
[System.IO.File]::WriteAllLines((Join-Path $P 'c0b0_result.txt'), [string[]]$res)