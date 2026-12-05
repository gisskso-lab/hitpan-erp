# =====================================================================
#  R1 T-01 회차 1 「로컬 DB 읽기 시험 도구」(P13) — 읽기 전용 (2026-12-05)
#  명세(정본) = docs/운영기록/20261204작3_R1_T-01회차1_실측지시문_별첨.md §9 (§9-1 · §9-2 ① ~ ⑧ · §9-3)
#  승인 근거 = 작3 본문 §7 ⓗ ① 조건부(CTO 전결 · P13 ☑ 일 때만 효력) · 덧 조건 = 자격 값은 cmdlet 매개변수 금지
#  질의할 표 · 칸 = docs/개발문서/06_통합_인수시험/시험성적서_R1.md §4 T-01 관찰 지점 + 「T-01 걸음 11 업무 표 목록」(:235) 글 그대로
#  개발명세서 = docs/개발/20261205_P13_로컬DB시험도구_개발명세서.md
#
#  [사용법] 관리자 승격 한 프로세스로만(작3 §2 꼴):
#     powershell -NoProfile -ExecutionPolicy Bypass -File <이 파일> -OutDir <증거 폴더> -Point L1|L2|L3|L4
#  인자는 -OutDir · -Point 둘뿐이다(자격 · SQL · 경로 밖 글자를 받지 않는다 · 그 밖 인자가 오면 15).
#
#  🔴 지키는 것(§9-2)
#   ① db.conf 는 한 글자씩 읽어 키 이름이 DB_HOST · DB_PORT · DB_NAME · DB_USER · DB_PASSWORD 인 줄의 값만 담는다.
#      그 밖 줄(JWT_SECRET · ERP_ENCRYPTION_KEY · 터널 등)의 값 글자는 어떤 변수에도 담지 않고 건너뛴다(파일 전체를 한 변수에 담지 않음).
#   ② 자격 값은 .NET 객체(Hashtable · StringBuilder · byte[] · 아래 P13Wire 클래스 메서드 인자)로만 지나간다.
#      cmdlet · 함수 매개변수로 넘기지 않는다(모듈 로깅 4103 이 cmdlet 매개변수 값을 남김 · CTO ⓗ 덧 조건).
#      mysql.exe · 임시 파일 · 환경 변수 · 화면 · 출력 파일 · 예외 글에 자격이 지나가지 않는다.
#      접속은 이 프로세스 안 .NET TcpClient 로 MariaDB 통신 규약(mysql_native_password)을 직접 말한다 —
#      설치본 MySqlConnector.dll 은 net8.0 판이라 Windows PowerShell 5.1(.NET Framework)에서 안 뜬다(개발명세서 §3).
#      서버 오류 글(사용자 이름이 들어감)은 글자로 풀지 않고 오류 번호만 읽는다.
#   ③ 질의 = 이 파일 안 고정 SELECT · DESCRIBE 만 · START TRANSACTION READ ONLY ~ ROLLBACK · 쓰기 문 0.
#   ④ 출력 = 줄 수(COUNT) · IS NOT NULL 줄 수 · 참/거짓뿐 · 원값 0 · 출력 파일 = -OutDir 안 「로컬DB_{Point}.txt」 한 장(있으면 덮지 않음).
#   ⑥ 끝 코드 · 고정 한 줄: 0 정상 / 11 접속 실패 · 인증 / 12 접속 실패 · 연결 / 13 설정 읽기 실패 / 14 칸 없음 / 15 알 수 없는 실패
#  PowerShell 5.1 호환 · 한글이 들어 있으므로 UTF-8 BOM 으로 저장한다.
# =====================================================================
[CmdletBinding(PositionalBinding = $false)]
param(
    [string]$OutDir,
    [string]$Point,
    [Parameter(ValueFromRemainingArguments = $true)][object[]]$Rest
)

$ErrorActionPreference = 'Stop'
# 받은 인자 이름(공통 인자 -Debug · -Verbose 등이 오면 15 — 인자 = -OutDir · -Point 둘뿐)
$BoundKeys = @($PSBoundParameters.Keys)

# 자격 파일 자리 — 설치기 {app}\db.conf (첫 설치 = DefaultDirName {autopf}\HitPan · HitPan-Universal.iss:83 · :1615 · 키 :2456-2460)
# 대조군 스크립트는 이 한 줄만 바꾼 사본을 돌린다(바꾼 줄 수 = 1 을 대조군이 센다).
$ConfPath = 'C:\Program Files\HitPan\db.conf'

