SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B00] 세션 열기 — 걸음 4 전(B01) 바로 앞에 한 번. 자리표를 바꾸는 곳은 바로 아래 한 줄뿐이다.
SET @co = '{시험회사}';
SET @conn0 = CONNECTION_ID(), @prev_blk = 0, @ls_prev = NULL, @t_prev = NULL, @lic_prev = NULL, @ls_cur = NULL, @t_cur = NULL, @lic_cur = NULL;
SET SESSION group_concat_max_len = 1048576;
SELECT
  (@@session.transaction_read_only = 1) AS b00_read_only,
  (@@version LIKE '8.%') AS b00_mysql8,
  (@@version_comment NOT LIKE '%MariaDB%') AS b00_not_mariadb,
  (@@character_set_client = 'utf8mb4' AND @@character_set_connection = 'utf8mb4' AND @@character_set_results = 'utf8mb4') AS b00_utf8mb4,
  (DATABASE() = 'hitpan_backoffice') AS b00_db_name,
  (CHAR_LENGTH(@co) > 0 AND @co <> CONCAT('{', '시험', '회사', '}')) AS b00_co_replaced,
  (@@session.group_concat_max_len >= 1048576) AS b00_gc_len_ok;
SELECT
  COUNT(CASE WHEN TABLE_NAME = 'landing_signups' AND COLUMN_NAME IN ('signup_id', 'company_name', 'email', 'desired_domain', 'agree_terms', 'agree_privacy', 'status', 'tenant_id') THEN 1 END) AS b00_ls_cols_expect8,
  COUNT(CASE WHEN TABLE_NAME = 'tenants' AND COLUMN_NAME IN ('tenant_id', 'company_name', 'domain_alias', 'status', 'license_key_hash', 'owner_account_id') THEN 1 END) AS b00_t_cols_expect6,
  COUNT(CASE WHEN TABLE_NAME = 'bo_email_send_history' AND COLUMN_NAME IN ('to_email', 'result') THEN 1 END) AS b00_m_cols_expect2,
  COUNT(CASE WHEN TABLE_NAME = 'serial_verify_attempts' AND COLUMN_NAME IN ('tenant_id', 'result') THEN 1 END) AS b00_v_cols_expect2,
  COUNT(CASE WHEN TABLE_NAME = 'tenants' AND (COLUMN_NAME LIKE '%plain%' OR COLUMN_NAME LIKE '%passw%' OR COLUMN_NAME LIKE '%pwd%') THEN 1 END) AS b00_t_pw_plain_cols_expect0,
  COUNT(CASE WHEN ((TABLE_NAME = 'landing_signups' AND COLUMN_NAME IN ('company_name', 'email', 'desired_domain')) OR (TABLE_NAME = 'tenants' AND COLUMN_NAME IN ('company_name', 'domain_alias')) OR (TABLE_NAME = 'bo_email_send_history' AND COLUMN_NAME = 'to_email')) AND COLLATION_NAME = 'utf8mb4_unicode_ci' THEN 1 END) AS b00_text_cols_unicode_ci_expect6
  FROM information_schema.COLUMNS
 WHERE TABLE_SCHEMA = DATABASE();
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B01] 걸음 4 전 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b01_same_session,
  (@co IS NOT NULL) AS b01_co_held,
  (@@session.transaction_read_only = 1) AS b01_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b01_gc_len_ok,
  (@prev_blk = 0) AS b01_prev_blk_ok,
  ls.n AS b01_ls_n, ls.n_submitted AS b01_ls_submitted, ls.n_approved AS b01_ls_approved, ls.n_agree2 AS b01_ls_agree2, ls.n_tid AS b01_ls_tid_notnull, ls.n_tid_linked AS b01_ls_tid_linked,
  t.n AS b01_t_n, t.n_pending AS b01_t_pending, t.n_active AS b01_t_active, t.n_dom_match AS b01_t_dom_match, t.n_lic_filled AS b01_t_lic_filled, t.n_owner_set AS b01_t_owner_set,
  m.n AS b01_m_n, m.n_sent AS b01_m_sent,
  v.n AS b01_v_n, v.n_bootstrap AS b01_v_bootstrap, v.n_success AS b01_v_success, v.n_other AS b01_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b01_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b01_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b01_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 1;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B02] 걸음 4 후 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b02_same_session,
  (@co IS NOT NULL) AS b02_co_held,
  (@@session.transaction_read_only = 1) AS b02_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b02_gc_len_ok,
  (@prev_blk = 1) AS b02_prev_blk_ok,
  ls.n AS b02_ls_n, ls.n_submitted AS b02_ls_submitted, ls.n_approved AS b02_ls_approved, ls.n_agree2 AS b02_ls_agree2, ls.n_tid AS b02_ls_tid_notnull, ls.n_tid_linked AS b02_ls_tid_linked,
  t.n AS b02_t_n, t.n_pending AS b02_t_pending, t.n_active AS b02_t_active, t.n_dom_match AS b02_t_dom_match, t.n_lic_filled AS b02_t_lic_filled, t.n_owner_set AS b02_t_owner_set,
  m.n AS b02_m_n, m.n_sent AS b02_m_sent,
  v.n AS b02_v_n, v.n_bootstrap AS b02_v_bootstrap, v.n_success AS b02_v_success, v.n_other AS b02_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b02_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b02_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b02_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 2;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B03] 걸음 5 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b03_same_session,
  (@co IS NOT NULL) AS b03_co_held,
  (@@session.transaction_read_only = 1) AS b03_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b03_gc_len_ok,
  (@prev_blk = 2) AS b03_prev_blk_ok,
  ls.n AS b03_ls_n, ls.n_submitted AS b03_ls_submitted, ls.n_approved AS b03_ls_approved, ls.n_agree2 AS b03_ls_agree2, ls.n_tid AS b03_ls_tid_notnull, ls.n_tid_linked AS b03_ls_tid_linked,
  t.n AS b03_t_n, t.n_pending AS b03_t_pending, t.n_active AS b03_t_active, t.n_dom_match AS b03_t_dom_match, t.n_lic_filled AS b03_t_lic_filled, t.n_owner_set AS b03_t_owner_set,
  m.n AS b03_m_n, m.n_sent AS b03_m_sent,
  v.n AS b03_v_n, v.n_bootstrap AS b03_v_bootstrap, v.n_success AS b03_v_success, v.n_other AS b03_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b03_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b03_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b03_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 3;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B04] 예-1 뒤 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b04_same_session,
  (@co IS NOT NULL) AS b04_co_held,
  (@@session.transaction_read_only = 1) AS b04_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b04_gc_len_ok,
  (@prev_blk = 3) AS b04_prev_blk_ok,
  ls.n AS b04_ls_n, ls.n_submitted AS b04_ls_submitted, ls.n_approved AS b04_ls_approved, ls.n_agree2 AS b04_ls_agree2, ls.n_tid AS b04_ls_tid_notnull, ls.n_tid_linked AS b04_ls_tid_linked,
  t.n AS b04_t_n, t.n_pending AS b04_t_pending, t.n_active AS b04_t_active, t.n_dom_match AS b04_t_dom_match, t.n_lic_filled AS b04_t_lic_filled, t.n_owner_set AS b04_t_owner_set,
  m.n AS b04_m_n, m.n_sent AS b04_m_sent,
  v.n AS b04_v_n, v.n_bootstrap AS b04_v_bootstrap, v.n_success AS b04_v_success, v.n_other AS b04_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b04_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b04_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b04_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 4;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B05] 걸음 6 전 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b05_same_session,
  (@co IS NOT NULL) AS b05_co_held,
  (@@session.transaction_read_only = 1) AS b05_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b05_gc_len_ok,
  (@prev_blk = 4) AS b05_prev_blk_ok,
  ls.n AS b05_ls_n, ls.n_submitted AS b05_ls_submitted, ls.n_approved AS b05_ls_approved, ls.n_agree2 AS b05_ls_agree2, ls.n_tid AS b05_ls_tid_notnull, ls.n_tid_linked AS b05_ls_tid_linked,
  t.n AS b05_t_n, t.n_pending AS b05_t_pending, t.n_active AS b05_t_active, t.n_dom_match AS b05_t_dom_match, t.n_lic_filled AS b05_t_lic_filled, t.n_owner_set AS b05_t_owner_set,
  m.n AS b05_m_n, m.n_sent AS b05_m_sent,
  v.n AS b05_v_n, v.n_bootstrap AS b05_v_bootstrap, v.n_success AS b05_v_success, v.n_other AS b05_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b05_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b05_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b05_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 5;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B06] 걸음 6 후 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b06_same_session,
  (@co IS NOT NULL) AS b06_co_held,
  (@@session.transaction_read_only = 1) AS b06_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b06_gc_len_ok,
  (@prev_blk = 5) AS b06_prev_blk_ok,
  ls.n AS b06_ls_n, ls.n_submitted AS b06_ls_submitted, ls.n_approved AS b06_ls_approved, ls.n_agree2 AS b06_ls_agree2, ls.n_tid AS b06_ls_tid_notnull, ls.n_tid_linked AS b06_ls_tid_linked,
  t.n AS b06_t_n, t.n_pending AS b06_t_pending, t.n_active AS b06_t_active, t.n_dom_match AS b06_t_dom_match, t.n_lic_filled AS b06_t_lic_filled, t.n_owner_set AS b06_t_owner_set,
  m.n AS b06_m_n, m.n_sent AS b06_m_sent,
  v.n AS b06_v_n, v.n_bootstrap AS b06_v_bootstrap, v.n_success AS b06_v_success, v.n_other AS b06_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b06_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b06_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b06_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 6;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B07] 걸음 7 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b07_same_session,
  (@co IS NOT NULL) AS b07_co_held,
  (@@session.transaction_read_only = 1) AS b07_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b07_gc_len_ok,
  (@prev_blk = 6) AS b07_prev_blk_ok,
  ls.n AS b07_ls_n, ls.n_submitted AS b07_ls_submitted, ls.n_approved AS b07_ls_approved, ls.n_agree2 AS b07_ls_agree2, ls.n_tid AS b07_ls_tid_notnull, ls.n_tid_linked AS b07_ls_tid_linked,
  t.n AS b07_t_n, t.n_pending AS b07_t_pending, t.n_active AS b07_t_active, t.n_dom_match AS b07_t_dom_match, t.n_lic_filled AS b07_t_lic_filled, t.n_owner_set AS b07_t_owner_set,
  m.n AS b07_m_n, m.n_sent AS b07_m_sent,
  v.n AS b07_v_n, v.n_bootstrap AS b07_v_bootstrap, v.n_success AS b07_v_success, v.n_other AS b07_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b07_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b07_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b07_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 7;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B08] 예-7 전 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b08_same_session,
  (@co IS NOT NULL) AS b08_co_held,
  (@@session.transaction_read_only = 1) AS b08_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b08_gc_len_ok,
  (@prev_blk = 7) AS b08_prev_blk_ok,
  ls.n AS b08_ls_n, ls.n_submitted AS b08_ls_submitted, ls.n_approved AS b08_ls_approved, ls.n_agree2 AS b08_ls_agree2, ls.n_tid AS b08_ls_tid_notnull, ls.n_tid_linked AS b08_ls_tid_linked,
  t.n AS b08_t_n, t.n_pending AS b08_t_pending, t.n_active AS b08_t_active, t.n_dom_match AS b08_t_dom_match, t.n_lic_filled AS b08_t_lic_filled, t.n_owner_set AS b08_t_owner_set,
  m.n AS b08_m_n, m.n_sent AS b08_m_sent,
  v.n AS b08_v_n, v.n_bootstrap AS b08_v_bootstrap, v.n_success AS b08_v_success, v.n_other AS b08_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b08_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b08_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b08_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 8;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B09] 예-7 후 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b09_same_session,
  (@co IS NOT NULL) AS b09_co_held,
  (@@session.transaction_read_only = 1) AS b09_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b09_gc_len_ok,
  (@prev_blk = 8) AS b09_prev_blk_ok,
  ls.n AS b09_ls_n, ls.n_submitted AS b09_ls_submitted, ls.n_approved AS b09_ls_approved, ls.n_agree2 AS b09_ls_agree2, ls.n_tid AS b09_ls_tid_notnull, ls.n_tid_linked AS b09_ls_tid_linked,
  t.n AS b09_t_n, t.n_pending AS b09_t_pending, t.n_active AS b09_t_active, t.n_dom_match AS b09_t_dom_match, t.n_lic_filled AS b09_t_lic_filled, t.n_owner_set AS b09_t_owner_set,
  m.n AS b09_m_n, m.n_sent AS b09_m_sent,
  v.n AS b09_v_n, v.n_bootstrap AS b09_v_bootstrap, v.n_success AS b09_v_success, v.n_other AS b09_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b09_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b09_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b09_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 9;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B10] 걸음 9 뒤 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b10_same_session,
  (@co IS NOT NULL) AS b10_co_held,
  (@@session.transaction_read_only = 1) AS b10_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b10_gc_len_ok,
  (@prev_blk = 9) AS b10_prev_blk_ok,
  ls.n AS b10_ls_n, ls.n_submitted AS b10_ls_submitted, ls.n_approved AS b10_ls_approved, ls.n_agree2 AS b10_ls_agree2, ls.n_tid AS b10_ls_tid_notnull, ls.n_tid_linked AS b10_ls_tid_linked,
  t.n AS b10_t_n, t.n_pending AS b10_t_pending, t.n_active AS b10_t_active, t.n_dom_match AS b10_t_dom_match, t.n_lic_filled AS b10_t_lic_filled, t.n_owner_set AS b10_t_owner_set,
  m.n AS b10_m_n, m.n_sent AS b10_m_sent,
  v.n AS b10_v_n, v.n_bootstrap AS b10_v_bootstrap, v.n_success AS b10_v_success, v.n_other AS b10_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b10_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b10_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b10_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 10;
