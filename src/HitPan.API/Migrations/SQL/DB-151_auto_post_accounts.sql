-- DB-151 — 자동 분개가 쓰는 계정 채우기 (20261229 결함 47 · 48 · 51)
--
-- 넣는 것
--   · 새 계정 넷: 13400 가지급금 · 15000 제품 · 25700 가수금 · 95900 재고자산감모손실
--   · 자동 분개가 쓰는 나머지 계정 — 고객이 이미 지운 것이 있으면 되살린다.
--     없으면 journal_lines → accounts 외래키(fk_jl_account)에 걸려 확정이 통째로 실패한다.
--
-- 안 하는 것
--   · 이미 있는 계정은 이름을 바꿨든 꺼 뒀든 건드리지 않는다(UPDATE 없음 · NOT EXISTS).
--     꺼진 계정에도 장부는 적힌다. 외래키는 줄이 있는지만 본다.
--
-- 두 번 돌려도 같다. 회사 목록은 DB-112 와 같은 꼴로 잡는다(고객 PC 의 tenants 는 빈 표라 그것만 보면 0건이 된다).
-- 이 목록은 AutoJournalHelper.AutoPostedAccountCodes 와 같다(시험 AutoPostAccountSeedGateTests 가 견준다).
-- 새로 설치하는 회사의 계정은 CompanyBootstrapProvisioner 가 넣는다.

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
    SELECT '10100' AS account_code, '현금' AS account_name, 'asset' AS account_type, '10000' AS parent_code, 101 AS sort_order
    UNION ALL SELECT '10300', '보통예금', 'asset', '10000', 103
    UNION ALL SELECT '10800', '외상매출금', 'asset', '10000', 108
    UNION ALL SELECT '13400', '가지급금', 'asset', '13000', 134
    UNION ALL SELECT '14600', '원재료', 'asset', '14000', 146
    UNION ALL SELECT '15000', '제품', 'asset', '14000', 150
    UNION ALL SELECT '16900', '재공품', 'asset', '16000', 169
    UNION ALL SELECT '17600', '부가세대급금', 'asset', '17000', 176
    UNION ALL SELECT '23200', '외상매입금', 'liability', '23000', 232
    UNION ALL SELECT '25300', '미지급금', 'liability', '25000', 253
    UNION ALL SELECT '25400', '예수금', 'liability', '25000', 254
    UNION ALL SELECT '25500', '부가세예수금', 'liability', '25000', 255
    UNION ALL SELECT '25700', '가수금', 'liability', '25000', 257
    UNION ALL SELECT '40100', '상품매출', 'revenue', '40000', 401
    UNION ALL SELECT '50100', '상품매입', 'expense', '50000', 501
    UNION ALL SELECT '80100', '급여', 'expense', '80000', 801
    UNION ALL SELECT '81100', '복리후생비', 'expense', '81000', 811
    UNION ALL SELECT '81200', '여비교통비', 'expense', '81000', 812
    UNION ALL SELECT '81300', '접대비', 'expense', '81000', 813
    UNION ALL SELECT '81400', '통신비', 'expense', '81000', 814
    UNION ALL SELECT '82500', '소모품비', 'expense', '81000', 825
    UNION ALL SELECT '84100', '잡비', 'expense', '81000', 841
    UNION ALL SELECT '95900', '재고자산감모손실', 'expense', '95000', 959
) t
WHERE tn.tenant_id IS NOT NULL
  AND tn.tenant_id <> ''
  AND NOT EXISTS (
      SELECT 1 FROM accounts a
       WHERE a.tenant_id = tn.tenant_id
         AND a.account_code = t.account_code
  );
