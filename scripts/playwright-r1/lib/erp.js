// R1 실측 — 매입 쪽 화면 조작 묶음(발주서 · 매입명세서 · 반품 · 지급 · 관찰 화면)
// 화면 글자 · 경로 근거 = src/HitPan.Web 의 .razor (아래 각 함수 머리에 파일 이름)
// 🔴 판정 없음 · 기대값 없음 — 읽은 글을 그대로 돌려준다.
'use strict';

const C = require('./common');

// Pages/Purchase/PurchaseOrderPage.razor — 경로 /purchase-orders · 공급처 자동완성 · 표 머리 품명 · 수량 · 단가 · 단추 저장 · 매입전환 · 목록
async function newPurchaseOrder(io, page, { partner, item, qty, price }) {
    await C.go(page, io.base, '/purchase-orders');
    const add = C.btn(page, '추가');
    if (await add.count()) { await add.click(); await C.settle(page, 800); }
    await C.fillAutocomplete(page, page.getByLabel('공급처', { exact: false }).first(), partner);
    const nameCell = await C.gridCell(page, '품명', 0);
    await C.fillAutocomplete(page, nameCell.locator('input').first(), item);
    await C.gridType(page, '수량', 0, qty);
    await C.gridType(page, '단가', 0, price);
    io.obs('저장 전 화면 합계 줄', (await C.bodyLinesWith(page, ['공급가액:', '부가세:', '합계:'], 3)).join(' / '));
    await io.shot(page, '발주서-저장전');
    await C.btn(page, '저장').click();
    const sn = await C.snackbars(page, 2500);
    io.obs('저장 알림', sn.join(' | ') || '(알림 없음)');
    await io.shot(page, '발주서-저장후');
    return sn;
}

// 목록 창에서 공급처가 든 첫 줄을 읽는다(전표번호 칸) — Components/Purchase/PurchaseOrderList.razor · PurchaseReceiptList.razor
async function readListTop(io, page, partner, label) {
    await C.btn(page, '목록').click();
    const dlg = page.locator('.mud-dialog').last();
    await dlg.waitFor({ timeout: 15000 });
    const q = dlg.getByRole('button', { name: '조회', exact: true }).first();
    if (await q.count()) { await q.click(); await C.settle(page, 1500); }
    const heads = await dlg.locator('thead th').allInnerTexts();
    const noIdx = heads.findIndex(h => h.trim() === '전표번호');
    const rows = dlg.locator('tbody tr').filter({ hasText: partner });
    const n = await rows.count();
    const texts = (await rows.allInnerTexts()).slice(0, 5).map(t => t.replace(/\s+/g, ' ').trim());
    io.obs(`${label} 목록 — 공급처 줄 수`, n);
    texts.forEach((t, i) => io.obs(`${label} 목록 줄 ${i + 1}`, t));
    await io.shot(page, `${label}-목록`);
    let docNo = null;
    if (n && noIdx >= 0) docNo = (await rows.first().locator('td').nth(noIdx).innerText()).trim();
    await page.keyboard.press('Escape');
    await page.waitForTimeout(600);
    return docNo;
}

// 발주서 → 매입전환(확인 창 「전환」) — 알림 「매입명세서 {번호} 가 생성되었습니다.」
async function convertPoToReceipt(io, page) {
    io.obs('매입전환 단추', await C.buttonState(page, '매입전환'));
    await C.btn(page, '매입전환').click();
    const dlgText = await C.dialogAnswer(page, '전환').catch(e => `(확인 창 없음: ${String(e).slice(0, 80)})`);
    io.obs('확인 창 글', dlgText);
    const sn = await C.snackbars(page, 3000);
    io.obs('매입전환 알림', sn.join(' | ') || '(알림 없음)');
    await io.shot(page, '매입전환-뒤');
    const m = sn.join(' ').match(/매입명세서\s+(\S+)\s+가\s+생성/);
    return { receiptNo: m ? m[1] : null, snack: sn };
}

// Pages/Purchase/PurchaseReceiptPage.razor — 경로 /purchases · 단추 확정(확인 창 「확정」) · 반품전환(확인 창 「전환」)
async function openReceipt(io, page, receiptNo) {
    await C.go(page, io.base, '/purchases');
    await C.openFromList(page, receiptNo);
    io.obs('불러온 매입명세서 화면 합계', (await C.bodyLinesWith(page, ['공급가액:', '부가세:', '합계:'], 3)).join(' / '));
}

