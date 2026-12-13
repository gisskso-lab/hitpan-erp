SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B00] 세션 열기 — 걸음 4 전(B01) 바로 앞에 한 번. 자리표를 바꾸는 곳은 바로 아래 한 줄뿐이다.
SET @co = '시험갑';
SET @conn0 = CONNECTION_ID(), @prev_blk = 0, @ls_prev = NULL, @t_prev = NULL, @lic_prev = NULL, @ls_cur = NULL, @t_cur = NULL, @lic_cur = NULL;
SET SESSION group_concat_max_len = 1048576;
SELECT
  (@@session.transaction_read_only = 1) AS b00_read_only,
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
-- [B00X] B00 덧 — R 바로 뒤 · BB 앞 · 한 번 · @v3_cut 쥠 · 결과 = COUNT · 1(참) / 0(거짓) / 시간대 글
SET @v3_cut = UTC_TIMESTAMP(6);
SELECT
  (CONNECTION_ID() = @conn0) AS b00x_same_session,
  (@@session.transaction_read_only = 1) AS b00x_read_only,
  (@v3_cut IS NOT NULL) AS b00x_cut_held,
  @@session.time_zone AS b00x_tz_session,
  @@global.time_zone AS b00x_tz_global,
  @@system_time_zone AS b00x_tz_system,
  TIMESTAMPDIFF(SECOND, UTC_TIMESTAMP(), NOW()) AS b00x_now_minus_utc_s;
SELECT
  COUNT(CASE WHEN TABLE_NAME = 'bo_email_send_history' AND COLUMN_NAME IN ('to_email', 'result', 'reason_code', 'sent_at', 'caller') THEN 1 END) AS b00x_m_cols_expect5,
  COUNT(CASE WHEN TABLE_NAME = 'landing_signups' AND COLUMN_NAME IN ('company_name', 'email', 'submitted_at') THEN 1 END) AS b00x_ls_cols_expect3,
  COUNT(CASE WHEN TABLE_NAME = 'bo_email_send_history' AND COLUMN_NAME = 'sent_at' AND DATA_TYPE = 'datetime' THEN 1 END) AS b00x_sent_at_datetime_expect1,
  COUNT(CASE WHEN TABLE_NAME = 'landing_signups' AND COLUMN_NAME = 'submitted_at' AND DATA_TYPE = 'datetime' THEN 1 END) AS b00x_submitted_at_datetime_expect1,
  COUNT(CASE WHEN TABLE_NAME = 'serial_verify_attempts' AND COLUMN_NAME = 'attempted_at' AND DATA_TYPE = 'datetime' THEN 1 END) AS b00x_attempted_at_datetime_expect1
  FROM information_schema.COLUMNS
 WHERE TABLE_SCHEMA = DATABASE();
ROLLBACK;
SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [BB] try2 바탕 — B00X 뒤 · B05 바로 앞 · @prev_blk 를 4 로 둠 · 결과 = COUNT · 1(참) / 0(거짓) / NULL(미관찰)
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
  (CONNECTION_ID() = @conn0) AS bb_same_session,
  (@co IS NOT NULL) AS bb_co_held,
  (@@session.transaction_read_only = 1) AS bb_read_only,
  (@@session.group_concat_max_len >= 1048576) AS bb_gc_len_ok,
  (@prev_blk = 0) AS bb_prev_blk_ok,
  ls.n AS bb_ls_n, ls.n_submitted AS bb_ls_submitted, ls.n_approved AS bb_ls_approved, ls.n_agree2 AS bb_ls_agree2, ls.n_tid AS bb_ls_tid_notnull, ls.n_tid_linked AS bb_ls_tid_linked,
  t.n AS bb_t_n, t.n_pending AS bb_t_pending, t.n_active AS bb_t_active, t.n_dom_match AS bb_t_dom_match, t.n_lic_filled AS bb_t_lic_filled, t.n_owner_set AS bb_t_owner_set,
  m.n AS bb_m_n, m.n_sent AS bb_m_sent,
  v.n AS bb_v_n, v.n_bootstrap AS bb_v_bootstrap, v.n_success AS bb_v_success, v.n_other AS bb_v_other,
  CASE WHEN CONNECTION_ID() = @conn0 AND @ls_prev IS NOT NULL THEN (@ls_cur = @ls_prev) END AS bb_ls_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @t_prev IS NOT NULL THEN (@t_cur = @t_prev) END AS bb_t_rows_same_prev,
  CASE WHEN CONNECTION_ID() = @conn0 AND @lic_prev IS NOT NULL THEN (@lic_cur = @lic_prev) END AS bb_t_lic_same_prev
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
-- [BV3] 회차 3 소급 가름 — B09 뒤 · K 앞 · 한 번 · 결과 = 줄마다 caller · result · reason_code(상수 셋 밖 = other) · 상대 초 · 칸(a/b/c/d) + 셈 · 주소 · 제목 · 본문 0
SELECT COUNT(*), MIN(submitted_at)
  FROM landing_signups
 WHERE company_name = @co COLLATE utf8mb4_unicode_ci
  INTO @v3_ls_n, @v3_anchor;
