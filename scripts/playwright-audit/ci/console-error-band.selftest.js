// 화면 오류 기록 띠 — 갈래 T 자체시험 (브라우저 · DB · API · 네트워크 0 · 순수 함수와 파일 글자만)
//
// 사용: node console-error-band.selftest.js   (CI ui-browser.yml 「[시험] S9b」 단계가 장면 앞에서 부른다 · 이 PC 에서도 돌려도 됨)
//   B1 장면 목록 꼴 — 실물 목록 문제 0 · 반례 10 개(키 중복 · 갈래 U · 주입 꼴 · 닫힌 화면 · update-status 가로챔 · 로그인 주소 · 표지 꼴 ·
//      주소 맞춤 둘 다/둘 다 없음 · 진짜 403 을 대표 창 · 갈래 어긋남) 하나씩 잡힘
//   B2 대조군 판정 — 참 1 · 거짓 6(띠 0 · 띠 못 읽음 · 표지 하나 빠짐 · 가로챔 0 · 원래 알림 0 · 진짜 403 0)
//   B3 고친 뒤 판정 — 참 1 · 거짓 6(+3초 띠 · +10초 띠 · 띠 못 읽음 · 경고 흔적 0 · 앱 표준오류 1 · 원래 알림 0)
//   B4 모드 가름 — 대조군 참 재료를 고친 뒤로 · 고친 뒤 참 재료를 대조군으로 넣으면 둘 다 거짓 · 모르는 모드 = 거짓
//   B5 모드 칸 — control · fixed 만 · 대소문자 · 앞뒤 빈칸 · 빈 칸 · 없음 · 다른 낱말 = null
//   B6 주소 맞춤 — 경로 정확히 · 쿼리 무시 · 비슷한 경로 아님 · 정규식 앞뒤 고정 · 깨진 주소 거짓
//   B7 콘솔 셈 — 표준오류 · 경고 따로 · 앱 표준오류 꼴(「[」 머리)만 · 자원 오류 셈 밖 · 정보 줄 셈 밖
//   B8 끝 코드 — 다 통과 0 · 키 빠짐 · 중복 · 장치 줄 · 거짓 · 모르는 키 · 로그아웃 실패 = 1
//   B9 판정기와 따로 — 이름이 K 본문 머리 아님(judge.classifyKNames 실행 목록 밖) · 결과표 경로 ≠ K 결과표 · 판정기 G 기대 키에 띠 키 0
//   B10 워크플로 글자 — S9b 단계가 S9 판정 뒤 · API 멈춤 앞 · always() · 모드 칸 · 자체시험 + 장면 두 줄 · S8 ~ S9 사이 글자 무접촉(K-C25g 자르기)
//   B11 (고침1) G-S1 = 시험 장치 가로채기 403 · 어음 목록 주소만 · 실물 목록 real403 장면 0 · 가로챔 0 = 무효(B1 · B2 의 진짜 403 반례는 만든 장면으로)
//   B12 (넓힘X1 · 지시서 §8-3 대표 ④) G-X1 = 백업 설정 조회 503 · 알림 글 = LoadFailedNotice.Text 앞머리 · [설정 저장] 막힘 · 고친 뒤에만(대조군 목록 밖)
//   (B10 모드 칸 정규식 — 넓힘X1 에서 값 뒤 꼬리 주석 허용으로 고침 · 둘째 푸시 d54b6e9f 의 꼬리 주석 때문에 거짓이었음)
//   B14 (고침1 · 지시서 §8-5 #2) 알림 칸 — 쉬운 알림 글 = 앱 원문 전문 · 모든 장면 once/quiet · 상주 R = quiet · 원목록 셈(같은 글 2 = 2) · 앞머리 고정 ·
//       연 화면 = 정확히 1(0 · 2 거짓) · 원래 알림 장면에 쉬운 알림 겹침 거짓 · 403 장면 쉬운 알림 거짓 · 상주 알림 1 거짓 · 대조군은 새 알림 안 잼 · 목록 반례 · G-S1b 어음 503(원문 대조)
//   B15 (고침1 · §8-5 #3) G-X1o 백업 정상 짝 — 꼴 · 대조군 목록 밖 · 참 1 · 거짓 6(단추 막힘 · 못 읽음 · 가로챔 1 · 2xx 0 · 경고 흔적 1 · 알림 1)
//   B16 (고침1 · §8-5 #4) G-P5 매입현황(설계 §6 VP 자리) — 꼴 · 화면 원문 대조 · 참 1 · 거짓 3(알림 0 · 쉬운 알림 겹침 · 경고 흔적 0)
//   B17 (고침1 · 고침2 = 주석 뗀 코드로만 대조 · 주석 거름 반례 16) 앱 원문 대조 — HR 3화면 OrNull + 쉬운 알림 · 재고조정 · 재고이송 한 번 표지 · 매입 통계 · CS 상세 LoadFailedNotice.Show · Login 282 경고 기록
//   B18 (고침2 · PM 결재 §333 · [4] P2-2) 화면(WASM) 코드의 Console.Error 자리 = 이름 목록 11 과 정확히 같음(늘어도 · 줄어도 빨강 — 줄면 목록에서 뺌)
'use strict';

const fs = require('fs');
const path = require('path');
const B = require('./console-error-band');
const J = require('./judge');
const L = require('./lib');

const results = [];
function check(name, cond, detail) {
  results.push({ name, ok: !!cond });
  console.log(`${cond ? 'PASS' : 'FAIL'} ${name}${detail ? ` — ${detail}` : ''}`);
}
const clone = (o) => JSON.parse(JSON.stringify(o));
const S = (k) => B.SCENES.find((s) => s.key === k);

// ── B1 ──
{
  const real = B.sceneListProblems();
  const base = clone(B.SCENES);
  const cases = [
    ['키 중복', (l) => { l[1].key = l[0].key; }],
    ['갈래 U', (l) => { l[0].key = 'G-U1'; l[0].branch = 'U'; }],
    ['주입 꼴', (l) => { l[0].inject = '500'; }],
    ['닫힌 화면', (l) => { l[0].page = '/sales/profitability'; }],
    ['update-status 가로챔', (l) => { l[0].match = { path: '/api/auth/update-status' }; }],
    ['로그아웃 주소 정규식', (l) => { l[0].match = { re: '^/api/auth/log[a-z]+$' }; }],
    ['표지 꼴', (l) => { l[0].tags = ['CS 안 읽은']; }],
    ['주소 맞춤 둘 다', (l) => { l[0].match = { path: '/api/x', re: '^/api/x$' }; }],
    // ⬛ 옛 줄: ['진짜 403 을 대표 창', (l) => { const s = l.find((x) => x.inject === 'real403'); s.who = 'owner'; }],
    //   고침1 — 실물 목록에 real403 장면 0 → 첫 장면을 real403 · 대표 창으로 바꿔 규칙만 잰다
    ['진짜 403 을 대표 창', (l) => { l[0].inject = 'real403'; l[0].who = 'owner'; }],
    ['갈래 어긋남', (l) => { l[0].branch = 'S'; }],
  ];
  const miss = [];
  for (const [n, f] of cases) {
    const l = clone(base);
    f(l);
    if (B.sceneListProblems(l).length === 0) miss.push(n);
  }
  check(`B1 장면 목록 꼴 — 실물 문제 0 · 반례 ${cases.length} 개 전부 잡힘`, real.length === 0 && miss.length === 0,
    `실물 문제 ${real.length}${real.length ? ` [${real.join(' · ')}]` : ''} · 못 잡은 반례 ${miss.length ? miss.join(' · ') : '0'}`);
}

