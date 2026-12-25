'use strict';
// u16_bo.js - jak4 red-before-fix measurement : L3-1 , L3-3 (phase A) , L4-2 , L4-1 (phase B) on the u15 test backoffice (127.0.0.1 only)
// args : phase(A|B) out_dir playwright_dir secret_file base_url profile_base headless(0|1) timeout_sec
// observes only (no verdict words) . never prints secret values . cookie = names and count only . headers = names only . no post data
// ASCII only on purpose : Korean UI words are built from char codes (no backslash-u escapes)
const fs = require('fs'), path = require('path');
const A = process.argv.slice(2);
const PHASE = A[0], OUT = A[1], PW = A[2], SECRET = A[3], BASE = A[4], PROF = A[5], HEADLESS = A[6] === '1', TMO = parseInt(A[7] || '300', 10);
if (!/^http:\/\/127\.0\.0\.1:[0-9]+$/.test(String(BASE))) { process.stderr.write('base_not_local\n'); process.exit(2); }
if (PHASE !== 'A' && PHASE !== 'B') { process.stderr.write('bad_phase\n'); process.exit(2); }
const { chromium } = require(PW);
let PWVER = 'unknown';
try { PWVER = String(require(path.join(PW, 'package.json')).version); } catch (e) { PWVER = 'unreadable'; }
const K = (a) => String.fromCharCode.apply(null, a);
const T_LOGOUT = K([0xB85C, 0xADF8, 0xC544, 0xC6C3]);
const T_DEL = K([0xC0AD, 0xC81C]);
const T_DEL_OK = K([0xC644, 0xC804, 0x20, 0xC0AD, 0xC81C]);
const TEN = {
  'L4-2': { id: 'a15a0000-0000-4000-8000-000000000002', name: 'U15 SYNTH TRIAL 01', code: 'U15TRL01', lab: 'TRL01' },
  'L4-1': { id: 'a15a0000-0000-4000-8000-000000000001', name: 'U15 SYNTH ACTIVE 01', code: 'U15ACT01', lab: 'ACT01' }
};
const now = () => new Date().toISOString();
const one = (s) => String(s == null ? '' : s).replace(/\s+/g, ' ').trim();
const mask = (s) => {
  let v = String(s == null ? '' : s);
  v = v.replace(/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+/g, '<email>');
  v = v.replace(/eyJ[A-Za-z0-9_.-]{10,}/g, '<jwt>');
  for (const k of Object.keys(TEN)) v = v.split(TEN[k].id).join('<' + TEN[k].lab + '>');
  v = v.replace(/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/g, '<uuid>');
  return v;
};
const cut = (s, n) => mask(one(s)).slice(0, n || 200);
const KEEPQ = ['error', 'returnUrl', 'ReturnUrl'];
const murl = (u) => {
  try {
    const x = new URL(u);
    const o = (x.origin === BASE) ? '' : (x.protocol + '//' + x.host);
    const q = [];
    x.searchParams.forEach((val, key) => { q.push(key + '=' + (KEEPQ.indexOf(key) >= 0 ? cut(val, 80) : '<v>')); });
    return mask(o + x.pathname) + (q.length ? '?' + q.join('&') : '');
  } catch (e) { return 'bad_url'; }
};
const pname = (p) => { try { return new URL(p.url()).pathname; } catch (e) { return 'bad_url'; } };

const sec = {};
try {
  for (const ln of fs.readFileSync(SECRET, 'utf8').split('\n')) { const i = ln.indexOf('='); if (i > 0) sec[ln.slice(0, i).trim()] = ln.slice(i + 1).trim(); }
} catch (e) { sec.__read_error = e.name; }