SELECT
  (CONNECTION_ID() = @conn0) AS bv3_same_session,
  (@@session.transaction_read_only = 1) AS bv3_read_only,
  @v3_ls_n AS bv3_ls_n_expect1,
  (@v3_anchor IS NOT NULL) AS bv3_anchor_held,
  (@v3_cut IS NOT NULL) AS bv3_cut_held,
  TIMESTAMPDIFF(SECOND, @v3_anchor, UTC_TIMESTAMP(6)) AS bv3_anchor_age_s,
  TIMESTAMPDIFF(SECOND, @v3_cut, UTC_TIMESTAMP(6)) AS bv3_cut_age_s,
  ((SELECT MAX(sent_at) FROM bo_email_send_history) > UTC_TIMESTAMP(6)) AS bv3_future_rows_expect0;
SELECT x.caller AS bv3_caller, x.result AS bv3_result, x.rc AS bv3_reason_code, x.rel_s AS bv3_rel_s, x.rel_cut_s AS bv3_rel_cut_s, x.part AS bv3_part
  FROM
  (SELECT h.caller, h.result, h.sent_at,
          CASE WHEN h.reason_code IS NULL THEN NULL
               WHEN h.reason_code = 'ok' THEN 'ok'
               WHEN h.reason_code = 'not_configured' THEN 'not_configured'
               WHEN h.reason_code = 'smtp_error' THEN 'smtp_error'
               ELSE 'other' END AS rc,
          TIMESTAMPDIFF(SECOND, @v3_anchor, h.sent_at) AS rel_s,
          TIMESTAMPDIFF(SECOND, @v3_cut, h.sent_at) AS rel_cut_s,
          CASE WHEN h.sent_at >= @v3_cut THEN 'd'
               WHEN h.sent_at >= @v3_anchor THEN 'c'
               WHEN h.sent_at >= @v3_anchor - INTERVAL 226 SECOND THEN 'b'
               ELSE 'a' END AS part
     FROM bo_email_send_history h
    WHERE @v3_ls_n = 1
      AND @v3_cut IS NOT NULL
      AND h.to_email IN (SELECT l.email FROM landing_signups l WHERE l.company_name = @co COLLATE utf8mb4_unicode_ci)) AS x
 ORDER BY x.sent_at;
SELECT
  COUNT(CASE WHEN x.part = 'a' THEN 1 END) AS bv3_a_n,
  COUNT(CASE WHEN x.part = 'b' THEN 1 END) AS bv3_b_n,
  COUNT(CASE WHEN x.part = 'c' THEN 1 END) AS bv3_c_n,
  COUNT(CASE WHEN x.part = 'c' AND x.result = 'sent' THEN 1 END) AS bv3_c_sent,
  COUNT(DISTINCT CASE WHEN x.part = 'c' THEN x.caller END) AS bv3_c_callers,
  COUNT(CASE WHEN x.part = 'c' AND x.rel_s <= 10 THEN 1 END) AS bv3_c_within10s,
  COUNT(CASE WHEN ABS(x.rel_s + 226) <= 10 OR (x.part IN ('a', 'b') AND ABS(x.rel_s) <= 10) THEN 1 END) AS bv3_edge_10s,
  COUNT(CASE WHEN x.part = 'd' THEN 1 END) AS bv3_d_n,
  COUNT(CASE WHEN x.part = 'd' AND x.result = 'sent' THEN 1 END) AS bv3_d_sent,
  COUNT(DISTINCT CASE WHEN x.part = 'd' THEN x.caller END) AS bv3_d_callers,
  COUNT(CASE WHEN ABS(ABS(x.rel_s) - 32400) <= 600 THEN 1 END) AS bv3_tz9_rows_expect0,
  COUNT(CASE WHEN x.rc_other = 1 THEN 1 END) AS bv3_rc_other_n
  FROM
  (SELECT h.caller, h.result,
          (h.reason_code IS NOT NULL AND h.reason_code NOT IN ('ok', 'not_configured', 'smtp_error')) AS rc_other,
          TIMESTAMPDIFF(SECOND, @v3_anchor, h.sent_at) AS rel_s,
          CASE WHEN h.sent_at >= @v3_cut THEN 'd'
               WHEN h.sent_at >= @v3_anchor THEN 'c'
               WHEN h.sent_at >= @v3_anchor - INTERVAL 226 SECOND THEN 'b'
               ELSE 'a' END AS part
     FROM bo_email_send_history h
    WHERE @v3_ls_n = 1
      AND @v3_cut IS NOT NULL
      AND h.to_email IN (SELECT l.email FROM landing_signups l WHERE l.company_name = @co COLLATE utf8mb4_unicode_ci)) AS x;
ROLLBACK;