// 재료 만들기 — 장면의 표지마다 같은 수
// ⬛ 옛 줄(고침1 §8-5 전): const mat = (scene, { band3, band10, err = 1, warn = 0, appErr = 0, routeHits = 1, real403 = 0, snackHit = … }) => { … return { routeHits, real403, band3, band10, err: e, warn: w, appErr, snackHit }; };
//   고침1 — 알림 칸 재료(other · easy) · 정상 짝 재료(ok2xx · opened) 더함. 기본값 = 그 장면이 바라는 알림 꼴(그 밖 알림 0 · 쉬운 알림 = 그 장면 글이 쉬운 알림일 때만).
const mat = (scene, { band3, band10, err = 1, warn = 0, appErr = 0, routeHits = 1, real403 = 0, snackHit = scene.snack === null ? 0 : 1, other = 0, easy, ok2xx = 0, opened = null }) => {
  const e = {};
  const w = {};
  for (const t of scene.tags) { e[t] = err; w[t] = warn; }
  const ez = easy === undefined ? (scene.snack === B.NOTICE_TEXT ? snackHit : 0) : easy;
  return { routeHits, real403, band3, band10, err: e, warn: w, appErr, snackHit, other, easy: ez, ok2xx, opened };
};
const R1 = S('G-R1a'); // 표지 둘 · 알림 없음
const P2 = S('G-P2'); // 알림 있음
// ⬛ 옛 줄: const S1 = S('G-S1'); // 진짜 403
//   고침1 — G-S1 = 가로채기 403 으로 바뀜 → 진짜 403 판정 틀은 만든 장면(REAL)으로 잰다
const S1 = S('G-S1'); // 가로채기 403 · 직원 창 · 처리기 알림
const REAL = Object.freeze({ ...S1, key: 'G-S9', inject: 'real403' }); // 진짜 403 틀(실물 목록 밖)
const CTRL_OK = mat(R1, { band3: true, band10: true, err: 1, appErr: 2 });
const FIX_OK = mat(R1, { band3: false, band10: false, err: 0, warn: 1, appErr: 0 });

// ── B2 ──
{
  const pass = B.judgeScene('control', R1, CTRL_OK).pass;
  const oneTag = clone(CTRL_OK);
  oneTag.err[R1.tags[1]] = 0;
  const bad = [
    ['띠 0', B.judgeScene('control', R1, mat(R1, { band3: false, band10: false }))],
    ['띠 못 읽음', B.judgeScene('control', R1, mat(R1, { band3: null, band10: null }))],
    ['표지 하나 빠짐', B.judgeScene('control', R1, oneTag)],
    ['가로챔 0', B.judgeScene('control', R1, mat(R1, { band3: true, band10: true, routeHits: 0 }))],
    ['원래 알림 0', B.judgeScene('control', P2, mat(P2, { band3: true, band10: true, snackHit: 0 }))],
    // ⬛ 옛 줄: ['진짜 403 0', B.judgeScene('control', S1, mat(S1, { band3: true, band10: true, routeHits: 5, real403: 0 }))],
    ['진짜 403 0', B.judgeScene('control', REAL, mat(REAL, { band3: true, band10: true, routeHits: 5, real403: 0 }))],
  ].filter(([, v]) => v.pass !== false || v.why.length === 0).map(([n]) => n);
  // ⬛ 옛 줄: const s1ok = B.judgeScene('control', S1, mat(S1, { band3: false, band10: true, routeHits: 0, real403: 1 })).pass;
  const s1ok = B.judgeScene('control', REAL, mat(REAL, { band3: false, band10: true, routeHits: 0, real403: 1 })).pass;
  check('B2 대조군 판정 — 참 2(띠 +10초만이어도 참 · 진짜 403 장면) · 거짓 6', pass === true && s1ok === true && bad.length === 0,
    `참 ${pass} · 진짜 403 참 ${s1ok} · 기대와 다른 거짓 반례 ${bad.length ? bad.join(' · ') : '0'}`);
}

// ── B3 ──
{
  const pass = B.judgeScene('fixed', R1, FIX_OK).pass;
  const p2ok = B.judgeScene('fixed', P2, mat(P2, { band3: false, band10: false, err: 0, warn: 2 })).pass;
  const bad = [
    ['+3초 띠', B.judgeScene('fixed', R1, mat(R1, { band3: true, band10: false, err: 0, warn: 1 }))],
    ['+10초 띠', B.judgeScene('fixed', R1, mat(R1, { band3: false, band10: true, err: 0, warn: 1 }))],
    ['띠 못 읽음', B.judgeScene('fixed', R1, mat(R1, { band3: null, band10: false, err: 0, warn: 1 }))],
    ['경고 흔적 0', B.judgeScene('fixed', R1, mat(R1, { band3: false, band10: false, err: 0, warn: 0 }))],
    ['앱 표준오류 1', B.judgeScene('fixed', R1, mat(R1, { band3: false, band10: false, err: 0, warn: 1, appErr: 1 }))],
    ['원래 알림 0', B.judgeScene('fixed', P2, mat(P2, { band3: false, band10: false, err: 0, warn: 1, snackHit: 0 }))],
  ].filter(([, v]) => v.pass !== false || v.why.length === 0).map(([n]) => n);
  check('B3 고친 뒤 판정 — 참 2 · 거짓 6', pass === true && p2ok === true && bad.length === 0,
    `참 ${pass} · 알림 장면 참 ${p2ok} · 기대와 다른 거짓 반례 ${bad.length ? bad.join(' · ') : '0'}`);
}

// ── B4 ──
{
  const a = B.judgeScene('fixed', R1, CTRL_OK).pass;
  const b = B.judgeScene('control', R1, FIX_OK).pass;
  const c = B.judgeScene('Control', R1, CTRL_OK).pass;
  const d = B.judgeScene(null, R1, FIX_OK).pass;
  const e = B.judgeScene('control', null, CTRL_OK).pass;
  check('B4 모드 가름 — 대조군 참 재료 → 고친 뒤 거짓 · 고친 뒤 참 재료 → 대조군 거짓 · 모르는 모드 · 장면 없음 거짓',
    a === false && b === false && c === false && d === false && e === false, `${a} · ${b} · ${c} · ${d} · ${e}`);
}

// ── B5 ──
{
  const ok = B.modeOf('control') === 'control' && B.modeOf('fixed') === 'fixed';
  const nul = ['', undefined, null, 'CONTROL', 'Fixed', ' control', 'control ', 'fix', 'ctrl', 'control,fixed', 1].filter((v) => B.modeOf(v) !== null);
  check('B5 모드 칸 — control · fixed 만 · 나머지 11 꼴 null', ok && nul.length === 0, `정상 ${ok} · null 아닌 것 ${nul.length}`);
}

