-- DB-154 — 지급했다가 취소한 급여명세서를 따로 둔다 (20261229 결함 64)
--
-- 무엇이 문제였나
--   명세는 「한 사원 · 한 달에 하나」(uk_payroll_emp_month)라 취소한 명세의 번호를 다시 썼다.
--   지급까지 한 명세를 취소하고 같은 번호로 다시 지급하면 두 번째 지급이 회계장부에 안 남는다.
--
-- 새 규칙
--   void_key = 평소 빈 값. 지급했다가 취소한 명세만 자기 번호(slip_id).
--   유일 조건 = (회사, 사원, 연, 월, void_key). 살아 있는 명세는 여전히 한 달에 하나다.
--
-- 순서: 칸 → 새 유일 조건 → 옛 유일 조건 지우기. 유일 조건이 없는 순간이 없다.
-- 있던 자료: 모든 줄의 void_key 가 빈 값이라 새 조건은 옛 조건과 뜻이 같다. 자료를 고치는 문장은 없다.
-- 두 번 돌려도 같다. 표를 다시 쓰지 않으려고 칸은 맨 끝에 더한다.

ALTER TABLE `payroll_slips`
  ADD COLUMN IF NOT EXISTS `void_key` varchar(36) NOT NULL DEFAULT '' COMMENT '지급했다가 취소한 명세만 자기 slip_id, 그 밖은 빈 값 (DB-154)';

SET @db154_new_key := (
  SELECT COUNT(*) FROM information_schema.statistics
  WHERE table_schema = DATABASE()
    AND table_name = 'payroll_slips'
    AND index_name = 'uk_payroll_emp_month_live'
);
SET @sql := IF(@db154_new_key = 0,
  'ALTER TABLE `payroll_slips` ADD UNIQUE KEY `uk_payroll_emp_month_live` (`tenant_id`,`employee_id`,`pay_year`,`pay_month`,`void_key`)',
  'SELECT 1');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

ALTER TABLE `payroll_slips` DROP INDEX IF EXISTS `uk_payroll_emp_month`;
