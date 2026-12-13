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

