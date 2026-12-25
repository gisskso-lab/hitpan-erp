# u17_static_and_mock.ps1 - static check + mock runs of u17_carry.ps1 on the dev PC (no real origin , no C:\R1 , fake values built at run time)
# Usage : powershell -NoProfile -ExecutionPolicy Bypass -File u17_static_and_mock.ps1 -MockRoot <new folder under %LOCALAPPDATA%\Temp> -ScanRepo <repo that holds the scan script>
# -Chunk <file> = run the cases against another copy of the chunk (an older one , to see the failure again) ; -Only <A,B,..> = some cases only
# Each case has its own fake R1 folder and its own bare origin ; up to 4 cases run side by side , output is printed in case order.
param([Parameter(Mandatory = $true)][string]$MockRoot, [Parameter(Mandatory = $true)][string]$ScanRepo, [string]$Case = '', [int]$Parallel = 4, [string]$Chunk = '', [string]$Only = '')
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$tmHere = Split-Path -Parent $PSCommandPath
$tmChunk = Join-Path $tmHere 'u17_carry.ps1'; if ($Chunk) { $tmChunk = $Chunk }
$tmUtf8 = New-Object System.Text.UTF8Encoding($false)
$tmBr = 'evidence/20261223-DF-B-029-5-r1'
$tmCases = @('A_normal', 'B_secret_in_evidence', 'C_remote_branch_exists', 'D_bytes_eol_korean', 'E_photo_binary_mixed', 'F_source_folder_missing', 'G_rerun_after_halt', 'H_passwordless_reply_hold', 'I_reply_count_then_pick', 'J_push_refused_then_rerun', 'K_interrupted_leftover', 'L_second_run_after_ok', 'M_name_in_cp949_utf16', 'N_guards', 'O_user_agent_same_bytes_hold', 'P_reply_held_by_live_child', 'Q_source_changed_before_copy', 'R_reply_live_writer', 'S_reply_exclusive_lock', 'T_source_changed_after_copy')
if ($Only) { $tmCases = @($tmCases | Where-Object { @($Only.Split(',')) -ccontains $_.Substring(0, 1) }) }

