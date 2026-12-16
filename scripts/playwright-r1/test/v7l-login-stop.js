// V7-L 시험 — login() 실패 자리 멈춤 기록(작3 §3 L1 · L2 · §6 V7-L) · V7 불변 줄 중 갈래 L 몫
//
// 쓰는 법(scripts/playwright-r1 에서): node test/v7l-login-stop.js
//   - `playwright` 꾸러미가 require 로 잡혀야 한다(node_modules 또는 NODE_PATH) · 크로미움 = ms-playwright 캐시
//   - 실물 서버 · 실물 DB 접속 0 · 가짜 서버(test/fake-erp.js)만 · 계정 값 = 이 시험이 그때그때 만든 무작위 글자
// 판정 줄 = ASCII `OK` / `NG` 머리(한글 grep 판정 금지 꼴) · 끝 코드 0 = 모두 OK
'use strict';

const fs = require('fs');
const os = require('os');
const path = require('path');
const crypto = require('crypto');
const { spawn, execFileSync } = require('child_process');
const { createFakeErp, BODY_MARK } = require('./fake-erp');

const ROOT = path.join(__dirname, '..');
const ROUND = '2';
const USER_V = 'u' + crypto.randomBytes(6).toString('hex');
const PASS_V = 'p' + crypto.randomBytes(9).toString('hex');
const MASK_RAW = ['demo.example.com', '192.0.2.10', 'someone@example.com'];
const LOGIN_ERR = '로그인 뒤에도 로그인 화면에 머묾(계정 · 기기 승인 · 약관 동의 확인)';

let ng = 0;
function check(name, ok, note) {
    if (!ok) ng++;
    console.log(`${ok ? 'OK' : 'NG'} ${name}${note ? ' — ' + note : ''}`);
}

function runR1(base, out, extra) {
    return new Promise(resolve => {
        const args = [path.join(ROOT, 'run-r1.js'), '--base', base, '--out', out, '--round', ROUND,
            '--config', path.join(ROOT, 'config.example.json'), '--suite', 'T-02'].concat(extra || []);
        const env = Object.assign({}, process.env, { HITPAN_R1_USER: USER_V, HITPAN_R1_PASS: PASS_V });
        const p = spawn(process.execPath, args, { cwd: ROOT, env });
        let so = '', se = '';
        p.stdout.on('data', d => { so += d; });
        p.stderr.on('data', d => { se += d; });
        p.on('close', code => resolve({ code, so, se }));
    });
}

async function withServer(mode, fn) {
    const f = createFakeErp({ loginMode: mode });
    const port = await f.listen();
    try { return await fn(`http://127.0.0.1:${port}`, f); } finally { await f.close(); }
}

