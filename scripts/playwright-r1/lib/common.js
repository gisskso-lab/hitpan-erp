// R1 실측 공통 도구 — 로그인 · 걸음 실행 틀 · 화면 조작 · 증거(사진 · trace · 관찰값 · sha256)
//
// 근거: docs/운영기록/20261213작2_신뢰도95_실측검증기준상향_정체금지_작업지시서.md §2-2 · §3 · DC-697 · DC-657
//
// 🔴 이 스크립트는 통과 · 실패를 판정하지 않는다(SoD — 판정 = 검증팀). 관찰값만 적는다.
// 🔴 기대값을 넣지 않는다 — 기대값은 검증팀 문서(docs/검증/선행/20261213_R1_T02-T08_기대값/)에만 있다.
// 🔴 계정 · 비밀번호는 환경 변수로만 받는다. 로그인은 trace 를 켜기 전에 끝낸다(trace 에 입력 글자가 남지 않게).
// 🔴 끝에 반드시 로그아웃 + 브라우저 종료(세션을 놓아 준다).
'use strict';

const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const os = require('os');

// ───────────────────────── 인자 · 설정 ─────────────────────────

function parseArgs(argv) {
    const a = {};
    for (let i = 2; i < argv.length; i++) {
        const k = argv[i];
        if (!k.startsWith('--')) continue;
        const key = k.slice(2);
        const next = argv[i + 1];
        if (next === undefined || next.startsWith('--')) { a[key] = true; } else { a[key] = next; i++; }
    }
    return a;
}

function usageAndExit(name, msg) {
    if (msg) console.error(`[인자 오류] ${msg}`);
    console.error(`쓰는 법: node ${name} --base <주소> --out <증거 뿌리> --round <회차> --config <설정.json>` +
        ' [--only <ID,ID>] [--target-sha <SHA>] [--package-sha256 <해시>] [--app-version <판>] [--env-label <환경>] [--headed]');
    process.exit(2);
}

function loadConfig(file) {
    const raw = fs.readFileSync(file, 'utf8').replace(/^﻿/, '');
    return JSON.parse(raw);
}

function readCreds(suffix) {
    // suffix '' = 첫 계정 · '2' = 두 번째 계정(동시 걸음용)
    const u = process.env[`HITPAN_R1_USER${suffix}`];
    const p = process.env[`HITPAN_R1_PASS${suffix}`];
    if (!u || !p) return null;
    return { u, p };
}

// ───────────────────────── 증거 파일 ─────────────────────────

function safeFolder(id) {
    // 「T-02 걸음 1」 → 「T-02_걸음1」 · 「T-02 예-1」 → 「T-02_예-1」
    return id.replace(/\s+/, '_').replace(/\s+/g, '');
}

function sha256File(file) {
    return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}

function listFiles(dir) {
    const out = [];
    if (!fs.existsSync(dir)) return out;
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
        const p = path.join(dir, e.name);
        if (e.isDirectory()) out.push(...listFiles(p)); else out.push(p);
    }
    return out;
}

function nowIso() { return new Date().toISOString(); }

// ───────────────────────── 실행 틀 ─────────────────────────

class Runner {
    constructor(opts) {
        this.opts = opts;            // { base, out, round, config, only, meta, headed, scriptFiles }
        this.browser = null;
        this.sessions = [];          // { ctx, page, label }
        this.statePath = path.join(opts.out, `_r1_state_${opts.round}.json`);
        this.state = fs.existsSync(this.statePath) ? JSON.parse(fs.readFileSync(this.statePath, 'utf8')) : {};
        this.stepDirs = [];
        this.summary = [];
        setLoginStopContext(opts.out, opts.round);   // 🆕 20261216작3 L1 — login() 실패 자리 기록의 출력 뿌리 · 회차(인자 불변)
    }

    saveState() { fs.writeFileSync(this.statePath, JSON.stringify(this.state, null, 2), 'utf8'); }

    wants(id) {
        if (!this.opts.only) return true;
        return this.opts.only.split(',').map(s => s.trim()).some(x => x === id || safeFolder(x) === safeFolder(id));
    }

    async launch() {
        const { chromium } = require('playwright');
        const launchOpt = { headless: !this.opts.headed };
        if (process.env.HITPAN_R1_CHROME && fs.existsSync(process.env.HITPAN_R1_CHROME)) {
            launchOpt.executablePath = process.env.HITPAN_R1_CHROME;
        }
        this.browser = await chromium.launch(launchOpt);
        this.playwrightVersion = (() => { try { return require('playwright/package.json').version; } catch (e) { return '읽지 못함'; } })();
    }

