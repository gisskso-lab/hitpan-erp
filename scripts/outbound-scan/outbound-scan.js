// 외부 발행 전 금지어 스캐너 — 점검표 10행 ⑨ 집행 도구
// 지시서: docs/운영기록/20261130작_발행전금지어스캐너_작업지시서.md
//
// 사용: node scripts/outbound-scan/outbound-scan.js <검사할 문서> [문서2 ...]
//
// 끝 코드로만 판정한다 (한글 낱말 grep 금지 — 11/30 고침 14 거짓 초록)
//   0 = 차단 0건 · 확인요구 0건            ⇒ 발행 가 (표지 `OK`)
//   1 = 차단 1건 이상 또는 대상이 비었다/없다 ⇒ 발행 금지 (표지 `RED`)
//   2 = 차단 0건 · 확인요구 1건 이상        ⇒ PM 이 줄마다 보고 판단한 뒤에만 발행 (표지 `YEL`)
//
// 잡힌 값은 찍지 않는다 — 규칙 ID · 파일 · 줄번호 · 가린 꼴(앞 2자 + 길이)만 (leak-scan.js 와 같은 원칙).
// 이 소스가 금지 글자를 품지 않게 쪼개서 만든다 (레포 비밀값 검사에 안 걸리게 · 자기 자신은 검사 대상 아님).
'use strict';

const fs = require('fs');

// ── 쪼개 만든 글귀 (이 파일에 통째로 안 박히게 · 정규식 특수문자 없음 ⇒ 그대로 패턴으로 쓴다) ──
const PW_SHAPES = ['Admin' + '1234!', 'Hitpan' + '2025!', 'test' + '1234'];
const TOOL_NAMES = ['cla' + 'ude', 'anthro' + 'pic', 'cur' + 'sor', 'copi' + 'lot', 'chat' + 'gpt', 'co' + 'dex'];

// ── 차단 규칙 ──
const RED_RULES = [
  {
    id: 'R1',
    why: '도구·공급자 이름 (헌법 #23)',
    pats: TOOL_NAMES.map((n) => new RegExp(n, 'i')).concat([/(^|[^A-Za-z])AI([^A-Za-z]|$)/]),
  },
  {
    id: 'R2',
    why: '자격증명 모양',
    pats: PW_SHAPES.map((p) => new RegExp(p.replace('!', '[!]'), 'i')).concat([
      /(비밀번호|비번|password|passwd|pwd)\s*[:=]\s*\S+/i,
      /eyJ[A-Za-z0-9_-]{10,}/,
      /Bearer\s+[A-Za-z0-9._-]{10,}/i,
      /-----BEGIN [A-Z ]*PRIVATE KEY-----/,
    ]),
    // 32자리 16진은 SHA·지문 문맥이면 넘긴다 (고정 SHA 링크는 요구사항이다)
    extra: (line) => {
      const m = line.match(/\b[0-9a-f]{32}\b/);
      if (!m) return null;
      if (/SHA|commit|지문|hash/i.test(line)) return null;
      return m[0];
    },
  },
  {
    id: 'R3',
    why: '운영 주소·고객 식별자',
    pats: [
      /\b[a-z0-9][a-z0-9-]*\.hitpan\.kr\b/i,
      /[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}/,
      /\b\d{3}-\d{2}-\d{5}\b/,
      /\b01[016-9]-?\d{3,4}-?\d{4}\b/,
      /\b\d{6}-[1-4]\d{6}\b/,
    ],
    // 공개 IP 만 — 사설·되돌이·예약 대역은 넘긴다
    extra: (line) => {
      const m = line.match(/\b(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})\b/);
      if (!m) return null;
      const a = Number(m[1]);
      const b = Number(m[2]);
      if (a === 0 || a === 10 || a === 127 || a >= 224) return null;
      if (a === 192 && b === 168) return null;
      if (a === 172 && b >= 16 && b <= 31) return null;
      if (a === 169 && b === 254) return null;
      return m[0];
    },
  },
  {
    id: 'R4',
    why: '비공개 경로·실명',
    pats: [
      /[A-Za-z]:[\\/]Users[\\/][^\\/\s]+/,
      /\/c\/Users\//,
      /AppData[\\/]Local[\\/]Temp/i,
      /scratchpad/i,
      /소순근/,
    ],
  },
];