let cur = '_none';
const dirOf = (t) => { const d = path.join(OUT, t); fs.mkdirSync(d, { recursive: true }); return d; };
const obs = (t, s) => fs.appendFileSync(path.join(dirOf(t), 'obs.txt'), now() + ' | ' + s + '\n', 'utf8');
const rawf = (t, n, s) => fs.writeFileSync(path.join(dirOf(t), n), s, 'utf8');
const net = (s) => fs.appendFileSync(path.join(dirOf(cur), 'net.txt'), now() + ' | ' + s + '\n', 'utf8');
const hn = (h) => Object.keys(h || {}).map((x) => x.toLowerCase()).sort().join(',');
const cnt = (l) => l.count().catch(() => 0);
const settle = async (p) => { await p.waitForLoadState('load', { timeout: 30000 }).catch(() => {}); await p.waitForLoadState('networkidle', { timeout: 10000 }).catch(() => {}); await p.waitForTimeout(2000); };
const head = async (p) => cut(await p.locator('h1, h2, h3, h4, h5, h6, .mud-typography-h5').first().innerText({ timeout: 3000 }).catch(() => ''));

function hookNet(ctx) {
  const onPage = (p) => p.on('websocket', (ws) => net('WS | ' + murl(ws.url())));
  ctx.on('page', onPage);
  for (const p of ctx.pages()) onPage(p);
  ctx.on('request', (r) => net('REQ | ' + r.method() + ' | ' + r.resourceType() + ' | ' + murl(r.url()) + ' | req_header_names=' + hn(r.headers())));
  ctx.on('response', (r) => { const q = r.request(); net('RES | ' + r.status() + ' | ' + q.method() + ' | ' + q.resourceType() + ' | ' + murl(r.url()) + ' | res_header_names=' + hn(r.headers())); });
  ctx.on('requestfailed', (q) => net('REQFAILED | ' + q.method() + ' | ' + murl(q.url()) + ' | ' + one((q.failure() || {}).errorText)));
}
async function ck(ctx, t, tag) {
  const c = await ctx.cookies().catch(() => []);
  const names = c.map((x) => x.name).sort();
  obs(t, 'cookies_' + tag + ' count=' + c.length + ' hitpan_bo=' + names.filter((n) => n === 'hitpan_bo').length + ' names=' + (names.join(',') || 'none'));
  return c.length;
}
async function st(p, t, tag) {
  obs(t, 'state_' + tag + ' url=' + murl(p.url()) + ' | title=' + cut(await p.title().catch(() => '')) + ' | head=' + (await head(p)) +
    ' | pw_inputs=' + (await cnt(p.locator('input[type=password]'))) + ' | nav_links=' + (await cnt(p.locator('nav.bo2-nav a'))));
}
async function dom(p, t, tag) {
  const s = await p.locator('body').innerText({ timeout: 5000 }).catch(() => '');
  rawf(t, 'dom_' + tag + '.txt', mask(s) + '\n');
  obs(t, 'dom_' + tag + ' chars=' + s.length + ' has_logout_word=' + (s.indexOf(T_LOGOUT) >= 0 ? 'yes' : 'no'));
}

const tried = {};
async function login(p, t, who) {
  if (tried[who]) { obs(t, 'login_' + who + '=skipped_cap'); return 'cap'; }
  tried[who] = 1;
  const em = sec[who + '_email'], pw = sec[who + '_p8'];
  if (!em || !pw) { obs(t, 'login_' + who + '=no_secret keys_present=' + Object.keys(sec).filter((k) => k.indexOf('_p8') < 0).join(',')); return 'no_secret'; }
  const r = await p.goto(BASE + '/backoffice/login', { timeout: 30000 }).catch(() => null);
  await settle(p);
  obs(t, 'login_page status=' + (r ? r.status() : 'none') + ' url=' + murl(p.url()) + ' pw_inputs=' + (await cnt(p.locator('input[type=password]'))));
  const fe = p.locator('form input[name=email]'), fp = p.locator('form input[name=password]'), fb = p.locator('form button[type=submit]');
  if ((await cnt(fe)) !== 1 || (await cnt(fp)) !== 1 || (await cnt(fb)) !== 1) { obs(t, 'login_' + who + '=form_not_found'); return 'form'; }
  await fe.fill(em); await fp.fill(pw);
  await fb.click({ timeout: 10000 });
  await p.waitForURL((u) => !String(u.pathname).startsWith('/backoffice/login'), { timeout: 30000 }).catch(() => {});
  await settle(p);
  const p0 = pname(p);
  const ok = !p0.startsWith('/backoffice/');
  const err = ok ? 'none' : ((await p.locator('.bo-login-error').allInnerTexts().catch(() => [])).map((x) => cut(x)).join(' / ') || 'none');
  obs(t, 'login_' + who + '=' + (ok ? 'done' : 'not_done') + ' attempts=1 path=' + mask(p0) + ' login_error=' + err);
  return ok ? 'done' : 'not_done';
}

