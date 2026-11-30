// 🔴 2026-11-29 §19 고침 6 ⑥ (PR #1058 · [3-V] 고침 5 재확인 V-3) — 스모크 **쓰기 관문**.
//
// 왜 생겼나 — 고침 5 ① 이 스모크 다섯 묶음(e2e-run · evf-load · evf-no-load · pipeline · test)에 멱등키를 실었다.
//   그 전에는 키가 없어 생성이 400 으로 **끊겼다**. 키를 실은 뒤로는 매번 새 키라 생성이 통과하고 /confirm 까지
//   가서 stock_ledger · 월요약에 줄이 **쌓인다**. 그 원장은 INSERT ONLY(헌법 #3)라 **지울 수 없다**.
//   이 PC 의 기본값은 실물 3306 이고 CI 는 이 묶음을 돌리지 않는다 ⇒ 사람이 손으로 돌릴 때만 터진다.
//
// 🔴 2026-11-29 §21 고침 8 ④ ([3-V] 고침 7 N-3 덧 · 기준 글 바로잡음) — 아래 기준 글은 **실제보다 세다.**
//   ⬛ 원문 보존: 「기준 — **관문이 없는 꼴로는 한 줄도 쓰지 않는다.**」
//   실제 기준은 「**원장(stock_ledger·journal_*)에 안 쌓으면 동의 없이 쓴다**」 다. [3-V] 실측에서 동의 없이
//   `POST /api/items`(스크립트 글자가 든 이름) · `POST /api/partners`(10000자) · `POST /api/purchase/receipts`
//   (음수·0원 **초안**)가 서버까지 **갔고** 원장 줄은 **0** 이었다. 그렇게 고른 까닭은 EVF 6대 영역(악의·혼돈·
//   무지)이 **거절을 기대하는 두드림**으로만 재지는데 그것까지 막으면 베타 절대 게이트가 0건이 되기 때문이다(W-4).
//   ⇒ 「한 줄도」 는 **원장 길에서만** 참이다. 고침 8 ③ 이 그 「원장 길」 을 글자에서 **길 목록**으로 옮겼다.
// 기준 — **관문이 없는 꼴로는 한 줄도 쓰지 않는다.**
//   ⓐ 명시 동의: HITPAN_SMOKE_ALLOW_WRITE=1 이 없으면 쓰지 않고 멈춘다(사람 말로 까닭을 찍는다).
//      「시험 테넌트인지 스스로 알아본다」 가 아니라 **사람의 명시 동의**를 고른 까닭 — 대상이 시험인지를
//      스크립트가 판정하려면 그 판정을 위해 먼저 서버에 물어야 하고(그 응답을 믿는 꼴), 사원 수 같은 어림으로
//      재면 「운영인데 비어 있는 새 고객사」 를 시험으로 볼 수 있다. 사람이 1을 넣는 동작이 가장 가르기 쉽고,
//      무엇보다 **기본값이 「쓰지 않음」** 이 된다(실수의 방향이 안전한 쪽).
//   ⓑ 운영 꼴 주소는 동의가 있어도 거절한다(헌법 #39 운영 직접 수술 금지). 동의 하나가 운영을 열어 주면
//      관문이 아니다.
//   ⓒ 멈출 때는 exitCode 1 — 사람이 「돌았는데 아무 일도 없었다」 를 성공으로 읽지 않게.
//
// ───────────────────────────────────────────────────────────────────────────────
// 🔴 2026-11-29 §20 고침 7 ① (PR #1058 · [3-V] 고침 6 W-1·W-2·W-4) — **자리를 내린다.**
//
// ⬛ 고침 6 의 꼴(보존) — 관문을 다섯 파일의 `(async () => {` **첫 줄**에서 불렀다. 그 꼴의 두 구멍:
//   ㉠ **EVF 를 막는 게 아니라 죽였다.** evf-load · evf-no-load 는 원장에 **안 쓴다**(부하는 GET /api/stock ·
//      GET /api/partners · 나머지 POST 는 없는 Id 거나 400/401/404 **거절을 합격으로 기대**하는 칸이다).
//      그런데 머리에서 멈추니 동의가 없으면 **악의·혼돈·무지·노후 측정이 0건 · exit 1**. EVF 6대 영역은
//      사장님 품질 헌법의 **베타 출시 절대 게이트**다 — 읽기·거절 기대 칸은 동의 없이 돌아야 한다.
//   ㉡ **정작 원장에 쓰는 파일이 관문 밖이었다.** 같은 폴더 extended.mjs 가 POST /api/stock/adjust(+1) ·
//      POST /api/bom/assemble · POST /api/purchase/returns/{id}/confirm(cancelStockEffect) 를 **성공을
//      기대하고** 부른다. click-test.mjs 는 화면으로 BOM 저장까지 누른다. ⇒ V-3 는 「닫혔다」 고 적혔으나
//      **닫히지 않았다.**
//
// 고침 7 의 꼴 — 관문을 **쓰는 호출 바로 앞**(각 파일의 HTTP 들목 함수 안)에서 부른다.
//   · 기본값은 **막는다**: 쓰기 동작(POST·PUT·PATCH·DELETE)이면 동의를 묻는다.
//   · 읽기(GET·HEAD·OPTIONS)와 로그인(/api/auth/…)은 **그냥 지난다** — 업무 자료를 만들지 않는다.
//   · 거절을 기대하는 두드림은 호출 자리에서 `{ rejectExpected: true }` 로 **밝혀서** 지난다.
//     그 밝힘은 **EVF 측정 파일(evf-*.mjs)에서만** 허용한다(S7 닻이 그 자리를 지킨다).
//   ⇒ 파일 수·파일 이름과 무관하게 걸리고, EVF 는 살아서 측정한다.
// ───────────────────────────────────────────────────────────────────────────────