ROLLBACK;

SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B11] 걸음 15 — 이 블록만 붙여 넣는다 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
SELECT SHA2(COALESCE(GROUP_CONCAT(signup_id ORDER BY signup_id SEPARATOR ','), ''), 256)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @ls_cur;
SELECT SHA2(COALESCE(GROUP_CONCAT(tenant_id ORDER BY tenant_id SEPARATOR ','), ''), 256),
       SHA2(COALESCE(GROUP_CONCAT(CONCAT(tenant_id, ':', license_key_hash) ORDER BY tenant_id SEPARATOR ','), ''), 256)
  FROM tenants
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @t_cur, @lic_cur;
SELECT
  (CONNECTION_ID() = @conn0) AS b11_same_session,
  (@co IS NOT NULL) AS b11_co_held,
  (@@session.transaction_read_only = 1) AS b11_read_only,
  (@@session.group_concat_max_len >= 1048576) AS b11_gc_len_ok,
  (@prev_blk = 10) AS b11_prev_blk_ok,
  ls.n AS b11_ls_n, ls.n_submitted AS b11_ls_submitted, ls.n_approved AS b11_ls_approved, ls.n_agree2 AS b11_ls_agree2, ls.n_tid AS b11_ls_tid_notnull, ls.n_tid_linked AS b11_ls_tid_linked,
  t.n AS b11_t_n, t.n_pending AS b11_t_pending, t.n_active AS b11_t_active, t.n_dom_match AS b11_t_dom_match, t.n_lic_filled AS b11_t_lic_filled, t.n_owner_set AS b11_t_owner_set,
  m.n AS b11_m_n, m.n_sent AS b11_m_sent,
  v.n AS b11_v_n, v.n_bootstrap AS b11_v_bootstrap, v.n_success AS b11_v_success, v.n_other AS b11_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS b11_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS b11_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS b11_t_lic_same_prev
  FROM
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'submitted' THEN 1 END) AS n_submitted,
          COUNT(CASE WHEN status = 'approved' THEN 1 END) AS n_approved,
          COUNT(CASE WHEN agree_terms = 1 AND agree_privacy = 1 THEN 1 END) AS n_agree2,
          COUNT(CASE WHEN tenant_id IS NOT NULL THEN 1 END) AS n_tid,
          COUNT(CASE WHEN tenant_id IN (SELECT t2.tenant_id FROM tenants t2 WHERE t2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_tid_linked
     FROM landing_signups
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS ls
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN status = 'pending' THEN 1 END) AS n_pending,
          COUNT(CASE WHEN status = 'active' THEN 1 END) AS n_active,
          COUNT(CASE WHEN domain_alias IN (SELECT l2.desired_domain FROM landing_signups l2 WHERE l2.company_name = @co COLLATE utf8mb4_unicode_ci) THEN 1 END) AS n_dom_match,
          COUNT(CASE WHEN license_key_hash IS NOT NULL AND license_key_hash <> '' THEN 1 END) AS n_lic_filled,
          COUNT(CASE WHEN owner_account_id IS NOT NULL AND owner_account_id <> '' THEN 1 END) AS n_owner_set
     FROM tenants
    WHERE company_name = @co COLLATE utf8mb4_unicode_ci) AS t
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'sent' THEN 1 END) AS n_sent
     FROM bo_email_send_history
    WHERE to_email IN (SELECT l3.email FROM landing_signups l3 WHERE l3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS m
  CROSS JOIN
  (SELECT COUNT(*) AS n,
          COUNT(CASE WHEN result = 'installer-bootstrap' THEN 1 END) AS n_bootstrap,
          COUNT(CASE WHEN result = 'success' THEN 1 END) AS n_success,
          COUNT(CASE WHEN result NOT IN ('installer-bootstrap', 'success') THEN 1 END) AS n_other
     FROM serial_verify_attempts
    WHERE tenant_id IN (SELECT t3.tenant_id FROM tenants t3 WHERE t3.company_name = @co COLLATE utf8mb4_unicode_ci)) AS v;
SELECT
  COUNT(CASE WHEN TABLE_NAME = 'landing_signups' AND COLUMN_NAME IN ('signup_id', 'company_name', 'email', 'desired_domain', 'agree_terms', 'agree_privacy', 'status', 'tenant_id') THEN 1 END) AS b11_ls_cols_expect8,
  COUNT(CASE WHEN TABLE_NAME = 'tenants' AND COLUMN_NAME IN ('tenant_id', 'company_name', 'domain_alias', 'status', 'license_key_hash', 'owner_account_id') THEN 1 END) AS b11_t_cols_expect6,
  COUNT(CASE WHEN TABLE_NAME = 'bo_email_send_history' AND COLUMN_NAME IN ('to_email', 'result') THEN 1 END) AS b11_m_cols_expect2,
  COUNT(CASE WHEN TABLE_NAME = 'serial_verify_attempts' AND COLUMN_NAME IN ('tenant_id', 'result') THEN 1 END) AS b11_v_cols_expect2,
  COUNT(CASE WHEN TABLE_NAME = 'tenants' AND (COLUMN_NAME LIKE '%plain%' OR COLUMN_NAME LIKE '%passw%' OR COLUMN_NAME LIKE '%pwd%') THEN 1 END) AS b11_t_pw_plain_cols_expect0,
  COUNT(CASE WHEN ((TABLE_NAME = 'landing_signups' AND COLUMN_NAME IN ('company_name', 'email', 'desired_domain')) OR (TABLE_NAME = 'tenants' AND COLUMN_NAME IN ('company_name', 'domain_alias')) OR (TABLE_NAME = 'bo_email_send_history' AND COLUMN_NAME = 'to_email')) AND COLLATION_NAME = 'utf8mb4_unicode_ci' THEN 1 END) AS b11_text_cols_unicode_ci_expect6
  FROM information_schema.COLUMNS
 WHERE TABLE_SCHEMA = DATABASE();
SET @ls_prev = @ls_cur, @t_prev = @t_cur, @lic_prev = @lic_cur, @prev_blk = 11;
ROLLBACK;
