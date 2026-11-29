// 🔴 2026-11-29 §19 고침 6 ⑥ (PR #1058 · [3-V] 고침 5 재확인 V-3) — 스모크 **쓰기 관문**.
//
// 왜 생겼나 — 고침 5 ① 이 스모크 다섯 묶음(e2e-run · evf-load · evf-no-load · pipeline · test)에 멱등키를 실었다.
//   그 전에는 키가 없어 생성이 400 으로 **끊겼다**. 키를 실은 뒤로는 매번 새 키라 생성이 통과하고 /confirm 까지
//   가서 stock_ledger · 월요약에 줄이 **쌓인다**. 그 원장은 INSERT ONLY(헌법 #3)라 **지울 수 없다**.
//   이 PC 의 기본값은 실물 3306 이고 CI 는 이 묶음을 돌리지 않는다 ⇒ 사람이 손으로 돌릴 때만 터진다.
//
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
  { why: '히트판 도메인(운영·시연 · demo 를 포함한 모든 하위 이름)', test: (h) => h === 'hitpan.kr' || h.endsWith('.hitpan.kr') },
  { why: '원클릭 설치가 만드는 고객사 도메인 꼴 hitpan-{계정명}.kr', test: (h) => /^hitpan-[^.]+\.kr$/.test(h) },
  { why: 'cloudflared 터널 주소(남의 PC 로 이어진다)', test: (h) => h === 'trycloudflare.com' || h.endsWith('.trycloudflare.com') },
  { why: '사설 IP — 이 PC 가 아닌 다른 PC', test: (h) => /^10\./.test(h) || /^192\.168\./.test(h) || /^172\.(1[6-9]|2\d|3[01])\./.test(h) },
];

/** 주소에서 **소문자 호스트 이름**만 뽑는다. 주소 꼴이 아니면 글자 전체를 소문자로 본다. */
function hostOf(target) {
  const raw = String(target ?? '').trim();
  try {
    return new URL(raw).hostname.toLowerCase();
  } catch {
    return raw.toLowerCase();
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
 */
export function guardWriteCall(target, name, method, path, opts = {}) {
  const verb = String(method ?? 'GET').toUpperCase();
  if (!WRITE_METHODS.has(verb)) return;      // 읽기 — 지난다
  if (isAuthPath(path)) return;              // 로그인 — 업무 자료 아님

  if (opts.rejectExpected) {
    // 밝혀 둔 두드림 — 로그에 남겨 사람이 「무엇이 관문을 안 지났나」 를 눈으로 셀 수 있게 한다.
    console.log(`   · 관문 건너뜀(거절 기대 두드림): ${verb} ${path}`);
    return;
  }

  requireWriteConsent(target, name, `${verb} ${path}`);
}

/** 거절 기대 두드림 밝힘 — 호출 자리에서 이 상수를 넘긴다(글자가 짧아 눈에 띈다). */
export const REJECT_EXPECTED = Object.freeze({ rejectExpected: true });