// ⬛ 고침 6 의 꼴(보존): `const BANNED_HOSTS = ['demo.hitpan.kr'];` + `where.includes(h)`
//   → 실측(고침 6 W-2)에서 `DEMO.hitpan.kr` · `Demo.HitPan.kr` · `{고객사}.hitpan.kr` · `hitpan-{계정}.kr` ·
//     `*.trycloudflare.com` · `192.168.x` 가 **전부 통과**했다. 대소문자를 가리고 한 이름만 봤기 때문이다.
// 고침 7 ② — **소문자로 내려 견주고** 목록을 넓힌다. 누구의 주소인지 사람 말로 함께 적는다.
const BANNED_HOST_RULES = [
  // 🔴 2026-11-29 §21 고침 8 ② ([3-V] 고침 7 N-2) — **호스트를 못 읽으면 멈춘다.**
  //   ⬛ 고침 7 의 꼴(보존): 이 칸이 없었다 ⇒ 스킴 없는 `demo.hitpan.kr:5257` 이 `[호스트 (없음)]` 을
  //      **찍고도 지났다**(`new URL` 이 `demo.hitpan.kr:` 을 스킴으로 읽어 호스트가 빈칸이 된다).
  //   실해는 N-1 보다 작다(그 주소로는 `fetch` 가 길을 못 읽어 쓰기가 안 간다). 그러나 **고침 6 은 멈췄고**,
  //   무엇보다 이 차수가 내내 쓴 원칙이 「**못 읽으면 막는 쪽**」 이다 — 어디로 쓰는지 모르면 쓰지 않는다.
  { why: '주소에서 호스트를 읽지 못했다 — 어디로 쓰는지 모르면 쓰지 않는다', test: (h) => h === '' },
  { why: '히트판 도메인(운영·시연 · demo 를 포함한 모든 하위 이름)', test: (h) => h === 'hitpan.kr' || h.endsWith('.hitpan.kr') },
  { why: '원클릭 설치가 만드는 고객사 도메인 꼴 hitpan-{계정명}.kr', test: (h) => /^hitpan-[^.]+\.kr$/.test(h) },
  { why: 'cloudflared 터널 주소(남의 PC 로 이어진다)', test: (h) => h === 'trycloudflare.com' || h.endsWith('.trycloudflare.com') },
  { why: '사설 IP — 이 PC 가 아닌 다른 PC', test: (h) => /^10\./.test(h) || /^192\.168\./.test(h) || /^172\.(1[6-9]|2\d|3[01])\./.test(h) },
];

