# =====================================================================
#  R2 표 읽기 — 떠 있다가 걸음 신호를 받아 읽는 읽기 전용 프로그램 (2026-12-24 · 갈래 A ③)
#  근거 = docs/운영기록/20261224작1_R2자동시험스크립트_3중잠금_작업지시서.md §3 ③
#       · CTO 가름 docs/검증/병렬이슈/20261224_R2_스크립트_결정4_CTO가름.md ③(조건 ⓐ ~ ⓕ)
#       · 내는 값의 범위 = docs/운영기록/20261216작3_R1_T-11스크립트_끝읽기_작업지시서.md §5 E3 ~ E5
#  통신 클래스 P13Wire = scripts/readonly/20261204_r1_localdb_probe.ps1 에서 글자 그대로 베낌(그 파일은 고치지 않음)
#
#  [띄우기] 묶음마다 한 번 · 승격 창 1 (설치 · T-13 · T-14 · 백신 시험 중에는 띄우지 않는다 ⓔ)
#     powershell -NoProfile -ExecutionPolicy Bypass -File <이 파일> -WorkDir <신호 폴더> -ConfPath <db.conf> -ExpectPort <포트> -ExpectSha <이 파일 sha256>
#     -ConfPath · -ExpectPort 에 기본값을 두지 않는다 — 개발 PC 에서 그냥 부르면 실물 DB 를 읽게 되기 때문.
#
#  🔴 지키는 것
#   ⓐ 신호 = 파일 「q_000001.txt」 한 줄 「{시험} {S|E}{번호} {B|A}」(예 「T-02 S1 B」). 아래 $StepMax 에 있는 시험 ID 와 앞(B) / 뒤(A)뿐.
#      SQL · 경로 · 명령 글자는 받지 않는다. 꼴이 어긋난 신호 = 읽지 않고 「거절」 답.
#   ⓑ 신호마다 새로 접속 → 읽기 전용 거래 → 고정 SELECT → ROLLBACK → 끊음.
#   ⓒ 띄우기 전 파일 sha256 대조 — -ExpectSha 가 이 파일과 다르면 db.conf 를 열기 전에 끝(16).
#   ⓓ 신호가 -IdleMinutes 동안 없거나 -MaxMinutes 가 지나거나 「end.txt」 가 오면 스스로 끝나고 「ended.txt」 를 남긴다.
#   ⓕ 자격 값 = 다섯 키 줄만 한 글자씩 · .NET 객체로만 · 화면 · 파일 · 예외 글에 0. 서버 오류는 번호만.
#   내는 값 = 줄 수 · 수량 · 금액 · 시각 · 참거짓 · 정해 둔 코드. 이름 · 문서 번호 · id · 메모 · 사람 칸 0. 코드 흰 목록 밖 = 「기타」.
#   -Labels 를 주면 공통 자료 이름(W1 · P1 · C1 · A …)과 똑같은 것만 그 이름으로, 나머지는 「기타」 로 낸다(기본 끔 — PM · CTO 확인 전).
#  끝 코드: 0 스스로 끝남 / 11 접속 · 인증 / 12 접속 · 연결 / 13 설정 읽기 / 15 그 밖 / 16 띄우기 조건 어긋남
#  PowerShell 5.1 · UTF-8 BOM
# =====================================================================
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory = $true)][string]$WorkDir,
    [Parameter(Mandatory = $true)][string]$ConfPath,
    [Parameter(Mandatory = $true)][int]$ExpectPort,
    [Parameter(Mandatory = $true)][string]$ExpectSha,
    [ValidateRange(1, 60)][int]$IdleMinutes = 15,
    [ValidateRange(1, 600)][int]$MaxMinutes = 240,
    [ValidateRange(5, 200)][int]$RowLimit = 40,
    [switch]$Labels
)