// ── B6 ──
{
  const C1 = S('G-C1');
  const rows = [
    [R1, 'http://127.0.0.1:18080/api/cs/replies/unread-count', true],
    [R1, 'http://127.0.0.1:18080/api/cs/replies/unread-count?x=1', true],
    [R1, new URL('http://127.0.0.1:18080/api/cs/replies/unread-count'), true],
    [R1, 'http://127.0.0.1:18080/api/cs/replies/unread-count/x', false],
    [R1, 'http://127.0.0.1:18080/xapi/cs/replies/unread-count', false],
    [C1, 'http://127.0.0.1:18080/api/cs/requests/abc-1/replies', true],
    [C1, 'http://127.0.0.1:18080/api/cs/requests/abc-1/rating', false],
    [C1, 'http://127.0.0.1:18080/api/cs/requests/a/b/replies', false],
    [C1, 'http://127.0.0.1:18080/x/api/cs/requests/a/replies', false],
    [R1, '이건 주소가 아님', false],
  ];
  const bad = rows.filter(([s, u, want]) => B.routeMatch(s, u) !== want).map((x, i) => i + 1);
  check(`B6 주소 맞춤 — ${rows.length} 줄 기대대로`, bad.length === 0, bad.length ? `다른 줄 ${bad.join(',')}` : '');
}

// ── B7 ──
{
  const tags = ['[HP15]', '[CS] 답 목록 조회 실패'];
  const cur = B.newTally(tags);
  B.tallyLine(cur, 'error', '[HP15] HttpRequestException: 503', tags);
  B.tallyLine(cur, 'error', '  [CS] 답 목록 조회 실패', tags);
  B.tallyLine(cur, 'warning', 'warn: HitPan.Web.X[0]\n      [HP15] 조회 실패', tags);
  B.tallyLine(cur, 'error', 'Failed to load resource: the server responded with a status of 503 ()', tags);
  B.tallyLine(cur, 'info', '[HP15] 정보 줄', tags);
  B.tallyLine(cur, 'error', '[Other] 다른 줄', tags);
  B.tallyLine(cur, 'warning', 'HP15 괄호 없음', tags);
  const ok = cur.err['[HP15]'] === 1 && cur.err['[CS] 답 목록 조회 실패'] === 1 && cur.warn['[HP15]'] === 1 && cur.warn['[CS] 답 목록 조회 실패'] === 0 && cur.appErr === 3;
  check('B7 콘솔 셈 — 표준오류 · 경고 따로 · 앱 표준오류 꼴 3(자원 오류 · 정보 줄 셈 밖)', ok, JSON.stringify(cur));
}

// ── B8 ──
{
  const keys = B.SCENES.map((s) => s.key);
  const row = (k, o = {}) => ({ scope: B.SCOPE, path: k, kind: 'TEST', pass: true, ...o });
  const all = keys.map((k) => row(k));
  const c0 = B.endCode(all, keys, 0);
  const bad = [
    ['키 빠짐', B.endCode(all.slice(1), keys, 0)],
    ['중복', B.endCode([...all, row(keys[0])], keys, 0)],
    ['장치 줄', B.endCode([row(keys[0], { kind: 'DEVICE' }), ...all.slice(1)], keys, 0)],
    ['거짓', B.endCode([row(keys[0], { pass: false }), ...all.slice(1)], keys, 0)],
    ['모르는 키', B.endCode([...all, row('G-X9')], keys, 0)],
    ['로그아웃 실패', B.endCode(all, keys, 1)],
    ['줄 0', B.endCode([], keys, 0)],
  ].filter(([, v]) => v !== 1).map(([n]) => n);
  const other = B.endCode([...all, { scope: 'K', path: 'x', kind: 'TEST', pass: false }], keys, 0);
  check('B8 끝 코드 — 다 통과 0 · 다른 범위 줄 무시 0 · 반례 7 개 1', c0 === 0 && other === 0 && bad.length === 0,
    `다 통과 ${c0} · 다른 범위 ${other} · 1 아닌 반례 ${bad.length ? bad.join(' · ') : '0'}`);
}

// ── B9 ──
{
  const names = ['console-error-band.js', 'console-error-band.selftest.js'];
  const cls = J.classifyKNames(names);
  const notK = Array.isArray(cls.run) && cls.run.length === 0 && Array.isArray(cls.odd) && cls.odd.length === 0;
  const sep = path.resolve(B.bandResultPath()) !== path.resolve(L.resultPath());
  const keys = new Set(B.SCENES.map((s) => s.key));
  const inG = (J.EXPECT_G || []).filter((k) => [...keys].some((x) => String(k).includes(`|${x}|`)));
  check('B9 판정기와 따로 — K 본문 실행 목록 밖 · 결과표 따로 · G 기대 키에 띠 키 0', notK && sep && inG.length === 0,
    `K 목록 밖 ${notK} · 결과표 따로 ${sep} · G 기대 키 안 띠 키 ${inG.length}`);
}

