// R1 T-02 발주 → 매입 → 확정 → 지급 — 걸음 1 ~ 11 · 예-1 ~ 예-9 (시험 ID 20)
// 원천 = docs/개발문서/06_통합_인수시험/통합시험_ERP.md §2 (줄 14 ~ 33) · ID 목록 = 필수시험목록_v1.0.md 1 ~ 20
// 🔴 관찰값만 낸다 · 판정 0 · 기대값 0 (SoD). 「DB 앞뒤 질의 자리」 는 각 걸음 폴더의 db_앞/db_뒤 파일.
'use strict';

const C = require('./lib/common');
const E = require('./lib/erp');

const SRC = n => `통합시험_ERP.md:${n}`;

// 새 발주 → 목록에서 번호 → 매입전환 → (수량 고침 · 저장) → (확정) 를 한 번에 — 예 걸음의 준비용
async function poToReceipt(io, page, { item, qty, price, receiptQty, confirm, tag }) {
    const cfg = io.cfg;
    await E.newPurchaseOrder(io, page, { partner: cfg.partner, item, qty, price });
    const poNo = await E.readListTop(io, page, cfg.partner, `${tag}-발주서`);
    io.obs(`${tag} 발주 번호(목록 첫 줄)`, poNo || '(못 읽음)');
    if (!poNo) return { poNo };
    await C.openFromList(page, poNo);
    const { receiptNo } = await E.convertPoToReceipt(io, page);
    io.obs(`${tag} 매입 번호(알림)`, receiptNo || '(못 읽음)');
    if (!receiptNo) return { poNo };
    await E.openReceipt(io, page, receiptNo);
    if (receiptQty !== undefined) {
        await C.gridType(page, '수량', 0, receiptQty);
        await C.btn(page, '저장').click();
        io.obs(`${tag} 매입 수량 ${receiptQty} 로 고친 뒤 저장 알림`, (await C.snackbars(page, 2500)).join(' | ') || '(알림 없음)');
        await io.shot(page, `${tag}-매입수량고침`);
    }
    if (confirm) await E.confirmReceipt(io, page);
    return { poNo, receiptNo };
}

async function trySetDate(io, page, label, ymd) {
    const inp = page.getByLabel(label, { exact: false }).first();
    const ro = await inp.getAttribute('readonly').catch(() => null);
    if (ro !== null) { io.obs(`${label} 칸`, '글자 입력을 받지 않음(readonly) — 날짜는 실측자가 손으로 고른 뒤 이 걸음을 다시 돌림'); return false; }
    await inp.click(); await inp.fill(ymd); await page.keyboard.press('Enter'); await page.keyboard.press('Tab');
    await page.waitForTimeout(600);
    io.obs(`${label} 칸에 넣은 값 · 읽은 값`, `${ymd} · ${await inp.inputValue().catch(() => '?')}`);
    return true;
}

