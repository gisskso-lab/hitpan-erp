// EVF 부하·장애 테스트 — 6대 영역
// 영역1: 부하 (동시 50사용자)
// 영역2: 장애 (DB 연결 끊김 시뮬레이션 → 타임아웃 감지)
// 영역3: 악의 (SQL인젝션, JWT위조, tenant월경)
// 영역4: 혼돈 (중복 확정, 잘못된 순서)
// 영역5: 무지 (경계값, 잘못된 입력)
// 영역6: 노후 (대용량 조회)

import autocannon from 'autocannon';
import { randomUUID } from 'crypto';
import { guardWriteCall, REJECT_EXPECTED, ledgerSkips } from './write-gate.mjs';

const API = 'http://localhost:5257';
const TOKEN = process.env.TOKEN;

// 🔴 2026-11-29 §18 고침 5 ① (PR #1058 · [4] 재확인 P1-NEW) — 저장·확정 입구는 서버에서 멱등키를 요구한다.
//   키가 없으면 미들웨어가 본문을 보기도 전에 400 {error:"idempotency_key_required"} 를 돌려주므로,
//   아래 혼돈·무지 칸(서버 본문 검증을 겨누는 칸)이 **서버 검증이 전부 사라져도 초록**이 된다.
//   EVF 6대 영역은 베타 출시 절대 게이트다(사장님 품질 헌법) ⇒ 거짓 초록을 그대로 둘 수 없다.
//   ⓐ 호출마다 다른 키(같은 키면 캐시 적중이 둘째 칸을 가린다) ⓑ 멱등 거절로 온 400 은 합격이 아니다.
const idem = () => randomUUID().replaceAll('-', '');
const notIdemReject = (r) => !/idempotency/i.test(String(r.raw ?? ''));

// 🔴 2026-11-29 §19 고침 6 ② (PR #1058 · [4] 고침 5 재확인 P1-B) — 혼돈 칸이 **겨눈 까닭**으로 400 을 받았는지
//   되짚는다. 닻은 서버 DTO 의 안내 문구다
//   (src/HitPan.Application/DTOs/Purchase/CreateReceiptRequest.cs — [Range] "수량은 0보다 커야 합니다." ·
//    "단가는 0보다 커야 합니다."). notIdemReject 는 멱등 거절 하나만 걸러내므로 이것과 함께 써야 한다.
const aimsAt = (r, word) => String(r.raw ?? '').includes(word);

// 🔴 고침 6 ② — 실재하는 거래처·품목·창고를 하나씩 읽어 온다. 못 읽으면 null → 그 칸은 「못 쟀다」 로 빨개진다
//   (없는 Id 로 겨누면 400 의 까닭이 품목·창고 가드일 수 있어, 겨눈 검증이 사라져도 초록이 된다).
async function realRefs() {
  const rows = (r) => (Array.isArray(r.body) ? r.body : (Array.isArray(r.body?.items) ? r.body.items : []));
  const ps = await apiCall('GET', '/api/partners');
  const its = await apiCall('GET', '/api/items');
  const whs = await apiCall('GET', '/api/warehouses');
  const p = rows(ps)[0];
  const it = rows(its)[0];
  const wh = rows(whs).find((w) => w.isActive) ?? rows(whs)[0];
  const partnerId = p?.partnerId ?? p?.id;
  const itemId = it?.itemId ?? it?.id;
  const warehouseId = wh?.warehouseId ?? wh?.id;
  if (!partnerId || !itemId || !warehouseId) return null;
  return { partnerId, itemId, warehouseId };
}

const results = [];
function log(area, name, ok, detail) {
  // 🔴 2026-11-29 §21 고침 8 ③ — 관문이 **부르지 않은** 칸은 PASS 도 FAIL 도 아니다.
  //   거짓 초록(안 쟀는데 통과로 셈)도, 거짓 빨강(사람이 게이트를 끄게 만드는 쪽 · [3-V] N-5)도 만들지 않는다.
  if (ok === 'skip') {
    console.log(`[SKIP][${area}] ${name} — ${detail}`);
    results.push({ area, name, ok: true, skipped: true, detail });
    return;
  }
  const mark = ok ? 'PASS' : 'FAIL';
  console.log(`[${mark}][${area}] ${name} — ${detail}`);
  results.push({ area, name, ok, detail });
}