// ── 확인 요구 규칙 ──
const YELLOW_RULES = [
  {
    id: 'R6',
    why: '우회 지도 낱말',
    pats: [/허용 ?목록/, /통과 ?목록/, /차단 ?목록/, /우회/, /bypass/i, /allow ?list/i],
  },
  {
    id: 'R7',
    why: '「0건」 주장에 센 패턴이 함께 없다',
    extra: (line) => {
      if (!/0건/.test(line)) return null;
      if (/패턴|센 |센다|측정|근거/.test(line)) return null;
      return '0건';
    },
  },
  {
    id: 'R8',
    why: 'ARGOS 절 — 대표 결재 A-4 · E-4 로 이번 회차는 뺀다',
    pats: [/ARGOS/],
  },
];

function mask(s) {
  const t = String(s);
  return t.slice(0, 2) + '…(' + t.length + '자)';
}

function hitsFor(rules, line) {
  const out = [];
  for (const r of rules) {
    let found = null;
    for (const p of r.pats || []) {
      const m = line.match(p);
      if (m) {
        found = (m[0] || '').trim() || m[0];
        break;
      }
    }
    if (!found && r.extra) found = r.extra(line);
    if (found) out.push({ id: r.id, why: r.why, masked: mask(found) });
  }
  return out;
}

function main(argv) {
  const files = argv.slice(2);
  let red = 0;
  let yellow = 0;

  if (files.length === 0) {
    console.log('RED R0 (대상 0개) — 검사할 문서를 넘겨라 · 빈 검사는 통과가 아니다');
    console.log('SUMMARY red=1 yellow=0 files=0');
    return 1;
  }

  for (const f of files) {
    let text;
    try {
      text = fs.readFileSync(f, 'utf8');
    } catch (e) {
      console.log('RED R0 ' + f + ':0 (읽을 수 없다: ' + e.code + ') — 못 본 것은 통과가 아니다');
      red++;
      continue;
    }
    if (text.trim().length === 0) {
      console.log('RED R0 ' + f + ':0 (빈 파일) — 빈 검사는 거짓 통과다');
      red++;
      continue;
    }

    const lines = text.split(/\r?\n/);
    lines.forEach((line, i) => {
      for (const h of hitsFor(RED_RULES, line)) {
        console.log('RED ' + h.id + ' ' + f + ':' + (i + 1) + ' ' + h.masked + ' — ' + h.why);
        red++;
      }
      for (const h of hitsFor(YELLOW_RULES, line)) {
        console.log('YEL ' + h.id + ' ' + f + ':' + (i + 1) + ' ' + h.masked + ' — ' + h.why);
        yellow++;
      }
    });

    // 문서 단위 — 추적성 칸 (R5)
    const hasSha = /\b[0-9a-f]{7,40}\b/.test(text);
    const hasPr = /#\d{3,}/.test(text);
    if (!hasSha || !hasPr) {
      const missing = [!hasSha ? '고정 SHA 표기' : null, !hasPr ? 'PR 번호' : null].filter(Boolean).join(' · ');
      console.log('RED R5 ' + f + ':0 (추적성 칸 누락: ' + missing + ') — 발행 금지');
      red++;
    }
  }

  console.log('SUMMARY red=' + red + ' yellow=' + yellow + ' files=' + files.length);
  if (red > 0) return 1;
  if (yellow > 0) {
    console.log('YELLOW_ONLY — PM 이 줄마다 보고 판단한 뒤에만 발행');
    return 2;
  }
  console.log('OK');
  return 0;
}

process.exit(main(process.argv));