    // 로그인한 세션 하나를 연다. trace 는 로그인 뒤에 켠다.
    // persist = false 면 걸음 하나에서만 쓰는 세션(동시 걸음의 두 번째 사람) — 걸음 끝에 trace 를 그 폴더에 남기고 닫는다.
    async openSession(label, credSuffix, persist) {
        const creds = readCreds(credSuffix);
        if (!creds) throw new Error(`환경 변수 HITPAN_R1_USER${credSuffix} / HITPAN_R1_PASS${credSuffix} 가 비어 있다`);
        const ctx = await this.browser.newContext({ ignoreHTTPSErrors: true, viewport: { width: 1600, height: 1000 }, locale: 'ko-KR' });
        const dev = process.env[`HITPAN_R1_DEVICE_ID${credSuffix}`];
        if (dev) {
            // 미승인 기기면 403 이 쏟아져 빈 화면을 결함으로 잘못 읽는다(8/28 사고) — 실측 PC 의 승인된 기기 값을 넣는다.
            await ctx.addInitScript(id => { try { localStorage.setItem('hitpan_device_id', id); } catch (e) { } }, dev);
        }
        const page = await ctx.newPage();
        const s = { ctx, page, label, net: [], errors: [] };
        page.on('response', r => { if (r.status() >= 400) s.net.push({ t: nowIso(), status: r.status(), url: maskUrl(r.url()) }); });
        page.on('pageerror', e => s.errors.push({ t: nowIso(), msg: String(e).slice(0, 300) }));
        await login(page, this.opts.base, creds);
        creds.p = null;
        await ctx.tracing.start({ screenshots: true, snapshots: true, sources: false, title: `R1 ${label}` });
        if (persist !== false) this.sessions.push(s);
        return s;
    }