function sha(f) { return crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex'); }
function noSecret(s) { return !s.includes(USER_V) && !s.includes(PASS_V); }

(async () => {
    const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'v7l-'));
    const outA = path.join(tmp, 'a409');
    const outN = path.join(tmp, 'noapi');
    const outS = path.join(tmp, 'ok');
    console.log(`V7-L 시작 · 임시 ${tmp}`);

    // 0. 마스크 단위(L2 ⑤ · 주소 · IP · 메일 · 환경 변수 두 값)
    process.env.HITPAN_R1_USER = USER_V; process.env.HITPAN_R1_PASS = PASS_V;
    const C = require('../lib/common');
    const m = C.maskLoginText(`a ${USER_V} b ${PASS_V} https://x.hitpan.kr/p?q=1 10.0.0.5:5257 who@hitpan.kr t3.hitpan.kr 판 1.3.46`);
    check('마스크 단위 — 계정 값 · 주소 · IP · 메일 꼴 0', noSecret(m) && !/hitpan\.kr|10\.0\.0\.5|who@/.test(m) && m.includes('1.3.46'), m);
    delete process.env.HITPAN_R1_USER; delete process.env.HITPAN_R1_PASS;

    // 1. 세 길 함께: 409 머묾 · API 안 부름 · 성공
    const outD = path.join(tmp, 'device');
    const [rA, rN, rS, rD] = await Promise.all([
        withServer('409', b => runR1(b, outA)),
        withServer('noapi', b => runR1(b, outN)),
        withServer('ok', async (b, f) => { const r = await runR1(b, outS, ['--only', 'NONE-V7L']); r.logout = f.stats.logoutCalls; return r; }),
        withServer('device', b => runR1(b, outD))
    ]);

    // ── 기기 등록 안내 대화창 길(PM 덧 · Login.razor :597 ~ :621 꼴)
    const tD = path.join(outD, '_login_stop', ROUND, 'stop_login.txt');
    const sD = fs.existsSync(tD) ? fs.readFileSync(tD, 'utf8') : '';
    check('device · 끝 코드 1 · txt 있음', rD.code === 1 && fs.existsSync(tD), `code=${rD.code}`);
    check('device · 대화창 제목 줄 「기기 등록 안내」', /대화창 1 제목: 기기 등록 안내\r?\n/.test(sD));
    check('device · 대화창 본문 줄', /대화창 1 본문: 이 기기가 새 기기로 등록되었습니다\./.test(sD));
    check('device · 기기 승인 글자(알림 글 · 대화창 안) 있음', sD.includes('기기 승인 글자(알림 글 · 대화창 안 「승인」 · 「기기」): 있음'));
    check('device · 응답 상태 코드 200', /로그인 API 응답 상태 코드\(POST \/api\/auth\/login\): 200\r?\n/.test(sD));
    check('device · txt 계정 값 · 주소 · IP · 메일 꼴 0', fs.existsSync(tD) && noSecret(sD) && MASK_RAW.every(x => !sD.includes(x)));
    check('device · 콘솔 · 표준 오류 계정 값 글자 0', noSecret(rD.so) && noSecret(rD.se));

    // ── 409 길
    const dA = path.join(outA, '_login_stop', ROUND);
    const txtA = path.join(dA, 'stop_login.txt');
    const pngA = path.join(dA, 'stop_login.png');
    check('409 · 끝 코드 1', rA.code === 1, `code=${rA.code}`);
    check('409 · 원래 오류 글 그대로', rA.se.includes(`실행 중단: ${LOGIN_ERR}`));
    check('409 · stop_login.png 있음', fs.existsSync(pngA));
    check('409 · stop_login.txt 있음', fs.existsSync(txtA));
    const tA = fs.existsSync(txtA) ? fs.readFileSync(txtA, 'utf8') : '';
    check('409 · 알림 줄 「다른 PC에서 사용 중입니다.」', /알림 글 \d+: .*다른 PC에서 사용 중입니다\./.test(tA));
    check('409 · 「다른 PC」 표지 있음', tA.includes('④ 「다른 PC에서 사용 중」 글자: 있음'));
    check('409 · 응답 상태 코드 한 줄 409', /로그인 API 응답 상태 코드\(POST \/api\/auth\/login\): 409\r?\n/.test(tA));
    check('409 · 쪽 경로 = /login(호스트 0)', tA.includes('① 쪽 경로: /login') && !tA.includes('127.0.0.1'));
    check('409 · txt 계정 값 글자 0', fs.existsSync(txtA) && noSecret(tA));
    check('409 · txt 주소 · IP · 메일 꼴 0', fs.existsSync(txtA) && MASK_RAW.every(x => !tA.includes(x)));
    check('409 · txt 응답 본문 글자 0', fs.existsSync(txtA) && !tA.includes(BODY_MARK));
    check('409 · 콘솔 [LOGIN-STOP] 줄', rA.so.includes('[LOGIN-STOP]'));
    check('409 · 콘솔 · 표준 오류 계정 값 글자 0', noSecret(rA.so) && noSecret(rA.se));
    const pngSha = fs.existsSync(pngA) ? sha(pngA) : '';

    // ── API 안 부른 길
    const tN = path.join(outN, '_login_stop', ROUND, 'stop_login.txt');
    const sN = fs.existsSync(tN) ? fs.readFileSync(tN, 'utf8') : '';
    check('noapi · 끝 코드 1 · txt 있음', rN.code === 1 && fs.existsSync(tN), `code=${rN.code}`);
    check('noapi · 응답 상태 코드 = 응답 없음', /로그인 API 응답 상태 코드\(POST \/api\/auth\/login\): 응답 없음/.test(sN));

    // ── 성공 길
    check('ok · 끝 코드 0', rS.code === 0, `code=${rS.code} ${rS.se.slice(0, 200)}`);
    check('ok · _login_stop 폴더 0', !fs.existsSync(path.join(outS, '_login_stop')));
    check('ok · 콘솔 [LOGIN-STOP] 0', !rS.so.includes('[LOGIN-STOP]'));
    console.log(`   (참고) ok 길 로그아웃 API 받음 = ${rS.logout}`);

    // 2. 같은 자리 다시 — 덮지 않음(이름 끝 시각)
    const rA2 = await withServer('409', b => runR1(b, outA));
    const files = fs.existsSync(dA) ? fs.readdirSync(dA) : [];
    check('409 다시 · 끝 코드 1', rA2.code === 1);
    check('409 다시 · 첫 사진 덮지 않음(sha 같음)', pngSha && fs.existsSync(pngA) && sha(pngA) === pngSha);
    check('409 다시 · 시각 붙은 새 png · txt', files.some(f => /^stop_login_.+\.png$/.test(f)) && files.some(f => /^stop_login_.+\.txt$/.test(f)), files.join(','));

    // 3. V7 갈래 L 몫 — 불변 줄
    const git = a => execFileSync('git', a, { cwd: ROOT, encoding: 'utf8', env: Object.assign({}, process.env, { MSYS_NO_PATHCONV: '1' }) });
    try {
        const base = git(['merge-base', 'HEAD', 'origin/main']).trim();
        const ns = git(['diff', '--numstat', base, '--', 't02.js', 't03.js', 'lib/erp.js']).trim();
        check('V7 · t02 · t03 · erp.js 바뀜 0', ns === '', ns);
        const nc = git(['diff', '--numstat', base, '--', 'lib/common.js', 'run-r1.js']).trim();
        const dels = nc ? nc.split('\n').map(l => Number(l.split('\t')[1])) : [];
        check('V7 · common.js · run-r1.js 지운 줄 0', dels.every(d => d === 0), nc.replace(/\t/g, ' '));
    } catch (e) {
        check('V7 · git 대조', false, String(e).slice(0, 160));
    }
    const runSrc = fs.readFileSync(path.join(ROOT, 'run-r1.js'), 'utf8');
    check('V7 · scriptFiles 다섯 그대로', runSrc.includes("['run-r1.js', 't02.js', 't03.js', 'lib/common.js', 'lib/erp.js']"));
    const cSrc = fs.readFileSync(path.join(ROOT, 'lib', 'common.js'), 'utf8');
    check('V7 · common.js 의 t11kit require 0', !/require\([^)]*t11kit/.test(cSrc));

    console.log(`\nV7-L 끝 · NG ${ng} · 임시 ${tmp}`);
    process.exit(ng ? 1 : 0);
})().catch(e => { console.log(`NG 시험 자체 예외 — ${String(e && e.stack || e).slice(0, 400)}`); process.exit(1); });