async function apiCall(method, path, body, headers = {}, gate = {}) {
  // 🔴 고침 7 ① — **쓰는 호출 바로 앞** 관문. 이 파일의 쓰기는 전부 **거절을 기대하는 두드림**이라
  //   호출 자리에서 REJECT_EXPECTED 로 밝힌다. 읽기 측정(GET)은 동의 없이 돈다 ⇒ EVF 가 죽지 않는다.
  // 🔴 2026-11-29 §21 고침 8 ③ ([3-V] 고침 7 N-3) — 관문의 **판정을 지킨다.**
  //   ⬛ 고침 7 의 꼴(보존): `guardWriteCall(API, …, gate);` — 돌려주는 값을 안 봤다. 그래서 원장 길도
  //      밝힘 한 글자로 지나 **요청이 서버까지 갔다**. 이제 관문이 거짓을 돌려주면 **fetch 를 하지 않는다.**
  if (!guardWriteCall(API, 'EVF 부하·장애 스모크', method, path, gate)) {
    return { ok: false, status: 0, body: null, raw: '', gateSkipped: true };
  }
  const h = { 'Content-Type': 'application/json', Authorization: `Bearer ${TOKEN}`, ...headers };
  const opts = { method, headers: h };
  if (body !== undefined) opts.body = JSON.stringify(body);
  const r = await fetch(`${API}${path}`, opts);
  const text = await r.text();
  let json;
  try { json = text ? JSON.parse(text) : null; } catch { json = text; }
  return { ok: r.ok, status: r.status, body: json, raw: text };
}

// 🔴 2026-11-29 §20 고침 7 ① ([3-V] 고침 6 W-4) — **거절을 기대하는 두드림**은 이 이름으로만 부른다.
//   이 파일의 쓰기 호출은 전부 ⓐ 없는 Id 거나 ⓑ 일부러 틀린 값을 보내 **400/401/404 거절을 합격으로 기대**하거나
//   ⓒ 지울 수 있는 품목 마스터다 — 재고 원장에 쌓는 칸이 0 이다. 그래서 동의 없이도 **측정은 돈다**(EVF 는
//   사장님 품질 헌법의 베타 절대 게이트). 반대로 **성공을 기대하는 쓰기를 새로 더하면** apiCall 로 부르게 되고
//   그때는 관문이 동의를 묻는다 = 기본값이 「막는다」 쪽이다.
const probeCall = (method, path, body, headers = {}) => apiCall(method, path, body, headers, REJECT_EXPECTED);

// 🔴 2026-11-29 §21 고침 8 ③ — **원장 길**(확정·조정·조립·분개) 두드림은 이 이름으로만 부른다.
//   이름이 관문은 아니다 — 관문은 길로 가린다(write-gate 의 LEDGER_WRITE_PATHS). 이 이름이 하는 일은 둘:
//   ⓐ 읽는 사람에게 「이 칸은 동의가 없으면 **안 쟀다**」 를 알린다 ⓑ 닻(S7)이 **plain `probeCall` + 원장 길** 을
//      빨강으로 잡게 해, 새 원장 길이 밝힘 한 글자로 조용히 들어오는 것을 막는다.
const ledgerProbeCall = (method, path, body, headers = {}) => apiCall(method, path, body, headers, REJECT_EXPECTED);
/** 관문이 안 부른 칸인가 — 그러면 PASS/FAIL 이 아니라 `'skip'` 으로 적는다. */
const gateSkipped = (r) => r?.gateSkipped === true;
const skipNote = '안 쟀음 — 원장 길이라 관문이 부르지 않았다(HITPAN_SMOKE_ALLOW_WRITE=1 이면 잰다)';