    // 걸음 하나 = 폴더 하나: {out}/{시험ID}/{회차}/
    async step(id, meta, fn) {
        if (!this.wants(id)) return;
        const dir = path.join(this.opts.out, safeFolder(id), String(this.opts.round));
        fs.mkdirSync(dir, { recursive: true });
        this.stepDirs.push(dir);
        const rec = {
            시험ID: id,
            회차: this.opts.round,
            원천: meta.source,
            하는일: meta.action,
            입력값: meta.input || {},
            시작: nowIso(),
            끝: null,
            대상: { 주소: this.opts.base, ...this.opts.meta },
            환경: { node: process.version, playwright: this.playwrightVersion, os: `${os.platform()} ${os.release()}`, 표시: this.opts.meta.envLabel || '' },
            실행전상태: [],
            관찰값: [],
            화면사진: [],
            네트워크_400이상: [],
            페이지오류: [],
            실행예외: null,
            DB앞뒤질의자리: meta.db || '',
            판정: '적지 않음 — 판정은 검증팀(SoD)'
        };
        const lines = [];
        let shotNo = 0;
        const io = {
            dir,
            runner: this,
            base: this.opts.base,
            state: this.state,
            saveState: () => this.saveState(),
            cfg: this.opts.config,
            pre: (label, value) => { rec.실행전상태.push({ label, value }); lines.push(`[실행 전] ${label}: ${value}`); },
            obs: (label, value) => { rec.관찰값.push({ t: nowIso(), label, value }); lines.push(`[관찰] ${label}: ${value}`); console.log(`  ${id} | ${label}: ${String(value).slice(0, 160)}`); },
            shot: async (page, label) => {
                shotNo++;
                const f = `${String(shotNo).padStart(2, '0')}-${label.replace(/[\\/:*?"<>|\s]+/g, '_')}.png`;
                await page.screenshot({ path: path.join(dir, f), fullPage: true }).catch(e => io.obs('사진 실패', String(e).slice(0, 120)));
                rec.화면사진.push(f);
            },
            // 걸음 안에서 두 번째 세션을 열면 그 trace 도 이 폴더에 남긴다
            extraSessions: []
        };
        // 이 걸음 동안 각 세션의 trace 조각을 시작
        const netMark = this.sessions.map(s => s.net.length);
        const errMark = this.sessions.map(s => s.errors.length);
        for (const s of this.sessions) await s.ctx.tracing.startChunk({ title: `${id} ${s.label}` }).catch(() => { });
        // DB 앞 질의 자리(이 스크립트는 DB 에 붙지 않는다 — 실측 PC 의 읽기 질의 결과를 이 파일 옆에 붙인다)
        writeDbSlot(dir, id, meta.db, '앞');
        console.log(`\n=== ${id} 시작 — ${meta.action}`);
        try {
            await fn(io);
        } catch (e) {
            rec.실행예외 = String(e && e.stack || e).slice(0, 800);
            lines.push(`[실행 예외] ${rec.실행예외.split('\n')[0]}`);
            console.log(`  ${id} | 실행 예외: ${String(e).slice(0, 200)}`);
            for (const s of this.sessions) await s.page.screenshot({ path: path.join(dir, `zz-예외-${s.label}.png`), fullPage: true }).catch(() => { });
        }
        writeDbSlot(dir, id, meta.db, '뒤');
        for (let i = 0; i < this.sessions.length; i++) {
            const s = this.sessions[i];
            await s.ctx.tracing.stopChunk({ path: path.join(dir, `trace-${s.label}.zip`) }).catch(() => { });
            rec.네트워크_400이상.push(...s.net.slice(netMark[i] || 0).map(x => ({ 세션: s.label, ...x })));
            rec.페이지오류.push(...s.errors.slice(errMark[i] || 0).map(x => ({ 세션: s.label, ...x })));
        }
        for (const x of io.extraSessions) await closeSession(x, dir);
        rec.끝 = nowIso();
        fs.writeFileSync(path.join(dir, 'observation.json'), JSON.stringify(rec, null, 2), 'utf8');
        const head = [
            `시험 ID: ${id}`, `회차: ${this.opts.round}`, `원천: ${meta.source}`, `하는 일: ${meta.action}`,
            `대상 주소: ${this.opts.base}`, `대상 SHA: ${this.opts.meta.targetSha || '(인자 없음)'}`,
            `패키지 sha256: ${this.opts.meta.packageSha256 || '(인자 없음)'}`, `판: ${this.opts.meta.appVersion || '(인자 없음)'}`,
            `시작 ${rec.시작} · 끝 ${rec.끝}`, `판정: 적지 않음(검증팀)`, ''
        ];
        fs.writeFileSync(path.join(dir, '관찰값.txt'), '﻿' + head.concat(lines).join('\r\n') + '\r\n', 'utf8');
        this.summary.push({ id, dir, 관찰수: rec.관찰값.length, 예외: !!rec.실행예외 });
        this.saveState();
    }

    // 걸음 폴더마다 sha256.txt · 뿌리에 전체 목록
    writeHashes() {
        const all = [];
        for (const dir of this.stepDirs) {
            const files = listFiles(dir).filter(f => path.basename(f) !== 'sha256.txt');
            const body = files.map(f => `${sha256File(f)}  ${path.relative(dir, f).replace(/\\/g, '/')}`);
            fs.writeFileSync(path.join(dir, 'sha256.txt'), body.join('\n') + '\n', 'utf8');
            for (const f of files) all.push(`${sha256File(f)}  ${path.relative(this.opts.out, f).replace(/\\/g, '/')}`);
        }
        // 스크립트 자신의 해시(스크립트 SHA 고정 — 작업지시서 §2-2)
        for (const f of this.opts.scriptFiles || []) all.push(`${sha256File(f)}  [스크립트] ${path.basename(f)}`);
        const name = `_sha256_${this.opts.round}_${new Date().toISOString().replace(/[:.]/g, '-')}.txt`;
        fs.writeFileSync(path.join(this.opts.out, name), all.join('\n') + '\n', 'utf8');
        console.log(`\n산출 sha256 목록: ${path.join(this.opts.out, name)} (${all.length}줄)`);
    }

    async close() {
        for (const s of this.sessions) await closeSession(s, null);
        if (this.browser) await this.browser.close().catch(() => { });
    }
}

function writeDbSlot(dir, id, dbNote, when) {
    const f = path.join(dir, `db_${when}_질의자리.txt`);
    if (fs.existsSync(f)) return;
    fs.writeFileSync(f, '﻿' + [
        `# ${id} — DB ${when} 질의 자리`,
        `# 이 스크립트는 DB 에 붙지 않는다. 실측 PC 에서 읽기 전용 질의를 걸음 ${when === '앞' ? '시작 전' : '끝난 뒤'}에 돌려 결과를 아래에 붙인다.`,
        `# 볼 표 · 칸(원천 문서의 「예상값 — 표.칸」 칸에서 표 이름만 옮김 · 값은 적지 않음): ${dbNote || '(없음)'}`,
        `# 질의문 자체는 검증팀 기대값 문서의 「기계 관찰 지점」을 따른다.`,
        ''
    ].join('\r\n'), 'utf8');
}

