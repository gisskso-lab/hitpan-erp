-- DB-159 — 업체 잔액 저장값 다시 셈하기 (20261230 결함 56)
--
-- 무엇이 문제였나
--   판매 · 매입을 확정할 때 업체 잔액(partner_balance)에 두 번 더했다. 한 번은 공급가, 또 한 번은 공급가 + 부가세였다.
--   반품 확정 · 취소는 공급가만 더하고 뺐다.
--
-- 하는 일
--   ① 업체마다 맞는 값 넷을 전표 · 수금 · 지급에서 셈한다. 금액은 모두 공급가 + 부가세다.
--   ② 지금 값과 다른 업체만 앞뒤 값을 활동 기록에 한 줄씩 적는다. 되돌릴 때는 이 앞 값을 다시 넣는다.
--   ③ 그 업체만 고친다(더하지 않고 셈한 값을 넣는다 · 줄이 없으면 만든다). balance · payable 은 계산 칸이라 따라온다.
--
-- 세는 것: 판매 = 확정 명세서 − 확정 판매반품, 매입 = 확정 매입 − 확정 매입반품, 수금 · 지급 = 살아 있는 것(이월에 맞춘 것 포함).
--   이관 자료는 지금 규칙대로 뺀다. 저장값이 이관분을 담지 않는다. 전표가 없어진 업체는 0이 된다.
--   전표 · 수금 · 지급 · 원장은 읽기만 한다.
--
-- 도중에 실패하면 통째로 되돌아가고 다음 시작 때 다시 돈다. 두 번 돌려도 값도 기록 줄 수도 같다.

DROP TEMPORARY TABLE IF EXISTS db159_balance;
CREATE TEMPORARY TABLE db159_balance (
    tenant_id VARCHAR(36) NOT NULL,
    partner_id VARCHAR(36) NOT NULL,
    sales DECIMAL(15,2) NOT NULL DEFAULT 0,
    receipt DECIMAL(15,2) NOT NULL DEFAULT 0,
    purchase DECIMAL(15,2) NOT NULL DEFAULT 0,
    payment DECIMAL(15,2) NOT NULL DEFAULT 0,
    changed TINYINT(1) NOT NULL DEFAULT 0,
    PRIMARY KEY (tenant_id, partner_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

START TRANSACTION;

-- ①
INSERT INTO db159_balance (tenant_id, partner_id, sales, receipt, purchase, payment)
SELECT x.tenant_id, x.partner_id, SUM(x.sales), SUM(x.receipt), SUM(x.purchase), SUM(x.payment)
  FROM (
    SELECT tenant_id, partner_id, 0 AS sales, 0 AS receipt, 0 AS purchase, 0 AS payment
      FROM partner_balance
    UNION ALL
    SELECT tenant_id, partner_id, total_amount + vat_amount, 0, 0, 0
      FROM sales_deliveries
     WHERE status IN ('confirmed', 'invoiced') AND is_deleted = 0 AND COALESCE(source_type, '') <> 'migration'
    UNION ALL
    SELECT tenant_id, partner_id, -(total_amount + vat_amount), 0, 0, 0
      FROM sales_returns
     WHERE status = 'confirmed' AND is_deleted = 0
    UNION ALL
    SELECT tenant_id, partner_id, 0, amount, 0, 0
      FROM collections
     WHERE is_active = 1 AND COALESCE(source_type, '') <> 'migration'
    UNION ALL
    SELECT tenant_id, partner_id, 0, 0, total_amount + vat_amount, 0
      FROM purchase_receipts
     WHERE status = 'confirmed' AND COALESCE(source_type, '') <> 'migration'
    UNION ALL
    SELECT tenant_id, partner_id, 0, 0, -(total_amount + vat_amount), 0
      FROM purchase_returns
     WHERE status = 'confirmed' AND is_deleted = 0
    UNION ALL
    SELECT tenant_id, partner_id, 0, 0, 0, amount
      FROM payments
     WHERE is_active = 1 AND COALESCE(source_type, '') <> 'migration'
  ) x
 GROUP BY x.tenant_id, x.partner_id;

UPDATE db159_balance n
  LEFT JOIN partner_balance b ON b.tenant_id = n.tenant_id AND b.partner_id = n.partner_id
   SET n.changed = 1
 WHERE COALESCE(b.total_sales, 0) <> n.sales OR COALESCE(b.total_receipt, 0) <> n.receipt
    OR COALESCE(b.total_purchase, 0) <> n.purchase OR COALESCE(b.total_payment, 0) <> n.payment;

-- ②
INSERT INTO audit_trail
    (log_id, tenant_id, user_id, action_type, entity_type, entity_id, before_value, after_value, reason, created_at)
SELECT UUID(), n.tenant_id, NULL, 'db159_balance_recalc', 'partner_balance', n.partner_id,
       JSON_OBJECT('total_sales', COALESCE(b.total_sales, 0), 'total_receipt', COALESCE(b.total_receipt, 0),
                   'total_purchase', COALESCE(b.total_purchase, 0), 'total_payment', COALESCE(b.total_payment, 0)),
       JSON_OBJECT('total_sales', n.sales, 'total_receipt', n.receipt,
                   'total_purchase', n.purchase, 'total_payment', n.payment),
       '업체 잔액을 전표에서 다시 셈함(업데이트)', NOW(6)
  FROM db159_balance n
  LEFT JOIN partner_balance b ON b.tenant_id = n.tenant_id AND b.partner_id = n.partner_id
 WHERE n.changed = 1;

-- ③
INSERT INTO partner_balance
    (balance_id, tenant_id, partner_id, total_sales, total_receipt, total_purchase, total_payment, last_updated_at)
SELECT UUID(), n.tenant_id, n.partner_id, n.sales, n.receipt, n.purchase, n.payment, NOW(6)
  FROM db159_balance n
 WHERE n.changed = 1
ON DUPLICATE KEY UPDATE
    total_sales = VALUES(total_sales),
    total_receipt = VALUES(total_receipt),
    total_purchase = VALUES(total_purchase),
    total_payment = VALUES(total_payment),
    last_updated_at = VALUES(last_updated_at);

COMMIT;

DROP TEMPORARY TABLE IF EXISTS db159_balance;
