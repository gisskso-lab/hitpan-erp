# u17_carry.ps1 - carry measurement-PC text evidence (u15 / u16 , round 1) to ONE git carry branch (DC-683). Windows PowerShell 5.1.
# ASCII-only source , LF. Korean path parts are built from code points (function Get-UsKo). Output is ASCII only (<kr> = non-ASCII run).
# Reads  : Base\u15\ev\{4 test folders}\1 , names+sizes+sha of Base\u15\ev\_photo_not_for_carry , Base\private\T20c\*_out.txt (top level only)
# Writes : Base\u17_wt (own git worktree , removed at the end) , repo copy .git (objects , refs/remotes/origin/main , refs/heads/<Branch>) , origin <Branch>
# Never  : source files , test db / api / web processes , services , firewall , registry , the u15 secret folder , other branches , PR , merge , forced push
# Order  : G scope -> R repo + remote -> S sources -> W worktree -> C copy + byte check + MANIFEST -> K1 scan folders -> commit -> V blob sha
#          -> K2 scan commit -> remote check again -> push -> remote sha -> Z cleanup + repo copy state + sources unchanged
# Shared read : a live test process may still hold a reply file open for writing (inherited output handle) , so files are opened with share ReadWrite+Delete.
#          The sha is taken from the very bytes that are checked ; sources are compared again at copy , right before push and at the end (changed -> HALT).
# Last line (fixed) : DONE code=OK|HALT files=N commit=<sha|none> remote_sha_match=yes|no mismatch=N reason=<none|...>
# Run again : any HALT before push leaves nothing behind (worktree and own local branch are removed) -> run the same command again.
#             Window closed / power loss in the middle -> HALT reason=leftover_* -> run again with -CleanLeftover.
param(
    [string]$Base = 'C:\R1',
    [string]$Branch = 'evidence/20261223-DF-B-029-5-r1',
    [string]$ExpectRemote = 'github.com/gisskso-lab/hitpan-erp',
    [string]$ExpectScanBlob = '3b00163f27f7675bffec51f99b22d2c687dd0155',
    [string]$ReplySince = '2026-12-23T00:00:00Z',
    [string]$ReplySha = '',
    [string]$HoldSha = '',
    [string]$ExpectSelfSha = '',
    [switch]$CleanLeftover,
    [switch]$MockMode
)
$ErrorActionPreference = 'Continue'
$usInv = [Globalization.CultureInfo]::InvariantCulture
$usUtf8 = New-Object System.Text.UTF8Encoding($false)
$usUtf8Strict = New-Object System.Text.UTF8Encoding($false, $true)
$usLatin = [Text.Encoding]::GetEncoding(28591)
$usIds = @(@($env:USERNAME, $env:COMPUTERNAME, (Split-Path -Leaf $env:USERPROFILE)) | Where-Object { $_ -and $_.Length -ge 2 } | Sort-Object -Unique)
$usReason = 'none'; $usStage = 'G'; $usCode = 'HALT'
$usFiles = 0; $usCommit = 'none'; $usRemoteMatch = 'no'; $usMismatch = 0
$usMadeTree = $false; $usMadeBranch = $false; $usPushed = $false
$usGitExit = 0; $usBefore = ''; $usItems = @(); $usNot = @(); $usHitLeaf = @{}; $usReading = ''; $usChanged = 0
$usAuthor = 'gisskso-lab'; $usMail = '274528681+gisskso-lab' + '@' + 'users.noreply.github.com'
$usSubject = 'evidence: DF-B-029-5 DF-B-003-4 round 1 before-fix measurement PC text evidence (read only)'