async function topbarLogout(ctx, p, w, t) {
  const pf = p.locator('.bo2-profile');
  const np = await cnt(pf);
  if (!np) { w('logout_click=not_clicked reason=profile_0'); return false; }
  await pf.first().click({ timeout: 10000 }); await p.waitForTimeout(1500);
  const it = p.locator('.bo2-profile-menu-item'); const n = await cnt(it);
  const ic = n ? one(await it.first().locator('.material-icons').innerText({ timeout: 3000 }).catch(() => '')) : '';
  const tx = n ? one(await it.first().innerText({ timeout: 3000 }).catch(() => '')) : '';
  w('logout_menu_items=' + n + ' icon=' + (ic || 'none') + ' has_logout_word=' + (tx.indexOf(T_LOGOUT) >= 0 ? 'yes' : 'no'));
  if (n !== 1 || ic !== 'logout') { w('logout_click=not_clicked reason=menu'); return false; }
  const seen = [];
  const h = (r) => { const q = r.request(); if (q.resourceType() === 'document' || q.method() !== 'GET') seen.push(q.method() + ' ' + r.status() + ' ' + murl(r.url())); };
  ctx.on('response', h);
  await it.first().click({ timeout: 10000 }); await settle(p);
  ctx.off('response', h);
  w('logout_click=clicked doc_or_nonget_responses=' + (seen.join(' ; ') || 'none'));
  return true;
}

async function L31(ctx, p) {
  const t = 'L3-1'; cur = t; obs(t, 'test_start');
  await ck(ctx, t, 'start');
  const lr = await login(p, t, 'hq');
  if (lr !== 'done') { obs(t, 'test_end reason=login_' + lr); return; }
  await st(p, t, 'after_login'); await ck(ctx, t, 'after_login'); await dom(p, t, 'after_login');
  await ck(ctx, t, 'before_logout');
  await topbarLogout(ctx, p, (s) => obs(t, s), t);
  await st(p, t, 'after_logout'); await ck(ctx, t, 'after_logout'); await dom(p, t, 'after_logout');
  let r = null;
  try { r = await p.goto(BASE + '/admin/tenants', { timeout: 30000 }); } catch (e) { obs(t, 'protected_goto_error=' + e.name); }
  const chain = [];
  if (r) { let q = r.request().redirectedFrom(); while (q) { const rs = await q.response().catch(() => null); chain.unshift(q.method() + ' ' + (rs ? rs.status() : 'none') + ' ' + murl(q.url())); q = q.redirectedFrom(); } }
  obs(t, 'protected_request GET /admin/tenants final_status=' + (r ? r.status() : 'none') + ' redirects=' + chain.length + ' chain=' + (chain.join(' > ') || 'none'));
  await settle(p);
  await st(p, t, 'after_protected'); await ck(ctx, t, 'after_protected'); await dom(p, t, 'after_protected');
  obs(t, 'test_end');
}

