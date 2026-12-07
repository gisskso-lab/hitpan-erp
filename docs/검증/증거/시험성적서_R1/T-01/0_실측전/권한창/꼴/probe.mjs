// probe.mjs — R1 T-01 실측 전 조건 ㉻ fetch 시험 (꼴 고정 = 검증팀 · 실행 = 실측팀 · 판정 = 검증팀)
//   근거: docs/검증/병렬이슈/20261207_R1_T-01_재검토14_P2_CTO고름.md §3 ㉻ 열 · §3-1 (가지 docs/20261205-03-작3-일괄고침 @060c69da)
//   도구 = Node v26.14.0 · Playwright 1.65.2 · chromium-1255 (P17 과 같은 판) · 이 파일과 같은 폴더에 playwright 1.65.2 가 깔려 있어야 함
//   launch · newContext 줄 = 실측지시문 전문 :287 글자 그대로 (권한 · 인자 더함 0)
//   fetch 꼴 = 앱 src/HitPan.Web/wwwroot/js/hitpan-mainpc-proof.js @7a937e87 :57 · :61-62 · :64-71 · :79 · :118-120
//   대상 = 표본 서버 http://127.0.0.1:18419 → http://localhost:18419 (실물 5257 접속 0)
//   창(권한 창 포함)은 누르지 않음 · 사진 = 브라우저 창 영역만 (fetch 시작 뒤 2 초 · 12 초)
//   출력 = 표준 출력 + ./out/probe-out.txt (UTF-8) · 사진 = ./out/shot_02s.png · ./out/shot_12s.png
import { createRequire } from 'node:module';
import { mkdirSync, appendFileSync, existsSync } from 'node:fs';
import { execFile } from 'node:child_process';
import { resolve } from 'node:path';
const require = createRequire(import.meta.url);

const { chromium } = require('playwright');
const PAGE_URL = 'https://example.com/';
const TARGETS = ['http://127.0.0.1:18419', 'http://localhost:18419'];
const TIMEOUT_MS = 10000;
const SHOTS_MS = [2000, 12000];
const OUT = resolve('./out');
const OUT_TXT = resolve(OUT, 'probe-out.txt');

if (existsSync(OUT_TXT)) { console.log('[STOP] out/probe-out.txt 남음 · 새 폴더에서 다시'); process.exit(1); }
mkdirSync(OUT, { recursive: true });
const iso = () => new Date().toISOString();
const say = (s) => { console.log(s); appendFileSync(OUT_TXT, s + '\n', 'utf8'); };

