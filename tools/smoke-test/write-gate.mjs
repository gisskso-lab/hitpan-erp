// 🔴 2026-11-29 §19 고침 6 ⑥ (PR #1058 · [3-V] 고침 5 재확인 V-3) — 스모크 **쓰기 관문**.
//
// 왜 생겼나 — 고침 5 ① 이 스모크 다섯 묶음(e2e-run · evf-load · evf-no-load · pipeline · test)에 멱등키를 실었다.
//   그 전에는 키가 없어 생성이 400 으로 **끊겼다**. 키를 실은 뒤로는 매번 새 키라 생성이 통과하고 /confirm 까지
//   가서 stock_ledger · 월요약에 줄이 **쌓인다**. 그 원장은 INSERT ONLY(헌법 #3)라 **지울 수 없다**.
//   이 PC 의 기본값은 실물 3306 이고 CI 는 이 묶음을 돌리지 않는다 ⇒ 사람이 손으로 돌릴 때만 터진다.
//
// 기준 — **관문이 없는 꼴로는 한 줄도 쓰지 않는다.**
//   ⓐ 명시 동의: HITPAN_SMOKE_ALLOW_WRITE=1 이 없으면 쓰지 않고 멈춘다(사람 말로 까닭을 찍는다).
//      「시험 테넌트인지 스스로 알아본다」 가 아니라 **사람의 명시 동의**를 고른 까닭 — 대상이 시험인지를
//      스크립트가 판정하려면 그 판정을 위해 먼저 서버에 물어야 하고(그 응답을 믿는 꼴), 사원 수 같은 어림으로
//      재면 「운영인데 비어 있는 새 고객사」 를 시험으로 볼 수 있다. 사람이 1을 넣는 동작이 가장 가르기 쉽고,
//      무엇보다 **기본값이 「쓰지 않음」** 이 된다(실수의 방향이 안전한 쪽).
//   ⓑ 운영 꼴 주소는 동의가 있어도 거절한다(헌법 #39 운영 직접 수술 금지). 동의 하나가 운영을 열어 주면
//      관문이 아니다.
//   ⓒ 멈출 때는 exitCode 1 — 사람이 「돌았는데 아무 일도 없었다」 를 성공으로 읽지 않게.

// 운영에서 쓰는 주소 조각 — 여기 걸리면 동의와 무관하게 멈춘다.
const BANNED_HOSTS = ['demo.hitpan.kr'];

/**
 * 쓰기(POST · 확정) 전에 부른다. 동의가 없거나 운영 꼴이면 **쓰지 않고 멈춘다**.
 * @param {string} target 이 스모크가 두드리는 주소(예: http://localhost:5257)
 * @param {string} name   스모크 이름(사람이 읽을 안내에 쓴다)
 */
export function requireWriteConsent(target, name) {
  const where = String(target ?? '');
  const banned = BANNED_HOSTS.find((h) => where.includes(h));

  if (banned) {
    console.error(`\n🔴 ${name} — 멈췄습니다. 쓰지 않았습니다.`);
    console.error(`   이 스모크는 전표를 만들고 확정까지 합니다. 그 기록은 재고 원장에 쌓이고 지울 수 없습니다.`);
    console.error(`   대상 주소에 운영에서 쓰는 이름이 들어 있습니다: ${banned}`);
    console.error(`   운영에는 어떤 경우에도 쓰지 않습니다. 시험용 주소로 바꿔서 다시 실행해 주세요.\n`);
    process.exit(1);
  }

  if (process.env.HITPAN_SMOKE_ALLOW_WRITE !== '1') {
    console.error(`\n🔴 ${name} — 멈췄습니다. 쓰지 않았습니다.`);
    console.error(`   이 스모크는 거래처·상품·전표를 **실제로 만들고 확정**합니다. 확정된 전표의 재고 기록은`);
    console.error(`   지울 수 없으므로, 실제로 쓰는 데이터베이스에 돌리면 되돌릴 방법이 없습니다.`);
    console.error(`   대상: ${where || '(주소 미확인)'}`);
    console.error(`   지워도 되는 시험용 데이터베이스가 맞다면, 아래처럼 한 번 더 뜻을 밝히고 실행해 주세요.`);
    console.error(`     HITPAN_SMOKE_ALLOW_WRITE=1 node tools/smoke-test/<파일>.mjs\n`);
    process.exit(1);
  }

  console.log(`🟡 ${name} — 쓰기 동의 확인됨(HITPAN_SMOKE_ALLOW_WRITE=1) · 대상 ${where}`);
  console.log(`   이 실행은 전표를 만들고 확정합니다. 확정된 재고 기록은 지울 수 없습니다.`);
}