// ── B10 ──
{
  const ymlPath = path.join(__dirname, '..', '..', '..', '.github', 'workflows', 'ui-browser.yml');
  const yml = fs.existsSync(ymlPath) ? fs.readFileSync(ymlPath, 'utf8') : '';
  const iS8 = yml.indexOf('[시험] S8');
  const iS9 = yml.indexOf('[시험] S9 판정');
  const iS9b = yml.indexOf('[시험] S9b');
  const iStop = yml.indexOf('[장치] API 멈춤');
  const block = iS9b >= 0 && iStop > iS9b ? yml.slice(iS9b, iStop) : '';
  const order = iS8 >= 0 && iS9 > iS8 && iS9b > iS9 && iStop > iS9b;
  const between = iS8 >= 0 && iS9 > iS8 ? yml.slice(iS8, iS9) : '';
  const lines = [
    ['always', /^\s*if: always\(\)\s*$/m],
    // ⬛ 옛 줄: ['모드 칸', /^\s*UI_BAND_MODE: (control|fixed)\s*$/m],
    //   넓힘X1 — 둘째 푸시(d54b6e9f)가 값 뒤에 「# ⬛ 옛: control(…)」 꼬리 주석을 달아 옛 정규식이 못 잡았다(B10 거짓 · S9b rc=1).
    //   값은 그대로 control · fixed 둘 중 하나만 · 뒤에 「 # …」 주석만 허용.
    ['모드 칸', /^\s*UI_BAND_MODE: (control|fixed)(\s+#.*)?\s*$/m],
    ['자체시험 줄', /node scripts\/playwright-audit\/ci\/console-error-band\.selftest\.js \|\| rc=1/],
    ['장면 줄', /node scripts\/playwright-audit\/ci\/console-error-band\.js \|\| rc=1/],
    ['단계 상한', /^\s*timeout-minutes: \d+\s*$/m],
  ];
  const miss = lines.filter(([, re]) => !re.test(block)).map(([n]) => n);
  const s8Clean = between.length > 0 && !between.includes('console-error-band');
  const once = (yml.match(/console-error-band\.js \|\| rc=1/g) || []).length === 1;
  check('B10 워크플로 글자 — S9b = S9 판정 뒤 · API 멈춤 앞 · 칸 5 · S8 ~ S9 사이 무접촉 · 장면 줄 한 번', order && miss.length === 0 && s8Clean && once,
    `순서 ${order} · 빠진 칸 ${miss.length ? miss.join(' · ') : '0'} · S8~S9 무접촉 ${s8Clean} · 한 번 ${once}`);
}

// ── B11 (고침1 · 지시서 §8-2) — G-S1 = 시험 장치 가로채기 403 · 어음 목록 주소 · 서버 403 에 기대지 않음 ──
{
  const ok1 = S1 && S1.inject === '403' && S1.match && S1.match.path === '/api/finance/bills' && S1.page === '/accounting/bills'
    && S1.tags.length === 1 && S1.tags[0] === '[Bills.List]' && S1.snack === B.FORBID_TEXT;
  const realUsed = B.SCENES.filter((s) => s.inject === 'real403').map((s) => s.key);
  const hitQs = B.routeMatch(S1, 'http://127.0.0.1:18080/api/finance/bills?from=2026-11-01&to=2026-11-28') === true
    && B.routeMatch(S1, 'http://127.0.0.1:18080/api/finance/card-payments') === false
    && B.routeMatch(S1, 'http://127.0.0.1:18080/api/finance/bills/abc/status') === false;
  // 가로챔이 걸렸으면 서버 403 0 이어도 참 · 가로챔 0 이면 서버 403 이 있어도 거짓(장면 무효)
  const passIntercept = B.judgeScene('control', S1, mat(S1, { band3: true, band10: true, routeHits: 1, real403: 0 })).pass;
  const noHit = B.judgeScene('control', S1, mat(S1, { band3: true, band10: true, routeHits: 0, real403: 3 }));
  const fixedOk = B.judgeScene('fixed', S1, mat(S1, { band3: false, band10: false, err: 0, warn: 1 })).pass;
  check('B11 G-S1 고침1 — 가로채기 403 · 어음 목록 주소만(쿼리 무시 · 카드 · 상태 바꿈 아님) · real403 쓰는 장면 0 · 가로챔 0 = 무효',
    ok1 && realUsed.length === 0 && hitQs && passIntercept === true && noHit.pass === false && fixedOk === true,
    `꼴 ${ok1} · real403 장면 ${realUsed.length ? realUsed.join(',') : '0'} · 주소 ${hitQs} · 가로챔 참 ${passIntercept} · 가로챔 0 거짓 ${noHit.pass === false} · 고친 뒤 참 ${fixedOk}`);
}

// ── B12 (넓힘X1 · 지시서 §8-3 대표 ④) — G-X1 = 백업 설정 조회 503 · 쉬운 알림 · [설정 저장] 막힘 · 고친 뒤에만 ──
{
  const X1 = S('G-X1');
  const noticeSrc = path.join(__dirname, '..', '..', '..', 'src', 'HitPan.Web', 'Services', 'LoadFailedNotice.cs');
  const src = fs.existsSync(noticeSrc) ? fs.readFileSync(noticeSrc, 'utf8') : '';
  const m = src.match(/public const string Text = "([^"]+)";/);
  const ok1 = !!X1 && X1.branch === 'X' && X1.who === 'owner' && X1.page === '/data/backup' && X1.inject === '503'
    && X1.match && X1.match.path === '/api/backup/settings' && X1.tags.length === 1 && X1.tags[0] === '[BackupService.GetSettingsAsync]'
    && X1.block === '설정 저장' && X1.fixedOnly === true;
  // 알림 글 = LoadFailedNotice.Text 앞머리(원문 글자와 맞춤 — 글이 바뀌면 여기서 먼저 잡힘)
  const textOk = !!m && !!X1 && typeof X1.snack === 'string' && m[1].startsWith(X1.snack);
  // 모드 목록 — 대조군엔 G-X1 없음 · 고친 뒤엔 전부
  const ctrlKeys = B.scenesFor('control').map((s) => s.key);
  const fixKeys = B.scenesFor('fixed').map((s) => s.key);
  const modeOk = !ctrlKeys.includes('G-X1') && fixKeys.includes('G-X1') && fixKeys.length === B.SCENES.length
    && ctrlKeys.length === B.SCENES.filter((s) => s.fixedOnly !== true).length && B.scenesFor(null).every((s) => s.fixedOnly !== true);
  // 목록 꼴 반례 — 넓힘인데 fixedOnly 없음 · 막을 단추 빈 글자 · fixedOnly 글자
  const base = clone(B.SCENES);
  const ix = base.findIndex((s) => s.key === 'G-X1');
  const listCases = [
    ['fixedOnly 없음', (l) => { delete l[ix].fixedOnly; }],
    ['막을 단추 빈 글자', (l) => { l[ix].block = '  '; }],
    ['fixedOnly 글자', (l) => { l[ix].fixedOnly = 'yes'; }],
    ['갈래 X 키 어긋남', (l) => { l[ix].key = 'G-S7'; }],
  ];
  const miss = [];
  for (const [n, f] of listCases) {
    const l = clone(base);
    f(l);
    if (B.sceneListProblems(l).length === 0) miss.push(n);
  }
  // 판정 — 참 1 · 거짓 5(단추 안 막힘 · 단추 못 읽음 · 쉬운 알림 0 · 경고 흔적 0 · +10초 띠)
  const fx = (o) => ({ ...mat(X1, { band3: false, band10: false, err: 0, warn: 1 }), blocked: true, ...o });
  const pass = B.judgeScene('fixed', X1, fx({})).pass;
  const bad = [
    ['단추 안 막힘', B.judgeScene('fixed', X1, fx({ blocked: false }))],
    ['단추 못 읽음', B.judgeScene('fixed', X1, fx({ blocked: null }))],
    ['쉬운 알림 0', B.judgeScene('fixed', X1, fx({ snackHit: 0 }))],
    ['경고 흔적 0', B.judgeScene('fixed', X1, { ...mat(X1, { band3: false, band10: false, err: 0, warn: 0 }), blocked: true })],
    ['+10초 띠', B.judgeScene('fixed', X1, fx({ band10: true }))],
  ].filter(([, v]) => v.pass !== false || v.why.length === 0).map(([n]) => n);
  // 막을 단추 없는 장면은 blocked 를 안 봄(G-R1a 고친 뒤 참 재료에 blocked 없음 → 참 그대로)
  const noBlockOk = B.judgeScene('fixed', R1, FIX_OK).pass === true;
  // 주소 — 백업 설정만(이력 · 복원 이력 · 실행 아님)
  const hitOk = B.routeMatch(X1, 'http://127.0.0.1:18080/api/backup/settings') === true
    && B.routeMatch(X1, 'http://127.0.0.1:18080/api/backup/history?limit=50') === false
    && B.routeMatch(X1, 'http://127.0.0.1:18080/api/backup/run') === false;
  check('B12 G-X1 넓힘X1 — 꼴 · 알림 글 = LoadFailedNotice.Text 앞머리 · 대조군 목록 밖 · 목록 반례 4 · 판정 참 1 거짓 5 · 막을 단추 없는 장면 무영향 · 주소',
    ok1 && textOk && modeOk && miss.length === 0 && pass === true && bad.length === 0 && noBlockOk && hitOk,
    `꼴 ${ok1} · 알림 글 ${textOk} · 모드 목록 ${modeOk} · 못 잡은 목록 반례 ${miss.length ? miss.join(' · ') : '0'} · 참 ${pass}`
    + ` · 기대와 다른 거짓 반례 ${bad.length ? bad.join(' · ') : '0'} · 무영향 ${noBlockOk} · 주소 ${hitOk}`);
}
// ── B13 (넓힘 X2 · 지시서 §8-3 대표 ④) — G-P4 발주 현황 = 503 가로채기 · 쉬운 알림 글 = 앱 LoadFailedNotice.Text 앞머리 · 띠 0 · 경고 흔적 · 알림 0 이면 거짓 ──
{
  const P4 = S('G-P4');
  const svc = path.join(__dirname, '..', '..', '..', 'src', 'HitPan.Web', 'Services', 'LoadFailedNotice.cs');
  const svcText = fs.existsSync(svc) ? fs.readFileSync(svc, 'utf8') : '';
  const m = /public const string Text = "([^"]+)";/.exec(svcText);
  const page = path.join(__dirname, '..', '..', '..', 'src', 'HitPan.Web', 'Pages', 'Purchase', 'PurchaseOrderStatusPage.razor');
  const pageText = fs.existsSync(page) ? fs.readFileSync(page, 'utf8') : '';
  const shape = !!P4 && P4.inject === '503' && P4.page === '/purchase-order-status' && P4.match.path === '/api/reports/purchase-orders'
    && P4.tags.length === 1 && pageText.includes(`Logger.LogWarning(_hp15Ex, "${P4.tags[0]}");`) && pageText.includes('@page "/purchase-order-status"')
    && pageText.includes('"api/reports/purchase-orders?"') && pageText.includes('LoadFailedNotice.Show(Snackbar, _hp15Ex);');
  const snackOk = !!P4 && !!m && m[1].startsWith(P4.snack);
  const last = B.SCENES.indexOf(P4) > B.SCENES.findIndex((s) => s.key === 'G-C2'); // 기존 11 장면 뒤에 덧붙임(X1 장면이 더 뒤에 와도 참)
  const ok = P4 && B.judgeScene('fixed', P4, mat(P4, { band3: false, band10: false, err: 0, warn: 1, snackHit: 1 })).pass === true;
  const bad = P4 ? [
    ['알림 0', B.judgeScene('fixed', P4, mat(P4, { band3: false, band10: false, err: 0, warn: 1, snackHit: 0 }))],
    ['띠 +3초', B.judgeScene('fixed', P4, mat(P4, { band3: true, band10: false, err: 0, warn: 1 }))],
    ['경고 흔적 0', B.judgeScene('fixed', P4, mat(P4, { band3: false, band10: false, err: 0, warn: 0 }))],
    ['앱 표준오류 1', B.judgeScene('fixed', P4, mat(P4, { band3: false, band10: false, err: 0, warn: 1, appErr: 1 }))],
    ['가로챔 0', B.judgeScene('fixed', P4, mat(P4, { band3: false, band10: false, err: 0, warn: 1, routeHits: 0 }))],
  ].filter(([, v]) => v.pass !== false).map(([n]) => n) : ['장면 없음'];
  const hit = P4 && B.routeMatch(P4, 'http://127.0.0.1:18080/api/reports/purchase-orders?view=date&from=2026-11-01') === true
    && B.routeMatch(P4, 'http://127.0.0.1:18080/api/reports/purchase-statistics?view=date') === false;
  check('B13 G-P4 넓힘 X2 — 꼴 · 화면 원문 대조(표지 · 주소 · 알림 줄) · 알림 글 = 앱 글 앞머리 · G-C2 뒤 · 고친 뒤 참 1 · 거짓 5 · 주소 맞춤',
    shape && snackOk && last && ok && bad.length === 0 && hit,
    `꼴 ${shape} · 알림 글 ${snackOk} · 순서 ${last} · 참 ${ok} · 기대와 다른 거짓 반례 ${bad.length ? bad.join(' · ') : '0'} · 주소 ${hit}`);
}