# ---------------------------------------------------------------------
#  MariaDB 통신 규약 — 이 프로세스 안 .NET 객체만 쓴다(cmdlet 0).
#  클래스 메서드 호출은 명령(command)이 아니라서 모듈 로깅(4103)의 매개변수 기록에 오르지 않는다.
# ---------------------------------------------------------------------
class P13Wire {
    [System.Net.Sockets.TcpClient]$Tcp
    [System.IO.Stream]$S
    [int]$Seq = 0
    [int]$ErrNo = 0
    [int]$ConnTries = 0
    # 고침 1(아르고스 7426951970) — 마지막 Query 의 열 수 꾸러미 값 · 필드 수보다 남는 바이트가 있던 행 수(COUNT 형식 검사용)
    [int]$LastCols = 0
    [int]$LastExtra = 0

    [bool] Open([string]$hostName, [int]$port, [int]$timeoutMs) {
        $addrs = [System.Net.Dns]::GetHostAddresses($hostName)
        $fams = @([System.Net.Sockets.AddressFamily]::InterNetwork, [System.Net.Sockets.AddressFamily]::InterNetworkV6)
        foreach ($fam in $fams) {
            foreach ($a in $addrs) {
                if ($a.AddressFamily -ne $fam) { continue }
                $this.ConnTries++
                $t = [System.Net.Sockets.TcpClient]::new($fam)
                $ok = $false
                try {
                    $ok = $t.ConnectAsync($a, $port).Wait($timeoutMs)
                } catch {
                    # 연결 거부 · 닿지 않음 = 다음 주소로(예외 글은 쓰지 않는다 · 오류 번호 길은 Login 이 낸다)
                    $ok = $false
                }
                if ($ok -and $t.Connected) {
                    $this.Tcp = $t
                    $this.S = $t.GetStream()
                    $this.S.ReadTimeout = 30000
                    $this.S.WriteTimeout = 30000
                    return $true
                }
                $t.Close()
            }
        }
        return $false
    }

    [byte[]] ReadExact([int]$n) {
        $b = [byte[]]::new($n)
        $o = 0
        while ($o -lt $n) {
            $r = $this.S.Read($b, $o, $n - $o)
            if ($r -le 0) { throw [System.IO.EndOfStreamException]::new('p13: connection closed') }
            $o += $r
        }
        return $b
    }

    [byte[]] ReadPacket() {
        $h = $this.ReadExact(4)
        $len = [int]$h[0] -bor ([int]$h[1] -shl 8) -bor ([int]$h[2] -shl 16)
        # 고침 1 — 받은 순서 번호가 기대 번호와 다르면 규약 오류로 끊는다(→ 15 · 글은 고정 · 값 안 넣음)
        if ([int]$h[3] -ne $this.Seq) { throw [System.IO.InvalidDataException]::new('p13: protocol') }
        $this.Seq = ([int]$h[3] + 1) -band 0xFF
        if ($len -eq 0) { return [byte[]]::new(0) }
        return $this.ReadExact($len)
    }

    [void] WritePacket([byte[]]$p) {
        $h = [byte[]]::new(4)
        $h[0] = [byte]($p.Length -band 0xFF)
        $h[1] = [byte](($p.Length -shr 8) -band 0xFF)
        $h[2] = [byte](($p.Length -shr 16) -band 0xFF)
        $h[3] = [byte]$this.Seq
        $this.S.Write($h, 0, 4)
        $this.S.Write($p, 0, $p.Length)
        $this.S.Flush()
        $this.Seq = ($this.Seq + 1) -band 0xFF
    }

    static [void] W32([System.IO.MemoryStream]$ms, [long]$v) {
        for ($k = 0; $k -lt 4; $k++) { $ms.WriteByte([byte](($v -shr (8 * $k)) -band 0xFF)) }
    }

    # mysql_native_password: SHA1(pw) XOR SHA1(scramble + SHA1(SHA1(pw)))
    static [byte[]] Scramble([string]$pw, [byte[]]$scr) {
        if ([string]::IsNullOrEmpty($pw)) { return [byte[]]::new(0) }
        $sha = [System.Security.Cryptography.SHA1]::Create()
        $pb = [System.Text.Encoding]::UTF8.GetBytes($pw)
        $h1 = $sha.ComputeHash($pb)
        $h2 = $sha.ComputeHash($h1)
        $buf = [byte[]]::new(40)
        [Array]::Copy($scr, 0, $buf, 0, 20)
        [Array]::Copy($h2, 0, $buf, 20, 20)
        $h3 = $sha.ComputeHash($buf)
        $out = [byte[]]::new(20)
        for ($k = 0; $k -lt 20; $k++) { $out[$k] = [byte]($h1[$k] -bxor $h3[$k]) }
        [Array]::Clear($pb, 0, $pb.Length)
        [Array]::Clear($h1, 0, $h1.Length)
        [Array]::Clear($h2, 0, $h2.Length)
        [Array]::Clear($buf, 0, $buf.Length)
        $sha.Dispose()
        return $out
    }

