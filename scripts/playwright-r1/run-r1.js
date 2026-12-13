// R1 실측 실행 입구 — T-02 · T-03 (같은 스크립트를 실측 PC 와 아르고스가 돌린다 · 작업지시서 20261213작2 §2-2)
// 🔴 판정 0 · 기대값 0 · 계정은 환경 변수로만 · 끝에 로그아웃 + 브라우저 종료
'use strict';

const fs = require('fs');
const path = require('path');
const C = require('./lib/common');

(async () => {
    const a = C.parseArgs(process.argv);
    const me = path.basename(__filename);
    if (!a.base || !a.out || !a.round || !a.config) C.usageAndExit(me, '--base · --out · --round · --config 는 꼭 줘야 한다');
    if (!/^https?:\/\/[^\s/]+(:\d+)?$/.test(String(a.base).replace(/\/+$/, ''))) C.usageAndExit(me, '--base 는 https://{주소} 꼴(끝 / 없이)');
    if (!process.env.HITPAN_R1_USER || !process.env.HITPAN_R1_PASS) C.usageAndExit(me, '환경 변수 HITPAN_R1_USER · HITPAN_R1_PASS 가 비어 있다');
    const suite = String(a.suite || 'all').toUpperCase();

    const out = path.resolve(String(a.out));
    fs.mkdirSync(out, { recursive: true });
    const scriptFiles = ['run-r1.js', 't02.js', 't03.js', 'lib/common.js', 'lib/erp.js'].map(f => path.join(__dirname, f));
    const R = new C.Runner({
        base: String(a.base).replace(/\/+$/, ''),
        out,
        round: String(a.round),
        config: C.loadConfig(String(a.config)),
        only: a.only ? String(a.only) : null,
        headed: !!a.headed,
        scriptFiles,
        meta: {
            targetSha: a['target-sha'] ? String(a['target-sha']) : '',
            packageSha256: a['package-sha256'] ? String(a['package-sha256']) : '',
            appVersion: a['app-version'] ? String(a['app-version']) : '',
            envLabel: a['env-label'] ? String(a['env-label']) : ''
        }
    });

    console.log(`R1 실측 시작 ${C.nowIso()} · 묶음 ${suite} · 회차 ${R.opts.round} · 출력 ${out}`);
    let code = 0;
    try {
        await R.launch();
        await R.openSession('A', '');
        if (suite === 'ALL' || suite === 'T-02') await require('./t02').run(R);
        if (suite === 'ALL' || suite === 'T-03') await require('./t03').run(R);
    } catch (e) {
        code = 1;
        console.error(`실행 중단: ${String(e && e.message || e).slice(0, 300)}`);
    } finally {
        await R.close();          // 로그아웃 + 브라우저 종료
        try { R.writeHashes(); } catch (e) { console.error(`sha256 목록 쓰기 실패: ${e}`); }
        console.log('\n걸음별 요약(판정 아님 — 관찰값 수 · 실행 예외 유무만):');
        for (const s of R.summary) console.log(`  ${s.id} · 관찰 ${s.관찰수} · 실행 예외 ${s.예외 ? '있음' : '없음'} · ${s.dir}`);
    }
    process.exit(code);
})();