function Get-TmKo { param([int[]]$Code) -join ($Code | ForEach-Object { [char]$_ }) }
$tmEvRel = 'docs/' + (Get-TmKo @(0xAC80, 0xC99D)) + '/' + (Get-TmKo @(0xC99D, 0xAC70))
$tmRep = $tmEvRel + '/DF-B-029-5/00_' + (Get-TmKo @(0xD658, 0xACBD, 0xC900, 0xBE44)) + '/u15_u16_' + (Get-TmKo @(0xC2E4, 0xCE21)) + 'PC' + (Get-TmKo @(0xD68C, 0xC2E0))
$tmSix = @(('00_' + (Get-TmKo @(0xC785, 0xB825))), ('01_' + (Get-TmKo @(0xC2E4, 0xD589, 0xC804))), ('02_' + (Get-TmKo @(0xAD00, 0xCC30))), ('04_' + (Get-TmKo @(0xB300, 0xC0C1))), ('05_' + (Get-TmKo @(0xD658, 0xACBD))), ('06_' + (Get-TmKo @(0xC2DC, 0xAC01))))
$tmRaw = '03_' + (Get-TmKo @(0xC6D0, 0xBCF8))
$tmTests = @('DF-B-003-4\L3-1\1', 'DF-B-003-4\L3-3\1', 'DF-B-029-5\L4-2\1', 'DF-B-029-5\L4-1\1')
function Invoke-TmGit { param([string]$Dir, [string[]]$GitArgs) $tmO = @(& git -C $Dir @GitArgs 2>$null); $script:tmGx = $LASTEXITCODE; $tmO }
function Write-TmText { param([string]$P, [string]$T) New-Item -ItemType Directory -Force -Path (Split-Path -Parent $P) | Out-Null; [IO.File]::WriteAllText($P, $T, $script:tmUtf8) }
function Get-TmSha { param([string]$P) 
    # shared read : a source may be held open for writing by a live child process
    $tmFs = New-Object System.IO.FileStream($P, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try { ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($tmFs)).Replace('-', '')).ToLowerInvariant() } finally { $tmFs.Dispose() }
}
function Start-TmHeldReply {
    # same shape as the measurement PC : shell "u15c > u15c_out.txt" , u15c starts the test api with its own log files and ends , the api stays alive
    # and keeps the inherited handle of u15c_out.txt . -Writer : the live child also keeps writing to the inherited output
    param([string]$R1, [switch]$Writer)
    $tmDir = Split-Path -Parent $R1; $tmFk = Join-Path $tmDir 'fake_u15c.ps1'; $tmPidF = Join-Path $tmDir 'child.pid'
    $tmSrcL = @('$d = Split-Path -Parent $PSCommandPath', "'U15C_begin_utc=2026-12-23T13:46:00Z'")
    if ($Writer) {
        [IO.File]::WriteAllText((Join-Path $tmDir 'writer.cmd'), "@echo off`r`nfor /l %%i in (1,1,600) do (`r`necho tick %%i`r`nping -n 2 127.0.0.1 >nul`r`n)`r`n")
        $tmSrcL += '$p = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -ArgumentList (''/d /c "'' + $d + ''\writer.cmd"'') -NoNewWindow -PassThru'
    } else { $tmSrcL += '$p = Start-Process -FilePath "$env:SystemRoot\System32\ping.exe" -ArgumentList @(''-n'', ''600'', ''127.0.0.1'') -RedirectStandardOutput "$d\api.log" -RedirectStandardError "$d\api.err" -WindowStyle Hidden -PassThru' }
    $tmSrcL += '[IO.File]::WriteAllText("$d\child.pid", [string]$p.Id)'; $tmSrcL += "'DONE exit=0'"
    Write-TmText $tmFk (($tmSrcL -join "`n") + "`n")
    $tmL = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -WindowStyle Hidden -PassThru -ArgumentList ('/d /s /c "powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $tmFk + '" > "' + (Join-Path $R1 'private\T20c\u15c_out.txt') + '" 2>&1"')
    while (-not $tmL.HasExited) { Start-Sleep -Milliseconds 100 }
    $script:tmHolder = [int][IO.File]::ReadAllText($tmPidF)
}
function Test-TmHolder { [bool](Get-Process -Id $script:tmHolder -ErrorAction SilentlyContinue) }
function Stop-TmHolder {
    # only the child this case started (writer.cmd : its own short ping ends by itself)
    if ($script:tmHolder) { Stop-Process -Id $script:tmHolder -Force -ErrorAction SilentlyContinue; $script:tmHolder = 0 }
}
function Get-TmShPath { param([string]$P) $P.Replace('\', '/') }
function New-TmTemplate {
    $tmSeed = Join-Path $MockRoot '_seed'; New-Item -ItemType Directory -Force -Path $tmSeed | Out-Null
    & git init -q -b main $tmSeed 2>$null
    foreach ($tmKv in @(@('user.name', 'gisskso-lab'), @('user.email', ('274528681+gisskso-lab' + '@' + 'users.noreply.github.com')), @('core.autocrlf', 'false'))) { Invoke-TmGit $tmSeed @('config', $tmKv[0], $tmKv[1]) | Out-Null }
    $tmSp = Join-Path $tmSeed 'scripts\readonly'; New-Item -ItemType Directory -Force -Path $tmSp | Out-Null
    & cmd.exe /d /c ('git -C "' + $ScanRepo + '" cat-file blob 3b00163f27f7675bffec51f99b22d2c687dd0155 > "' + $tmSp + '\20261203_r1_evidence_push_scan.ps1"')
    & cmd.exe /d /c ('git -C "' + $ScanRepo + '" cat-file blob origin/main:.gitattributes > "' + $tmSeed + '\.gitattributes"')
    & cmd.exe /d /c ('git -C "' + $ScanRepo + '" cat-file blob origin/main:.gitignore > "' + $tmSeed + '\.gitignore"')
    Write-TmText (Join-Path $tmSeed 'docs\a.md') "one`ntwo`n"; Write-TmText (Join-Path $tmSeed 'docs\b.md') "one`r`ntwo`r`n"
    Invoke-TmGit $tmSeed @('add', '-A') | Out-Null; Invoke-TmGit $tmSeed @('commit', '-q', '-m', 'seed') | Out-Null
    & git clone -q --bare $tmSeed (Join-Path $MockRoot '_origin.git') 2>$null
}
function New-TmFixture {
    param([string]$Name)
    $tmD = Join-Path $MockRoot $Name; $tmR = Join-Path $tmD 'R1'
    New-Item -ItemType Directory -Force -Path $tmR | Out-Null
    Copy-Item -LiteralPath (Join-Path $MockRoot '_origin.git') -Destination (Join-Path $tmD 'origin.git') -Recurse
    & git clone -q -c core.autocrlf=true (Join-Path $tmD 'origin.git') (Join-Path $tmR 'hitpan-erp') 2>$null
    # the repo copy is "in the middle of work" : other branch , one changed file , one staged file , one untracked file
    $tmW = Join-Path $tmR 'hitpan-erp'
    Invoke-TmGit $tmW @('switch', '-q', '-c', 'work/x') | Out-Null
    [IO.File]::AppendAllText((Join-Path $tmW 'docs\a.md'), "dirty`n"); Write-TmText (Join-Path $tmW 'docs\staged.md') "s`n"; Invoke-TmGit $tmW @('add', 'docs/staged.md') | Out-Null; Write-TmText (Join-Path $tmW 'untracked.md') "u`n"
    $tmEv = Join-Path $tmR 'u15\ev'
    foreach ($tmT in $tmTests) {
        foreach ($tmS in $tmSix) { Write-TmText (Join-Path $tmEv ($tmT + '\' + $tmS + '.txt')) ("test=" + $tmT + "`nweb=http://127.0.0.1:5171`nfile=" + $tmS + "`n") }
        if ($tmT -cne $tmTests[0]) { continue }
        Write-TmText (Join-Path $tmEv ($tmT + '\' + $tmRaw + '\node_obs.txt')) "2026-12-23T14:16:01.000Z | cookies_after_logout count=2 hitpan_bo=1`n"
        Write-TmText (Join-Path $tmEv ($tmT + '\' + $tmRaw + '\node_A_stderr.txt')) ''
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $tmEv '_photo_not_for_carry') | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $tmEv '_photo_not_for_carry\L3-3_after_login.png'), [byte[]](0x89, 0x50, 0x4E, 0x47, 0, 1, 2, 3))
    $tmC = Join-Path $tmR 'private\T20c'
    $tmI = 0
    foreach ($tmQ in @(@('u15ap', 'U15AP_begin_utc'), @('u15a2', 'U15A2_begin_utc'), @('u15b', 'U15B_begin_utc'), @('u15b2', 'U15B_begin_utc'), @('u15b3', 'U15B_begin_utc'), @('u15c', 'U15C_begin_utc'), @('u15d', 'U15D_begin_utc'), @('u16', 'U16_begin'))) {
        $tmI++; $tmBody = 'S1_bad=0' + "`r`n"
        if ($tmQ[0] -ceq 'u15b2' -or $tmQ[0] -ceq 'u15b3') { $tmBody += 'U15BR_begin_utc=2026-12-23T13:3' + $tmI + ":00Z`r`nDONE exit=0 code=OK`r`n" }
        Write-TmText (Join-Path $tmC ($tmQ[0] + '_out.txt')) ($tmBody + $tmQ[1] + '=2026-12-23T13:4' + $tmI + ":00Z`r`nB0_3306_listen_addrs=::,0.0.0.0`r`nDONE exit=0`r`n")
    }
    # unrelated files : old reply , same-day read reply without a begin line , err file , ps1
    Write-TmText (Join-Path $tmC 'hb_s2_out.txt') "[W1] old`n"; (Get-Item -LiteralPath (Join-Path $tmC 'hb_s2_out.txt')).LastWriteTimeUtc = [DateTime]'2026-12-21T01:00:00'
    Write-TmText (Join-Path $tmC 'ro_check_out.txt') "R_files=74`nR_DONE`n"; Write-TmText (Join-Path $tmC 'u16_err.txt') ''; Write-TmText (Join-Path $tmC 'x.ps1') "'x'`n"
    return $tmR
}
function Invoke-TmChunk {
    param([string]$Tag, [string]$R1, [string[]]$More, [string]$File = $script:tmChunk)
    $tmSw = [Diagnostics.Stopwatch]::StartNew()
    $tmOut = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $File -Base $R1 -MockMode @More 2>&1 | ForEach-Object { [string]$_ })
    '--- run ' + $Tag + ' args=' + (@($More | Where-Object { $_ -cnotmatch '^[0-9a-f]{12,64}$' }) -join ' ')
    $tmOut | ForEach-Object { '    ' + $_ }
    $script:tmLast = [string]$tmOut[-1]; $script:tmAllOut = $tmOut -join "`n"
}
function Test-Tm { param([string]$What, [bool]$Ok) if (-not $Ok) { $script:tmBad++ }; '  CHECK ' + $What + '=' + $(if ($Ok) { 'as_expected' } else { 'NOT_AS_EXPECTED' }) }
function Get-TmOrigin { param([string]$R1) @(Invoke-TmGit (Join-Path (Split-Path -Parent $R1) 'origin.git') @('for-each-ref', '--format=%(refname) %(objectname)')) }
function Test-TmNoTrace {
    # after a HALT before push : origin has main only , no worktree , no own branch
    param([string]$R1)
    Test-Tm 'origin_refs_main_only' ((@(Get-TmOrigin $R1).Count -eq 1))
    Test-Tm 'own_worktree_gone' (-not (Test-Path -LiteralPath (Join-Path $R1 'u17_wt')))
    Invoke-TmGit (Join-Path $R1 'hitpan-erp') @('rev-parse', '--verify', '--quiet', ('refs/heads/' + $tmBr)) | Out-Null
    Test-Tm 'own_local_branch_gone' ($tmGx -ne 0)
}
function Test-TmPushed {
    # independent check : fresh clone of the BARE ORIGIN carry branch (autocrlf off) , every new file against its source file by sha256
    param([string]$R1, [int]$Expect)
    $tmO = Join-Path (Split-Path -Parent $R1) 'origin.git'; $tmBadN = 0; $tmN = 0
    $tmBack = Join-Path (Split-Path -Parent $R1) 'readback'
    & git clone -q -c core.autocrlf=false -c core.longpaths=true --branch $tmBr $tmO $tmBack 2>$null
    $tmTop = (Join-Path $tmBack $tmEvRel.Replace('/', '\')); $tmRepAbs = Join-Path $tmBack $tmRep.Replace('/', '\')
    foreach ($tmF in @(Get-ChildItem -LiteralPath $tmTop -Recurse -Force -File)) {
        $tmN++
        if ($tmF.Name -ceq 'MANIFEST_u17.txt') { continue }
        if ($tmF.FullName.StartsWith($tmRepAbs + '\', [StringComparison]::Ordinal)) { $tmSrc = Join-Path $R1 ('private\T20c\' + $tmF.Name) } else { $tmSrc = Join-Path $R1 ('u15\ev\' + $tmF.FullName.Substring($tmTop.Length + 1)) }
        if ((-not (Test-Path -LiteralPath $tmSrc)) -or (Get-TmSha $tmF.FullName) -cne (Get-TmSha $tmSrc)) { $tmBadN++; '  DIFF ' + $tmF.Name }
    }
    '  ORIGIN_READBACK files=' + $tmN + ' different=' + $tmBadN
    Test-Tm ('origin_files_' + $Expect + '_all_bytes_same') ($tmN -eq $Expect -and $tmBadN -eq 0)
    Test-Tm 'origin_refs_main_and_carry' ((@(Get-TmOrigin $R1).Count -eq 2))
    Test-Tm 'own_worktree_gone' (-not (Test-Path -LiteralPath (Join-Path $R1 'u17_wt')))
    Test-Tm 'one_commit_on_main' ((@(Invoke-TmGit $tmO @('rev-list', '--count', ('main..' + $tmBr))) -join '') -ceq '1')
}
$tmNameEnd = 'code=HALT files=0 commit=none remote_sha_match=no mismatch=0 reason='

if ($Case) {
    $tmBad = 0; $tmLast = ''; $tmGx = 0; $tmAllOut = ''; $tmHolder = 0
    '### CASE ' + $Case
    $tmR1 = New-TmFixture $Case
    $tmEvD = Join-Path $tmR1 'u15\ev'; $tmCd = Join-Path $tmR1 'private\T20c'
    $tmObs = Join-Path $tmEvD ($tmTests[0] + '\' + $tmSix[2] + '.txt')
    $tmFakeVal = 'zz' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $tmFake = ('pass' + 'word') + '=' + $tmFakeVal
    switch -CaseSensitive ($Case) {
        'A_normal' {
            Invoke-TmChunk 'A1' $tmR1 @('-ExpectSelfSha', (Get-TmSha $tmChunk))
            Test-Tm 'code_OK' ($tmLast.StartsWith('DONE code=OK files=35 ')); Test-TmPushed $tmR1 35
            Test-Tm 'repo_copy_state_same' ($tmAllOut.Contains('Z_repo_copy_state_same=True'))
        }
        'B_secret_in_evidence' {
            [IO.File]::AppendAllText($tmObs, $tmFake + "`n")
            $tmKeep = Get-TmSha $tmObs
            Invoke-TmChunk 'B1' $tmR1 @()
            Test-Tm 'halt_before_commit' ($tmLast -ceq ('DONE ' + $tmNameEnd + 'scan_hit_before_commit')); Test-Tm 'line_4_reported' ($tmAllOut.Contains('line=4 rule='))
            Test-Tm 'value_not_printed' (-not $tmAllOut.Contains($tmFakeVal)); Test-Tm 'source_not_changed' ((Get-TmSha $tmObs) -ceq $tmKeep); Test-TmNoTrace $tmR1
        }
        'C_remote_branch_exists' {
            Invoke-TmGit (Join-Path $tmR1 '..\origin.git') @('update-ref', ('refs/heads/' + $tmBr), 'main') | Out-Null
            $tmB4 = (Get-TmOrigin $tmR1) -join '|'
            Invoke-TmChunk 'C1' $tmR1 @()
            Test-Tm 'halt_remote_exists' ($tmLast -ceq ('DONE ' + $tmNameEnd + 'remote_branch_exists')); Test-Tm 'origin_refs_unchanged' (((Get-TmOrigin $tmR1) -join '|') -ceq $tmB4)
        }
        'D_bytes_eol_korean' {
            $tmKr = Get-TmKo @(0xD55C, 0xAE00, 0x20, 0xC774, 0xB984)
            $tmRd = Join-Path $tmEvD ($tmTests[2] + '\' + $tmRaw); New-Item -ItemType Directory -Force -Path $tmRd | Out-Null
            Write-TmText (Join-Path $tmRd 'mixed.txt') "a`r`nb`nc`r`nlast_no_newline"
            Write-TmText (Join-Path $tmRd 'crlf.log') "a`r`nb`r`n"
            Write-TmText (Join-Path $tmRd ($tmKr + ' [1].txt')) ($tmKr + "`r`n" + $tmKr + "`n")
            [IO.File]::WriteAllText((Join-Path $tmRd 'bom8.txt'), "x`r`n", (New-Object System.Text.UTF8Encoding($true)))
            [IO.File]::WriteAllText((Join-Path $tmCd 'u15c_out.txt'), "U15C_begin_utc=2026-12-23T13:46:00Z`r`n" + $tmKr + "`r`n", [Text.Encoding]::Unicode)
            [IO.File]::WriteAllBytes((Join-Path $tmRd 'cr_only.txt'), [byte[]](0x61, 0x0D, 0x62, 0x0D, 0x0D, 0x0A))
            Rename-Item -LiteralPath (Join-Path $tmCd 'u15d_out.txt') -NewName ($tmKr + '_out.txt')
            Invoke-TmChunk 'D1' $tmR1 @()
            Test-Tm 'code_OK' ($tmLast.StartsWith('DONE code=OK files=40 ')); Test-TmPushed $tmR1 40
        }
        'E_photo_binary_mixed' {
            $tmPng = [byte[]](0x89, 0x50, 0x4E, 0x47, 0, 9, 9); New-Item -ItemType Directory -Force -Path (Join-Path $tmEvD ($tmTests[1] + '\' + $tmRaw)) | Out-Null
            [IO.File]::WriteAllBytes((Join-Path $tmEvD ($tmTests[1] + '\shot.png')), $tmPng); [IO.File]::WriteAllBytes((Join-Path $tmEvD ($tmTests[1] + '\' + $tmRaw + '\shot.JPG')), $tmPng)
            [IO.File]::WriteAllBytes((Join-Path $tmEvD ($tmTests[1] + '\' + $tmRaw + '\png_named.txt')), $tmPng); [IO.File]::WriteAllBytes((Join-Path $tmEvD ($tmTests[1] + '\' + $tmRaw + '\t.zip')), $tmPng)
            Invoke-TmChunk 'E1' $tmR1 @()
            Test-Tm 'code_OK' ($tmLast.StartsWith('DONE code=OK files=35 ')); Test-TmPushed $tmR1 35
            $tmO = Join-Path $tmR1 '..\origin.git'
            Test-Tm 'photo_or_binary_in_commit_0' (@(Invoke-TmGit $tmO @('-c', 'core.quotepath=false', 'diff-tree', '-r', '--name-only', '--no-commit-id', $tmBr) | Where-Object { $_ -match '(?i)png|jpg|zip|_photo' }).Count -eq 0)
            $tmMan = @(Invoke-TmGit $tmO @('show', ($tmBr + ':' + $tmRep + '/MANIFEST_u17.txt')))
            Test-Tm 'manifest_not_carried_5' (@($tmMan | Where-Object { $_ -match ' \| (photo|photo_folder|binary_content|not_text_extension) \| ' }).Count -eq 5)
        }
        'F_source_folder_missing' {
            Remove-Item -LiteralPath (Join-Path $tmEvD 'DF-B-029-5\L4-1') -Recurse -Force
            Invoke-TmChunk 'F1' $tmR1 @()
            Test-Tm 'halt_source_missing' ($tmLast -ceq ('DONE ' + $tmNameEnd + 'source_folder_missing')); Test-TmNoTrace $tmR1
        }
        'G_rerun_after_halt' {
            $tmKeepText = [IO.File]::ReadAllText($tmObs); [IO.File]::AppendAllText($tmObs, $tmFake + "`n")
            Invoke-TmChunk 'G1' $tmR1 @()
            Test-Tm 'first_halt' ($tmLast.EndsWith('reason=scan_hit_before_commit')); Test-TmNoTrace $tmR1
            [IO.File]::WriteAllText($tmObs, $tmKeepText, $tmUtf8)
            Invoke-TmChunk 'G2' $tmR1 @()
            Test-Tm 'second_OK' ($tmLast.StartsWith('DONE code=OK files=35 ')); Test-TmPushed $tmR1 35
        }
        'H_passwordless_reply_hold' {
            # same line the first real u15b reply holds (design memo sec 11)
            $tmF = Join-Path $tmCd 'u15b_out.txt'
            [IO.File]::AppendAllText($tmF, 'B3_nonlocal_user_count=WARNING: option --ssl-verify-server-cert is disabled, because of an insecure ' + ('pass' + 'word') + "less login.`r`n")
            Invoke-TmChunk 'H1' $tmR1 @()
            Test-Tm 'first_halt' ($tmLast.EndsWith('reason=scan_hit_before_commit')); Test-TmNoTrace $tmR1
            Invoke-TmChunk 'H2_hold' $tmR1 @('-HoldSha', (Get-TmSha $tmF).Substring(0, 12))
            Test-Tm 'hold_OK' ($tmLast.StartsWith('DONE code=OK files=34 ')); Test-TmPushed $tmR1 34
        }
        'I_reply_count_then_pick' {
            Write-TmText (Join-Path $tmCd 'u15b_try0_out.txt') "U15B_begin_utc=2026-12-23T13:59:00Z`r`nDONE exit=0`r`n"
            Invoke-TmChunk 'I1' $tmR1 @()
            Test-Tm 'halt_reply_count' ($tmLast.EndsWith('reason=reply_count_B_4_expected_3')); Test-TmNoTrace $tmR1
            $tmSel = @('u15ap', 'u15a2', 'u15b', 'u15b2', 'u15b3', 'u15c', 'u15d', 'u16' | ForEach-Object { (Get-TmSha (Join-Path $tmCd ($_ + '_out.txt'))).Substring(0, 12) }) -join ','
            Invoke-TmChunk 'I2_pick' $tmR1 @('-ReplySha', $tmSel)
            Test-Tm 'pick_OK' ($tmLast.StartsWith('DONE code=OK files=35 ')); Test-TmPushed $tmR1 35
        }
        'J_push_refused_then_rerun' {
            $tmHook = Join-Path $tmR1 '..\origin.git\hooks\pre-receive'; Write-TmText $tmHook "#!/bin/sh`nexit 1`n"
            Invoke-TmChunk 'J1' $tmR1 @()
            Test-Tm 'halt_push_failed' ($tmLast -ceq ('DONE ' + $tmNameEnd + 'push_failed')); Test-TmNoTrace $tmR1
            Remove-Item -LiteralPath $tmHook -Force
            Invoke-TmChunk 'J2' $tmR1 @()
            Test-Tm 'second_OK' ($tmLast.StartsWith('DONE code=OK files=35 ')); Test-TmPushed $tmR1 35
        }
        'K_interrupted_leftover' {
            # state after a closed window : worktree + local branch are there , nothing pushed
            $tmW2 = Join-Path $tmR1 'hitpan-erp'
            Invoke-TmGit $tmW2 @('worktree', 'add', '-q', '--no-track', '-b', $tmBr, (Join-Path $tmR1 'u17_wt'), 'origin/main') | Out-Null
            Invoke-TmChunk 'K1' $tmR1 @()
            Test-Tm 'halt_leftover' ($tmLast.EndsWith('reason=leftover_from_interrupted_run'))
            Invoke-TmChunk 'K2_clean' $tmR1 @('-CleanLeftover')
            Test-Tm 'clean_OK' ($tmLast.StartsWith('DONE code=OK files=35 ')); Test-TmPushed $tmR1 35
        }
        'L_second_run_after_ok' {
            Invoke-TmChunk 'L1' $tmR1 @(); Test-Tm 'first_OK' ($tmLast.StartsWith('DONE code=OK files=35 '))
            $tmB4 = (Get-TmOrigin $tmR1) -join '|'
            Invoke-TmChunk 'L2' $tmR1 @()
            Test-Tm 'halt_remote_exists' ($tmLast.EndsWith('reason=remote_branch_exists')); Test-Tm 'origin_refs_unchanged' (((Get-TmOrigin $tmR1) -join '|') -ceq $tmB4)
        }
        'M_name_in_cp949_utf16' {
            $tmF = Join-Path $tmCd 'u16_out.txt'
            [IO.File]::AppendAllText($tmF, 'dir=C:\Users\' + $env:USERNAME + "\x`r`n", [Text.Encoding]::GetEncoding(949))
            [IO.File]::WriteAllText((Join-Path $tmCd 'u15d_out.txt'), "U15D_begin_utc=2026-12-23T13:47:00Z`r`npc=" + $env:COMPUTERNAME + "`r`n", [Text.Encoding]::Unicode)
            Invoke-TmChunk 'M1' $tmR1 @()
            Test-Tm 'halt_scan' ($tmLast.EndsWith('reason=scan_hit_before_commit'))
            Test-Tm 'both_name_hits' ($tmAllOut.Contains('u16_out.txt line=5 ') -and $tmAllOut.Contains('u15d_out.txt line=2 '))
            Test-Tm 'names_not_printed' (-not ($tmAllOut.Contains($env:USERNAME) -or $tmAllOut.Contains($env:COMPUTERNAME))); Test-TmNoTrace $tmR1
        }
        'O_user_agent_same_bytes_hold' {
            # u16_bo.js:243 writes the raw user agent : Chrome/<n>.0.0.0 looks like IPv4 ; the same file bytes sit in several test folders
            $tmUa = "2026-12-23T14:16:01.000Z | ctx=L3-1 | userAgent=Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/147.0.0.0 Safari/537.36`n"
            foreach ($tmT in $tmTests) { Write-TmText (Join-Path $tmEvD ($tmT + '\' + $tmSix[4] + '.txt')) $tmUa; Write-TmText (Join-Path $tmEvD ($tmT + '\' + $tmRaw + '\phase_browser.txt')) ('raw ' + $tmUa) }
            Invoke-TmChunk 'O1' $tmR1 @()
            Test-Tm 'first_halt' ($tmLast -ceq ('DONE ' + $tmNameEnd + 'scan_hit_before_commit')); Test-TmNoTrace $tmR1
            $tmH = @([regex]::Matches($tmAllOut, 'SCAN_HIT_FILE sha12=([0-9a-f]{12}) ') | ForEach-Object { $_.Groups[1].Value })
            Test-Tm 'eight_files_two_shas_named' ($tmH.Count -eq 8 -and @($tmH | Sort-Object -Unique).Count -eq 2)
            Invoke-TmChunk 'O2_hold' $tmR1 @('-HoldSha', (@($tmH | Sort-Object -Unique) -join ','))
            Test-Tm 'hold_OK' ($tmLast.StartsWith('DONE code=OK files=31 ')); Test-TmPushed $tmR1 31
        }
        'P_reply_held_by_live_child' {
            Start-TmHeldReply $tmR1; $tmF = Join-Path $tmCd 'u15c_out.txt'; $tmKeep = Get-TmSha $tmF
            $tmGh = 'no_error'; try { Get-FileHash -LiteralPath $tmF -Algorithm SHA256 -ErrorAction Stop | Out-Null } catch { $tmGh = $_.Exception.GetType().Name }
            '  OBSERVE Get-FileHash_on_held_reply=' + $tmGh + ' child_alive=' + (Test-TmHolder)
            $tmHeldEv = New-Object System.IO.FileStream($tmObs, [IO.FileMode]::Open, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite)  # one evidence file held the same way
            Invoke-TmChunk 'P1' $tmR1 @()
            Test-Tm 'child_still_alive' (Test-TmHolder); Test-Tm 'held_reply_not_changed' ((Get-TmSha $tmF) -ceq $tmKeep)
            Test-Tm 'code_OK' ($tmLast.StartsWith('DONE code=OK files=35 ')); Test-TmPushed $tmR1 35
            $tmHeldEv.Dispose(); Stop-TmHolder
        }
        'Q_source_changed_before_copy' {
            # Q1 : git runs post-checkout inside "worktree add" = after the source sha was taken , before the copy
            $tmF = Join-Path $tmCd 'u15c_out.txt'; $tmHk = Join-Path $tmR1 'hitpan-erp\.git\hooks\post-checkout'
            Write-TmText $tmHk ("#!/bin/sh`necho late >> '" + (Get-TmShPath $tmF) + "'`n")
            Invoke-TmChunk 'Q1' $tmR1 @()
            Test-Tm 'halt_copy_differs' ($tmLast -ceq 'DONE code=HALT files=0 commit=none remote_sha_match=no mismatch=1 reason=copy_bytes_differ+source_changed_during_run'); Test-TmNoTrace $tmR1
            Remove-Item -LiteralPath $tmHk -Force
            # Q2 : change between picking the reply and taking its bytes (test copy of the chunk with one added line at that point)
            $tmText = [IO.File]::ReadAllText($tmChunk); $tmAt = "    # text only , 10 MB limit (DC-657) , hold list`n"
            $tmAlt = Join-Path (Split-Path -Parent $tmR1) 'u17_carry_q2.ps1'
            [IO.File]::WriteAllText($tmAlt, $tmText.Replace($tmAt, "    [IO.File]::AppendAllText((Join-Path `$usT20c 'u15c_out.txt'), 'late2')`n"), $tmUtf8)
            Test-Tm 'test_line_added_once' (([regex]::Matches($tmText, [regex]::Escape($tmAt))).Count -eq 1)
            Invoke-TmChunk 'Q2' $tmR1 @() $tmAlt
            Test-Tm 'halt_changed_while_reading' ($tmLast -ceq ('DONE ' + $tmNameEnd + 'source_changed_while_reading')); Test-TmNoTrace $tmR1
            Invoke-TmChunk 'Q3_quiet_again' $tmR1 @(); Test-Tm 'rerun_OK' ($tmLast.StartsWith('DONE code=OK files=35 ')); Test-TmPushed $tmR1 35
        }
        'R_reply_live_writer' {
            Start-TmHeldReply $tmR1 -Writer
            Invoke-TmChunk 'R1' $tmR1 @()
            Test-Tm 'child_still_alive' (Test-TmHolder); Stop-TmHolder
            Test-Tm 'halt_changed' ($tmLast.StartsWith('DONE code=HALT files=0 commit=none ') -and $tmLast -cmatch 'reason=(source_changed_while_reading|copy_bytes_differ|source_changed_before_push)'); Test-TmNoTrace $tmR1
        }
        'S_reply_exclusive_lock' {
            $tmLk = New-Object System.IO.FileStream((Join-Path $tmCd 'u15c_out.txt'), [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
            Invoke-TmChunk 'S1' $tmR1 @(); $tmLk.Dispose()
            Test-Tm 'halt_exception' ($tmLast.StartsWith('DONE ' + $tmNameEnd + 'exception_')); Test-Tm 'locked_file_named' ($tmAllOut.Contains('READ_ERROR file=u15c_out.txt hresult=0x80070020')); Test-TmNoTrace $tmR1
        }
        'T_source_changed_after_copy' {
            # T1 : pre-commit hook = after the copy , before the push ; T2 : pre-receive hook of the fake origin = during the push
            $tmF = Join-Path $tmCd 'u15c_out.txt'; $tmHk = Join-Path $tmR1 'hitpan-erp\.git\hooks\pre-commit'; $tmSh = "#!/bin/sh`necho late >> '" + (Get-TmShPath $tmF) + "'`n"
            Write-TmText $tmHk $tmSh
            Invoke-TmChunk 'T1' $tmR1 @()
            Test-Tm 'halt_before_push' ($tmLast -ceq ('DONE ' + $tmNameEnd + 'source_changed_before_push+source_changed_during_run')); Test-TmNoTrace $tmR1
            Remove-Item -LiteralPath $tmHk -Force; Write-TmText (Join-Path $tmR1 '..\origin.git\hooks\pre-receive') $tmSh
            $tmKeep = Get-TmSha $tmF
            Invoke-TmChunk 'T2' $tmR1 @()
            Test-Tm 'halt_changed_during_push' ($tmLast.StartsWith('DONE code=HALT files=35 commit=') -and $tmLast.EndsWith(' remote_sha_match=yes mismatch=0 reason=source_changed_during_run'))
            $tmMan = @(Invoke-TmGit (Join-Path $tmR1 '..\origin.git') @('show', ($tmBr + ':' + $tmRep + '/MANIFEST_u17.txt')))
            Test-Tm 'pushed_sha_is_the_one_before_the_change' (@($tmMan | Where-Object { $_.StartsWith($tmKeep + ' | ') }).Count -eq 1 -and (Get-TmSha $tmF) -cne $tmKeep)
        }
        'N_guards' {
            Invoke-TmChunk 'N0_hold_not_matched' $tmR1 @('-HoldSha', ('0' * 12)); Test-Tm 'halt_hold' ($tmLast.EndsWith('reason=hold_sha_option_not_matched'))
            Invoke-TmChunk 'N1_self_sha' $tmR1 @('-ExpectSelfSha', ('0' * 64)); Test-Tm 'halt_self_sha' ($tmLast.EndsWith('reason=self_sha'))
            $tmO2 = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $tmChunk -Base $tmR1 2>&1 | ForEach-Object { [string]$_ }); '--- run N2_no_mock_switch'; '    ' + $tmO2[-1]
            Test-Tm 'halt_base' ($tmO2[-1].EndsWith('reason=base_not_C_R1'))
            Invoke-TmGit (Join-Path $tmR1 'hitpan-erp') @('remote', 'set-url', 'origin', 'https://example.invalid/x.git') | Out-Null
            Invoke-TmChunk 'N3_mock_with_url_remote' $tmR1 @(); Test-Tm 'halt_mock_remote' ($tmLast.EndsWith('reason=mock_remote_not_local')); Test-TmNoTrace $tmR1
        }
    }
    'CASE_RESULT ' + $Case + ' not_as_expected=' + $tmBad
    return
}

# ---- main : static check ----
$tmAllSw = [Diagnostics.Stopwatch]::StartNew()
$tmBytes = [IO.File]::ReadAllBytes($tmChunk); $tmSrcText = [Text.Encoding]::ASCII.GetString($tmBytes); $tmStatic = 0
function Write-TmStatic { param([string]$Key, $Val, $Want) if ([string]$Val -cne [string]$Want) { $script:tmStatic++ }; 'STATIC_' + $Key + '=' + $Val + ' want=' + $Want }
'STATIC_file=' + (Split-Path -Leaf $tmChunk) + ' sha256=' + (Get-TmSha $tmChunk) + ' bytes=' + $tmBytes.Length + ' lines=' + ($tmSrcText.Split("`n").Length - 1)
Write-TmStatic 'cr_bytes' @($tmBytes | Where-Object { $_ -eq 13 }).Count 0
Write-TmStatic 'non_ascii_bytes' @($tmBytes | Where-Object { $_ -gt 127 }).Count 0
Write-TmStatic 'last_byte_lf' ($tmBytes[-1] -eq 10) 'True'
Write-TmStatic 'backslash_u_hex4' ([regex]::Matches($tmSrcText, '\\u[0-9a-fA-F]{4}').Count) 0
$tmErrs = $null; $tmToks = $null
$tmAst = [Management.Automation.Language.Parser]::ParseFile($tmChunk, [ref]$tmToks, [ref]$tmErrs)
Write-TmStatic 'parse_errors' $tmErrs.Count 0
$tmVars = @($tmAst.FindAll({ param($n) $n -is [Management.Automation.Language.VariableExpressionAst] }, $true) | ForEach-Object { $_.VariablePath.UserPath -creplace '^script:', '' } | Sort-Object -Unique -CaseSensitive)
Write-TmStatic 'vars_differ_only_by_case' @($tmVars | Group-Object { $_.ToLowerInvariant() } | Where-Object { $_.Count -gt 1 }).Count 0
Write-TmStatic 'empty_catch' @($tmAst.FindAll({ param($n) $n -is [Management.Automation.Language.CatchClauseAst] -and $n.Body.Statements.Count -eq 0 }, $true)).Count 0
Write-TmStatic 'exit_statement' @($tmAst.FindAll({ param($n) $n -is [Management.Automation.Language.ExitStatementAst] }, $true)).Count 0
$tmCmds = @($tmAst.FindAll({ param($n) $n -is [Management.Automation.Language.CommandAst] }, $true) | ForEach-Object { $_.GetCommandName() } | Where-Object { $_ } | Sort-Object -Unique)
Write-TmStatic 'commands_that_stop_or_change_the_pc' @($tmCmds | Where-Object { $_ -match '(?i)^(Stop-(Process|Service)|Start-(Process|Service)|Restart-|Remove-|Set-Item|New-ItemProperty|New-NetFirewall|Set-NetFirewall|sc|reg|netsh|taskkill|Invoke-(WebRequest|RestMethod|Expression)|Move-|Rename-|Clear-)' }).Count 0
Write-TmStatic 'forced_push_words' ([regex]::Matches($tmSrcText, "(?i)push[^\r\n]*(--force|'-f'|\+refs|--mirror|--all|--delete)").Count) 0
Write-TmStatic 'secret_folder_path' ([regex]::Matches($tmSrcText, 'R1_u15_secret').Count) 0
'STATIC_commands=' + ($tmCmds -join ',')
'STATIC_bad_total=' + $tmStatic

# ---- main : mock cases side by side ----
if (Test-Path -LiteralPath $MockRoot) { if (@(Get-ChildItem -LiteralPath $MockRoot -Force).Count -ne 0) { 'MOCK_ROOT_NOT_EMPTY'; return } } else { New-Item -ItemType Directory -Force -Path $MockRoot | Out-Null }
New-TmTemplate
$tmWait = New-Object System.Collections.Queue; foreach ($tmN in @($tmCases | Sort-Object { if ($_ -cmatch '^[GHIJKLOQT]_') { 0 } else { 1 } }, { $_ })) { $tmWait.Enqueue($tmN) }  # cases with two runs first
$tmRun = @{}; $tmPeak = 0
while ($tmWait.Count -gt 0 -or $tmRun.Count -gt 0) {
    while ($tmWait.Count -gt 0 -and $tmRun.Count -lt $Parallel) {
        $tmN = $tmWait.Dequeue()
        $tmRun[$tmN] = Start-Process -FilePath 'powershell.exe' -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $MockRoot ($tmN + '.out')) -RedirectStandardError (Join-Path $MockRoot ($tmN + '.err')) -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"'), '-MockRoot', ('"' + $MockRoot + '"'), '-ScanRepo', ('"' + $ScanRepo + '"'), '-Case', $tmN, '-Chunk', ('"' + $tmChunk + '"'))
        if ($tmRun.Count -gt $tmPeak) { $tmPeak = $tmRun.Count }
    }
    foreach ($tmN in @($tmRun.Keys)) { if ($tmRun[$tmN].HasExited) { $tmRun.Remove($tmN) } }
    Start-Sleep -Milliseconds 150
}
$tmTot = 0; $tmDone = 0
foreach ($tmN in $tmCases) {
    $tmTxt = @([IO.File]::ReadAllLines((Join-Path $MockRoot ($tmN + '.out')), $tmUtf8)); $tmTxt
    $tmEl = @([IO.File]::ReadAllLines((Join-Path $MockRoot ($tmN + '.err')))).Count; if ($tmEl) { 'CASE_STDERR_LINES ' + $tmN + '=' + $tmEl; $tmTot++ }
    $tmM = [regex]::Match(($tmTxt -join "`n"), 'CASE_RESULT \S+ not_as_expected=(\d+)'); if ($tmM.Success) { $tmDone++; $tmTot += [int]$tmM.Groups[1].Value }
}
'MOCK_cases_done=' + $tmDone + ' of ' + $tmCases.Count + ' not_as_expected_total=' + $tmTot + ' peak_parallel=' + $tmPeak + ' seconds=' + [int]$tmAllSw.Elapsed.TotalSeconds