const ROOT = path.join(__dirname, '..', '..', '..');
const srcOf = (rel) => { const p = path.join(ROOT, ...rel.split('/')); return fs.existsSync(p) ? fs.readFileSync(p, 'utf8') : ''; };

// 고침2(PM 결재 §333 · [4] P2-1) — C# · Razor 원문에서 주석을 뗀다: `//` · `/* */` · `@* *@` · `<!-- -->`(줄 머리 · 줄 중간 · 여러 줄).
//   이 레포는 옛 줄을 ⬛ 주석으로 남기므로 주석째 견주면 「고침을 주석으로 바꾼 되돌림」 이 초록이었다.
//   글자열("…" · @"…" · $"…{"…"}…" · """…""") 안은 남긴다(주소의 // 를 주석으로 안 봄). 글자열 밖 http:// · https:// · ws:// · wss:// 도 남긴다(Razor 마크업).
//   못 떼는 것 = `#if false` · `if (false)` 로 묶은 죽은 코드(글자 거름의 한계).
// 글자열 끝 다음 자리(글자열이 아니거나 안 닫히면 -1). t[i] === '"'
function stringEnd(t, i) {
  const pre = /[$@]*$/.exec(t.slice(Math.max(0, i - 3), i))[0];
  const q = /^"+/.exec(t.slice(i, i + 16))[0];
  if (q.length >= 3) { const e = t.indexOf(q, i + q.length); return e < 0 ? -1 : e + q.length; } // """ 원문 글자열
  const verbatim = pre.includes('@');
  const interp = pre.includes('$');
  for (let k = i + 1; k < t.length; k += 1) {
    const c = t[k];
    if (c === '"') { if (verbatim && t[k + 1] === '"') { k += 1; continue; } return k + 1; }
    if (c === '\\' && !verbatim) { k += 1; continue; }
    if (c === '\n' && !verbatim) return -1;
    if (interp && c === '{') {
      if (t[k + 1] === '{') { k += 1; continue; }
      let depth = 1; // 끼움 칸 — 안쪽 글자열은 따로 건넌다
      for (k += 1; k < t.length && depth > 0; k += 1) {
        if (t[k] === '"') { const e = stringEnd(t, k); if (e < 0) return -1; k = e - 1; } else if (t[k] === '{') depth += 1;
        else if (t[k] === '}') depth -= 1;
        else if (t[k] === '\n' && !verbatim) return -1;
      }
      k -= 1;
    }
  }
  return -1;
}
function stripComments(src) {
  const t = String(src).replace(/\r\n/g, '\n');
  const blank = (s) => s.replace(/[^\n]/g, ''); // 줄 수는 그대로
  let out = '';
  let i = 0;
  while (i < t.length) {
    const two = t.slice(i, i + 2);
    const block = two === '/*' ? '*/' : two === '@*' ? '*@' : t.startsWith('<!--', i) ? '-->' : null;
    // 안 닫히면 주석이 아니라 글자로 둔다(뒤 전부를 지워 코드를 숨기지 않게)
    const end = block ? t.indexOf(block, i + (block === '-->' ? 4 : 2)) : -1;
    if (end >= 0) { out += blank(t.slice(i, end + block.length)); i = end + block.length; continue; }
    if (two === '//' && !/\b(?:https?|wss?):$/.test(t.slice(Math.max(0, i - 6), i))) {
      const e = t.indexOf('\n', i);
      i = e < 0 ? t.length : e;
      continue;
    }
    if (t[i] === "'") {
      const c = /^'(?:\\[^\n]{1,9}?|[^\\'\n])'/.exec(t.slice(i, i + 14)); // 글자 하나('"' · '/' · '\'')
      if (c) { out += c[0]; i += c[0].length; continue; }
    }
    if (t[i] === '"') {
      const e = stringEnd(t, i);
      if (e > 0) { out += t.slice(i, e); i = e; continue; }
    }
    out += t[i];
    i += 1;
  }
  return out;
}
const codeOf = (rel) => stripComments(srcOf(rel));