    # 오류 꾸러미 → 끝 코드. 오류 글(사용자 이름이 들어감)은 풀지 않고 번호 두 바이트만 읽는다.
    [int] MapErr([byte[]]$p) {
        $this.ErrNo = [int]$p[1] -bor ([int]$p[2] -shl 8)
        if ($this.ErrNo -eq 1045) { return 11 }
        if (@(1042, 2002, 2003) -contains $this.ErrNo) { return 12 }
        return 15
    }

    # 0 = 접속됨 / 11 · 12 · 15 = 끝 코드
    [int] Login([string]$user, [string]$pw, [string]$db) {
        $p = $this.ReadPacket()
        if ($p.Length -lt 1) { return 15 }
        if ($p[0] -eq 0xFF) { return $this.MapErr($p) }
        if ($p[0] -ne 10) { return 15 }
        $i = 1
        while ($i -lt $p.Length -and $p[$i] -ne 0) { $i++ }
        $i += 1 + 4
        $scr = [byte[]]::new(20)
        [Array]::Copy($p, $i, $scr, 0, 8)
        $i += 8 + 1
        $capLo = [long]$p[$i] -bor ([long]$p[$i + 1] -shl 8)
        $i += 2 + 1 + 2
        $capHi = [long]$p[$i] -bor ([long]$p[$i + 1] -shl 8)
        $i += 2
        $authLen = [int]$p[$i]
        $i += 1 + 10
        [Array]::Copy($p, $i, $scr, 8, 12)
        $srvCaps = $capLo -bor ($capHi -shl 16)
        $need = [long](0x200 -bor 0x8000)   # PROTOCOL_41 · SECURE_CONNECTION
        if (($srvCaps -band $need) -ne $need) { return 15 }
        # LONG_PASSWORD · LONG_FLAG · CONNECT_WITH_DB · PROTOCOL_41 · TRANSACTIONS · SECURE_CONNECTION · PLUGIN_AUTH
        $caps = [long](0x1 -bor 0x4 -bor 0x8 -bor 0x200 -bor 0x2000 -bor 0x8000 -bor 0x80000) -band $srvCaps
        if (($caps -band 0x8) -eq 0) { return 15 }
        $tok = [P13Wire]::Scramble($pw, $scr)
        $ms = [System.IO.MemoryStream]::new()
        [P13Wire]::W32($ms, $caps)
        [P13Wire]::W32($ms, 16777216)
        $ms.WriteByte(45)   # utf8mb4_general_ci
        $ms.Write([byte[]]::new(23), 0, 23)
        $ub = [System.Text.Encoding]::UTF8.GetBytes($user)
        $ms.Write($ub, 0, $ub.Length)
        $ms.WriteByte(0)
        $ms.WriteByte([byte]$tok.Length)
        $ms.Write($tok, 0, $tok.Length)
        $dbb = [System.Text.Encoding]::UTF8.GetBytes($db)
        $ms.Write($dbb, 0, $dbb.Length)
        $ms.WriteByte(0)
        if (($caps -band 0x80000) -ne 0) {
            $pn = [System.Text.Encoding]::ASCII.GetBytes('mysql_native_password')
            $ms.Write($pn, 0, $pn.Length)
            $ms.WriteByte(0)
        }
        $pkt = $ms.ToArray()
        $this.WritePacket($pkt)
        [Array]::Clear($pkt, 0, $pkt.Length)
        [Array]::Clear($ub, 0, $ub.Length)
        [Array]::Clear($tok, 0, $tok.Length)
        $ms.SetLength(0)
        $ms.Dispose()
        $r = $this.ReadPacket()
        if ($r.Length -ge 1 -and $r[0] -eq 0xFE) {
            # 인증 바꿈 요청 — mysql_native_password 만 받는다(그 밖 = 15)
            $j = 1
            while ($j -lt $r.Length -and $r[$j] -ne 0) { $j++ }
            $plugin = [System.Text.Encoding]::ASCII.GetString($r, 1, $j - 1)
            $j++
            if ($plugin -ne 'mysql_native_password' -or ($r.Length - $j) -lt 20) { return 15 }
            $s2 = [byte[]]::new(20)
            [Array]::Copy($r, $j, $s2, 0, 20)
            $tok2 = [P13Wire]::Scramble($pw, $s2)
            $this.WritePacket($tok2)
            [Array]::Clear($tok2, 0, $tok2.Length)
            $r = $this.ReadPacket()
        }
        if ($r.Length -lt 1) { return 15 }
        if ($r[0] -eq 0) { return 0 }
        if ($r[0] -eq 0xFF) { return $this.MapErr($r) }
        return 15
    }

