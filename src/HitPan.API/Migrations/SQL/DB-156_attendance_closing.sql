-- DB-156 — 근태 월마감 (20261230 결함 69)
--
-- 무엇이 없었나
--   한 달 근태를 확인하고 매듭짓는 자리가 없었다. 회계 월마감(monthly_closing)은 장부를 잠그는 것이라 함께 쓰지 않는다.
--
-- 새 표 attendance_closing
--   회사 · 달마다 한 줄. pending(결재 대기) → closed(마감) 또는 rejected(반려). 반려된 달은 같은 줄로 다시 올린다.
--   줄이 없는 달은 「마감 전」이다. 급여로 넘기지 않는다.
--
-- 있던 자료: 바뀌지 않는다. 지난 달들은 모두 「마감 전」으로 보인다. 두 번 돌려도 같다. 옛 판은 이 표를 몰라도 그대로 돈다.

CREATE TABLE IF NOT EXISTS `attendance_closing` (
  `closing_id` varchar(36) NOT NULL,
  `tenant_id` varchar(36) NOT NULL,
  `close_month` char(6) NOT NULL COMMENT '마감하는 달 yyyyMM',
  `status` varchar(20) NOT NULL DEFAULT 'pending' COMMENT 'pending/closed/rejected',
  `requested_by` varchar(36) NOT NULL COMMENT '올린 사원',
  `requested_at` datetime(6) NOT NULL,
  `decided_by` varchar(36) DEFAULT NULL COMMENT '마감 또는 반려한 사원',
  `decided_at` datetime(6) DEFAULT NULL,
  `reject_reason` varchar(500) DEFAULT NULL,
  `created_at` datetime(6) NOT NULL DEFAULT current_timestamp(6),
  `updated_at` datetime(6) NOT NULL DEFAULT current_timestamp(6) ON UPDATE current_timestamp(6),
  PRIMARY KEY (`closing_id`),
  UNIQUE KEY `uq_att_closing_month` (`tenant_id`,`close_month`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='근태 월마감. 회계 월마감(monthly_closing)과 다르다. DB-156';