// ─────────────────────────────────────────
// 영역1: 부하 — 동시 50사용자, 10초
// ─────────────────────────────────────────
async function testLoad() {
  console.log('\n[영역1: 부하] 동시 50사용자 × 10초 — GET /api/stock');
  return new Promise((resolve) => {
    const instance = autocannon({
      url: `${API}/api/stock`,
      connections: 50,
      duration: 10,
      headers: { Authorization: `Bearer ${TOKEN}` },
    }, (err, result) => {
      if (err) { log('부하', '50동시 /api/stock', false, err.message); resolve(); return; }
      const p99 = result.latency.p99;
      const rps = result.requests.average;
      const errors = result.errors;
      const ok = p99 < 3000 && errors === 0;
      log('부하', '50동시 /api/stock 10초', ok,
        `RPS=${rps.toFixed(0)}, p99=${p99}ms, errors=${errors}, 2xx=${result['2xx']}`);

      console.log('\n[영역1: 부하] 동시 50사용자 × 10초 — GET /api/partners');
      const instance2 = autocannon({
        url: `${API}/api/partners`,
        connections: 50,
        duration: 10,
        headers: { Authorization: `Bearer ${TOKEN}` },
      }, (err2, result2) => {
        if (err2) { log('부하', '50동시 /api/partners', false, err2.message); resolve(); return; }
        const p99b = result2.latency.p99;
        const ok2 = p99b < 3000 && result2.errors === 0;
        log('부하', '50동시 /api/partners 10초', ok2,
          `RPS=${result2.requests.average.toFixed(0)}, p99=${p99b}ms, errors=${result2.errors}`);
        resolve();
      });
    });
  });
}

// ─────────────────────────────────────────
// 영역2: 장애 — 연결 타임아웃, 잘못된 포트
// ─────────────────────────────────────────
async function testFailure() {
  console.log('\n[영역2: 장애] 잘못된 포트 연결 시 타임아웃 감지');
  try {
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), 3000);
    await fetch('http://localhost:9999/api/stock', { signal: ctrl.signal });
    clearTimeout(timer);
    log('장애', '잘못된 포트 타임아웃 감지', false, '예외 발생 안 함 — 문제');
  } catch (e) {
    const ok = e.name === 'AbortError' || e.cause?.code === 'ECONNREFUSED';
    log('장애', '잘못된 포트 타임아웃/거부 감지', ok, `${e.name}: ${e.message?.slice(0, 80)}`);
  }

  // API 서버 헬스 확인
  const h = await apiCall('GET', '/health');
  log('장애', 'API 헬스체크 응답', h.ok, `HTTP ${h.status}`);
}

