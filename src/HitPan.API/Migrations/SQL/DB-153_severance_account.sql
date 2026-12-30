-- DB-153 — 퇴직급여 계정 채우기 (20261230 결함 65)
--
-- 넣는 것
--   · 80600 퇴직급여(비용). 확정한 퇴직금을 회계장부에 적을 때 쓴다.
--
-- 안 하는 것
--   · 80600 번호를 이미 쓰는 회사는 이름도 종류도 건드리지 않는다. 그런 회사는 활동 기록에 한 줄만 남긴다.
--     종류가 비용이 아니면 퇴직금 확정이 까닭을 보이고 멈춘다(PayrollService).
--
-- 두 번 돌려도 같다. 회사 목록은 DB-151 과 같은 꼴로 잡는다.
-- 번호가 158 · 159 보다 작아도 된다. 적용기는 안 한 번호만 번호 순서로 돌고, 이 파일은 뒤 번호가 고친 것을 안 본다.
-- 새로 설치하는 회사의 계정은 CompanyBootstrapProvisioner 가 넣는다.

INSERT INTO audit_trail
    (log_id, tenant_id, user_id, action_type, entity_type, entity_id, before_value, after_value, reason, created_at)
SELECT UUID(), a.tenant_id, NULL, 'db153_account_kept', 'accounts', a.account_code,
       JSON_OBJECT('account_name', a.account_name, 'account_type', a.account_type), NULL,
       '80600 번호를 이미 다른 계정으로 쓰고 있어 그대로 둠(업데이트)', NOW(6)
  FROM accounts a
 WHERE a.account_code = '80600'
   AND (a.account_name <> '퇴직급여' OR a.account_type <> 'expense')
   AND NOT EXISTS (
       SELECT 1 FROM audit_trail t
        WHERE t.tenant_id = a.tenant_id AND t.action_type = 'db153_account_kept'
   );

INSERT INTO accounts
    (account_code, tenant_id, account_name, account_type, parent_code, is_active, sort_order, created_at)
SELECT
    t.account_code,
    tn.tenant_id,
    t.account_name,
    t.account_type,
    t.parent_code,
    1,
    t.sort_order,
    NOW(6)
FROM (
    SELECT tenant_id FROM local_subscription
    UNION
    SELECT tenant_id FROM users
    UNION
    SELECT tenant_id FROM accounts
    UNION
    SELECT tenant_id FROM tenants WHERE status IN ('active', 'trial', 'suspended')
) tn
CROSS JOIN (
    SELECT '80600' AS account_code, '퇴직급여' AS account_name, 'expense' AS account_type, '80000' AS parent_code, 806 AS sort_order
) t
WHERE tn.tenant_id IS NOT NULL
  AND tn.tenant_id <> ''
  AND NOT EXISTS (
      SELECT 1 FROM accounts a
       WHERE a.tenant_id = tn.tenant_id
         AND a.account_code = t.account_code
  );
