// R1 플레이라이트 도구 시험용 가짜 ERP — node http 만(꾸러미 0 · 실물 서버 · 실물 DB 접속 0)
//
// 근거: docs/운영기록/20261216작3_R1_T-11스크립트_끝읽기_작업지시서.md §6 V1 · V7-L
// 🔴 갈래 L 몫 = `/login` 쪽(V7-L)만 — `/terms` · `/api/ping` · 머리 셈 등은 갈래 ㉯ 가 이 파일에 덧(#1 추가만)
// 🔴 화면 꼴은 실물 `src/HitPan.Web/Pages/Login.razor` 의 글자 · 칸 이름만 흉내 낸다(:55 「아이디」 · :67 비밀번호 칸 ·
//     :85 ~ :96 「다른 PC에서 사용 중입니다.」 알림) — 실물 동작을 대신 증명하지 않는다.
//
// loginMode
//   'ok'    — 로그인 API 200 → `/` 로 감(「로그아웃」 단추)
//   '409'   — 로그인 API 409(실물 AuthController 다른 PC 거절 꼴) → `/login` 에 머물고 알림 「다른 PC에서 사용 중입니다.」
//   'noapi' — 「로그인」 을 눌러도 API 를 부르지 않고 `/login` 에 머묾(「응답 없음」 길)
//   'device' — 로그인 API 200 뒤 `/login` 위에 「기기 등록 안내」 대화창(.mud-dialog)이 떠 클릭을 기다림(Login.razor :597 ~ :621 꼴 · PM 덧)
'use strict';

const http = require('http');

// 409 응답 본문에만 있고 화면에는 안 그리는 글자 — 기록에 본문이 새지 않는지 보는 표지
const BODY_MARK = 'FAKE-BODY-ONLY-9f3c';

function loginPage() {
    return `<!DOCTYPE html><html lang="ko"><head><meta charset="utf-8"><title>가짜 ERP 로그인</title></head>
<body>
<h5 class="mud-typography mud-typography-h5">히트판 로그인(가짜)</h5>
<div id="notice"></div>
<div><label for="uid">아이디</label><input id="uid" type="text" autocomplete="off"></div>
<div><label for="pw">비밀번호</label><input id="pw" type="password" autocomplete="off"></div>
<button id="go" type="button">로그인</button>
<p>퇴근하실 때는 창만 닫지 말고 꼭 [로그아웃]을 눌러 주세요.</p>
<script>
document.getElementById('go').addEventListener('click', async function () {
  var uid = document.getElementById('uid').value;
  var pw = document.getElementById('pw').value;
  var mode = await (await fetch('/__mode')).text();
  if (mode === 'noapi') return;
  var r = await fetch('/api/auth/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email: uid, password: pw }) });
  if (r.status === 200 && mode === 'device') {
    // 실물 Login.razor :597 ~ :621 꼴 — 로그인은 통과했으나 「기기 등록 안내」 창이 /login 위에서 클릭을 기다림
    var d = document.createElement('div');
    d.className = 'mud-dialog';
    d.innerHTML = '<div class="mud-dialog-title">기기 등록 안내</div><div class="mud-dialog-content"></div><button type="button">닫기</button><button type="button">확인</button>';
    d.querySelector('.mud-dialog-content').textContent = '이 기기가 새 기기로 등록되었습니다. 접속 https://demo.example.com/login · 192.0.2.10 · someone@example.com · ' + uid;
    document.body.appendChild(d);
    return;
  }
  if (r.status === 200) { localStorage.setItem('fake_token', 'x'); location.href = '/'; return; }
  var j = {}; try { j = await r.json(); } catch (e) { j = {}; }
  var n = document.getElementById('notice');
  if (j.code === 'other_pc_in_use') {
    n.innerHTML = '<div class="mud-alert mud-alert-text-warning"><div class="mb-2">다른 PC에서 사용 중입니다.</div></div>';
  } else {
    n.innerHTML = '<div class="mud-alert mud-alert-text-error">로그인에 실패했습니다.</div>';
  }
  // 마스크 시험용 — 입력 값 · 주소 · IP · 메일 꼴을 알림에 되비춘다(실물 화면에는 없는 줄)
  var s = document.createElement('div');
  s.className = 'mud-snackbar';
  s.textContent = '입력 ' + uid + ' / ' + pw + ' · 접속 https://demo.example.com/login · 192.0.2.10 · someone@example.com';
  document.body.appendChild(s);
});
</script>
</body></html>`;
}

function homePage() {
    return `<!DOCTYPE html><html lang="ko"><head><meta charset="utf-8"><title>가짜 ERP</title></head>
<body>
<h5 class="mud-typography mud-typography-h5">첫 화면(가짜)</h5>
<button id="out" type="button">로그아웃</button>
<script>
document.getElementById('out').addEventListener('click', async function () {
  await fetch('/api/auth/logout', { method: 'POST' });
  localStorage.clear();
  location.href = '/login';
});
</script>
</body></html>`;
}

function createFakeErp(opts) {
    const o = Object.assign({ loginMode: 'ok' }, opts || {});
    const stats = { loginCalls: 0, logoutCalls: 0 };
    const server = http.createServer((req, res) => {
        const u = new URL(req.url, 'http://x');
        const send = (code, type, body) => { res.writeHead(code, { 'Content-Type': type }); res.end(body); };
        let chunks = '';
        req.on('data', d => { chunks += d; });
        req.on('end', () => {
            if (req.method === 'GET' && u.pathname === '/login') return send(200, 'text/html; charset=utf-8', loginPage());
            if (req.method === 'GET' && u.pathname === '/__mode') return send(200, 'text/plain; charset=utf-8', o.loginMode);
            if (req.method === 'GET' && u.pathname === '/') return send(200, 'text/html; charset=utf-8', homePage());
            if (req.method === 'POST' && u.pathname === '/api/auth/login') {
                stats.loginCalls++;
                if (o.loginMode === '409') {
                    return send(409, 'application/json; charset=utf-8', JSON.stringify({ message: BODY_MARK, code: 'other_pc_in_use', otherPcLastActiveAt: new Date().toISOString() }));
                }
                return send(200, 'application/json; charset=utf-8', JSON.stringify({ success: true }));
            }
            if (req.method === 'POST' && u.pathname === '/api/auth/logout') { stats.logoutCalls++; return send(200, 'application/json; charset=utf-8', '{}'); }
            if (u.pathname === '/favicon.ico') return send(204, 'text/plain', '');
            return send(404, 'text/plain; charset=utf-8', 'not found');
        });
    });
    return {
        stats,
        server,
        listen: () => new Promise(resolve => server.listen(0, '127.0.0.1', () => resolve(server.address().port))),
        close: () => new Promise(resolve => server.close(() => resolve()))
    };
}

module.exports = { createFakeErp, BODY_MARK };

if (require.main === module) {
    // 손으로 볼 때: node test/fake-erp.js [ok|409|noapi]
    const f = createFakeErp({ loginMode: process.argv[2] || 'ok' });
    f.listen().then(port => console.log(`가짜 ERP http://127.0.0.1:${port} · loginMode=${process.argv[2] || 'ok'}`));
}