async function run(R) {
    const cfg = R.opts.config;
    const A = R.sessions[0];
    const page = A.page;
    const base = R.opts.base;
    const T = cfg.t02 || {};

    // ── 걸음 1 발주서 저장
    await R.step('T-02 걸음 1', {
        source: SRC(14), action: '발주서 저장',
        input: { 공급처: cfg.partner, 품목: cfg.item, 수량: T.qty, 단가: T.price, 창고: cfg.warehouse },
        db: 'purchase_orders · purchase_order_items · stock_ledger · journal_entries (건수 · 상태 · 금액 칸)'
    }, async io => {
        io.pre('화면 경로', '/purchase-orders');
        await E.newPurchaseOrder(io, page, { partner: cfg.partner, item: cfg.item, qty: T.qty, price: T.price });
        const poNo = await E.readListTop(io, page, cfg.partner, '발주서');
        io.state.t02 = Object.assign(io.state.t02 || {}, { poNo });
        io.obs('발주 번호(목록 첫 줄 · 상태에 남김)', poNo || '(못 읽음)');
    });

    // ── 걸음 2 발주 → 매입 전환
    await R.step('T-02 걸음 2', {
        source: SRC(15), action: '발주 → 「매입 전환」', input: { 발주번호: '(상태 파일 t02.poNo)' },
        db: 'purchase_receipts (건수 · status · source_type) · stock_ledger · journal_entries 건수'
    }, async io => {
        const st = io.state.t02 || {};
        io.pre('발주 번호', st.poNo || '(없음 — 걸음 1 먼저)');
        if (!st.poNo) return;
        await C.go(page, base, '/purchase-orders');
        await C.openFromList(page, st.poNo);
        const { receiptNo } = await E.convertPoToReceipt(io, page);
        st.receiptNo = receiptNo; io.state.t02 = st;
        if (receiptNo) { await E.openReceipt(io, page, receiptNo); await io.shot(page, '매입명세서-열림'); }
        io.obs('매입 번호(알림에서 · 상태에 남김)', receiptNo || '(못 읽음)');
    });

    // ── 걸음 3 매입 확정 단추 1회
    await R.step('T-02 걸음 3', {
        source: SRC(16), action: '매입 「확정」 단추 1회', input: { 매입번호: '(상태 t02.receiptNo)', 입고창고: cfg.warehouse },
        db: 'purchase_receipts.status'
    }, async io => {
        const st = io.state.t02 || {};
        io.pre('매입 번호', st.receiptNo || '(없음 — 걸음 2 먼저)');
        if (!st.receiptNo) return;
        await E.openReceipt(io, page, st.receiptNo);
        io.pre('입고창고 칸 글', (await C.bodyLinesWith(page, ['입고창고'], 3)).join(' ‖ '));
        if (T.setWarehouse && cfg.warehouse) {
            await C.selectMud(page, '입고창고', cfg.warehouse);
            await C.btn(page, '저장').click();
            io.obs('입고창고 고른 뒤 저장 알림', (await C.snackbars(page, 2500)).join(' | ') || '(알림 없음)');
        }
        await E.confirmReceipt(io, page);
    });

    // ── 걸음 4 재고
    await R.step('T-02 걸음 4', {
        source: SRC(17), action: '└ 재고 — 재고현황 · 수불부 읽기', input: { 품목: cfg.item, 창고: cfg.warehouse },
        db: 'item_stock.current_qty (창고별) · stock_ledger (move_type · qty_in · supply_amount)'
    }, async io => {
        await E.observeStock(io, page, cfg.item);
        await E.observePage(io, page, '수불부', E.PAGES.수불부, [cfg.item]);
    });

    // ── 걸음 5 발주 상태
    await R.step('T-02 걸음 5', {
        source: SRC(18), action: '└ 발주 — 발주 목록 상태 · 발주현황 읽기', input: { 발주번호: '(상태 t02.poNo)' },
        db: 'purchase_order_items.received_qty · purchase_orders.status'
    }, async io => {
        const st = io.state.t02 || {};
        io.pre('발주 번호', st.poNo || '(없음)');
        await C.go(page, base, '/purchase-orders');
        await E.readListTop(io, page, cfg.partner, '발주서');
        await E.observePage(io, page, '발주현황', E.PAGES.발주현황, [cfg.partner, st.poNo || cfg.item].filter(Boolean));
    });

    // ── 걸음 6 분개
    await R.step('T-02 걸음 6', {
        source: SRC(19), action: '└ 분개 — 회계장부 읽기', input: { 볼_계정번호: cfg.accounts },
        db: 'journal_entries · journal_lines (계정 · 차 · 대)'
    }, async io => {
        await E.observePage(io, page, '회계장부', E.PAGES.회계장부, [].concat(cfg.accounts || [], cfg.partner));
    });

    // ── 걸음 7 월 매입
    await R.step('T-02 걸음 7', {
        source: SRC(20), action: '└ 월 매입 — 대시보드 읽기', input: {},
        db: 'monthly_summary.total_purchase · monthly_summary_sources 건수'
    }, async io => {
        await E.observePage(io, page, '대시보드', E.PAGES.대시보드, ['매입']);
    });

    // ── 걸음 8 거래처 미지급(업체 잔액)
    await R.step('T-02 걸음 8', {
        source: SRC(21), action: '└ 거래처 미지급 — 업체별원장 · 업체 잔액 읽기', input: { 공급처: cfg.partner },
        db: 'partner_balance (total_purchase · payable)'
    }, async io => {
        await E.observePage(io, page, '업체별원장', E.PAGES.업체별원장, [cfg.partner, '잔액']);
    });

    // ── 걸음 9 미지급 목록
    await R.step('T-02 걸음 9', {
        source: SRC(22), action: '└ 미지급 목록 — 지급 화면 읽기', input: { 공급처: cfg.partner },
        db: '쓰기 0 확인용 — payments 건수'
    }, async io => {
        const n = await E.observePayables(io, page, cfg.partner);
        if (n) { await E.openPartnerDocs(io, page, cfg.partner); await page.keyboard.press('Escape'); }
    });

    // ── 걸음 10 지급(이 매입 지정)
    await R.step('T-02 걸음 10', {
        source: SRC(23), action: '지급(이 매입 지정)', input: { 매입번호: '(상태 t02.receiptNo)', 지급금액: T.payAmount, 결제수단: T.payMethod },
        db: 'payments 건수 · partner_balance.total_payment · journal_lines (계정 · 차 · 대)'
    }, async io => {
        const st = io.state.t02 || {};
        io.pre('매입 번호', st.receiptNo || '(없음)');
        const n = await E.observePayables(io, page, cfg.partner);
        if (!n || !st.receiptNo) { io.obs('지급 진행', '미지급 표에 거래처 줄 없음 또는 매입 번호 없음 — 누르지 않음'); return; }
        const dlg = await E.openPartnerDocs(io, page, cfg.partner);
        const row = dlg.locator('tr').filter({ hasText: st.receiptNo }).first();
        if (!(await row.count())) { io.obs('전표 줄', `「${st.receiptNo}」 줄 없음 — 누르지 않음`); return; }
        await row.getByRole('button', { name: '지급', exact: true }).click();
        await C.settle(page, 1000);
        const payDlg = page.locator('.mud-dialog').last();
        io.obs('지급 창 글', (await payDlg.innerText()).replace(/\s+/g, ' ').slice(0, 400));
        if (T.payAmount !== undefined) {
            const amt = payDlg.getByLabel('지급 금액', { exact: false }).first();
            await amt.click(); await amt.fill(String(T.payAmount)); await page.keyboard.press('Tab');
        }
        if (T.payMethod) await C.selectMud(page, '결제수단', T.payMethod);
        await io.shot(page, '지급창-누르기전');
        await payDlg.getByRole('button', { name: '지급 처리', exact: true }).click();
        io.obs('지급 처리 알림', (await C.snackbars(page, 3500)).join(' | ') || '(알림 없음)');
        await io.shot(page, '지급처리-뒤');
        await E.observePayables(io, page, cfg.partner);
    });

    // ── 걸음 11 끝값
    await R.step('T-02 걸음 11', {
        source: SRC(24), action: '└ 끝값 — 업체 잔액 · 회계장부 읽기', input: { 공급처: cfg.partner },
        db: 'partner_balance.payable · journal_lines 계정별 잔액'
    }, async io => {
        await E.observePage(io, page, '업체별원장', E.PAGES.업체별원장, [cfg.partner, '잔액']);
        await E.observePage(io, page, '회계장부', E.PAGES.회계장부, [].concat(cfg.accounts || []));
    });

    // ── 예-1 같은 발주를 또 전환
    await R.step('T-02 예-1', {
        source: SRC(25), action: '같은 발주를 또 전환', input: { 발주번호: '(상태 t02.poNo)' },
        db: 'purchase_receipts 건수'
    }, async io => {
        const st = io.state.t02 || {};
        io.pre('발주 번호', st.poNo || '(없음)');
        if (!st.poNo) return;
        await C.go(page, base, '/purchase-orders');
        await C.openFromList(page, st.poNo);
        if ((await C.buttonState(page, '매입전환')).startsWith('있음 · 눌림')) await E.convertPoToReceipt(io, page);
        else io.obs('매입전환 단추', await C.buttonState(page, '매입전환'));
    });

    // ── 예-2 두 사람이 같은 순간 전환
    await R.step('T-02 예-2', {
        source: SRC(26), action: '두 사람이 같은 순간 전환(두 번째 계정 세션)', input: { 수량: T.qty, 단가: T.price },
        db: 'purchase_receipts 건수(그 발주 기준)'
    }, async io => {
        if (!process.env.HITPAN_R1_USER2) { io.pre('두 번째 계정', '환경 변수 HITPAN_R1_USER2 없음 — 실행하지 않음'); return; }
        await E.newPurchaseOrder(io, page, { partner: cfg.partner, item: cfg.item, qty: T.qty, price: T.price });
        const poNo = await E.readListTop(io, page, cfg.partner, '예2-발주서');
        io.pre('새 발주 번호', poNo || '(못 읽음)');
        if (!poNo) return;
        const B = await io.runner.openSession('B', '2', false); io.extraSessions.push(B);
        await C.openFromList(page, poNo);
        await C.go(B.page, base, '/purchase-orders'); await C.openFromList(B.page, poNo);
        await C.btn(page, '매입전환').click(); await C.btn(B.page, '매입전환').click();
        await page.locator('.mud-dialog').last().waitFor(); await B.page.locator('.mud-dialog').last().waitFor();
        const t0 = Date.now();
        await Promise.all([
            page.locator('.mud-dialog').last().getByRole('button', { name: '전환', exact: true }).click(),
            B.page.locator('.mud-dialog').last().getByRole('button', { name: '전환', exact: true }).click()
        ]);
        io.obs('두 클릭 사이(ms · 같은 Promise.all)', Date.now() - t0);
        io.obs('A 알림', (await C.snackbars(page, 3500)).join(' | ') || '(알림 없음)');
        io.obs('B 알림', (await C.snackbars(B.page, 500)).join(' | ') || '(알림 없음)');
        await io.shot(page, 'A-뒤'); await io.shot(B.page, 'B-뒤');
        await E.readListTop(io, page, cfg.partner, '예2-발주서-뒤');
    });

    // ── 예-3 확정 단추 두 번 / 두 화면 동시 확정
    await R.step('T-02 예-3', {
        source: SRC(27), action: '확정 단추 두 번 / 두 화면 동시 확정', input: { 수량: T.qty, 단가: T.price },
        db: 'stock_ledger · journal_entries 건수(그 매입 기준)'
    }, async io => {
        // ⑴ 한 화면에서 확정 단추 두 번(dblclick)
        const r1 = await poToReceipt(io, page, { item: cfg.item, qty: T.qty, price: T.price, tag: '예3-가' });
        if (r1.receiptNo) await E.confirmReceipt(io, page, { doubleClick: true });
        // ⑵ 두 화면 동시 확정
        if (!process.env.HITPAN_R1_USER2) { io.obs('⑵ 두 화면', '환경 변수 HITPAN_R1_USER2 없음 — ⑵ 실행하지 않음'); return; }
        const r2 = await poToReceipt(io, page, { item: cfg.item, qty: T.qty, price: T.price, tag: '예3-나' });
        if (!r2.receiptNo) return;
        const B = await io.runner.openSession('B', '2', false); io.extraSessions.push(B);
        await C.go(B.page, base, '/purchases'); await C.openFromList(B.page, r2.receiptNo);
        await C.btn(page, '확정').click(); await C.btn(B.page, '확정').click();
        await page.locator('.mud-dialog').last().waitFor(); await B.page.locator('.mud-dialog').last().waitFor();
        await Promise.all([
            page.locator('.mud-dialog').last().getByRole('button', { name: '확정', exact: true }).click(),
            B.page.locator('.mud-dialog').last().getByRole('button', { name: '확정', exact: true }).click()
        ]);
        io.obs('⑵ A 알림', (await C.snackbars(page, 3500)).join(' | ') || '(알림 없음)');
        io.obs('⑵ B 알림', (await C.snackbars(B.page, 500)).join(' | ') || '(알림 없음)');
        await io.shot(page, '예3나-A-뒤'); await io.shot(B.page, '예3나-B-뒤');
        io.state.t02ex3 = { a: r1.receiptNo, b: r2.receiptNo };
    });

    // ── 예-4 발주 20 을 12 · 8 로 나눠 받기
    await R.step('T-02 예-4', {
        source: SRC(28), action: '발주를 나눠 받기 — 첫 매입 수량 고쳐 확정 뒤 같은 발주의 두 번째 전환 길 관찰',
        input: { 발주수량: T.qty, 첫매입수량: T.splitFirstQty, 단가: T.price },
        db: 'purchase_receipts 건수(그 발주) · purchase_order_items.received_qty'
    }, async io => {
        const r = await poToReceipt(io, page, { item: cfg.item, qty: T.qty, price: T.price, receiptQty: T.splitFirstQty, confirm: true, tag: '예4' });
        if (!r.poNo) return;
        await C.go(page, base, '/purchase-orders');
        await C.openFromList(page, r.poNo);
        io.obs('같은 발주 — 매입전환 단추', await C.buttonState(page, '매입전환'));
        if ((await C.buttonState(page, '매입전환')).startsWith('있음 · 눌림')) await E.convertPoToReceipt(io, page);
        await E.readListTop(io, page, cfg.partner, '예4-발주서-뒤');
    });

    // ── 예-5 발주 20 인데 매입 25 로 고쳐 확정
    await R.step('T-02 예-5', {
        source: SRC(29), action: '발주보다 많은 수량으로 매입을 고쳐 확정', input: { 발주수량: T.qty, 매입수량: T.overQty, 단가: T.price },
        db: 'stock_ledger 건수(그 매입)'
    }, async io => {
        await poToReceipt(io, page, { item: cfg.item, qty: T.qty, price: T.price, receiptQty: T.overQty, confirm: true, tag: '예5' });
        await E.observeStock(io, page, cfg.item);
    });

    // ── 예-6 같은 품목 두 단가로 두 번 확정 → 평균단가
    await R.step('T-02 예-6', {
        source: SRC(30), action: '같은 품목을 두 단가로 두 번 확정', input: { 품목: cfg.itemB, 첫번째: T.avg1, 두번째: T.avg2 },
        db: 'item_stock.avg_cost (그 품목)'
    }, async io => {
        if (!cfg.itemB) { io.pre('품목 B', '설정 itemB 없음 — 실행하지 않음'); return; }
        await E.observeStock(io, page, cfg.itemB);
        await poToReceipt(io, page, { item: cfg.itemB, qty: T.avg1.qty, price: T.avg1.price, confirm: true, tag: '예6-1' });
        await E.observeStock(io, page, cfg.itemB);
        await poToReceipt(io, page, { item: cfg.itemB, qty: T.avg2.qty, price: T.avg2.price, confirm: true, tag: '예6-2' });
        await E.observeStock(io, page, cfg.itemB);
    });

    // ── 예-7 닫힌 달 날짜로 확정
    await R.step('T-02 예-7', {
        source: SRC(31), action: '닫힌 달 날짜로 확정', input: { 닫힌달날짜: T.closedMonthDate },
        db: 'stock_ledger · journal_entries · purchase_receipts 건수'
    }, async io => {
        await E.observePage(io, page, '월마감', E.PAGES.월마감, ['마감']);
        if (!T.closedMonthDate) { io.pre('닫힌 달 날짜', '설정 t02.closedMonthDate 없음 — 실행하지 않음(전제: 그 달 월마감이 돼 있어야 함 · 마감은 이 스크립트가 하지 않음)'); return; }
        const r = await poToReceipt(io, page, { item: cfg.item, qty: T.qty, price: T.price, tag: '예7' });
        if (!r.receiptNo) return;
        if (await trySetDate(io, page, '입고일', T.closedMonthDate)) {
            await C.btn(page, '저장').click();
            io.obs('날짜 고친 뒤 저장 알림', (await C.snackbars(page, 2500)).join(' | ') || '(알림 없음)');
            await E.confirmReceipt(io, page);
        }
    });

    // ── 예-8 지급 삭제
    await R.step('T-02 예-8', {
        source: SRC(32), action: '지급 삭제 — 지급 이력에서 삭제 길 찾기 · 있으면 누름', input: { 공급처: cfg.partner },
        db: 'payments (그 지급 줄 상태) · journal_entries 건수 · partner_balance.total_payment'
    }, async io => {
        await C.go(page, base, E.PAGES.지급);
        await C.btn(page, '지급 이력 보기').click().catch(() => { });
        await C.settle(page, 1500);
        const row = page.locator('tr').filter({ hasText: cfg.partner }).first();
        io.obs('지급 이력 거래처 줄', (await C.rowsWith(page, cfg.partner, 5)).join(' ‖ ') || '(줄 없음)');
        const btns = (await row.locator('button').allInnerTexts().catch(() => [])).map(x => x.trim());
        const aria = await row.locator('button[aria-label]').evaluateAll(bs => bs.map(b => b.getAttribute('aria-label'))).catch(() => []);
        io.obs('그 줄의 단추 글 · aria-label', `${JSON.stringify(btns)} · ${JSON.stringify(aria)}`);
        await io.shot(page, '지급이력');
        const del = row.getByRole('button', { name: /삭제|취소/ }).first();
        if (await del.count()) {
            await del.click();
            io.obs('확인 창 글', await C.dialogAnswer(page, '삭제').catch(e => `(확인 창: ${String(e).slice(0, 80)})`));
            io.obs('삭제 알림', (await C.snackbars(page, 3000)).join(' | ') || '(알림 없음)');
            await E.observePayables(io, page, cfg.partner);
        } else {
            io.obs('지급 삭제 단추', '지급 이력 줄에 「삭제 · 취소」 이름의 단추 없음 — 누르지 못함');
        }
    });

    // ── 예-9 매입을 지정하지 않은 지급
    await R.step('T-02 예-9', {
        source: SRC(33), action: '매입을 지정하지 않은 지급 — 화면에서 그 입력 길 찾기 · 있으면 넣음', input: { 금액: T.unassignedPay },
        db: 'partner_balance.total_payment · payments 건수'
    }, async io => {
        const n = await E.observePayables(io, page, cfg.partner);
        const row = page.locator('tr').filter({ hasText: cfg.partner }).first();
        io.obs('거래처 줄 단추', JSON.stringify((await row.locator('button').allInnerTexts().catch(() => [])).map(x => x.trim())));
        if (n) {
            const dlg = await E.openPartnerDocs(io, page, cfg.partner);
            io.obs('전표 보기 창 단추', JSON.stringify((await dlg.locator('button').allInnerTexts().catch(() => [])).map(x => x.trim()).filter(Boolean)));
            await page.keyboard.press('Escape');
        }
        io.obs('전표 지정 없는 지급', '이 스크립트는 전표 줄의 「지급」 · 「일괄 지급처리」 · 이월잔액 「지급」 밖의 입력 길을 찾지 못하면 누르지 않는다 — 위 단추 목록이 관찰값');
    });
}

module.exports = { run, poToReceipt };