// ── B14 (고침1 · 지시서 §8-5 #2 · [4] P1-2) — 알림 칸 ──
{
  const m = /public const string Text = "([^"]+)";/.exec(srcOf('src/HitPan.Web/Services/LoadFailedNotice.cs'));
  const textOk = !!m && m[1] === B.NOTICE_TEXT;
  const allNotice = B.SCENES.every((s) => B.NOTICES.includes(s.notice));
  const residentQuiet = B.SCENES.filter((s) => s.branch === 'R').every((s) => s.notice === 'quiet');
  // 셈 — 원목록(같은 글 2 = 2) · 앞머리 고정(남의 「대시보드 정보를 …」 안 맞음) · 못 읽음 = null
  const P1 = S('G-P1');
  const c2 = B.countSnacks(P1, [B.NOTICE_TEXT, B.NOTICE_TEXT]);
  const cDash = B.countSnacks(P1, [`대시보드 ${B.NOTICE_TEXT}`]);
  const cNull = B.countSnacks(P1, null);
  const countOk = c2.snackHit === 2 && c2.easy === 2 && c2.other === 0 && cDash.snackHit === 0 && cDash.other === 1 && cDash.easy === 0
    && cNull.snackHit === null && cNull.other === null && cNull.easy === null;
  // 판정(고친 뒤) — 참 3 · 거짓 7
  const F = { band3: false, band10: false, err: 0, warn: 1 };
  const okCases = [
    B.judgeScene('fixed', P1, mat(P1, F)).pass,
    B.judgeScene('fixed', P2, mat(P2, F)).pass,
    B.judgeScene('fixed', S1, mat(S1, F)).pass,
  ];
  const bad = [
    ['연 화면 쉬운 알림 0', B.judgeScene('fixed', P1, mat(P1, { ...F, snackHit: 0 }))],
    ['연 화면 쉬운 알림 2', B.judgeScene('fixed', P1, mat(P1, { ...F, snackHit: 2 }))],
    ['연 화면 알림 못 읽음', B.judgeScene('fixed', P1, mat(P1, { ...F, snackHit: null }))],
    ['원래 알림 + 쉬운 알림 겹침', B.judgeScene('fixed', P2, mat(P2, { ...F, easy: 1 }))],
    ['403 장면 쉬운 알림(거름 지움)', B.judgeScene('fixed', S1, mat(S1, { ...F, easy: 1 }))],
    ['상주 알림 1', B.judgeScene('fixed', R1, mat(R1, { ...F, other: 1 }))],
    ['상주 알림 못 읽음', B.judgeScene('fixed', R1, mat(R1, { ...F, other: null }))],
  ].filter(([, v]) => v.pass !== false).map(([n]) => n);
  // 대조군 — 새 알림(newSnack)은 안 잼(고치기 전 판엔 없음) · 원래 알림은 그대로 잼
  const ctrlNew = B.judgeScene('control', P1, mat(P1, { band3: true, band10: true, snackHit: 0, other: 3 })).pass === true;
  const ctrlOld = B.judgeScene('control', P2, mat(P2, { band3: true, band10: true, snackHit: 0 })).pass === false;
  // 목록 반례
  const base = clone(B.SCENES);
  const ixP1 = base.findIndex((s) => s.key === 'G-P1');
  const listCases = [
    ['알림 칸 없음', (l) => { delete l[0].notice; }],
    ['알림 칸 모르는 값', (l) => { l[0].notice = 'twice'; }],
    ['연 화면인데 알림 글 없음', (l) => { l[ixP1].snack = null; delete l[ixP1].newSnack; }],
    ['조용한 장면에 쉬운 알림 글', (l) => { l[0].snack = B.NOTICE_TEXT; }],
    ['새 알림이 다른 글', (l) => { l[ixP1].snack = '정보를 불러오지 못했습니다'; }],
    ['열릴 단추를 가로채기 장면에', (l) => { l[0].open = '저장'; }],
  ];
  const miss = [];
  for (const [n, f] of listCases) { const l = clone(base); f(l); if (B.sceneListProblems(l).length === 0) miss.push(n); }
  // G-S1b — 어음 목록 503 · 쉬운 알림 한 번 · 앱 원문(같은 부품 = 카드 · 통장 목록도 같은 NotifyLoadFailed)
  const S1b = S('G-S1b');
  const bills = srcOf('src/HitPan.Web/Services/BillsCardsBankService.cs');
  const s1bOk = !!S1b && S1b.inject === '503' && S1b.page === '/accounting/bills' && S1b.match.path === '/api/finance/bills' && S1b.snack === B.NOTICE_TEXT
    && S1b.notice === 'once' && S1b.newSnack === true && bills.includes(`logger.LogWarning(ex, "${S1b.tags[0]}"); NotifyLoadFailed(ex);`)
    && (bills.match(/NotifyLoadFailed\(ex\); return new\(\);/g) || []).length >= 3
    && B.judgeScene('fixed', S1b, mat(S1b, F)).pass === true && B.judgeScene('fixed', S1b, mat(S1b, { ...F, snackHit: 0 })).pass === false;
  check('B14 알림 칸 — 글 = 앱 원문 · 전 장면 once/quiet · 상주 quiet · 원목록 셈 · 고친 뒤 참 3 거짓 7 · 대조군 새 알림 안 잼 · 목록 반례 6 · G-S1b',
    textOk && allNotice && residentQuiet && countOk && okCases.every((x) => x === true) && bad.length === 0 && ctrlNew && ctrlOld && miss.length === 0 && s1bOk,
    `글 ${textOk} · 칸 ${allNotice} · 상주 ${residentQuiet} · 셈 ${countOk} · 참 ${okCases.join('/')} · 기대와 다른 거짓 반례 ${bad.length ? bad.join(' · ') : '0'}`
    + ` · 대조군 ${ctrlNew}/${ctrlOld} · 못 잡은 목록 반례 ${miss.length ? miss.join(' · ') : '0'} · G-S1b ${s1bOk}`);
}

// ── B15 (고침1 · §8-5 #3 · [3-V] P2-1) — G-X1o 백업 정상 짝 ──
{
  const XO = S('G-X1o');
  const X1 = S('G-X1');
  const shape = !!XO && !!X1 && XO.inject === 'none' && XO.page === X1.page && XO.match.path === X1.match.path && XO.open === X1.block
    && XO.fixedOnly === true && XO.notice === 'quiet' && XO.snack === null && XO.block === undefined;
  const modeOk = !B.scenesFor('control').some((s) => s.key === 'G-X1o') && B.scenesFor('fixed').some((s) => s.key === 'G-X1o');
  const ok = (o) => mat(XO, { band3: false, band10: false, err: 0, warn: 0, routeHits: 0, ok2xx: 1, opened: true, ...o });
  const pass = !!XO && B.judgeScene('fixed', XO, ok({})).pass === true;
  const bad = XO ? [
    ['단추 막힘', B.judgeScene('fixed', XO, ok({ opened: false }))],
    ['단추 못 읽음', B.judgeScene('fixed', XO, ok({ opened: null }))],
    ['가로챔 1', B.judgeScene('fixed', XO, ok({ routeHits: 1 }))],
    ['2xx 0(장면 무효)', B.judgeScene('fixed', XO, ok({ ok2xx: 0 }))],
    ['경고 흔적 1(실패 길)', B.judgeScene('fixed', XO, ok({ warn: 1 }))],
    ['알림 1', B.judgeScene('fixed', XO, ok({ other: 1 }))],
  ].filter(([, v]) => v.pass !== false).map(([n]) => n) : ['장면 없음'];
  const listBad = (() => { const l = clone(B.SCENES); const i = l.findIndex((s) => s.key === 'G-X1o'); delete l[i].open; return B.sceneListProblems(l).length > 0; })();
  check('B15 G-X1o 백업 정상 짝 — 같은 화면 · 같은 주소 · 열릴 단추 = G-X1 막힐 단추 · 고친 뒤에만 · 참 1 · 거짓 6 · 열릴 단추 없음 반례',
    shape && modeOk && pass && bad.length === 0 && listBad,
    `꼴 ${shape} · 모드 목록 ${modeOk} · 참 ${pass} · 기대와 다른 거짓 반례 ${bad.length ? bad.join(' · ') : '0'} · 반례 ${listBad}`);
}