// ─────────────────────────────────────────
// 영역3: 악의 — SQL인젝션, JWT위조, tenant월경
// ─────────────────────────────────────────
async function testMalicious() {
  console.log('\n[영역3: 악의] SQL인젝션 / JWT위조 / tenant월경');

  // SQL 인젝션 — 검색 파라미터
  const sqli = await apiCall('GET', `/api/partners?search=' OR '1'='1`);
  const sqliOk = sqli.status !== 500;
  log('악의', "SQL인젝션 시도 (' OR '1'='1)", sqliOk,
    `HTTP ${sqli.status} — ${sqliOk ? '500 없음(안전)' : '500 발생(취약)'}`);

  // JWT 위조 — 가짜 토큰
  const fakeJwt = 'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJ0ZW5hbnRfaWQiOiJmYWtlLXRlbmFudCIsInJvbGUiOiJzeXN0ZW1fYWRtaW4ifQ.fakesignature';
  const jwtFake = await apiCall('GET', '/api/stock', undefined, { Authorization: `Bearer ${fakeJwt}` });
  log('악의', 'JWT 위조 토큰 차단', jwtFake.status === 401,
    `HTTP ${jwtFake.status} — ${jwtFake.status === 401 ? '차단됨(안전)' : '통과됨(취약)'}`);

  // JWT 없음 — 비인증 접근
  const noAuth = await apiCall('GET', '/api/stock', undefined, { Authorization: '' });
  log('악의', '인증 없는 접근 차단', noAuth.status === 401,
    `HTTP ${noAuth.status} — ${noAuth.status === 401 ? '차단됨(안전)' : '통과됨(취약)'}`);

  // tenant 월경 시도 — URL에 타 tenant_id 직접 삽입
  const crossTenant = await apiCall('GET', '/api/stock?tenantId=00000000-0000-0000-0000-000000000000');
  log('악의', 'URL tenant_id 월경 시도', crossTenant.status !== 500,
    `HTTP ${crossTenant.status} — ${crossTenant.status === 200 ? 'JWT tenant만 반영되면 안전' : crossTenant.status}`);

  // XSS 시도 — 상품명에 스크립트 주입
  const xss = await probeCall('POST', '/api/items', {
    itemCode: 'XSS-001', itemName: '<script>alert(1)</script>',
    itemType: 'product', unit: 'EA',
    salePrice: 100, purchasePrice: 80, stdPrice: 90, taxType: 'taxable'
  });
  const xssOk = xss.status === 400 || (xss.ok && !xss.raw.includes('<script>'));
  log('악의', 'XSS 스크립트 주입 차단', xssOk,
    `HTTP ${xss.status} — ${xss.status === 400 ? '입력검증 차단' : xss.ok ? '저장됨(출력시 이스케이프 필요)' : '오류'}`);
}