    [long] LenEnc([byte[]]$b, [ref]$pos) {
        $f = [int]$b[$pos.Value]
        $pos.Value = $pos.Value + 1
        if ($f -lt 0xFB) { return $f }
        $n = 0
        if ($f -eq 0xFC) { $n = 2 } elseif ($f -eq 0xFD) { $n = 3 } elseif ($f -eq 0xFE) { $n = 8 } else { throw [System.IO.InvalidDataException]::new('p13: bad length') }
        [long]$v = 0
        for ($k = 0; $k -lt $n; $k++) { $v = $v -bor ([long]$b[$pos.Value + $k] -shl (8 * $k)) }
        $pos.Value = $pos.Value + $n
        return $v
    }

    # 글자 결과 집합 → 줄 목록(각 줄 = string[]). 서버 오류면 $null · ErrNo 에 번호.
    [System.Collections.Generic.List[object]] Query([string]$sql) {
        $this.ErrNo = 0
        $this.Seq = 0
        $this.LastCols = 0
        $this.LastExtra = 0
        $b = [System.Text.Encoding]::UTF8.GetBytes($sql)
        $pkt = [byte[]]::new($b.Length + 1)
        $pkt[0] = 3   # COM_QUERY
        [Array]::Copy($b, 0, $pkt, 1, $b.Length)
        $this.WritePacket($pkt)
        $rows = [System.Collections.Generic.List[object]]::new()
        $p = $this.ReadPacket()
        if ($p.Length -lt 1) { throw [System.IO.InvalidDataException]::new('p13: empty reply') }
        if ($p[0] -eq 0xFF) { $this.ErrNo = [int]$p[1] -bor ([int]$p[2] -shl 8); return $null }
        if ($p[0] -eq 0) { return $rows }
        $pos = 0
        $ncol = [int]$this.LenEnc($p, [ref]$pos)
        $this.LastCols = $ncol
        for ($k = 0; $k -lt $ncol; $k++) { $null = $this.ReadPacket() }
        $e = $this.ReadPacket()
        if ($e.Length -lt 1 -or $e[0] -ne 0xFE) { throw [System.IO.InvalidDataException]::new('p13: no column EOF') }
        while ($true) {
            $r = $this.ReadPacket()
            if ($r.Length -ge 1 -and $r[0] -eq 0xFE -and $r.Length -lt 9) { break }
            if ($r.Length -ge 1 -and $r[0] -eq 0xFF) { $this.ErrNo = [int]$r[1] -bor ([int]$r[2] -shl 8); return $null }
            $vals = [string[]]::new($ncol)
            $pos = 0
            for ($k = 0; $k -lt $ncol; $k++) {
                if ($r[$pos] -eq 0xFB) { $vals[$k] = $null; $pos++; continue }
                $len = [int]$this.LenEnc($r, [ref]$pos)
                $vals[$k] = [System.Text.Encoding]::UTF8.GetString($r, $pos, $len)
                $pos += $len
            }
            if ($pos -ne $r.Length) { $this.LastExtra++ }   # 고침 1 — 열 수보다 필드가 더 있는 행(행 끝 뒤 남는 바이트)
            $rows.Add($vals)
        }
        return $rows
    }

    [void] Close() {
        if ($null -ne $this.S) {
            try {
                $this.Seq = 0
                $this.WritePacket([byte[]]@(1))   # COM_QUIT
            } catch {
                # 끊긴 연결에 QUIT 을 못 보낸 것 = 닫기만 하면 된다(표시만 남김)
                $this.ErrNo = -1
            }
            $this.S.Dispose()
            $this.S = $null
        }
        if ($null -ne $this.Tcp) { $this.Tcp.Close(); $this.Tcp = $null }
    }
}

# ---------------------------------------------------------------------
#  고정값
# ---------------------------------------------------------------------
$FixedLine = @{
    0  = '정상'
    11 = '접속 실패 · 인증'
    12 = '접속 실패 · 연결'
    13 = '설정 읽기 실패'
    14 = '칸 없음'
    15 = '알 수 없는 실패'
}