// 브라우저 창 영역만 찍기 — PowerShell(System.Drawing.CopyFromScreen) · 화면 읽기뿐 · 쓰기 = 사진 파일 하나
const shoot = (file, l, t, w, h) => new Promise((done) => {
  const ps = [
    'Add-Type -AssemblyName System.Drawing',
    "Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class HpDpi{[DllImport(\"user32.dll\")]public static extern bool SetProcessDPIAware();}'",
    '[HpDpi]::SetProcessDPIAware() | Out-Null',
    '$b = New-Object System.Drawing.Bitmap ' + w + ', ' + h,
    '$g = [System.Drawing.Graphics]::FromImage($b)',
    '$g.CopyFromScreen(' + l + ', ' + t + ', 0, 0, $b.Size)',
    "$b.Save('" + file.replace(/'/g, "''") + "', [System.Drawing.Imaging.ImageFormat]::Png)",
    '$g.Dispose(); $b.Dispose()'
  ].join('; ');
  const enc = Buffer.from(ps, 'utf16le').toString('base64');
  execFile('powershell.exe', ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-EncodedCommand', enc], { windowsHide: true, timeout: 15000 }, (e) => done(e ? ('fail ' + (e.code ?? e.name)) : 'ok'));
});

(async () => {
  let browser = null, context = null, page = null;
  try {
    say('[START] ' + iso() + ' | node ' + process.version + ' | playwright ' + require('playwright/package.json').version);
    browser = await chromium.launch({ headless: false }); context = await browser.newContext(); page = await context.newPage();
    // CTO 글 「chromium.version()」 = Playwright BrowserType 에 없음(types.d.ts · BrowserType 엔 version() 없음 · Browser 에 있음) → browser.version() 으로 그 한 줄을 남김
    say('[VER] browser.version() = ' + browser.version() + ' | executable = ' + ((chromium.executablePath().match(/chromium[-_][0-9]+/i) || ['?'])[0]));

    page.on('console', (m) => say('[CONSOLE] ' + iso() + ' | ' + m.type() + ' | ' + m.text()));
    page.on('pageerror', (e) => say('[PAGEERROR] ' + iso() + ' | ' + (e && e.name)));
    const mine = (u) => { try { return new URL(u).port === '18419'; } catch (e) { return false; } };
    page.on('request', (r) => { if (mine(r.url())) say('[REQ] ' + iso() + ' | ' + r.method() + ' ' + new URL(r.url()).origin + new URL(r.url()).pathname); });
    page.on('response', (r) => { if (mine(r.url())) say('[RESP] ' + iso() + ' | ' + r.request().method() + ' ' + new URL(r.url()).origin + ' | ' + r.status()); });
    page.on('requestfailed', (r) => { if (mine(r.url())) say('[REQFAILED] ' + iso() + ' | ' + r.method() + ' ' + new URL(r.url()).origin + ' | ' + ((r.failure() && r.failure().errorText) || '')); });

    const resp = await page.goto(PAGE_URL, { waitUntil: 'load', timeout: 30000 });
    const hdr = resp ? await resp.allHeaders() : {};
    const sec = await page.evaluate(() => window.isSecureContext);
    say('[PAGE] ' + iso() + ' | ' + PAGE_URL + ' | status ' + (resp ? resp.status() : 'none') + ' | csp-header ' + (Object.prototype.hasOwnProperty.call(hdr, 'content-security-policy') ? 'yes' : 'no') + ' | isSecureContext ' + sec);

    const dpr = await page.evaluate(() => window.devicePixelRatio);
    const cdp = await context.newCDPSession(page);
    const { windowId } = await cdp.send('Browser.getWindowForTarget');
    await page.bringToFront();

    const T0 = Date.now();
    say('[FETCH-START] ' + iso() + ' | 차례 ' + TARGETS.join(' -> '));
    // 앱 askOnce 꼴 그대로 (hitpan-mainpc-proof.js :61-62 · :64-71 · :79) · 두 주소 차례 (:118-120)
    //   앱은 첫 주소 답이 confirmed 참이 아닐 때만 둘째를 부름 — 표본 서버 답 = {"confirmed":false} 이므로 둘째도 늘 부름 = 이 차례와 같음
    const seq = page.evaluate(async ({ targets, timeoutMs }) => {
      const res = [];
      for (const origin of targets) {
        const ac = new AbortController();
        const timer = setTimeout(function () { ac.abort(); }, timeoutMs);
        const s = new Date().toISOString(); const t = performance.now();
        try {
          const r = await fetch(origin + '/api/devices/mainpc-proof', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ challenge: 'r1-t01-lna-probe' }),
            signal: ac.signal,
            credentials: 'omit',
            cache: 'no-store'
          });
          let confirmed = null; try { const b = await r.json(); confirmed = !!(b && b.confirmed); } catch (e) { confirmed = 'json-fail ' + (e && e.name); }
          res.push({ origin, start: s, result: 'ok', status: r.status, resOk: r.ok, confirmed, ms: Math.round(performance.now() - t) });
        } catch (e) {
          res.push({ origin, start: s, result: 'fail', name: e && e.name, ms: Math.round(performance.now() - t) });
        } finally {
          clearTimeout(timer);
        }
      }
      return res;
    }, { targets: TARGETS, timeoutMs: TIMEOUT_MS });

    const shots = SHOTS_MS.map((ms) => new Promise((r) => setTimeout(r, Math.max(0, T0 + ms - Date.now()))).then(async () => {
      const name = 'shot_' + String(ms / 1000).padStart(2, '0') + 's.png';
      const at = iso();
      let b;
      try { b = (await cdp.send('Browser.getWindowBounds', { windowId })).bounds; } catch (e) { say('[SHOT] ' + at + ' | ' + name + ' | bounds fail ' + (e && e.name)); return; }
      const l = Math.round(b.left * dpr), t = Math.round(b.top * dpr), w = Math.round(b.width * dpr), h = Math.round(b.height * dpr);
      const r = await shoot(resolve(OUT, name), l, t, w, h);
      say('[SHOT] ' + at + ' | +' + (Date.now() - T0) + 'ms | ' + name + ' | rect ' + l + ',' + t + ',' + w + 'x' + h + ' | dpr ' + dpr + ' | state ' + b.windowState + ' | ' + r);
    }));

    const results = await seq;
    for (const x of results) {
      say('[FETCH] ' + x.origin + ' | start ' + x.start + ' | ' + (x.result === 'ok'
        ? ('성공 | status ' + x.status + ' | ok ' + x.resOk + ' | confirmed ' + x.confirmed)
        : ('실패 | ' + x.name)) + ' | ' + x.ms + ' ms');
    }
    await Promise.all(shots);
    say('[FETCH-END] ' + iso() + ' | +' + (Date.now() - T0) + 'ms');
  } catch (e) {
    process.exitCode = 1;
    say('[STOP] ' + iso() + ' | ' + (e && e.name) + ' | ' + String((e && e.message) || '').split('\n')[0]);
  } finally {
    if (browser) { try { await browser.close(); } catch (e) { say('[CLOSE-FAIL] ' + (e && e.name)); } }
    say('[END] ' + iso() + ' | exitCode ' + (process.exitCode || 0));
  }
})();