async function L33(ctx, p) {
  const t = 'L3-3'; cur = t; obs(t, 'test_start');
  await ck(ctx, t, 'start');
  const lr = await login(p, t, 'rs');
  if (lr !== 'done') { obs(t, 'test_end reason=login_' + lr); return 0; }
  await st(p, t, 'after_login'); await ck(ctx, t, 'after_login'); await dom(p, t, 'after_login');
  const c = await p.evaluate((L) => {
    const tw = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); let tn = 0;
    while (tw.nextNode()) { if ((tw.currentNode.nodeValue || '').indexOf(L) >= 0) tn++; }
    const ctl = Array.from(document.querySelectorAll('button, a, [role=button], [role=menuitem], input[type=submit], input[type=button]'));
    const txt = (e) => String(e.innerText || e.value || '');
    const has = ctl.filter((e) => txt(e).indexOf(L) >= 0).length;
    const icon = Array.from(document.querySelectorAll('.material-icons, .material-symbols-outlined')).filter((e) => String(e.textContent || '').trim() === 'logout').length;
    const forms = Array.from(document.querySelectorAll('form')).filter((f) => String(f.getAttribute('action') || '').toLowerCase().indexOf('signout') >= 0).length;
    const hrefs = Array.from(document.querySelectorAll('a[href]')).filter((a) => { const h = String(a.getAttribute('href') || '').toLowerCase(); return h.indexOf('logout') >= 0 || h.indexOf('signout') >= 0; }).length;
    const attr = Array.from(document.querySelectorAll('[aria-label], [title]')).filter((e) => { const s = String(e.getAttribute('aria-label') || '') + ' ' + String(e.getAttribute('title') || ''); return s.indexOf(L) >= 0 || s.toLowerCase().indexOf('logout') >= 0; }).length;
    const list = ctl.map((e) => e.tagName.toLowerCase() + ' | ' + txt(e).replace(/\s+/g, ' ').trim().slice(0, 60) + ' | ' + String(e.getAttribute('href') || ''));
    return { tn: tn, has: has, icon: icon, forms: forms, hrefs: hrefs, attr: attr, n: ctl.length, list: list, profile: document.querySelectorAll('.bo2-profile').length };
  }, T_LOGOUT).catch((e) => ({ err: e.name }));
  if (c.err) { obs(t, 'dom_count_error=' + c.err); }
  else {
    obs(t, 'logout_word_text_nodes=' + c.tn + ' controls_total=' + c.n + ' controls_with_logout_word=' + c.has + ' logout_icons=' + c.icon +
      ' signout_forms=' + c.forms + ' logout_or_signout_hrefs=' + c.hrefs + ' logout_aria_or_title=' + c.attr + ' profile_blocks=' + c.profile);
    rawf(t, 'controls_after_login.txt', c.list.map((x) => mask(x)).join('\n') + '\n');
  }
  try { fs.mkdirSync(path.join(OUT, '_photo'), { recursive: true }); await p.screenshot({ path: path.join(OUT, '_photo', 'L3-3_after_login.png'), fullPage: false }); obs(t, 'photo=taken (not for carry branch)'); } catch (e) { obs(t, 'photo=error ' + e.name); }
  obs(t, 'test_end');
  return c.err ? 0 : (c.has + c.icon);
}