/**
 * 🔴 2026-11-29 §21 고침 8 ① ([3-V] 고침 7 N-1 — **좁은 되돌림**) — 호스트 **끝의 점**을 떼고 견준다.
 *
 * ⬛ 고침 7 의 꼴(보존): `return new URL(raw).hostname.toLowerCase();` — 끝의 점이 그대로 남았다.
 * 까닭 — `http://demo.hitpan.kr./api` · `http://gisskso.hitpan.kr.:5257` 의 끝 점은 **유효한 DNS 이름**(뿌리까지
 *   적은 꼴)이고 `fetch` 가 받아들여 **같은 서버로 간다**. 그런데 `hostname` 은 `demo.hitpan.kr.` 을 돌려주고
 *   `endsWith('.hitpan.kr')` 는 거짓이 되어 **운영 판정을 통째로 지났다**(#39).
 *   고침 6 의 `where.includes('demo.hitpan.kr')` 는 날 글자를 봐서 이 꼴을 **멈췄다** ⇒ 고침 7 이 놓친 되돌림이다.
 * 경계는 손대지 않는다 — `172.15`·`172.32`·`127.0.0.1` 은 사설/남의 PC 가 아니라 **통과가 맞다**([3-V] 실측).
 */
const stripTrailingDot = (host) => host.replace(/\.+$/, '');

/** 주소에서 **소문자 호스트 이름**만 뽑는다. 주소 꼴이 아니면 글자 전체를 소문자로 본다. */
function hostOf(target) {
  const raw = String(target ?? '').trim();
  try {
    return stripTrailingDot(new URL(raw).hostname.toLowerCase());
  } catch {
    return stripTrailingDot(raw.toLowerCase());
  }
}

/** 사람이 보게 「어느 주소로 쓴다」 를 한 줄로 만든다(고침 7 ② — 멈출 때도, 지날 때도 찍는다). */
function whereLine(target) {
  const raw = String(target ?? '').trim();
  const host = hostOf(target);
  if (!raw) return '(주소 미확인)';
  return `${raw}  [호스트 ${host || '(없음)'}]`;
}

const WRITE_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