async function closeSession(s, dir) {
    try {
        if (dir) await s.ctx.tracing.stop({ path: path.join(dir, `trace-${s.label}.zip`) }).catch(() => { });
        else await s.ctx.tracing.stop().catch(() => { });
        await logout(s.page);
    } catch (e) { console.log(`  (세션 ${s.label} 정리 중 예외: ${String(e).slice(0, 120)})`); }
    await s.ctx.close().catch(() => { });
}

function maskUrl(u) {
    // 질의 문자열의 토큰 꼴 값을 가린다
    return u.replace(/([?&](?:token|access_token|refresh|code|key)=)[^&]+/gi, '$1***').slice(0, 200);
}

// ───────────────────────── 로그인 · 로그아웃 ─────────────────────────

async function login(page, base, creds) {
    await page.goto(`${base}/login`, { waitUntil: 'domcontentloaded', timeout: 90000 });
    await page.waitForLoadState('networkidle', { timeout: 60000 }).catch(() => { });
    const idBox = page.getByLabel('아이디', { exact: true }).first();
    const pwBox = page.locator('input[type=password]').first();
    await idBox.waitFor({ timeout: 60000 });
    // MudBlazor 는 change/blur 에서 값을 묶는다 — fill 뒤 Tab
    await idBox.click();
    await idBox.fill(creds.u);
    await page.keyboard.press('Tab');
    await pwBox.click();
    await pwBox.fill(creds.p);
    await page.keyboard.press('Tab');
    const loginResp = watchLoginResponse(page);   // 🆕 20261216작3 L2 ④ — 로그인 API 상태 코드만 듣는다(기다림 0)
    await page.getByRole('button', { name: '로그인', exact: true }).first().click({ timeout: 20000 });
    await page.waitForURL(u => !/\/login/i.test(u.pathname), { timeout: 60000 }).catch(() => { });
    await page.waitForLoadState('networkidle', { timeout: 30000 }).catch(() => { });
    if (/\/login/i.test(new URL(page.url()).pathname)) await recordLoginStop(page, loginResp);   // 🆕 20261216작3 L1 · L2 — 아래 throw 바로 앞 기록(원래 오류 그대로)
    if (/\/login/i.test(new URL(page.url()).pathname)) throw new Error('로그인 뒤에도 로그인 화면에 머묾(계정 · 기기 승인 · 약관 동의 확인)');
    loginResp.off();   // 🆕 20261216작3 L2 ④ — 성공 길은 듣기만 걷음
}

// ───────────────────────── 🆕 20261216작3 L1 · L2 — login() 실패 자리 멈춤 기록(덧만) ─────────────────────────
//
// 근거: docs/운영기록/20261216작3_R1_T-11스크립트_끝읽기_작업지시서.md §3 L1 · L2 · §6 V7-L ·
//       docs/검증/병렬이슈/20261216_R1_작3_K-a~K-l_CTO판정.md 고칠 것 ⑧
// 🔴 판정 0 · 기대값 0 — 보이는 글자 · 응답 상태 코드만 적는다(본문 · 머리 0).
// 🔴 계정 값은 쓰지 않는다 — 환경 변수 값 → 라벨, 주소 · IP · 메일 꼴 → 라벨(maskLoginText).
// 🔴 이 덧 안의 예외는 콘솔 한 줄 뒤 삼킨다 — 원래 오류(login() 의 throw)를 가리지 않게.

const LOGIN_API_PATH = '/api/auth/login';   // AuthController.cs [Route("api/auth")] + [HttpPost("login")]
let loginStopCtx = null;                    // { out, round } — Runner 가 한 번 넘김

function setLoginStopContext(out, round) {
    loginStopCtx = { out: String(out), round: String(round) };
}

