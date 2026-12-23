// 로컬 자리 전용 — seed-children.js 뒤에 한 번. ① 「가」 에게 메뉴 권한 전부(동시 걸음의 두 번째 사람)
// ② seed-children.js 가 일부러 열어 둔 「다」 세션을 놓음 ③ 자기가 연 부모 세션도 놓음. 값 출력 0.
// 🔴 실측 PC 에서는 쓰지 않는다 — 거기서는 T-11 이 화면으로 권한을 준다. 주소는 127.0.0.1:18080 만.
'use strict';
const fs = require('fs');

const BASE = 'http://127.0.0.1:18080';

async function call(method, path, token, body) {
    const headers = { 'Content-Type': 'application/json', 'User-Agent': 'HitPanLocalSeed/1' };
    if (token) headers.Authorization = `Bearer ${token}`;
    const r = await fetch(`${BASE}${path}`, { method, headers, body: body ? JSON.stringify(body) : undefined });
    const text = await r.text();
    let json = null;
    if (text) { try { json = JSON.parse(text); } catch (e) { console.log(`응답이 JSON 아님 ${method} ${path} · ${e.name}`); } }
    return { status: r.status, json };
}

(async () => {
    let code = 0;
    const login = await call('POST', '/api/auth/login', null, {
        email: process.env.UI_LOGIN_PARENT, password: process.env.UI_PW_PARENT, deviceType: 'pc', deviceName: 'local-seed', deviceFingerprint: 'local-seed-fp'
    });
    const token = login.json && (login.json.accessToken || login.json.AccessToken);
    if (login.status !== 200 || !token) { console.log(`부모 로그인 상태 ${login.status}`); process.exit(1); }
    try {
        const all = await call('GET', '/api/permissions', token);
        const list = Array.isArray(all.json) ? all.json : [];
        const ga = list.find(x => (x.empName || x.userName) === '시험 가');
        if (!ga) throw new Error(`권한 목록에 「시험 가」 없음 (상태 ${all.status} · ${list.length}명)`);
        const permissions = (ga.permissions || []).map(p => ({ ...p, canView: true, canCreate: true, canUpdate: true, canDelete: true, canExport: true }));
        const s = await call('POST', '/api/permissions', token, { userId: ga.userId, permissions });
        console.log(`「가」 메뉴 권한 ${permissions.length}줄 저장 · 상태 ${s.status}`);
        if (s.status !== 200 || !permissions.length) code = 1;
        const envFile = process.env.GITHUB_ENV;
        const m = envFile && fs.existsSync(envFile) ? fs.readFileSync(envFile, 'utf8').match(/^UI_SECRET_TOKEN_ACCESS_DA_\d+_[0-9A-F]+=(.+)$/m) : null;
        if (m) console.log(`「다」 세션 놓기 · 상태 ${(await call('POST', '/api/auth/logout', m[1].trim(), {})).status}`);
        else { console.log('「다」 세션 놓기 · 값 없음'); code = 1; }
    } catch (e) {
        console.log(`계정 뒷손질 예외: ${String(e.message || e).slice(0, 160)}`);
        code = 1;
    } finally {
        console.log(`부모 세션 놓기 · 상태 ${(await call('POST', '/api/auth/logout', token, {})).status}`);
    }
    process.exitCode = code;
})();
