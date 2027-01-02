<#
  출하 DDL 게이트 — 게이트 블록 떼어내기 (공유 함수 · 2026-11-30 신설 · 12월 6일 묶음 갈래 ①)

  왜 있나 (지시서 `docs/운영기록/20261130작_12월6일묶음_작업지시서.md` §3 ① · 설계문서 §5):
    떼어내기 글이 `ddl-gate-battery.ps1` 안에만 있어서, 게이트를 **실출하 경로에서 부르려면 같은 글을 또 써야** 했다.
    글이 두 벌이 되면 한쪽만 고쳐지는 날이 온다(이 묶음이 고치려는 병 그 자체). ⇒ 떼어내기를 **한 자리**에 둔다.

  무엇을 하나:
    `build-installer-universal.ps1` 의 게이트 1 ~ 4 블록을 **글자 그대로 떼어** 돌려준다(게이트 글을 베끼지 않는다).
    닻 두 개 · 표지 · 80줄 · 중복 닻 — 온전성 가드는 `ddl-gate-battery.ps1` 에 있던 글을 **그대로 옮겼다**(옮김만 · 판정 글자 손 0).
    표지에 `Write-GateVerdict` 를 **더했다**(더하기만) — 합격 문구 함수가 블록 밖으로 나가면 여기서 선다(W-X-28).

  반환: @{ Block = <떼어낸 글>; FromLine = <시작 닻 행>; ToLine = <끝 닻 행> }
    🔴 블록은 `FromLine` ~ `ToLine - 1` 이다(끝 닻 줄은 안 들어온다 — 그 줄이 파일을 쓰는 `Copy-Item` 이다).

  쓰는 법:
    . (Join-Path $PSScriptRoot 'Get-ShipDdlGateBlock.ps1')
    $info = Get-ShipDdlGateBlock
    $sql  = Get-Content <출하 DDL> -Raw -Encoding UTF8
    $out  = (Invoke-Expression $info.Block 6>&1 | Out-String)
#>
function Get-ShipDdlGateBlock {
    param([string]$GateFile = '')

    if ($GateFile -eq '') {
        $repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
        $GateFile = Join-Path $repoRoot 'installer\build-installer-universal.ps1'
    }
    if (-not (Test-Path $GateFile)) { throw "빌드 스크립트 없음: $GateFile" }

    # ── 게이트 블록 떼어내기 (실제 글 그대로) ──
    $srcLines = Get-Content $GateFile -Encoding UTF8
    $fromLine = ($srcLines | Select-String -SimpleMatch '$backdoorHits = ([regex]' | Select-Object -First 1).LineNumber
    $toLine   = ($srcLines | Select-String -SimpleMatch 'Copy-Item $dbDumpSrc'     | Select-Object -First 1).LineNumber
    if (-not $fromLine -or -not $toLine) { throw '게이트 블록 닻을 못 찾았다(스크립트가 바뀌었나).' }
    $gateBlock = ($srcLines[($fromLine - 1)..($toLine - 2)]) -join "`n"
    # 🔴 닻 점검 ([3-V] 5차 5-C) — 닻을 **못 찾으면** 크게 터져 좋지만, **잘못 찾으면 조용히** 짧은 블록을 돌려 거짓 초록이 된다
    #   (⬛ 주석이 닻 위에 생기면 `SimpleMatch` 첫 줄이 옮겨갈 수 있다). 그래서 떼어낸 블록이 게이트 4단을 **다 품었는지** 확인한다.
    #   표지는 **블록 안 코드**에 있는 글자여야 한다(머리 주석 「── 게이트 1: …」 은 닻보다 위라 블록에 안 들어온다 — 첫 판에서 이 점으로 걸렸다).
    # 🔴 고침 9(CTO 판정 L5) — 표지에 **마지막 두 throw**(대조 셈 · LOAD DATA·XML)까지 넣는다(종전 7개는 그 둘을 안 품어, 블록이 중간에서 잘려도 조용히 지났다).
    # 🔴 고침 12 — 표지 3개를 **더한다**(더하기만 · 지우기 0): 게이트2 가 쓰는 문장 목록 · 미종료 블록 주석 깃발 · 게이트4 사유 글의 「허용 밖」.
    # 🔴 2026-11-30 갈래 ①(W-X-28) — 표지를 **더한다**(더하기만). 합격 문구 함수가 블록 밖으로 나가면 여기서 선다.
    # 🔴 고침 ①-1 (같은 날 · 변이 ⑯ 실측으로 잡았다) — 표지를 `Write-GateVerdict` **맨 낱말로 두면 주석이 표지를 채운다.**
    #   실측: 함수 정의와 호출을 블록 밖으로 옮겼는데도 가드가 서지 않았다 — 블록 안 **⬛·🔴 주석 한 줄**에 그 낱말이 있었기 때문이다
    #   (트리거 셈이 주석 글자에 속았던 `universal.ps1` 고침 6 과 **같은 집안**: 이 저장소의 「주석 보존」 관습이 곧 우회로가 된다).
    #   ⇒ 표지를 **정의 줄 꼴**(`function Write-GateVerdict`)로 좁힌다. 주석은 이 꼴로 안 적으므로 못 채운다.
    #   호출 줄을 표지로 넣지 **않는** 까닭: 호출만 사라진 꼴은 가드가 아니라 **포획한 합격 문구가 비는 것**으로 잡아야 한다
    #   (설계 변이 ⑭ = 「정의만으로는 안 된다」를 동작으로 못박는 칸 · 가드로 당기면 그 칸이 재는 것이 바뀐다).
    $need = @('게이트1 실패', '게이트2 실패', '게이트3 실패', '게이트4 실패', 'Get-SqlStatementList', 'allowInsertTables', 'minTables',
              '대조 셈 어긋남', 'LOAD DATA · LOAD XML', 'sqlUnterminated', 'NO_BACKSLASH_ESCAPES',
              'sqlUnterminatedComment', '미종료 블록 주석', '허용 밖 표', 'function Write-GateVerdict')
    $miss = @($need | Where-Object { $gateBlock -notmatch [regex]::Escape($_) })
    if ($miss.Count -gt 0) { throw ("떼어낸 게이트 블록이 온전하지 않다(빠진 표지: {0}) — 닻이 옮겨갔는지 확인하라." -f ($miss -join ' · ')) }
    if (($gateBlock -split "`n").Count -lt 80) { throw ("떼어낸 게이트 블록이 너무 짧다({0} 줄) — 닻이 옮겨갔을 가능성이 크다." -f ($gateBlock -split "`n").Count) }
    # 🔴 고침 9(CTO L5) — 닻이 **여러 번** 나오면 `SimpleMatch` 첫 줄이 어느 것인지 사람이 모른다 ⇒ 중복이면 세운다.
    $fromCnt = @($srcLines | Select-String -SimpleMatch '$backdoorHits = ([regex]').Count
    $toCnt   = @($srcLines | Select-String -SimpleMatch 'Copy-Item $dbDumpSrc').Count
    if ($fromCnt -ne 1 -or $toCnt -ne 1) { throw ("닻이 하나가 아니다(시작 {0}곳 · 끝 {1}곳) — 어느 블록을 떼었는지 믿을 수 없다." -f $fromCnt, $toCnt) }

    return @{ Block = $gateBlock; FromLine = $fromLine; ToLine = $toLine }
}
