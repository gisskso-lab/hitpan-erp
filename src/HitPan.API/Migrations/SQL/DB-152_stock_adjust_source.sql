-- DB-152 — 재고 실사를 기록 표에서 가려 읽는 칸 (20261229 결함 51)
--
-- 무엇이 문제였나
--   기록 표(stock_adjust_logs)에는 조립 · 해체 줄만 있고 실사 줄이 없었다.
--   실사 이력이 재고 원장만 읽어 「그때 장부에 몇 개였나」를 보여 줄 수 없었다.
--
-- 새 규칙
--   source_type = 실사는 'stock_adjustment', 조립 · 해체 줄은 지금처럼 비워 둔다(NULL).
--   이 칸은 실사 이력 화면이 줄을 고르는 데만 쓴다.
--
-- 있던 자료: 고치는 문장이 없다. 옛 줄은 모두 빈 값이다. 두 번 돌려도 같다.

ALTER TABLE stock_adjust_logs
    ADD COLUMN IF NOT EXISTS source_type VARCHAR(30) DEFAULT NULL COMMENT '실사 = stock_adjustment · 조립과 해체는 빈 값 (DB-152)';

ALTER TABLE stock_adjust_logs
    ADD INDEX IF NOT EXISTS idx_sal_source (tenant_id, source_type, created_at);