// ─────────────────────────────────────────
// 영역4: 혼돈 — 중복 확정, 없는 ID
// ─────────────────────────────────────────
async function testChaos() {
  console.log('\n[영역4: 혼돈] 중복 확정 / 없는 ID');

  // 없는 receiptId 확정 시도
  const fakeId = '00000000-0000-0000-0000-000000000000';
  // ⬛ 낡음 (고침 5 ①): apiCall('POST', …/confirm, {}) — 키 0. 확정 입구의 [IdempotencyKey] 는 이 PR 전부터
  //   있었으므로 이 두 칸은 고침 4 의 회귀가 아니라 **이전부터 거짓 초록**이었다.
  // 🔴 §21 고침 8 ③ — 확정은 **원장 길**이다(없는 Id 라도 길 자체가 그렇다) ⇒ ledgerProbeCall 로 부른다.
  const r = await ledgerProbeCall('POST', `/api/purchase/receipts/${fakeId}/confirm`, {}, { 'Idempotency-Key': idem() });
  log('혼돈', '없는 ID 확정 시도', gateSkipped(r) ? 'skip' : ((r.status === 404 || r.status === 400) && notIdemReject(r)),
    gateSkipped(r) ? skipNote : `HTTP ${r.status} — ${r.raw.slice(0, 100)}`);

  // 없는 delivery 확정
  const r2 = await ledgerProbeCall('POST', `/api/sales/deliveries/${fakeId}/confirm`, {}, { 'Idempotency-Key': idem() });
  log('혼돈', '없는 delivery 확정 시도', gateSkipped(r2) ? 'skip' : ((r2.status === 404 || r2.status === 400) && notIdemReject(r2)),
    gateSkipped(r2) ? skipNote : `HTTP ${r2.status} — ${r2.raw.slice(0, 100)}`);

  // 🔴 2026-11-29 §19 고침 6 ② ([4] 고침 5 재확인 P1-B) — 아래 두 칸은 **실재하는** 거래처·품목·창고로 겨눈다.
  //   ⬛ 낡음: items: [{ poItemId: null, itemId: fakeId, warehouseId: fakeId, qty: -5, … }]  ← 없는 Id
  //   까닭 — 없는 Id 를 보내면 400 의 까닭이 **품목·창고 테넌트 가드**(PurchaseService 의 첫 줄 · 그 가운데
  //   창고 쪽은 후9 가 이 PR 에서 넣은 기능)일 수 있다. 그러면 음수 수량·단가 0 을 겨눈 이 칸은 **그 검증이
  //   사라져도 초록**이고, 후9 가 자기 EVF 칸을 초록으로 만드는 꼴이 된다. notIdemReject 는 멱등 거절만 걸러낸다.
  //   ⇒ ⓐ 실재 Id 로 보내 가드가 낄 틈을 없애고 ⓑ 400 본문이 겨눈 까닭(수량·단가)을 가리키는지까지 본다.
  const refs = await realRefs();
  if (!refs) {
    log('혼돈', '음수 수량 매입 차단', false,
      '🔴 못 쟀다 — 실재 거래처·품목·창고를 못 읽어 400 의 까닭을 가릴 수 없다(마스터를 먼저 만들고 다시 재라)');
    log('혼돈', '단가 0원 매입 차단', false, '🔴 못 쟀다 — 같은 까닭');
    return;
  }

  // 음수 수량 매입 시도
  const r3 = await probeCall('POST', '/api/purchase/receipts', {
    poId: null, partnerId: refs.partnerId,
    receiptDate: new Date().toISOString().slice(0, 10),
    memo: '혼돈테스트',
    items: [{ poItemId: null, itemId: refs.itemId, warehouseId: refs.warehouseId, qty: -5, unitPrice: 1000, supplyAmount: -5000, vatAmount: -500 }]
  }, { 'Idempotency-Key': idem() });
  log('혼돈', '음수 수량 매입 차단',
    (r3.status === 400 || r3.status === 422) && notIdemReject(r3) && aimsAt(r3, '수량'),
    `HTTP ${r3.status} — ${r3.raw.slice(0, 160)}`);

  // 단가 0원 매입 시도
  const r4 = await probeCall('POST', '/api/purchase/receipts', {
    poId: null, partnerId: refs.partnerId,
    receiptDate: new Date().toISOString().slice(0, 10),
    memo: '단가0테스트',
    items: [{ poItemId: null, itemId: refs.itemId, warehouseId: refs.warehouseId, qty: 10, unitPrice: 0, supplyAmount: 0, vatAmount: 0 }]
  }, { 'Idempotency-Key': idem() });
  log('혼돈', '단가 0원 매입 차단',
    (r4.status === 400 || r4.status === 422) && notIdemReject(r4) && aimsAt(r4, '단가'),
    `HTTP ${r4.status} — ${r4.raw.slice(0, 160)}`);
}

// ─────────────────────────────────────────
// 영역5: 무지 — 경계값, 잘못된 입력
// ─────────────────────────────────────────
async function testIgnorance() {
  console.log('\n[영역5: 무지] 경계값 / 잘못된 입력');

  // 빈 body POST
  const r1 = await probeCall('POST', '/api/purchase/receipts', {}, { 'Idempotency-Key': idem() });
  log('무지', '빈 body POST 차단', r1.status === 400 && notIdemReject(r1),
    `HTTP ${r1.status} — ${r1.raw.slice(0, 100)}`);

  // 잘못된 날짜 형식
  const r2 = await probeCall('POST', '/api/purchase/receipts', {
    partnerId: '00000000-0000-0000-0000-000000000000',
    receiptDate: 'not-a-date',
    items: []
  }, { 'Idempotency-Key': idem() });
  log('무지', '잘못된 날짜형식 차단', r2.status === 400 && notIdemReject(r2),
    `HTTP ${r2.status} — ${r2.raw.slice(0, 100)}`);

  // 매우 긴 문자열
  const longStr = 'A'.repeat(10000);
  const r3 = await probeCall('POST', '/api/partners', {
    partnerName: longStr, partnerType: 'supplier',
    bizNo: '0000000000', phone: '02-0000-0000', address: '서울'
  });
  log('무지', '10000자 입력 차단', r3.status === 400 || r3.status === 413,
    `HTTP ${r3.status}`);

  // 존재하지 않는 엔드포인트
  const r4 = await apiCall('GET', '/api/nonexistent-endpoint-xyz');
  log('무지', '없는 엔드포인트 404', r4.status === 404,
    `HTTP ${r4.status}`);

  // 잘못된 UUID 형식
  const r5 = await apiCall('GET', '/api/items/not-a-valid-uuid');
  log('무지', '잘못된 UUID 형식 처리', r5.status === 400 || r5.status === 404,
    `HTTP ${r5.status}`);
}

