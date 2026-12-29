-- DB-158 — 월 집계의 수금 · 지급 채우기 (20261229 결함 61)
--
-- 무엇이 문제였나
--   수금 · 지급을 등록해도 월 집계(monthly_summary)의 두 칸에 더하는 곳이 없어 늘 0이었다.
--   월마감도 그 0을 저장했다.
--
-- 하는 일
--   ① 월 집계에서 수금 · 지급이 달라질 달만 앞뒤 값을 활동 기록에 적는다.
--   ② 그 달을 살아 있는 수금 · 지급의 합으로 고친다(절대값 · 달 줄이 없으면 만든다).
--   ③ 마감한 달 가운데 수금 · 지급이 둘 다 0이고 새 값이 0이 아닌 줄만 앞뒤 값을 적는다.
--   ④ 그 줄만 채운다. 매출 · 매입 저장값은 건드리지 않는다.
--
-- 세는 것: is_active = 1 이고 이관이 아닌 것. 이관 수금 · 지급은 업체 잔액에도 안 들어가 있고 삭제도 막혀 있다.
--   지급은 종류를 가리지 않는다(매입 지급 · 이월 지급). 등록할 때 더하는 범위와 같아야 삭제가 맞게 빠진다.
--
-- 도중에 실패하면 통째로 되돌아가고 다음 시작 때 다시 돈다. 두 번 돌려도 값도 기록 줄 수도 같다.

DROP TEMPORARY TABLE IF EXISTS db158_money;
CREATE TEMPORARY TABLE db158_money (
    tenant_id VARCHAR(36) NOT NULL,
    ym CHAR(6) NOT NULL,
    receipt DECIMAL(15,2) NOT NULL DEFAULT 0,
    payment DECIMAL(15,2) NOT NULL DEFAULT 0,
    changed TINYINT(1) NOT NULL DEFAULT 0,
    PRIMARY KEY (tenant_id, ym)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

START TRANSACTION;

INSERT INTO db158_money (tenant_id, ym, receipt, payment)
SELECT x.tenant_id, x.ym, SUM(x.receipt), SUM(x.payment)
  FROM (
    SELECT tenant_id, DATE_FORMAT(collection_date, '%Y%m') AS ym, amount AS receipt, 0 AS payment
      FROM collections
     WHERE is_active = 1 AND COALESCE(source_type, '') <> 'migration'
    UNION ALL
    SELECT tenant_id, DATE_FORMAT(payment_date, '%Y%m'), 0, amount
      FROM payments
     WHERE is_active = 1 AND COALESCE(source_type, '') <> 'migration'
    UNION ALL
    SELECT tenant_id, `year_month`, 0, 0
      FROM monthly_summary
     WHERE total_receipt <> 0 OR total_payment <> 0
  ) x
 GROUP BY x.tenant_id, x.ym;

UPDATE db158_money m
  LEFT JOIN monthly_summary s ON s.tenant_id = m.tenant_id AND s.`year_month` = m.ym
   SET m.changed = 1
 WHERE COALESCE(s.total_receipt, 0) <> m.receipt OR COALESCE(s.total_payment, 0) <> m.payment;

-- ①
INSERT INTO audit_trail
    (log_id, tenant_id, user_id, action_type, entity_type, entity_id, before_value, after_value, reason, created_at)
SELECT UUID(), m.tenant_id, NULL, 'db158_receipt_backfill', 'monthly_summary', m.ym,
       JSON_OBJECT('total_receipt', COALESCE(s.total_receipt, 0), 'total_payment', COALESCE(s.total_payment, 0)),
       JSON_OBJECT('total_receipt', m.receipt, 'total_payment', m.payment),
       '수금 · 지급 월 집계 채움(업데이트)', NOW(6)
  FROM db158_money m
  LEFT JOIN monthly_summary s ON s.tenant_id = m.tenant_id AND s.`year_month` = m.ym
 WHERE m.changed = 1;

-- ②
INSERT INTO monthly_summary (summary_id, tenant_id, `year_month`, total_receipt, total_payment, last_updated_at)
SELECT UUID(), m.tenant_id, m.ym, m.receipt, m.payment, NOW(6)
  FROM db158_money m
 WHERE m.changed = 1
ON DUPLICATE KEY UPDATE
    total_receipt = VALUES(total_receipt),
    total_payment = VALUES(total_payment),
    last_updated_at = VALUES(last_updated_at);

-- ③
INSERT INTO audit_trail
    (log_id, tenant_id, user_id, action_type, entity_type, entity_id, before_value, after_value, reason, created_at)
SELECT UUID(), c.tenant_id, NULL, 'db158_receipt_backfill', 'monthly_closing', c.`year_month`,
       JSON_OBJECT('receipt_amount', c.receipt_amount, 'payment_amount', c.payment_amount),
       JSON_OBJECT('receipt_amount', m.receipt, 'payment_amount', m.payment),
       '수금 · 지급 월 집계 채움(업데이트)', NOW(6)
  FROM monthly_closing c
  JOIN db158_money m ON m.tenant_id = c.tenant_id AND m.ym = c.`year_month`
 WHERE c.status = 'closed' AND c.receipt_amount = 0 AND c.payment_amount = 0
   AND (m.receipt <> 0 OR m.payment <> 0);

-- ④
UPDATE monthly_closing c
  JOIN db158_money m ON m.tenant_id = c.tenant_id AND m.ym = c.`year_month`
   SET c.receipt_amount = m.receipt, c.payment_amount = m.payment
 WHERE c.status = 'closed' AND c.receipt_amount = 0 AND c.payment_amount = 0
   AND (m.receipt <> 0 OR m.payment <> 0);

COMMIT;

DROP TEMPORARY TABLE IF EXISTS db158_money;