// ───────────────────────────────────────────────────────────────────────────────
// 🔴 2026-11-29 §21 고침 8 ③ ([3-V] 고침 7 N-3) — **원장에 쌓이는 길에서는 「거절 기대」 밝힘을 받지 않는다.**
//
// ⬛ 고침 7 의 꼴(보존): `if (opts.rejectExpected) { console.log(…건너뜀…); return; }` — 길을 **안 보고**
//   밝힘만 보고 지나게 했다. [3-V] 변이 Y-1 실측: `evf-load.mjs` 에 `probeCall('POST','/api/stock/adjust',…)`
//   **한 줄**을 넣으니 닻 **9/9 초록**이고 동작으로도 관문을 지나 **요청이 서버까지 갔다**(동의 없음).
//   명세서의 「성공 기대 쓰기는 apiCall 로 쓴다」 는 **약속이고 관문이 아니다**(「게이트는 글자가 아니라 동작」).
//
// 그래서 **길로 가린다.** 아래 목록은 내가 레포에서 **원장에 INSERT 하는 입구를 거슬러 세어** 정했다(근거는
// 개발명세서 §21-3 표 — 입구 24개). 두 갈래로 쓴다:
//   · Dapper 생 SQL `INSERT INTO stock_ledger` / `AutoJournalHelper.InsertEntryAsync·InsertLineAsync`
//   · **EF 리포지토리** `Repository<StockLedger>().AddAsync(...)` — 생 SQL grep 만으로는 매입·출고 **확정이 빠진다**
// 🔴 넓게 잡는다 = **못 읽으면 막는 쪽**. 원장에 안 쌓는데 걸리는 자리(급여 전표 확정·취소 · 이관 preview·
//   reconcile · `*/convert-to-*`)가 있는 것을 알고 둔다 — 그 쪽으로 틀리면 **관문을 더 요구**할 뿐이고,
//   빠뜨리는 쪽으로 틀리면 지울 수 없는 원장이 쌓인다.
const LEDGER_WRITE_PATHS = [
  { why: '재고 원장 직접 조정·창고 이동(stock_ledger)', test: (p) => /^\/api\/stock\/(adjust|transfer)$/.test(p) },
  { why: 'BOM 조립·해체(자재 OUT + 완제품 IN + 분개)', test: (p) => /^\/api\/bom\/(assemble|disassemble)$/.test(p) },
  { why: '전표 확정·확정취소(stock_ledger + journal_*)', test: (p) => /\/(confirm|bulk-confirm|cancel)$/.test(p) },
  { why: '전표 전환 — 확정 사슬에 붙는 자리', test: (p) => /\/convert-to-/.test(p) },
  { why: 'BOM 부족 알림 자동발주(autoReceive 로 매입확정까지 간다)', test: (p) => /^\/api\/bom\/alerts\/[^/]+\/order/.test(p) },
  { why: '판매 자동발주(autoReceive 로 매입확정까지 간다)', test: (p) => /^\/api\/sales\/auto-orders/.test(p) },
  { why: '수금·지급(journal_entries + journal_lines)', test: (p) => /^\/api\/(collections|payments)(\/|$)/.test(p) },
  { why: '경비 처리 승인(분개)', test: (p) => /^\/api\/finance\/expenses\/[^/]+\/process$/.test(p) },
  { why: '급여 지급(분개)', test: (p) => /^\/api\/payroll\/(slips|severance)\/[^/]+\/pay$/.test(p) },
  { why: '세금계산서 취소(분개)', test: (p) => /^\/api\/sales\/tax-invoices\/[^/]+\/cancel$/.test(p) },
  { why: '레거시 MDB 이관 — 원장을 벌크로 적재한다', test: (p) => /^\/api\/migration\/legacy-mdb/.test(p) },
  // 🔴 2026-11-29 §22 고침 9 ([3-V] 짧은 재확인 조-1) — **판매 전표 삭제가 원장을 쌓는 길인데 목록에 없었다.**
  //   `DELETE /api/sales/deliveries/{id}` → `SalesService.DeleteDeliveryAsync` 는 `status == "confirmed"` 면
  //   `CancelConfirmedDeliveryAsync` 로 간다 = `INSERT INTO stock_ledger` 2자리 + 분개(역 원장을 **쌓는다** · #3).
  //   길 글자가 `/confirm`·`/cancel` 로 끝나지 않아 위 3번 규칙이 못 봤고, 관문이 **「원장 길 아님」을 거짓으로 찍었다.**
  //   넓게 잡는다(쓰기 동사 전부) = 못 읽으면 막는 쪽 — 수정 저장(PUT)으로 틀리면 관문을 더 요구할 뿐이다.
  { why: '판매 전표 삭제 — 확정분이면 확정취소 사슬로 역 원장을 쌓는다', test: (p) => /^\/api\/sales\/deliveries\/[^/]+$/.test(p) },
];

/** 그 길이 **원장에 쌓이는 길**인가. 질의문자열은 떼고 소문자로 견준다. */
function ledgerRuleOf(path) {
  const p = String(path ?? '').split('?')[0].toLowerCase();
  return LEDGER_WRITE_PATHS.find((r) => r.test(p)) ?? null;
}

