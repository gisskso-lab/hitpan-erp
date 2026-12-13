// R1 T-03 매입반품 확정 · 취소 — 걸음 1 ~ 9 · 예-1 ~ 예-8 (시험 ID 17)
// 원천 = docs/개발문서/06_통합_인수시험/통합시험_ERP.md §3 (줄 43 ~ 59) · ID 목록 = 필수시험목록_v1.0.md 21 ~ 37
// 전제 = T-02 걸음 3 의 확정 매입(상태 파일 t02.receiptNo) · 🔴 관찰값만 · 판정 0 · 기대값 0
'use strict';

const C = require('./lib/common');
const E = require('./lib/erp');
const { poToReceipt } = require('./t02');

const SRC = n => `통합시험_ERP.md:${n}`;

async function run(R) {
    const cfg = R.opts.config;
    const page = R.sessions[0].page;
    const base = R.opts.base;
    const T = cfg.t03 || {};
    const rcpt = () => (R.state.t02 || {}).receiptNo;
    const ret = () => R.state.t03 || {};

    // ── 걸음 1 확정 매입 → 반품전환 → 수량 고쳐 저장
    await R.step('T-03 걸음 1', {
        source: SRC(43), action: '확정 매입 → 「반품 전환」 → 수량 고쳐 저장', input: { 매입번호: '(상태 t02.receiptNo)', 반품수량: T.qty },
        db: 'purchase_returns (건수 · status) · stock_ledger · journal_entries 건수'
    }, async io => {
        io.pre('매입 번호', rcpt() || '(없음 — T-02 걸음 3 먼저)');
        if (!rcpt()) return;
        await E.openReceipt(io, page, rcpt());
        const r = await E.convertReceiptToReturn(io, page);
        io.state.t03 = { returnNo: r.returnNo, returnId: r.returnId };
        io.obs('반품 번호 · 화면 id(상태에 남김)', `${r.returnNo || '(못 읽음)'} · ${r.returnId || '(못 읽음)'}`);
        if (!r.returnId) return;
        await E.openReturn(io, page, r.returnId);
        io.obs('반품유형 칸', (await C.bodyLinesWith(page, ['반품유형', '매입반품'], 3)).join(' ‖ '));
        await E.setReturnQtyAndSave(io, page, T.qty);
        await C.go(page, base, '/purchases');
        await E.readListTop(io, page, cfg.partner, '매입명세서');
    });

    // ── 걸음 2 반품 확정
    await R.step('T-03 걸음 2', {
        source: SRC(44), action: '반품 확정', input: { 반품: '(상태 t03.returnId)' },
        db: 'item_stock.current_qty · stock_ledger (move_type · qty_out) · purchase_returns.status'
    }, async io => {
        io.pre('반품 id', ret().returnId || '(없음)');
        if (!ret().returnId) return;
        await E.openReturn(io, page, ret().returnId);
        await E.returnAction(io, page, '반품확정');
        await E.observeStock(io, page, cfg.item);
    });

    // ── 걸음 3 분개
    await R.step('T-03 걸음 3', {
        source: SRC(45), action: '└ 분개 — 회계장부 읽기', input: { 볼_계정번호: cfg.accounts },
        db: 'journal_lines (계정 · 차 · 대)'
    }, async io => {
        await E.observePage(io, page, '회계장부', E.PAGES.회계장부, [].concat(cfg.accounts || [], cfg.partner));
    });

    // ── 걸음 4 월 매입 · 미지급
    await R.step('T-03 걸음 4', {
        source: SRC(46), action: '└ 월 매입 · 미지급 — 대시보드 · 업체별원장 읽기', input: {},
        db: 'monthly_summary.total_purchase · partner_balance.total_purchase'
    }, async io => {
        await E.observePage(io, page, '대시보드', E.PAGES.대시보드, ['매입']);
        await E.observePage(io, page, '업체별원장', E.PAGES.업체별원장, [cfg.partner, '잔액']);
    });

    // ── 걸음 5 미지급 목록
    await R.step('T-03 걸음 5', {
        source: SRC(47), action: '└ 미지급 목록 — 지급 화면 읽기', input: { 매입번호: '(상태 t02.receiptNo)' },
        db: '쓰기 0 확인용 — payments 건수'
    }, async io => {
        const n = await E.observePayables(io, page, cfg.partner);
        if (n) {
            const dlg = await E.openPartnerDocs(io, page, cfg.partner);
            if (rcpt()) io.obs('그 매입 줄', (await dlg.locator('tr').filter({ hasText: rcpt() }).allInnerTexts().catch(() => [])).map(t => t.replace(/\s+/g, ' ')).join(' ‖ ') || '(줄 없음)');
            await page.keyboard.press('Escape');
        }
    });

    // ── 걸음 6 원 매입 · 발주
    await R.step('T-03 걸음 6', {
        source: SRC(48), action: '└ 원 매입 · 발주 — 매입 목록 · 발주 목록 · 매입 화면 읽기', input: { 매입: '(상태 t02.receiptNo)', 발주: '(상태 t02.poNo)' },
        db: 'purchase_receipts (그 줄 전체) · purchase_order_items.received_qty · purchase_orders.status'
    }, async io => {
        if (rcpt()) { await E.openReceipt(io, page, rcpt()); await io.shot(page, '원매입'); }
        await C.go(page, base, '/purchases'); await E.readListTop(io, page, cfg.partner, '매입명세서');
        await C.go(page, base, '/purchase-orders'); await E.readListTop(io, page, cfg.partner, '발주서');
    });

    // ── 걸음 7 매입 보고 화면들
    await R.step('T-03 걸음 7', {
        source: SRC(49), action: '매입현황 · 순위 · 통계 · 매입매출장 · 부가세 읽기', input: { 공급처: cfg.partner, 품목: cfg.item },
        db: '쓰기 0 확인용'
    }, async io => {
        for (const k of ['매입현황', '매입순위', '매입통계', '매입매출장', '부가세', '반품현황']) {
            await E.observePage(io, page, k, E.PAGES[k], [cfg.partner, cfg.item]);
        }
    });

    // ── 걸음 8 반품 확정취소
    await R.step('T-03 걸음 8', {
        source: SRC(50), action: '반품 확정취소', input: { 반품: '(상태 t03.returnId)' },
        db: 'stock_ledger (확정 때 줄 · 취소 줄) · item_stock · journal_entries · purchase_returns.status'
    }, async io => {
        io.pre('반품 id', ret().returnId || '(없음)');
        if (!ret().returnId) return;
        await E.openReturn(io, page, ret().returnId);
        await E.returnAction(io, page, '반품취소');
        await E.observeStock(io, page, cfg.item);
        await E.observePage(io, page, '수불부', E.PAGES.수불부, [cfg.item]);
    });

    // ── 걸음 9 끝값
    await R.step('T-03 걸음 9', {
        source: SRC(51), action: '└ 끝값 — 매입현황 · 회계장부 읽기', input: {},
        db: 'monthly_summary.total_purchase · journal_lines 계정별 잔액'
    }, async io => {
        await E.observePage(io, page, '매입현황', E.PAGES.매입현황, [cfg.partner, '합계']);
        await E.observePage(io, page, '회계장부', E.PAGES.회계장부, [].concat(cfg.accounts || []));
        await E.observePage(io, page, '대시보드', E.PAGES.대시보드, ['매입']);
    });

    // ── 예-1 취소한 반품을 다시 확정
    await R.step('T-03 예-1', {
        source: SRC(52), action: '취소한 반품을 다시 확정', input: { 반품: '(상태 t03.returnId)' },
        db: 'stock_ledger · journal_entries 건수'
    }, async io => {
        if (!ret().returnId) { io.pre('반품 id', '(없음)'); return; }
        await E.openReturn(io, page, ret().returnId);
        await E.returnAction(io, page, '반품확정');
    });

    // ── 예-3 같은 매입의 반품을 또 저장 (예-2 보다 먼저 돌린다 — 예-2 가 새 반품을 만들기 때문)
    await R.step('T-03 예-3', {
        source: SRC(54), action: '같은 매입의 반품을 또 저장(반품전환 다시)', input: { 매입번호: '(상태 t02.receiptNo)' },
        db: 'purchase_returns 건수(그 매입)'
    }, async io => {
        if (!rcpt()) { io.pre('매입 번호', '(없음)'); return; }
        await E.openReceipt(io, page, rcpt());
        const r = await E.convertReceiptToReturn(io, page);
        io.state.t03ex3 = r;
        if (r.returnId) await E.setReturnQtyAndSave(io, page, T.qty);
    });

    // ── 예-2 원 매입 수량을 넘는 반품
    await R.step('T-03 예-2', {
        source: SRC(53), action: '원 매입 수량을 넘는 반품 저장 · 확정 + 정합성 검사 읽기', input: { 반품수량: T.overQty },
        db: 'purchase_returns · stock_ledger 건수 · item_stock'
    }, async io => {
        const r = await poToReceipt(io, page, { item: cfg.item, qty: cfg.t02.qty, price: cfg.t02.price, confirm: true, tag: '예2' });
        if (!r.receiptNo) return;
        const rr = await E.convertReceiptToReturn(io, page);
        if (!rr.returnId) return;
        await E.openReturn(io, page, rr.returnId);
        await E.setReturnQtyAndSave(io, page, T.overQty);
        await E.returnAction(io, page, '반품확정');
        await E.observeStock(io, page, cfg.item);
        await E.observePage(io, page, '정합성검사', E.PAGES.정합성검사, ['반품', '경고', '실패', '정상']);
    });

    // ── 예-4 재고보다 많은 반품(전제: 다른 전표로 팔린 뒤)
    await R.step('T-03 예-4', {
        source: SRC(55), action: '재고보다 많은 반품 확정', input: { 매입번호: T.ex4ReceiptNo, 반품수량: T.ex4Qty },
        db: 'stock_ledger 건수 · item_stock'
    }, async io => {
        if (!T.ex4ReceiptNo) { io.pre('전제', '설정 t03.ex4ReceiptNo 없음 — 실행하지 않음(전제: 그 매입 품목이 다른 판매 전표로 나가 재고가 반품수량보다 적어야 함)'); return; }
        await E.observeStock(io, page, cfg.item);
        await E.openReceipt(io, page, T.ex4ReceiptNo);
        const rr = await E.convertReceiptToReturn(io, page);
        if (!rr.returnId) return;
        await E.openReturn(io, page, rr.returnId);
        await E.setReturnQtyAndSave(io, page, T.ex4Qty);
        await E.returnAction(io, page, '반품확정');
        await E.observeStock(io, page, cfg.item);
    });

    // ── 예-5 반품 확정된 매입을 삭제
    await R.step('T-03 예-5', {
        source: SRC(56), action: '반품 확정된 매입을 삭제', input: { 매입번호: T.ex5ReceiptNo || '(상태 t02.receiptNo)' },
        db: 'purchase_receipts (그 줄) 불변 확인'
    }, async io => {
        const no = T.ex5ReceiptNo || rcpt();
        io.pre('매입 번호 · 그 매입의 반품 상태', `${no || '(없음)'} · 걸음 8 뒤면 반품이 취소 상태일 수 있음 — 반품 확정 상태의 매입은 설정 t03.ex5ReceiptNo 로 줌`);
        if (!no) return;
        await E.openReceipt(io, page, no);
        io.obs('삭제 단추', await C.buttonState(page, '삭제'));
        await C.btn(page, '삭제').click();
        io.obs('확인 창 글', await C.dialogAnswer(page, '삭제').catch(e => `(확인 창: ${String(e).slice(0, 80)})`));
        io.obs('삭제 알림', (await C.snackbars(page, 3000)).join(' | ') || '(알림 없음)');
        await io.shot(page, '삭제-뒤');
        await C.go(page, base, '/purchases'); await E.readListTop(io, page, cfg.partner, '매입명세서');
    });

    // ── 예-6 취소를 두 사람이 동시에
    await R.step('T-03 예-6', {
        source: SRC(57), action: '반품 취소를 두 사람이 동시에', input: { 반품수량: T.qty },
        db: 'stock_ledger · journal_entries 건수(그 반품)'
    }, async io => {
        if (!process.env.HITPAN_R1_USER2) { io.pre('두 번째 계정', '환경 변수 HITPAN_R1_USER2 없음 — 실행하지 않음'); return; }
        const r = await poToReceipt(io, page, { item: cfg.item, qty: cfg.t02.qty, price: cfg.t02.price, confirm: true, tag: '예6' });
        if (!r.receiptNo) return;
        const rr = await E.convertReceiptToReturn(io, page);
        if (!rr.returnId) return;
        await E.openReturn(io, page, rr.returnId);
        await E.setReturnQtyAndSave(io, page, T.qty);
        await E.returnAction(io, page, '반품확정');
        const B = await io.runner.openSession('B', '2', false); io.extraSessions.push(B);
        await E.openReturn(io, page, rr.returnId);
        await C.go(B.page, base, `/returns?id=${encodeURIComponent(rr.returnId)}`); await C.settle(B.page, 2000);
        await C.btn(page, '반품취소').click(); await C.btn(B.page, '반품취소').click();
        await page.locator('.mud-dialog').last().waitFor(); await B.page.locator('.mud-dialog').last().waitFor();
        await Promise.all([
            page.locator('.mud-dialog').last().getByRole('button', { name: '반품취소', exact: true }).click(),
            B.page.locator('.mud-dialog').last().getByRole('button', { name: '반품취소', exact: true }).click()
        ]);
        io.obs('A 알림', (await C.snackbars(page, 3500)).join(' | ') || '(알림 없음)');
        io.obs('B 알림', (await C.snackbars(B.page, 500)).join(' | ') || '(알림 없음)');
        await io.shot(page, 'A-뒤'); await io.shot(B.page, 'B-뒤');
        await E.observeStock(io, page, cfg.item);
    });

    // ── 예-7 쉬게 한 창고로 들어온 반품
    await R.step('T-03 예-7', {
        source: SRC(58), action: '쉬게 한 창고로 들어온 매입의 반품', input: { 매입번호: T.ex7ReceiptNo },
        db: 'stock_ledger 건수 · item_stock (그 창고)'
    }, async io => {
        if (!T.ex7ReceiptNo) { io.pre('전제', '설정 t03.ex7ReceiptNo 없음 — 실행하지 않음(전제: 그 매입의 입고 창고를 쉬게 해 둠 · 창고 끄기는 이 스크립트가 하지 않음)'); return; }
        await E.openReceipt(io, page, T.ex7ReceiptNo);
        const rr = await E.convertReceiptToReturn(io, page);
        if (!rr.returnId) return;
        await E.openReturn(io, page, rr.returnId);
        await E.setReturnQtyAndSave(io, page, T.qty);
        await E.returnAction(io, page, '반품확정');
    });

    // ── 예-8 닫힌 달의 확정 · 취소
    await R.step('T-03 예-8', {
        source: SRC(59), action: '닫힌 달의 반품 확정 · 취소', input: { 확정대상반품: T.ex8DraftReturnId, 취소대상반품: T.ex8ConfirmedReturnId },
        db: 'stock_ledger · journal_entries · purchase_returns 건수 · 상태'
    }, async io => {
        await E.observePage(io, page, '월마감', E.PAGES.월마감, ['마감']);
        if (!T.ex8DraftReturnId && !T.ex8ConfirmedReturnId) { io.pre('전제', '설정 t03.ex8DraftReturnId · ex8ConfirmedReturnId 없음 — 실행하지 않음(전제: 닫힌 달 날짜의 임시 반품 · 확정 반품)'); return; }
        if (T.ex8DraftReturnId) { await E.openReturn(io, page, T.ex8DraftReturnId); await E.returnAction(io, page, '반품확정'); }
        if (T.ex8ConfirmedReturnId) { await E.openReturn(io, page, T.ex8ConfirmedReturnId); await E.returnAction(io, page, '반품취소'); }
    });
}

module.exports = { run };
