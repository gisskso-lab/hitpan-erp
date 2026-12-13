SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- [B00] 세션 열기 — 걸음 4 전(B01) 바로 앞에 한 번. 자리표를 바꾸는 곳은 바로 아래 한 줄뿐이다.
SET @co = 'N6RehCo';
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
-- [B00] 세션 열기 — 걸음 4 전(B01) 바로 앞에 한 번. 자리표를 바꾸는 곳은 바로 아래 한 줄뿐이다.
SET @co = 'N6RehCo';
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
SELECT CONNECTION_ID() = 10 AS pipe_same_session;