/** 관문이 **부르지 않고 건너뛴** 원장 길 — 사람이 끝에서 「안 쟀음」 을 셀 수 있게 모아 둔다. */
const skippedLedgerCalls = [];
export const ledgerSkips = () => skippedLedgerCalls.slice();
// ───────────────────────────────────────────────────────────────────────────────

/** 통과 안내를 한 번만 찍기 위한 표시(멈춤 안내는 언제나 찍는다). */
let announced = false;

/** 로그인·토큰 들목 — 업무 자료를 만들지 않으므로 관문을 지나지 않는다. */
function isAuthPath(path) {
  return String(path ?? '').toLowerCase().startsWith('/api/auth/');
}

/**
 * 쓰기(POST · 확정) 전에 부른다. 동의가 없거나 운영 꼴이면 **쓰지 않고 멈춘다**.
 * @param {string} target 이 스모크가 두드리는 주소(예: http://localhost:5257)
 * @param {string} name   스모크 이름(사람이 읽을 안내에 쓴다)
 * @param {string} [what] 지금 부르려던 **그 호출**(예: `POST /api/stock/adjust`) — 고침 7 ① 에서 더했다.
 */
export function requireWriteConsent(target, name, what) {
  const host = hostOf(target);
  const rule = BANNED_HOST_RULES.find((r) => r.test(host));
  const call = what ? `   멈춘 자리: ${what}` : null;

  if (rule) {
    console.error(`\n🔴 ${name} — 멈췄습니다. 쓰지 않았습니다.`);
    console.error(`   이 스모크는 전표를 만들고 확정까지 합니다. 그 기록은 재고 원장에 쌓이고 지울 수 없습니다.`);
    console.error(`   쓰려던 주소: ${whereLine(target)}`);
    console.error(`   이 주소는 ${rule.why} 입니다.`);
    if (call) console.error(call);
    console.error(`   남의 자료가 있는 곳에는 어떤 경우에도 쓰지 않습니다. 시험용 주소로 바꿔서 다시 실행해 주세요.\n`);
    process.exit(1);
  }

  if (process.env.HITPAN_SMOKE_ALLOW_WRITE !== '1') {
    console.error(`\n🔴 ${name} — 멈췄습니다. 쓰지 않았습니다.`);
    console.error(`   이 스모크는 거래처·상품·전표를 **실제로 만들고 확정**합니다. 확정된 전표의 재고 기록은`);
    console.error(`   지울 수 없으므로, 실제로 쓰는 데이터베이스에 돌리면 되돌릴 방법이 없습니다.`);
    console.error(`   쓰려던 주소: ${whereLine(target)}`);
    if (call) console.error(call);
    console.error(`   지워도 되는 시험용 데이터베이스가 맞다면, 아래처럼 한 번 더 뜻을 밝히고 실행해 주세요.`);
    console.error(`     HITPAN_SMOKE_ALLOW_WRITE=1 node tools/smoke-test/<파일>.mjs\n`);
    process.exit(1);
  }

  // 통과 안내는 **한 번만** 찍는다 — 쓰기마다 찍으면(실측에서 20번) 사람이 안내를 읽지 않게 된다.
  if (announced) return;
  announced = true;
  console.log(`🟡 ${name} — 쓰기 동의 확인됨(HITPAN_SMOKE_ALLOW_WRITE=1)`);
  console.log(`   쓰는 주소: ${whereLine(target)}`);
  if (call) console.log(`   첫 쓰기 호출: ${what}`);
  console.log(`   이 실행은 전표를 만들고 확정합니다. 확정된 재고 기록은 지울 수 없습니다.`);
}