# 시험성적서_R1.md §4 T-01 관찰 지점 그대로(표 · 칸 이름은 출하 DDL installer/hitpan_db_clean.sql 과 대조 · #13)
# Need = 'table' 또는 'table.column' · 질의 전 DESCRIBE 로 있는지 본다.
$Checks = @(
    @{ Tag = '걸음 11'; Label = 'local_company · 줄 수'; Need = @('local_company'); Sql = 'SELECT COUNT(*) FROM `local_company`' },
    @{ Tag = '걸음 11'; Label = 'local_subscription · 줄 수'; Need = @('local_subscription'); Sql = 'SELECT COUNT(*) FROM `local_subscription`' },
    @{ Tag = '걸음 11'; Label = 'users · 줄 수'; Need = @('users'); Sql = 'SELECT COUNT(*) FROM `users`' },
    @{ Tag = '걸음 11'; Label = 'users · is_parent=1 줄 수'; Need = @('users.is_parent'); Sql = 'SELECT COUNT(*) FROM `users` WHERE `is_parent` = 1' },
    @{ Tag = '걸음 13'; Label = 'user_sessions · 줄 수'; Need = @('user_sessions'); Sql = 'SELECT COUNT(*) FROM `user_sessions`' },
    @{ Tag = '예-5'; Label = 'partners · 줄 수'; Need = @('partners'); Sql = 'SELECT COUNT(*) FROM `partners`' },
    @{ Tag = '예-5'; Label = 'partners · tenant_id 가 local_company 의 tenant_id 와 같은 줄 수'; Need = @('partners.tenant_id', 'local_company.tenant_id'); Sql = 'SELECT COUNT(*) FROM `partners` WHERE `tenant_id` IN (SELECT `tenant_id` FROM `local_company`)' },
    @{ Tag = '걸음 14'; Label = 'user_terms_consent · 줄 수'; Need = @('user_terms_consent'); Sql = 'SELECT COUNT(*) FROM `user_terms_consent`' },
    @{ Tag = '걸음 14'; Label = 'user_terms_consent · agree_service · agree_privacy · agree_subscription · agree_data_ownership 모두 1 인 줄 수'; Need = @('user_terms_consent.agree_service', 'user_terms_consent.agree_privacy', 'user_terms_consent.agree_subscription', 'user_terms_consent.agree_data_ownership'); Sql = 'SELECT COUNT(*) FROM `user_terms_consent` WHERE `agree_service` = 1 AND `agree_privacy` = 1 AND `agree_subscription` = 1 AND `agree_data_ownership` = 1' },
    @{ Tag = '걸음 14'; Label = 'user_terms_consent · terms_version IS NOT NULL 줄 수'; Need = @('user_terms_consent.terms_version'); Sql = 'SELECT COUNT(*) FROM `user_terms_consent` WHERE `terms_version` IS NOT NULL' },
    @{ Tag = '걸음 14'; Label = 'user_terms_consent · terms_version 빈 글 아님 줄 수'; Need = @('user_terms_consent.terms_version'); Sql = 'SELECT COUNT(*) FROM `user_terms_consent` WHERE `terms_version` IS NOT NULL AND `terms_version` <> ''''' },
    @{ Tag = '걸음 14'; Label = 'user_terms_consent · agreed_at IS NOT NULL 줄 수'; Need = @('user_terms_consent.agreed_at'); Sql = 'SELECT COUNT(*) FROM `user_terms_consent` WHERE `agreed_at` IS NOT NULL' },
    @{ Tag = '걸음 14'; Label = 'user_terms_consent · client_ip IS NOT NULL 줄 수'; Need = @('user_terms_consent.client_ip'); Sql = 'SELECT COUNT(*) FROM `user_terms_consent` WHERE `client_ip` IS NOT NULL' },
    @{ Tag = '걸음 14'; Label = 'user_terms_consent · client_ip 빈 글 아님 줄 수'; Need = @('user_terms_consent.client_ip'); Sql = 'SELECT COUNT(*) FROM `user_terms_consent` WHERE `client_ip` IS NOT NULL AND `client_ip` <> ''''' },
    @{ Tag = '§5 manifest 판'; Label = 'local_update_status · 줄 수'; Need = @('local_update_status'); Sql = 'SELECT COUNT(*) FROM `local_update_status`' },
    @{ Tag = '§5 manifest 판'; Label = 'local_update_status · latest_version = 1.3.69 줄 수'; Need = @('local_update_status.latest_version'); Sql = 'SELECT COUNT(*) FROM `local_update_status` WHERE `latest_version` = ''1.3.69''' },
    @{ Tag = '§5 manifest 판'; Label = 'local_update_apply_status · 줄 수'; Need = @('local_update_apply_status'); Sql = 'SELECT COUNT(*) FROM `local_update_apply_status`' },
    @{ Tag = '§5 manifest 판'; Label = 'local_update_apply_status · applied_version = 1.3.69 줄 수'; Need = @('local_update_apply_status.applied_version'); Sql = 'SELECT COUNT(*) FROM `local_update_apply_status` WHERE `applied_version` = ''1.3.69''' }
)