// ── B16 (고침1 CI 뒤 · 지시서 §8-6) — G-P5 뺌 확인: 장면 목록에 없음 · 까닭(매입현황 기본 보기 = 전표별)이 화면 원문 그대로 ──
{
  const page16 = srcOf('src/HitPan.Web/Pages/Purchase/PurchaseStatusPage.razor');
  const gone = !S('G-P5');
  const why = page16.includes('private string _viewType = "doc";') && page16.includes('if (_viewType == "doc")') && page16.includes('"api/reports/purchases?"');
  check('B16 G-P5 뺌 — 장면 목록에 없음 · 까닭 = 매입현황 기본 보기 전표별(집계 주소는 콤보 조작 뒤에만)', gone && why, `뺌 ${gone} · 까닭 원문 ${why}`);
}
// ⬛ [낡은 몸 · 고침1 B16 — G-P5 가 CI 에서 가로챔 0(무효) · 지시서 §8-6 으로 장면 뺌] 아래 블록은 G-P5 가 없으면 「장면 없음」 으로 빨강이 되므로 if (false) 로 묶어 남김
if (false) {
  const P5 = S('G-P5');
  const page = srcOf('src/HitPan.Web/Pages/Purchase/PurchaseStatusPage.razor');
  const shape = !!P5 && P5.inject === '503' && P5.page === '/purchase-status' && P5.match.path === '/api/reports/purchases' && P5.notice === 'once'
    && page.includes('@page "/purchase-status"') && page.includes('"api/reports/purchases?"') && page.includes(`Logger.LogWarning(_hp15Ex, "${P5.tags[0]}");`)
    && page.includes(`Snackbar.Add("${P5.snack}`);
  const F = { band3: false, band10: false, err: 0, warn: 1 };
  const pass = !!P5 && B.judgeScene('fixed', P5, mat(P5, F)).pass === true;
  const bad = P5 ? [
    ['알림 0', B.judgeScene('fixed', P5, mat(P5, { ...F, snackHit: 0 }))],
    ['쉬운 알림 겹침', B.judgeScene('fixed', P5, mat(P5, { ...F, easy: 1 }))],
    ['경고 흔적 0(VP 되돌림)', B.judgeScene('fixed', P5, mat(P5, { ...F, warn: 0 }))],
  ].filter(([, v]) => v.pass !== false).map(([n]) => n) : ['장면 없음'];
  check('B16 G-P5 매입현황 — 꼴 · 화면 원문(주소 · 표지 · 알림) · 참 1 · 거짓 3', shape && pass && bad.length === 0,
    `꼴 ${shape} · 참 ${pass} · 기대와 다른 거짓 반례 ${bad.length ? bad.join(' · ') : '0'}`);
}

// ── B17 (고침1) — 장면이 안 여는 고친 자리의 앱 원문(글자 거름 · 동작은 위 장면 꼴과 같은 부품) ──
// 고침2(PM 결재 §333 · [4] P2-1): 모두 주석 뗀 코드(codeOf)로 견준다. ⬛ 옛 꼴 = srcOf(주석째) — 사본 변이 4 가 초록이었다.
{
  // 주석 거름 반례 — [넣은 글, 남아야 할 글(앞뒤 빈칸 뗌)]
  const stripCases = [
    ['// A();', ''],
    ['  // ⬛ [낡은 줄] A();', ''],
    ['X(); // A();', 'X();'],
    ['/* A(); */ X();', 'X();'],
    ['/* 첫 줄\nA();\n끝 */X();', 'X();'],
    ['X(); /* A(); */ Y();', 'X();  Y();'],
    ['@* A(); *@X', 'X'],
    ['@* 첫 줄\nA();\n*@X', 'X'],
    ['<!-- A(); -->X', 'X'],
    ['var u = "http://a/b"; A();', 'var u = "http://a/b"; A();'],
    ['var u = $"{(p ? "//x" : "/*")}"; A(); // B', 'var u = $"{(p ? "//x" : "/*")}"; A();'],
    ['var u = @"c:\\"; A(); // B', 'var u = @"c:\\"; A();'],
    ["var c = '\"'; A(); // B", "var c = '\"'; A();"],
    ['<a href=https://a/b>A</a>', '<a href=https://a/b>A</a>'],
    ['var s = """a // "b" """; A(); // B', 'var s = """a // "b" """; A();'],
    ["<p>don't</p> // A();", "<p>don't</p>"],
  ];
  const stripBad = stripCases.filter(([a, w]) => stripComments(a).trim() !== w).map(([a]) => a);
  const hr = codeOf('src/HitPan.Web/Services/HrService.cs');
  const orNull = ['GetAttendanceOrNullAsync', 'GetOvertimeOrNullAsync', 'GetHrExpensesOrNullAsync'].every((n) => hr.includes(`LogFailure(nameof(${n}), ex); return LoadFailedNotice.ShouldNotify(ex) ? null : new();`));
  const pages = [
    ['src/HitPan.Web/Pages/HR/HrAttendancePage.razor', 'GetAttendanceOrNullAsync'],
    ['src/HitPan.Web/Pages/HR/HrOvertimePage.razor', 'GetOvertimeOrNullAsync'],
    ['src/HitPan.Web/Pages/HR/HrExpenseRequestPage.razor', 'GetHrExpensesOrNullAsync'],
  ].every(([f, n]) => { const t = codeOf(f); return t.includes(`await HrSvc.${n}(`) && t.includes('if (rows is null) Snackbar.Add(LoadFailedNotice.Text, Severity.Warning);'); });
  const stockOnce = ['src/HitPan.Web/Pages/Stock/StockAdjustPage.razor', 'src/HitPan.Web/Pages/Stock/StockTransferPage.razor'].every((f) => {
    const t = codeOf(f);
    return t.includes('_quietLoadNoticeOnce = true;') && t.includes('if (!_quietLoadNoticeOnce) LoadFailedNotice.Show(Snackbar, _hp15Ex);') && t.includes('_quietLoadNoticeOnce = false;');
  });
  const gate403 = codeOf('src/HitPan.Web/Pages/Purchase/PurchaseStatisticsPage.razor').includes('LoadFailedNotice.Show(Snackbar, _hp15Ex);')
    && codeOf('src/HitPan.Web/Pages/Support/CsInboxPage.razor').includes('LoadFailedNotice.Show(Snackbar, ex);');
  const login = codeOf('src/HitPan.Web/Pages/Login.razor');
  const loginCode = login.split(/\r?\n/).filter((l) => /Console\.Error/.test(l)); // ⬛ 옛 꼴 = 줄 머리 주석만 거름(&& !/^\s*(\/\/|@\*)/) — login 이 이미 주석 뗀 글
  const loginOk = login.includes('Logger.LogWarning(ex, "[Login] 자동 로그아웃 안내 표시 읽기 실패");') && loginCode.length === 0;
  check('B17 앱 원문(주석 뗌) — HR OrNull 3 · 화면 3 쉬운 알림 · 재고 2화면 한 번 표지 · 403 거름 2 · Login Console.Error 코드 줄 0 · 주석 거름 반례 16',
    orNull && pages && stockOnce && gate403 && loginOk && stripCases.length === 16 && stripBad.length === 0,
    `OrNull ${orNull} · 화면 ${pages} · 재고 한 번 ${stockOnce} · 403 거름 ${gate403} · Login ${loginOk}(코드 줄 ${loginCode.length}) · 주석 거름 어긋남 ${stripBad.length ? stripBad.join(' ¶ ') : '0'}`);
}