/**
 * 🔴 고침 7 ① — **쓰는 호출 바로 앞**에서 부르는 관문. 각 스모크의 HTTP 들목 함수 안에서 호출한다.
 *
 * · 읽기(GET·HEAD·OPTIONS)·로그인은 **그냥 지난다** ⇒ EVF 읽기 측정은 동의 없이 돈다.
 * · 거절을 기대하는 두드림은 `{ rejectExpected: true }` 로 밝히면 지난다(EVF 측정 파일 전용 · S7 닻).
 * · 그 밖의 쓰기는 **동의 없으면 멈춘다** — 파일 이름·파일 수와 무관하다.
 *
 * @param {string} target 두드리는 주소
 * @param {string} name   스모크 이름
 * @param {string} method HTTP 동작
 * @param {string} path   길(예: `/api/stock/adjust`)
 * @param {{rejectExpected?: boolean}} [opts] 거절 기대 두드림 밝힘
 * @returns {boolean} **불러도 되는가.** 거짓이면 호출자는 그 요청을 **보내지 않고** 다음 칸으로 간다.
 *   (고침 8 ③ 에서 돌려주는 값이 생겼다 — 고침 7 까지는 돌려주는 값이 없었다. 값을 안 보는 옛 호출자는
 *    그대로 돈다: 원장 길이 아닌 자리에서는 언제나 참이고, 막아야 할 자리에서는 `process.exit(1)` 이 먼저다.)
 */
export function guardWriteCall(target, name, method, path, opts = {}) {
  const verb = String(method ?? 'GET').toUpperCase();
  if (!WRITE_METHODS.has(verb)) return true;      // 읽기 — 지난다
  if (isAuthPath(path)) return true;              // 로그인 — 업무 자료 아님

  // 🔴 고침 8 ③ — **원장 길이 먼저다.** 밝힘보다 길을 먼저 본다(밝힘으로 둘러대는 길을 닫는다).
  const ledger = ledgerRuleOf(path);
  if (ledger && opts.rejectExpected) {
    const host = hostOf(target);
    const banned = BANNED_HOST_RULES.find((r) => r.test(host));
    if (banned || process.env.HITPAN_SMOKE_ALLOW_WRITE !== '1') {
      // 멈추지 않고 **이 칸만 안 재고 지나간다** — EVF 6대 영역은 베타 절대 게이트라 죽이면 안 된다(W-4).
      //   그러나 요청은 **보내지 않는다**: [3-V] 가 적발한 것이 바로 「동의 없이 서버까지 갔다」 였다.
      console.error(`\n🔴 ${name} — 이 칸은 **안 쟀습니다**. 부르지 않았습니다.`);
      console.error(`   ${verb} ${path} — ${ledger.why} 입니다 = 재고·회계 원장에 줄이 쌓이는 길입니다.`);
      console.error(`   원장은 지울 수 없으므로(INSERT ONLY · 헌법 #3), 「거절될 것을 기대한다」 는 밝힘만으로는 부르지 않습니다.`);
      console.error(`   두드리려던 주소: ${whereLine(target)}`);
      if (banned) console.error(`   이 주소는 ${banned.why} 입니다 — 동의가 있어도 부르지 않습니다.`);
      else console.error(`   지워도 되는 시험용 데이터베이스가 맞다면 HITPAN_SMOKE_ALLOW_WRITE=1 을 붙여 다시 실행해 주세요.`);
      console.error(`   나머지 측정은 이어서 돕니다.\n`);
      skippedLedgerCalls.push(`${verb} ${path}`);
      return false;
    }
    // 동의가 있다 — 주소 검사·안내까지 그대로 지나게 한다(밝힘으로 건너뛰지 않는다).
    requireWriteConsent(target, name, `${verb} ${path}`);
    return true;
  }

  if (opts.rejectExpected) {
    // 원장에 **안 쌓는** 길의 밝혀 둔 두드림 — 로그에 남겨 사람이 눈으로 셀 수 있게 한다.
    console.log(`   · 관문 건너뜀(거절 기대 두드림 · 원장 길 아님): ${verb} ${path}`);
    return true;
  }

  requireWriteConsent(target, name, `${verb} ${path}`);
  return true;
}

/** 거절 기대 두드림 밝힘 — 호출 자리에서 이 상수를 넘긴다(글자가 짧아 눈에 띈다). */
export const REJECT_EXPECTED = Object.freeze({ rejectExpected: true });