async function L4(ctx, p, t) {
  cur = t; const g = TEN[t]; obs(t, 'test_start label=' + g.lab);
  for (let i = 0; i < 15 && (await cnt(p.locator('.mud-snackbar'))) > 0; i++) await p.waitForTimeout(1000);
  const r = await p.goto(BASE + '/admin/tenants/' + g.id, { timeout: 30000 }).catch(() => null);
  await settle(p);
  await p.getByText(g.code).first().waitFor({ timeout: 10000 }).catch(() => {});
  obs(t, 'detail_goto status=' + (r ? r.status() : 'none'));
  await st(p, t, 'detail'); await ck(ctx, t, 'detail'); await dom(p, t, 'detail_before');
  const body = await p.locator('body').innerText({ timeout: 5000 }).catch(() => '');
  const hasName = body.indexOf(g.name) >= 0, hasCode = body.indexOf(g.code) >= 0;
  obs(t, 'detail_shows_synthetic name=' + (hasName ? 'yes' : 'no') + ' code=' + (hasCode ? 'yes' : 'no'));
  if (!(hasName && hasCode)) { obs(t, 'delete_click=not_clicked reason=not_synthetic_page'); obs(t, 'test_end'); return; }
  const btns = p.locator('button'); const tx = await btns.allInnerTexts().catch(() => []);
  const idx = []; tx.forEach((s, i) => { if (one(s) === T_DEL) idx.push(i); });
  obs(t, 'delete_buttons_exact=' + idx.length);
  if (idx.length !== 1) { obs(t, 'delete_click=not_clicked reason=button_count'); obs(t, 'test_end'); return; }
  await btns.nth(idx[0]).click({ timeout: 10000 });
  const dlg = p.locator('.mud-dialog');
  await dlg.first().waitFor({ state: 'visible', timeout: 10000 }).catch(() => {});
  obs(t, 'dialog_count=' + (await cnt(dlg)) + ' dialog_text=' + cut(await dlg.first().innerText({ timeout: 3000 }).catch(() => ''), 400));
  const db = dlg.first().locator('button'); const dt = await db.allInnerTexts().catch(() => []);
  const di = []; dt.forEach((s, i) => { if (one(s) === T_DEL_OK) di.push(i); });
  obs(t, 'dialog_confirm_buttons_exact=' + di.length + ' dialog_buttons=' + (dt.map((x) => cut(x, 30)).join(' / ') || 'none'));
  if (di.length !== 1) { await p.keyboard.press('Escape').catch(() => {}); obs(t, 'confirm_click=not_clicked'); obs(t, 'test_end'); return; }
  obs(t, 'confirm_click_at=' + now());
  await db.nth(di[0]).click({ timeout: 10000 });
  const sb = p.locator('.mud-snackbar');
  await sb.first().waitFor({ state: 'visible', timeout: 15000 }).catch(() => {});
  const sbt = (await sb.allInnerTexts().catch(() => [])).map((x) => cut(x, 200));
  obs(t, 'snackbar_count=' + sbt.length + ' snackbar_text=' + (sbt.join(' / ') || 'none'));
  await p.waitForURL((u) => u.pathname === '/admin/tenants', { timeout: 15000 }).catch(() => {});
  await settle(p);
  await st(p, t, 'after_delete'); await dom(p, t, 'after_delete');
  obs(t, 'test_end');
}

async function release(ctx, p, t, adminBar, rsControls) {
  const w = (s) => fs.appendFileSync(path.join(dirOf(t), 'session_end.txt'), now() + ' | ' + s + '\n', 'utf8');
  try {
    let inApp = false;
    try { const u = new URL(p.url()); inApp = (u.origin === BASE) && !u.pathname.startsWith('/backoffice/'); } catch (e) { inApp = false; }
    w('in_app=' + inApp + ' path=' + murl(p.url()));
    if (inApp && adminBar) { await topbarLogout(ctx, p, w, t); }
    else if (inApp && !adminBar) {
      if (rsControls === 1) {
        const loc = p.locator('button, a, [role=button], [role=menuitem]').filter({ hasText: T_LOGOUT });
        if ((await cnt(loc)) === 1) { await loc.first().click({ timeout: 10000 }).catch(() => {}); await settle(p); w('logout_try=clicked_single_control path=' + murl(p.url())); }
        else w('logout_try=not_clicked reason=control_count');
      } else w('logout_try=not_clicked reason=logout_controls_' + rsControls);
    } else w('logout_try=not_needed');
    const b = (await ctx.cookies().catch(() => [])).length;
    await ctx.clearCookies().catch(() => {});
    const a = (await ctx.cookies().catch(() => [])).length;
    w('cookies_before_clear=' + b + ' after_clear=' + a);
  } catch (e) { w('release_error=' + e.name); }
  await ctx.close().catch(() => {});
  w('browser_closed=yes');
}