async function confirmReceipt(io, page, opts) {
    io.obs('확정 단추(누르기 전)', await C.buttonState(page, '확정'));
    const b = C.btn(page, '확정');
    if (opts && opts.doubleClick) await b.dblclick({ timeout: 10000 }); else await b.click({ timeout: 10000 });
    const dlgText = await C.dialogAnswer(page, '확정').catch(e => `(확인 창 없음: ${String(e).slice(0, 80)})`);
    io.obs('확인 창 글', dlgText);
    const sn = await C.snackbars(page, 3500);
    io.obs('확정 알림', sn.join(' | ') || '(알림 없음)');
    io.obs('확정 단추(누른 뒤)', await C.buttonState(page, '확정'));
    await io.shot(page, '매입확정-뒤');
    return sn;
}

async function convertReceiptToReturn(io, page) {
    io.obs('반품전환 단추', await C.buttonState(page, '반품전환'));
    await C.btn(page, '반품전환').click();
    const dlgText = await C.dialogAnswer(page, '전환').catch(e => `(확인 창 없음: ${String(e).slice(0, 80)})`);
    io.obs('확인 창 글', dlgText);
    const sn = await C.snackbars(page, 3500);
    io.obs('반품전환 알림', sn.join(' | ') || '(알림 없음)');
    await C.settle(page, 2000);
    io.obs('반품전환 뒤 주소', page.url().replace(io.base, ''));
    await io.shot(page, '반품전환-뒤');
    const m = sn.join(' ').match(/반품 전환 완료\s*[—-]\s*(\S+?)\./);
    let returnId = null;
    try { returnId = new URL(page.url()).searchParams.get('id'); } catch (e) { returnId = null; }
    return { returnNo: m ? m[1] : null, returnId, snack: sn };
}

// Pages/Purchase/ReturnPage.razor — 경로 /returns?id= · 표 머리 반품수량 · 단추 저장 · 반품확정(확인 창 「반품확정」) · 반품취소(확인 창 「반품취소」)
async function openReturn(io, page, returnId) {
    await C.go(page, io.base, `/returns?id=${encodeURIComponent(returnId)}`);
    await C.settle(page, 2000);
    io.obs('반품 화면 합계', (await C.bodyLinesWith(page, ['공급가액:', '부가세:', '합계:'], 3)).join(' / '));
}

async function setReturnQtyAndSave(io, page, qty) {
    await C.gridType(page, '반품수량', 0, qty);
    io.obs('저장 전 합계', (await C.bodyLinesWith(page, ['공급가액:', '부가세:', '합계:'], 3)).join(' / '));
    await C.btn(page, '저장').click();
    const sn = await C.snackbars(page, 2500);
    io.obs('반품 저장 알림', sn.join(' | ') || '(알림 없음)');
    await io.shot(page, '반품-저장후');
    return sn;
}

async function returnAction(io, page, name) {
    io.obs(`${name} 단추(누르기 전)`, await C.buttonState(page, name));
    if ((await C.buttonState(page, name)) === '없음') return ['(단추 없음 — 누르지 못함)'];
    await C.btn(page, name).click();
    const dlgText = await C.dialogAnswer(page, name).catch(e => `(확인 창 없음: ${String(e).slice(0, 80)})`);
    io.obs('확인 창 글', dlgText);
    const sn = await C.snackbars(page, 3500);
    io.obs(`${name} 알림`, sn.join(' | ') || '(알림 없음)');
    await io.shot(page, `${name}-뒤`);
    return sn;
}

// ───────────── 관찰 화면(쓰기 0) ─────────────

// Pages/Stock.razor — 경로 /stock · 「품목명 검색」 · 조회
async function observeStock(io, page, item) {
    await C.go(page, io.base, '/stock');
    const s = page.getByLabel('품목명 검색', { exact: false }).first();
    if (await s.count()) { await s.fill(item); await page.keyboard.press('Enter'); }
    const q = C.btn(page, '조회'); if (await q.count()) await q.click();
    await C.settle(page, 2000);
    const heads = (await page.locator('thead th').allInnerTexts().catch(() => [])).map(x => x.trim()).filter(Boolean);
    io.obs('재고현황 머리글', heads.join(' | '));
    const rows = await C.rowsWith(page, item, 10);
    io.obs('재고현황 품목 줄', rows.length ? rows.join(' ‖ ') : '(줄 없음)');
    await io.shot(page, '재고현황');
}