function maskLoginText(s) {
    let t = String(s == null ? '' : s);
    const keys = Object.keys(process.env).filter(k => /^HITPAN_R1_(USER|PASS)\d*$/.test(k));
    const pairs = keys.map(k => ({ v: process.env[k], label: /_USER/.test(k) ? '[계정 아이디]' : '[계정 비밀값]' }))
        .filter(x => x.v && x.v.length >= 2)
        .sort((a, b) => b.v.length - a.v.length);
    for (const x of pairs) t = t.split(x.v).join(x.label);
    t = t.replace(/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}/g, '[메일]');
    t = t.replace(/\b[a-z][a-z0-9+.-]*:\/\/[^\s"'<>]+/gi, '[주소]');
    t = t.replace(/\b(?:\d{1,3}\.){3}\d{1,3}(?::\d+)?\b/g, '[IP]');
    t = t.replace(/\b(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}(?::\d+)?\b/gi, '[주소]');
    return t;
}

function watchLoginResponse(page) {
    const r = { status: null, off: () => { } };
    const onResp = resp => {
        try {
            if (resp.request().method() === 'POST' && new URL(resp.url()).pathname.replace(/\/+$/, '').toLowerCase() === LOGIN_API_PATH) r.status = resp.status();
        } catch (e) { console.log(`  [LOGIN-STOP] 응답 듣기 예외(무시): ${maskLoginText(String(e)).slice(0, 120)}`); }
    };
    page.on('response', onResp);
    r.off = () => { try { page.off('response', onResp); } catch (e) { console.log(`  [LOGIN-STOP] 듣기 걷기 예외(무시): ${maskLoginText(String(e)).slice(0, 120)}`); } };
    return r;
}

async function recordLoginStop(page, loginResp) {
    try {
        if (loginResp) loginResp.off();
        if (!loginStopCtx) { console.log('  [LOGIN-STOP] 출력 자리 없음(Runner 밖 호출) — 기록 건너뜀'); return; }
        const dir = path.join(loginStopCtx.out, '_login_stop', loginStopCtx.round);
        fs.mkdirSync(dir, { recursive: true });
        const t = nowIso();
        // 같은 자리에 파일이 있으면 덮지 않는다 — 이름 끝에 시각
        const clash = fs.existsSync(path.join(dir, 'stop_login.png')) || fs.existsSync(path.join(dir, 'stop_login.txt'));
        const stem = clash ? `stop_login_${t.replace(/[:.]/g, '-')}` : 'stop_login';
        const lines = [];
        const add = (label, value) => {
            const line = `${label}: ${maskLoginText(value)}`;
            lines.push(line);
            console.log(`  [LOGIN-STOP] ${line.slice(0, 200)}`);
        };
        let pathname = '(읽지 못함)';
        try { pathname = new URL(page.url()).pathname; } catch (e) { console.log(`  [LOGIN-STOP] 쪽 경로 읽기 예외: ${maskLoginText(String(e)).slice(0, 120)}`); }
        const heads = await page.locator('h1, h2, h3, h4, h5, h6, .mud-typography-h5').allInnerTexts().catch(() => []);
        const head = (heads.map(x => x.replace(/\s+/g, ' ').trim()).filter(Boolean)[0] || '(없음)').slice(0, 80);
        const notices = await page.locator('.mud-alert, .mud-snackbar, .mud-input-helper-text.mud-input-error, .mud-input-error')
            .allInnerTexts().catch(() => []);
        const noticeLines = notices.map(x => x.replace(/\s+/g, ' ').trim()).filter(Boolean).map(x => x.slice(0, 120));
        const body = await page.evaluate(() => (document.body && document.body.innerText) || '').catch(() => '');
        const errAlerts = await page.locator('.mud-alert[class*="error"]').count().catch(() => 0);
        const agreeBtn = await page.getByRole('button', { name: '동의하고 계속' }).count().catch(() => 0);
        // 대화창(.mud-dialog) — 「기기 등록 안내」 창(Login.razor :597 ~ :621 ConfirmDialog)이 로그인 화면 위에 떠 클릭을 기다리는 길(PM 덧 · 검증팀 ④)
        const dialogs = await page.locator('.mud-dialog').evaluateAll(els => els.map(el => {
            const pick = sel => { const x = el.querySelector(sel); return x ? (x.innerText || x.textContent || '') : ''; };
            return { title: pick('.mud-dialog-title'), content: pick('.mud-dialog-content'), all: el.innerText || el.textContent || '' };
        })).catch(() => []);
        const dialogLines = dialogs.map(d => {
            const one = x => String(x || '').replace(/\s+/g, ' ').trim().slice(0, 120);
            const title = one(d.title);
            const content = one(d.content) || one(d.all);
            return { title: title || '(제목 칸 없음)', content: content || '(본문 없음)' };
        });
        const noticeJoined = noticeLines.join(' ') + ' ' + dialogLines.map(d => `${d.title} ${d.content}`).join(' ');
        // 사진 — 아이디 · 비밀번호 칸만 가린다(그 둘 말고 가림 0)
        await page.screenshot({
            path: path.join(dir, `${stem}.png`), fullPage: true,
            mask: [page.getByLabel('아이디', { exact: true }), page.locator('input[type=password]')]
        }).catch(e => add('사진 실패', String(e).slice(0, 120)));
        add('① 쪽 경로', pathname);
        add('② 머리글', head);
        add('③ 로그인 오류 글(.mud-alert 오류)', errAlerts > 0 ? `있음(${errAlerts})` : '없음');
        add('④ 「다른 PC에서 사용 중」 글자', /다른\s*PC에서\s*사용\s*중/.test(body) ? '있음' : '없음');
        add('⑤ 「동의하고 계속」 단추', agreeBtn > 0 ? '있음' : '없음');
        add('⑥ 시각', t);
        add('기기 승인 글자(알림 글 · 대화창 안 「승인」 · 「기기」)',/승인|기기/.test(noticeJoined) ? '있음' : '없음');
        add('기기 승인 글자(화면 전체 「승인」 · 「기기」)', /승인|기기/.test(body) ? '있음' : '없음');
        add(`로그인 API 응답 상태 코드(POST ${LOGIN_API_PATH})`, loginResp && loginResp.status != null ? String(loginResp.status) : '응답 없음');
        add('알림 · 오류 글 줄 수', String(noticeLines.length));
        noticeLines.forEach((x, i) => add(`알림 글 ${i + 1}`, x));
        add('대화창 수(.mud-dialog)', String(dialogLines.length));
        dialogLines.forEach((d, i) => { add(`대화창 ${i + 1} 제목`, d.title); add(`대화창 ${i + 1} 본문`, d.content); });
        const headTxt = [`# login() 실패 자리 멈춤 기록 — 회차 ${loginStopCtx.round} · 판정 아님(검증팀) · 값 마스크`, `# 사진: ${stem}.png`, ''];
        fs.writeFileSync(path.join(dir, `${stem}.txt`), '﻿' + headTxt.concat(lines).join('\r\n') + '\r\n', 'utf8');
        console.log(`  [LOGIN-STOP] 기록: ${path.join(dir, stem)}.png · .txt`);
    } catch (e) {
        console.log(`  [LOGIN-STOP] 기록 중 예외(삼킴 · 원래 오류는 그대로 던짐): ${maskLoginText(String(e)).slice(0, 160)}`);
    }
}

async function logout(page) {
    try {
        const btn = page.getByRole('button', { name: '로그아웃' }).first();
        if (await btn.count()) {
            await btn.click({ timeout: 5000 });
            const yes = page.locator('.mud-dialog').getByRole('button', { name: /로그아웃|확인|예/ }).first();
            if (await yes.count()) await yes.click({ timeout: 3000 }).catch(() => { });
            await page.waitForTimeout(1500);
        }
    } catch (e) { /* 로그아웃 단추를 못 찾으면 저장소를 비운다 */ }
    await page.evaluate(() => { try { localStorage.clear(); sessionStorage.clear(); } catch (e) { } }).catch(() => { });
}

// ───────────────────────── 화면 조작 ─────────────────────────

async function go(page, base, route) {
    await page.goto(`${base}${route}`, { waitUntil: 'domcontentloaded', timeout: 90000 });
    await page.waitForLoadState('networkidle', { timeout: 45000 }).catch(() => { });
    await page.waitForTimeout(1500);
}

async function settle(page, ms) {
    await page.waitForLoadState('networkidle', { timeout: 30000 }).catch(() => { });
    await page.waitForTimeout(ms || 1200);
}

function btn(page, name) { return page.getByRole('button', { name, exact: true }).first(); }

// 단추가 있나 · 눌리나를 관찰값으로 남긴다(누르지 않음)
async function buttonState(page, name) {
    const b = page.getByRole('button', { name, exact: true });
    const n = await b.count();
    if (!n) return '없음';
    const dis = await b.first().isDisabled().catch(() => null);
    return dis ? '있음 · 눌리지 않음(disabled)' : '있음 · 눌림';
}

// 확인 창(MudMessageBox)의 단추를 누르고 창의 글을 돌려준다
async function dialogAnswer(page, yesText) {
    const dlg = page.locator('.mud-dialog').last();
    await dlg.waitFor({ timeout: 15000 });
    const text = (await dlg.innerText().catch(() => '')).replace(/\s+/g, ' ').trim();
    await dlg.getByRole('button', { name: yesText, exact: true }).first().click({ timeout: 10000 });
    return text;
}

// 떠 있는 알림(snackbar) 글을 모은다
async function snackbars(page, waitMs) {
    await page.waitForTimeout(waitMs || 1500);
    const t = await page.locator('.mud-snackbar').allInnerTexts().catch(() => []);
    return t.map(x => x.replace(/\s+/g, ' ').trim()).filter(Boolean);
}

async function fillAutocomplete(page, input, text) {
    await input.click();
    await input.fill('');
    await input.type(text, { delay: 40 });
    await page.waitForTimeout(900);
    const opt = page.locator('.mud-popover-open .mud-list-item').filter({ hasText: text }).first();
    if (await opt.count()) await opt.click();
    else await page.keyboard.press('Enter');
    await page.waitForTimeout(500);
    await page.keyboard.press('Tab');
}

async function selectMud(page, label, optionText) {
    await page.getByLabel(label, { exact: false }).first().click({ force: true });
    await page.waitForTimeout(500);
    await page.locator('.mud-popover-open .mud-list-item').filter({ hasText: optionText }).first().click();
    await page.waitForTimeout(500);
}

// 표의 머리글 글자로 칸 번호를 찾는다
async function columnIndex(table, headerText) {
    const heads = await table.locator('thead th').allInnerTexts();
    return heads.findIndex(h => h.replace(/\s+/g, '') === headerText.replace(/\s+/g, ''));
}

async function gridCell(page, headerText, rowIdx) {
    const table = page.locator('.mud-table').filter({ has: page.locator('thead th', { hasText: headerText }) }).first();
    const ci = await columnIndex(table, headerText);
    if (ci < 0) throw new Error(`표 머리글 「${headerText}」 을 못 찾음`);
    return table.locator('tbody tr').nth(rowIdx || 0).locator('td').nth(ci);
}

async function gridType(page, headerText, rowIdx, value) {
    const cell = await gridCell(page, headerText, rowIdx);
    const inp = cell.locator('input').first();
    await inp.click();
    await inp.fill(String(value));
    await page.keyboard.press('Tab');
    await page.waitForTimeout(500);
}

// 화면 표에서 낱말이 든 줄의 글을 모은다(관찰값)
async function rowsWith(page, keyword, max) {
    const rows = await page.locator('tr').filter({ hasText: keyword }).allInnerTexts().catch(() => []);
    return rows.slice(0, max || 10).map(r => r.replace(/\s+/g, ' ').trim());
}

async function bodyLinesWith(page, keywords, max) {
    const t = await page.evaluate(() => (document.body && document.body.innerText) || '').catch(() => '');
    const ks = [].concat(keywords);
    return t.split('\n').map(x => x.trim()).filter(x => x && ks.some(k => x.includes(k))).slice(0, max || 15);
}

// 문서 목록 창을 열어 전표번호 줄을 두 번 눌러 불러온다
async function openFromList(page, docNo) {
    await btn(page, '목록').click();
    const dlg = page.locator('.mud-dialog').last();
    await dlg.waitFor({ timeout: 15000 });
    const q = dlg.getByRole('button', { name: '조회', exact: true }).first();
    if (await q.count()) { await q.click(); await settle(page, 1500); }
    const cell = dlg.locator('td', { hasText: docNo }).first();
    await cell.waitFor({ timeout: 20000 });
    await cell.dblclick();
    await settle(page, 2000);
}

module.exports = {
    parseArgs, usageAndExit, loadConfig, Runner, go, settle, btn, buttonState, dialogAnswer, snackbars,
    fillAutocomplete, selectMud, gridType, gridCell, rowsWith, bodyLinesWith, openFromList, safeFolder, nowIso
};
// 🆕 20261216작3 L — 시험(test/v7l-login-stop.js)이 마스크를 따로 볼 수 있게 덧 내보냄(기존 내보냄 불변)
Object.assign(module.exports, { maskLoginText, setLoginStopContext });