// ── B18 (고침2 · PM 결재 §333 · [4] P2-2) — 화면(WASM) 코드의 Console.Error 자리 = 이름 목록과 정확히 같음 ──
//   흰 띠는 Console.Error 한 줄로 뜬다. 장면이 안 여는 자리의 되돌림(PurchaseStatusPage:221 · HrService.LogFailure …)을 이 세기가 막는다(동작 장면의 보조).
//   훑는 곳 = 브라우저에 실리는 두 프로젝트(src/HitPan.Web · 그것이 참조하는 src/HitPan.Contracts)의 .razor · .cs — 주석 뗀 코드.
//   남은 11 = 업데이트 · 로그아웃(U · PR-2 몫). PR-2 가 줄이면 이 목록에서도 뺀다(줄 번호가 아니라 파일 + 글 머리라 줄 밀림엔 안 흔들림).
//   못 잡는 것 = 경고 기록을 아예 지우기(Console.Error 가 안 늘어남) · LogCritical · Contracts 밖 새 프로젝트 · 반사로 부르기.
const CONSOLE_ERROR_ALLOWED = Object.freeze([
  'HitPan.Web/Components/Common/UpdateConsentGate.razor | [UpdateConsentGate] 메인PC 확인 실패',
  'HitPan.Web/Components/Common/UpdateConsentGate.razor | [HP15][UpdateConsentGate]',
  'HitPan.Web/Components/Common/UpdateProgressOverlay.razor | [UpdateProgressOverlay]',
  'HitPan.Web/Layout/Sidebar.razor | [HP15][Sidebar/Version]',
  'HitPan.Web/Layout/Sidebar.razor | [Sidebar/UpdateIssue] 업데이트 팝업을 받을 곳이 없습니다.',
  'HitPan.Web/Layout/Sidebar.razor | [Sidebar/UpdateIssue]',
  'HitPan.Web/Services/AuthService.cs | [Auth] 409 본문 해석 실패',
  'HitPan.Web/Services/AuthService.cs | [Auth] 로그아웃 서버 처리 실패',
  'HitPan.Web/Services/AuthService.cs | [Auth] 로그아웃 요청 실패',
  'HitPan.Web/Services/AuthService.cs | [Auth] 로그아웃 미완료 표시 저장 실패',
  'HitPan.Web/Services/AuthService.cs | [Auth] 업데이트 안내 표 지우기 실패',
]);
// 한 파일 글 → 자리 이름들. 글 머리 = 부름의 첫 글자열에서 끼움 칸({) · 괄호 앞까지(끝 「:」 뗌). 글자열로 안 시작하면 「(글 없음)」.
function consoleErrorNames(rel, src) {
  const code = stripComments(src);
  const names = [];
  const re = /\bConsole\s*\.\s*(?:Error|OpenStandardError|SetError)\b/g;
  for (let m = re.exec(code); m; m = re.exec(code)) {
    const s = /^\s*\.\s*Write(?:Line)?(?:Async)?\s*\(\s*[$@]*"([^"{(]*)/.exec(code.slice(re.lastIndex, re.lastIndex + 400));
    names.push(`${rel} | ${s ? s[1].replace(/[:\s]+$/, '') : '(글 없음)'}`);
  }
  if (/\busing\s+(?:static\s+(?:global::)?System\.Console\b|\w+\s*=\s*(?:global::)?System\.Console\b)/.test(code)) names.push(`${rel} | (Console 별칭)`);
  return names;
}
{
  const files = [];
  const walk = (dir, rel) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      if (e.isDirectory()) { if (!['bin', 'obj', 'node_modules'].includes(e.name)) walk(path.join(dir, e.name), `${rel}/${e.name}`); } else if (/\.(razor|cs)$/.test(e.name)) files.push([`${rel}/${e.name}`, path.join(dir, e.name)]);
    }
  };
  for (const p of ['HitPan.Web', 'HitPan.Contracts']) walk(path.join(ROOT, 'src', p), p);
  const found = files.flatMap(([rel, abs]) => consoleErrorNames(rel, fs.readFileSync(abs, 'utf8')));
  // 여분까지 세는 빼기(같은 이름 두 번 = 하나는 늘어난 것)
  const minus = (a, b) => { const l = b.slice(); return a.filter((x) => { const i = l.indexOf(x); if (i < 0) return true; l.splice(i, 1); return false; }); };
  const extra = minus(found, CONSOLE_ERROR_ALLOWED);
  const gone = minus(CONSOLE_ERROR_ALLOWED, found);
  // 반례 — 되돌림 꼴은 세고 · 주석 · 경고 기록은 안 센다
  const n = (s) => consoleErrorNames('x', s).length;
  const counter = [
    ['Console.Error.WriteLine($"[HP15] " + e.Message);', 1], ['=> Console.Error.WriteLine($"[HrService.{where}] x");', 1],
    ['System.Console.Error.Write("a"); Console\n  .Error.WriteLine("b");', 2], ['using static System.Console;', 1], ['using C = System.Console;', 1],
    ['// Console.Error.WriteLine("a");', 0], ['X(); // Console.Error.WriteLine("a");', 0], ['/* Console.Error.WriteLine("a"); */', 0],
    ['@*\n Console.Error.WriteLine("a");\n*@', 0], ['Logger.LogWarning(e, "a"); Console.WriteLine("b");', 0],
  ].filter(([s, w]) => n(s) !== w).map(([s]) => s);
  check('B18 화면(WASM) 코드 Console.Error 자리 = 이름 목록 11(주석 뗌 · 늘어도 줄어도 빨강) · 반례 10',
    files.length > 100 && CONSOLE_ERROR_ALLOWED.length === 11 && extra.length === 0 && gone.length === 0 && counter.length === 0,
    `파일 ${files.length} · 찾음 ${found.length} · 목록 밖 ${extra.length ? extra.join(' ¶ ') : '0'} · 목록에만 있음 ${gone.length ? gone.join(' ¶ ') : '0'} · 어긋난 반례 ${counter.length ? counter.join(' ¶ ') : '0'}`);
}

const bad = results.filter((x) => !x.ok).length;
console.log(`띠 자체시험 합계 ${results.length - bad}/${results.length} PASS`);
process.exit(bad === 0 ? 0 : 1);