# 「T-01 걸음 11 업무 표 목록」 ⑴ 업무 표 88 — 시험성적서_R1.md :235 글 그대로(순서 그대로 · 옮기거나 줄이지 않음)
$Business88 = @(
    'ai_conversations','approval_doc_lines','approval_documents','approval_history','attendance','bank_transactions',
    'bills','bom_cost_cache','bom_headers','bom_items','card_payment_lines','card_payments',
    'cashbook','collections','custom_order_specs','delivery_tracking','departments','document_conversions',
    'esign_records','evaluations','events','expenses','haccp_logs','hr_expense_requests',
    'annual_leave_grants','employee_leave_of_absence','hr_reports','inventory_lots','item_groups','item_special_prices',
    'item_specs','item_stock','items','journal_entries','journal_lines','labor_contracts',
    'resignation_letters','leave_requests','ledger_balance_snapshot','legacy_unposted_document_lines','legacy_unposted_documents','material_price_history',
    'mold_assets','mold_production_log','monthly_closing','monthly_summary','monthly_summary_sources','overtime',
    'partner_balance','partner_contacts','partner_legacy_balances','partner_special_prices','payroll_slips','payroll_slip_lines',
    'severance_payments','partners','payments','purchase_order_items','purchase_orders','purchase_receipt_items',
    'purchase_receipts','purchase_return_items','purchase_returns','quotation_items','quotations','sales_deliveries',
    'sales_delivery_items','sales_order_items','sales_orders','sales_return_items','sales_returns','schedules',
    'service_tickets','status_history','stock_adjust_logs','stock_alerts','stock_ledger','tax_invoice_items',
    'tax_invoices','work_in_process','chat_rooms','chat_room_members','chat_messages','chat_files',
    'cs_requests','cs_outbox','cs_replies','cs_rating_outbox'
)
# ⑵ 뼈대 5 — 줄 수만 적음 · 판정에 안 씀(같은 줄 글)
$Skeleton5 = @('accounts','employees','labor_policy_settings','positions','warehouses')

# ---------------------------------------------------------------------
#  본 흐름 — 자격은 이 함수 안 지역 변수(.NET 객체)에만 있고 끝나면 지운다.
# ---------------------------------------------------------------------
$script:Code = 15
$script:OutPath = $null
$script:Lines = [System.Collections.Generic.List[string]]::new()