let active = null;
async function openCtx(t) {
  const dir = PROF + '_' + t;
  if (fs.existsSync(dir)) throw new Error('profile_exists');
  const opt = { headless: HEADLESS, locale: 'ko-KR' };
  if (HEADLESS) opt.viewport = { width: 1600, height: 900 }; else { opt.viewport = null; opt.args = ['--start-maximized']; }
  const ctx = await chromium.launchPersistentContext(dir, opt);
  active = ctx;
  hookNet(ctx);
  const p = ctx.pages()[0] || await ctx.newPage();
  const ua = await p.evaluate(() => navigator.userAgent).catch(() => 'error');
  let exe = 'unknown'; try { const m = /(chromium[a-z_]*-[0-9]+)/.exec(String(chromium.executablePath())); exe = m ? m[1] : 'other'; } catch (e) { exe = 'error'; }
  fs.appendFileSync(path.join(OUT, '_browser.txt'), [now() + ' | ctx=' + t, 'playwright=' + PWVER, 'browser_dir=' + exe, 'headless=' + HEADLESS, 'persistent_profile=new', 'userAgent=' + one(ua)].join(' | ') + '\n', 'utf8');
  return { ctx: ctx, p: p };
}

const timer = setTimeout(async () => {
  try { fs.writeFileSync(path.join(OUT, '_end.txt'), now() + ' | end timeout\n', 'utf8'); } catch (e) { process.stderr.write('end_write_error\n'); }
  try { if (active) { await active.clearCookies(); await active.close(); } } catch (e) { process.stderr.write('close_error\n'); }
  process.exit(3);
}, TMO * 1000);

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  fs.writeFileSync(path.join(OUT, '_start.txt'), now() + ' | phase=' + PHASE + ' | base=' + BASE + ' | secret_keys=' + Object.keys(sec).filter((k) => k.indexOf('_p8') < 0).join(',') + '\n', 'utf8');
  if (PHASE === 'A') {
    let o = await openCtx('L3-1');
    try { await L31(o.ctx, o.p); } catch (e) { obs('L3-1', 'test_error ' + e.name + ' ' + cut(e.message, 120)); }
    cur = 'L3-1'; await release(o.ctx, o.p, 'L3-1', true, 0); active = null;
    o = await openCtx('L3-3');
    let n = 0;
    try { n = await L33(o.ctx, o.p); } catch (e) { obs('L3-3', 'test_error ' + e.name + ' ' + cut(e.message, 120)); }
    cur = 'L3-3'; await release(o.ctx, o.p, 'L3-3', false, n); active = null;
  } else {
    const o = await openCtx('L4');
    cur = 'L4-2';
    await ck(o.ctx, 'L4-2', 'start');
    const lr = await login(o.p, 'L4-2', 'hq');
    if (lr === 'done') {
      for (const t of ['L4-2', 'L4-1']) {
        if (t === 'L4-1') obs(t, 'login=shared_with_L4-2 (one login for phase B)');
        try { await L4(o.ctx, o.p, t); } catch (e) { obs(t, 'test_error ' + e.name + ' ' + cut(e.message, 120)); }
      }
    } else { obs('L4-2', 'test_end reason=login_' + lr); obs('L4-1', 'test_end reason=login_' + lr + ' (shared login)'); }
    cur = 'L4-1'; await release(o.ctx, o.p, 'L4-1', true, 0); active = null;
  }
  clearTimeout(timer);
  fs.writeFileSync(path.join(OUT, '_end.txt'), now() + ' | end done\n', 'utf8');
})().catch((e) => {
  try { fs.writeFileSync(path.join(OUT, '_fatal.txt'), now() + ' | ' + e.name + ' | ' + cut(e.message, 300) + '\n', 'utf8'); } catch (e2) { process.stderr.write('fatal_write_error\n'); }
  process.exit(1);
});