function Get-UsKo { param([int[]]$Code) -join ($Code | ForEach-Object { [char]$_ }) }
function Write-Us {
    param([string]$Line)
    $usOut = $Line
    foreach ($usId in $script:usIds) { $usOut = [regex]::Replace($usOut, '(?i)' + [regex]::Escape($usId), '<U>') }
    Write-Output ([regex]::Replace($usOut, '[^\x20-\x7E]+', '<kr>'))
}
function Stop-Us { param([string]$Why) throw ('HALT:' + $Why) }
function Get-UsBytes {
    # the only place that opens a file for reading its content ; $usReading names the file when the open or the read fails
    param([string]$FilePath)
    $script:usReading = $FilePath
    $usFs = [IO.File]::Open($FilePath, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try { $usMs = New-Object System.IO.MemoryStream; $usFs.CopyTo($usMs); $usBuf = $usMs.ToArray() } finally { $usFs.Dispose() }
    $script:usReading = ''
    return , $usBuf
}
function Get-UsBytesSha {
    param([byte[]]$Bytes)
    $usHasher = [Security.Cryptography.SHA256]::Create()
    try { ([BitConverter]::ToString($usHasher.ComputeHash($Bytes)).Replace('-', '')).ToLowerInvariant() } finally { $usHasher.Dispose() }
}
function Get-UsSha { param([string]$FilePath) Get-UsBytesSha (Get-UsBytes $FilePath) }
function Write-UsReadError {
    param([Exception]$Err)
    if ($script:usReading) { Write-Us ('READ_ERROR file=' + (Split-Path -Leaf $script:usReading) + ' hresult=0x' + $Err.GetBaseException().HResult.ToString('X8')) }
}
function Invoke-UsGit {
    param([string]$WorkDir, [string[]]$GitArgs)
    $usLines = @(& $script:usGit -C $WorkDir @GitArgs 2>$null)
    $script:usGitExit = $LASTEXITCODE
    $usLines
}
function Get-UsBlobShas {
    # sha256 of the raw bytes of committed blobs , same order as -Oids (git cat-file --batch , file in , file out , no PowerShell text pipe)
    param([string]$WorkDir, [string[]]$Oids)
    $usGitDir = @(Invoke-UsGit $WorkDir @('rev-parse', '--absolute-git-dir')) -join ''
    $usIn = (Join-Path $usGitDir 'u17_oids.txt').Replace('/', '\'); $usBin = (Join-Path $usGitDir 'u17_blobs.bin').Replace('/', '\')
    [IO.File]::WriteAllText($usIn, (($Oids -join "`n") + "`n"), $script:usUtf8)
    $usPsi = New-Object System.Diagnostics.ProcessStartInfo
    $usPsi.FileName = Join-Path $env:SystemRoot 'System32\cmd.exe'
    $usPsi.Arguments = '/d /s /c ""' + $script:usGit + '" -C "' + $WorkDir + '" cat-file --batch < "' + $usIn + '" > "' + $usBin + '""'
    $usPsi.UseShellExecute = $false; $usPsi.CreateNoWindow = $true
    $usProc = [Diagnostics.Process]::Start($usPsi); $usProc.WaitForExit()
    if ($usProc.ExitCode -ne 0) { Stop-Us 'blob_read_failed' }
    $usAlg = [Security.Cryptography.SHA256]::Create()
    $usData = [IO.File]::ReadAllBytes($usBin); $usPos = 0
    foreach ($usOid in $Oids) {
        # each entry = "<oid> blob <size>" LF , <size> raw bytes , LF
        $usEol = [Array]::IndexOf($usData, [byte]10, $usPos)
        $usHeadLine = [Text.Encoding]::ASCII.GetString($usData, $usPos, $usEol - $usPos)
        if ($usHeadLine -cnotmatch ('^' + $usOid + ' blob [0-9]+$')) { Stop-Us 'blob_read_header' }
        $usSize = [int]$usHeadLine.Split(' ')[2]
        ([BitConverter]::ToString($usAlg.ComputeHash($usData, $usEol + 1, $usSize)).Replace('-', '')).ToLowerInvariant()
        $usPos = $usEol + 1 + $usSize + 1
    }
    if ($usPos -ne $usData.Length) { Stop-Us 'blob_read_length' }
}
function Get-UsText {
    param([byte[]]$Bytes)
    $usN = $Bytes.Length
    if ($usN -ge 2 -and $Bytes[0] -eq 0xFF -and $Bytes[1] -eq 0xFE) { return @{ Enc = 'utf16le_bom'; Text = [Text.Encoding]::Unicode.GetString($Bytes, 2, $usN - 2) } }
    if ($usN -ge 2 -and $Bytes[0] -eq 0xFE -and $Bytes[1] -eq 0xFF) { return @{ Enc = 'utf16be_bom'; Text = [Text.Encoding]::BigEndianUnicode.GetString($Bytes, 2, $usN - 2) } }
    if ([Array]::IndexOf($Bytes, [byte]0) -ge 0) { return @{ Enc = 'binary'; Text = '' } }
    try {
        $usT = $script:usUtf8Strict.GetString($Bytes)
        if ($usT.Length -gt 0 -and [int]$usT[0] -eq 0xFEFF) { return @{ Enc = 'utf8_bom'; Text = $usT.Substring(1) } }
        return @{ Enc = 'utf8'; Text = $usT }
    } catch [System.Text.DecoderFallbackException] { return @{ Enc = 'cp949'; Text = [Text.Encoding]::GetEncoding(949).GetString($Bytes) } }
}
function Get-UsNameLines {
    # line numbers that hold the user name / PC name (same word rule as the push scan , but on the right decoding)
    param([string]$Text)
    $usHitLines = @(); $usSplit = $Text.Split("`n")
    foreach ($usId in $script:usIds) {
        $usRx = '(?i)' + [regex]::Escape($usId)
        if ($usId -match '^[\x00-\x7F]+$') { $usRx = '(?i)(?<![\p{L}\p{N}_])' + [regex]::Escape($usId) + '(?![\p{L}\p{N}_])' }
        if (-not [regex]::IsMatch($Text, $usRx)) { continue }
        for ($usI = 0; $usI -lt $usSplit.Length; $usI++) { if ([regex]::IsMatch($usSplit[$usI], $usRx)) { $usHitLines += ($usI + 1) } }
    }
    $usHitLines
}
function Write-UsChanged {
    # compare every carried source with the sha taken in stage S ; count goes to $usChanged
    param([string]$Tag)
    $script:usChanged = 0
    foreach ($usCi in $script:usItems) { if ((-not (Test-Path -LiteralPath $usCi.Src -PathType Leaf)) -or ((Get-UsSha $usCi.Src) -cne $usCi.Sha)) { $script:usChanged++; Write-Us ($Tag + '_source_changed file=' + $usCi.Show) } }
    Write-Us ($Tag + '_sources_changed=' + $script:usChanged + ' of ' + $script:usItems.Count)
}
function Get-UsState {
    # fingerprint of the repo copy : HEAD , branch , tracked changes , index , config
    $usHead = @(Invoke-UsGit $script:usRepo @('rev-parse', 'HEAD')) -join ''
    $usRef = @(Invoke-UsGit $script:usRepo @('rev-parse', '--abbrev-ref', 'HEAD')) -join ''
    $usStat = @(Invoke-UsGit $script:usRepo @('--no-optional-locks', 'status', '--porcelain', '--untracked-files=no'))
    $usGd = Join-Path $script:usRepo '.git'
    $usIdx = 'none'; if (Test-Path -LiteralPath (Join-Path $usGd 'index')) { $usIdx = Get-UsSha (Join-Path $usGd 'index') }
    return ($usHead + '|' + $usRef + '|' + ($usStat -join "`n") + '|' + $usIdx + '|' + (Get-UsSha (Join-Path $usGd 'config')))
}
function Get-UsRuleName {
    param([string]$Rule)
    $usR = $Rule
    $usMap = @(
        @((Get-UsKo @(0xAD6D, 0xC81C, 0x20, 0xC804, 0xD654)), 'phone_intl'), @((Get-UsKo @(0xC804, 0xD654)), 'phone'), @((Get-UsKo @(0xC774, 0xBA54, 0xC77C)), 'email'),
        @((Get-UsKo @(0xC9E7, 0xC740, 0x20, 0xACBD, 0xB85C)), 'short_path'), @((Get-UsKo @(0xD14C, 0xB10C, 0xD2B8, 0x20, 0xB3C4, 0xBA54, 0xC778)), 'tenant_domain'),
        @((Get-UsKo @(0xC774, 0x20, 0x50, 0x43, 0x20, 0xC774, 0xB984, 0xB958)), 'this_pc_name'), @((Get-UsKo @(0xB0B1, 0xB9D0)), 'word'), @((Get-UsKo @(0xB958)), 'kind'),
        @((Get-UsKo @(0xBA38, 0xB9AC)), 'head'), @((Get-UsKo @(0xB05D)), 'tail'), @((Get-UsKo @(0xC55E)), 'front'), @((Get-UsKo @(0xAF2C, 0xB9AC, 0xB9D0)), 'trailer'))
    foreach ($usM in $usMap) { $usR = $usR.Replace($usM[0], $usM[1]) }
    return $usR
}
function Write-UsScan {
    # print only file : line : rule of the scan output (the scan itself never prints values)
    param([string]$Tag, [string[]]$ScanOut)
    $usJari = (Get-UsKo @(0xC790, 0xB9AC)) + ' '; $usShown = 0
    foreach ($usSl in $ScanOut) {
        $usP = $usSl.IndexOf($usJari, [StringComparison]::Ordinal)
        $usBody = $usSl; if ($usP -ge 0) { $usBody = $usSl.Substring($usP + $usJari.Length) }
        foreach ($usSeg in ($usBody -split ' ; ')) {
            $usHm = [regex]::Match($usSeg, '^(.+):(\d+)\((.+)\)$')
            if (-not $usHm.Success) { continue }
            $usShown++; $script:usHitLeaf[$Tag + '|' + $usHm.Groups[1].Value] = 1
            if ($usShown -le 60) { Write-Us ('SCAN_HIT ' + $Tag + ' file=' + $usHm.Groups[1].Value + ' line=' + $usHm.Groups[2].Value + ' rule=' + (Get-UsRuleName $usHm.Groups[3].Value)) }
        }
    }
    Write-Us ('SCAN_HITS ' + $Tag + '=' + $usShown)
}

$usOldEnc = [Console]::OutputEncoding
[Console]::OutputEncoding = $usUtf8
$usEnvSet = [ordered]@{
    GIT_CONFIG_COUNT = '8'
    GIT_CONFIG_KEY_0 = 'core.autocrlf'; GIT_CONFIG_VALUE_0 = 'false'
    GIT_CONFIG_KEY_1 = 'core.safecrlf'; GIT_CONFIG_VALUE_1 = 'false'
    GIT_CONFIG_KEY_2 = 'core.quotepath'; GIT_CONFIG_VALUE_2 = 'false'
    GIT_CONFIG_KEY_3 = 'core.longpaths'; GIT_CONFIG_VALUE_3 = 'true'
    GIT_CONFIG_KEY_4 = 'gc.auto'; GIT_CONFIG_VALUE_4 = '0'
    GIT_CONFIG_KEY_5 = 'maintenance.auto'; GIT_CONFIG_VALUE_5 = 'false'
    GIT_CONFIG_KEY_6 = 'http.lowSpeedLimit'; GIT_CONFIG_VALUE_6 = '1000'
    GIT_CONFIG_KEY_7 = 'http.lowSpeedTime'; GIT_CONFIG_VALUE_7 = '60'
    GIT_TERMINAL_PROMPT = '0'; GCM_INTERACTIVE = 'never'
    GIT_AUTHOR_NAME = $usAuthor; GIT_AUTHOR_EMAIL = $usMail; GIT_COMMITTER_NAME = $usAuthor; GIT_COMMITTER_EMAIL = $usMail
}
$usEnvOld = @{}
foreach ($usK in $usEnvSet.Keys) { $usEnvOld[$usK] = [Environment]::GetEnvironmentVariable($usK, 'Process'); [Environment]::SetEnvironmentVariable($usK, $usEnvSet[$usK], 'Process') }
$usOldLoc = (Get-Location).ProviderPath

try {
    # ---- G : scope ----
    $usNow = [DateTime]::UtcNow
    Write-Us ('U17_begin_utc=' + $usNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $usInv))
    Write-Us ('U17_begin_kst=' + $usNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $usInv))
    $usSelf = Get-UsSha $PSCommandPath
    Write-Us ('G_self_sha256=' + $usSelf)
    if ($ExpectSelfSha) { if ($usSelf -cne $ExpectSelfSha.ToLowerInvariant()) { Stop-Us 'self_sha' }; Write-Us 'G_self_sha_match=yes' } else { Write-Us 'G_self_sha_match=not_given' }
    $usBase = [IO.Path]::GetFullPath($Base).TrimEnd('\')
    if ($MockMode) {
        $usTemp = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Temp')).TrimEnd('\') + '\'
        if (-not $usBase.StartsWith($usTemp, [StringComparison]::OrdinalIgnoreCase)) { Stop-Us 'mock_base_not_under_temp' }
        Write-Us 'G_base=mock_under_temp'
    } else {
        if ($usBase -cne 'C:\R1') { Stop-Us 'base_not_C_R1' }
        Write-Us 'G_base=C:\R1'
    }
    $usAdmin = (New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    Write-Us ('G_admin_shell=' + $usAdmin)
    if ($usAdmin) { Stop-Us 'admin_shell' }
    $usCmd = Get-Command git.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $usCmd) { Stop-Us 'git_missing' }
    $usGit = $usCmd.Source
    foreach ($usId in $usIds) { if (($usAuthor + ' ' + $usMail).IndexOf($usId, [StringComparison]::OrdinalIgnoreCase) -ge 0) { Stop-Us 'commit_identity_has_pc_or_user_name' } }

    # ---- R : repo copy + remote ----
    $usStage = 'R'
    $usRepo = Join-Path $usBase 'hitpan-erp'
    $usTree = Join-Path $usBase 'u17_wt'
    if (-not (Test-Path -LiteralPath (Join-Path $usRepo '.git') -PathType Container)) { Stop-Us 'repo_copy_missing' }
    Write-Us ('R_git=' + (@(& $usGit --version) -join ''))
    if ((@(Invoke-UsGit $usRepo @('config', '--get', 'core.autocrlf')) -join '') -cne 'false') { Stop-Us 'git_env_config_not_applied' }
    foreach ($usArg in @(@('remote', 'get-url', 'origin'), @('remote', 'get-url', '--push', 'origin'))) {
        $usUrl = @(Invoke-UsGit $usRepo $usArg) -join ''
        if ($MockMode) { if ($usUrl.Contains('://') -or $usUrl.Contains('@') -or -not (Test-Path -LiteralPath $usUrl -PathType Container)) { Stop-Us 'mock_remote_not_local' } }
        elseif (-not [regex]::IsMatch($usUrl, [regex]::Escape($ExpectRemote) + '(\.git)?/?$')) { Stop-Us 'remote_url_differs' }
    }
    Write-Us 'R_remote_url_ok=yes'
    $usBefore = Get-UsState
    $usRem = @(Invoke-UsGit $usRepo @('ls-remote', '--heads', 'origin', ('refs/heads/' + $Branch)))
    if ($usGitExit -ne 0) { Stop-Us 'remote_unreachable' }
    Write-Us ('R_remote_branch_exists=' + $usRem.Count)
    # leftovers of an interrupted run : own worktree path , own local branch
    $usTreeSlash = $usTree.Replace('\', '/')
    $usReg = $false; $usCurrent = ''
    foreach ($usWl in @(Invoke-UsGit $usRepo @('worktree', 'list', '--porcelain'))) {
        if ($usWl.StartsWith('worktree ', [StringComparison]::Ordinal)) { $usCurrent = $usWl.Substring(9) }
        if ($usCurrent -ieq $usTreeSlash -and $usWl -ceq ('branch refs/heads/' + $Branch)) { $usReg = $true }
    }
    $usDirThere = Test-Path -LiteralPath $usTree
    $usLocal = @(Invoke-UsGit $usRepo @('rev-parse', '--verify', '--quiet', ('refs/heads/' + $Branch))) -join ''
    Write-Us ('R_leftover worktree_dir=' + $usDirThere + ' registered=' + $usReg + ' local_branch=' + [bool]$usLocal)
    if ($usDirThere -and -not $usReg) { Stop-Us 'leftover_dir_not_ours' }
    if (($usReg -or ($usLocal -and $usRem.Count -eq 0)) -and -not $CleanLeftover) { Stop-Us 'leftover_from_interrupted_run' }
    if ($usReg) {
        Invoke-UsGit $usRepo @('worktree', 'remove', '--force', '--force', $usTree) | Out-Null
        if ($usGitExit -ne 0 -or (Test-Path -LiteralPath $usTree)) { Stop-Us 'leftover_worktree_remove_failed' }
        Write-Us 'R_leftover_worktree_removed=yes'
    }
    if ($usRem.Count -ne 0) { Write-Us ('R_remote_branch_sha=' + $usRem[0].Split("`t")[0]); Stop-Us 'remote_branch_exists' }
    Invoke-UsGit $usRepo @('fetch', '--quiet', '--no-tags', '--no-write-fetch-head', '--no-recurse-submodules', 'origin', 'refs/heads/main:refs/remotes/origin/main') | Out-Null
    if ($usGitExit -ne 0) { Stop-Us 'fetch_main_failed' }
    $usMain = @(Invoke-UsGit $usRepo @('rev-parse', '--verify', 'refs/remotes/origin/main')) -join ''
    if ($usMain -notmatch '^[0-9a-f]{40}$') { Stop-Us 'origin_main_unreadable' }
    Write-Us ('R_origin_main=' + $usMain)
    if ($usLocal) {
        $usAheadOld = @(Invoke-UsGit $usRepo @('rev-list', '--count', ($usMain + '..' + $usLocal))) -join ''
        $usSubOld = @(Invoke-UsGit $usRepo @('log', '-1', '--format=%s', $usLocal)) -join ''
        if (-not ($usAheadOld -ceq '0' -or ($usAheadOld -ceq '1' -and $usSubOld -ceq $usSubject))) { Stop-Us 'leftover_branch_not_ours' }
        Invoke-UsGit $usRepo @('update-ref', '-d', ('refs/heads/' + $Branch), $usLocal) | Out-Null
        if ($usGitExit -ne 0) { Stop-Us 'leftover_branch_remove_failed' }
        Write-Us 'R_leftover_branch_removed=yes'
    }

    # ---- S : sources (read only) ----
    $usStage = 'S'
    $usKv = Get-UsKo @(0xAC80, 0xC99D); $usKe = Get-UsKo @(0xC99D, 0xAC70)
    $usEvRel = 'docs/' + $usKv + '/' + $usKe
    $usReplyRel = 'DF-B-029-5/00_' + (Get-UsKo @(0xD658, 0xACBD, 0xC900, 0xBE44)) + '/u15_u16_' + (Get-UsKo @(0xC2E4, 0xCE21)) + 'PC' + (Get-UsKo @(0xD68C, 0xC2E0))
    $usMust = @(('00_' + (Get-UsKo @(0xC785, 0xB825))), ('01_' + (Get-UsKo @(0xC2E4, 0xD589, 0xC804))), ('02_' + (Get-UsKo @(0xAD00, 0xCC30))), ('04_' + (Get-UsKo @(0xB300, 0xC0C1))), ('05_' + (Get-UsKo @(0xD658, 0xACBD))), ('06_' + (Get-UsKo @(0xC2DC, 0xAC01))))
    $usEv = Join-Path $usBase 'u15\ev'
    $usT20c = Join-Path $usBase 'private\T20c'
    $usTextExt = @('.txt', '.log', '.md', '.csv', '.json', '.sha256')
    $usImgExt = @('.png', '.jpg', '.jpeg', '.bmp', '.gif', '.webp', '.tif', '.tiff')
    $usTests = @('DF-B-003-4\L3-1\1', 'DF-B-003-4\L3-3\1', 'DF-B-029-5\L4-2\1', 'DF-B-029-5\L4-1\1')
    $usMissing = @($usTests | Where-Object { -not (Test-Path -LiteralPath (Join-Path $usEv $_) -PathType Container) })
    foreach ($usX in $usMissing) { Write-Us ('S_missing=' + $usX) }
    if (-not (Test-Path -LiteralPath $usT20c -PathType Container)) { Write-Us 'S_missing=private\T20c'; $usMissing += 'T20c' }
    if ($usMissing.Count -ne 0) { Stop-Us 'source_folder_missing' }
    $usAll = New-Object 'System.Collections.Generic.List[object]'
    foreach ($usX in $usTests) {
        $usDir = Join-Path $usEv $usX
        $usGot = @(Get-ChildItem -LiteralPath $usDir -Recurse -Force -File -ErrorAction Stop | Sort-Object FullName)
        if (@(Get-ChildItem -LiteralPath $usDir -Recurse -Force -ErrorAction Stop | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count -ne 0) { Stop-Us 'source_has_link' }
        foreach ($usMf in $usMust) { if (-not (Test-Path -LiteralPath (Join-Path $usDir ($usMf + '.txt')) -PathType Leaf)) { Write-Us ('S_missing=' + $usX + '\' + $usMf + '.txt'); Stop-Us 'evidence_file_missing' } }
        foreach ($usF in $usGot) {
            $usSub = $usF.FullName.Substring($usEv.Length + 1).Replace('\', '/')
            $usAll.Add(@{ Src = $usF.FullName; Rel = $usSub; Show = 'u15/ev/' + $usSub; Kind = 'ev'; Set = $usX.Replace('\', '/') })
        }
        Write-Us ('S_ev ' + $usX + ' files=' + $usGot.Count)
    }
    $usOther = @(Get-ChildItem -LiteralPath $usEv -Force -Directory | Where-Object { @('DF-B-003-4', 'DF-B-029-5', '_photo_not_for_carry') -cnotcontains $_.Name } | ForEach-Object { $_.Name })
    Write-Us ('S_ev_other_dirs=' + $usOther.Count + ' ' + ($usOther -join ','))
    $usPhotoDir = Join-Path $usEv '_photo_not_for_carry'
    if (Test-Path -LiteralPath $usPhotoDir) { foreach ($usF in @(Get-ChildItem -LiteralPath $usPhotoDir -Recurse -Force -File | Sort-Object FullName)) { $usPh = Get-UsBytes $usF.FullName; $usNot += @{ Sha = (Get-UsBytesSha $usPh); Len = $usPh.Length; Why = 'photo_folder'; Show = 'u15/ev/' + $usF.FullName.Substring($usEv.Length + 1).Replace('\', '/') } } }

    # replies : T20c\*_out.txt (top level) , written since -ReplySince , holding a begin line of the u15 / u16 chunks dated 2026-12-23
    $usSince = [DateTime]::ParseExact($ReplySince, "yyyy-MM-dd'T'HH:mm:ss'Z'", $usInv, [Globalization.DateTimeStyles]::AssumeUniversal -bor [Globalization.DateTimeStyles]::AdjustToUniversal)
    $usMarks = [ordered]@{ AP = 'U15AP_begin_utc'; A2 = 'U15A2_begin_utc'; B = 'U15B_begin_utc'; C = 'U15C_begin_utc'; D = 'U15D_begin_utc'; U16 = 'U16_begin'; BR = 'U15BR_begin_utc' }
    $usWant = [ordered]@{ AP = 1; A2 = 1; B = 3; C = 1; D = 1; U16 = 1 }
    $usCount = @{}; foreach ($usK in $usMarks.Keys) { $usCount[$usK] = 0 }
    $usOuts = @(Get-ChildItem -LiteralPath $usT20c -Force -File -ErrorAction Stop | Where-Object { $_.Name.EndsWith('_out.txt', [StringComparison]::OrdinalIgnoreCase) } | Sort-Object LastWriteTimeUtc, Name)
    $usNew = @($usOuts | Where-Object { $_.LastWriteTimeUtc -ge $usSince })
    $usPick = @($ReplySha.ToLowerInvariant().Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $usHold = @($HoldSha.ToLowerInvariant().Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    foreach ($usX in ($usPick + $usHold)) { if ($usX -cnotmatch '^[0-9a-f]{12,64}$') { Stop-Us 'sha_option_format' } }
    Write-Us ('S_reply_out_files=' + $usOuts.Count + ' since_' + $ReplySince + '=' + $usNew.Count)
    $usSeen = @{}; $usReplies = @(); $usRows = 0
    foreach ($usF in $usNew) {
        $usRb = Get-UsBytes $usF.FullName
        $usSha = Get-UsBytesSha $usRb
        $usTx = (Get-UsText $usRb).Text
        $usHas = @($usMarks.Keys | Where-Object { [regex]::IsMatch($usTx, '(?m)^' + $usMarks[$_] + '=2026-12-23T') })
        $usCls = 'none'; if ($usHas.Count -gt 0) { $usCls = $usHas[0] }
        $usDup = $usSeen.ContainsKey($usSha); $usSeen[$usSha] = 1
        $usTake = ($usCls -cne 'none') -and -not $usDup
        if ($usPick.Count -gt 0) { $usTake = (-not $usDup) -and (@($usPick | Where-Object { $usSha.StartsWith($_, [StringComparison]::Ordinal) }).Count -gt 0) }
        $usRows++
        if ($usRows -le 80) { Write-Us ('S_reply sha12=' + $usSha.Substring(0, 12) + ' bytes=' + $usRb.Length + ' lwt_utc=' + $usF.LastWriteTimeUtc.ToString("MM-dd'T'HH:mm:ss", $usInv) + ' marks=' + $(if ($usHas.Count) { $usHas -join '+' } else { 'none' }) + ' dup=' + $usDup + ' take=' + $usTake + ' name=' + $usF.Name) }
        if ($usTake) {
            $usCount[$(if ($usCls -ceq 'none') { 'BR' } else { $usCls })]++
            $usReplies += $usSha
            $usAll.Add(@{ Src = $usF.FullName; Rel = $usReplyRel + '/' + $usF.Name; Show = 'private/T20c/' + $usF.Name; Kind = 'reply'; Set = $usReplyRel; PickSha = $usSha })
        }
    }
    Write-Us ('S_reply_taken=' + $usReplies.Count + ' ' + (@($usMarks.Keys | ForEach-Object { $_ + '=' + $usCount[$_] }) -join ' '))
    if ($usPick.Count -gt 0) { if ($usReplies.Count -ne $usPick.Count) { Stop-Us 'reply_sha_option_not_matched' } }
    else { foreach ($usK in $usWant.Keys) { if ($usCount[$usK] -ne $usWant[$usK]) { Stop-Us ('reply_count_' + $usK + '_' + $usCount[$usK] + '_expected_' + $usWant[$usK]) } } }

    # text only , 10 MB limit (DC-657) , hold list
    $usHeld = 0; $usZero = 0; $usNameHits = 0; $usHoldUsed = @{}  # one hold prefix may match several files (same bytes in several test folders)
    foreach ($usIt in $usAll) {
        $usBuf2 = Get-UsBytes $usIt.Src
        $usIt.Sha = Get-UsBytesSha $usBuf2; $usIt.Len = $usBuf2.Length
        if ($usIt.PickSha -and $usIt.PickSha -cne $usIt.Sha) { Write-Us ('S_source_changed file=' + $usIt.Show); Stop-Us 'source_changed_while_reading' }
        $usInfo = Get-UsText $usBuf2; $usIt.Enc = $usInfo.Enc
        $usExt = [IO.Path]::GetExtension($usIt.Src).ToLowerInvariant()
        $usWhy = ''
        if ($usImgExt -ccontains $usExt) { $usWhy = 'photo' }
        elseif ($usTextExt -cnotcontains $usExt) { $usWhy = 'not_text_extension' }
        elseif ($usInfo.Enc -ceq 'binary') { $usWhy = 'binary_content' }
        elseif ($usBuf2.Length -gt 10MB) { $usWhy = 'over_10MB' }
        foreach ($usX in $usHold) { if ($usIt.Sha.StartsWith($usX, [StringComparison]::Ordinal)) { $usHoldUsed[$usX] = 1; $usWhy = 'held_by_PM_decision' } }
        if ($usWhy -ceq 'held_by_PM_decision') { $usHeld++ }
        if (@(Get-UsNameLines $usIt.Rel).Count -gt 0) { Write-Us ('NAME_HIT in_path file=' + $usIt.Show); $usNameHits++ }
        if ($usWhy) { $usNot += @{ Sha = $usIt.Sha; Len = $usIt.Len; Why = $usWhy; Show = $usIt.Show }; Write-Us ('S_not_carried reason=' + $usWhy + ' bytes=' + $usIt.Len + ' file=' + $usIt.Show); continue }
        foreach ($usX in @(Get-UsNameLines $usInfo.Text)) { Write-Us ('NAME_HIT file=' + $usIt.Show + ' line=' + $usX + ' rule=this_pc_or_user_name enc=' + $usInfo.Enc); $usNameHits++ }
        $usLat = $usLatin.GetString($usBuf2)
        $usIt.Crlf = ($usLat.Length - $usLat.Replace("`r`n", '').Length) / 2
        $usIt.Lf = ($usLat.Length - $usLat.Replace("`n", '').Length) - $usIt.Crlf
        if ($usIt.Len -eq 0) { $usZero++ }
        $usItems += $usIt
    }
    if (@($usHold | Sort-Object -Unique).Count -ne $usHoldUsed.Count) { Stop-Us 'hold_sha_option_not_matched' }
    Write-Us ('S_carry=' + $usItems.Count + ' not_carried=' + $usNot.Count + ' held=' + $usHeld + ' zero_byte=' + $usZero + ' encodings=' + (@($usItems | ForEach-Object { $_.Enc } | Sort-Object -Unique) -join ','))

    # ---- W : own worktree on origin/main ----
    $usStage = 'W'
    $usMadeTree = $true; $usMadeBranch = $true
    Invoke-UsGit $usRepo @('worktree', 'add', '--quiet', '--no-track', '-b', $Branch, $usTree, $usMain) | Out-Null
    if ($usGitExit -ne 0) { Stop-Us 'worktree_add_failed' }
    Write-Us 'W_worktree=ready'
    $usScan = Join-Path $usTree 'scripts\readonly\20261203_r1_evidence_push_scan.ps1'
    if ((@(Invoke-UsGit $usTree @('rev-parse', 'HEAD:scripts/readonly/20261203_r1_evidence_push_scan.ps1')) -join '') -cne $ExpectScanBlob) { Stop-Us 'scan_script_blob_differs' }
    if ((Get-UsSha $usScan) -cne (@(Get-UsBlobShas $usTree @($ExpectScanBlob)) -join '')) { Stop-Us 'scan_script_file_differs' }
    Write-Us 'W_scan_script_blob_ok=yes'

    # ---- C : copy , byte check , MANIFEST ----
    $usStage = 'C'
    $usDest = Join-Path $usTree $usEvRel.Replace('/', '\')
    foreach ($usX in @($usItems | ForEach-Object { $_.Set }) + $usReplyRel | Sort-Object -Unique) { if (Test-Path -LiteralPath (Join-Path $usDest $usX.Replace('/', '\'))) { Write-Us ('C_target_exists=' + $usX); Stop-Us 'target_already_in_main' } }
    $usMan = New-Object 'System.Collections.Generic.List[string]'
    $usMan.Add('# u17 MANIFEST , carried files = byte copy of the source (sha256 of source = sha256 of committed blob , checked by u17_carry.ps1)')
    $usMan.Add('# base_main=' + $usMain + ' u17_carry_sha256=' + $usSelf + ' made_utc=' + $usNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $usInv))
    $usMan.Add('# columns = sha256 | bytes | crlf | lf | encoding | path under evidence folder | source under C:\R1')
    $usMan.Add('[carried] n=' + $usItems.Count)
    foreach ($usIt in $usItems) {
        $usTo = Join-Path $usDest $usIt.Rel.Replace('/', '\')
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $usTo) -ErrorAction Stop | Out-Null
        [IO.File]::WriteAllBytes($usTo, (Get-UsBytes $usIt.Src))
        if ((Get-UsSha $usTo) -cne $usIt.Sha) { $usMismatch++; Write-Us ('C_copy_differs file=' + $usIt.Show) }
        $usMan.Add(($usIt.Sha, $usIt.Len, $usIt.Crlf, $usIt.Lf, $usIt.Enc, $usIt.Rel, $usIt.Show) -join ' | ')
    }
    if ($usMismatch -ne 0) { Stop-Us 'copy_bytes_differ' }
    $usMan.Add('[not_carried] n=' + $usNot.Count + ' (name , size , sha256 only)')
    foreach ($usX in $usNot) { $usMan.Add(($usX.Sha, $usX.Len, $usX.Why, $usX.Show) -join ' | ') }
    $usManRel = $usReplyRel + '/MANIFEST_u17.txt'
    if (@($usItems | Where-Object { $_.Rel -ieq $usManRel }).Count -ne 0) { Stop-Us 'manifest_name_taken' }
    $usManPath = Join-Path $usDest $usManRel.Replace('/', '\')
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $usManPath) -ErrorAction Stop | Out-Null
    [IO.File]::WriteAllText($usManPath, (($usMan.ToArray() -join "`n") + "`n"), $usUtf8)
    $usSends = @($usItems | ForEach-Object { @{ Rel = $_.Rel; Sha = $_.Sha } }) + @{ Rel = $usManRel; Sha = (Get-UsSha $usManPath) }
    Write-Us ('C_files=' + $usSends.Count + ' (carried ' + $usItems.Count + ' + MANIFEST 1) copy_mismatch=0 manifest_sha256=' + (Get-UsSha $usManPath))

    # ---- K1 : 3-axis scan of every target folder BEFORE commit (pass = exit 6 , folder mode) ----
    $usStage = 'K1'
    Set-Location -LiteralPath $usTree
    $usScanBad = 0
    foreach ($usX in @(@($usItems | ForEach-Object { $_.Set }) + $usReplyRel | Sort-Object -Unique)) {
        $usSo = @(& $usScan -Dir (Join-Path $usDest $usX.Replace('/', '\')) -FolderOnly)
        $usSx = $LASTEXITCODE
        Write-Us ('K1_scan exit=' + $usSx + ' folder=' + $usX)
        if ($usSx -ne 6) { $usScanBad++; Write-UsScan $usX $usSo }
    }
    foreach ($usIt in $usItems) { if ($usHitLeaf.ContainsKey($usIt.Set + '|' + (Split-Path -Leaf $usIt.Src))) { Write-Us ('SCAN_HIT_FILE sha12=' + $usIt.Sha.Substring(0, 12) + ' bytes=' + $usIt.Len + ' file=' + $usIt.Show) } }
    Write-Us ('K1_folders_bad=' + $usScanBad + ' name_hits=' + $usNameHits)
    if ($usScanBad -ne 0 -or $usNameHits -ne 0) { Stop-Us 'scan_hit_before_commit' }

    # ---- M : stage + commit ----
    $usStage = 'M'
    $usSpec = Join-Path (@(Invoke-UsGit $usTree @('rev-parse', '--absolute-git-dir')) -join '') 'u17_paths.txt'
    [IO.File]::WriteAllText($usSpec, ((@($usSends | ForEach-Object { $usEvRel + '/' + $_.Rel }) -join "`0") + "`0"), $usUtf8)
    [Environment]::SetEnvironmentVariable('GIT_LITERAL_PATHSPECS', '1', 'Process')
    Invoke-UsGit $usTree @('add', '-f', ('--pathspec-from-file=' + $usSpec), '--pathspec-file-nul') | Out-Null
    $usAddExit = $usGitExit
    [Environment]::SetEnvironmentVariable('GIT_LITERAL_PATHSPECS', $null, 'Process')
    if ($usAddExit -ne 0) { Stop-Us 'git_add_failed' }
    $usStaged = @(Invoke-UsGit $usTree @('diff', '--cached', '--no-renames', '--name-status'))
    $usBadStage = @($usStaged | Where-Object { -not $_.StartsWith("A`t", [StringComparison]::Ordinal) }).Count
    Write-Us ('M_staged=' + $usStaged.Count + ' not_added_kind=' + $usBadStage)
    if ($usStaged.Count -ne $usSends.Count -or $usBadStage -ne 0) { Stop-Us 'stage_differs' }
    Invoke-UsGit $usTree @('commit', '--quiet', '-m', $usSubject) | Out-Null
    if ($usGitExit -ne 0) { Stop-Us 'commit_failed' }
    $usCommit = @(Invoke-UsGit $usTree @('rev-parse', 'HEAD')) -join ''
    $usHeadIds = @(Invoke-UsGit $usTree @('log', '-1', '--format=%an|%ae|%cn|%ce|%P')) -join ''
    if ($usHeadIds -cne (($usAuthor, $usMail, $usAuthor, $usMail, $usMain) -join '|')) { Stop-Us 'commit_identity_or_parent_differs' }
    Write-Us ('M_commit=' + $usCommit + ' parent=origin/main identity_ok=yes')

    # ---- V : sha256 of source = sha256 of committed blob bytes ----
    $usStage = 'V'
    $usTreeMap = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    foreach ($usRl in @(Invoke-UsGit $usTree @('diff-tree', '-r', '--no-renames', '--raw', '--no-commit-id', '--no-abbrev', 'HEAD'))) {
        $usTab = $usRl.IndexOf("`t"); $usPart = $usRl.Substring(0, $usTab).Split(' ')
        $usTreeMap[$usRl.Substring($usTab + 1)] = $usPart[3]
    }
    if ($usTreeMap.Count -ne $usSends.Count) { Stop-Us 'commit_file_count_differs' }
    foreach ($usX in $usSends) { if (-not $usTreeMap.ContainsKey($usEvRel + '/' + $usX.Rel)) { Write-Us ('V_absent file=' + $usX.Rel); Stop-Us 'commit_path_absent' } }
    $usBlobs = @(Get-UsBlobShas $usTree @($usSends | ForEach-Object { $usTreeMap[$usEvRel + '/' + $_.Rel] }))
    if ($usBlobs.Count -ne $usSends.Count) { Stop-Us 'blob_count_differs' }
    for ($usI = 0; $usI -lt $usSends.Count; $usI++) { if ($usBlobs[$usI] -cne $usSends[$usI].Sha) { $usMismatch++; Write-Us ('V_blob_differs file=' + $usSends[$usI].Rel) } }
    Write-Us ('V_blob_checked=' + $usSends.Count + ' mismatch=' + $usMismatch)
    if ($usMismatch -ne 0) { Stop-Us 'blob_bytes_differ' }

    # ---- K2 : 3-axis scan of the commit right BEFORE push (pass = exit 0) ----
    $usStage = 'K2'
    $usSo = @(& $usScan -Dir $usDest -Branch $Branch -ExpectFiles @($usSends | ForEach-Object { $_.Rel.Replace('/', '\') }))
    $usSx = $LASTEXITCODE
    Write-Us ('K2_scan exit=' + $usSx)
    if ($usSx -ne 0) { Write-UsScan 'commit' $usSo; Stop-Us ('scan_before_push_exit_' + $usSx) }

    # ---- P : push (plain , never forced) ----
    $usStage = 'P'
    Write-UsChanged 'P'
    if ($usChanged -ne 0) { Stop-Us 'source_changed_before_push' }
    $usRem2 = @(Invoke-UsGit $usRepo @('ls-remote', '--heads', 'origin', ('refs/heads/' + $Branch)))
    if ($usGitExit -ne 0) { Stop-Us 'remote_unreachable_before_push' }
    if ($usRem2.Count -ne 0) { Stop-Us 'remote_branch_exists_before_push' }
    $usPushOut = @(& $usGit -C $usTree push --porcelain origin ('refs/heads/' + $Branch + ':refs/heads/' + $Branch) 2>&1 | ForEach-Object { [string]$_ })
    $usPushExit = $LASTEXITCODE
    $usWords = @('rejected', 'denied', 'declined', '403', '401', 'could not read', 'unable to access', 'timed out', 'Authentication failed' | Where-Object { ($usPushOut -join "`n").Contains($_) })
    Write-Us ('P_push_exit=' + $usPushExit + ' words=' + $(if ($usWords.Count) { $usWords -join ',' } else { 'none' }))
    $usRem3 = @(Invoke-UsGit $usRepo @('ls-remote', '--heads', 'origin', ('refs/heads/' + $Branch)))
    $usLsExit = $usGitExit
    if ($usLsExit -eq 0 -and $usRem3.Count -eq 1) {
        $usPushed = $true
        if ($usRem3[0].Split("`t")[0] -ceq $usCommit) { $usRemoteMatch = 'yes' }
    } elseif ($usLsExit -ne 0 -and $usPushExit -eq 0) { $usPushed = $true }
    if ($usLsExit -ne 0) { Stop-Us ('remote_check_after_push_failed_push_exit_' + $usPushExit) }
    if ($usRem3.Count -ne 1) { Stop-Us 'push_failed' }
    if ($usRemoteMatch -cne 'yes') { Stop-Us 'remote_sha_differs' }
    $usFiles = $usSends.Count
    $usCode = 'OK'
} catch {
    $usMsg = [string]$_.Exception.Message
    Write-UsReadError $_.Exception
    if ($usMsg.StartsWith('HALT:', [StringComparison]::Ordinal)) { $usReason = $usMsg.Substring(5) }
    else { $usReason = 'exception_' + $_.Exception.GetType().Name + '_line_' + $_.InvocationInfo.ScriptLineNumber }
    Write-Us ('HALT stage=' + $usStage + ' reason=' + $usReason)
}

# ---- Z : cleanup (only what this run made) + unchanged checks ----
$usTail = @()
try {
    Set-Location -LiteralPath $usOldLoc
    if ($usMadeTree) {
        for ($usI = 1; $usI -le 3; $usI++) {
            Invoke-UsGit $usRepo @('worktree', 'remove', '--force', $usTree) | Out-Null
            if (-not (Test-Path -LiteralPath $usTree)) { break }
            Start-Sleep -Seconds 2
        }
        Write-Us ('Z_worktree_left=' + (Test-Path -LiteralPath $usTree))
        if (Test-Path -LiteralPath $usTree) { $usTail += 'worktree_left' }
    }
    if ($usMadeBranch) {
        $usTip = @(Invoke-UsGit $usRepo @('rev-parse', '--verify', '--quiet', ('refs/heads/' + $Branch))) -join ''
        if ($usTip -and -not $usPushed -and -not (Test-Path -LiteralPath $usTree)) { Invoke-UsGit $usRepo @('update-ref', '-d', ('refs/heads/' + $Branch), $usTip) | Out-Null }
        $usTip = @(Invoke-UsGit $usRepo @('rev-parse', '--verify', '--quiet', ('refs/heads/' + $Branch))) -join ''
        Write-Us ('Z_local_branch_left=' + [bool]$usTip + ' pushed=' + $usPushed)
    }
    if ($usBefore) {
        $usSame = ((Get-UsState) -ceq $usBefore)
        Write-Us ('Z_repo_copy_state_same=' + $usSame)
        if (-not $usSame) { $usTail += 'repo_copy_state_changed' }
    }
    Write-UsChanged 'Z'
    if ($usChanged -ne 0) { $usTail += 'source_changed_during_run' }
} catch { Write-UsReadError $_.Exception; Write-Us ('Z_error=' + $_.Exception.GetType().Name + '_line_' + $_.InvocationInfo.ScriptLineNumber); $usTail += 'cleanup_error' }
foreach ($usK in $usEnvOld.Keys) { [Environment]::SetEnvironmentVariable($usK, $usEnvOld[$usK], 'Process') }
if (-not $usPushed) { $usCommit = 'none' }
if ($usTail.Count -gt 0) { $usCode = 'HALT'; $usReason = (@(@($usReason) + $usTail | Where-Object { $_ -cne 'none' }) -join '+') }
Write-Us ('U17_end_utc=' + [DateTime]::UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $usInv))
Write-Us ('DONE code=' + $usCode + ' files=' + $usFiles + ' commit=' + $usCommit + ' remote_sha_match=' + $usRemoteMatch + ' mismatch=' + $usMismatch + ' reason=' + $usReason)
[Console]::OutputEncoding = $usOldEnc