$ErrorActionPreference = 'Stop'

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
#  고정값 — 시험 ID · 읽는 표와 칸 (칸 이름 = 출하 DDL installer/hitpan_db_clean.sql · 띄울 때 있는지 다시 봄 #13)
# ---------------------------------------------------------------------
# 시험 → (본 걸음 수, 예외 걸음 수). 통합시험_ERP.md 걸음 표와 같음(작업지시서 §2)
$StepMax = @{
    'SETUP' = @(20, 0); 'T-02' = @(11, 9); 'T-03' = @(9, 8); 'T-04' = @(14, 13); 'T-05' = @(13, 13); 'T-06' = @(11, 10); 'T-07' = @(9, 6)
    'T-08' = @(20, 3); 'T-09' = @(12, 10); 'T-10' = @(9, 10); 'T-11' = @(14, 8); 'T-13' = @(11, 7); 'T-15' = @(12, 8)
}
# 칸 글자: 이름:N 숫자 · :D 날짜/시각 · :C 코드(흰 목록) · :L 이름표(-Labels 일 때만)
# 머리 시각(head_at) = 딸린 줄이 어느 전표 것인지 번호 없이 맞댈 수 있게 전표의 created_at 을 같이 낸다
$Lb = @{
    item = '(SELECT i.`item_name` FROM `items` i WHERE i.`item_id` = t.`item_id`)'
    wh   = '(SELECT w.`wh_name` FROM `warehouses` w WHERE w.`warehouse_id` = t.`warehouse_id`)'
    ptn  = '(SELECT p.`partner_name` FROM `partners` p WHERE p.`partner_id` = t.`partner_id`)'
}
function New-Tab([string]$t, [string]$cols, [string]$order, [string]$labels, [string]$head) {
    return [pscustomobject]@{ T = $t; Cols = $cols; Order = $order; Labels = $labels; Head = $head }
}
$Tabs = @(
    (New-Tab 'purchase_orders' 'status:C total_amount:N vat_amount:N po_date:D is_auto:N is_deleted:N created_at:D updated_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'purchase_order_items' 'ordered_qty:N received_qty:N unit_price:N supply_amount:N vat_amount:N item_status:C' 'head_at' 'item wh' 'purchase_orders.po_id'),
    (New-Tab 'purchase_receipts' 'status:C source_type:C total_amount:N vat_amount:N receipt_date:D created_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'purchase_receipt_items' 'qty:N unit_price:N supply_amount:N vat_amount:N' 'head_at' 'item wh' 'purchase_receipts.receipt_id'),
    (New-Tab 'purchase_returns' 'status:C return_type:C total_amount:N vat_amount:N return_date:D is_deleted:N created_at:D updated_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'purchase_return_items' 'qty:N unit_price:N supply_amount:N vat_amount:N' 'head_at' 'item wh' 'purchase_returns.return_id'),
    (New-Tab 'payments' 'payment_type:C amount:N payment_method:C payment_date:D is_active:N source_type:C created_at:D updated_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'item_stock' 'current_qty:N avg_cost:N last_updated_at:D' 'stock_id' 'item wh' ''),
    (New-Tab 'stock_ledger' 'move_type:C source_type:C qty_in:N qty_out:N unit_cost:N supply_amount:N ledger_date:D created_at:D' 'ledger_id' 'item wh' ''),
    (New-Tab 'stock_adjust_logs' 'before_qty:N after_qty:N adjust_qty:N before_cost:N after_cost:N created_at:D' 'created_at' 'item wh' ''),
    (New-Tab 'stock_alerts' 'alert_type:C current_qty:N safety_qty:N shortage_qty:N order_qty:N status:C created_at:D' 'created_at' 'item' ''),
    (New-Tab 'work_in_process' 'stage:C qty:N created_at:D' 'created_at' 'item' ''),
    (New-Tab 'bom_headers' 'bom_version:N is_default:N is_active:N created_at:D' 'created_at' '' ''),
    (New-Tab 'bom_items' 'seq_no:N qty:N loss_rate:N' 'head_at' '' 'bom_headers.bom_id'),
    (New-Tab 'journal_entries' 'source_type:C is_confirmed:N entry_date:D created_at:D' 'created_at' '' ''),
    (New-Tab 'journal_lines' 'account_code:N debit_amount:N credit_amount:N created_at:D' 'line_id' '' 'journal_entries.entry_id'),
    (New-Tab 'monthly_summary' 'year_month:N total_sales:N total_purchase:N total_receipt:N total_payment:N gross_profit:N last_updated_at:D' 'year_month' '' ''),
    (New-Tab 'monthly_summary_sources' 'year_month:N source_type:C field_name:C amount_delta:N applied_at:D' 'id' '' ''),
    (New-Tab 'partner_balance' 'total_sales:N total_receipt:N total_purchase:N total_payment:N balance:N payable:N last_updated_at:D' 'balance_id' 'ptn' ''),
    (New-Tab 'monthly_closing' 'year_month:N status:C sales_amount:N purchase_amount:N receipt_amount:N payment_amount:N closed_at:D reopened_at:D' 'year_month' '' ''),
    (New-Tab 'quotations' 'status:C total_amount:N vat_amount:N quote_date:D is_deleted:N created_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'quotation_items' 'qty:N unit_price:N discount_rate:N amount:N vat_amount:N' 'head_at' 'item' 'quotations.quote_id'),
    (New-Tab 'sales_orders' 'status:C total_amount:N vat_amount:N order_date:D is_auto:N is_deleted:N created_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'sales_order_items' 'ordered_qty:N delivered_qty:N unit_price:N supply_amount:N vat_amount:N item_status:C' 'head_at' 'item' 'sales_orders.order_id'),
    (New-Tab 'sales_deliveries' 'status:C source_type:C total_amount:N vat_amount:N delivery_date:D is_deleted:N created_at:D updated_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'sales_delivery_items' 'qty:N unit_price:N supply_amount:N vat_amount:N' 'head_at' 'item wh' 'sales_deliveries.delivery_id'),
    (New-Tab 'sales_returns' 'status:C total_amount:N vat_amount:N return_date:D is_deleted:N created_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'sales_return_items' 'qty:N unit_price:N original_unit_price:N supply_amount:N vat_amount:N is_loss:N' 'head_at' 'item wh' 'sales_returns.return_id'),
    (New-Tab 'tax_invoices' 'status:C etax_status:C etax_mode:C amount_total:N vat_total:N issued_at:D etax_scheduled_at:D etax_issued_at:D etax_confirmed_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'tax_invoice_items' 'line_no:N quantity:N unit_price:N supply_amount:N vat_amount:N created_at:D' 'created_at' '' ''),
    (New-Tab 'collections' 'amount:N collection_method:C collection_date:D is_active:N source_type:C created_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'cashbook' 'tx_type:C income_amount:N expense_amount:N balance:N tx_date:D is_active:N source_type:C created_at:D' 'created_at' '' ''),
    (New-Tab 'bank_transactions' 'tx_type:N amount:N balance_after:N tx_date:D source_type:C created_at:D' 'created_at' '' ''),
    (New-Tab 'expenses' 'amount:N vat_amount:N approval_status:C expense_date:D is_active:N source_type:C created_at:D' 'created_at' '' ''),
    (New-Tab 'hr_expense_requests' 'amount:N status:C request_date:D approved_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'approval_documents' 'doc_type:C amount:N status:C current_seq:N total_lines:N requested_at:D completed_at:D' 'created_at' '' ''),
    (New-Tab 'approval_history' 'seq_no:N is_delegated:N action:C acted_at:D' 'acted_at' '' ''),
    (New-Tab 'leave_requests' 'leave_type:C leave_days:N start_date:D end_date:D status:C approved_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'annual_leave_grants' 'grant_year:N suggested_days:N granted_days:N is_adjusted:N status:C confirmed_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'overtime' 'work_date:D hours:N overtime_type:C status:C approved_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'attendance' 'work_date:D check_in:D check_out:D work_hours:N status:C check_out_source:C created_at:D' 'created_at' '' ''),
    (New-Tab 'employee_leave_of_absence' 'absence_type:C start_date:D end_date:D actual_return_date:D status:C approved_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'hr_reports' 'report_type:C status:C submitted_at:D approved_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'payroll_slips' 'pay_year:N pay_month:N total_payment:N total_deduct:N net_payment:N status:C confirmed_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'payroll_slip_lines' 'line_type:C amount:N is_taxable:N created_at:D' 'created_at' '' ''),
    (New-Tab 'severance_payments' 'service_days:N avg_wage:N severance_amount:N tax_amount:N net_amount:N status:C confirmed_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'labor_contracts' 'contract_type:C status:C start_date:D end_date:D sent_at:D signed_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'resignation_letters' 'resign_type:C status:C submitted_at:D approved_at:D signed_at:D created_at:D' 'created_at' '' ''),
    (New-Tab 'employees' 'is_active:N work_status:C annual_leave_total:N annual_leave_used:N created_at:D' 'created_at' '' ''),
    (New-Tab 'users' 'is_parent:N is_active:N is_deleted:N account_type:C created_at:D' 'created_at' '' ''),
    (New-Tab 'user_sessions' 'is_active:N device_kind:C login_at:D' 'login_at' '' ''),
    (New-Tab 'items' 'item_type:C purchase_price:N sale_price:N safety_stock:N tax_type:C is_active:N is_deleted:N created_at:D' 'created_at' 'item' ''),
    (New-Tab 'partners' 'partner_type:C tax_type:C is_active:N is_deleted:N created_at:D' 'created_at' 'ptn' ''),
    (New-Tab 'warehouses' 'is_active:N created_at:D' 'created_at' 'wh' ''),
    (New-Tab 'local_update_status' 'update_channel:C requires_migration:N discovered_at:D' 'id' '' ''),
    (New-Tab 'local_update_apply_status' 'result:C applied_at:D' 'id' '' ''),
    (New-Tab 'migration_jobs' 'status:C total_tables:N completed_tables:N total_rows:N processed_rows:N skipped_rows:N error_rows:N started_at:D completed_at:D' 'created_at' '' ''),
    (New-Tab 'migration_errors' 'error_type:C error_severity:C is_resolved:N occurred_at:D' 'created_at' '' ''),
    (New-Tab 'legacy_unposted_documents' 'io_type:N supply_amount:N vat_amount:N line_count:N doc_date:D created_at:D' 'created_at' '' '')
)
# 시험마다 줄까지 읽는 표(정해 둔 묶음). 그 밖 업무 표는 줄 수만 다 센다(「쓰기 0」 을 볼 수 있게)
$gBuy = 'purchase_orders purchase_order_items purchase_receipts purchase_receipt_items purchase_returns purchase_return_items payments'
$gBook = 'item_stock stock_ledger journal_entries journal_lines monthly_summary monthly_summary_sources partner_balance'
$gSell = 'quotations quotation_items sales_orders sales_order_items sales_deliveries sales_delivery_items sales_returns sales_return_items tax_invoices tax_invoice_items collections'
$gMake = 'bom_headers bom_items work_in_process stock_alerts stock_adjust_logs'
$gHr = 'approval_documents approval_history leave_requests annual_leave_grants overtime attendance employee_leave_of_absence hr_reports hr_expense_requests expenses resignation_letters labor_contracts employees users user_sessions'
$ReadSet = @{
    'SETUP' = 'items partners warehouses item_stock partner_balance'
    'T-02' = "$gBuy $gBook monthly_closing"; 'T-03' = "$gBuy $gBook monthly_closing"
    'T-04' = "$gSell $gBook monthly_closing"; 'T-05' = "$gSell $gBook monthly_closing"
    'T-06' = "$gBuy sales_deliveries sales_delivery_items $gMake $gBook monthly_closing"
    'T-07' = "$gMake $gBook monthly_closing warehouses"
    'T-08' = "$gBook monthly_closing payments collections tax_invoices expenses cashbook bank_transactions"
    'T-09' = "$gHr journal_entries journal_lines monthly_summary monthly_closing"
    'T-10' = 'payroll_slips payroll_slip_lines severance_payments employees journal_entries journal_lines monthly_closing'
    'T-11' = "$gHr"
    'T-13' = "local_update_status local_update_apply_status user_sessions $gBook"
    'T-15' = "migration_jobs migration_errors legacy_unposted_documents items partners warehouses $gBook"
}
# 줄 수만 세는 업무 표 88 — 시험성적서_R1.md :235 목록 글자 그대로(20261204_r1_localdb_probe.ps1 과 같음)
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
# 코드 흰 목록 = 출하 DDL 의 enum 값 + 원천 표 칸 + 제품 코드가 넣는 상태 · 갈래 글자(2026-12-24 grep). 여기 없으면 「기타」
$CodeOk = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
foreach ($c in ('draft ordered partial received cancelled canceled confirmed closed open reopened approved rejected pending in_progress completed issued sent failed success paid refunded returned revoked signed submitted accepted expired converted quotation order invoiced dismissed done running paused preview queued valid invalid active inactive none ' +
        'in out from_po direct manual purchase purchase_receipt purchase_return purchase_return_cancel sales sales_delivery sales_return sales_return_cancel collection collection_cancel payment payment_cancel bom_explosion bom_production adjustment transfer expense payroll legacy_balance migration opening ' +
        'delivery_confirmed purchase_receipt_confirmed purchase_return_confirmed sales_return_confirmed total_sales total_purchase total_receipt total_payment gross_profit ' +
        'product material semi_finished finished customer supplier both taxable zero exempt tenant_admin tenant_user pc mobile stable beta working resigned leave absence cooltime ' +
        'cash bank_transfer transfer_bank card bill bank check other encoding fk_missing duplicate schema constraint timeout warning error critical').Split(' ')) { if ($c) { [void]$CodeOk.Add($c) } }
$LabelOk = '^(시험)?(W1|W2|P1|P2|C1|A|B|X|Y|P|S|M|G)$'

# ---------------------------------------------------------------------
$utf8 = New-Object System.Text.UTF8Encoding($true)
function Write-Atomic([string]$name, [string]$text) {
    $dst = [IO.Path]::Combine($WorkDir, $name); $tmp = $dst + '.tmp'
    [IO.File]::WriteAllText($tmp, $text, $utf8)
    if ([IO.File]::Exists($dst)) { [IO.File]::Delete($dst) }
    [IO.File]::Move($tmp, $dst)
}
$script:Have = $null      # 표 → 칸 모음(띄울 때 한 번)

# 접속 하나 = 읽기 한 번. 자격은 이 함수 안 Hashtable 에만 있다가 지워진다. 돌려줌 = @(끝 코드, 글)
function Invoke-Read([string]$test, [bool]$probeOnly) {
    $cfg = $null; $wire = $null
    $want = @('DB_HOST', 'DB_PORT', 'DB_NAME', 'DB_USER', 'DB_PASSWORD')
    try {
        if (-not [IO.File]::Exists($ConfPath)) { return @(13, '설정 읽기 실패') }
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
        foreach ($w in $want) { if (-not $cfg.ContainsKey($w) -or [string]::IsNullOrEmpty([string]$cfg[$w])) { return @(13, '설정 읽기 실패') } }
        $port = 0
        if (-not [int]::TryParse(([string]$cfg['DB_PORT']).Trim(), [ref]$port)) { return @(13, '설정 읽기 실패') }
        if ($port -ne $ExpectPort) { return @(16, '포트가 -ExpectPort 와 다름 — 접속하지 않음') }
        $wire = [P13Wire]::new()
        $rc = 15
        try {
            if (-not $wire.Open(([string]$cfg['DB_HOST']).Trim(), $port, 5000)) { return @(12, '접속 실패 · 연결') }
            $rc = $wire.Login(([string]$cfg['DB_USER']).Trim(), ([string]$cfg['DB_PASSWORD']).Trim(), ([string]$cfg['DB_NAME']).Trim())
        } catch {
            return @(12, ('접속 실패 · ' + $_.Exception.GetType().Name))
        } finally {
            $cfg['DB_PASSWORD'] = $null; $cfg['DB_USER'] = $null; $cfg.Clear()
        }
        if ($rc -ne 0) { return @($rc, '접속 실패 · 인증') }
        if ($null -eq $wire.Query('START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY')) { return @(15, '읽기 전용 거래 못 엶') }

        if ($null -eq $script:Have) {
            $rows = $wire.Query('SELECT TABLE_NAME, COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()')
            if ($null -eq $rows) { return @(15, '칸 목록 못 읽음') }
            $h = @{}
            foreach ($r in $rows) { $k = ([string]$r[0]).ToLowerInvariant(); if (-not $h.ContainsKey($k)) { $h[$k] = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase) }; [void]$h[$k].Add([string]$r[1]) }
            $script:Have = $h
        }
        if ($probeOnly) { [void]$wire.Query('ROLLBACK'); return @(0, '') }

        $out = [System.Collections.Generic.List[string]]::new()
        $mine = 'IN (SELECT `tenant_id` FROM `local_company`)'
        $bad = 0
        # ⑴ 줄 수 — 업무 표 전부 한 번에
        $u = [System.Collections.Generic.List[string]]::new()
        foreach ($t in $Business88) {
            if (-not $script:Have.ContainsKey($t)) { $out.Add("줄 수 | $t | 표 없음"); continue }
            $w = ''; if ($script:Have[$t].Contains('tenant_id')) { $w = " WHERE ``tenant_id`` $mine" }
            $u.Add("SELECT '$t', COUNT(*) FROM ``$t``$w")
        }
        $rows = $wire.Query([string]::Join(' UNION ALL ', $u))
        if ($null -eq $rows) { $bad++; $out.Add('줄 수 | 못 읽음 · 오류 번호 ' + $wire.ErrNo) }
        else { foreach ($r in $rows) { $out.Add('줄 수 | ' + $r[0] + ' | ' + $r[1]) } }

        # ⑵ 이 시험 묶음의 표 — 새 줄 순으로 $RowLimit 까지, 낼 때는 옛 줄부터
        foreach ($name in $ReadSet[$test].Split(' ')) {
            $tab = $Tabs | Where-Object { $_.T -eq $name } | Select-Object -First 1
            if ($null -eq $tab) { $bad++; $out.Add("줄 | $name | 읽는 칸이 정해지지 않음"); continue }
            if (-not $script:Have.ContainsKey($name)) { $bad++; $out.Add("줄 | $name | 표 없음"); continue }
            $sel = [System.Collections.Generic.List[string]]::new(); $names = [System.Collections.Generic.List[string]]::new(); $kinds = [System.Collections.Generic.List[string]]::new()
            foreach ($cs in $tab.Cols.Split(' ')) {
                $p = $cs.Split(':')
                if (-not $script:Have[$name].Contains($p[0])) { $bad++; $out.Add("줄 | $name | 칸 없음 · " + $p[0]); continue }
                $sel.Add('t.`' + $p[0] + '`'); $names.Add($p[0]); $kinds.Add($p[1])
            }
            $order = 't.`' + $tab.Order + '`'
            $where = 't.`tenant_id` ' + $mine
            if ($tab.Head) {
                $hp = $tab.Head.Split('.')
                $hx = '(SELECT h.`created_at` FROM `' + $hp[0] + '` h WHERE h.`' + $hp[1] + '` = t.`' + $hp[1] + '`)'
                $sel.Add($hx + ' AS head_at'); $names.Add('head_at'); $kinds.Add('D')
                if ($tab.Order -eq 'head_at') { $order = 'head_at' }
                if (-not $script:Have[$name].Contains('tenant_id')) { $where = 't.`' + $hp[1] + '` IN (SELECT `' + $hp[1] + '` FROM `' + $hp[0] + '` WHERE `tenant_id` ' + $mine + ')' }
            } elseif (-not $script:Have[$name].Contains('tenant_id')) { $bad++; $out.Add("줄 | $name | 회사 칸 없음 — 읽지 않음"); continue }
            if ($Labels -and $tab.Labels) { foreach ($l in $tab.Labels.Split(' ')) { $sel.Add($Lb[$l]); $names.Add($l); $kinds.Add('L') } }
            $rows = $wire.Query('SELECT ' + [string]::Join(', ', $sel) + ' FROM `' + $name + '` t WHERE ' + $where + ' ORDER BY ' + $order + ' DESC LIMIT ' + $RowLimit)
            if ($null -eq $rows) { $bad++; $out.Add("줄 | $name | 못 읽음 · 오류 번호 " + $wire.ErrNo); continue }
            if ($rows.Count -eq 0) { $out.Add("줄 | $name | (0줄)"); continue }
            for ($i = $rows.Count - 1; $i -ge 0; $i--) {
                $cells = [System.Collections.Generic.List[string]]::new()
                for ($k = 0; $k -lt $names.Count; $k++) {
                    $v = $rows[$i][$k]
                    if ($null -eq $v) { $cells.Add($names[$k] + '=NULL'); continue }
                    $show = '기타'
                    switch ($kinds[$k]) {
                        'N' { if ($v -match '\A-?[0-9]{1,20}(\.[0-9]{1,10})?\z') { $show = $v } }
                        'D' { if ($v -match '\A[0-9]{4}-[0-9]{2}-[0-9]{2}( [0-9:.]{8,15})?\z') { $show = $v } }
                        'C' { if ($CodeOk.Contains($v)) { $show = $v } }
                        'L' { if ($v -cmatch $LabelOk) { $show = $v } }
                    }
                    $cells.Add($names[$k] + '=' + $show)
                }
                $out.Add("줄 | $name | " + [string]::Join(' ', $cells))
            }
        }
        if ($null -eq $wire.Query('ROLLBACK')) { $bad++; $out.Add('되돌림 못 함 · 오류 번호 ' + $wire.ErrNo) }
        $code = 0; if ($bad -gt 0) { $code = 14 }
        return @($code, [string]::Join("`r`n", $out))
    } catch {
        # 예외 글에는 사용자 이름이 들어갈 수 있어 갈래 이름만 낸다
        return @(15, ('알 수 없는 실패 · ' + $_.Exception.GetType().Name))
    } finally {
        if ($null -ne $wire) { $wire.Close() }
        if ($null -ne $cfg) { $cfg.Clear() }
    }
}

# ---------------------------------------------------------------------
#  본 흐름
# ---------------------------------------------------------------------
$sha = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($sha -ne $ExpectSha.Trim().ToLowerInvariant()) { Write-Host '[표 읽기] 이 파일 sha256 이 -ExpectSha 와 다름 — 끝'; exit 16 }
if (-not [IO.Directory]::Exists($WorkDir)) { Write-Host '[표 읽기] 신호 폴더 없음 — 끝'; exit 16 }
$di = [IO.DirectoryInfo]::new($WorkDir)
if (($di.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { Write-Host '[표 읽기] 신호 폴더가 이음 폴더 — 끝'; exit 16 }
if (@($di.GetFiles('*.txt')).Count -gt 0) { Write-Host '[표 읽기] 신호 폴더가 비어 있지 않음 — 끝'; exit 16 }

$first = Invoke-Read '' $true
if ($first[0] -ne 0) { Write-Host ('[표 읽기] ' + $first[1]); Write-Atomic 'ended.txt' ('code=' + $first[0] + ' why=start'); exit $first[0] }
Write-Atomic 'ready.txt' ("pid=$PID port=$ExpectPort sha=$sha idle=$IdleMinutes labels=" + [bool]$Labels)
Write-Host '[표 읽기] 떠 있음 — 신호를 기다림'

$begin = [DateTime]::UtcNow; $last = $begin; $why = ''; $served = 0
while ($true) {
    if ([IO.File]::Exists([IO.Path]::Combine($WorkDir, 'end.txt'))) { $why = 'signal'; break }
    $now = [DateTime]::UtcNow
    if (($now - $last).TotalMinutes -ge $IdleMinutes) { $why = 'idle'; break }
    if (($now - $begin).TotalMinutes -ge $MaxMinutes) { $why = 'max'; break }
    $q = @([IO.Directory]::GetFiles($WorkDir, 'q_*.txt') | Sort-Object)
    if ($q.Count -eq 0) { Start-Sleep -Milliseconds 100; continue }
    foreach ($f in $q) {
        $leaf = [IO.Path]::GetFileName($f)
        if ($leaf -cnotmatch '\Aq_([0-9]{6})\.txt\z') { [IO.File]::Delete($f); continue }
        $no = $Matches[1]
        $sig = ''
        if (([IO.FileInfo]::new($f)).Length -le 64) { $sig = [IO.File]::ReadAllText($f).Trim() }
        [IO.File]::Delete($f)
        $res = @(16, '거절 — 정해 둔 시험 ID 와 앞 / 뒤가 아님')
        if ($sig -cmatch '\A(SETUP|T-[0-9]{2}) ([SE])([0-9]{1,2}) ([BA])\z') {
            $t = $Matches[1]; $part = $Matches[2]; $num = [int]$Matches[3]
            if ($StepMax.ContainsKey($t)) {
                $max = $StepMax[$t][0]; if ($part -ceq 'E') { $max = $StepMax[$t][1] }
                if ($num -ge 1 -and $num -le $max) { $res = Invoke-Read $t $false }
            }
        }
        if ($res[0] -eq 16) { $sig = '(거절한 신호)' }
        Write-Atomic ("a_$no.txt") ('code=' + $res[0] + "`r`nsignal=$sig`r`nread_at=" + [DateTime]::UtcNow.ToString('o') + "`r`n" + $res[1] + "`r`n")
        $served++; $last = [DateTime]::UtcNow
    }
}
Write-Atomic 'ended.txt' "code=0 why=$why served=$served"
Write-Host "[표 읽기] 끝 ($why · 읽음 $served)"
exit 0
