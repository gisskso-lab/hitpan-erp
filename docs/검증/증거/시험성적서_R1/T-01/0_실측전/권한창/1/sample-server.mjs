// sample-server.mjs — R1 T-01 실측 전 조건 ㉻ 표본 서버 (꼴 고정 = 검증팀 · 실행 = 실측팀)
//   근거: docs/검증/병렬이슈/20261207_R1_T-01_재검토14_P2_CTO고름.md §3 ㉻ 열 · §3-1 (가지 docs/20261205-03-작3-일괄고침 @060c69da)
//   의존성 0 (node: 내장 모듈만) · 127.0.0.1:18419 에만 listen · 실물 API(5257) 접속 0
//   기록 = 시각 · 메서드 · 경로 · 상태 · 사전 요청 머리 「이름」 있음/없음 뿐 (머리 값 · 본문 기록 0)
//   응답 머리 = 실물 API 꼴 (근거 줄 = README.md 「응답 머리 근거」 표 · main 7a937e87)
//   스스로 끝남 = 띄운 뒤 LIFE_MS (고아 0) · 끝 줄 = {"event":"exit"}
import http from 'node:http';
import { appendFileSync } from 'node:fs';

const HOST = '127.0.0.1';
const PORT = 18419;
const LIFE_MS = 240000;
const LOG = './server-log.jsonl';
const PROOF_PATH = '/api/devices/mainpc-proof';
const BODY_LIMIT = 65536;

// 사전 요청 머리 이름 (있음/없음만 기록 · 값 0)
const PRE = [
  'origin',
  'access-control-request-method',
  'access-control-request-headers',
  'access-control-request-private-network',
  'access-control-request-local-network'
];

// 실물 API 보안 머리 (Program.cs:689-691 · 모든 응답 · 개발/운영 공통)
const SEC = {
  'X-Content-Type-Options': 'nosniff',
  'X-Frame-Options': 'DENY',
  'Referrer-Policy': 'strict-origin-when-cross-origin'
};

const iso = () => new Date().toISOString();
const out = (o) => { const s = JSON.stringify(o); console.log(s); appendFileSync(LOG, s + '\n', 'utf8'); };

const record = (req, status) => {
  const pre = {};
  for (const n of PRE) pre[n] = Object.prototype.hasOwnProperty.call(req.headers, n);
  out({ t: iso(), method: req.method, path: String(req.url || '').split('?')[0], status, pre });
};

// 실물 CORS 정책 꼴 (Program.cs:473-477 SetIsOriginAllowed(_ => true) · AllowAnyHeader · AllowAnyMethod · AllowCredentials)
//   = Origin 이 있으면 그대로 되돌림 + Allow-Credentials true + Vary Origin · Allow-Private-Network 머리 0 (실물 grep 0)
const cors = (req, res) => {
  const o = req.headers.origin;
  if (o === undefined) return;
  res.setHeader('Access-Control-Allow-Origin', o);
  res.setHeader('Access-Control-Allow-Credentials', 'true');
  res.setHeader('Vary', 'Origin');
};

const server = http.createServer((req, res) => {
  for (const k of Object.keys(SEC)) res.setHeader(k, SEC[k]);
  const path = String(req.url || '').split('?')[0];

  // 사전 요청 = OPTIONS + Origin + Access-Control-Request-Method (경로 무관 · 실물 UseCors 가 라우팅 앞 :783)
  const acrm = req.headers['access-control-request-method'];
  if (req.method === 'OPTIONS' && req.headers.origin !== undefined && acrm !== undefined) {
    cors(req, res);
    try {
      res.setHeader('Access-Control-Allow-Methods', acrm);
      const acrh = req.headers['access-control-request-headers'];
      if (acrh !== undefined) res.setHeader('Access-Control-Allow-Headers', acrh);
    } catch (e) {
      res.statusCode = 400; res.setHeader('Content-Length', '0'); res.end(); record(req, 400); return;
    }
    res.statusCode = 204; res.setHeader('Content-Length', '0'); res.end(); record(req, 204); return;
  }

  cors(req, res);

  if (req.method === 'POST' && path === PROOF_PATH) {
    // 본문은 읽어 버림 (기록 0) · 실물이 엉터리 표에 주는 답 = {"confirmed":false} (DeviceController.cs:576-577)
    let n = 0, over = false;
    req.on('data', (c) => { n += c.length; if (n > BODY_LIMIT) over = true; });
    req.on('end', () => {
      if (over) { res.statusCode = 413; res.setHeader('Content-Length', '0'); res.end(); record(req, 413); return; }
      const body = '{"confirmed":false}';
      res.statusCode = 200;
      res.setHeader('Content-Type', 'application/json; charset=utf-8');
      res.setHeader('Content-Length', String(Buffer.byteLength(body)));
      res.end(body);
      record(req, 200);
    });
    req.on('error', () => { record(req, 0); });
    return;
  }

  res.statusCode = 404; res.setHeader('Content-Length', '0'); res.end(); record(req, 404);
});

server.on('error', (e) => { out({ t: iso(), event: 'error', name: e && e.code ? e.code : (e && e.name) }); process.exit(2); });

const stopAll = (why) => {
  out({ t: iso(), event: 'exit', why });
  server.close();
  if (typeof server.closeAllConnections === 'function') server.closeAllConnections();
  setTimeout(() => process.exit(0), 500).unref();
};

server.listen(PORT, HOST, () => {
  out({ t: iso(), event: 'listen', host: HOST, port: PORT, lifeMs: LIFE_MS, node: process.version });
  setTimeout(() => stopAll('life'), LIFE_MS);
});

process.on('SIGINT', () => stopAll('sigint'));
process.on('SIGTERM', () => stopAll('sigterm'));
