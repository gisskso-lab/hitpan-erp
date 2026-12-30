-- DB-155 — 초과근무에 수당 금액을 적고, 급여 항목이 어느 초과근무인지 안다 (20261230 결함 66)
--
-- 무엇이 문제였나
--   초과근무를 승인해도 금액을 적을 칸이 없어 회계장부와 급여에 아무것도 이어지지 않았다.
--
-- 새 칸
--   overtime.amount                 = 사람이 적은 수당 금액. 0 = 적지 않음(장부에도 안 적는다).
--   payroll_slip_lines.overtime_id  = 이 급여 항목이 옮겨 온 초과근무. 빈 값 = 손으로 적은 항목.
--
-- 있던 자료: 금액은 모두 0, 이음은 모두 빈 값이 된다. 자료를 고치는 문장은 없고 소급하지 않는다.
-- 두 번 돌려도 같다. 표를 다시 쓰지 않으려고 칸은 맨 끝에 더한다. 옛 판은 더한 칸을 몰라도 그대로 돈다.

ALTER TABLE `overtime`
  ADD COLUMN IF NOT EXISTS `amount` decimal(15,2) NOT NULL DEFAULT 0.00 COMMENT '수당 금액. 사람이 적는다. 0 = 적지 않음 (DB-155)';

ALTER TABLE `payroll_slip_lines`
  ADD COLUMN IF NOT EXISTS `overtime_id` varchar(36) DEFAULT NULL COMMENT '이 항목이 옮겨 온 초과근무. 빈 값 = 손으로 적은 항목 (DB-155)';

ALTER TABLE `payroll_slip_lines`
  ADD KEY IF NOT EXISTS `idx_payroll_line_overtime` (`tenant_id`,`overtime_id`);