function Invoke-P13Probe {
    # 인자 검사 — 그 밖 인자 · 시점 글자 · 출력 폴더가 틀리면 db.conf 를 열기 전에 15
    if ($null -ne $Rest -and $Rest.Count -gt 0) { $script:Code = 15; return }
    foreach ($bk in $BoundKeys) { if (@('OutDir', 'Point') -notcontains $bk) { $script:Code = 15; return } }
    $pt = ''
    if ($null -ne $Point) { $pt = $Point.Trim().ToUpperInvariant() }
    if (@('L1', 'L2', 'L3', 'L4') -cnotcontains $pt) { $script:Code = 15; return }
    if ([string]::IsNullOrWhiteSpace($OutDir) -or -not [System.IO.Directory]::Exists($OutDir)) { $script:Code = 15; return }
    $target = [System.IO.Path]::Combine($OutDir, ('로컬DB_' + $pt + '.txt'))
    if ([System.IO.File]::Exists($target)) { $script:Code = 15; return }   # 이미 있으면 덮지 않음(출력 파일도 쓰지 않음)
    $script:OutPath = $target
    $script:Point = $pt

    $cfg = $null
    $wire = $null
    try {
        # ① db.conf — 한 글자씩 · 다섯 키 줄의 값만 담는다
        if (-not [System.IO.File]::Exists($ConfPath)) { $script:Code = 13; return }
        $want = @('DB_HOST', 'DB_PORT', 'DB_NAME', 'DB_USER', 'DB_PASSWORD')
        $cfg = [System.Collections.Hashtable]::new()
        $key = [System.Text.StringBuilder]::new()
        $val = [System.Text.StringBuilder]::new()
        $sr = [System.IO.StreamReader]::new($ConfPath, [System.Text.Encoding]::UTF8, $true)
        try {
            $state = 0   # 0 = 키 읽는 중 · 1 = 다섯 키 값 읽는 중 · 2 = 그 밖 줄 건너뜀(값 글자를 담지 않음)
            while ($true) {
                $c = $sr.Read()
                if ($c -eq 10 -or $c -lt 0) {
                    if ($state -eq 1) {
                        $k = $key.ToString().Trim()
                        if (-not $cfg.ContainsKey($k)) { $cfg[$k] = $val.ToString().TrimEnd([char]13) }
                    }
                    $null = $key.Clear()
                    $null = $val.Clear()
                    $state = 0
                    if ($c -lt 0) { break }
                    continue
                }
                if ($state -eq 2) { continue }
                if ($state -eq 1) { $null = $val.Append([char]$c); continue }
                if ($c -eq 61) {   # '='
                    if ($want -ccontains $key.ToString().Trim()) { $state = 1 } else { $state = 2; $null = $key.Clear() }
                    continue
                }
                if ($key.Length -ge 40) { $state = 2; $null = $key.Clear(); continue }   # 키 이름보다 긴 줄 = 건너뜀
                $null = $key.Append([char]$c)
            }
        } finally {
            $sr.Dispose()
            $null = $val.Clear()
            $null = $key.Clear()
        }
        foreach ($w in $want) {
            if (-not $cfg.ContainsKey($w) -or [string]::IsNullOrEmpty([string]$cfg[$w])) { $script:Code = 13; return }
        }
        $port = 0
        if (-not [int]::TryParse([string]$cfg['DB_PORT'], [ref]$port) -or $port -lt 1 -or $port -gt 65535) { $script:Code = 13; return }

        # ② 접속 — .NET TcpClient(프로세스 안) · 접속 단계 예외 = 12
        $wire = [P13Wire]::new()
        $rc = 15
        try {
            if (-not $wire.Open([string]$cfg['DB_HOST'], $port, 5000)) { $script:Code = 12; return }
            $rc = $wire.Login([string]$cfg['DB_USER'], [string]$cfg['DB_PASSWORD'], [string]$cfg['DB_NAME'])
        } catch {
            # 접속 단계 예외 — 소켓 · 입출력 · 시간 초과 갈래면 12, 그 밖 = 15(예외 글은 내지 않는다)
            $script:Code = 15
            $ex = $_.Exception
            while ($null -ne $ex) {
                if ($ex -is [System.Net.Sockets.SocketException] -or $ex -is [System.IO.IOException] -or $ex -is [System.TimeoutException]) { $script:Code = 12; break }
                $ex = $ex.InnerException
            }
            return
        } finally {
            $cfg['DB_PASSWORD'] = $null
            $cfg['DB_USER'] = $null
            $cfg.Clear()
        }
        if ($rc -ne 0) { $script:Code = $rc; return }

        # ③ 읽기 전용 거래 안에서 고정 질의만
        if ($null -eq $wire.Query('START TRANSACTION READ ONLY')) { $script:Code = 15; return }

        # DESCRIBE(#13) — 표마다 칸 이름 모음(이름만 · 값 아님)
        $tables = [System.Collections.Generic.List[string]]::new()
        foreach ($ck in $Checks) { foreach ($n in $ck.Need) { $t = $n.Split('.')[0]; if (-not $tables.Contains($t)) { $tables.Add($t) } } }
        foreach ($t in ($Business88 + $Skeleton5)) { if (-not $tables.Contains($t)) { $tables.Add($t) } }
        $cols = @{}     # 표 → HashSet(칸) · 없는 표 = 'MISSING' · 못 읽음 = 오류 번호(int)
        foreach ($t in $tables) {
            $rows = $wire.Query('DESCRIBE `' + $t + '`')
            if ($null -eq $rows) {
                if ($wire.ErrNo -eq 1146) { $cols[$t] = 'MISSING' } else { $cols[$t] = [int]$wire.ErrNo }
                continue
            }
            $hs = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
            foreach ($r in $rows) { $null = $hs.Add([string]$r[0]) }
            $cols[$t] = $hs
        }

        $missing = 0
        $unread = 0
        # 한 항목 → 값 글자(숫자 · 칸 없음 · 못 읽음)
        $one = {
            param($need, $sql)
            $miss = [System.Collections.Generic.List[string]]::new()
            foreach ($n in $need) {
                $parts = $n.Split('.')
                $st = $cols[$parts[0]]
                if ($st -is [int]) { return @('UNREAD', ('못 읽음 · 오류 번호 ' + $st)) }
                if ($st -is [string]) { $miss.Add($parts[0]); continue }
                if ($parts.Length -eq 2 -and -not $st.Contains($parts[1])) { $miss.Add($n) }
            }
            if ($miss.Count -gt 0) { return @('MISS', ('칸 없음 · ' + ($miss -join ', '))) }
            $rs = $wire.Query($sql)
            if ($null -eq $rs) { return @('UNREAD', ('못 읽음 · 오류 번호 ' + $wire.ErrNo)) }
            # 고침 1(아르고스 7426951970) — COUNT 결과는 열 정확히 1 · 행마다 필드 정확히 1 · 아니면 규약 오류로 끊는다(→ 15 · 정상 관찰로 적지 않음)
            if ($wire.LastCols -ne 1 -or $wire.LastExtra -ne 0) { throw [System.IO.InvalidDataException]::new('p13: protocol') }
            if ($rs.Count -ne 1) { return @('UNREAD', '못 읽음 · 줄 수 다름') }
            $v = [string]$rs[0][0]
            if ($v -notmatch '^[0-9]{1,19}$') { return @('UNREAD', '못 읽음 · 숫자 아님') }   # 숫자 밖 글자는 내지 않는다(원값 0)
            return @('OK', $v)
        }

        foreach ($ck in $Checks) {
            $res = & $one $ck.Need $ck.Sql
            if ($res[0] -eq 'MISS') { $missing++ } elseif ($res[0] -eq 'UNREAD') { $unread++ }
            $script:Lines.Add(('[{0}] {1} = {2}' -f $ck.Tag, $ck.Label, $res[1]))
        }
        $bRead = 0; $bZero = 0; $bMiss = 0; $bUnread = 0
        foreach ($t in $Business88) {
            $res = & $one @($t) ('SELECT COUNT(*) FROM `' + $t + '`')
            if ($res[0] -eq 'MISS') { $missing++; $bMiss++ } elseif ($res[0] -eq 'UNREAD') { $unread++; $bUnread++ } else { $bRead++; if ($res[1] -eq '0') { $bZero++ } }
            $script:Lines.Add(('[걸음 11 업무 표 88] {0} · 줄 수 = {1}' -f $t, $res[1]))
        }
        $all0 = if ($bRead -eq $Business88.Count -and $bZero -eq $Business88.Count) { '참' } else { '거짓' }
        $script:Lines.Add(('[걸음 11 업무 표 88] 표 수 = {0} · 읽은 표 = {1} · 0 줄 표 = {2} · 칸 없음 표 = {3} · 못 읽음 표 = {4} · 88 표 모두 0 = {5}' -f $Business88.Count, $bRead, $bZero, $bMiss, $bUnread, $all0))
        foreach ($t in $Skeleton5) {
            $res = & $one @($t) ('SELECT COUNT(*) FROM `' + $t + '`')
            if ($res[0] -eq 'MISS') { $missing++ } elseif ($res[0] -eq 'UNREAD') { $unread++ }
            $script:Lines.Add(('[뼈대 5 · 판정 안 씀] {0} · 줄 수 = {1}' -f $t, $res[1]))
        }

        if ($null -eq $wire.Query('ROLLBACK')) { $unread++ ; $script:Lines.Add('[끝] ROLLBACK = 못 읽음 · 오류 번호 ' + $wire.ErrNo) }

        if ($unread -gt 0) { $script:Code = 15 } elseif ($missing -gt 0) { $script:Code = 14 } else { $script:Code = 0 }
    } finally {
        # 자격 변수 지움
        if ($null -ne $cfg) { $cfg.Clear() }
        $cfg = $null
        if ($null -ne $wire) { $wire.Close() }
        $wire = $null
    }
}