// 경로만 열고 낱말이 든 줄을 읽는다 — 화면 이름 · 경로 = 각 .razor 의 @page
async function observePage(io, page, label, route, keywords) {
    await C.go(page, io.base, route);
    const q = C.btn(page, '조회'); if (await q.count()) { await q.click().catch(() => { }); await C.settle(page, 2000); }
    const heads = (await page.locator('thead th').allInnerTexts().catch(() => [])).map(x => x.trim()).filter(Boolean);
    if (heads.length) io.obs(`${label} 머리글`, heads.slice(0, 20).join(' | '));
    for (const k of [].concat(keywords)) {
        const rows = await C.rowsWith(page, k, 10);
        io.obs(`${label} 「${k}」 표 줄`, rows.length ? rows.join(' ‖ ') : '(표 줄 없음)');
    }
    const lines = await C.bodyLinesWith(page, keywords, 12);
    io.obs(`${label} 「${[].concat(keywords).join(' · ')}」 글 줄`, lines.length ? lines.join(' ‖ ') : '(없음)');
    await io.shot(page, label);
}

const PAGES = {
    회계장부: '/accounting/ledger',          // Pages/Finance/TrialBalancePage.razor
    대시보드: '/dashboard',                  // Pages/Dashboard.razor
    업체별원장: '/partners/ledger',           // Pages/Partner*
    지급: '/payments',                       // Pages/Finance/PaymentPage.razor
    매입현황: '/purchase-status',             // Pages/Purchase/PurchaseStatusPage.razor
    발주현황: '/purchase-order-status',       // Pages/Purchase/PurchaseOrderStatusPage.razor
    매입순위: '/purchase/ranking',            // Pages/Purchase/PurchaseRankingPage.razor
    매입통계: '/purchase/statistics',         // Pages/Purchase/PurchaseStatisticsPage.razor
    매입매출장: '/accounting/purchase-sales', // Pages/Finance/PurchaseSalesLedgerPage.razor
    부가세: '/accounting/vat',                // Pages/Finance/VatReportPage.razor
    수불부: '/stock/ledger',                  // Pages/Stock/*
    반품현황: '/return-status',               // Pages/Purchase/ReturnStatusPage.razor
    정합성검사: '/accounting/integrity',      // Pages/Finance/IntegrityCheckPage.razor
    월마감: '/accounting/monthly-closing'     // Pages/Finance/MonthlyClosingPage.razor
};

// Pages/Finance/PaymentPage.razor — 미지급금 표(거래처 · 미지급금 · 전표 보기) · 지급 창(지급 금액 · 결제수단 · 지급 처리)
async function observePayables(io, page, partner) {
    await C.go(page, io.base, PAGES.지급);
    io.obs('지급 화면 위 칸', (await C.bodyLinesWith(page, ['총 미지급금', '미지급 거래처', '연체 거래처'], 6)).join(' ‖ '));
    const rows = await C.rowsWith(page, partner, 10);
    io.obs('미지급 표 거래처 줄', rows.length ? rows.join(' ‖ ') : '(줄 없음)');
    await io.shot(page, '지급-미지급표');
    return rows.length;
}

async function openPartnerDocs(io, page, partner) {
    const row = page.locator('tr').filter({ hasText: partner }).first();
    await row.getByRole('button', { name: '전표 보기', exact: true }).click({ timeout: 15000 });
    await C.settle(page, 1500);
    const dlg = page.locator('.mud-dialog').last();
    const rows = (await dlg.locator('tbody tr').allInnerTexts().catch(() => [])).map(t => t.replace(/\s+/g, ' ').trim());
    io.obs('전표 보기 창 줄', rows.length ? rows.join(' ‖ ') : '(줄 없음)');
    await io.shot(page, '지급-전표보기');
    return dlg;
}

module.exports = {
    newPurchaseOrder, readListTop, convertPoToReceipt, openReceipt, confirmReceipt, convertReceiptToReturn,
    openReturn, setReturnQtyAndSave, returnAction, observeStock, observePage, observePayables, openPartnerDocs, PAGES
};