// ─────────────────────────────────────────
// 영역6: 노후 — 대용량 페이지 조회
// ─────────────────────────────────────────
async function testAge() {
  console.log('\n[영역6: 노후] 대용량 페이지 조회 응답시간');

  const endpoints = [
    '/api/stock',
    '/api/partners',
    '/api/items',
    '/api/purchase/receipts',
    '/api/sales/deliveries',
    '/api/sales/tax-invoices',
  ];

  for (const ep of endpoints) {
    const start = Date.now();
    const r = await apiCall('GET', ep);
    const ms = Date.now() - start;
    const ok = r.ok && ms < 2000;
    log('노후', `${ep} 응답시간`, ok,
      `HTTP ${r.status}, ${ms}ms — ${ok ? '정상' : ms >= 2000 ? '2초 초과(느림)' : '오류'}`);
  }
}

// ─────────────────────────────────────────
// 실행
// ─────────────────────────────────────────
(async () => {
  // ⬛ 고침 6 ⑥ 의 꼴(보존): 여기 `requireWriteConsent(API, 'EVF 부하·장애 스모크')` 가 있었다 — **파일 머리**에서 막는 꼴.
  // 🔴 2026-11-29 §20 고침 7 ① ([3-V] 고침 6 W-1·W-4) — 관문을 **쓰는 호출 바로 앞**(api/apiCall 들목)으로 내렸다.
  //   까닭: 머리에서 막으면 읽기·거절 기대 측정까지 0건이 되고(EVF 는 베타 절대 게이트), 반대로 머리에 관문을
  //   안 적은 파일(extended.mjs)의 원장 쓰기는 그냥 지나갔다. 자리를 내리면 둘이 한 번에 닫힌다.
  if (!TOKEN) { console.error('TOKEN 환경변수 필요'); process.exit(2); }
  console.log('=== EVF 부하·장애 테스트 (6대 영역) ===\n');

  await testLoad();
  await testFailure();
  await testMalicious();
  await testChaos();
  await testIgnorance();
  await testAge();

  const failed = results.filter(r => !r.ok);
  // 🔴 §21 고침 8 ③ — **안 쟀음**을 PASS 에서 빼고 따로 센다(안 쟀는데 「전부 통과」 로 읽히면 안 된다).
  const skips = results.filter(r => r.skipped);
  const passed = results.length - failed.length - skips.length;
  console.log(`\n${'='.repeat(50)}`);
  console.log(`EVF 최종: ${passed}/${results.length - skips.length} PASS`
    + (skips.length > 0 ? ` · 🔴 안 쟀음 ${skips.length}칸(원장 길 관문 — ${ledgerSkips().join(' · ')})` : ''));

  const byArea = {};
  for (const r of results) {
    if (r.skipped) continue;   // §21 고침 8 ③ — 안 쟀음은 영역 점수에도 안 센다
    if (!byArea[r.area]) byArea[r.area] = { pass: 0, total: 0 };
    byArea[r.area].total++;
    if (r.ok) byArea[r.area].pass++;
  }
  for (const [area, s] of Object.entries(byArea)) {
    console.log(`  ${area}: ${s.pass}/${s.total}`);
  }

  if (failed.length > 0) {
    console.log('\n=== FAIL 항목 ===');
    failed.forEach(f => console.log(`  [${f.area}] ${f.name}: ${f.detail}`));
  }
  process.exit(failed.length === 0 ? 0 : 1);
})();