try {
    $null = Invoke-P13Probe   # 함수가 흘린 값이 표준 출력에 섞이지 않게(표준 출력 = 고정 한 줄뿐)
} catch {
    # 그 밖 예외 = 15 · 예외 글은 내지 않는다(§9-2 ②)
    $script:Code = 15
}

$final = $FixedLine[[int]$script:Code]
if ($null -ne $script:OutPath) {
    try {
        $body = [System.Collections.Generic.List[string]]::new()
        if ($script:Lines.Count -gt 0) {
            $body.Add(('# 로컬DB_{0} · 20261204_r1_localdb_probe.ps1 · 시점 {0} · 값 = 줄 수(COUNT) · IS NOT NULL 줄 수 · 참/거짓뿐(원값 0)' -f $script:Point))
            $body.AddRange($script:Lines)
        }
        $body.Add($final)
        $fs = [System.IO.FileStream]::new($script:OutPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write)
        $sw = [System.IO.StreamWriter]::new($fs, [System.Text.UTF8Encoding]::new($true))
        try {
            foreach ($ln in $body) { $sw.Write($ln); $sw.Write("`r`n") }
        } finally {
            $sw.Dispose()
        }
    } catch {
        # 출력 파일을 못 쓴 것 = 15
        $script:Code = 15
        $final = $FixedLine[15]
    }
}
[Console]::Out.WriteLine($final)
exit ([int]$script:Code)
