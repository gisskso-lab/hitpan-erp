// 외부 발행 전 금지어 스캐너 — 단독 시험 (DB·네트워크 안 씀 · 가짜 문서만)
//
// 사용: node scripts/outbound-scan/outbound-scan.selftest.js [작업 폴더]
//       (폴더를 안 주면 OS 임시 폴더 아래에 만든다 · 끝나면 지운다)
//
// 왜 있나: 스캐너 자신이 조용히 무작동이 되면 점검표 ⑨ 는 다시 거짓 초록이 된다.
//   그래서 규칙마다 사례를 심어 **잡히는지**를 보고, 대조군(C1)이 **초록인지**도 함께 본다
//   (「항상 빨강」·「항상 초록」 둘 다 고장이다).
//
// 판정은 끝 코드 + ASCII 표지로만 한다 (한글 낱말 grep 금지 — 11/30 고침 14 거짓 초록).
//   이 시험의 끝 코드: 0 = 전건 기대대로 · 1 = 하나라도 어긋남
'use strict';

const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');

const SCANNER = path.join(__dirname, 'outbound-scan.js');

// 꼬리표가 있어야 R5(추적성 칸)에 안 걸린다 — 사례마다 이 꼬리를 붙인다
const TAIL = '\n\n의뢰 PR #1080 · 고정 SHA 9a4891ea · 범위 3축 · 차수 1회째\n';

// 금지 글귀는 쪼개서 만든다 (이 시험 파일이 레포 비밀값 검사에 안 걸리게)
const CASES = [
  { id: 'C1', expect: 0, tag: null, body: '# 외부 독립검증 의뢰\n\n정적 검토만 청한다. 재현 요구 없음.' },
  { id: 'C2', expect: 1, tag: 'RED R1', body: '# 의뢰\n\n이 글은 ' + 'Cla' + 'ude' + ' 로 썼다.' },
  { id: 'C3', expect: 1, tag: 'RED R2', body: '# 의뢰\n\n시험 계정 비번 = ' + 'Admin' + '1234!' },
  { id: 'C4', expect: 1, tag: 'RED R3', body: '# 의뢰\n\n운영 주소 = demo.hitpan.kr 에서 재현했다.' },
  { id: 'C5', expect: 1, tag: 'RED R4', body: '# 의뢰\n\n산출물은 C:' + path.sep + 'Users' + path.sep + 'someone' + path.sep + 'out.txt 에 있다.' },
  { id: 'C6', expect: 1, tag: 'RED R5', body: '# 의뢰\n\n꼬리표가 없는 의뢰서다. 범위만 적었다.', noTail: true },
  { id: 'C7', expect: 2, tag: 'YEL R6', body: '# 의뢰\n\n게이트의 허용 목록을 그대로 붙인다.' },
  { id: 'C8', expect: 2, tag: 'YEL R7', body: '# 의뢰\n\n그 꼴은 0건 이었다.' },
  { id: 'C9', expect: 2, tag: 'YEL R8', body: '# 의뢰\n\nARGOS 전략자산 기록 절을 함께 청한다.' },
  { id: 'C10', expect: 1, tag: 'RED R0', body: '', empty: true },
];

function runScanner(target) {
  const r = spawnSync(process.execPath, [SCANNER, target], { encoding: 'utf8' });
  return { code: r.status, out: (r.stdout || '') + (r.stderr || '') };
}

function main() {
  const base = process.argv[2]
    ? path.resolve(process.argv[2])
    : fs.mkdtempSync(path.join(os.tmpdir(), 'outbound-selftest-'));
  fs.mkdirSync(base, { recursive: true });

  let pass = 0;
  let fail = 0;

  for (const c of CASES) {
    const f = path.join(base, c.id + '.md');
    fs.writeFileSync(f, c.empty ? '' : c.body + (c.noTail ? '\n' : TAIL), 'utf8');
    const r = runScanner(f);
    const codeOk = r.code === c.expect;
    const tagOk = c.tag ? r.out.indexOf(c.tag) >= 0 : r.out.indexOf('OK') >= 0;
    if (codeOk && tagOk) {
      console.log('CASE ' + c.id + ' expect=' + c.expect + ' got=' + r.code + ' PASS');
      pass++;
    } else {
      console.log(
        'CASE ' + c.id + ' expect=' + c.expect + ' got=' + r.code +
        ' tag=' + (c.tag || 'OK') + ' tagFound=' + tagOk + ' MISMATCH'
      );
      console.log(r.out.split('\n').slice(0, 6).map((l) => '    | ' + l).join('\n'));
      fail++;
    }
  }

  // C11 — 없는 파일
  {
    const missing = path.join(base, 'nope-does-not-exist.md');
    const r = runScanner(missing);
    if (r.code === 1 && r.out.indexOf('RED R0') >= 0) {
      console.log('CASE C11 expect=1 got=' + r.code + ' PASS');
      pass++;
    } else {
      console.log('CASE C11 expect=1 got=' + r.code + ' MISMATCH');
      fail++;
    }
  }

  if (!process.argv[2]) {
    try { fs.rmSync(base, { recursive: true, force: true }); } catch (e) { /* 지우기 실패는 판정에 안 쓴다 */ }
  }

  console.log('SELFTEST pass=' + pass + ' fail=' + fail + ' total=' + (pass + fail));
  if (fail > 0) {
    console.log('SELFTEST_BROKEN');
    return 1;
  }
  console.log('SELFTEST_OK');
  return 0;
}

process.exit(main());
