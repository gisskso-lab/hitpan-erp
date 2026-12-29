// K 본문 — W-S-03 서버 문 닫기 · 첫 로그인 · 휴대폰 화면 회귀 (W-S-03 고침 1 · [4] P2-1 · 개발명세서 docs/개발/erp/20261128_W-S-03_서버문닫기_온보딩모바일_개발명세서.md 「고침 1」)
//
// 🔴 이 파일의 규칙(k35-popup.js · 쿨타임 몸과 같은 꼴)
//   ① 기록은 kit35.recK 하나로만 — 키 = judge.js EXPECT_S3_ROWS(기대 키 7 · 전부 시험 줄). 밖 = 던짐.
//   ② 판정은 주소(문서 이동 기록) · 로그인 응답 칸(참거짓만) · 화면 글자 · 서버 응답 코드 · 시험 DB 행 수로만.
//      단언 전 실패(새 직원 만들기 · 로그인 · 첫 로그인 상태 재현 · 시간초과) = 그 키에 DEVICE 거짓.
//   ③ 그림을 찍지 않는다(N4 줄 없음) — 증거 = 결과표 결과 칸.
//   ④ 닫힌 두 서버 문(POST api/devices/mobile-token · mobile-register)의 상태 숫자 · 본문 꼴은 **기록만** 한다(단정 0 · §321 · W-S-01 405 선례).
//      판정 = 처리기 도달 0 — 시험 DB 의 등록 토큰 표 · 기기 표 행 변화 0 · 심어 둔 토큰이 안 쓰임 · 처리기 안내 글 0.
//   ⑤ 첫 로그인 상태는 시험 DB(CI 컨테이너 · 실물 아님)에서 새 직원의 마지막 로그인 칸을 비워 다시 만든다 — 약관은 미리 동의해 둔다
//      (약관 미동의 첫 로그인 → /terms 는 기존 장면 H-D2 약관 화면 길이 잰다 · 이 몸은 중복으로 만들지 않는다).
//   ⑥ 연 세션은 장면 끝 finally 에서 반드시 로그아웃(§255 · 계정 잠김 사고 선례) · 브라우저를 닫는다.
//   ⑦ 이 PC 에서 돌리지 않는다(이 PC DB = 실물) — CI 의 S8 에서만. 이름 = 다른 K 몸 뒤에 돈다(알파벳 순).
//   ⑧ 고침 3 — 알려진 결함 대장(judge.js KNOWN_DEFECT_ROWS · 첫 화면 2 장면) 꼴일 때만 결과 칸 머리에 표지 · 끝 코드는 판정기 면제 함수를 쓴다(endCode).
//   ⑨ 🔴 20261128작 로그인 경합 · 첫 화면 403 띠 갈래 T(설계 docs/설계/erp/로그인경합_첫화면403띠_설계_20261128.md §10 · §7-1-7 ·
//      작업지시서 docs/운영기록/20261128작_로그인경합_첫화면403띠_작업지시서.md §2 갈래 T · §8-2 ~ §8-5 · 개발명세서 …_갈래T_개발명세서.md)
//      — 대장 2 키 닫음(판정기 목록 0 · 두 장면은 면제 없이 판정). 시험 8 더함(기대 키 7 → 15). 판정은 순수 함수 JUDGE(자체시험 K-C28a)로만.
//      문서 이동 = 주 프레임 문서 요청(경로=끝) · 흰 띠 = 착지 +3초 · +10초 두 번 · 앱 표준오류 꼴 = 「[」 로 시작하는 console.error.
//      관찰 장면 꼴(측정 M 754b03ff 의 O1 · T1 · D1)은 판정 장면으로 다시 씀(로그 줄 진단은 옮기지 않음).
//   ⑩ 🔴 20261128작 갈래 B2 · 시험 고침(설계 §7-2-3 · §7-2-4 · 작업지시서 §8-8 D17 · D18) — 「보이는 403 알림 0」 을 세 겹으로 잰다:
//      ⓐ 403 응답 수 f403n(목록 20 상한과 별개) · ⓑ 처리기 평소 403 갈래 경고 줄(「403 Forbidden on」 · console.warn) h403 ·
//      ⓒ 뜬 적 있는 알림 글 전부(초기 스크립트 MutationObserver · 찍기 사이에 사라진 것까지) 중 처리기 글 forbidSeen.
//      직원 4장면(first-home · first-update · device-dialog-20s · sales-home) 판정에 셋 다 0 · 같은 런 양성 대조 = 새 키 owner-json(대표 창 ·
//      결재 대기 주소만 403 가로챔 → h403 ≥ 1 · forbidSeen ≥ 1). 기대 키 15 → 16(판정기 33 → 34). 기록만(판정 아님) = 빈 시간 · Login 진행 그림.
//   ⑪ 🔴 HQA 보류 고침 · 물러남(작업지시서 §8-13 · 설계 docs/설계/erp/로그인경합_고침2_정적칸남음_설계_20261129.md §7-2 · PM 결재 E4 + 덧)
//      — 시험 3 더함(기대 키 16 → 19 · 판정기 41 → 44): K35-S3-10 stop-after-login(길 A2 · CDP Page.stopLoading) · back-restore(길 B · 복원 캐시 켠
//      브라우저 + 뒤로 가기) · K35-S3-5 terms-slow-prog(기존 terms-slow-doc 의 「늦춤 중 +5초 진행 그림」 기록을 판정으로 올림 — 변이 Y2 가 CI 에서도 빨강).
//      두 새 장면의 꼴 = 측정 가지 meas/20261129-1032-정적칸남음 의 m1032-measure.js(holdDocs · sceneStop · sceneBack)를 정규 K 장면으로.
//      끝 = 고치기 전 꼴(빈 로그인 입력 화면 · 막대 0 · 아이디 칸 있음 · 아이디 · 비밀번호 넣으면 「로그인」 단추 켜짐 — 누르지 않음) · 새 문서 0(덮어쓰기 0).
//      장치 불성립(중지 응답 실패 · 붙잡은 문서 취소 안 됨 · 복원 안 됨 · pageshow 못 봄) = 그 키 DEVICE 거짓(통과로 안 셈).
//      계정 자리: 새 계정 0 — stop-after-login = 약관 미동의 직원(TERMS_ID) · back-restore = 준비 직원(prep · relogin-home 과 같은 직원 · 치우기 전에 돈다).
//   ⑫ 🔴 20261225 직원 권한 갈래 B(DC-750 · DC-190 · DC-753 · 개발명세서 docs/개발/erp/20261225_첫바퀴_직원권한_화면_개발명세서.md)
//      — 첫 화면 카드는 역할 명단이 아니라 권한(「회계」 · 「수금」 조회)으로 그린다. 그래서 G12(sales-home)의 뜻이 바뀐다:
//      「역할을 sales_user 로 바꿈 → 카드 보임」 ⇒ 「역할은 User 그대로 두고 권한 두 줄을 켬 → 카드 보임 · 403 0」. 판정 칸은 한 칸도 안 뺐다.
//      달력(G-8)은 새 키를 만들지 않고 first-home · owner-home · sales-home 판정에 CAL_JUDGE 를 **더한다**(JUDGE 손 0 · 자체시험 K-C28a 그대로).
//   ⑬ 20261227 상품마스터 · BOM 권한 줄(DC-753 · G-15) — 시험 3 더함(기대 키 25 → 28 · 판정기 50 → 53): K35-S3-13 owner-item-bom ·
//      staff-item-view · staff-item-update. 직원 = 준비 직원(prep) 그대로 · 권한 한 줄만 넣고 끝에 지운다 · 상품 하나는 prep 이 대표로 만든다.
//      판정은 순수 함수 MENU_JUDGE(자체시험 K-C33a)로만. 새 계정 0.
//   ⑭ 20261229 화면 문(결함 10) — 시험 2 더함(기대 키 28 → 30 · 판정기 53 → 55): K35-S3-14 staff-no-permission · staff-employees-view.
//      직원 = 준비 직원(prep) 그대로. 권한 0 으로 열한 주소를 차례로 연 뒤 「인사」 조회 한 줄만 넣고 끝에 지운다.
//      판정은 순수 함수 DOOR_JUDGE(자체시험 K-C34a)로만. 새 계정 0.
'use strict';

const crypto = require('crypto');
const { spawnSync } = require('child_process');
const L = require('./lib');
const K = require('./kit35');
const DC = require('./device-check'); // 머리 조건(require.main) 때문에 불러도 장치 본문은 안 돈다 — 내보냄만 쓴다
// 🔴 고침 3(작업지시서 20261128작_W-S-03_고침3_알려진결함대장 §4 ②) — 알려진 결함 목록 · 표지 · 면제 함수는 판정기 것 그대로(머리 조건 때문에 판정 본문은 안 돈다)
const J = require('./judge');

const env = process.env;
const BROWSER = 'chromium';
const ID = { parent: env.UI_LOGIN_PARENT || 'ci-parent', fresh: 'ci-s3new' };
const PW = { parent: env.UI_PW_PARENT || '' };
const FRESH_NAME = '시험 새직원';
// kit35 의 UA 와 같은 글자(kit35 가 내보내지 않아 옮겨 적음 · 시드 · K 몸 API 로그인과 같은 기기 꼴)
const API_UA = 'Mozilla/5.0 (X11; Linux x86_64) HitPanCiSeed/1';
const PHONE_UA = 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 HitPanCiPhone/1';
// 제품 글자(따로 적어 잠금) — 바뀌면 이 몸이 빨강이 되어 알린다
const NOTICE_TITLE = '이 화면은 정식 판에서 열립니다'; // BetaClosedRoutes.NoticeTitle
const WELCOME_OLD = '온보딩(Phase 2'; // Welcome.razor 옛 글 — 보이면 옛 환영 화면이 살아남
const PHONE_NOTICE = '이제 등록 없이 휴대폰에서 로그인하시면 됩니다.'; // MobileDeviceRegisterPage.razor 안내
const PLAN_FALLBACK = '구독정보를 확인할 수 없습니다'; // UserInfoPage.razor — 못 읽었을 때 글
const DEVICE_OLD_TEXTS = ['요금제에 포함된 기기 수', '자동으로 등록됩니다', '이 컴퓨터 등록']; // UserInfoPage.razor 옛 기기 등록 글(DF-E-001-③)
const IS_SEATS = /\/api\/users\/seats(\?|$)/i;
const PHONE_OLD_ASK = '모바일 기기 등록을 하시겠습니까?'; // 옛 QR 등록 화면 물음 — 보이면 옛 화면이 살아남
const UPDATE_NOTICE = '「최신 버전 확인/업데이트」 화면으로 바로 이동합니다'; // LocalSwapUiText.LoginButtonNotice 일부
const UPDATE_BTN = /^최신버젼업데이트/; // Login.razor 수동 업데이트 단추(문구가 상태에 따라 꼬리만 바뀜)
const HOME_PATH = '/'; // LocalSwapUiText.PostLoginPath(false)
const UPDATE_PATH = '/data/update'; // LocalSwapUiText.UpdatePath = PostLoginPath(true)
const WELCOME_PATH = '/welcome'; // BetaClosedRoutes.Welcome
// 처리기가 돌았다는 표지(DeviceController 의 두 액션이 내는 응답 글자 · 칸 이름)
const HANDLER_WORDS = ['등록 정보가 올바르지 않습니다', '만료되었거나 이미 사용된 코드', 'qrImage', 'expiresInMinutes'];
// ⬛ [낡은 줄 · 고침 3] const S3_TOTAL_MS = 7 * 60 * 1000; // 이 몸 전체 상한(워크플로 S8 단계 상한 안)
// 🔴 갈래 T — 화면 로그인 장면 7 더함(그중 20초 기다림 2) → 16분(워크플로 S8 27 → 36 · 잡 37 → 46 · K-C25g 순서 그대로)
const S3_TOTAL_MS = 16 * 60 * 1000; // 이 몸 전체 상한(워크플로 S8 단계 상한 안)
const TEXT_MS = 30000;
// ── 🔴 갈래 T 상수(제품 글자는 따로 적어 잠금 — 바뀌면 이 몸이 빨강이 되어 알린다) ──
const TERMS_ID = 'ci-s3terms'; // 약관 미동의 직원(측정 M T1 과 같은 만들기 길 · 약관 동의만 건너뜀)
const TERMS_NAME = '시험 약관미동의';
const TERMS_PATH = '/terms';
// DF-E-323-⑷ (12-25) — 약관 문 장면
const BIZ_PATH = '/quotations'; // 업무 화면 주소 하나(주소 직접 입력)
const CHAT_PATH = '/chat-window'; // 메뉴 없는 메신저 창(MainLayout 을 안 거친다)
const GATE_WAYS = 5;
const GATE_WAIT_MIN_MS = 4500; // TermsGateRule.WaitLimit 5초 — 답을 안 기다리고 그리면 이보다 빠르다
const SAVE_FAIL_TEXT = '약관 동의를 저장하지 못했습니다.'; // TermsConsentController.SaveFailedMessage 앞부분
const SAVE_CUT_TEXT = '연결이 되지 않아 동의를 저장하지 못했습니다.'; // TermsGateRule.SaveNotConnectedText 앞부분
const SAVE_DONE_TEXT = '기록되었습니다'; // Terms.razor 성공 알림 일부
const IS_TERMS_STATUS = /\/api\/auth\/terms\/status(\?|$)/i;
const IS_TERMS_AGREE = /\/api\/auth\/terms\/agree(\?|$)/i;
// 본 화면 틀(MainLayout) · 메신저 창 몸(ChatWindowPage)이 문서에 한 번이라도 들어오면 콘솔 한 줄. 문서마다 「켜짐」 한 줄로 감시가 살았는지도 남긴다.
const SHELL_TAG = '[K-SHELL]';
const SHELL_INIT = `(() => {
  const sel = '.hitpan-shell, .hitpan-chat-window';
  let told = false;
  const tell = () => { if (!told) { told = true; console.log('${SHELL_TAG} seen'); } };
  const hit = (n) => n.nodeType === 1 && (n.matches(sel) || n.querySelector(sel) !== null);
  new MutationObserver((list) => {
    for (const m of list) for (const n of m.addedNodes) if (hit(n)) tell();
    if (document.querySelector(sel)) tell();
  }).observe(document, { childList: true, subtree: true });
  console.log('${SHELL_TAG} on');
})();`;
const LOGIN_PATH = '/login';
const DEVICE_NOTICE_TITLE = '기기 등록 안내'; // Login.razor 새 기기 알림 제목(device-check.js 와 같은 글자)
const DASH_FAIL_TEXT = '대시보드 정보를 불러오지 못했습니다'; // Dashboard.razor LoadDashboardAsync 쉬운 알림(갈래 B5)
const DASH_WARN_TAG = '[Dashboard.LoadDashboardAsync]'; // 같은 자리 ILogger 경고 글 머리(갈래 B2 · 띠 안 켬 · 흔적은 남음 = #15)
const OWNER_LABELS = ['재고 자산', '이번달 매입', '미수금']; // Dashboard.razor KPI 보조 카드 이름(판매·재무 묶음)
const SALES_FIN_PATHS = ['/api/finance/dashboard', '/api/partners/aging']; // 판매·재무 카드가 부르는 두 주소(SalesOnly)
const SALES_ROLE = 'sales_user'; // 서버 SalesOnly · 화면 거름 목록 안 역할(EmployeeService 기본 역할과 같은 값)
// 🔴 20261225 갈래 B(⑫) — G12 직원의 출입증 역할(만든 그대로) · 켤 권한 두 줄 · 달력 글자(제품 글자는 따로 적어 잠금)
const STAFF_ROLE = 'User';
const CARD_MENUS = ['ACCOUNTING', 'COLLECTION']; // finance/dashboard = 「회계」 조회 · partners/aging = 「수금」 조회
const CAL_DENIED = '권한 없음'; // UnifiedCalendar 머리 줄 · DailyBriefingModal 카드(못 보는 축)
const BRIEF_NO_VIEW = '오늘 볼 수 있는 일정이 없습니다'; // DailyBriefingModal — 못 보는 축이 있고 나머지가 0건일 때
// 20261227 (⑬ · G-15) — 제품 글자는 따로 적어 잠금(AccountLinkApi.NoBomViewText · NoItemViewText · Bom.razor 빈 표 글 · Items.razor 단추)
const ITEM_NAME = '시험 권한상품';
const ITEM_PRICE = 600;
const ITEMS_PATH = '/items';
const BOM_PATH = '/bom';
const NO_BOM_VIEW = 'BOM을 볼 권한이 없습니다';
const NO_ITEM_VIEW = '상품 정보를 볼 권한이 없습니다';
const BOM_EMPTY = '등록된 BOM이 없습니다';
const BOM_BTN = 'BOM 보기';
// 20261229 (⑭ · 결함 10) — 제품 글자는 따로 적어 잠금(NoPermissionView.razor · EmployeePage.razor)
const NO_PERMISSION = '이 화면을 볼 권한이 없습니다';
const EMPLOYEES_PATH = '/employees';
const DOOR_PATHS = ['/settings/user-info', '/company', '/settings/email', '/print-settings', '/settings/form-templates',
  '/settings/auto-logout', '/data/backup', '/data/reset', '/data/logs', '/users/permissions', EMPLOYEES_PATH]; // 대표 화면 아홉(주소 열) + 사원관리
const OWNER_BUTTONS = ['추가', '저장', '취소', '퇴사 처리', '권한 저장', '계정 만들기', '승인', '반려', '연차신청서 작성', '권한 설정'];
const HOLD_MS = 20000; // 장면 G 줄 둘 — 알림 열어 둠 · 문서 요청 늦춤(안전망 15초보다 길게)
// 새 기기 꼴 — 지문 재료(device-fingerprint.js _envSeed = 화면 크기 · 언어 · 시간대 · UA 숫자 뺀 글자)가 앞 장면들과 다른 창(측정 M D1 그대로 · 새 기기=참 실측)
const D1_UA = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36 HitPanCiNewDevice/1';
const D1_CTX = { viewport: { width: 1366, height: 700 }, screen: { width: 1366, height: 768 }, userAgent: D1_UA, locale: 'ko-KR', timezoneId: 'Asia/Seoul' };
// 보이는 알림 글의 날 예외 꼴(G7 — 「Exception」 · 영문 예외 이름)
// ⬛ [낡은 줄 · 갈래 B2 이전] const SNACK_BAD = /Exception|\b[A-Z][A-Za-z]*Error\b/;
// 🔴 갈래 B2(D18 · 설계 §7-2-4 R-③) — 영문 상태 글 · JSON 해석 글 꼴 · 영어 낱말 4개 이상 잇달음도 날 글로 본다(자체시험 K-C29a)
const SNACK_BAD = /Exception|\b[A-Z][A-Za-z]*Error\b|does not indicate success|status code|Path: \$|LineNumber|BytePosition|invalid start|[A-Za-z][A-Za-z']*(?:[\s,.:;()-]+[A-Za-z][A-Za-z']*){3,}/;
// ── 🔴 갈래 B2 상수(제품 글자는 따로 적어 잠금 — 바뀌면 이 몸이 빨강이 되어 알린다) ──
const FORBID_TEXT = '이 기능에 접근할 권한이 없습니다'; // HitPanApiAuthHandler 평소 403 갈래 알림 글 머리
const H403_TAG = '403 Forbidden on'; // 같은 갈래 ILogger 경고 글 머리(알림 바로 앞 줄 · console.warn)
const APPROVAL_PENDING_PATH = '/api/approval/pending'; // 사이드바 결재 대기 수(양성 대조 가로챔 자리)
const UPD_TITLE = '최신 버전 확인/업데이트'; // LocalSwapUiText.MenuUpdate — 수동 업데이트 화면 본문 h6(G2 고유 글)
// 🔴 B2 고침 1 ①(N1 · 3V P3-1) — 메인PC 확인 표 요청(MainPcProofRunner 첫 부름). 대표 = 1 이상 · 직원 = 0 을 직접 셈(서버 403 과 독립)
const MAINPC_CHALLENGE_PATH = '/api/devices/mainpc-challenge';
// 🔴 B2 고침 1 ⑥(N6) — Login 진행 그림을 평가(page.evaluate) 없이 보기: 누름 직전 그 문서에 0.5초 간격 console.log 를 건다.
//   문서 요청이 붙잡힌 동안 평가는 10초 상한에 걸렸다(CI 사본 :2174 셋 다 null). 옛 문서의 타이머 · 콘솔은 새 문서가 들어설 때까지 돈다(가설 · 기록만).
//   글 꼴 = 「[hp-prog] t=ms bar=참거짓 id=수 btn=참거짓|null」 또는 「[hp-prog] t=ms err=이름」 — 값 · 토큰 0.
const PROG_TAG = '[hp-prog]';
const PROG_TICKS = 24; // 0.5초 × 24 = 12초(늦춤 20초 안)
const PROG_WATCH = `(() => {
  try {
    if (window.__hpProgOn) return;
    window.__hpProgOn = true;
    const t0 = Date.now();
    let n = 0;
    let h = null;
    const vis = (e) => !!e && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden';
    const flat = (e) => String((e && (e.innerText || e.textContent)) || '').replace(/\\s+/g, ' ').trim();
    const tick = () => {
      n += 1;
      try {
        const bar = Array.from(document.querySelectorAll('.mud-progress-linear')).some(vis);
        const id = Array.from(document.querySelectorAll('label')).filter((e) => vis(e) && flat(e) === '아이디').length;
        const btn = Array.from(document.querySelectorAll('button')).find((e) => vis(e) && flat(e) === '로그인');
        console.log('${PROG_TAG} t=' + (Date.now() - t0) + ' bar=' + bar + ' id=' + id + ' btn=' + (btn ? btn.disabled === true : 'null'));
      } catch (e) {
        console.log('${PROG_TAG} t=' + (Date.now() - t0) + ' err=' + String((e && e.name) || 'Error').slice(0, 40));
      }
      if (n >= ${PROG_TICKS} && h !== null) clearInterval(h);
    };
    h = setInterval(tick, 500);
  } catch (e) {
    console.log('${PROG_TAG} t=0 err=' + String((e && e.name) || 'Error').slice(0, 40));
  }
})();`;
// 진행 그림 글 한 줄 해석(순수 · 자체시험 K-C29i) — 꼴 밖이면 null
function progParse(line) {
  const m = /^\[hp-prog\] t=(\d+) (?:bar=(true|false) id=(\d+) btn=(true|false|null)|err=([A-Za-z]{1,40}))$/.exec(String(line || ''));
  if (!m) return null;
  if (m[5]) return { t: Number(m[1]), err: m[5] };
  return { t: Number(m[1]), bar: m[2] === 'true', id: Number(m[3]), btn: m[4] === 'null' ? null : m[4] === 'true' };
}
// 진행 그림 요약(순수 · 자체시험 K-C29i) — 표본 수 · 막대 보인 수 · 단추 꺼진 수 · 아이디 칸 0 인 수 · +5초 이후 첫 표본 · 실패 수
function progSum(lines) {
  const xs = (Array.isArray(lines) ? lines : []).map(progParse).filter((x) => x !== null);
  const ok = xs.filter((x) => !x.err);
  const at5 = ok.find((x) => x.t >= 5000) || null;
  return { n: xs.length, bar: ok.filter((x) => x.bar).length, btnOff: ok.filter((x) => x.btn === true).length,
    idGone: ok.filter((x) => x.id === 0).length, errs: xs.length - ok.length, at5 };
}
const progSumShow = (p) => (p.n === 0 ? '못 봄(진행 그림 글 0줄)'
  : `표본 ${p.n} · 막대 보임 ${p.bar} · 단추 꺼짐 ${p.btnOff} · 아이디 칸 없음 ${p.idGone} · 실패 ${p.errs}`
    + ` · +5초 표본 ${p.at5 ? `t=${p.at5.t} 막대 ${p.at5.bar} 아이디 칸 ${p.at5.id} 단추 꺼짐 ${p.at5.btn}` : '없음'}`);
// ── 🔴 HQA 보류 고침 · 물러남 장면 둘(⑪) — 측정 m1032-measure.js 의 표본기 꼴(값 · 토큰 0 · 경로 · 막대 · 아이디 칸 수 · 단추 꺼짐만) ──
//   window.__hpStallStart(tag, ticks) = 0.5초 간격 console.log · pageshow / pagehide 한 줄씩(persisted · 경로만) ·
//   sessionStorage 표지(__hpStall_sample)가 있으면 pageshow 때 표본기를 스스로 켠다(뒤로 가기 뒤 복원 문서).
//   글 꼴 = 「[hp-stall] s tag=A2 t=ms path=/login bar=참거짓 id=수 btn=참거짓|null」 · 「[hp-stall] s tag=… t=ms err=이름」 · 「[hp-stall] pageshow persisted=참거짓 path=…」
const STALL_TAG = '[hp-stall]';
const STALL_FLAG = '__hpStall_sample';
const STALL_OBS_MS = 45000; // 중지 · 복원 뒤 관찰(물러남 30초보다 길게 · 설계 §7-2)
const STALL_MIN_SAMPLES = 60; // 0.5초 × 90 중 최소(표본기가 실제로 돌았나)
const STALL_TICKS = 160; // 0.5초 × 160 = 80초(누름 ~ 관찰 끝)
const STOP_SETTLE_MS = 3000; // 첫 붙잡음 뒤 다시 만들어진 화면이 대기 그림에 들어설 때까지
const STOP_RELEASE_MS = 1000; // 중지 뒤 붙잡은 처리기를 풀어 주는 때(취소됐으면 넘김이 실패한다)
const BACK_LAND_MS = 4000; // 착지 뒤 뒤로 가기 전 기다림
// 🔴 고침 3(§8-14 ②) — 물러남 판정 수. 제품 상수(30초)를 읽지 않고 따로 적는다(까닭 = 개발명세서 「고침 3」).
const FALL_MIN_MS = 28000; // 「로그인」 누름 → 물러남 하한(제품 시계는 누름 뒤 이동을 낸 때부터 30초 — 2초 여유)
// ⬛ [낡은 줄 · 고침 4 전 · 글이 과장 — back 에선 영구히 안 먹었다] const FALL_MAX_MS = 35000; // 중지 · 뒤로 가기 → 물러남 상한(늦어도 30초 + 살핌 0.25초 + 표본 0.5초 · CI 여유 4.25초 · 관찰 45초 안)
// ⬛ [낡은 줄 · 고침 5 전 · §8-16 ② — 「stop 전용 · back 에선 영구히 안 먹는다」 는 실측과 어긋난다] 🔴 고침 4(§8-15 ③ · [4] P3-1) — FALL_MAX_MS 는 **중지(stop) 전용**.
// ⬛ [낡은 줄 · 고침 5 전]   back 의 30초 시계는 「이동 낸 때」부터 돌아 착지 · 기다림 중에도 흐르므로 실제 fallRefMs ≈ 24 000 이고 뒤로 가기 기준 상한 35 000 은 영구히 안 먹는다.
// 🔴 고침 5(§8-16 ② · PM 실측) — FALL_MAX_MS 는 **두 장면 공통 기준 상한**이다. 제품(`src/HitPan.Web/Services/LoginInFlightSafetyNet.cs`
//   `ShouldFallBackToForm`)은 `_navigatedSeenAtMs ??= nowMs` — 30초 시계는 「이동 낸 때」가 아니라 **이 판정을 처음 부른 때**부터 돈다.
//   back 에선 복원 뒤 기다리는 화면이 다시 그려져 처음 부르는 때가 복원 직후이므로 뒤로 가기 기준 `fallRefMs` 가 제품 30초를 **곧바로 잰다**
//   — PM 실측 back `fallRefMs` 30 500(제품 30 000 + 복원 · 표지 약 500). stop 실측 27 000 ~ 27 300 · back 실측 30 500 ⇒ 둘 다 35 000 안이고 상한이 실제로 먹는다.
const FALL_MAX_MS = 35000; // 중지 · 뒤로 가기 → 물러남 상한(두 장면 · 30초 + 살핌 0.25초 + 표본 0.5초 + CI 여유 4.25초 · 관찰 45초 안)
// ⬛ [낡은 줄 · 고침 5 전 · §8-16 ① ③ — 누름 기준 상한은 back 에서 착지 시간을 타서 거짓 빨강 구멍이었다] 🔴 고침 4(§8-15 ③) — 두 장면 공통 상한은 **누름 기준**.
// ⬛ [낡은 줄 · 고침 5 전]   실측 stop 누름 +31 000 · back 누름 +31 500 · 자체시험 정상 모형 37 000 ⇒ 40 000.
// ⬛ [낡은 줄 · 고침 5 전] const FALL_CLICK_MAX_MS = 40000;
// 🔴 고침 5(§8-16 ① ③ · PM 산수 + 실측) — 누름 기준은 **판정 상한에서 빼고 불성립 칸으로** 옮긴다. back 의
//   `fallClickMs` = 착지(landMs) + BACK_LAND_MS(4 000) + 복원 · 표지(약 505) + 제품 30 000 이라 **착지 5.5초만 넘어도** 40 000 을 넘는데
//   불성립 칸(BACK_LAND_MAX_MS 20 000)에도 안 걸려 거짓 빨강이 됐다(착지 5.5 ~ 20초 구멍 · 실측 착지 2 750 → 누름 37 255 로 운 좋게 통과).
//   「물러남이 터무니없이 늦음」 은 관찰 창 45초 + 여유 15초로 잰다 — 넘으면 합격 0 · 빨강 0(장치 불성립).
// ⬛ [낡은 글 · 고침 6 전 · [4] P2-1 — 실측과 어긋남] 「… 넘으면 합격 0 · 빨강 0(장치 불성립).」
//   🔴 고침 6 바로잡음: 불성립은 합격 0 · **빨강 1 · 재실행 1회까지**다(⚫ FAIL [장치]). 그리고 제품이 기준 상한 안에서 움직였을 때만 불성립으로 본다(P2-2).
const FALL_CLICK_DEV_MS = 60000;
const STOP_MIN_PROG = 20; // 중지 뒤 20초 동안의 진행 그림 표본 하한(0.5초 × 40 의 절반)
const STOP_EARLY_MS = 20000; // 🔴 고침 4(§8-15 ④) — 「중지 뒤 20초」 창. 화면 안 눈금(t) 으로 센다
// ⬛ [낡은 줄 · 고침 4 전] const BACK_MIN_PROG = 1; // 복원 뒤 물러남 전 진행 그림 표본 하한(남은 시간은 착지 빠르기에 달림 — 이르면 FALL_MIN_MS 가 막는다)
// 🔴 고침 4(§8-15 ① · [4] P2-1) — 하한 1 은 44표본 구멍이었다(진행 그림 한 표본 + 흰 화면 29초도 통과 = 거짓 초록 · PM 실측).
//   구멍은 **수 하한을 올려서가 아니라** 「물러남 전 표본에 두 꼴 밖이 0」(끊김 없음 · stallSum.other) 으로 막는다 — 하한 1 은 글자 그대로 둔다.
const BACK_MIN_PROG = 1; // 복원 뒤 물러남 전 진행 그림 표본 하한(끊김은 other === 0 이 막는다 · 이른 물러남은 FALL_MIN_MS 가 막는다)
// 🔴 고침 4(§8-15 ② · [4] P2-3) — 착지가 이보다 늦으면 복원 때 이미 제품 30초가 지나 첫 표본부터 입력 칸(prog 0 · formBefore 90) ⇒ 느린 CI 가 거짓 빨강.
//   실측 착지 ≈ 2 500ms · 뒤로 가기 전 기다림 4 000ms · 관찰 45 000ms 이므로 20 000 이면 물러남까지 최소 6초가 남는다(여유 8배).
const BACK_LAND_MAX_MS = 20000;
const STALL_TICK_MS = 500; // 표본 간격(기준 때 ~ 첫 표본 사이를 한 눈금으로 본다 · STALL_INIT 의 setInterval 과 같은 수)
const TOKEN_KEY = 'hitpan_access_token'; // AuthStorageKeys.AccessToken(있을 때만 읽어 가림 등록 · 출력 0)
const STALL_INIT = `(() => {
  try {
    if (window.top !== window) return;
    if (window.__hpStallInit) return;
    window.__hpStallInit = true;
    const vis = (e) => !!e && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden';
    const flat = (e) => String((e && (e.innerText || e.textContent)) || '').replace(/\\s+/g, ' ').trim();
    window.__hpStallStart = (tag, ticks) => {
      if (window.__hpStallOn) return 'already';
      window.__hpStallOn = true;
      const t0 = Date.now();
      let n = 0;
      let h = null;
      const tick = () => {
        n += 1;
        try {
          const bar = Array.from(document.querySelectorAll('.mud-progress-linear')).some(vis);
          const id = Array.from(document.querySelectorAll('label')).filter((e) => vis(e) && flat(e) === '아이디').length;
          const btn = Array.from(document.querySelectorAll('button')).find((e) => vis(e) && flat(e) === '로그인');
          console.log('${STALL_TAG} s tag=' + tag + ' t=' + (Date.now() - t0) + ' path=' + location.pathname
            + ' bar=' + bar + ' id=' + id + ' btn=' + (btn ? btn.disabled === true : 'null'));
        } catch (e) {
          console.log('${STALL_TAG} s tag=' + tag + ' t=' + (Date.now() - t0) + ' err=' + String((e && e.name) || 'Error').slice(0, 40));
        }
        if (n >= ticks && h !== null) clearInterval(h);
      };
      h = setInterval(tick, 500);
      return 'ok';
    };
    window.addEventListener('pageshow', (e) => {
      console.log('${STALL_TAG} pageshow persisted=' + (e.persisted === true) + ' path=' + location.pathname);
      let flag = null;
      try { flag = sessionStorage.getItem('${STALL_FLAG}'); } catch (err) { flag = null; }
      if (flag && /^[A-Za-z0-9]{1,8}$/.test(flag)) window.__hpStallStart(flag, ${STALL_TICKS});
    });
    window.addEventListener('pagehide', (e) => {
      console.log('${STALL_TAG} pagehide persisted=' + (e.persisted === true) + ' path=' + location.pathname);
    });
  } catch (e) {
    console.log('${STALL_TAG} init-err ' + String((e && e.name) || 'Error').slice(0, 40));
  }
})();`;
// 표본 줄 해석(순수 · 자체시험 K-C30a) — 꼴 밖이면 null
function stallParse(line) {
  const m = /^\[hp-stall\] s tag=([A-Za-z0-9]{1,8}) t=(\d+) (?:path=(\S{0,80}) bar=(true|false) id=(\d+) btn=(true|false|null)|err=([A-Za-z]{1,40}))$/.exec(String(line || ''));
  if (!m) return null;
  if (m[7]) return { tag: m[1], t: Number(m[2]), err: m[7] };
  return { tag: m[1], t: Number(m[2]), path: m[3], bar: m[4] === 'true', id: Number(m[5]), btn: m[6] === 'null' ? null : m[6] === 'true' };
}
// 고치기 전 끝 꼴(순수 · 자체시험 K-C30a) — /login · 막대 0 · 아이디 칸 있음(빈 로그인 입력 화면)
const formBack = (x) => !!x && !x.err && x.path === '/login' && x.bar === false && x.id >= 1;
// 머묾 꼴(순수 · 기록) — /login · 막대 보임 · 아이디 칸 없음(진행 그림)
const stallShape = (x) => !!x && !x.err && x.path === '/login' && x.bar === true && x.id === 0;
// 🔴 고침 3(§8-14 ② · 순수 · 자체시험 K-C30b) — 물러남 = 「진행 그림 표본 뒤의 첫 입력 칸」. 진행 그림이 한 번도 없으면 물러남도 없다(null).
//   formBefore = 진행 그림보다 먼저 보인 입력 칸 표본 수(0 이어야 함 — 처음부터 입력 칸이던 f301fc57 꼴 막음).
// 🔴 고침 4(§8-15 ④ · [4] P3-2) — 판정 시각은 **화면 안 눈금(t)** 으로만 센다. 하네스가 콘솔 줄을 받은 때(at)는 CDP 전달 지체를 업고 와서
//   그대로 쓰면 지체가 fallRefMs 에 더해져 거짓 빨강(실측 35 501 = FAIL)이 된다. at 은 기록(got)에만 남긴다.
//   기준 때(중지 · 뒤로 가기)부터 센 ms = 그 표본의 t − 창 첫 표본의 t + 한 눈금(첫 표본은 기준 때로부터 한 눈금 뒤에 찍힌다).
const stallT = (x) => (x && Number.isFinite(x.t) ? x.t : null);
function stallRelMs(samples, x) {
  const t0 = samples.length ? stallT(samples[0]) : null;
  const t = stallT(x);
  return t0 === null || t === null ? null : t - t0 + STALL_TICK_MS;
}
// 🔴 고침 4(§8-15 ①) — 두 꼴 밖(진행 그림도 아니고 입력 칸도 아닌 표본 — 흰 화면 `bar:false id:0` · 다른 경로 · 보기 실패 err).
const stallOther = (x) => !stallShape(x) && !formBack(x);
// ⬛ [낡은 줄 · 고침 4 전] function stallSum(samples) { ... prog: samples.filter((x) => stallShape(x) && (!fall || x.at < fall.at)).length, formBefore: …, fallAt: fall ? fall.at : null }
// 🔴 고침 4 — 요약 칸 넷 더함: other(물러남 전 두 꼴 밖 수) · otherWhen(그 시각 다섯 · 화면 안 눈금) · fallRefMs(화면 안 눈금) · early(중지 뒤 20초 창) ·
//   noT(화면 안 눈금을 못 읽은 표본 수 — 1 이상이면 장면이 불성립으로 뺀다). fallAt 은 기록용으로 남긴다.
function stallSum(samples) {
  const i = samples.findIndex(stallShape);
  const fall = i < 0 ? null : samples.slice(i).find(formBack) || null;
  const rel = (x) => stallRelMs(samples, x);
  const fallRel = fall ? rel(fall) : null;
  // 물러남 전 표본 — 물러남 눈금보다 뒤가 아닌 것(눈금을 못 읽은 표본도 앞쪽으로 세어 두 꼴 밖에 걸리게 한다)
  const before = fall === null ? samples : samples.filter((x) => !(rel(x) !== null && fallRel !== null && rel(x) >= fallRel));
  const other = before.filter(stallOther);
  return {
    prog: before.filter(stallShape).length,
    formBefore: (i < 0 ? samples : samples.slice(0, i)).filter(formBack).length,
    other: other.length,
    otherWhen: other.slice(0, 5).map((x) => rel(x)),
    early: samples.filter((x) => stallShape(x) && rel(x) !== null && rel(x) < STOP_EARLY_MS).length,
    noT: samples.filter((x) => stallT(x) === null).length,
    fallRefMs: fallRel,
    fallAt: fall ? fall.at : null, // 기록만(하네스가 받은 때 · 판정에 쓰지 않는다)
  };
}
// ⬛ [낡은 줄 · 고침 4 전 · 두 장면이 같은 상한을 썼다] const fellLate = (o) => o.prog >= 1 && o.formBefore === 0 && Number.isFinite(o.fallClickMs) && o.fallClickMs >= FALL_MIN_MS
// ⬛ [낡은 줄 · 고침 4 전]   && Number.isFinite(o.fallRefMs) && o.fallRefMs <= FALL_MAX_MS;
// ⬛ [낡은 줄 · 고침 5 전 · §8-16 ① — 누름 기준 상한이 공통 칸에 있어 back 이 착지 빠르기를 탔다] 🔴 고침 4(§8-15 ① ③) 공통 칸 — … 누름부터 FALL_MIN_MS ~ FALL_CLICK_MAX_MS
// ⬛ [낡은 줄 · 고침 5 전] const fellLateCore = (o) => o.prog >= 1 && o.formBefore === 0 && o.other === 0
// ⬛ [낡은 줄 · 고침 5 전]   && Number.isFinite(o.fallClickMs) && o.fallClickMs >= FALL_MIN_MS && o.fallClickMs <= FALL_CLICK_MAX_MS;
// 🔴 고침 5(§8-16 ①) 공통 칸 — 진행 그림이 보였고(prog ≥ 1) · 앞선 입력 칸 0 · **물러남 전 두 꼴 밖 0**(끊김 없음) · 누름부터 FALL_MIN_MS 하한(이른 물러남 막음).
//   **누름 기준 상한만 여기서 뺀다** — 상한은 장면마다 기준 상한(아래)으로 재고, 터무니없이 늦은 누름은 fallClickTooLate 불성립 칸이 받는다.
//   느슨해진 칸 0: prog ≥ 1 · formBefore === 0 · other === 0 · 하한 FALL_MIN_MS 전부 그대로.
const fellLateCore = (o) => o.prog >= 1 && o.formBefore === 0 && o.other === 0
  && Number.isFinite(o.fallClickMs) && o.fallClickMs >= FALL_MIN_MS;
// stop — 위에 더해 **중지 기준 상한**(FALL_MAX_MS · 실측 fallRefMs 27 000 ~ 27 300 · 여유 7.7초)
const fellLateStop = (o) => fellLateCore(o) && Number.isFinite(o.fallRefMs) && o.fallRefMs <= FALL_MAX_MS;
// ⬛ [낡은 줄 · 고침 5 전 · §8-16 ② — 뒤로 가기 기준 상한은 실제로 재진다(복원 뒤부터 30초 · 실측 30 500)] back — 상한은 누름 기준만(뒤로 가기 기준 상한은 실제로 재지지 않는다 · [4] P3-1).
// ⬛ [낡은 줄 · 고침 5 전] const fellLateBack = (o) => fellLateCore(o) && Number.isFinite(o.fallRefMs);
// 🔴 고침 5(§8-16 ① ②) back — 위에 더해 **뒤로 가기 기준 상한**(FALL_MAX_MS · 실측 fallRefMs 30 500 = 제품 30초를 곧바로 잰 값 · 여유 4.5초).
//   이 칸은 착지 · 기다림 빠르기를 타지 않으므로(복원 뒤부터 센다) 고침 4 의 거짓 빨강 구멍이 닫힌다.
const fellLateBack = (o) => fellLateCore(o) && Number.isFinite(o.fallRefMs) && o.fallRefMs <= FALL_MAX_MS;
// ⬛ [낡은 줄 · 고침 6 전 · [4] P2-1 — 「빨강 0」 이 동작과 어긋났다] 🔴 고침 5(§8-16 ③) — … 불성립 = 장치 · 합격 0 · 빨강 0 · 두 장면.
// ⬛ [낡은 줄 · 고침 6 전] const fallClickTooLate = (o) => Number.isFinite(o.fallClickMs) && o.fallClickMs > FALL_CLICK_DEV_MS;
// 🔴 고침 6(2026-11-29 · [4] 짧은 재확인 P2-1 · P2-2) — 두 군데를 바로잡는다.
//   ㉠ [P2-1 글] 불성립은 **합격 0 · 빨강 1 · 재실행 1회까지**다(실측: `recDevice` → `kind:'DEVICE'` → `knownDefectFail` 은 `kind==='TEST'` 만 면제 ⇒
//      `endCode` = 1 · `judge.js` `failD>0` → `⚫ FAIL [장치] · 재실행 1회까지`). 결함을 삼키지는 않지만 「빨강 0」 은 틀린 글이었다.
//   ㉡ [P2-2 동작] 이 갈림이 `JUDGE` **앞**에 있어, `fallRefMs` 가 기준 상한 밖(= 제품이 늦게 물러난 **진짜 결함** 후보)인데
//      누름이 60초 밖이면 🔴시험 빨강(재실행 금지)이어야 할 자리가 ⚫장치 불성립(재실행 1회 허용)으로 **내려갔다**.
//      [4] 가 다섯 꼴로 재현(예: 착지 18 100 · 뒤로 가기 38 000 · 누름 60 100 · `fallRefMs` 36 100 부터 구역이 빔 없음).
//   ⇒ 불성립은 **제품이 기준 상한 안에서 움직였을 때만** 인정한다(느린 CI 탓이라는 주장이 성립하는 경우). 상한 밖이거나 물러남을 못 본 것(null)은 판정으로 보낸다 = 빨강.
const fallClickTooLate = (o) => Number.isFinite(o.fallClickMs) && o.fallClickMs > FALL_CLICK_DEV_MS
  && Number.isFinite(o.fallRefMs) && o.fallRefMs <= FALL_MAX_MS;
// 🔴 고침 7(2026-11-29 · **HQA 재의뢰 1회째 보류 · 질문 2**) — 장치 갈림이 **관측 가능한 제품 실패를 가로채는** 순서 문제.
//   HQA 정적 반례 ①: 착지 **20 100**(상한 20 000 밖) + 뒤로 가기 뒤 물러남 **40 500**(기준 상한 35 000 밖) ⇒ `!backLandOk` 가 **먼저** 장치로 적는다
//     — 제품이 자기 기준으로 늦게 물러난 것은 **착지 빠르기와 무관하게 관측된 사실**인데도 ⚫장치(재실행 1회 허용)로 내려간다.
//   HQA 정적 반례 ②: 누름 **60초 밖** + 장면 기준 **35초 안**이면 `fallClickTooLate` 가 **마지막 입력 단추 비활성** 같은 **독립 실패를 검사하기 전에** 반환한다.
//   ⇒ **느린 CI 로는 만들 수 없는 제품 쪽 신호**가 있으면 장치보다 **먼저** 판정으로 보낸다(= 🔴시험 빨강 · 재실행 금지).
//   고른 신호 셋(느림으로 설명되지 않는 것만 · 거짓 빨강을 늘리지 않으려 좁게 둔다):
//     ㉠ `fallRefMs` 가 기준 상한 밖(제품이 **자기 기준**으로 늦게 물러남) ㉡ 끝 화면 로그인 단추가 **죽음**(`btnOn === false`) ㉢ 물러남 전 **두 꼴 밖**(끊김 · `other > 0`)
//   🔴 `noT`(화면 안 눈금을 못 읽은 표본)는 **측정 자체를 믿을 수 없는** 자리라 그 장치 갈림은 이보다 **앞**에 둔다 — 안 그러면 못 읽은 값으로 빨강을 적게 된다.
const productSideFail = (o) => (Number.isFinite(o.fallRefMs) && o.fallRefMs > FALL_MAX_MS)
  || o.btnOn === false
  || (Number.isFinite(o.other) && o.other > 0);
// 🔴 고침 4(§8-15 ②) — 착지가 너무 늦으면 판정 성립 자체가 안 된다(불성립 = 장치)
const backLandOk = (landMs) => Number.isFinite(landMs) && landMs <= BACK_LAND_MAX_MS;
const stallShow = (x) => (x ? (x.err ? `t=${x.t} 실패 ${x.err}` : `t=${x.t} 경로=${x.path} 막대=${x.bar} 아이디칸=${x.id} 단추꺼짐=${x.btn}`) : '없음');
// ⓒ 뜬 적 있는 알림 글 — 문서마다 새로 돎(로그인 누름 · 다시 열기 = 새 문서 = 빈 목록). 글자 · 요소 클래스(색 가름) 둘만 · 50 상한.
//   보기 실패는 셈(window.__hpSnackSeenErr)으로 남김 — 조용히 삼키지 않는다.
const SNACK_SEEN_INIT = `(() => {
  try {
    if (window.__hpSnackSeen) return;
    const seen = [];
    const done = new WeakSet();
    window.__hpSnackSeen = seen;
    window.__hpSnackSeenErr = 0;
    const scan = () => {
      try {
        const els = document.querySelectorAll('.mud-snackbar');
        for (let i = 0; i < els.length; i += 1) {
          const el = els[i];
          if (done.has(el)) continue;
          const t = String(el.innerText || el.textContent || '').replace(/\\s+/g, ' ').trim();
          if (!t) continue;
          done.add(el);
          // ⬛ [낡은 줄 · B2 고침 1 이전] if (seen.length < 50) seen.push({ t: t.slice(0, 300), c: String(el.className || '').slice(0, 200) });
          // 🔴 B2 고침 1 ②(3V P2-1) — 50 상한 넘침도 「못 봄」 으로 셈(넘친 알림을 0 으로 세지 않음 · no403 의 seenErr === 0 이 받음)
          if (seen.length < 50) seen.push({ t: t.slice(0, 300), c: String(el.className || '').slice(0, 200) });
          else window.__hpSnackSeenErr += 1;
        }
      } catch (e) {
        window.__hpSnackSeenErr += 1;
      }
    };
    new MutationObserver(scan).observe(document, { childList: true, subtree: true, characterData: true });
  } catch (e) {
    window.__hpSnackSeenErr = (window.__hpSnackSeenErr || 0) + 1;
  }
})();`;

const key = (id, g, p) => ({ id, g, path: p, browser: BROWSER });
const KEY = {
  home: key('K35-S3-1', 'S3', 'first-home'),
  update: key('K35-S3-1', 'S3', 'first-update'),
  welcome: key('K35-S3-2', 'S3', 'direct-welcome'),
  phone: key('K35-S3-2', 'S3', 'phone-register'),
  gate: key('K35-S3-3', 'S3', 'gate-mainpc'),
  token: key('K35-S3-4', 'S3', 'mobile-token'),
  register: key('K35-S3-4', 'S3', 'mobile-register'),
  // 🔴 갈래 T — 시험 8(judge.js EXPECT_S3_ROWS 와 같은 줄)
  termsFirst: key('K35-S3-5', 'S3', 'terms-first'),
  termsSlow: key('K35-S3-5', 'S3', 'terms-slow-doc'),
  relogin: key('K35-S3-6', 'S3', 'relogin-home'),
  loginDirect: key('K35-S3-6', 'S3', 'login-direct'),
  dialog: key('K35-S3-7', 'S3', 'device-dialog-20s'),
  owner: key('K35-S3-8', 'S3', 'owner-home'),
  owner503: key('K35-S3-8', 'S3', 'owner-503'),
  sales: key('K35-S3-9', 'S3', 'sales-home'),
  // 🔴 갈래 B2(D18 R-③ · D17 양성 대조) — judge.js EXPECT_S3_ROWS 와 같은 줄
  ownerJson: key('K35-S3-8', 'S3', 'owner-json'),
  // 🔴 HQA 보류 고침 · 물러남(⑪ · 작업지시서 §8-13 · PM 결재 E4 + 덧) — judge.js EXPECT_S3_ROWS 와 같은 줄
  termsSlowProg: key('K35-S3-5', 'S3', 'terms-slow-prog'),
  stopAfterLogin: key('K35-S3-10', 'S3', 'stop-after-login'),
  backRestore: key('K35-S3-10', 'S3', 'back-restore'),
  // DF-E-001-⑥ · ③ (12-25) — judge.js EXPECT_S3_ROWS 와 같은 줄
  companyPlan: key('K35-S3-11', 'S3', 'company-plan'),
  companyPlan503: key('K35-S3-11', 'S3', 'company-plan-503'),
  // DF-E-323-⑷ (12-25) — judge.js EXPECT_S3_ROWS 와 같은 줄
  termsGate: key('K35-S3-12', 'S3', 'terms-gate'),
  termsGateOpen: key('K35-S3-12', 'S3', 'terms-gate-open'),
  termsLogout: key('K35-S3-12', 'S3', 'terms-logout'),
  termsSaveFail: key('K35-S3-12', 'S3', 'terms-save-fail'),
  // 20261227 (⑬ · G-15) — judge.js EXPECT_S3_ROWS 와 같은 줄
  ownerItemBom: key('K35-S3-13', 'S3', 'owner-item-bom'),
  staffItemView: key('K35-S3-13', 'S3', 'staff-item-view'),
  staffItemUpdate: key('K35-S3-13', 'S3', 'staff-item-update'),
  // 20261229 (⑭ · 결함 10) — judge.js EXPECT_S3_ROWS 와 같은 줄
  staffNoPermission: key('K35-S3-14', 'S3', 'staff-no-permission'),
  staffEmployeesView: key('K35-S3-14', 'S3', 'staff-employees-view'),
};
const WHAT = {
  staffNoPermission: '권한 0 직원 · 대표 화면 주소 열 + 사원관리를 차례로 엶 → 열한 주소 모두 「이 화면을 볼 권한이 없습니다」 · 주소 그대로 · 왼쪽 메뉴 그대로 · 403 0 · 흰 띠 0',
  staffEmployeesView: '「인사」 조회만 켠 직원 · /employees → 사원 줄 1 이상 · 안내 글 0 · 대표 전용 단추 0 · 403 0 · 흰 띠 0',
  ownerItemBom: '대표 · /items → 상품 줄 · [BOM 보기] 보임 · 재고 알림 부름 1 이상 · 403 0 / /bom → 표 보임 · 권한 글 0 · 403 0',
  staffItemView: '「상품마스터」 조회만 켠 직원 · /items → 상품 줄 보임 · [BOM 보기] 0 · 재고 알림 부름 0 · 403 알림 0 / /bom → 권한 글 보임 · 「등록된 BOM이 없습니다」 0 · 목록 부름 0 · 403 0',
  staffItemUpdate: '「상품마스터」 수정만 켠 직원 · /items/{id} → 권한 글 · 목록으로 돌아감 · 저장 요청 0 · 상품 값 그대로 · 403 0',
  termsGate: '약관 미동의 직원 · 로그인된 채 첫 화면 주소 · 업무 주소 · /login 다시 열기 · 메신저 창 · 새로고침 → 다섯 길 다 약관 화면 · 본 화면 틀이 한 번도 안 그려짐 · 403 0 · 흰 띠 0',
  termsGateOpen: '약관 미동의 직원 · 약관 상태가 「확인 못 함」 / 답이 안 옴(시험 장치 가로챔 · 앱 손 0) → 둘 다 본 화면 틀이 열림 → 서버가 업무 요청을 미동의로 거절 → 약관 화면으로 한 번만 감(문서 이동 / → /terms 두 건)',
  termsLogout: '약관 화면에서 [로그아웃] → 서버 로그아웃 200 · 로그인 입력 화면 → 같은 직원 다시 로그인 → 다시 약관 화면',
  termsSaveFail: '동의 누름 · 연결 끊김 / 저장 500(시험 장치 가로챔) → 약관 화면 그대로 · 읽을 수 있는 글 · 「기록되었습니다」 0 · 체크 넷 남음 → 다시 누름 → 첫 화면 · 그 뒤 업무 주소가 바로 열림 · 동의한 뒤에는 상태가 「확인 못 함」이어도 본 화면에 그대로',
  // ⬛ [낡은 줄 · 고침 3] home: '새 직원 첫 로그인(로그인 응답 첫 로그인=참 · 약관 동의됨) → 첫 화면 / · 환영 화면(/welcome) 이동 0 · 본 화면 자리 잡음 · 흰 띠 0',
  // ⬛ [낡은 줄 · 고침 3] update: '새 직원 첫 로그인 + [최신버젼업데이트] 누름 → 수동 업데이트 화면(/data/update)으로 이동 · 환영 화면 이동 0 · 흰 띠 0',
  // 🔴 갈래 T — 대장 닫음 · 설계 G1 · G7 · G10 / G2 · G10 을 동작으로
  home: '권한 0 새 직원 첫 로그인(약관 동의됨) → 문서 이동 정확히 1건 /=200 · 본 화면 / · /welcome 0 · 흰 띠 0(+3초 · +10초) · 앱 표준오류 꼴 0 · 판매·재무 403 0 · 알림 글 예외 꼴 0 · 안내 한 장 보임 · 판매·재무 카드 0',
  update: '새 직원 첫 로그인 + [최신버젼업데이트] → 문서 이동 정확히 1건 /data/update=200 · 수동 업데이트 화면 자리 잡음 · /welcome 0 · 흰 띠 0(+3초 · +10초) · 앱 표준오류 꼴 0 · 알림 글 예외 꼴 0',
  termsFirst: '약관 미동의 직원 첫 로그인 → 문서 이동 정확히 1건 /terms=200 · 약관 화면 자리 잡음 · 흰 띠 0(+3초 · +10초) · 앱 표준오류 꼴 0 · 알림 글 예외 꼴 0',
  termsSlow: '약관 미동의 직원 로그인 · 로그인 누른 뒤 문서 요청만 20초 늦춤(시험 장치) → 끝 = 약관 화면 /terms · 문서 이동 정확히 1건 /terms=200(안전망이 앞 이동을 덮어쓰지 않음)',
  relogin: '기존 직원 재로그인(첫 로그인 지남 · 약관 동의됨) → 문서 이동 정확히 1건 /=200 · 본 화면 /',
  loginDirect: '로그인한 채 주소창에 /login 직접 → 본 화면 / 로 감(기존 동작 보존) · 마지막 문서 /=200',
  // 🔴 DF-E-382 (PL-206 · PL-247 · PM 결재 4 「창 0 기대」) — 옛 설명 줄은 아래 ⬛ 로 남김
  dialog: '새 기기 꼴 창 로그인 → 「기기 등록 안내」 창 0(10초 지켜봄) · 로그인 응답 새 기기=false · 문서 이동 정확히 1건 /=200 · 본 화면 / · 흰 띠 0 · 앱 표준오류 꼴 0 · 403 0 · 메인PC 확인 표 요청 0 (DF-E-382)',
  // ⬛ [낡은 줄 · DF-E-382] dialog: '새 기기 꼴 창 + [최신버젼업데이트] → 새 기기 알림 20초 열어 둠(그동안 알림 보임 · 문서 이동 0) → [확인] → 문서 이동 정확히 1건 /data/update=200 · 흰 띠 0 · 앱 표준오류 꼴 0',
  owner: '대표 화면 로그인 첫 화면 → 판매·재무 카드 전부 보임(큰 카드 · 보조 3) · 안내 한 장 0 · 흰 띠 0(+3초 · +10초) · 앱 표준오류 꼴 0 · 「권한 설정 필요」 안내는 기록만',
  owner503: '대표 첫 화면 다시 열기 · 대시보드 조회만 503(시험 장치 가로챔 · 앱 손 0) → 쉬운 알림 보임 · 흰 띠 0 · 경고 기록 [Dashboard.LoadDashboardAsync] 1 이상 · 앱 표준오류 꼴 0 · 알림 글 예외 꼴 0',
  // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] sales: '판매 역할 직원(사원 역할 sales_user · 시험 DB) 로그인 → 출입증 역할 sales_user · 판매·재무 카드 보임 · 판매·재무 403 0 · 안내 한 장 0',
  sales: '역할 User 그대로인 직원 + 「회계」 · 「수금」 조회 권한(시험 DB 두 줄) 로그인 → 판매·재무 카드 보임 · 판매·재무 403 0 · 안내 한 장 0 · 달력 「권한 없음」 0(G-6)',
  // 🔴 갈래 B2(D17) — 직원 4장면(home · update · dialog · sales) 판정에 「403 알림 0」 세 겹(ⓐ 403 응답 0 · ⓑ 처리기 경고 줄 0 · ⓒ 뜬 처리기 알림 0)을 더함 ·
  //   update 는 G2 고유 글(본문 h6 「최신 버전 확인/업데이트」 · 직원 경고 알림 1)도 더함(D18 R-④). 위 글은 그대로 두고 여기 덧붙여 적음(#1).
  ownerJson: '대표 첫 화면 다시 열기 · 대시보드 조회만 200 + JSON 아닌 본문(일반 catch) · 결재 대기만 403(양성 대조 · 시험 장치 가로챔 · 앱 손 0) → 쉬운 알림 보임 · 뜬 알림 전부 허용 목록 안 · 날 글 0 · 흰 띠 0 · 경고 기록 [Dashboard.LoadDashboardAsync] 1 이상 · 처리기 경고 줄 1 이상 · 처리기 알림 1 이상',
  // 🔴 HQA 보류 고침 · 물러남(⑪) — 고침2 설계 §7-2 · PM 결재 덧(terms-slow-doc 기록 → 판정)
  termsSlowProg: '약관 미동의 직원 로그인 · 문서 요청만 20초 늦춤(terms-slow-doc 과 같은 창) → 누름 +5초 표본에 진행 막대 보임 · 아이디 칸 0(다시 만들어진 화면이 30초 전엔 입력 칸으로 물러나지 않음)',
  stopAfterLogin: '약관 미동의 직원 로그인 · 첫 문서(/terms) 붙잡음 → 브라우저 중지(CDP Page.stopLoading = 중지 단추 · Esc) → 45초 → 진행 그림이 먼저 보였다가(20초 안 표본 20 이상 · 앞선 입력 칸 0) 30초 무렵(누름 +28초 이상 · 중지 +35초 이하) 물러남 → 끝 = /login 빈 로그인 입력 화면(막대 0 · 아이디 칸 있음 · 아이디 · 비밀번호 넣으면 「로그인」 단추 켜짐 · 누르지 않음) · 중지 뒤 새 문서 0(덮어쓰기 0)',
  backRestore: '기존 직원 로그인 → / 착지 → 뒤로 가기(복원 캐시 켠 브라우저 · 마지막 pageshow persisted=참 · 복원 뒤 문서 요청 0) → 45초 → 진행 그림이 먼저 보였다가(표본 1 이상 · 첫 표본이 입력 칸 아님) 30초 무렵(누름 +28초 이상 · 뒤로 가기 +35초 이하) 물러남 → 끝 = /login 빈 로그인 입력 화면(막대 0 · 아이디 칸 있음 · 아이디 · 비밀번호 넣으면 「로그인」 단추 켜짐 · 누르지 않음)',
  welcome: '로그인한 채 주소창에 /welcome 직접 → 「이 화면은 정식 판에서 열립니다」 안내 · 옛 환영 글 0 · 주소 그대로 · 흰 띠 0',
  // ⬛ [낡은 줄 · 고침 1] phone: '휴대폰 화면 크기 · 로그인 없이 /m/device-register(옛 QR 주소) → 「등록 없이 로그인」 안내 · 옛 등록 물음 0 · 옛 등록 요청 0 · 흰 띠 0',
  //   🔴 고침 2(런 46118135957 · 개발명세서 「고침 2」 ③) — 설계 §4 「안내 + [로그인]」 은 화면 손 0 이다. 그 화면은 기본 틀 MainLayout
  //   (MainLayout.razor:2 [Authorize] · :106 ~ :108 NotAuthorized → RedirectToLogin)을 써서 로그인 없으면 /login 으로 간다(main 과 같음).
  //   ⇒ 로그인 없음 = /login 착지 · 로그인한 휴대폰 = 안내 — 둘 다 잰다(키 그대로 · 약하게 하지 않음).
  // DF-E-001-③ (12-25 · PL-206) — 그 주소를 닫았다. 로그인한 휴대폰 = 처음 화면 / 로(기기 등록 안내 0).
  phone: '휴대폰 화면 크기 · /m/device-register(옛 QR 주소) — 로그인 없음 → /login 착지 · 로그인한 휴대폰 → 처음 화면 / · 두 번 다 기기 등록 안내 0 · 옛 등록 물음 0 · 옛 등록 요청 0 · 흰 띠 0',
  companyPlan: '대표 회사 정보 → 요금제 · 사용 가능 인원 = 계정 화면(/users) 값 · 「구독정보를 확인할 수 없습니다」 0 · 옛 기기 등록 글 0 · [접속기기 확인] 보임 · 흰 띠 0',
  companyPlan503: '대표 회사 정보 · 계정 한도 조회만 503(시험 장치 가로챔 · 앱 손 0) → 「구독정보를 확인할 수 없습니다」 보임 · 요금제 칸 0 · 흰 띠 0',
  // ⬛ [낡은 줄 · 12-25 주소 닫음] phone: '휴대폰 화면 크기 · /m/device-register(옛 QR 주소) — 로그인 없음 → /login 착지(MainLayout 문 · 화면 손 0) · 로그인한 휴대폰 → 「등록 없이 로그인」 안내 · 두 번 다 옛 등록 물음 0 · 옛 등록 요청 0 · 흰 띠 0',
  // ⬛ [낡은 줄 · DF-E-382 (PL-206 · PL-247 · 3-V V3-09)] gate: '기기 관문 · 메인PC 확인 길 그대로 — 새 직원 브라우저 세션으로 GET api/devices/gate-status · is-main-pc 둘 다 200',
  // ⬛ [낡은 줄 · DF-E-382 v2 CI ui-k35 S3-3 (12-21 런 50704466947)] gate: '기기 관문 닫힘 · 메인PC 확인 길 그대로 — 새 직원 브라우저 세션으로 GET api/devices/gate-status = 404(승인 라우트 [NonAction] · DF-E-382) · is-main-pc = 200',
  //   🔴 이 호스트는 API 가 화면(Blazor)도 같이 낸다(Program.cs:786 hasBlazor · :853 MapFallbackToFile("index.html")) → 라우트 없는 api 주소 = 404 가 아니라 폴백 index.html 200.
  //   ⇒ 「닫힘」 = 같은 세션의 **없는 주소 대조와 바이트까지 같은 응답** + 컨트롤러 JSON 0 + (404 또는 text/html 폴백). 액션이 살아 있으면 JSON 200 → 빨강.
  gate: '기기 관문 닫힘 · 메인PC 확인 길 그대로 — 새 직원 브라우저 세션으로 GET api/devices/gate-status = 없는 주소 대조(api/devices/k35-none-*)와 같은 응답(상태 · 형식 · 본문 해시 · 404 또는 SPA 폴백 index.html) · 컨트롤러 JSON 0(승인 라우트 [NonAction] · DF-E-382) · is-main-pc = 200',
  token: '닫힌 문 POST api/devices/mobile-token(대표 세션) → 처리기 도달 0(등록 토큰 표 · 기기 표 행 변화 0 · 처리기 글 0) · 상태 숫자 · 본문 꼴은 기록만',
  register: '닫힌 문 POST api/devices/mobile-register(대표 세션 · 시험 DB 에 심은 쓸 수 있는 토큰) → 처리기 도달 0(심은 토큰 안 쓰임 · 기기 표 행 변화 0 · 처리기 글 0) · 로그인 없는 호출 숫자도 기록만',
};

// ── 시험 DB(CI 컨테이너 · 127.0.0.1) — 장치 S2 에서 깐 mysql 클라이언트 · 비번은 환경으로만 넘김(인자 · 출력 0) ──
//   표 · 칸은 출하 DDL(installer/hitpan_db_clean.sql — users :4380 · device_register_tokens :3884 · tenant_devices :4050)에서 확인(#13).
const SAFE_ID = /^[A-Za-z0-9-]{1,64}$/;
const SAFE_HEX = /^[0-9a-f]{64}$/;
function idOk(v, what) {
  const s = String(v ?? '');
  if (!SAFE_ID.test(s)) throw new K.KitStepError(`${what} 꼴 이상(질의에 넣지 않음)`);
  return s;
}
function dbq(sqlText) {
  const dbEnv = { ...process.env, MYSQL_PWD: env.UI_DB_PASSWORD || env.DB_PASSWORD || '' };
  const args = ['-h', env.DB_HOST || '127.0.0.1', '-P', env.DB_PORT || '13306', '-u', env.DB_USER || 'root',
    '-N', '-B', '--default-character-set=utf8mb4', env.DB_NAME || 'hitpan_ui', '-e', sqlText];
  const run = spawnSync('mysql', args, { env: dbEnv, encoding: 'utf8', timeout: 30000 });
  if (run.error) throw new K.KitStepError(`시험 DB 질의 실행 실패 ${run.error.code || L.errorName(run.error)}`);
  if (run.status !== 0) throw new K.KitStepError(`시험 DB 질의 실패 exit=${run.status} · ${L.sanitize(String(run.stderr || '').trim(), 120)}`);
  return String(run.stdout || '').split(/\r?\n/).filter((x) => x.length > 0).map((x) => x.split('\t'));
}
function dbCount(sqlText) {
  const rows = dbq(sqlText);
  const n = rows.length > 0 ? Number(rows[rows.length - 1][0]) : NaN;
  if (!Number.isFinite(n)) throw new K.KitStepError('시험 DB 셈 결과 꼴 이상');
  return n;
}
function counts(tid) {
  const t = idOk(tid, '회사 번호');
  return {
    tokens: dbCount(`SELECT COUNT(*) FROM device_register_tokens WHERE tenant_id = '${t}';`),
    devices: dbCount(`SELECT COUNT(*) FROM tenant_devices WHERE tenant_id = '${t}';`),
  };
}
// 첫 로그인 상태 다시 만들기 — 서버 판정(AuthService: 마지막 로그인 칸이 비면 첫 로그인)과 같은 칸만 비운다.
function resetFirstLogin(st) {
  const uid = idOk(st.freshUid, '새 직원 번호');
  const t = idOk(st.tid, '회사 번호');
  const n = dbCount(`UPDATE users SET last_login_at = NULL WHERE user_id = '${uid}' AND tenant_id = '${t}'; SELECT ROW_COUNT();`);
  if (n !== 1) throw new K.KitStepError(`첫 로그인 상태 재현 — 바뀐 행 ${n}(1 이어야 함)`);
}

// 출입증 가운데 토막에서 클레임 하나(값은 찍지 않는다 · 질의에만 쓴다 · 쿨타임 몸과 같은 꼴)
function jwtClaim(token, name) {
  try {
    const mid = String(token || '').split('.')[1] || '';
    const json = Buffer.from(mid.replace(/-/g, '+').replace(/_/g, '/'), 'base64').toString('utf8');
    const v = JSON.parse(json)[name];
    return typeof v === 'string' && v ? v : null;
  } catch (e) {
    console.log(`K 닫힌문 출입증 클레임 읽기 실패 (${L.errorName(e)})`);
    return null;
  }
}

// 🔴 갈래 T — 출입증 역할 칸(「role」 · 글자 하나 또는 목록) 안에 그 역할이 있나(값은 찍지 않는다 · 참거짓만)
function jwtHasRole(token, roleName) {
  try {
    const mid = String(token || '').split('.')[1] || '';
    const j = JSON.parse(Buffer.from(mid.replace(/-/g, '+').replace(/_/g, '/'), 'base64').toString('utf8'));
    const v = j.role ?? j['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'];
    return Array.isArray(v) ? v.includes(roleName) : v === roleName;
  } catch (e) {
    console.log(`K 닫힌문 출입증 역할 읽기 실패 (${L.errorName(e)})`);
    return false;
  }
}

// 본문 꼴까지 남기는 요청(kit35.apiCall 은 JSON 아닌 본문을 버린다) — 같은 머리(기기 꼴 UA · 출입증 · 기기 번호)
async function rawCall(method, p, sess, body) {
  const headers = { 'Content-Type': 'application/json', 'User-Agent': API_UA };
  if (sess && sess.token) headers.Authorization = `Bearer ${sess.token}`;
  if (sess && sess.deviceId) headers['X-HitPan-Device-Id'] = sess.deviceId;
  const res = await fetch(`${K.BASE}${p}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  const text = await res.text();
  return {
    status: res.status,
    contentType: res.headers.get('content-type') || null,
    allow: res.headers.get('allow') || null,
    bodyLength: text.length,
    bodyHead: text ? L.sanitize(text.replace(/\s+/g, ' ').trim(), 60) : '',
    handlerWords: HANDLER_WORDS.filter((w) => text.includes(w)).length,
  };
}

// ── 줄 쓰기 ──
// ⬛ [낡은 몸 · 고침 2] function rec(st, name, res) {
// ⬛   K.recK(st.r, { key: KEY[name], what: WHAT[name], got: res.got, pass: res.pass, kind: 'TEST' });
// ⬛ }
// 🔴 고침 3 — res.known 이 참이고(장면이 알려진 꼴을 따로 계산 · 판정 식은 그대로) 그 키가 판정기 대장에 있으면
//   결과 칸 머리에 J.KNOWN_WHY + 대장 이름. 결과 칸은 L.rec 가 글자로 저장한다(객체는 JSON 글자) → 머리 글자를 붙여 글자로 넘긴다.
//   아니면 머리 없음 → 판정기가 종전대로 빨강.
function knownName(name) {
  const k = KEY[name];
  const w = J.KNOWN_DEFECT_ROWS.find((x) => x[0] === k.id && x[1] === k.g && x[2] === k.path && x[3] === k.browser);
  return w ? w[4] : null;
}
function rec(st, name, res) {
  const kn = res.pass === false && res.known === true ? knownName(name) : null;
  const got = kn ? `${J.KNOWN_WHY}${kn} · ${typeof res.got === 'string' ? res.got : JSON.stringify(res.got)}` : res.got;
  K.recK(st.r, { key: KEY[name], what: WHAT[name], got, pass: res.pass, kind: 'TEST' });
}
// 🔴 고침 3 — 알려진 꼴(장면 판정 식이 거짓일 때만 따로 계산 · W-S-03 자기 조건이 참일 때만 참)
//   첫 화면: 본 화면 · 주소 / · 이동 기록에 / · /welcome 이동 0 은 모두 참이고 흰 띠만 참(선행검증서 §2).
function homeKnown(s, navs, band) {
  return s.where === 'main' && s.path === HOME_PATH && navs.includes(HOME_PATH) && !navs.some(isWelcome) && band === true;
}
//   업데이트: /welcome 이동 0 · 문서 이동 기록에 /data/update 시도 있음(갈 곳 계산은 맞았다) · 실패 사유는
//   「/data/update 끊김(실패) 뒤 / 」 또는 흰 띠뿐(선행검증서 §1 · §2). 흰 띠 읽기 실패(null) = 꼴 아님.
// ⬛ [낡은 몸 · 고침 3] function updateKnown(navs, docNavs, band) {
// ⬛     if (navs.some(isWelcome)) return false;
// ⬛     const ui = docNavs.findIndex((d) => d.startsWith(`${UPDATE_PATH}=`));
// ⬛     if (ui < 0) return false;
// ⬛     if (band !== true && band !== false) return false;
// ⬛     const navOk = navs.includes(UPDATE_PATH);
// ⬛     const cutThenHome = !navOk && docNavs[ui].startsWith(`${UPDATE_PATH}=실패`)
// ⬛       && docNavs.slice(ui + 1).some((d) => d.startsWith(`${HOME_PATH}=`)) && navs.includes(HOME_PATH);
// ⬛     return (navOk || cutThenHome) && !(navOk && band === false);
// ⬛   }
// 🔴 고침 3-2(작업지시서 §9 P2-1) — 최종 착지 조건 추가(homeKnown 과 같은 결 · 장면 s 를 받음):
//   마지막 자리가 본 화면 `/` 또는 `/data/update` 일 때만 알려진 꼴. 끊김 뒤 `/login` · `/terms` 등에 앉으면 꼴 아님(반례 U7 · U8).
function updateKnown(s, navs, docNavs, band) {
  if (!s || s.where !== 'main' || (s.path !== HOME_PATH && s.path !== UPDATE_PATH)) return false;
  if (navs.some(isWelcome)) return false;
  const ui = docNavs.findIndex((d) => d.startsWith(`${UPDATE_PATH}=`));
  if (ui < 0) return false;
  if (band !== true && band !== false) return false;
  const navOk = navs.includes(UPDATE_PATH);
  const cutThenHome = !navOk && docNavs[ui].startsWith(`${UPDATE_PATH}=실패`)
    && docNavs.slice(ui + 1).some((d) => d.startsWith(`${HOME_PATH}=`)) && navs.includes(HOME_PATH);
  return (navOk || cutThenHome) && !(navOk && band === false);
}
function dev(st, name, step, e) {
  const why = e instanceof K.KitStepError ? L.sanitize(e.message, 200) : `예외 ${L.errorName(e)}`;
  console.log(`K 닫힌문 ${name} 단언 전 실패 — 단계=${step.now} · ${why}`);
  if (!K.isWritten(st.r, KEY[name])) {
    K.recK(st.r, { key: KEY[name], what: WHAT[name], got: `단언 전 실패 — 단계=${step.now} · ${why}`, pass: false, kind: 'DEVICE', err: e instanceof K.KitStepError ? null : e });
  }
}

// ── API 세션(연 것은 st.apiSess 에 적어 끝에 반드시 놓는다) ──
async function apiOpen(st, who, loginId, password) {
  const s = await K.apiLogin(who, loginId, password);
  st.apiSess.push(s);
  return s;
}
async function apiClose(st, s) {
  const i = st.apiSess.indexOf(s);
  if (i < 0) return;
  st.apiSess.splice(i, 1);
  const lo = await K.apiLogout(s);
  console.log(`K 닫힌문 API 로그아웃 ${lo.got}`);
  if (!lo.ok) st.logoutFail += 1;
}

// ── 준비: 새 직원 만들기(대표 · 화면과 같은 POST api/users) · 약관 미리 동의 ──
async function prep(st) {
  const step = { now: '대표 API 로그인' };
  const p = await apiOpen(st, 'PARENT', ID.parent, PW.parent);
  try {
    st.tid = idOk(jwtClaim(p.token, 'tenant_id'), '회사 번호');
    st.parentUid = idOk(jwtClaim(p.token, 'user_id'), '대표 번호');
    step.now = '새 직원 만들기';
    st.freshPw = `Ui#${crypto.randomBytes(16).toString('hex')}`;
    L.maskAndRegister('PW_S3_FRESH', st.freshPw);
    const res = await K.apiCall('POST', '/api/users', {
      sess: p,
      body: { email: ID.fresh, password: st.freshPw, userName: FRESH_NAME, empName: FRESH_NAME, role: 'User', confirmDifferentPerson: true },
    });
    if (res.status !== 201 && res.status !== 200) {
      const j = res.json || {};
      throw new K.KitStepError(`새 직원 만들기 status=${res.status} code=${L.sanitize(String(j.code || j.message || ''), 80)}`);
    }
    await prepItem(st, p); // 20261227 (⑬ · G-15)
  } finally {
    await apiClose(st, p);
  }
  step.now = '새 직원 API 로그인 · 약관 동의';
  const f = await apiOpen(st, 'S3FRESH', ID.fresh, st.freshPw);
  try {
    st.freshUid = idOk(jwtClaim(f.token, 'user_id'), '새 직원 번호');
    const ag = await K.apiCall('POST', '/api/auth/terms/agree', {
      sess: f,
      body: { agreeService: true, agreePrivacy: true, agreeSubscription: true, agreeDataOwnership: true, agreeMarketing: false, termsVersion: 'v2.1.0' },
    });
    if (ag.status < 200 || ag.status >= 300) throw new K.KitStepError(`새 직원 약관 동의 status=${ag.status}`);
  } finally {
    await apiClose(st, f);
  }
}

// 20261227 (⑬ · G-15) — 상품 하나(대표 · 화면과 같은 POST api/items). 실패해도 다른 장면은 그대로 돌고 이 묶음 세 키만 장치 거짓.
async function prepItem(st, p) {
  try {
    const res = await K.apiCall('POST', '/api/items', {
      sess: p,
      body: { itemName: ITEM_NAME, itemType: 'product', unit: 'EA', salePrice: ITEM_PRICE, purchasePrice: 0, standardPrice: 0, taxType: 'taxable', isActive: true },
    });
    if (res.status !== 201 && res.status !== 200) throw new K.KitStepError(`상품 만들기 status=${res.status}`);
    st.itemId = idOk(res.json && (res.json.id ?? res.json.Id), '상품 번호');
  } catch (e) {
    st.itemWhy = e instanceof K.KitStepError ? L.sanitize(e.message, 120) : `예외 ${L.errorName(e)}`;
    console.log(`K 닫힌문 시험 상품 준비 실패 — ${st.itemWhy}`);
  }
}

// 🔴 갈래 T — 약관 미동의 직원 만들기(준비 prep 과 같은 길 · 약관 동의만 건너뜀 · 측정 M T1 에서 만듦 실측). 실패는 약관 두 장면만 장치 거짓.
async function prepTerms(st) {
  const p = await apiOpen(st, 'PARENT', ID.parent, PW.parent);
  try {
    st.termsPw = `Ui#${crypto.randomBytes(16).toString('hex')}`;
    L.maskAndRegister('PW_S3_TERMS', st.termsPw);
    const res = await K.apiCall('POST', '/api/users', {
      sess: p,
      body: { email: TERMS_ID, password: st.termsPw, userName: TERMS_NAME, empName: TERMS_NAME, role: 'User', confirmDifferentPerson: true },
    });
    if (res.status !== 201 && res.status !== 200) {
      const j = res.json || {};
      throw new K.KitStepError(`못 만듦 — 약관 미동의 직원 만들기 status=${res.status} code=${L.sanitize(String(j.code || j.message || ''), 80)}`);
    }
  } finally {
    await apiClose(st, p);
  }
}
// 🔴 main 합침 뒤 계정 자리(작업지시서 §8-12 (가) 「만든 몸이 치운다」) — 준비 직원(prep)을 쓰는 장면이 다 끝난 뒤,
//   사원·계정 관리 화면 [사용 안 함](Users.razor → AccountSeatApi.SuspendAsync)과 같은 POST /api/users/{id}/suspend 로 그 계정을 끈다
//   (UserService.SuspendAsync = is_active 0 · 출입증 끊기 ⇒ 계정 한도 셈 `is_active = 1 AND is_deleted = 0` 에서 빠짐 · AccountSeatGuard).
//   까닭: 한도 바닥 5 · 쿨타임 시드가 자식 「다」 를 더해 활성 4 → prep 5번째 → 약관 미동의 직원 6번째 = 409 account_seat_full.
//   실패(2xx 아님 · 예외)는 조용히 넘기지 않는다 — K.KitStepError 를 던져 부르는 자리가 약관 두 장면을 장치 거짓(치우기 실패)으로 적는다.
//   prep 이 계정을 만들기 전에 섰으면(번호 없음) 치울 것이 없다 — 한 줄 남기고 넘어간다(자리가 정말 모자라면 prepTerms 의 409 가 장치 거짓으로 드러남).
async function releasePrep(st) {
  if (!st.freshUid) {
    console.log(`K 닫힌문 준비 직원 치우기 건너뜀 — 만든 계정 번호 없음(준비 ${st.prepOk ? '통과' : `실패 · ${st.prepWhy}`})`);
    return;
  }
  const uid = idOk(st.freshUid, '새 직원 번호');
  const p = await apiOpen(st, 'PARENT', ID.parent, PW.parent);
  try {
    const res = await K.apiCall('POST', `/api/users/${encodeURIComponent(uid)}/suspend`, { sess: p });
    if (res.status < 200 || res.status >= 300) {
      const j = res.json || {};
      throw new K.KitStepError(`치우기 실패 — 준비 직원 사용 안 함 status=${res.status} code=${L.sanitize(String(j.code || j.message || ''), 80)}`);
    }
    console.log(`K 닫힌문 준비 직원 사용 안 함(자리 돌려줌) status=${res.status}`);
  } finally {
    await apiClose(st, p);
  }
}
// 🔴 갈래 T — G12 판매 역할 직원: 새 직원의 사원 역할 칸만 sales_user 로(시험 DB · CI 컨테이너 · 실물 0).
//   출입증 역할 = 사원 역할 칸(Application AuthService 출입증 만들기 · employees.role) · 칸은 출하 DDL employees `role` varchar(30)(#13).
//   제품이 만드는 꼴과 같은 값(EmployeeService 사원 등록 기본 역할 sales_user). /api/users 는 역할을 User · Manager 등 enum 으로만 받아 이 값을 못 만든다.
//   계정 하나를 더 만들지 않는다(계정 한도) — 새 직원 장면이 다 끝난 뒤 마지막에 부른다.
// ⬛ [낡은 몸 · 20261225 갈래 B ⑫] 역할을 바꾸면 카드가 보이던 때의 장치 — 이제 카드는 권한으로 보인다. 역할은 손대지 않고 권한 두 줄만 켠다.
// ⬛ function setSalesRole(st) {
// ⬛   const uid = idOk(st.freshUid, '새 직원 번호');
// ⬛   const t = idOk(st.tid, '회사 번호');
// ⬛   const n = dbCount(`UPDATE employees SET role = '${SALES_ROLE}' WHERE user_id = '${uid}' AND tenant_id = '${t}'; SELECT ROW_COUNT();`);
// ⬛   if (n !== 1) throw new K.KitStepError(`못 만듦 — 판매 역할 바꿈 바뀐 행 ${n}(1 이어야 함)`);
// ⬛ }
// 🔴 20261225 갈래 B(⑫) — 새 직원에게 「회계」 · 「수금」 조회만 켠다(시험 DB · user_permissions 칸은 G13 과 같은 확인 #13).
function grantCards(st) {
  const uid = idOk(st.freshUid, '새 직원 번호');
  const t = idOk(st.tid, '회사 번호');
  const menus = CARD_MENUS.map((m) => `'${m}'`).join(', ');
  const before = dbCount(`SELECT COUNT(*) FROM user_permissions WHERE tenant_id = '${t}' AND user_id = '${uid}' AND menu_code IN (${menus});`);
  if (before !== 0) throw new K.KitStepError(`못 만듦 — 회계 · 수금 권한 행이 이미 ${before}개(0 이어야 함)`);
  const rows = CARD_MENUS.map((m) => `(UUID(), '${t}', '${uid}', '${m}', 1)`).join(', ');
  const n = dbCount(`INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view) VALUES ${rows}; SELECT ROW_COUNT();`);
  if (n !== CARD_MENUS.length) throw new K.KitStepError(`못 만듦 — 권한 넣은 행 ${n}(${CARD_MENUS.length} 이어야 함)`);
}
// 켠 두 줄을 지운다(뒤 장면 영향 0 · 실패해도 판정 손 0 — 기록 줄만)
function revokeCards(st) {
  try {
    const uid = idOk(st.freshUid, '새 직원 번호');
    const t = idOk(st.tid, '회사 번호');
    const menus = CARD_MENUS.map((m) => `'${m}'`).join(', ');
    const n = dbCount(`DELETE FROM user_permissions WHERE tenant_id = '${t}' AND user_id = '${uid}' AND menu_code IN (${menus}); SELECT ROW_COUNT();`);
    console.log(`K 닫힌문 장면 sales-home 권한 행 지움 ${n}`);
  } catch (e) {
    console.log(`K 닫힌문 권한 행 지우기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 120) : L.errorName(e)}`);
  }
}

// ── 브라우저 한 벌(컨텍스트) — 외부 끊음 · 토큰 가림 · 막기/녹음기 초기 스크립트(앞 몸과 같은 꼴) ──
async function openCtx(st, who, extra = {}) {
  const tally = { continue: 0, abort: 0 };
  const context = await st.br.newContext({ baseURL: K.BASE, ...extra });
  await K.blockExternal(context, st.r, tally);
  const tok = { access: null, deviceId: null, masked: 0 };
  K.watchTokens(context, tok);
  await context.addInitScript(K.INIT_SCRIPT);
  // 🔴 갈래 B2(D17 ⓒ) — 뜬 적 있는 알림 글 모으기(문서마다 · 제품 손 0)
  await context.addInitScript(SNACK_SEEN_INIT);
  const kb = {
    browser: BROWSER, who, context, page: null, tok, tally, closed: false,
    br: { seen: 0, closed: 0, errs: 0, lastErr: null }, consoleLines: 0, consoleBuf: [],
    navs: [], login: { seen: 0, redirect: null, terms: null, deviceNew: null, status: null, err: null }, oldReq: 0,
    // 🔴 고침 2 — 실패 때 got 에 싣는 진단(값 · 토큰 · 그림 0 · 주소는 쿼리 뗀 경로만 · 글자는 싣는 그 시점 소독)
    dx: { fails: [], failCount: 0, docs: [], unhandled: [] },
  };
  K.watchConsole(context, kb);
  st.kbs.push(kb);
  kb.page = await context.newPage();
  const page = kb.page;
  page.on('framenavigated', (fr) => {
    if (fr !== page.mainFrame()) return;
    const p = K.pathOf(fr.url()).split('?')[0];
    if (kb.navs.length < 40) kb.navs.push(p);
  });
  // 로그인 응답 — 참거짓 칸 둘만 읽는다(토큰은 watchTokens 가 가림 · 여기서 찍지 않음)
  page.on('response', async (res) => {
    if (!/\/api\/auth\/login(\?|$)/i.test(res.url()) || res.request().method() !== 'POST') return;
    try {
      const j = await res.json();
      kb.login.status = res.status();
      kb.login.redirect = !!(j && (j.redirectToWelcome ?? j.RedirectToWelcome));
      kb.login.terms = !!(j && (j.requiresTermsConsent ?? j.RequiresTermsConsent));
      // 🔴 고침 2 ② — 새 기기 알림 창(Login.razor :427 ~ :445)이 뜨는 로그인인가(참거짓만)
      kb.login.deviceNew = !!(j && (j.deviceNewlyRegistered ?? j.DeviceNewlyRegistered));
      kb.login.seen += 1;
    } catch (e) {
      kb.login.err = L.errorName(e);
    }
  });
  page.on('request', (req) => {
    if (/\/api\/devices\/mobile-(register|token)(\?|$)/i.test(req.url())) kb.oldReq += 1;
    // 🔴 고침 2 ② — 주 프레임 문서 이동 요청(경로만 · 끝 = 완료 상태 / 실패 사유). 서비스 워커 요청은 frame() 이 던진다 → 센 것 아님.
    let mainDoc = false;
    try {
      mainDoc = req.isNavigationRequest() && req.frame() === page.mainFrame();
    } catch (e) {
      mainDoc = false;
    }
    if (mainDoc && kb.dx.docs.length < 12) kb.dx.docs.push({ req, path: pathOnly(req.url()), end: '대기' });
  });
  page.on('requestfinished', (req) => {
    const x = kb.dx.docs.find((d) => d.req === req);
    if (!x) return;
    req.response().then((r) => { x.end = r ? String(r.status()) : '응답 없음'; }, (e) => { x.end = `응답 읽기 실패 ${L.errorName(e)}`; });
  });
  page.on('requestfailed', (req) => {
    const x = kb.dx.docs.find((d) => d.req === req);
    if (!x) return;
    const f = req.failure();
    x.end = `실패 ${L.sanitize(f && f.errorText ? f.errorText : '-', 40)}`;
  });
  // 🔴 고침 2 ① — 4xx · 5xx 응답(방법 · 쿼리 뗀 경로 · 숫자). 외부 차단(ERR_BLOCKED_BY_CLIENT)은 응답이 아니라 여기 안 옴.
  page.on('response', (res) => {
    const s = res.status();
    if (s < 400) return;
    kb.dx.failCount += 1;
    if (kb.dx.fails.length < 15) kb.dx.fails.push(`${s} ${res.request().method()} ${pathOnly(res.url())}`);
  });
  // 🔴 고침 2 ① — 흰 띠를 띄우는 Blazor 처리 안 된 예외 글(kit35.watchConsole 은 20줄 상한이라 런 46118135957 에서 잘렸다).
  //   원문은 메모리에만 · got 에 실을 때 K.consoleLine(등록 목록 소독 + 제어문자)으로 다시 거른다.
  page.on('console', (msg) => {
    if (msg.type() !== 'error' || kb.dx.unhandled.length >= 6) return;
    const t = String(msg.text());
    if (/unhandled|crit:|exception/i.test(t)) kb.dx.unhandled.push(t);
  });
  page.on('pageerror', (e) => {
    if (kb.dx.unhandled.length < 6) kb.dx.unhandled.push(`화면 예외 ${L.errorName(e)}`);
  });
  // 🔴 갈래 T — 판정 재료(수만 · 글 원문은 안 쌓음 · 403 은 방법 + 쿼리 뗀 경로만). 로그인 누름 · 다시 열기 때 gtReset 으로 비운다.
  gtReset(kb);
  page.on('console', (msg) => {
    const t = String(msg.text());
    // 앱 표준오류 꼴(Console.Error.WriteLine 은 「[부품.자리]」 로 시작 · 흰 띠를 켬 — 설계 §7-1-2) · 브라우저 자원 오류(Failed to load …)는 셈 밖
    if (msg.type() === 'error' && t.trimStart().startsWith('[')) kb.gt.appErr += 1;
    // ILogger 경고(WebAssemblyConsoleLogger → console.warn) 중 대시보드 조회 자리(G11 흔적)
    if (msg.type() === 'warning' && t.includes(DASH_WARN_TAG)) kb.gt.warnDash += 1;
    // 🔴 갈래 B2(D17 ⓑ) — 처리기 평소 403 갈래 경고 줄(알림 바로 앞 줄) · 일반 catch 표(경고 글 안 JsonException · 기록 겸 판정 보조)
    if (msg.type() === 'warning' && t.includes(H403_TAG)) kb.gt.h403 += 1;
    if (msg.type() === 'warning' && t.includes(DASH_WARN_TAG) && t.includes('JsonException')) kb.gt.warnJson += 1;
  });
  page.on('request', (req) => {
    if (SALES_FIN_PATHS.includes(pathOnly(req.url()))) kb.gt.sfReq += 1;
    // 🔴 B2 고침 1 ①(N1) — 메인PC 확인 표 요청 수(대표 왕복이 실제로 도는지 · 직원은 0) · ⑦(N7) 결재 대기 부름 수(G13 기록)
    if (req.method() === 'POST' && pathOnly(req.url()) === MAINPC_CHALLENGE_PATH) kb.gt.mcReq += 1;
    if (req.method() === 'GET' && pathOnly(req.url()) === APPROVAL_PENDING_PATH) kb.gt.pendReq += 1;
  });
  page.on('response', (res) => {
    if (res.status() !== 403) return;
    const p = pathOnly(res.url());
    if (SALES_FIN_PATHS.includes(p)) kb.gt.sf403 += 1;
    if (kb.gt.f403.length < 20) kb.gt.f403.push(`${res.request().method()} ${p}`);
    kb.gt.f403n += 1; // 🔴 갈래 B2(D17 ⓐ) — 수 전체(목록 20 상한과 별개)
    if (p === APPROVAL_PENDING_PATH) kb.gt.pend403 += 1; // 🔴 B2 고침 1 ⑦(G13 기록)
  });
  return kb;
}
// 🔴 갈래 T — 판정 재료 비우기
function gtReset(kb) {
  // ⬛ [낡은 줄 · 갈래 B2 이전] kb.gt = { appErr: 0, warnDash: 0, sfReq: 0, sf403: 0, f403: [] };
  // ⬛ [낡은 줄 · B2 고침 1 이전] kb.gt = { appErr: 0, warnDash: 0, sfReq: 0, sf403: 0, f403: [], f403n: 0, h403: 0, warnJson: 0 };
  // 🔴 B2 고침 1 ①(mcReq · 메인PC 확인 표 요청) · ⑦(pendReq · pend403 · 결재 대기 부름 · 그 403)
  kb.gt = { appErr: 0, warnDash: 0, sfReq: 0, sf403: 0, f403: [], f403n: 0, h403: 0, warnJson: 0, mcReq: 0, pendReq: 0, pend403: 0 };
}
// 🔴 갈래 B2(D17 ⓒ) — 이 문서에서 뜬 적 있는 알림 글(초기 스크립트가 모은 것 · 원문은 메모리에만 · 찍을 때 snackShow 로 소독)
async function seenSnacks(page) {
  return K.withTimeout(page.evaluate(() => ({
    list: Array.isArray(window.__hpSnackSeen) ? window.__hpSnackSeen.map((x) => ({ t: String(x.t), c: String(x.c) })) : null,
    err: Number(window.__hpSnackSeenErr || 0),
  })), K.EVAL_MS, '뜬 알림 읽기').catch((e) => {
    console.log(`K 닫힌문 뜬 알림 읽기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 80) : L.errorName(e)}`);
    return { list: null, err: null };
  });
}
// 뜬 알림 셈(순수 · 자체시험 K-C29b) — 목록을 못 읽으면 셈 칸 null(판정 거짓 쪽)
function snackTally(seen) {
  const list = seen && Array.isArray(seen.list) ? seen.list : null;
  if (!list) return { seenSnacks: [], forbidSeen: null, failSnackErr: null, outsideAllow: null, seenErr: seen ? seen.err : null };
  const texts = list.map((x) => x.t);
  return {
    seenSnacks: texts,
    forbidSeen: texts.filter((t) => t.includes(FORBID_TEXT)).length,
    // 일반 catch 표(알림 색 Error — HttpRequestException catch 는 Warning)
    failSnackErr: list.filter((x) => x.t.includes(DASH_FAIL_TEXT) && /error/i.test(x.c)).length,
    outsideAllow: texts.filter((t) => !t.includes(DASH_FAIL_TEXT) && !t.includes(FORBID_TEXT)).length,
    seenErr: seen.err,
  };
}
// 쿼리 · 조각을 뗀 경로(토큰 · 열쇠 꼴 값이 쿼리로 실려도 got 에 안 들어감)
function pathOnly(u) {
  try {
    return new URL(u).pathname;
  } catch (e) {
    return `(주소 해석 실패 ${L.errorName(e)})`;
  }
}
// 실패 때만 got 에 싣는 진단 묶음(그림 · 비번 · 토큰 0)
function diag(kb, extra = {}) {
  return {
    deviceNew: kb.login.deviceNew,
    docNavs: kb.dx.docs.map((d) => `${d.path}=${d.end}`),
    fails4xx5xx: kb.dx.failCount,
    fails: [...kb.dx.fails],
    unhandled: kb.dx.unhandled.map((t) => K.consoleLine(t, 200)),
    ...extra,
  };
}
async function closeKb(st, kb) {
  if (kb.closed) return;
  kb.closed = true;
  K.flushConsole(kb);
  if (kb.tok.access) {
    const lo = await K.apiLogout({ who: kb.who, token: kb.tok.access, deviceId: kb.tok.deviceId });
    console.log(`K 닫힌문 ${kb.who} 로그아웃 ${lo.got}`);
    if (!lo.ok) st.logoutFail += 1;
  }
  // 🔴 DF-E-382 v2 [4] 반려(12-21) — 저장소 출입증을 거절해 출입증이 없으면 로그아웃을 못 해 세션이 남는다 → 초록 0 · 로그아웃 실패 1(값 출력 0 · 자체시험 K-C382c)
  if (!kb.tok.access && kb.tok.storeRejected) {
    st.logoutFail += 1;
    console.log(`K 닫힌문 ${kb.who} 로그아웃 못 함 — 저장소 출입증 거절(${kb.tok.storeRejected}) · 세션 안 닫힘 = 로그아웃 실패 1(값 출력 0)`);
  }
  await kb.context.close().catch((e) => console.log(`K 닫힌문 컨텍스트 닫기 실패 ${L.errorName(e)}`));
}
// 흰 띠(화면 아래 오류 띠 #blazor-error-ui) 보임 여부
// 🆕 DF-E-382 v2 CI S3-3 (12-21) — 원문 꼴 GET. 상태 · 형식(content-type 앞 토막) · 본문 해시 · JSON 여부만 남긴다(본문 출력 0).
//   apiCall 과 같은 머리(User-Agent · Bearer · 기기 번호)를 써 같은 세션으로 읽힌다.
async function rawGet(p, sess) {
  const headers = { 'User-Agent': K.UA };
  if (sess && sess.token) headers.Authorization = `Bearer ${sess.token}`;
  if (sess && sess.deviceId) headers['X-HitPan-Device-Id'] = sess.deviceId;
  const res = await fetch(`${K.BASE}${p}`, { method: 'GET', headers });
  const text = await res.text();
  const ctype = (res.headers.get('content-type') || '').split(';')[0].trim().toLowerCase();
  let isJson = false;
  try {
    if (text) {
      JSON.parse(text);
      isJson = true;
    }
  } catch (e) {
    isJson = false; // JSON 아님 = 판정 재료(폴백 HTML · 빈 본문) — 오류 아님 · 이름만 기록
    console.log(`원문 꼴 GET 본문 JSON 아님 (${L.errorName(e)})`);
  }
  return { status: res.status, ctype, isJson, sha: crypto.createHash('sha256').update(text).digest('hex') };
}

async function errBand(page) {
  return page.evaluate(() => {
    const e = document.getElementById('blazor-error-ui');
    return !!e && getComputedStyle(e).display !== 'none';
  }).catch((e) => {
    console.log(`K 닫힌문 흰 띠 읽기 실패 ${L.errorName(e)}`);
    return null;
  });
}
async function seen(page, text, ms = TEXT_MS) {
  return page.getByText(text, { exact: false }).first().waitFor({ state: 'visible', timeout: ms }).then(() => true, () => false);
}
const isWelcome = (p) => String(p || '').toLowerCase().replace(/\/+$/, '') === WELCOME_PATH;

// ── 🔴 갈래 T 판정 — 순수 함수(자체시험 K-C28a 가 참 · 거짓 반례로 부른다 · 화면 · 브라우저 0) ──
//   o = 장면이 모은 재료(값 · 토큰 0). docs = 「경로=끝」 글자 목록(로그인 누름 뒤 주 프레임 문서 요청 · 끝 = 상태 숫자 / 실패 사유).
const oneDoc = (docs, p) => Array.isArray(docs) && docs.length === 1 && docs[0] === `${p}=200`;
const snackBadCount = (snacks) => (Array.isArray(snacks) ? snacks : []).filter((t) => SNACK_BAD.test(String(t))).length;
const bandsOff = (o) => o.band3 === false && o.band10 === false;
// G10 — 흰 띠 +3초 · +10초 둘 다 0 · 앱 표준오류 꼴 0 · 보이는 알림 글에 날 예외 꼴 0
const cleanScreen = (o) => bandsOff(o) && o.appErr === 0 && snackBadCount(o.snacks) === 0;
const navsOk = (o) => Array.isArray(o.navs) && !o.navs.some(isWelcome);
// 🔴 갈래 B2(D17 · 설계 §7-2-3) — 「보이는 403 알림 0」 세 겹: ⓐ 403 응답 0 · ⓑ 처리기 경고 줄 0 · ⓒ 뜬 처리기 알림 0(못 읽으면 null = 거짓)
// ⬛ [낡은 줄 · B2 고침 1 이전] const no403 = (o) => o.f403n === 0 && o.h403 === 0 && o.forbidSeen === 0;
// 🔴 B2 고침 1 ②(3V P2-1 · N2) — 뜬 알림 보기 실패(관찰자 던짐 · 50 상한 넘침)가 1 이라도 있으면 「못 봄」 = 거짓(0 봄으로 세지 않음)
const no403 = (o) => o.f403n === 0 && o.h403 === 0 && o.forbidSeen === 0 && o.seenErr === 0;
// 🔴 B2 고침 1 ①(N1) — 직원은 메인PC 확인 표 요청 0(서버 403 과 독립인 직접 셈) · 대표는 1 이상(owner 판정)
const noMc = (o) => o.mcReq === 0;
const JUDGE = Object.freeze({
  // DF-E-001-⑥ · ③ (12-25 · 첫 바퀴 설계 §5 ⑤ · §6 ⑤) — 값을 못 읽은 칸(null)끼리 같다고 통과시키지 않는다
  companyPlan: (o) => typeof o.tier === 'string' && o.tier.length > 0 && Number.isInteger(o.limit) && o.plan === o.tier && o.seats === o.limit
    && o.fallback === 0 && o.oldText === 0 && o.deviceBtn === true && o.band === false,
  companyPlan503: (o) => o.routeHits >= 1 && o.fallback === 1 && o.plan === null && o.seats === null && o.band === false,
  phoneSigned: (o) => o.path === HOME_PATH && o.notice === 0 && o.oldAsk === 0 && o.oldRequests === 0 && o.errBand === false,
  // DF-E-323-⑷ (12-25 · 첫 바퀴 설계 §4 ⑤) — 끝 자리만 재면 깜빡임을 못 잡는다. 감시가 산 문서에서 「틀이 그려진 적 0」 을 같이 잰다
  termsGate: (o) => Array.isArray(o.ways) && o.ways.length === GATE_WAYS && o.ways.every((w) => w.where === 'terms' && w.path === TERMS_PATH
    && w.watch >= 1 && w.shell === 0 && w.f403n === 0 && w.band === false),
  // 열리되(틀 그려짐), 서버가 미동의로 거절하면 약관 화면으로 간다. 문서 이동이 정확히 두 건 = 두 화면을 오가지 않음
  termsGateOpen: (o) => [o.unknown, o.hang].every((w) => !!w && w.hits >= 1 && w.shell >= 1 && w.f403n >= 1 && w.where === 'terms' && w.path === TERMS_PATH
    && Array.isArray(w.docs) && w.docs.join() === `${HOME_PATH}=200,${TERMS_PATH}=200`)
    && o.hang.waitedMs >= GATE_WAIT_MIN_MS,
  termsLogout: (o) => o.status === 200 && o.path === LOGIN_PATH && o.form === true && o.band === false
    && !!o.again && o.again.terms === true && o.again.where === 'terms' && o.again.path === TERMS_PATH,
  // DF-E-323-⑷ — 실패 둘 다: 그 자리 · 글 보임 · 개발 흔적 0 · 성공 글 0 · 체크 넷 그대로 · 단추 켜짐 / 다시 누름: 첫 화면 문서 1건 · 틀 그려짐(감시가 살아 있다는 대조)
  termsSaveFail: (o) => [o.cut, o.s500].every((w) => !!w && w.hits >= 1 && w.path === TERMS_PATH && w.said === true && w.raw === 0 && w.saved === 0
    && w.checked === 4 && w.btnOn === true) && !!o.retry && o.retry.where === 'main' && oneDoc(o.retry.docs, HOME_PATH) && o.retry.shell >= 1
    && !!o.after && o.after.where === 'main' && o.after.path === BIZ_PATH
    && !!o.stay && o.stay.hits >= 1 && o.stay.where === 'main' && oneDoc(o.stay.docs, HOME_PATH),
  // G1 · G7 · G10
  // ⬛ [낡은 줄 · 갈래 B2 이전] home: (o) => o.where === 'main' && o.path === HOME_PATH && oneDoc(o.docs, HOME_PATH) && navsOk(o) && cleanScreen(o)
  // ⬛ [낡은 줄 · 갈래 B2 이전]   && o.sf403 === 0 && o.notice === true && o.hero === 0,
  // ⬛ [낡은 줄 · B2 고침 1 이전] home: (o) => o.where === 'main' && o.path === HOME_PATH && oneDoc(o.docs, HOME_PATH) && navsOk(o) && cleanScreen(o)
  // ⬛ [낡은 줄 · B2 고침 1 이전]   && o.sf403 === 0 && o.notice === true && o.hero === 0 && no403(o),
  //   🔴 B2 고침 1 ①(N1) — 직원 메인PC 확인 표 요청 0
  home: (o) => o.where === 'main' && o.path === HOME_PATH && oneDoc(o.docs, HOME_PATH) && navsOk(o) && cleanScreen(o)
    && o.sf403 === 0 && o.notice === true && o.hero === 0 && no403(o) && noMc(o),
  // G2 · G10
  // ⬛ [낡은 줄 · 갈래 B2 이전] update: (o) => o.where === 'main' && o.path === UPDATE_PATH && oneDoc(o.docs, UPDATE_PATH) && navsOk(o) && cleanScreen(o),
  //   🔴 갈래 B2(D18 R-④) — G2 화면 고유 글(본문 h6 · 직원 경고 알림 1) · (D17) 403 알림 0
  // ⬛ [낡은 줄 · B2 고침 1 이전] update: (o) => o.where === 'main' && o.path === UPDATE_PATH && oneDoc(o.docs, UPDATE_PATH) && navsOk(o) && cleanScreen(o)
  // ⬛ [낡은 줄 · B2 고침 1 이전]   && o.updTitle === true && o.updWarn >= 1 && no403(o),
  //   🔴 B2 고침 1 ①(N1) — 직원 메인PC 확인 표 요청 0
  update: (o) => o.where === 'main' && o.path === UPDATE_PATH && oneDoc(o.docs, UPDATE_PATH) && navsOk(o) && cleanScreen(o)
    && o.updTitle === true && o.updWarn >= 1 && no403(o) && noMc(o),
  // G3 · G10(§7-1-6 약관 화면 흰 띠 0)
  termsFirst: (o) => o.where === 'terms' && o.path === TERMS_PATH && oneDoc(o.docs, TERMS_PATH) && cleanScreen(o),
  // §8-3 3V-P2 장면 G 줄 — 늦춤이 실제로 걸렸고(1 이상) 끝 = /terms · 문서 이동 1건
  termsSlow: (o) => o.slowHits >= 1 && o.where === 'terms' && o.path === TERMS_PATH && oneDoc(o.docs, TERMS_PATH),
  // G4
  // ⬛ [낡은 줄 · B2 고침 1 이전] relogin: (o) => o.where === 'main' && o.path === HOME_PATH && oneDoc(o.docs, HOME_PATH),
  //   🔴 B2 고침 1 ④(3V P2-3 · N4) — 매일 쓰는 재로그인 첫 화면도 「403 알림 0」 세 겹(+3초 뒤 잼 · 키 수 그대로)
  relogin: (o) => o.where === 'main' && o.path === HOME_PATH && oneDoc(o.docs, HOME_PATH) && no403(o),
  // G5 — /login 을 연 문서 + 그 화면이 낸 / (기존 동작). 마지막 문서 /=200 · 끊긴 문서 0
  // ⬛ [낡은 줄 · B2 고침 1 이전] loginDirect: (o) => o.where === 'main' && o.path === HOME_PATH && Array.isArray(o.docs) && o.docs.length >= 1
  // ⬛ [낡은 줄 · B2 고침 1 이전]   && o.docs[o.docs.length - 1] === `${HOME_PATH}=200` && o.docs.every((d) => /=200$/.test(d)),
  //   🔴 B2 고침 1 ④(N4 「loginDirect 검토」) — 로그인한 채 /login → / 도 새 문서 = 사이드바 다시 돎 ⇒ 같은 세 겹(+3초 뒤 잼)
  loginDirect: (o) => o.where === 'main' && o.path === HOME_PATH && Array.isArray(o.docs) && o.docs.length >= 1
    && o.docs[o.docs.length - 1] === `${HOME_PATH}=200` && o.docs.every((d) => /=200$/.test(d)) && no403(o),
  // §8-2 A-① 장면 G 줄 — 알림 20초 내내 보임 · 그동안 문서 이동 0 · [확인] 뒤 갈 곳 그대로 1건 · G10(D1 꼴 창)
  // ⬛ [낡은 줄 · 갈래 B2 이전] dialog: (o) => o.dialogShown === true && o.lostAtMs === null && o.heldMs >= HOLD_MS && o.docsDuringHold === 0 && o.clicked === true
  // ⬛ [낡은 줄 · 갈래 B2 이전]   && o.where === 'main' && o.path === UPDATE_PATH && oneDoc(o.docs, UPDATE_PATH) && cleanScreen(o),
  // ⬛ [낡은 줄 · B2 고침 1 이전] dialog: (o) => o.dialogShown === true && o.lostAtMs === null && o.heldMs >= HOLD_MS && o.docsDuringHold === 0 && o.clicked === true
  // ⬛ [낡은 줄 · B2 고침 1 이전]   && o.where === 'main' && o.path === UPDATE_PATH && oneDoc(o.docs, UPDATE_PATH) && cleanScreen(o) && no403(o),
  //   🔴 B2 고침 1 ①(N1) — 직원 메인PC 확인 표 요청 0
  // ⬛ [낡은 줄 · DF-E-382 (PL-206 · PL-247)] dialog: (o) => o.dialogShown === true && o.lostAtMs === null && o.heldMs >= HOLD_MS && o.docsDuringHold === 0 && o.clicked === true
  // ⬛ [낡은 줄 · DF-E-382 (PL-206 · PL-247)]   && o.where === 'main' && o.path === UPDATE_PATH && oneDoc(o.docs, UPDATE_PATH) && cleanScreen(o) && no403(o) && noMc(o),
  //   🔴 DF-E-382 (PM 결재 4) — 「창 0 기대」: 새 기기 꼴 로그인에서 안내 창이 안 뜨고 · 응답 새 기기=false · 본 화면 / 로 바로 감.
  //     되돌리면(Login.razor 창 블록 · AuthController 새 기기 표시를 살리면) 창이 뜨거나 새 기기=true ⇒ 빨강
  dialog: (o) => o.dialogShown === false && o.deviceNew === false && o.clicked === false
    && o.where === 'main' && o.path === HOME_PATH && oneDoc(o.docs, HOME_PATH) && cleanScreen(o) && no403(o) && noMc(o),
  // G8 · G8+ — 카드 전부(큰 카드 1 이상 · 보조 3) · 안내 한 장 0 · 흰 띠 0 · 앱 표준오류 꼴 0(「권한 설정 필요」 는 기록만)
  // ⬛ [낡은 줄 · B2 고침 1 이전] owner: (o) => o.where === 'main' && o.path === HOME_PATH && o.hero >= 1 && o.labels === OWNER_LABELS.length && o.notice === false
  // ⬛ [낡은 줄 · B2 고침 1 이전]   && bandsOff(o) && o.appErr === 0,
  //   🔴 B2 고침 1 ①(N1 · 3V P3-1) — 대표 왕복이 실제로 돎(메인PC 확인 표 요청 1 이상). 거름이 넓어져 대표도 생략하면 빨강(변이 V16)
  owner: (o) => o.where === 'main' && o.path === HOME_PATH && o.hero >= 1 && o.labels === OWNER_LABELS.length && o.notice === false
    && bandsOff(o) && o.appErr === 0 && o.mcReq >= 1,
  // G11 — 가로챔이 걸렸고 · 쉬운 알림 1 이상 · 흰 띠 0 · 경고 흔적 1 이상 · 앱 표준오류 꼴 0 · 알림 글 예외 꼴 0
  owner503: (o) => o.routeHits >= 1 && o.failSnack >= 1 && bandsOff(o) && o.warnDash >= 1 && o.appErr === 0 && snackBadCount(o.snacks) === 0,
  // G12 — 카드 보임 · 판매·재무 403 0 · 안내 한 장 0
  // ⬛ [낡은 줄 · 갈래 B2 이전] sales: (o) => o.where === 'main' && o.path === HOME_PATH && o.hero >= 1 && o.labels === OWNER_LABELS.length && o.notice === false && o.sf403 === 0,
  // ⬛ [낡은 줄 · B2 고침 1 이전] sales: (o) => o.where === 'main' && o.path === HOME_PATH && o.hero >= 1 && o.labels === OWNER_LABELS.length && o.notice === false && o.sf403 === 0
  // ⬛ [낡은 줄 · B2 고침 1 이전]   && no403(o),
  //   🔴 B2 고침 1 ①(N1) — 직원 메인PC 확인 표 요청 0
  sales: (o) => o.where === 'main' && o.path === HOME_PATH && o.hero >= 1 && o.labels === OWNER_LABELS.length && o.notice === false && o.sf403 === 0
    && no403(o) && noMc(o),
  // 🔴 갈래 B2(D18 R-③ · D17 양성 대조) — 두 가로챔이 다 걸림 · 쉬운 알림 1 이상 · 일반 catch 를 지난 표(경고 글 안 JsonException 또는 알림 색 Error) ·
  //   셈의 눈이 살아 있음(처리기 경고 줄 · 처리기 알림 1 이상) · 뜬 알림 전부 허용 목록 안 · 날 글 0 · 흰 띠 0 · 경고 흔적 1 이상 · 앱 표준오류 꼴 0
  // ⬛ [낡은 줄 · B2 고침 1 이전] ownerJson: (o) => o.routeHits >= 1 && o.ctlHits >= 1 && o.failSnack >= 1 && (o.warnJson >= 1 || o.failSnackErr >= 1)
  // ⬛ [낡은 줄 · B2 고침 1 이전]   && o.h403 >= 1 && o.forbidSeen >= 1 && o.outsideAllow === 0 && snackBadCount(o.snacks) === 0 && snackBadCount(o.seenSnacks) === 0
  // ⬛ [낡은 줄 · B2 고침 1 이전]   && bandsOff(o) && o.warnDash >= 1 && o.appErr === 0,
  //   🔴 B2 고침 1 ③(3V P2-2 · N3) — 세 겹 모두의 같은 런 대조: ⓐ 403 응답 셈(page.on response)도 1 이상이어야 함
  ownerJson: (o) => o.routeHits >= 1 && o.ctlHits >= 1 && o.failSnack >= 1 && (o.warnJson >= 1 || o.failSnackErr >= 1)
    && o.f403n >= 1 && o.h403 >= 1 && o.forbidSeen >= 1 && o.outsideAllow === 0 && snackBadCount(o.snacks) === 0 && snackBadCount(o.seenSnacks) === 0
    && bandsOff(o) && o.warnDash >= 1 && o.appErr === 0,
  // 🔴 HQA 보류 고침 · 물러남(⑪ · PM 결재 덧) — 늦춤이 걸렸고 · 진행 그림을 걸었고 · 누름 +5초 표본 = 막대 보임 · 아이디 칸 0
  //   (변이 Y2 「물러남 30초 → 0」 이면 +5초에 이미 입력 칸 = 거짓). terms-slow-doc 판정(문서 정확히 1건)은 손 0.
  termsSlowProg: (o) => o.slowHits >= 1 && o.progArm === 'ok' && !!o.prog && !!o.prog.at5 && !o.prog.at5.err
    && o.prog.at5.bar === true && o.prog.at5.id === 0,
  // 🔴 HQA 보류 고침 · 길 A2(⑪ · 고침2 설계 §7-2) — 첫 붙잡은 문서 = /terms · 표본기가 돌았고 · 끝 표본 = 고치기 전 꼴(빈 로그인 입력 화면) ·
  //   아이디 · 비밀번호 넣으면 단추 켜짐 · 중지 뒤 새 문서 요청 0 · 새 문서 적재 0(`/` 덮어쓰기 0). 성립(중지 돎 · 취소됨)은 장면이 먼저 거른다(불성립 = DEVICE).
  // ⬛ [낡은 줄 · 고침 3 전] stopAfterLogin: (o) => o.valid === true && o.firstHeld === TERMS_PATH && o.samples >= STALL_MIN_SAMPLES && formBack(o.last) && o.btnOn === true
  // ⬛ [낡은 줄 · 고침 3 전]   && o.docsAfter === 0 && o.dclAfter === 0,
  //   🔴 고침 3(§8-14 ②) — 끝 꼴만 재어 f301fc57(진행 그림 0 · 처음부터 입력 칸)이 헛통과했다 ⇒ 진행 그림이 실제로 보였다가 30초 무렵 물러난 것만 참
  // ⬛ [낡은 줄 · 고침 4 전] stopAfterLogin: … && o.early >= STOP_MIN_PROG && fellLate(o),
  //   🔴 고침 4(§8-15 ① ③ ④) — fellLate → fellLateStop(두 꼴 밖 0 · 누름 기준 상한 · 중지 기준 상한) · early 는 화면 안 눈금으로 센 값
  stopAfterLogin: (o) => o.valid === true && o.firstHeld === TERMS_PATH && o.samples >= STALL_MIN_SAMPLES && formBack(o.last) && o.btnOn === true
    && o.docsAfter === 0 && o.dclAfter === 0 && o.early >= STOP_MIN_PROG && fellLateStop(o),
  // 🔴 HQA 보류 고침 · 길 B(⑪) — 복원 성립(마지막 pageshow persisted=참 · 복원 뒤 /login 문서 요청 0) · 표본기가 돌았고 · 끝 표본 = 고치기 전 꼴 ·
  //   단추 켜짐 · 복원 뒤 새 문서 요청 0. 복원 불성립은 장면이 먼저 거른다(DEVICE).
  // ⬛ [낡은 줄 · 고침 3 전] backRestore: (o) => o.persisted === true && o.loginDocAfter === false && o.samples >= STALL_MIN_SAMPLES && formBack(o.last) && o.btnOn === true
  // ⬛ [낡은 줄 · 고침 3 전]   && o.docsAfter === 0,
  //   🔴 고침 3(§8-14 ②) — 같은 까닭(f301fc57 = 뒤로 가기 +521ms 첫 표본이 입력 칸)
  // ⬛ [낡은 줄 · 고침 4 전] backRestore: … && o.prog >= BACK_MIN_PROG && fellLate(o),
  //   🔴 고침 4(§8-15 ① ③) — fellLate → fellLateBack. 하한 1(BACK_MIN_PROG) 의 44표본 구멍은 「두 꼴 밖 0」(fellLateCore) 이 막고,
  // ⬛ [낡은 줄 · 고침 5 전 · §8-16 ②]   뒤로 가기 기준 상한은 실제로 재지지 않으므로 누름 기준 상한으로 잰다([4] P2-1 · P3-1).
  //   🔴 고침 5(§8-16 ① ②) — 상한은 **뒤로 가기 기준**(fellLateBack · 실측 30 500 이 제품 30초를 곧바로 잰다) · 누름 기준은 불성립 칸(fallClickTooLate).
  backRestore: (o) => o.persisted === true && o.loginDocAfter === false && o.samples >= STALL_MIN_SAMPLES && formBack(o.last) && o.btnOn === true
    && o.docsAfter === 0 && o.prog >= BACK_MIN_PROG && fellLateBack(o),
});

// 🔴 20261225 갈래 B(⑫ · G-8) — 달력 · 브리핑 창 판정(순수). 못 봄(null)은 늘 거짓.
//   staff0 = 권한 0 직원: 머리 줄 「권한 없음」 둘 · 현금 흐름 상자 0 · 브리핑 창이 못 보는 축을 말함(카드 둘 「권한 없음」 또는 「볼 수 있는 일정이 없습니다」)
//            — 현금 흐름 상자는 일정이 0건이어도 안 그려지므로, 마지막 칸이 있어야 「화면이 표시 칸을 안 읽음」이 빨강이 된다.
//   open   = 두 축을 다 보는 사람(대표 · 「회계」 + 「수금」 조회 직원): 「권한 없음」 0
const CAL_JUDGE = Object.freeze({
  staff0: (o) => o.calDenied === 2 && o.briefCash === 0 && (o.briefDenied >= 2 || o.briefNoView === true),
  open: (o) => o.calDenied === 0 && o.briefDenied === 0 && o.briefNoView === false,
});

// 20261227 (⑬ · G-15) — 상품 · BOM 화면 판정(순수 · 자체시험 K-C33a). 못 봄(null)은 늘 거짓.
const menuClean = (v) => !!v && no403(v) && v.band === false;
const MENU_JUDGE = Object.freeze({
  owner: (o) => menuClean(o.items) && o.items.rows >= 1 && o.items.bomBtn >= 1 && o.items.alertReq >= 1
    && menuClean(o.bom) && o.bom.denied === 0 && o.bom.table === true && o.bom.listReq >= 1,
  staffView: (o) => menuClean(o.items) && o.items.rows >= 1 && o.items.bomBtn === 0 && o.items.alertReq === 0
    && menuClean(o.bom) && o.bom.denied === 1 && o.bom.empty === 0 && o.bom.listReq === 0,
  staffUpdate: (o) => menuClean(o) && o.path === ITEMS_PATH && o.notice >= 1 && o.saveReq === 0 && o.price === ITEM_PRICE,
});
// 20261229 (⑭ · 결함 10) — 화면 문 판정(순수 · 자체시험 K-C34a). 못 봄(null)은 늘 거짓.
const DOOR_JUDGE = Object.freeze({
  noPermission: (o) => menuClean(o) && Array.isArray(o.screens) && o.screens.length === DOOR_PATHS.length
    && o.screens.every((s, i) => s.want === DOOR_PATHS[i] && s.path === s.want && s.notice === 1 && s.menu === true),
  employeesView: (o) => menuClean(o) && o.path === EMPLOYEES_PATH && o.notice === 0 && o.rows >= 1 && o.ownerButtons === 0,
});

// 문서 이동 기록(끝이 「대기」 인 것은 5초까지 기다림 — requestfinished 뒤 응답 읽기가 비동기)
async function docsNow(kb, ms = 5000) {
  const end = Date.now() + ms;
  while (kb.dx.docs.some((d) => d.end === '대기') && Date.now() < end) await K.sleep(200);
  return kb.dx.docs.map((d) => `${d.path}=${d.end}`);
}
// 화면 한 번 보기 — 흰 띠 보임 · 보이는 알림(스낵바) 글(원문은 메모리에만 · 찍을 때 snackShow 로 소독)
async function look(page) {
  return K.withTimeout(page.evaluate(() => {
    const flat = (e) => String((e && (e.innerText || e.textContent)) || '').replace(/\s+/g, ' ').trim();
    const b = document.getElementById('blazor-error-ui');
    const band = !!b && getComputedStyle(b).display !== 'none';
    const snacks = Array.from(document.querySelectorAll('.mud-snackbar')).map(flat).filter((x) => x.length > 0).slice(0, 10);
    return { band, snacks };
  }), K.EVAL_MS, '화면 보기').catch((e) => {
    console.log(`K 닫힌문 화면 보기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 80) : L.errorName(e)}`);
    return { band: null, snacks: [] };
  });
}
// G10 — 착지 +3초 · +10초 두 번(흰 띠 둘 · 알림 글 합침)
async function landLook(kb, landAt) {
  await K.sleep(Math.max(0, landAt + 3000 - Date.now()));
  const a = await look(kb.page);
  await K.sleep(Math.max(0, landAt + 10000 - Date.now()));
  const b = await look(kb.page);
  return { band3: a.band, band10: b.band, snacks: [...new Set([...a.snacks, ...b.snacks])] };
}
const snackShow = (snacks) => (snacks.length === 0 ? '없음' : snacks.slice(0, 4).map((t) => K.consoleLine(t, 60)).join(' | '));
// 첫 화면 카드 — 판매·재무 묶음(큰 카드 · 보조 카드 이름) · 안내 한 장 · 「권한 설정 필요」 안내(기록만). 거름이 풀릴 때까지 15초 기다림.
async function cards(page) {
  await page.locator('.hp-kpi-hero, .hp-no-work-notice').first().waitFor({ state: 'visible', timeout: 15000 })
    .catch((e) => console.log(`K 닫힌문 첫 화면 카드 · 안내 둘 다 안 보임(15초) ${L.errorName(e)}`));
  return K.withTimeout(page.evaluate((labels) => {
    const vis = (e) => !!e && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden';
    const hero = Array.from(document.querySelectorAll('.hp-kpi-hero')).filter(vis).length;
    const seenLabels = Array.from(document.querySelectorAll('.hp-kpi-label')).filter(vis).map((e) => String(e.textContent || '').trim());
    const notice = Array.from(document.querySelectorAll('.hp-no-work-notice')).some(vis);
    const permAlert = Array.from(document.querySelectorAll('.hp-alert-title')).some((e) => String(e.textContent || '').includes('권한 설정이 필요합니다'));
    return { hero, labels: labels.filter((t) => seenLabels.includes(t)).length, notice, permAlert };
  }, OWNER_LABELS), K.EVAL_MS, '카드 보기').catch((e) => {
    console.log(`K 닫힌문 카드 보기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 80) : L.errorName(e)}`);
    return { hero: null, labels: null, notice: null, permAlert: null };
  });
}
// 🔴 20261225 갈래 B(⑫ · G-8) — 브리핑 창 보기(닫기 전에 부른다). 안 뜨거나 못 읽으면 null 셋.
async function briefLook(page) {
  try {
    await page.locator(DC.BRIEF_BACKDROP).first().waitFor({ state: 'visible', timeout: 10000 });
    await page.locator('.hp-brief-loading').first().waitFor({ state: 'hidden', timeout: 15000 });
    return await K.withTimeout(page.evaluate(({ denied, noView }) => {
      const m = document.querySelector('.hp-brief-modal');
      const t = String((m && (m.innerText || m.textContent)) || '').replace(/\s+/g, ' ');
      if (!m || t.trim() === '') return { briefDenied: null, briefCash: null, briefNoView: null };
      return { briefDenied: t.split(denied).length - 1, briefCash: m.querySelectorAll('.hp-brief-cashflow').length, briefNoView: t.includes(noView) };
    }, { denied: CAL_DENIED, noView: BRIEF_NO_VIEW }), K.EVAL_MS, '브리핑 창 보기');
  } catch (e) {
    console.log(`K 닫힌문 브리핑 창 못 봄 ${e instanceof K.KitStepError ? L.sanitize(e.message, 80) : L.errorName(e)}`);
    return { briefDenied: null, briefCash: null, briefNoView: null };
  }
}
// 달력 머리 줄의 「권한 없음」 수. 「연차」 글자가 나올 때까지(= 달력 값을 받음) 15초 · 못 보면 null.
async function calLook(page) {
  try {
    const sub = page.locator('.hp-ucal-sub').first();
    await page.locator('.hp-ucal-sub', { hasText: '연차' }).first().waitFor({ state: 'visible', timeout: 15000 });
    const t = String(await sub.innerText({ timeout: 5000 })).replace(/\s+/g, ' ');
    return { calDenied: t.split(CAL_DENIED).length - 1 };
  } catch (e) {
    console.log(`K 닫힌문 달력 머리 줄 못 봄 ${L.errorName(e)}`);
    return { calDenied: null };
  }
}
const calShow = (o) => `달력 「권한 없음」 ${o.calDenied} · 브리핑 「권한 없음」 ${o.briefDenied} · 현금 흐름 상자 ${o.briefCash} · 볼 일정 없음 글 ${o.briefNoView}`;
// 장면 로그 한 줄(D10 재료 — 403 목록 · 보이는 알림 글 · 값 · 토큰 0)
function sceneLog(kb, label, o) {
  console.log(`K 닫힌문 장면 ${label} 판정=${o.pass} · 착지 ${o.where}@${L.sanitize(String(o.path), 80)} · 문서 ${L.sanitize((o.docs || []).join(' > ') || '없음', 300)}`
    + ` · 흰 띠 +3초 ${o.band3} +10초 ${o.band10} · 앱 표준오류 ${o.appErr} · 판매·재무 부름 ${kb.gt.sfReq} 403 ${kb.gt.sf403}`
    + ` · 403 ${kb.gt.f403.length}건 ${L.sanitize(kb.gt.f403.join(', ') || '없음', 400)} · 알림 글 ${snackShow(o.snacks || [])}`
    // 🔴 갈래 B2(D17) — 세 겹 셈 · 뜬 알림 글(찍기 사이에 사라진 것까지)
    // ⬛ [낡은 줄 · B2 고침 1 이전] + ` · 403 수 ${kb.gt.f403n} · 처리기 경고 ${kb.gt.h403} · 처리기 알림 ${o.forbidSeen} · 뜬 알림 ${snackShow(o.seenSnacks || [])}`);
    + ` · 403 수 ${kb.gt.f403n} · 처리기 경고 ${kb.gt.h403} · 처리기 알림 ${o.forbidSeen} · 뜬 알림 ${snackShow(o.seenSnacks || [])}`
    // 🔴 B2 고침 1 ①(메인PC 확인 표 요청) · ②(뜬 알림 보기 실패)
    + ` · 메인PC 표 요청 ${kb.gt.mcReq} · 뜬 알림 보기 실패 ${o.seenErr}`);
}
// 장면 공통 재료 묶기(판정 함수 입력 · got 앞부분)
function gather(kb, s, lk, docs, extra = {}) {
  return {
    where: s.where, path: s.path, docs, navs: [...kb.navs], band3: lk.band3, band10: lk.band10, snacks: lk.snacks,
    appErr: kb.gt.appErr, sf403: kb.gt.sf403, sfReq: kb.gt.sfReq, warnDash: kb.gt.warnDash,
    // 🔴 갈래 B2(D17 ⓐ ⓑ) — 403 응답 수 · 처리기 경고 줄 · 일반 catch 경고 표(ⓒ 는 장면이 snackTally 로 extra 에 넣음)
    // ⬛ [낡은 줄 · B2 고침 1 이전] f403n: kb.gt.f403n, h403: kb.gt.h403, warnJson: kb.gt.warnJson, f403list: [...kb.gt.f403], ...extra,
    // 🔴 B2 고침 1 ①(mcReq) · ⑦(pendReq · pend403)
    f403n: kb.gt.f403n, h403: kb.gt.h403, warnJson: kb.gt.warnJson, f403list: [...kb.gt.f403], mcReq: kb.gt.mcReq, pendReq: kb.gt.pendReq, pend403: kb.gt.pend403, ...extra,
  };
}
// 🔴 갈래 B2(D18 R-④) — 수동 업데이트 화면 고유 글(본문 h6) · 직원 경고 알림(MudAlert 경고 색) 수 · 기록 겸 G2 판정 재료
async function updLook(page) {
  return K.withTimeout(page.evaluate((title) => {
    const vis = (e) => !!e && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden';
    const flat = (e) => String((e && (e.innerText || e.textContent)) || '').replace(/\s+/g, ' ').trim();
    const updTitle = Array.from(document.querySelectorAll('.mud-typography-h6')).some((e) => vis(e) && flat(e) === title);
    const updWarn = Array.from(document.querySelectorAll('.mud-alert')).filter((e) => vis(e) && /warning/i.test(String(e.className || ''))).length;
    return { updTitle, updWarn };
  }, UPD_TITLE), K.EVAL_MS, '수동 업데이트 화면 보기').catch((e) => {
    console.log(`K 닫힌문 수동 업데이트 화면 보기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 80) : L.errorName(e)}`);
    return { updTitle: null, updWarn: null };
  });
}
// 🔴 갈래 B2(D18 R-④ · 기록만 · 판정 아님) — 로그인 누름 뒤 문서 요청이 늦춰진 동안 Login 진행 그림
//   (진행 막대 보임 · 아이디 칸 수 · 로그인 단추 꺼짐). 가설 ⓐ 직접 관찰 재료 — ⓐ 가 틀려도 고침은 맞음(V1 · V2 가 판별).
const PROG_LOOK_MS = 5000; // 누름 + 5초(늦춤 20초 안)
async function progLook(page) {
  return K.withTimeout(page.evaluate(() => {
    const vis = (e) => !!e && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden';
    const flat = (e) => String((e && (e.innerText || e.textContent)) || '').replace(/\s+/g, ' ').trim();
    const bar = Array.from(document.querySelectorAll('.mud-progress-linear')).some(vis);
    const idField = Array.from(document.querySelectorAll('label')).filter((e) => vis(e) && flat(e) === '아이디').length;
    const btn = Array.from(document.querySelectorAll('button')).find((e) => vis(e) && flat(e) === '로그인');
    return { bar, idField, btnDisabled: btn ? btn.disabled === true : null };
  }), K.EVAL_MS, '진행 그림 보기').catch((e) => ({ bar: null, idField: null, btnDisabled: null, err: e instanceof K.KitStepError ? L.sanitize(e.message, 80) : L.errorName(e) }));
}
const progShow = (p) => (p ? `진행 막대 ${p.bar} · 아이디 칸 ${p.idField} · 로그인 단추 꺼짐 ${p.btnDisabled}${p.err ? ` · 실패 ${p.err}` : ''}` : '못 봄');
// got 꼴(300자 상한 — 판정 칸 먼저 · 알림 글은 소독 글자로)
function gotOf(o, keys) {
  const g = {};
  // ⬛ [낡은 줄 · 갈래 B2 이전] for (const k of keys) g[k] = k === 'snacks' ? snackShow(o.snacks || []) : o[k];
  for (const k of keys) g[k] = k === 'snacks' || k === 'seenSnacks' ? snackShow(o[k] || []) : o[k];
  return g;
}

// 화면 로그인 — kit35.screenLogin 과 같은 동작 + [최신버젼업데이트] 를 고를 수 있게
// ⬛ [낡은 줄 · 고침 3] async function loginScreen(kb, loginId, password, { update = false } = {}) {
async function loginScreen(kb, loginId, password, { update = false, beforeClick = null } = {}) {
  const page = kb.page;
  await page.goto(`${K.BASE}/login`, { waitUntil: 'domcontentloaded', timeout: 60000 });
  await page.getByLabel('아이디', { exact: true }).fill(loginId, { timeout: 60000 });
  await page.getByLabel('비밀번호', { exact: true }).fill(password);
  await page.getByLabel('비밀번호', { exact: true }).press('Tab');
  if (update) {
    await page.getByRole('button', { name: UPDATE_BTN }).first().click({ timeout: 60000 });
    if (!(await seen(page, UPDATE_NOTICE, 10000))) throw new K.KitStepError('[최신버젼업데이트] 누름 안내가 안 뜸(단추가 안 눌림)');
  }
  kb.navs.length = 0; // 로그인 누름 뒤 이동만 센다
  // 🔴 고침 2 — 진단도 로그인 누름 뒤만 센다
  kb.dx.docs.length = 0; kb.dx.fails.length = 0; kb.dx.failCount = 0; kb.dx.unhandled.length = 0;
  gtReset(kb); // 🔴 갈래 T — 판정 재료도 로그인 누름 뒤만
  // 🔴 갈래 T — 누름 직전 끼울 자리(문서 요청 늦춤 장치 · 장면 G 줄 「문서 요청만 20초 늦춤」). 제품 손 0.
  if (typeof beforeClick === 'function') await beforeClick(kb);
  // ⬛ [낡은 줄 · B2 고침 1 이전] await page.getByRole('button', { name: '로그인', exact: true }).click();
  // 🔴 B2 고침 1 ⑤(N5) — 누름 직전 시각(빈 시간 기록의 0점 · 판정 아님)
  const clickAt = Date.now();
  await page.getByRole('button', { name: '로그인', exact: true }).click();
  const note = { closed: 0, errs: 0 };
  const s = await DC.settleScreen(page, 90000, note);
  const landAt = Date.now(); // 🔴 갈래 T — 착지(자리 잡기 끝) · +3초 · +10초 보기의 0점
  const end = Date.now() + 10000;
  while (kb.login.seen === 0 && Date.now() < end) await K.sleep(250);
  await K.waitMasked(kb.tok);
  // ⬛ [낡은 줄 · 고침 1] return s;  — 🔴 고침 2 ② 새 기기 알림 창을 장치가 닫은 횟수(note)를 같이 돌려준다(진단)
  // ⬛ [낡은 줄 · 고침 3] return { ...s, noticeClosed: note.closed, noticeCloseErrs: note.errs };
  // ⬛ [낡은 줄 · B2 고침 1 이전] return { ...s, noticeClosed: note.closed, noticeCloseErrs: note.errs, landAt };
  return { ...s, noticeClosed: note.closed, noticeCloseErrs: note.errs, landAt, clickAt };
}

// ── 장면 1 · 2 · 3: 첫 로그인 → 첫 화면 · 직접 /welcome · 기기 관문 ──
async function sceneHome(st) {
  const step = { now: '첫 로그인 상태 재현' };
  let kb = null;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    resetFirstLogin(st);
    step.now = '브라우저 열기 · 화면 로그인';
    kb = await openCtx(st, 'S3HOME');
    const s = await loginScreen(kb, ID.fresh, st.freshPw);
    if (kb.login.seen === 0 || kb.login.redirect !== true || kb.login.terms !== false) {
      throw new K.KitStepError(`첫 로그인 상태 아님(로그인 응답 ${kb.login.seen}회 · 첫 로그인=${kb.login.redirect} · 약관 필요=${kb.login.terms} · status=${kb.login.status})`);
    }
    const bf = await briefLook(kb.page); // 🔴 20261225 갈래 B(⑫ · G-8) — 닫기 전에 본다
    await DC.closeBriefing(kb.page, kb.br, 3000);
    // ⬛ [낡은 줄 · 고침 3] const band = await errBand(kb.page);
    // ⬛ [낡은 줄 · 고침 3] const navs = [...kb.navs];
    // ⬛ [낡은 줄 · 고침 3] const pass = s.where === 'main' && s.path === HOME_PATH && navs.includes(HOME_PATH) && !navs.some(isWelcome) && band === false;
    // ⬛ [낡은 줄 · 고침 3] const got = { where: s.where, path: s.path, navs, loginRedirectToWelcome: kb.login.redirect, loginTerms: kb.login.terms, errBand: band };
    // 🔴 갈래 T — 대장 닫음 · G1 · G7 · G10 을 동작으로(문서 이동 1건 · 흰 띠 두 번 · 표준오류 꼴 · 판매·재무 403 · 알림 글 · 안내 한 장)
    const lk = await landLook(kb, s.landAt);
    const cd = await cards(kb.page);
    const docs = await docsNow(kb);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const o = gather(kb, s, lk, docs, { notice: cd.notice, hero: cd.hero });
    // 🔴 갈래 B2(D17 ⓒ) — 뜬 적 있는 알림 셈을 판정 재료에
    const sn = snackTally(await seenSnacks(kb.page));
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const o = gather(kb, s, lk, docs, { notice: cd.notice, hero: cd.hero, ...sn });
    const o = gather(kb, s, lk, docs, { notice: cd.notice, hero: cd.hero, ...sn, ...bf, ...(await calLook(kb.page)) });
    const band = lk.band3 === true || lk.band10 === true ? true : (bandsOff(lk) ? false : null);
    const navs = o.navs;
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const pass = JUDGE.home(o);
    const pass = JUDGE.home(o) && CAL_JUDGE.staff0(o);
    sceneLog(kb, 'first-home', { ...o, pass });
    console.log(`K 닫힌문 장면 first-home ${calShow(o)}`);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const got = { ...gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'sf403', 'notice', 'hero', 'snacks']), loginRedirectToWelcome: kb.login.redirect };
    // ⬛ [낡은 줄 · B2 고침 1 이전] const got = { ...gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'sf403', 'notice', 'hero', 'f403n', 'h403', 'forbidSeen', 'snacks', 'f403list']), loginRedirectToWelcome: kb.login.redirect };
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const got = { ...gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'sf403', 'notice', 'hero', 'f403n', 'h403', 'forbidSeen', 'seenErr', 'mcReq', 'snacks', 'f403list']), loginRedirectToWelcome: kb.login.redirect };
    const got = { ...gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'sf403', 'notice', 'hero', 'calDenied', 'briefDenied', 'briefCash', 'briefNoView', 'f403n', 'h403', 'forbidSeen', 'seenErr', 'mcReq', 'snacks', 'f403list']), loginRedirectToWelcome: kb.login.redirect };
    // ⬛ [낡은 줄 · 고침 1] rec(st, 'home', { pass, got });  — 🔴 고침 2 실패 때만 진단을 싣는다(판정 칸 그대로)
    // ⬛ [낡은 줄 · 고침 2] rec(st, 'home', { pass, got: pass ? got : { ...got, dx: diag(kb, { noticeClosed: s.noticeClosed, noticeCloseErrs: s.noticeCloseErrs }) } });
    // 🔴 고침 3 — 판정 식 그대로 · 거짓일 때만 알려진 꼴 계산(머리 글자는 rec 가 붙임)
    //   갈래 T — 대장 목록 0 이라 knownName 이 null → 머리 0(면제 0). 꼴 계산 장치는 남김(W-S-03 고침 3 §8-4).
    const known = !pass && homeKnown(s, navs, band);
    rec(st, 'home', { pass, known, got: pass ? got : { ...got, dx: diag(kb, { noticeClosed: s.noticeClosed, noticeCloseErrs: s.noticeCloseErrs }) } });
  } catch (e) {
    dev(st, 'home', step, e);
  }
  // 장면 2 — 같은 세션 그대로 주소창에 /welcome
  const step2 = { now: '직접 /welcome' };
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 장면 1 이 앞에서 섰다(${step.now})`);
    kb.navs.length = 0;
    await kb.page.goto(`${K.BASE}${WELCOME_PATH}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    const notice = await seen(kb.page, NOTICE_TITLE);
    await DC.closeBriefing(kb.page, kb.br, 3000);
    const old = await kb.page.getByText(WELCOME_OLD, { exact: false }).count();
    const at = K.pathOf(kb.page.url()).split('?')[0];
    const band = await errBand(kb.page);
    rec(st, 'welcome', { pass: notice && old === 0 && isWelcome(at) && band === false, got: { notice, oldWelcomeText: old, path: at, navs: [...kb.navs], errBand: band } });
  } catch (e) {
    dev(st, 'welcome', step2, e);
  }
  // 장면 3 — 기기 관문 · 메인PC 확인 길(같은 세션 출입증)
  const step3 = { now: '기기 관문 · 메인PC 확인 요청' };
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError('로그인 세션 없음 — 장면 1 이 앞에서 섰다');
    const sess = { who: kb.who, token: kb.tok.access, deviceId: kb.tok.deviceId };
    // ⬛ [낡은 줄 · DF-E-382 v2 CI S3-3 12-21] const g = await K.apiCall('GET', '/api/devices/gate-status', { sess });
    //   🔴 apiCall 은 상태 · JSON 만 돌려줘 폴백 HTML(200)과 컨트롤러 응답을 가르지 못한다 → 원문 꼴(rawGet)로 잰다.
    const none = `/api/devices/k35-none-${crypto.randomBytes(8).toString('hex')}`; // 어느 라우트도 잡지 않는 주소(대조)
    const ctl = await rawGet(none, sess);
    const g = await rawGet('/api/devices/gate-status', sess);
    const m = await K.apiCall('GET', '/api/devices/is-main-pc', { sess });
    const isMain = m.json && typeof m.json === 'object' ? (m.json.isMainPc ?? m.json.IsMainPc ?? null) : null;
    // ⬛ [낡은 줄 · DF-E-382 (PL-206 · PL-247 · 3-V V3-09)] const pass = g.status === 200 && !!g.json && m.status === 200 && typeof isMain === 'boolean';
    // 🔴 DF-E-382 — gate-status 는 닫힘(404) 기대 · 메인PC 확인(is-main-pc)은 그대로 200
    // ⬛ [낡은 줄 · DF-E-382 v2 CI S3-3 12-21 — 폴백 200 을 못 읽음] const pass = g.status === 404 && m.status === 200 && typeof isMain === 'boolean';
    const sameAsNone = g.status === ctl.status && g.ctype === ctl.ctype && g.sha === ctl.sha;
    const fallbackOrNotFound = g.status === 404 || (g.status === 200 && g.ctype === 'text/html');
    const closed = sameAsNone && fallbackOrNotFound && g.isJson === false && ctl.isJson === false;
    const pass = closed && m.status === 200 && typeof isMain === 'boolean';
    // ⬛ [낡은 줄 · DF-E-382 v2 CI S3-3 12-21] rec(st, 'gate', { pass, got: { gateStatus: g.status, gateBody: g.json ? 'JSON' : '없음', isMainPcStatus: m.status, isMainPc: isMain } });
    rec(st, 'gate', { pass, got: { gateStatus: g.status, gateType: g.ctype, gateJson: g.isJson, noneStatus: ctl.status, noneType: ctl.ctype, sameAsNone, isMainPcStatus: m.status, isMainPc: isMain } });
  } catch (e) {
    dev(st, 'gate', step3, e);
  } finally {
    if (kb) await closeKb(st, kb);
  }
}

// ── 장면 4: 첫 로그인 + [최신버젼업데이트] → 수동 업데이트 화면 ──
async function sceneUpdate(st) {
  const step = { now: '첫 로그인 상태 재현' };
  let kb = null;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    resetFirstLogin(st);
    step.now = '브라우저 열기 · [최신버젼업데이트] · 화면 로그인';
    kb = await openCtx(st, 'S3UPD');
    const s = await loginScreen(kb, ID.fresh, st.freshPw, { update: true });
    if (kb.login.seen === 0 || kb.login.redirect !== true || kb.login.terms !== false) {
      throw new K.KitStepError(`첫 로그인 상태 아님(로그인 응답 ${kb.login.seen}회 · 첫 로그인=${kb.login.redirect} · 약관 필요=${kb.login.terms} · status=${kb.login.status})`);
    }
    // ⬛ [낡은 줄 · 고침 3] const band = await errBand(kb.page);
    // ⬛ [낡은 줄 · 고침 3] const navs = [...kb.navs];
    // ⬛ [낡은 줄 · 고침 3] const pass = navs.includes(UPDATE_PATH) && !navs.some(isWelcome) && band === false;
    // ⬛ [낡은 줄 · 고침 3] const got = { navs, settled: `${s.where}@${s.path}`, loginRedirectToWelcome: kb.login.redirect, errBand: band };
    // 🔴 갈래 T — 대장 닫음 · G2 · G10 을 동작으로(문서 이동 1건 /data/update=200 · 수동 업데이트 화면 자리 잡음 · 흰 띠 두 번 · 표준오류 꼴 · 알림 글)
    const lk = await landLook(kb, s.landAt);
    const docs = await docsNow(kb);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const o = gather(kb, s, lk, docs);
    // 🔴 갈래 B2(D17 ⓒ · D18 R-④) — 뜬 알림 셈 · 수동 업데이트 화면 고유 글
    const sn = snackTally(await seenSnacks(kb.page));
    const ul = await updLook(kb.page);
    const o = gather(kb, s, lk, docs, { ...sn, ...ul });
    const band = lk.band3 === true || lk.band10 === true ? true : (bandsOff(lk) ? false : null);
    const navs = o.navs;
    const pass = JUDGE.update(o);
    sceneLog(kb, 'first-update', { ...o, pass });
    // ⬛ [낡은 줄 · 갈래 B2 이전] const got = { ...gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'snacks']), loginRedirectToWelcome: kb.login.redirect };
    // ⬛ [낡은 줄 · B2 고침 1 이전] const got = { ...gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'updTitle', 'updWarn', 'f403n', 'h403', 'forbidSeen', 'snacks', 'f403list']), loginRedirectToWelcome: kb.login.redirect };
    const got = { ...gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'updTitle', 'updWarn', 'f403n', 'h403', 'forbidSeen', 'seenErr', 'mcReq', 'snacks', 'f403list']), loginRedirectToWelcome: kb.login.redirect };
    // ⬛ [낡은 줄 · 고침 1] rec(st, 'update', { pass, got });  — 🔴 고침 2 실패 때만 진단을 싣는다(판정 칸 그대로)
    // ⬛ [낡은 줄 · 고침 2] rec(st, 'update', { pass, got: pass ? got : { ...got, dx: diag(kb, { noticeClosed: s.noticeClosed, noticeCloseErrs: s.noticeCloseErrs }) } });
    // 🔴 고침 3 — 판정 식 그대로 · 거짓일 때만 알려진 꼴 계산(문서 이동 기록 = diag 와 같은 글자 꼴)
    // ⬛ [낡은 줄 · 고침 3] const known = !pass && updateKnown(navs, kb.dx.docs.map((d) => `${d.path}=${d.end}`), band);
    // 🔴 고침 3-2 — 장면 s(최종 착지)를 같이 넘김
    //   main 합침(c50ca6cf · 갈래 T) — 대장 목록 0 이라 knownName 이 null → 머리 0(면제 0). 최종 착지 조건 · K-C27i 는 함수 자체를 재는 장치로 남김.
    const known = !pass && updateKnown(s, navs, kb.dx.docs.map((d) => `${d.path}=${d.end}`), band);
    rec(st, 'update', { pass, known, got: pass ? got : { ...got, dx: diag(kb, { noticeClosed: s.noticeClosed, noticeCloseErrs: s.noticeCloseErrs }) } });
  } catch (e) {
    dev(st, 'update', step, e);
  } finally {
    if (kb) await closeKb(st, kb);
  }
}

// ── 🔴 갈래 T 장면 — 약관 미동의 직원 G3 · 문서 요청 늦춤(장면 G 줄 · §8-3 3V-P2) ──
// 문서 요청 늦춤 장치(시험 몫 · 앱 손 0) — 주 프레임 문서 요청만 ms 기다린 뒤 다음 처리기(외부 차단)로 넘김. 나머지 요청은 바로 넘김.
async function slowDocs(kb, ms) {
  const page = kb.page;
  const slow = { hits: 0, passErrs: 0, handler: null };
  slow.handler = async (route) => {
    let main = false;
    try {
      main = route.request().isNavigationRequest() && route.request().frame() === page.mainFrame();
    } catch (e) {
      main = false; // 서비스 워커 요청 등 frame() 이 던지는 꼴 — 문서 아님
    }
    if (main) {
      slow.hits += 1;
      await K.sleep(ms);
    }
    await route.fallback().catch((e) => {
      slow.passErrs += 1;
      console.log(`K 닫힌문 문서 늦춤 넘김 실패 ${L.errorName(e)}(앞 이동이 취소됐으면 생김 · 판정은 문서 이동 기록)`);
    });
  };
  await page.route('**/*', slow.handler);
  return slow;
}
async function sceneTerms(st) {
  const step = { now: '약관 미동의 직원 확인' };
  let kb = null;
  try {
    if (!st.termsOk) throw new K.KitStepError(`준비 실패 — ${st.termsWhy}`);
    step.now = '브라우저 열기 · 화면 로그인';
    kb = await openCtx(st, 'S3T1');
    const s = await loginScreen(kb, TERMS_ID, st.termsPw);
    if (kb.login.seen === 0 || kb.login.terms !== true) {
      throw new K.KitStepError(`약관 필요 상태 아님(로그인 응답 ${kb.login.seen}회 · 약관 필요=${kb.login.terms} · status=${kb.login.status})`);
    }
    const lk = await landLook(kb, s.landAt);
    const docs = await docsNow(kb);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const o = gather(kb, s, lk, docs);
    // 🔴 갈래 B2 — 세 겹 셈은 기록만(판정 그대로 · V12 때 대조 장면)
    const o = gather(kb, s, lk, docs, snackTally(await seenSnacks(kb.page)));
    const pass = JUDGE.termsFirst(o);
    sceneLog(kb, 'terms-first', { ...o, pass });
    // ⬛ [낡은 줄 · 갈래 B2 이전] const got = gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'snacks']);
    const got = gotOf(o, ['where', 'path', 'docs', 'band3', 'band10', 'appErr', 'f403n', 'h403', 'forbidSeen', 'snacks']);
    rec(st, 'termsFirst', { pass, got: pass ? got : { ...got, dx: diag(kb, { noticeClosed: s.noticeClosed }) } });
  } catch (e) {
    dev(st, 'termsFirst', step, e);
  } finally {
    if (kb) await closeKb(st, kb);
  }
  // 장면 G 줄 — 같은 직원(아직 약관 미동의) · 새 창 · 로그인 누른 뒤 문서 요청만 20초 늦춤
  const step2 = { now: '약관 미동의 직원 확인' };
  let kb2 = null;
  try {
    if (!st.termsOk) throw new K.KitStepError(`준비 실패 — ${st.termsWhy}`);
    step2.now = '브라우저 열기 · 문서 요청 늦춤 · 화면 로그인';
    kb2 = await openCtx(st, 'S3TSLOW');
    let slow = null;
    // ⬛ [낡은 줄 · 갈래 B2 이전] const s = await loginScreen(kb2, TERMS_ID, st.termsPw, { beforeClick: async (k) => { slow = await slowDocs(k, HOLD_MS); } });
    // 🔴 갈래 B2(D18 R-④ · 기록만 · 판정 아님) — 늦춤 중 1회(누름 + 5초) Login 진행 그림 보기(가설 ⓐ 직접 관찰 재료)
    // ⬛ [낡은 몸 · B2 고침 1 이전] 누름 + 5초에 page.evaluate(progLook) 1회 — CI 사본 :2174 셋 다 null(평가 10초 상한).
    // ⬛ let progP = null;
    // ⬛ const s = await loginScreen(kb2, TERMS_ID, st.termsPw, {
    // ⬛   beforeClick: async (k) => {
    // ⬛     slow = await slowDocs(k, HOLD_MS);
    // ⬛     progP = K.sleep(PROG_LOOK_MS).then(() => progLook(k.page));
    // ⬛   },
    // ⬛ });
    // ⬛ const prog = progP ? await progP : null;
    // 🔴 B2 고침 1 ⑥(N6) — 누름 직전 그 문서에 진행 그림 console.log 를 걸고(평가는 누름 전 1번뿐) 콘솔로 받는다. 기록만 · 판정 아님.
    const progLines = [];
    const onProg = (msg) => {
      const t = String(msg.text());
      if (t.startsWith(PROG_TAG) && progLines.length < PROG_TICKS + 6) progLines.push(t);
    };
    kb2.page.on('console', onProg);
    let progArm = null;
    const s = await loginScreen(kb2, TERMS_ID, st.termsPw, {
      beforeClick: async (k) => {
        slow = await slowDocs(k, HOLD_MS);
        progArm = await K.withTimeout(k.page.evaluate(PROG_WATCH), K.EVAL_MS, '진행 그림 걸기').then(() => 'ok',
          (e) => (e instanceof K.KitStepError ? L.sanitize(e.message, 80) : L.errorName(e)));
      },
    });
    kb2.page.off('console', onProg);
    const prog = progSum(progLines);
    if (slow) await kb2.page.unroute('**/*', slow.handler).catch((e) => console.log(`K 닫힌문 문서 늦춤 풀기 실패 ${L.errorName(e)}`));
    if (kb2.login.seen === 0 || kb2.login.terms !== true) {
      throw new K.KitStepError(`약관 필요 상태 아님(로그인 응답 ${kb2.login.seen}회 · 약관 필요=${kb2.login.terms} · status=${kb2.login.status})`);
    }
    const docs = await docsNow(kb2);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const o = { where: s.where, path: s.path, docs, slowHits: slow ? slow.hits : 0, slowPassErrs: slow ? slow.passErrs : null };
    // ⬛ [낡은 줄 · B2 고침 1 이전] const o = { where: s.where, path: s.path, docs, slowHits: slow ? slow.hits : 0, slowPassErrs: slow ? slow.passErrs : null, prog };
    const o = { where: s.where, path: s.path, docs, slowHits: slow ? slow.hits : 0, slowPassErrs: slow ? slow.passErrs : null, prog, progArm };
    const pass = JUDGE.termsSlow(o);
    // ⬛ [낡은 줄 · B2 고침 1 이전] console.log(`K 닫힌문 장면 terms-slow-doc 진행 그림(기록) ${progShow(prog)}`);
    console.log(`K 닫힌문 장면 terms-slow-doc 진행 그림(기록 · 콘솔 꼴) 걸기 ${progArm} · ${progSumShow(prog)}`);
    console.log(`K 닫힌문 장면 terms-slow-doc 판정=${pass} · 착지 ${o.where}@${L.sanitize(String(o.path), 80)} · 문서 ${L.sanitize(docs.join(' > ') || '없음', 300)} · 늦춘 문서 ${o.slowHits} · 넘김 실패 ${o.slowPassErrs}`);
    rec(st, 'termsSlow', { pass, got: pass ? o : { ...o, dx: diag(kb2) } });
    // 🔴 HQA 보류 고침 · PM 결재 덧(⑪) — 위 「진행 그림(기록)」 을 판정 키로 올림(같은 창 · 같은 표본 · terms-slow-doc 판정 손 0)
    const passProg = JUDGE.termsSlowProg(o);
    console.log(`K 닫힌문 장면 terms-slow-prog 판정=${passProg} · 걸기 ${progArm} · 늦춘 문서 ${o.slowHits} · ${progSumShow(prog)}`);
    rec(st, 'termsSlowProg', { pass: passProg, got: { slowHits: o.slowHits, progArm, at5: prog.at5, n: prog.n, bar: prog.bar, idGone: prog.idGone, errs: prog.errs } });
  } catch (e) {
    dev(st, 'termsSlow', step2, e);
    dev(st, 'termsSlowProg', step2, e); // 🔴 HQA 보류 고침 — 같은 창이라 같이 장치 거짓
  } finally {
    if (kb2) await closeKb(st, kb2);
  }
}

// ── DF-E-323-⑷ (12-25 · 첫 바퀴 설계 §4 ⑤) 약관 문 · 확인 못 함 · 저장 실패 — 약관 미동의 직원 한 창(새 계정 0 · 이 직원의 마지막 장면) ──
async function sceneTermsGate(st) {
  const step = { now: '약관 미동의 직원 확인' };
  const sh = { on: 0, seen: 0 };
  let kb = null;
  const zero = () => { gtReset(kb); kb.navs.length = 0; kb.dx.docs.length = 0; sh.on = 0; sh.seen = 0; };
  // 주소 하나를 열고(또는 새로고침) 자리 잡은 뒤 +3초까지 본다
  const visit = async (open) => {
    zero();
    await open();
    const s = await DC.settleScreen(kb.page, 60000);
    await K.sleep(3000);
    return { where: s.where, path: s.path, watch: sh.on, shell: sh.seen, f403n: kb.gt.f403n, band: (await look(kb.page)).band };
  };
  const go = (p) => () => kb.page.goto(`${K.BASE}${p}`, { waitUntil: 'commit', timeout: 60000 });
  const UNKNOWN = { status: 200, contentType: 'application/json', body: '{"hasAgreed":false,"checkFailed":true}' };
  try {
    if (!st.termsOk) throw new K.KitStepError(`준비 실패 — ${st.termsWhy}`);
    step.now = '브라우저 열기 · 화면 로그인';
    kb = await openCtx(st, 'S3TGATE');
    await kb.context.addInitScript(SHELL_INIT);
    kb.page.on('console', (msg) => {
      const t = String(msg.text());
      if (t === `${SHELL_TAG} on`) sh.on += 1;
      if (t === `${SHELL_TAG} seen`) sh.seen += 1;
    });
    await loginScreen(kb, TERMS_ID, st.termsPw);
    if (kb.login.seen === 0 || kb.login.terms !== true) {
      throw new K.KitStepError(`약관 필요 상태 아님(로그인 응답 ${kb.login.seen}회 · 약관 필요=${kb.login.terms} · status=${kb.login.status})`);
    }
    const ways = [];
    for (const [name, open] of [['첫화면', go(HOME_PATH)], ['업무', go(BIZ_PATH)], ['로그인', go(LOGIN_PATH)], ['메신저', go(CHAT_PATH)],
      ['새로고침', () => kb.page.reload({ waitUntil: 'commit', timeout: 60000 })]]) {
      step.now = `길 ${name}`;
      const w = { name, ...(await visit(open)) };
      ways.push(w);
      console.log(`K 닫힌문 장면 terms-gate ${name} · 착지 ${w.where}@${L.sanitize(String(w.path), 80)} · 감시 ${w.watch} · 틀 그려짐 ${w.shell} · 403 ${w.f403n} · 흰 띠 ${w.band}`);
    }
    const pass = JUDGE.termsGate({ ways });
    const got = ways.map((w) => `${w.name} ${w.where}@${w.path} 감시${w.watch} 틀${w.shell} 403:${w.f403n} 띠${w.band}`).join(' · ');
    rec(st, 'termsGate', { pass, got: pass ? got : { got, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'termsGate', step, e);
  }
  const step2 = { now: '약관 상태 「확인 못 함」 가로챔' };
  const held = [];
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 앞 장면이 섰다(${step.now})`);
    const o = {};
    for (const [name, handler] of [
      ['unknown', (route) => route.fulfill(UNKNOWN)],
      ['hang', (route, n) => (n === 1 ? held.push(route) : route.continue())], // 첫 물음에만 답을 안 준다(늦게 켜진 서버 꼴)
    ]) {
      step2.now = `약관 상태 ${name}`;
      let hits = 0;
      let askedAt = null;
      let shellAt = null;
      const h = (route) => { hits += 1; askedAt = askedAt ?? Date.now(); return handler(route, hits); };
      const onShell = (msg) => { if (String(msg.text()) === `${SHELL_TAG} seen`) shellAt = shellAt ?? Date.now(); };
      await kb.page.route(IS_TERMS_STATUS, h);
      kb.page.on('console', onShell);
      try {
        const w = await visit(go(HOME_PATH));
        o[name] = { hits, where: w.where, path: w.path, shell: w.shell, f403n: w.f403n, docs: await docsNow(kb), waitedMs: askedAt && shellAt ? shellAt - askedAt : null };
      } finally {
        kb.page.off('console', onShell);
        for (const r of held.splice(0)) await r.abort().catch((e) => console.log(`K 닫힌문 붙잡은 상태 요청 놓기 ${L.errorName(e)}(화면이 먼저 끊었으면 생김)`));
        await kb.page.unroute(IS_TERMS_STATUS, h).catch((e) => console.log(`K 닫힌문 약관 상태 가로챔 풀기 실패 ${L.errorName(e)}`));
      }
    }
    const pass = JUDGE.termsGateOpen(o);
    console.log(`K 닫힌문 장면 terms-gate-open 판정=${pass} · ${JSON.stringify(o)}`);
    rec(st, 'termsGateOpen', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'termsGateOpen', step2, e);
  }
  const stepOut = { now: '약관 화면 열기' };
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 앞 장면이 섰다(${step.now})`);
    const page = kb.page;
    await visit(go(TERMS_PATH));
    stepOut.now = '로그아웃 누름';
    const answered = page.waitForResponse((r) => /\/api\/auth\/logout(\?|$)/i.test(r.url()), { timeout: 30000 });
    await page.getByRole('button', { name: '로그아웃', exact: true }).click({ timeout: 30000 });
    const o = { status: (await answered).status() };
    kb.tok.access = null; // 이미 끝난 세션 — 닫을 때 다시 로그아웃하지 않는다. 아래 다시 로그인이 새로 채운다
    o.form = await page.getByRole('button', { name: '로그인', exact: true }).waitFor({ state: 'visible', timeout: 60000 }).then(() => true, () => false);
    o.path = K.pathOf(page.url()).split('?')[0];
    o.band = (await look(page)).band;
    stepOut.now = '다시 로그인';
    kb.login.terms = null;
    const s = await loginScreen(kb, TERMS_ID, st.termsPw);
    o.again = { terms: kb.login.terms, where: s.where, path: s.path };
    const pass = JUDGE.termsLogout(o);
    console.log(`K 닫힌문 장면 terms-logout 판정=${pass} · ${JSON.stringify(o)}`);
    rec(st, 'termsLogout', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'termsLogout', stepOut, e);
  }
  const step3 = { now: '약관 화면 열기 · 필수 넷 체크' };
  let hAgree = null;
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 앞 장면이 섰다(${step.now})`);
    const page = kb.page;
    await visit(go(TERMS_PATH));
    const box = (label) => page.getByRole('checkbox', { name: label, exact: true });
    for (const label of DC.TERMS_REQUIRED_LABELS) await box(label).check({ timeout: 30000 });
    const btn = page.getByRole('button', { name: '동의하고 계속', exact: true });
    let mode = null;
    let hits = 0;
    hAgree = (route) => {
      hits += 1;
      return mode === 'cut' ? route.abort('connectionfailed')
        : route.fulfill({ status: 500, contentType: 'application/json', body: JSON.stringify({ message: `${SAVE_FAIL_TEXT} 잠시 후 다시 눌러 주세요.` }) });
    };
    await page.route(IS_TERMS_AGREE, hAgree);
    const o = {};
    for (const [name, text] of [['cut', SAVE_CUT_TEXT], ['s500', SAVE_FAIL_TEXT]]) {
      step3.now = `동의 누름 · ${name}`;
      mode = name;
      hits = 0;
      await btn.click({ timeout: 30000 });
      const said = await seen(page, text, 15000);
      const shown = (await page.locator('.mud-alert').allInnerTexts()).join(' ');
      let checked = 0;
      for (const label of DC.TERMS_REQUIRED_LABELS) if (await box(label).isChecked({ timeout: 5000 })) checked += 1;
      const sn = await seenSnacks(page);
      o[name] = { hits, path: K.pathOf(page.url()).split('?')[0], said, raw: /[{}]|exception|error|fail|HTTP/i.test(shown) ? 1 : 0,
        saved: sn.list === null ? null : sn.list.filter((x) => x.t.includes(SAVE_DONE_TEXT)).length, checked, btnOn: await btn.isEnabled({ timeout: 5000 }) };
    }
    await page.unroute(IS_TERMS_AGREE, hAgree);
    hAgree = null;
    step3.now = '다시 누름(가로챔 풀고)';
    const re = await visit(() => btn.click({ timeout: 30000 }));
    o.retry = { where: re.where, docs: await docsNow(kb), shell: re.shell };
    step3.now = '동의 뒤 업무 주소';
    const af = await visit(go(BIZ_PATH));
    o.after = { where: af.where, path: af.path };
    step3.now = '동의 뒤 약관 상태 「확인 못 함」';
    let stayHits = 0;
    await page.route(IS_TERMS_STATUS, (route) => { stayHits += 1; return route.fulfill(UNKNOWN); }); // 이 창의 마지막 걸음 — 창을 닫으며 풀린다
    const sy = await visit(go(HOME_PATH));
    o.stay = { hits: stayHits, where: sy.where, docs: await docsNow(kb) };
    const pass = JUDGE.termsSaveFail(o);
    console.log(`K 닫힌문 장면 terms-save-fail 판정=${pass} · ${L.sanitize(JSON.stringify(o), 600)}`);
    rec(st, 'termsSaveFail', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'termsSaveFail', step3, e);
  } finally {
    if (kb && hAgree) await kb.page.unroute(IS_TERMS_AGREE, hAgree).catch((e) => console.log(`K 닫힌문 동의 저장 가로챔 풀기 실패 ${L.errorName(e)}`));
    if (kb) await closeKb(st, kb);
  }
}

// ── 🔴 HQA 보류 고침 · 물러남 장면 둘(⑪ · 고침2 설계 §7-2 · 작업지시서 §8-13 · PM 결재 E4) ──
//   꼴 = 측정 가지 meas/20261129-1032-정적칸남음 의 m1032-measure.js(holdDocs :286 · sceneStop :315 · sceneBack :402 · closeKb 저장소 출입증 :196).
// 새 기기 안내 창이 떠 있으면 사람처럼 [확인](붙잡음 전 · 착지 전이라 문서 이동 대기 없음)
async function closeDeviceNotice(page) {
  try {
    const dlg = page.locator('.mud-dialog', { hasText: DEVICE_NOTICE_TITLE });
    if ((await dlg.count()) === 0) return false;
    await dlg.first().getByRole('button', { name: '확인', exact: true }).click({ timeout: 5000 });
    return true;
  } catch (e) {
    console.log(`K 닫힌문 기기 등록 안내 닫기 실패 ${L.errorName(e)}`);
    return false;
  }
}
// 표본 줄 모으기(그 창 콘솔 · 꼴 맞는 줄만 · 값 · 토큰 0)
function stallWatch(kb) {
  const lines = [];
  kb.page.on('console', (msg) => {
    const t = String(msg.text());
    if (t.startsWith(STALL_TAG) && lines.length < 400) lines.push({ at: Date.now(), t: t.slice(0, 200) });
  });
  return lines;
}
const stallSamples = (lines, tag, fromAt) => lines.filter((x) => x.at >= fromAt).map((x) => ({ at: x.at, ...(stallParse(x.t) || {}) }))
  .filter((x) => x.tag === tag);
// 주 프레임 문서 요청 붙잡음(시험 몫 · 앱 손 0) — mode 가 'free' 가 되면 새 요청은 바로 넘긴다
async function holdDocs(kb) {
  const page = kb.page;
  const h = { mode: 'hold', held: [], hits: 0, handler: null, releaseAll: null };
  let open = null;
  const gate = new Promise((ok) => { open = ok; });
  h.releaseAll = () => open();
  h.handler = async (route) => {
    let main = false;
    try {
      main = route.request().isNavigationRequest() && route.request().frame() === page.mainFrame();
    } catch (e) {
      main = false; // 서비스 워커 요청 등 frame() 이 던지는 꼴 — 문서 아님
    }
    if (main && h.mode === 'hold') {
      h.hits += 1;
      const x = { path: pathOnly(route.request().url()), req: route.request(), pass: '붙잡힘' };
      h.held.push(x);
      await gate;
      await route.fallback().then(() => { x.pass = '넘김 성공'; }, (e) => { x.pass = `넘김 실패 ${L.errorName(e)}`; });
      return;
    }
    await route.fallback().catch((e) => console.log(`K 닫힌문 붙잡음 밖 넘김 실패 ${L.errorName(e)}`));
  };
  await page.route('**/*', h.handler);
  return h;
}
// 쓸 수 있나 — 아이디 · 비밀번호 칸에 넣고(Tab) 「로그인」 단추가 켜지는지만 본다. **누르지 않는다**(두 번째 로그인 0).
//   칸이 없으면(진행 그림에 머묾) 거짓 · 까닭 한 줄.
async function formUsable(page, loginId, password) {
  L.mask(password); // 🔴 고침 4(§8-15 ⑤ · 3V-P3-1) — 비번 칸을 다루는 자리라 값을 먼저 가린다(까닭 글 · 예외 글에 섞여도 출력 0)
  try {
    await page.getByLabel('아이디', { exact: true }).fill(loginId, { timeout: 5000 });
    await page.getByLabel('비밀번호', { exact: true }).fill(password, { timeout: 5000 });
    await page.getByLabel('비밀번호', { exact: true }).press('Tab', { timeout: 5000 });
    const btn = page.getByRole('button', { name: '로그인', exact: true }).first();
    const end = Date.now() + 5000;
    while (Date.now() < end) {
      if (await btn.isEnabled({ timeout: 1000 }).catch(() => false)) return { on: true, why: '켜짐' };
      await K.sleep(250);
    }
    return { on: false, why: '5초 안에 안 켜짐' };
  } catch (e) {
    return { on: false, why: `칸 넣기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 60) : L.errorName(e)}` };
  }
}
// 로그인 응답 본문을 못 읽은 창 — 화면 저장소의 출입증으로 로그아웃(값은 가림 등록 · 출력 0 · 측정 m1032 2회째 고침 꼴)
async function tokFromStore(kb) {
  if (kb.closed || kb.tok.access) return;
  const t = await K.withTimeout(kb.page.evaluate((k) => localStorage.getItem(k), TOKEN_KEY), 5000, '저장소 출입증')
    .then((v) => v, (e) => {
      console.log(`K 닫힌문 ${kb.who} 저장소 출입증 읽기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 60) : L.errorName(e)}`);
      return null;
    });
  if (t) {
    L.maskAndRegister(`TOKEN_ACCESS_K_STORE_${kb.who}`, t);
    // ⬛ [낡은 줄 · DF-E-382 v2 CI S3BACK 12-21]     kb.tok.access = t;
    // ⬛ [낡은 줄 · DF-E-382 v2 CI S3BACK 12-21]     console.log(`K 닫힌문 ${kb.who} 출입증 = 화면 저장소에서(응답 본문 못 읽음)`);
    // 🔴 DF-E-382 v2 CI S3BACK(12-21) — 저장 값 = Base64(JSON 문자열)(HitPanProtectedLocalStorage.cs SetAsync) · 날값을 Bearer 로 쓰면 401
    //   → 푼 값이 JWT(eyJ…)일 때만 출입증 · 푼 JWT 도 가림 등록 · 거절이면 줄 하나(값 출력 0) · 자체시험 K-C382a ~ b
    const d = decodeStoredToken(t);
    if (d.tok) {
      if (d.tok !== t) L.maskAndRegister(`TOKEN_ACCESS_K_STORE_JWT_${kb.who}`, d.tok);
      kb.tok.access = d.tok;
      console.log(`K 닫힌문 ${kb.who} 출입증 = 화면 저장소에서(응답 본문 못 읽음 · 꼴 ${d.form})`);
    } else {
      kb.tok.storeRejected = d.why; // 🔴 [4] 반려(12-21) — 거절 표지(사유 이름만 · 값 글자 0) → closeKb 가 로그아웃 실패 1
      console.log(`K 닫힌문 ${kb.who} 저장소 출입증 꼴 거절 — ${d.why}(값 출력 0 · 로그아웃 출입증 없음)`);
    }
  }
}
// 🔴 DF-E-382 v2 CI S3BACK(12-21) — 화면 저장소 출입증 풀기(순수 · 값 글자는 why 에 넣지 않는다)
//   ① 날값이 이미 eyJ 로 시작 → 그대로 ② 아니면 JSON.parse(atob(v)) 가 한 줄 문자열이고 eyJ 로 시작할 때만 ③ 그 밖 = 거절
function decodeStoredToken(v) {
  if (typeof v !== 'string' || v.length === 0) return { tok: null, form: null, why: '빈 값' };
  if (v.startsWith('eyJ')) return { tok: v, form: 'JWT 날값', why: '' };
  let s = null;
  try {
    s = JSON.parse(atob(v));
  } catch (e) {
    return { tok: null, form: null, why: `Base64 JSON 풀기 실패 ${L.errorName(e)}` };
  }
  if (typeof s !== 'string') return { tok: null, form: null, why: `푼 값이 문자열 아님(${s === null ? 'null' : typeof s})` };
  if (!s.startsWith('eyJ') || /[\r\n]/.test(s)) return { tok: null, form: null, why: `푼 문자열이 JWT 꼴 아님(길이 ${s.length})` };
  return { tok: s, form: 'Base64 JSON', why: '' };
}
// 불성립 = DEVICE 거짓(통과로 안 셈 · 설계 §7-2 「불성립 = ⚫ 장치」)
function recDevice(st, name, got) {
  K.recK(st.r, { key: KEY[name], what: WHAT[name], got: `장치 불성립 — ${typeof got === 'string' ? got : JSON.stringify(got)}`, pass: false, kind: 'DEVICE' });
}

// 길 A2 — 약관 미동의 직원 · 첫 문서(/terms) 붙잡음 → CDP Page.stopLoading(중지 단추 · Esc 와 같은 길) → 45초 관찰
async function sceneStopAfterLogin(st) {
  const step = { now: '약관 미동의 직원 확인' };
  let kb = null;
  let hold = null;
  try {
    if (!st.termsOk) throw new K.KitStepError(`준비 실패 — ${st.termsWhy}`);
    step.now = '브라우저 열기 · 로그인 칸 채우기';
    kb = await openCtx(st, 'S3STOP');
    await kb.context.addInitScript(STALL_INIT);
    const lines = stallWatch(kb);
    const page = kb.page;
    const cdp = await kb.context.newCDPSession(page);
    await page.goto(`${K.BASE}${LOGIN_PATH}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    await page.getByLabel('아이디', { exact: true }).fill(TERMS_ID, { timeout: 60000 });
    await page.getByLabel('비밀번호', { exact: true }).fill(st.termsPw);
    await page.getByLabel('비밀번호', { exact: true }).press('Tab');
    kb.navs.length = 0;
    kb.dx.docs.length = 0; kb.dx.fails.length = 0; kb.dx.failCount = 0; kb.dx.unhandled.length = 0;
    gtReset(kb);
    step.now = '문서 붙잡음 · 표본기 걸기 · 로그인 누름';
    hold = await holdDocs(kb);
    const arm = await K.withTimeout(page.evaluate(`window.__hpStallStart ? window.__hpStallStart('A2', ${STALL_TICKS}) : 'no-init'`), K.EVAL_MS, '표본기 걸기')
      .then((v) => String(v), (e) => (e instanceof K.KitStepError ? L.sanitize(e.message, 80) : L.errorName(e)));
    const clickAt = Date.now();
    await page.getByRole('button', { name: '로그인', exact: true }).click();
    let notices = 0;
    const end = Date.now() + 45000;
    while (hold.hits === 0 && Date.now() < end) {
      if (await closeDeviceNotice(page)) notices += 1;
      await K.sleep(300);
    }
    if (hold.hits === 0) throw new K.KitStepError(`붙잡음 적중 0(45초) · 로그인 응답 ${kb.login.seen}회 status=${kb.login.status} · 안내 닫음 ${notices}`);
    const firstHitMs = Date.now() - clickAt;
    const endL = Date.now() + 10000;
    while (kb.login.seen === 0 && Date.now() < endL) await K.sleep(250);
    if (kb.login.seen === 0 || kb.login.terms !== true) {
      throw new K.KitStepError(`약관 필요 상태 아님(로그인 응답 ${kb.login.seen}회 · 약관 필요=${kb.login.terms} · status=${kb.login.status})`);
    }
    await K.sleep(STOP_SETTLE_MS);
    const pendAtStop = hold.held.filter((x) => {
      const d = kb.dx.docs.find((z) => z.req === x.req);
      return d && d.end === '대기';
    }).map((x) => x.req);
    const docsAtStop = kb.dx.docs.length;
    let dclAfter = 0;
    const onDcl = () => { dclAfter += 1; };
    page.on('domcontentloaded', onDcl);
    hold.mode = 'free'; // 중지 뒤 새 문서 요청은 붙잡지 않는다(제품이 `/` 를 내면 그대로 보이게)
    step.now = '중지(CDP Page.stopLoading) · 45초 관찰';
    const stopAt = Date.now();
    const stopRes = await K.withTimeout(cdp.send('Page.stopLoading'), 5000, 'CDP Page.stopLoading')
      .then(() => '보냄', (e) => `실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 60) : L.errorName(e)}`);
    await K.sleep(STOP_RELEASE_MS);
    hold.releaseAll();
    await K.sleep(Math.max(0, stopAt + STALL_OBS_MS - Date.now()));
    page.off('domcontentloaded', onDcl);
    const docs = await docsNow(kb, 3000);
    const pend = pendAtStop.map((r) => kb.dx.docs.find((z) => z.req === r)).filter(Boolean);
    const cancelled = pend.length >= 1 && pend.every((d) => /^실패/.test(d.end));
    const samples = stallSamples(lines, 'A2', stopAt);
    const last = samples[samples.length - 1] || null;
    // ⬛ [낡은 줄 · 고침 3 전] const fb = samples.find(formBack) || null;
    const fall = stallSum(samples); // 🔴 고침 3 — 물러남 = 진행 그림 표본 뒤의 첫 입력 칸
    step.now = '아이디 · 비밀번호 넣기(누르지 않음)';
    const usable = await formUsable(page, TERMS_ID, st.termsPw);
    const o = {
      valid: stopRes === '보냄' && cancelled, firstHeld: hold.held[0] ? hold.held[0].path : null, samples: samples.length, last,
      btnOn: usable.on, docsAfter: docs.length - docsAtStop, dclAfter,
      // ⬛ [낡은 줄 · 고침 3 전] 기록(판정 아님) — 물러남 시각(누름부터) · 중지 뒤 20초 안 진행 그림 표본 수(물러남이 일찍 오지 않음 · 설계 §7-2)
      // ⬛ [낡은 줄 · 고침 3 전] fallBackMs: fb ? fb.at - clickAt : null, (early 는 아래 그대로)
      // ⬛ [낡은 줄 · 고침 4 전 · 하네스가 받은 때(at) 로 셈] prog: fall.prog, formBefore: fall.formBefore, fallClickMs: fall.fallAt === null ? null : fall.fallAt - clickAt,
      // ⬛ [낡은 줄 · 고침 4 전]   fallRefMs: fall.fallAt === null ? null : fall.fallAt - stopAt, early: samples.filter((x) => x.at - stopAt < 20000 && stallShape(x)).length,
      // 🔴 고침 3 + 고침 4(§8-15 ① ④) — 판정 칸: 진행 그림 표본 수 · 앞선 입력 칸 수 · **물러남 전 두 꼴 밖 수** · 물러남 시각(중지부터 = 화면 안 눈금 ·
      //   누름부터 = 하네스가 잰 「누름 → 중지」 + 화면 안 눈금. 콘솔 전달 지체는 둘 다에 안 섞인다) · 중지 뒤 20초 안 진행 그림 수
      prog: fall.prog, formBefore: fall.formBefore, other: fall.other,
      fallRefMs: fall.fallRefMs, fallClickMs: fall.fallRefMs === null ? null : (stopAt - clickAt) + fall.fallRefMs,
      early: fall.early,
    };
    console.log(`K 닫힌문 장면 stop-after-login 표본기 ${arm} · 첫 붙잡음 +${firstHitMs}ms ${o.firstHeld} · 안내 닫음 ${notices} · 중지 ${L.sanitize(stopRes, 80)}`
      + ` · 붙잡은 요청 ${L.sanitize(hold.held.map((x) => `${x.path} ${x.pass}`).join(' | ') || '없음', 200)} · 취소됨 ${cancelled} · 문서 ${L.sanitize(docs.join(' > ') || '없음', 200)}`);
    // 🔴 고침 4(§8-15 ① ④) — 두 꼴 밖 수 · 그 시각 · at 기준 값(기록)을 같이 찍는다(거짓 초록 · 전달 지체를 사람이 바로 가름)
    console.log(`K 닫힌문 장면 stop-after-login 표본 ${o.samples} · 진행 그림 ${o.prog}(중지 뒤 20초 안 ${o.early}) · 앞선 입력 칸 ${o.formBefore}`
      + ` · 두 꼴 밖 ${o.other}${o.other > 0 ? `(눈금 ${fall.otherWhen.join(',')}ms)` : ''} · 물러남 누름 +${o.fallClickMs}ms 중지 +${o.fallRefMs}ms(화면 안 눈금)`
      + ` · 받은 때 기준 중지 +${fall.fallAt === null ? null : fall.fallAt - stopAt}ms(기록) · 끝 ${stallShow(last)} · 단추 ${usable.why}`
      + ` · 새 문서 요청 ${o.docsAfter} · 새 문서 적재 ${o.dclAfter}`);
    const got = { firstHeld: o.firstHeld, samples: o.samples, last: stallShow(last), btnOn: o.btnOn, docsAfter: o.docsAfter, dclAfter, prog: o.prog, formBefore: o.formBefore,
      // 🔴 고침 4 — other · otherWhen 더함 · fallRefAtMs(받은 때 기준) 는 기록만 · noT = 화면 안 눈금 못 읽은 표본
      other: o.other, otherWhen: fall.otherWhen, noT: fall.noT, fallRefAtMs: fall.fallAt === null ? null : fall.fallAt - stopAt,
      fallClickMs: o.fallClickMs, fallRefMs: o.fallRefMs, early: o.early };
    if (!o.valid) {
      recDevice(st, 'stopAfterLogin', { stopRes, pend: pend.length, cancelled });
    } else if (fall.noT > 0) {
      // 🔴 고침 4(§8-15 ④) — 화면 안 눈금을 못 읽은 표본이 있으면 판정 성립 안 됨(불성립 = 장치)
      recDevice(st, 'stopAfterLogin', { noT: fall.noT, samples: o.samples });
    } else if (productSideFail(o)) {
      // 🔴 고침 7(HQA 재의뢰 1회째 보류 · 질문 2) — 느린 CI 로 만들 수 없는 제품 쪽 신호(`fallRefMs` 상한 밖 · 끝 단추 죽음 · 두 꼴 밖)가 있으면
      //   **장치 갈림보다 먼저 판정으로** 보낸다 ⇒ 🔴시험 빨강(재실행 금지). HQA 반례 ② = 누름 60초 밖인데 단추가 죽은 경우가 장치로 내려갔다.
      const pass = JUDGE.stopAfterLogin(o);
      console.log(`K 닫힌문 장면 stop-after-login 판정=${pass} · 제품 쪽 신호로 먼저 판정(fallRefMs ${o.fallRefMs} · 단추 ${o.btnOn} · 두 꼴 밖 ${o.other})`);
      rec(st, 'stopAfterLogin', { pass, got: pass ? got : { ...got, dx: diag(kb) } });
    } else if (fallClickTooLate(o)) {
      // 🔴 고침 5(§8-16 ③) — 누름부터 물러남까지가 FALL_CLICK_DEV_MS 를 넘음 = 느린 CI 탓이라 판정 성립 안 됨(불성립 = 장치 · 합격 0 · 빨강 0)
      //   🔴 고침 6([4] P2-1 · P2-2) — 불성립 = 합격 0 · **빨강 1 · 재실행 1회까지**(빨강 0 아님) · `fallRefMs` 가 기준 상한 안일 때만 불성립(밖이면 판정으로 보내 빨강).
      recDevice(st, 'stopAfterLogin', { fallClickMs: o.fallClickMs, 상한: FALL_CLICK_DEV_MS, 까닭: '누름부터 물러남까지가 관찰 창을 넘게 늦음 — 판정 성립 안 됨' });
    } else {
      const pass = JUDGE.stopAfterLogin(o);
      console.log(`K 닫힌문 장면 stop-after-login 판정=${pass}`);
      rec(st, 'stopAfterLogin', { pass, got: pass ? got : { ...got, dx: diag(kb) } });
    }
  } catch (e) {
    dev(st, 'stopAfterLogin', step, e);
  } finally {
    if (kb && hold) await kb.page.unroute('**/*', hold.handler).catch((e) => console.log(`K 닫힌문 붙잡음 풀기 실패 ${L.errorName(e)}`));
    if (kb) {
      await tokFromStore(kb);
      await closeKb(st, kb);
    }
  }
}

// 길 B — 복원 캐시(bfcache) 켠 브라우저 · 기존 직원 로그인 → / 착지 → 뒤로 가기 → 45초 관찰
//   경로 가로채기(Fetch)를 켜지 않는다 — 가로채기가 복원을 막을 수 있다(측정 m1032 :146). 외부는 기동 인자 이름 풀이 규칙으로 끊는다(127.0.0.1 만 남김).
//   K 초기 스크립트(막기 · 녹음기)도 걸지 않는다(측정과 같은 꼴 · 표본기 하나만).
async function openBfCtx(st, who) {
  if (!st.brB) {
    const pw = require('playwright');
    const optB = { ignoreDefaultArgs: ['--disable-back-forward-cache'], args: ['--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE 127.0.0.1'] };
    try {
      st.brB = await pw.chromium.launch({ channel: 'chromium', ...optB });
      st.brBNote = 'channel=chromium';
    } catch (e) {
      console.log(`K 닫힌문 복원 캐시 브라우저 channel=chromium 기동 실패 ${L.errorName(e)} — 기본 실행 파일로`);
      st.brB = await pw.chromium.launch(optB);
      st.brBNote = '기본 실행 파일';
    }
  }
  const context = await st.brB.newContext({ baseURL: K.BASE, viewport: { width: 1366, height: 768 }, locale: 'ko-KR', timezoneId: 'Asia/Seoul' });
  const tok = { access: null, deviceId: null, masked: 0 };
  K.watchTokens(context, tok);
  await context.addInitScript(STALL_INIT);
  const kb = {
    browser: BROWSER, who, context, page: null, tok, closed: false, consoleBuf: [],
    login: { seen: 0, status: null }, docs: [],
  };
  st.kbs.push(kb);
  kb.page = await context.newPage();
  kb.page.on('response', (res) => {
    if (/\/api\/auth\/login(\?|$)/i.test(res.url()) && res.request().method() === 'POST') {
      kb.login.status = res.status();
      kb.login.seen += 1;
    }
  });
  kb.page.on('request', (req) => {
    let main = false;
    try {
      main = req.isNavigationRequest() && req.frame() === kb.page.mainFrame();
    } catch (e) {
      main = false;
    }
    if (main && kb.docs.length < 20) kb.docs.push({ req, path: pathOnly(req.url()), end: '대기' });
  });
  kb.page.on('requestfinished', (req) => {
    const x = kb.docs.find((d) => d.req === req);
    if (x) req.response().then((r) => { x.end = r ? String(r.status()) : '응답 없음'; }, (e) => { x.end = `응답 읽기 실패 ${L.errorName(e)}`; });
  });
  kb.page.on('requestfailed', (req) => {
    const x = kb.docs.find((d) => d.req === req);
    if (x) x.end = `실패 ${L.sanitize((req.failure() || {}).errorText || '-', 40)}`;
  });
  return kb;
}
async function sceneBackRestore(st) {
  const step = { now: '준비 확인' };
  let kb = null;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    step.now = '복원 캐시 브라우저 열기 · 로그인 칸 채우기';
    kb = await openBfCtx(st, 'S3BACK');
    const lines = stallWatch(kb);
    const page = kb.page;
    await page.goto(`${K.BASE}${LOGIN_PATH}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    await page.getByLabel('아이디', { exact: true }).fill(ID.fresh, { timeout: 60000 });
    await page.getByLabel('비밀번호', { exact: true }).fill(st.freshPw);
    await page.getByLabel('비밀번호', { exact: true }).press('Tab');
    step.now = '로그인 누름 · 착지';
    const clickAt = Date.now();
    await page.getByRole('button', { name: '로그인', exact: true }).click();
    let notices = 0;
    let landed = null;
    const end = Date.now() + 60000;
    while (Date.now() < end) {
      if (await closeDeviceNotice(page)) notices += 1;
      const p = pathOnly(page.url());
      if (p !== LOGIN_PATH && kb.docs.some((d) => d.path === p && d.end === '200')) { landed = p; break; }
      await K.sleep(500);
    }
    if (!landed) throw new K.KitStepError(`착지 못 함(60초) · 지금 ${pathOnly(page.url())} · 로그인 응답 ${kb.login.seen}회 status=${kb.login.status}`);
    const landMs = Date.now() - clickAt;
    await K.sleep(BACK_LAND_MS);
    const docsBefore = kb.docs.length;
    step.now = '표지 두기 · 뒤로 가기 · 45초 관찰';
    const flag = await K.withTimeout(page.evaluate((k) => { sessionStorage.setItem(k, 'B'); return 'ok'; }, STALL_FLAG), 5000, '표지 두기')
      .then((v) => v, (e) => (e instanceof K.KitStepError ? L.sanitize(e.message, 60) : L.errorName(e)));
    const backAt = Date.now();
    const back = await page.goBack({ waitUntil: 'commit', timeout: 20000 })
      .then((r) => (r ? `응답 ${r.status()}` : '응답 null(복원 또는 같은 문서)'), (e) => `실패 ${L.errorName(e)}`);
    await K.sleep(Math.max(0, backAt + STALL_OBS_MS - Date.now()));
    const newDocs = kb.docs.slice(docsBefore);
    // 복원 때 앞 문서의 첫 pageshow(persisted=거짓) 줄이 뒤늦게 같이 들어올 수 있어 마지막 pageshow 를 본다(측정 m1032 1회째 고침 꼴)
    const showAfter = lines.filter((x) => x.at >= backAt - 50 && x.t.startsWith(`${STALL_TAG} pageshow`)).pop();
    const persisted = showAfter ? /persisted=true/.test(showAfter.t) : null;
    const loginDocAfter = newDocs.some((d) => d.path === LOGIN_PATH);
    const samples = stallSamples(lines, 'B', backAt);
    const last = samples[samples.length - 1] || null;
    // ⬛ [낡은 줄 · 고침 3 전] const fb = samples.find(formBack) || null;
    const fall = stallSum(samples); // 🔴 고침 3 — 물러남 = 진행 그림 표본 뒤의 첫 입력 칸
    step.now = '아이디 · 비밀번호 넣기(누르지 않음)';
    const usable = persisted === true ? await formUsable(page, ID.fresh, st.freshPw) : { on: false, why: '복원 안 됨 — 안 넣음' };
    const o = {
      persisted, loginDocAfter, samples: samples.length, last, btnOn: usable.on, docsAfter: newDocs.length,
      // ⬛ [낡은 줄 · 고침 3 전] fallBackMs: fb ? fb.at - backAt : null, // 기록 — 뒤로 가기부터 물러남까지
      // ⬛ [낡은 줄 · 고침 4 전 · 받은 때(at) 로 셈] prog: fall.prog, formBefore: fall.formBefore, fallClickMs: fall.fallAt === null ? null : fall.fallAt - clickAt,
      // ⬛ [낡은 줄 · 고침 4 전]   fallRefMs: fall.fallAt === null ? null : fall.fallAt - backAt,
      // 🔴 고침 3 + 고침 4(§8-15 ① ④) — 판정 칸: 진행 그림 수 · 앞선 입력 칸 수 · **물러남 전 두 꼴 밖 수** · 물러남 시각(뒤로 가기부터 = 화면 안 눈금 ·
      //   누름부터 = 하네스가 잰 「누름 → 뒤로 가기」(착지 + 기다림) + 화면 안 눈금)
      prog: fall.prog, formBefore: fall.formBefore, other: fall.other,
      fallRefMs: fall.fallRefMs, fallClickMs: fall.fallRefMs === null ? null : (backAt - clickAt) + fall.fallRefMs,
    };
    console.log(`K 닫힌문 장면 back-restore 브라우저 ${st.brBNote} · 착지 ${landed} +${landMs}ms · 안내 닫음 ${notices} · 표지 ${flag} · goBack ${L.sanitize(back, 60)}`
      + ` · 뒤 문서 ${L.sanitize(newDocs.map((d) => `${d.path}=${d.end}`).join(' > ') || '없음', 200)}`
      + ` · 마지막 pageshow ${showAfter ? L.sanitize(showAfter.t.replace(STALL_TAG, '').trim(), 80) : '못 봄'}`);
    // 🔴 고침 4(§8-15 ① ④) — 두 꼴 밖 수 · 그 시각 · at 기준 값(기록)을 같이 찍는다
    console.log(`K 닫힌문 장면 back-restore 표본 ${o.samples} · 진행 그림 ${o.prog} · 앞선 입력 칸 ${o.formBefore}`
      + ` · 두 꼴 밖 ${o.other}${o.other > 0 ? `(눈금 ${fall.otherWhen.join(',')}ms)` : ''} · 물러남 누름 +${o.fallClickMs}ms 뒤로 가기 +${o.fallRefMs}ms(화면 안 눈금)`
      + ` · 받은 때 기준 뒤로 가기 +${fall.fallAt === null ? null : fall.fallAt - backAt}ms(기록) · 끝 ${stallShow(last)} · 단추 ${usable.why} · 복원 뒤 문서 요청 ${o.docsAfter}`);
    const got = { persisted, loginDocAfter, samples: o.samples, last: stallShow(last), btnOn: o.btnOn, docsAfter: o.docsAfter, landMs, prog: o.prog, formBefore: o.formBefore,
      // 🔴 고침 4 — other · otherWhen · noT 더함 · fallRefAtMs(받은 때 기준) 는 기록만
      other: o.other, otherWhen: fall.otherWhen, noT: fall.noT, fallRefAtMs: fall.fallAt === null ? null : fall.fallAt - backAt,
      fallClickMs: o.fallClickMs, fallRefMs: o.fallRefMs };
    if (persisted !== true || loginDocAfter) {
      recDevice(st, 'backRestore', { persisted, loginDocAfter, browser: st.brBNote });
    } else if (fall.noT > 0) {
      // 🔴 고침 7 — 눈금을 못 읽은 표본이 있으면 **측정 자체를 믿을 수 없다** ⇒ 제품 신호 검사보다 먼저 장치로 적는다(종전 아래 있던 갈림을 위로 올림).
      recDevice(st, 'backRestore', { noT: fall.noT, samples: o.samples });
    } else if (productSideFail(o)) {
      // 🔴 고침 7(HQA 질문 2) — 느린 CI 로 만들 수 없는 제품 쪽 신호가 있으면 **장치보다 먼저 판정으로** 보낸다 ⇒ 🔴시험 빨강(재실행 금지).
      const pass = JUDGE.backRestore(o);
      console.log(`K 닫힌문 장면 back-restore 판정=${pass} · 제품 쪽 신호로 먼저 판정(fallRefMs ${o.fallRefMs} · 단추 ${o.btnOn} · 두 꼴 밖 ${o.other} · 착지 ${landMs})`);
      rec(st, 'backRestore', { pass, got });
    } else if (!backLandOk(landMs)) {
      // 🔴 고침 4(§8-15 ② · [4] P2-3) — 착지가 BACK_LAND_MAX_MS 보다 늦으면 복원 때 이미 제품 30초가 지나 첫 표본부터 입력 칸이 된다.
      //   느린 CI 탓이라 합격으로도 빨강으로도 세지 않는다(불성립 = 장치).
      recDevice(st, 'backRestore', { landMs, 상한: BACK_LAND_MAX_MS, 까닭: '착지가 늦어 복원 때 이미 30초 지남 — 판정 성립 안 됨', browser: st.brBNote });
    // ⬛ [낡은 자리 · 고침 7 전 · 이 갈림은 위(제품 신호 검사 앞)로 올라갔다 — 여기 남겨 두면 닿지 않는 죽은 가지다]
    // ⬛ } else if (fall.noT > 0) { recDevice(st, 'backRestore', { noT: fall.noT, samples: o.samples });
    } else if (fallClickTooLate(o)) {
      // 🔴 고침 5(§8-16 ③) — 누름 기준 상한을 판정에서 뺀 자리. 누름부터 물러남까지가 FALL_CLICK_DEV_MS 를 넘으면 불성립(장치 · 합격 0 · 빨강 0).
      //   착지 5.5 ~ 20초(= 누름 40 000 ~ 54 500)는 이제 거짓 빨강이 아니라 **정상 참**이고, 60 000 밖만 불성립이다.
      //   🔴 고침 6([4] P2-1 · P2-2) — 불성립 = 합격 0 · **빨강 1 · 재실행 1회까지**(빨강 0 아님) · `fallRefMs` 가 기준 상한 안일 때만 불성립(밖이면 판정으로 보내 빨강).
      recDevice(st, 'backRestore', { fallClickMs: o.fallClickMs, 상한: FALL_CLICK_DEV_MS, landMs, 까닭: '누름부터 물러남까지가 관찰 창을 넘게 늦음 — 판정 성립 안 됨', browser: st.brBNote });
    } else {
      const pass = JUDGE.backRestore(o);
      console.log(`K 닫힌문 장면 back-restore 판정=${pass}`);
      rec(st, 'backRestore', { pass, got });
    }
  } catch (e) {
    dev(st, 'backRestore', step, e);
  } finally {
    if (kb) {
      await tokFromStore(kb);
      await closeKb(st, kb);
    }
  }
}

// ── 🔴 갈래 T 장면 — 기존 직원 재로그인 G4 · 로그인 상태로 /login 직접 G5 ──
async function sceneRelogin(st) {
  const step = { now: '준비 확인' };
  let kb = null;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    step.now = '브라우저 열기 · 화면 로그인';
    kb = await openCtx(st, 'S3RELOG');
    const s = await loginScreen(kb, ID.fresh, st.freshPw);
    if (kb.login.seen === 0 || kb.login.terms !== false) {
      throw new K.KitStepError(`재로그인 상태 아님(로그인 응답 ${kb.login.seen}회 · 약관 필요=${kb.login.terms} · status=${kb.login.status})`);
    }
    const docs = await docsNow(kb);
    // ⬛ [낡은 줄 · B2 고침 1 이전] const o = { where: s.where, path: s.path, docs, loginRedirectToWelcome: kb.login.redirect, deviceNew: kb.login.deviceNew };
    // 🔴 B2 고침 1 ④(N4) — 착지 +3초 기다린 뒤 세 겹을 잰다(사이드바 부름보다 먼저 재면 공짜 초록)
    await K.sleep(Math.max(0, s.landAt + 3000 - Date.now()));
    const sn = snackTally(await seenSnacks(kb.page));
    const o = { where: s.where, path: s.path, docs, loginRedirectToWelcome: kb.login.redirect, deviceNew: kb.login.deviceNew,
      f403n: kb.gt.f403n, h403: kb.gt.h403, f403list: [...kb.gt.f403], mcReq: kb.gt.mcReq, ...sn };
    const pass = JUDGE.relogin(o);
    // ⬛ [낡은 줄 · B2 고침 1 이전] console.log(`K 닫힌문 장면 relogin-home 판정=${pass} · 착지 ${o.where}@${L.sanitize(String(o.path), 80)} · 문서 ${L.sanitize(docs.join(' > ') || '없음', 300)} · 첫 로그인=${o.loginRedirectToWelcome} · 새 기기=${o.deviceNew}`);
    console.log(`K 닫힌문 장면 relogin-home 판정=${pass} · 착지 ${o.where}@${L.sanitize(String(o.path), 80)} · 문서 ${L.sanitize(docs.join(' > ') || '없음', 300)} · 첫 로그인=${o.loginRedirectToWelcome} · 새 기기=${o.deviceNew}`
      + ` · 403 수 ${o.f403n} · 처리기 경고 ${o.h403} · 처리기 알림 ${o.forbidSeen} · 뜬 알림 보기 실패 ${o.seenErr} · 메인PC 표 요청 ${o.mcReq} · 403 ${L.sanitize(o.f403list.join(', ') || '없음', 200)}`);
    // ⬛ [낡은 줄 · B2 고침 1 이전] rec(st, 'relogin', { pass, got: pass ? o : { ...o, dx: diag(kb, { noticeClosed: s.noticeClosed }) } });
    //   🔴 B2 고침 1 ④ — got 은 판정 칸 먼저 · 알림 글은 소독 글자로(gotOf)
    const got = gotOf(o, ['where', 'path', 'docs', 'f403n', 'h403', 'forbidSeen', 'seenErr', 'mcReq', 'loginRedirectToWelcome', 'deviceNew', 'seenSnacks', 'f403list']);
    rec(st, 'relogin', { pass, got: pass ? got : { ...got, dx: diag(kb, { noticeClosed: s.noticeClosed }) } });
  } catch (e) {
    dev(st, 'relogin', step, e);
  }
  const step2 = { now: '직접 /login' };
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 재로그인 장면이 앞에서 섰다(${step.now})`);
    await DC.closeBriefing(kb.page, kb.br, 3000);
    kb.navs.length = 0;
    kb.dx.docs.length = 0;
    gtReset(kb);
    await kb.page.goto(`${K.BASE}${LOGIN_PATH}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    const s = await DC.settleScreen(kb.page, 60000);
    // 🔴 B2 고침 1 ④(N4 「loginDirect 검토」) — 착지 +3초 뒤 세 겹
    const landAt = Date.now();
    const docs = await docsNow(kb);
    // ⬛ [낡은 줄 · B2 고침 1 이전] const o = { where: s.where, path: s.path, docs };
    await K.sleep(Math.max(0, landAt + 3000 - Date.now()));
    const sn = snackTally(await seenSnacks(kb.page));
    const o = { where: s.where, path: s.path, docs, f403n: kb.gt.f403n, h403: kb.gt.h403, f403list: [...kb.gt.f403], ...sn };
    const pass = JUDGE.loginDirect(o);
    // ⬛ [낡은 줄 · B2 고침 1 이전] console.log(`K 닫힌문 장면 login-direct 판정=${pass} · 착지 ${o.where}@${L.sanitize(String(o.path), 80)} · 문서 ${L.sanitize(docs.join(' > ') || '없음', 300)}`);
    console.log(`K 닫힌문 장면 login-direct 판정=${pass} · 착지 ${o.where}@${L.sanitize(String(o.path), 80)} · 문서 ${L.sanitize(docs.join(' > ') || '없음', 300)}`
      + ` · 403 수 ${o.f403n} · 처리기 경고 ${o.h403} · 처리기 알림 ${o.forbidSeen} · 뜬 알림 보기 실패 ${o.seenErr}`);
    // ⬛ [낡은 줄 · B2 고침 1 이전] rec(st, 'loginDirect', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
    const got = gotOf(o, ['where', 'path', 'docs', 'f403n', 'h403', 'forbidSeen', 'seenErr', 'seenSnacks', 'f403list']);
    rec(st, 'loginDirect', { pass, got: pass ? got : { ...got, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'loginDirect', step2, e);
  } finally {
    if (kb) await closeKb(st, kb);
  }
}

// ── 🔴 갈래 T 장면 — 새 기기 알림 20초 열어 둠(장면 G 줄 · §8-2 A-①) ──
//   [최신버젼업데이트] 로 갈 곳을 /data/update 로 둔다 — 안전망이 15초에 / 로 보내면 갈 곳이 바뀌어 빨강(종전 꼴 = 알림 사라짐 · /).
//   장치 자리 잡기(settleScreen)는 알림을 바로 닫으므로 20초 동안은 쓰지 않고 직접 본다.
async function sceneDialog(st) {
  const step = { now: '준비 확인' };
  let kb = null;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    step.now = '새 기기 꼴 창 열기 · [최신버젼업데이트]';
    kb = await openCtx(st, 'S3DLG', D1_CTX);
    const page = kb.page;
    await page.goto(`${K.BASE}${LOGIN_PATH}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    await page.getByLabel('아이디', { exact: true }).fill(ID.fresh, { timeout: 60000 });
    await page.getByLabel('비밀번호', { exact: true }).fill(st.freshPw);
    await page.getByLabel('비밀번호', { exact: true }).press('Tab');
    // ⬛ [낡은 줄 · DF-E-382 (PL-206 · PL-247)] 「창 0 기대」로 바뀌어 [최신버젼업데이트] 갈 곳(/data/update) 꼴을 쓰지 않는다 — 착지 = 본 화면 /(설계 §3 C 시험)
    // ⬛ await page.getByRole('button', { name: UPDATE_BTN }).first().click({ timeout: 60000 });
    // ⬛ if (!(await seen(page, UPDATE_NOTICE, 10000))) throw new K.KitStepError('[최신버젼업데이트] 누름 안내가 안 뜸(단추가 안 눌림)');
    kb.navs.length = 0;
    kb.dx.docs.length = 0; kb.dx.fails.length = 0; kb.dx.failCount = 0; kb.dx.unhandled.length = 0;
    gtReset(kb);
    // ⬛ [낡은 줄 · DF-E-382] step.now = '로그인 누름 · 새 기기 알림 기다림';
    step.now = '로그인 누름 · 새 기기 알림이 안 뜨는지 지켜봄(DF-E-382)';
    await page.getByRole('button', { name: '로그인', exact: true }).click();
    const dlg = page.locator('.mud-dialog', { hasText: DEVICE_NOTICE_TITLE }).first();
    // ⬛ [낡은 줄 · DF-E-382] const shown = await dlg.waitFor({ state: 'visible', timeout: TEXT_MS }).then(() => true, () => false);
    // 🔴 DF-E-382 — 지켜보는 시간 10초(옛 창은 로그인 응답 직후 떴다) · 그동안 한 번이라도 보이면 「보임」
    let shown = false;
    const wend = Date.now() + 10000;
    while (Date.now() < wend) {
      if (await dlg.isVisible().catch(() => false)) { shown = true; break; }
      await K.sleep(250);
    }
    const lend = Date.now() + 10000;
    while (kb.login.seen === 0 && Date.now() < lend) await K.sleep(250);
    await K.waitMasked(kb.tok);
    // ⬛ [낡은 줄 · DF-E-382] if (!shown && kb.login.deviceNew !== true) {
    // ⬛ [낡은 줄 · DF-E-382]   throw new K.KitStepError(`못 만듦 — 새 기기 꼴 아님(로그인 응답 ${kb.login.seen}회 · 새 기기=${kb.login.deviceNew} · status=${kb.login.status})`);
    // ⬛ [낡은 줄 · DF-E-382] }
    // 🔴 DF-E-382 — 로그인 응답을 못 봤으면 판정 재료가 없다(못 만듦) · 새 기기=true 는 판정에서 빨강(못 만듦 아님)
    if (kb.login.seen === 0) {
      throw new K.KitStepError(`못 만듦 — 로그인 응답을 못 봄(status=${kb.login.status})`);
    }
    // ⬛ [낡은 줄 · DF-E-382] 알림 20초 열어 둠 · [확인] 누름 — 창 0 기대라 열어 둘 창이 없다. 칸 값만 같은 이름으로 남긴다(기록 꼴 유지).
    // ⬛ step.now = '알림 20초 열어 둠';
    // ⬛ const t0 = Date.now();
    // ⬛ let lostAtMs = shown ? null : 0;
    // ⬛ let docsDuringHold = 0;
    // ⬛ while (shown && Date.now() - t0 < HOLD_MS) {
    // ⬛   await K.sleep(500);
    // ⬛   const vis = await dlg.isVisible().catch(() => false);
    // ⬛   if (!vis && lostAtMs === null) lostAtMs = Date.now() - t0;
    // ⬛   docsDuringHold = Math.max(docsDuringHold, kb.dx.docs.length);
    // ⬛ }
    // ⬛ const heldMs = shown ? Date.now() - t0 : 0;
    // ⬛ step.now = '알림 [확인]';
    // ⬛ let clicked = false;
    // ⬛ if (shown && lostAtMs === null) {
    // ⬛   await dlg.getByRole('button', { name: '확인', exact: true }).click({ timeout: 10000 });
    // ⬛   clicked = true;
    // ⬛ }
    const lostAtMs = null;
    const heldMs = 0;
    const docsDuringHold = 0;
    const clicked = false;
    // 🔴 DF-E-382 — 창이 떴으면(되돌림 꼴) 자리 잡기 전에 기록만 남긴다 · 누르지 않는다(누르면 「창 0」 판정이 흐려진다)
    if (shown) console.log('K 닫힌문 장면 device-dialog-20s 「기기 등록 안내」 창이 떴다 — DF-E-382 되돌림 꼴(빨강)');
    const s = await DC.settleScreen(page, 90000);
    const lk = await landLook(kb, Date.now());
    const docs = await docsNow(kb);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const o = gather(kb, s, lk, docs, { dialogShown: shown, lostAtMs, heldMs, docsDuringHold, clicked, deviceNew: kb.login.deviceNew });
    const sn = snackTally(await seenSnacks(kb.page)); // 🔴 갈래 B2(D17 ⓒ)
    const o = gather(kb, s, lk, docs, { dialogShown: shown, lostAtMs, heldMs, docsDuringHold, clicked, deviceNew: kb.login.deviceNew, ...sn });
    const pass = JUDGE.dialog(o);
    sceneLog(kb, 'device-dialog-20s', { ...o, pass });
    console.log(`K 닫힌문 장면 device-dialog-20s 알림 보임=${shown} · 사라짐 ${lostAtMs === null ? '없음' : `+${lostAtMs}ms`} · 열어 둔 ${heldMs}ms · 그동안 문서 ${docsDuringHold} · [확인] ${clicked}`);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const got = gotOf(o, ['dialogShown', 'lostAtMs', 'heldMs', 'docsDuringHold', 'clicked', 'where', 'path', 'docs', 'band3', 'band10', 'appErr']);
    // ⬛ [낡은 줄 · B2 고침 1 이전] const got = gotOf(o, ['dialogShown', 'lostAtMs', 'heldMs', 'docsDuringHold', 'clicked', 'where', 'path', 'docs', 'band3', 'band10', 'appErr', 'f403n', 'h403', 'forbidSeen', 'f403list']);
    const got = gotOf(o, ['dialogShown', 'lostAtMs', 'heldMs', 'docsDuringHold', 'clicked', 'where', 'path', 'docs', 'band3', 'band10', 'appErr', 'f403n', 'h403', 'forbidSeen', 'seenErr', 'mcReq', 'f403list']);
    rec(st, 'dialog', { pass, got: pass ? got : { ...got, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'dialog', step, e);
  } finally {
    if (kb) await closeKb(st, kb);
  }
}

// 대시보드 조회 주소만(가로챔 걸기 · 풀기에 같은 판별 함수 — unroute 는 같은 것이어야 풂)
const IS_DASH = (u) => u.pathname === SALES_FIN_PATHS[0];
// 🔴 갈래 B2 — 결재 대기 주소만(양성 대조 가로챔 · 걸기 · 풀기에 같은 함수)
const IS_APPROVAL_PENDING = (u) => u.pathname === APPROVAL_PENDING_PATH;
// ── 🔴 갈래 T 장면 — 대표 첫 화면 G8 · G8+ · 처리한 예외 G11(대시보드 조회 503 가로챔) ──
async function sceneOwner(st) {
  const step = { now: '대표 비번 확인' };
  let kb = null;
  try {
    if (!PW.parent) throw new K.KitStepError('못 만듦 — 대표 비번 환경 칸 비어 있음');
    step.now = '브라우저 열기 · 대표 화면 로그인';
    kb = await openCtx(st, 'S3O1');
    // ⬛ [낡은 줄 · B2 고침 1 이전] const s = await loginScreen(kb, ID.parent, PW.parent);
    // 🔴 B2 고침 1 ⑤(N5) — 큰 카드 기다림을 누름 전부터 걸어 둠(locator 기다림은 문서 이동을 건너 이어짐) · 보인 시각만 받음
    let heroP = null;
    const s = await loginScreen(kb, ID.parent, PW.parent, {
      beforeClick: async (k) => {
        heroP = k.page.locator('.hp-kpi-hero').first().waitFor({ state: 'visible', timeout: 60000 })
          .then(() => Date.now(), (e) => { console.log(`K 닫힌문 큰 카드 안 보임(누름 + 60초) ${L.errorName(e)}`); return null; });
      },
    });
    if (kb.login.seen === 0 || kb.login.terms !== false) {
      throw new K.KitStepError(`대표 로그인 상태 이상(로그인 응답 ${kb.login.seen}회 · 약관 필요=${kb.login.terms} · status=${kb.login.status})`);
    }
    // 🔴 갈래 B2(D18 R-④ B-① 빈 시간 · 기록만 · 판정 아님) — 착지 → 큰 카드 보임 ms. 흰 띠 보기(+3 · +10초) 시각을 밀지 않게 같이 돌린다.
    // ⬛ [낡은 줄 · B2 고침 1 이전] const heroP = kb.page.locator('.hp-kpi-hero').first().waitFor({ state: 'visible', timeout: 15000 })
    // ⬛ [낡은 줄 · B2 고침 1 이전]   .then(() => Date.now() - s.landAt, (e) => { console.log(`K 닫힌문 큰 카드 안 보임(15초) ${L.errorName(e)}`); return null; });
    //   🔴 B2 고침 1 ⑤ — 0점 = 착지(자리 잡기 끝) → 로그인 누름(위 beforeClick). CI 3ms = 잴 것이 없던 0점이었다.
    const bf = await briefLook(kb.page); // 🔴 20261225 갈래 B(⑫ · G-8) — 닫기 전에 본다
    await DC.closeBriefing(kb.page, kb.br, 3000);
    const lk = await landLook(kb, s.landAt);
    const cd = await cards(kb.page);
    const docs = await docsNow(kb);
    // ⬛ [낡은 줄 · B2 고침 1 이전] const heroMs = await heroP;
    const heroAt = heroP ? await heroP : null;
    const heroMs = heroAt === null ? null : heroAt - s.clickAt; // 누름 → 큰 카드 보임(ms · 기록만)
    console.log(`K 닫힌문 장면 owner-home 빈 시간(기록) 누름 → 큰 카드 ${heroMs === null ? '못 봄' : `${heroMs}ms`} · 누름 → 착지 ${s.landAt - s.clickAt}ms`);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const o = gather(kb, s, lk, docs, { hero: cd.hero, labels: cd.labels, notice: cd.notice, permAlert: cd.permAlert });
    const o = gather(kb, s, lk, docs, { hero: cd.hero, labels: cd.labels, notice: cd.notice, permAlert: cd.permAlert, heroMs, ...snackTally(await seenSnacks(kb.page)), ...bf, ...(await calLook(kb.page)) });
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const pass = JUDGE.owner(o);
    const pass = JUDGE.owner(o) && CAL_JUDGE.open(o);
    sceneLog(kb, 'owner-home', { ...o, pass });
    console.log(`K 닫힌문 장면 owner-home ${calShow(o)}`);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const got = gotOf(o, ['where', 'path', 'hero', 'labels', 'notice', 'band3', 'band10', 'appErr', 'permAlert', 'docs']);
    // ⬛ [낡은 줄 · B2 고침 1 이전] const got = gotOf(o, ['where', 'path', 'hero', 'labels', 'notice', 'band3', 'band10', 'appErr', 'permAlert', 'heroMs', 'docs']);
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const got = gotOf(o, ['where', 'path', 'hero', 'labels', 'notice', 'band3', 'band10', 'appErr', 'mcReq', 'permAlert', 'heroMs', 'docs']);
    const got = gotOf(o, ['where', 'path', 'hero', 'labels', 'notice', 'calDenied', 'briefDenied', 'briefNoView', 'band3', 'band10', 'appErr', 'mcReq', 'permAlert', 'heroMs', 'docs']);
    rec(st, 'owner', { pass, got: pass ? got : { ...got, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'owner', step, e);
  }
  const step2 = { now: '대시보드 조회 503 가로챔 · 첫 화면 다시 열기' };
  let h503 = null;
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 대표 장면이 앞에서 섰다(${step.now})`);
    const hit = { n: 0 };
    h503 = (route) => {
      hit.n += 1;
      return route.fulfill({ status: 503, contentType: 'application/json', body: '{}' });
    };
    await kb.page.route(IS_DASH, h503);
    kb.navs.length = 0;
    kb.dx.docs.length = 0; kb.dx.fails.length = 0; kb.dx.failCount = 0; kb.dx.unhandled.length = 0;
    gtReset(kb);
    await kb.page.goto(`${K.BASE}${HOME_PATH}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    const s = await DC.settleScreen(kb.page, 60000);
    const landAt = Date.now();
    await DC.closeBriefing(kb.page, kb.br, 3000);
    const lk = await landLook(kb, landAt);
    const failSnack = lk.snacks.filter((t) => String(t).includes(DASH_FAIL_TEXT)).length;
    const o = gather(kb, s, lk, await docsNow(kb), { routeHits: hit.n, failSnack });
    const pass = JUDGE.owner503(o);
    sceneLog(kb, 'owner-503', { ...o, pass });
    const got = gotOf(o, ['routeHits', 'failSnack', 'band3', 'band10', 'warnDash', 'appErr', 'snacks', 'where', 'path']);
    rec(st, 'owner503', { pass, got: pass ? got : { ...got, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'owner503', step2, e);
  } finally {
    if (kb && h503) await kb.page.unroute(IS_DASH, h503).catch((e) => console.log(`K 닫힌문 503 가로챔 풀기 실패 ${L.errorName(e)}`));
    // ⬛ [낡은 줄 · 갈래 B2 이전] if (kb) await closeKb(st, kb);  — 🔴 갈래 B2 세션 닫기는 셋째 장면(owner-json) 끝으로
  }
  // 🔴 갈래 B2(D18 R-③ · D17 양성 대조) — 같은 대표 세션 · 대시보드 조회만 200 + JSON 아닌 본문(일반 catch) · 결재 대기만 403
  const step3 = { now: '대시보드 JSON 아닌 본문 · 결재 대기 403 가로챔 · 첫 화면 다시 열기' };
  let hJson = null;
  let hCtl = null;
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 대표 장면이 앞에서 섰다(${step.now})`);
    const hit = { dash: 0, ctl: 0 };
    hJson = (route) => {
      hit.dash += 1;
      return route.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', body: '<!doctype html><title>x</title>' });
    };
    hCtl = (route) => {
      hit.ctl += 1;
      return route.fulfill({ status: 403, contentType: 'application/json', body: '{}' });
    };
    await kb.page.route(IS_DASH, hJson);
    await kb.page.route(IS_APPROVAL_PENDING, hCtl);
    kb.navs.length = 0;
    kb.dx.docs.length = 0; kb.dx.fails.length = 0; kb.dx.failCount = 0; kb.dx.unhandled.length = 0;
    gtReset(kb);
    await kb.page.goto(`${K.BASE}${HOME_PATH}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    const s = await DC.settleScreen(kb.page, 60000);
    const landAt = Date.now();
    await DC.closeBriefing(kb.page, kb.br, 3000);
    const lk = await landLook(kb, landAt);
    const failSnack = lk.snacks.filter((t) => String(t).includes(DASH_FAIL_TEXT)).length;
    const sn = snackTally(await seenSnacks(kb.page));
    const o = gather(kb, s, lk, await docsNow(kb), { routeHits: hit.dash, ctlHits: hit.ctl, failSnack: Math.max(failSnack, sn.seenSnacks.filter((t) => t.includes(DASH_FAIL_TEXT)).length), ...sn });
    const pass = JUDGE.ownerJson(o);
    sceneLog(kb, 'owner-json', { ...o, pass });
    // ⬛ [낡은 줄 · B2 고침 1 이전] const got = gotOf(o, ['routeHits', 'ctlHits', 'failSnack', 'failSnackErr', 'warnJson', 'h403', 'forbidSeen', 'outsideAllow', 'band3', 'band10', 'warnDash', 'appErr', 'seenSnacks', 'where', 'path']);
    //   🔴 B2 고침 1 ③(N3) — 판정에 든 f403n 을 got 에도
    const got = gotOf(o, ['routeHits', 'ctlHits', 'failSnack', 'failSnackErr', 'warnJson', 'f403n', 'h403', 'forbidSeen', 'outsideAllow', 'band3', 'band10', 'warnDash', 'appErr', 'seenSnacks', 'where', 'path']);
    rec(st, 'ownerJson', { pass, got: pass ? got : { ...got, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'ownerJson', step3, e);
  } finally {
    if (kb && hJson) await kb.page.unroute(IS_DASH, hJson).catch((e) => console.log(`K 닫힌문 JSON 아닌 본문 가로챔 풀기 실패 ${L.errorName(e)}`));
    if (kb && hCtl) await kb.page.unroute(IS_APPROVAL_PENDING, hCtl).catch((e) => console.log(`K 닫힌문 결재 대기 403 가로챔 풀기 실패 ${L.errorName(e)}`));
    await sceneCompanyPlan(st, kb); // DF-E-001-⑥ — 같은 대표 세션(새 로그인 0) · 세션은 아래에서 닫는다
    await sceneOwnerMenus(st, kb); // 20261227 (⑬ · G-15) — 같은 대표 세션
    if (kb) await closeKb(st, kb);
  }
}

// ── DF-E-001-⑥ · ③ (12-25) 회사 정보의 요금제 · 인원 = 계정 화면 값 · 옛 기기 등록 글 0 · 조회 실패면 기존 글 ──
async function companyLook(page) {
  await page.goto(`${K.BASE}/settings/user-info`, { waitUntil: 'domcontentloaded', timeout: 60000 });
  await page.getByText('구독정보 (읽기 전용)', { exact: true }).waitFor({ state: 'visible', timeout: 60000 });
  return K.withTimeout(page.evaluate(({ fallback, olds }) => {
    const text = (sel) => { const e = document.querySelector(sel); return e ? String(e.textContent || '').replace(/\s+/g, ' ').trim() : null; };
    const body = String(document.body.innerText || '');
    const seats = /^(\d+) ?명$/.exec(text('[data-testid="company-plan-seats"]') || '');
    return {
      plan: text('[data-testid="company-plan-name"]'),
      seats: seats ? Number(seats[1]) : null,
      fallback: body.includes(fallback) ? 1 : 0,
      oldText: olds.filter((t) => body.includes(t)).length,
      deviceBtn: Array.from(document.querySelectorAll('button')).some((b) => b.getClientRects().length > 0 && String(b.innerText || '').includes('접속기기 확인')),
    };
  }, { fallback: PLAN_FALLBACK, olds: DEVICE_OLD_TEXTS }), K.EVAL_MS, '회사 정보 보기');
}
async function sceneCompanyPlan(st, kb) {
  const step = { now: '계정 화면 값 읽기' };
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError('로그인 세션 없음 — 대표 장면이 앞에서 섰다');
    await kb.page.goto(`${K.BASE}/users`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    await kb.page.locator('.hitpan-kpi-label', { hasText: '구독티어' }).first().waitFor({ state: 'visible', timeout: 60000 });
    const users = await K.withTimeout(kb.page.evaluate(() => {
      const val = (label) => {
        const l = Array.from(document.querySelectorAll('.hitpan-kpi-label')).find((e) => String(e.textContent || '').trim() === label);
        const v = l && l.parentElement ? l.parentElement.querySelector('.hitpan-kpi-value') : null;
        return v ? String(v.textContent || '').trim() : null;
      };
      const m = /^\d+ \/ (\d+)$/.exec(val('계정사용한도') || '');
      return { tier: val('구독티어'), limit: m ? Number(m[1]) : null };
    }), K.EVAL_MS, '계정 화면 보기');
    step.now = '회사 정보 열기';
    const o = { ...users, ...(await companyLook(kb.page)), band: await errBand(kb.page) };
    const pass = JUDGE.companyPlan(o);
    rec(st, 'companyPlan', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'companyPlan', step, e);
  }
  const step2 = { now: '계정 한도 조회 503 가로챔 · 회사 정보 다시 열기' };
  let h503 = null;
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError('로그인 세션 없음 — 대표 장면이 앞에서 섰다');
    let hits = 0;
    h503 = (route) => {
      hits += 1;
      return route.fulfill({ status: 503, contentType: 'application/json', body: '{}' });
    };
    await kb.page.route(IS_SEATS, h503);
    const look503 = await companyLook(kb.page);
    const o = { routeHits: hits, ...look503, band: await errBand(kb.page) };
    const pass = JUDGE.companyPlan503(o);
    rec(st, 'companyPlan503', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'companyPlan503', step2, e);
  } finally {
    if (kb && h503) await kb.page.unroute(IS_SEATS, h503).catch((e) => console.log(`K 닫힌문 계정 한도 503 가로챔 풀기 실패 ${L.errorName(e)}`));
  }
}

// ── 20261229 (⑭ · 결함 10) 화면 문 — 권한 0 이면 안내 한 장 · 「인사」 조회면 사원관리 목록 ──
async function doorLook(page) {
  return K.withTimeout(page.evaluate(({ text, names }) => {
    const vis = (e) => e.getClientRects().length > 0;
    const main = document.querySelector('main.hitpan-content');
    return {
      notice: main && String(main.innerText || '').includes(text) ? 1 : 0,
      menu: Array.from(document.querySelectorAll('.hitpan-sidebar-aside a')).some(vis),
      rows: Array.from(document.querySelectorAll('main.hitpan-content tbody tr')).filter(vis).length,
      ownerButtons: Array.from(document.querySelectorAll('main.hitpan-content button, main.hitpan-content a.mud-button-root'))
        .filter((e) => vis(e) && names.includes(String(e.innerText || '').trim())).length,
    };
  }, { text: NO_PERMISSION, names: OWNER_BUTTONS }), K.EVAL_MS, '화면 문 보기');
}
async function sceneStaffDoors(st) {
  const step = { now: '준비 확인' };
  let kb = null;
  let where = null;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    const mine = `tenant_id = '${idOk(st.tid, '회사 번호')}' AND user_id = '${idOk(st.freshUid, '새 직원 번호')}'`;
    if (dbCount(`SELECT COUNT(*) FROM user_permissions WHERE ${mine} AND can_view = 1;`) !== 0) throw new K.KitStepError('못 만듦 — 준비 직원에게 조회 권한이 남아 있음');
    where = `${mine} AND menu_code = 'HR'`;
    step.now = '브라우저 열기 · 화면 로그인';
    kb = await openCtx(st, 'S3DOOR');
    await loginScreen(kb, ID.fresh, st.freshPw);
    if (kb.login.seen === 0 || kb.login.terms !== false) throw new K.KitStepError(`로그인 상태 이상(로그인 응답 ${kb.login.seen}회 · status=${kb.login.status})`);
    await DC.closeBriefing(kb.page, kb.br, 3000);
    gtReset(kb);
    const screens = [];
    for (const want of DOOR_PATHS) {
      step.now = `화면 열기 ${want}`;
      if (screens.length === 0) await kb.page.goto(`${K.BASE}${want}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
      else await kb.page.evaluate((p) => window.Blazor.navigateTo(p), want); // 앱 안 이동(다시 내려받기 0)
      await kb.page.waitForFunction(({ p, text }) => window.location.pathname === p
        && String((document.querySelector('main.hitpan-content') || {}).innerText || '').includes(text), { p: want, text: NO_PERMISSION }, { timeout: screens.length === 0 ? 60000 : 10000 })
        .catch((e) => console.log(`K 닫힌문 권한 안내 못 봄 ${want} ${L.errorName(e)}`));
      await K.sleep(700); // 안내가 떴다가 다른 곳으로 보내는지까지
      const v = await doorLook(kb.page);
      screens.push({ want, path: pathOnly(kb.page.url()), notice: v.notice, menu: v.menu });
    }
    const sn = snackTally(await seenSnacks(kb.page));
    const o = { screens, band: await errBand(kb.page), f403n: kb.gt.f403n, h403: kb.gt.h403, forbidSeen: sn.forbidSeen, seenErr: sn.seenErr };
    const pass = DOOR_JUDGE.noPermission(o);
    rec(st, 'staffNoPermission', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'staffNoPermission', step, e);
  }
  const step2 = { now: '앞 장면 확인' };
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 앞 장면이 섰다(${step.now})`);
    step2.now = '「인사」 조회만 켬(시험 DB 권한 한 줄)';
    const put = dbCount(`INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view) VALUES (UUID(), '${st.tid}', '${st.freshUid}', 'HR', 1); SELECT ROW_COUNT();`);
    if (put !== 1) throw new K.KitStepError(`못 만듦 — 권한 넣은 행 ${put}`);
    step2.now = '사원관리 열기';
    gtReset(kb);
    await kb.page.goto(`${K.BASE}${EMPLOYEES_PATH}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    await kb.page.locator('main.hitpan-content tbody tr').first().waitFor({ state: 'visible', timeout: 60000 });
    await K.sleep(3000); // 목록 뒤에 이어 부르는 요청 몫
    const v = await doorLook(kb.page);
    const sn = snackTally(await seenSnacks(kb.page));
    const o = {
      path: pathOnly(kb.page.url()), notice: v.notice, rows: v.rows, ownerButtons: v.ownerButtons,
      band: await errBand(kb.page), f403n: kb.gt.f403n, h403: kb.gt.h403, forbidSeen: sn.forbidSeen, seenErr: sn.seenErr,
    };
    const pass = DOOR_JUDGE.employeesView(o);
    rec(st, 'staffEmployeesView', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'staffEmployeesView', step2, e);
  } finally {
    if (kb) await closeKb(st, kb);
    if (where) {
      try {
        console.log(`K 닫힌문 장면 staff-doors 권한 행 지움 ${dbCount(`DELETE FROM user_permissions WHERE ${where}; SELECT ROW_COUNT();`)}`);
      } catch (e) {
        console.log(`K 닫힌문 인사 권한 행 지우기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 120) : L.errorName(e)}`);
      }
    }
  }
}

// ── 20261227 (⑬ · G-15) 상품 · BOM 화면 — 권한 줄대로 부르고 그리나 ──
async function menuOpen(kb, p, ready) {
  gtReset(kb);
  const reqs = [];
  const on = (req) => { if (reqs.length < 400) reqs.push(`${req.method()} ${pathOnly(req.url())}`); };
  kb.page.on('request', on);
  try {
    await kb.page.goto(`${K.BASE}${p}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    await ready(kb.page);
    await K.sleep(3000); // 표가 그려진 뒤 이어 부르는 요청(알림) 몫
    const shown = await K.withTimeout(kb.page.evaluate(({ item, denied, empty, btn }) => {
      const vis = (e) => e.getClientRects().length > 0;
      const body = String(document.body.innerText || '');
      return {
        rows: Array.from(document.querySelectorAll('tbody tr')).filter((e) => vis(e) && String(e.innerText || '').includes(item)).length,
        bomBtn: Array.from(document.querySelectorAll('button')).filter((e) => vis(e) && String(e.innerText || '').includes(btn)).length,
        table: Array.from(document.querySelectorAll('table')).some(vis),
        denied: body.includes(denied) ? 1 : 0,
        empty: body.includes(empty) ? 1 : 0,
      };
    }, { item: ITEM_NAME, denied: NO_BOM_VIEW, empty: BOM_EMPTY, btn: BOM_BTN }), K.EVAL_MS, '상품 · BOM 화면 보기');
    const sn = snackTally(await seenSnacks(kb.page));
    return {
      ...shown, band: await errBand(kb.page), f403n: kb.gt.f403n, h403: kb.gt.h403, forbidSeen: sn.forbidSeen, seenErr: sn.seenErr,
      alertReq: reqs.filter((r) => r === 'GET /api/bom/alerts').length, listReq: reqs.filter((r) => r === 'GET /api/bom').length,
    };
  } finally {
    kb.page.off('request', on);
  }
}
const itemsReady = (page) => page.getByText(ITEM_NAME, { exact: true }).first().waitFor({ state: 'visible', timeout: 60000 });
const bomReady = (page) => page.getByText(NO_BOM_VIEW, { exact: false }).or(page.locator('.hitpan-card table')).first().waitFor({ state: 'visible', timeout: 60000 });
const itemPrice = (st) => dbCount(`SELECT sale_price FROM items WHERE tenant_id = '${idOk(st.tid, '회사 번호')}' AND item_id = '${idOk(st.itemId, '상품 번호')}';`);

// 대표 — 앞 대표 장면의 창을 그대로 쓴다(새 로그인 0 · 닫기는 부른 쪽)
async function sceneOwnerMenus(st, kb) {
  const step = { now: '준비 확인' };
  try {
    if (!st.itemId) throw new K.KitStepError(`시험 상품 없음 — ${st.itemWhy}`);
    if (!kb || !kb.tok.access) throw new K.KitStepError('로그인 세션 없음 — 대표 장면이 앞에서 섰다');
    step.now = '상품 목록';
    const items = await menuOpen(kb, ITEMS_PATH, itemsReady);
    step.now = 'BOM 목록';
    const bom = await menuOpen(kb, BOM_PATH, bomReady);
    const o = { items, bom };
    const pass = MENU_JUDGE.owner(o);
    rec(st, 'ownerItemBom', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'ownerItemBom', step, e);
  }
}

// 직원 — 권한 한 줄(「상품마스터」)을 조회만 → 수정만으로 바꿔 가며 본다. 끝에 지운다(뒤 장면은 권한 0 직원 그대로).
async function sceneStaffMenus(st) {
  const step = { now: '준비 확인' };
  let kb = null;
  let where = null;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    if (!st.itemId) throw new K.KitStepError(`시험 상품 없음 — ${st.itemWhy}`);
    where = `tenant_id = '${idOk(st.tid, '회사 번호')}' AND user_id = '${idOk(st.freshUid, '새 직원 번호')}' AND menu_code = 'ITEM'`;
    step.now = '상품마스터 조회만 켬(시험 DB 권한 한 줄)';
    if (dbCount(`SELECT COUNT(*) FROM user_permissions WHERE ${where};`) !== 0) throw new K.KitStepError('못 만듦 — 상품마스터 권한 행이 이미 있음');
    const put = dbCount(`INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view) VALUES (UUID(), '${st.tid}', '${st.freshUid}', 'ITEM', 1); SELECT ROW_COUNT();`);
    if (put !== 1) throw new K.KitStepError(`못 만듦 — 권한 넣은 행 ${put}`);
    step.now = '브라우저 열기 · 화면 로그인';
    kb = await openCtx(st, 'S3MENU');
    await loginScreen(kb, ID.fresh, st.freshPw);
    if (kb.login.seen === 0 || kb.login.terms !== false) throw new K.KitStepError(`로그인 상태 이상(로그인 응답 ${kb.login.seen}회 · status=${kb.login.status})`);
    await DC.closeBriefing(kb.page, kb.br, 3000);
    step.now = '상품 목록';
    const items = await menuOpen(kb, ITEMS_PATH, itemsReady);
    step.now = 'BOM 목록';
    const bom = await menuOpen(kb, BOM_PATH, bomReady);
    const o = { items, bom };
    const pass = MENU_JUDGE.staffView(o);
    rec(st, 'staffItemView', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'staffItemView', step, e);
  }
  const step2 = { now: '앞 장면 확인' };
  try {
    if (!kb || !kb.tok.access) throw new K.KitStepError(`로그인 세션 없음 — 앞 장면이 섰다(${step.now})`);
    step2.now = '상품마스터 수정만 켬';
    const n = dbCount(`UPDATE user_permissions SET can_view = 0, can_update = 1 WHERE ${where}; SELECT ROW_COUNT();`);
    if (n !== 1) throw new K.KitStepError(`못 만듦 — 권한 바꾼 행 ${n}`);
    step2.now = '상품 상세 열기';
    gtReset(kb);
    let saveReq = 0;
    const on = (req) => { if (req.method() === 'PUT' && pathOnly(req.url()).startsWith('/api/items/')) saveReq += 1; };
    kb.page.on('request', on);
    try {
      await kb.page.goto(`${K.BASE}${ITEMS_PATH}/${st.itemId}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
      const back = await kb.page.waitForURL((u) => u.pathname === ITEMS_PATH, { timeout: 30000 }).then(() => true, () => false);
      if (!back) { // 상세가 열렸으면 사람이 하듯 이름을 넣고 저장까지 눌러 본다(저장 요청 · 값으로 잡음)
        await kb.page.getByLabel('상품명').first().fill(ITEM_NAME, { timeout: 5000 }).catch((e) => console.log(`K 닫힌문 상품명 칸 없음 ${L.errorName(e)}`));
        await kb.page.getByRole('button', { name: '저장', exact: true }).first().click({ timeout: 5000 }).catch((e) => console.log(`K 닫힌문 저장 단추 못 누름 ${L.errorName(e)}`));
      }
      await K.sleep(3000);
    } finally {
      kb.page.off('request', on);
    }
    const sn = snackTally(await seenSnacks(kb.page));
    const o = {
      path: pathOnly(kb.page.url()), notice: sn.seenSnacks.filter((t) => t.includes(NO_ITEM_VIEW)).length, saveReq, price: itemPrice(st),
      band: await errBand(kb.page), f403n: kb.gt.f403n, h403: kb.gt.h403, forbidSeen: sn.forbidSeen, seenErr: sn.seenErr,
    };
    const pass = MENU_JUDGE.staffUpdate(o);
    rec(st, 'staffItemUpdate', { pass, got: pass ? o : { ...o, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'staffItemUpdate', step2, e);
  } finally {
    if (kb) await closeKb(st, kb);
    if (where) {
      try {
        console.log(`K 닫힌문 장면 staff-item 권한 행 지움 ${dbCount(`DELETE FROM user_permissions WHERE ${where}; SELECT ROW_COUNT();`)}`);
      } catch (e) {
        console.log(`K 닫힌문 상품마스터 권한 행 지우기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 120) : L.errorName(e)}`);
      }
    }
  }
}

// ── 🔴 갈래 T 장면 — 판매 역할 직원 첫 화면 G12(새 직원 장면이 다 끝난 뒤 · 사원 역할 칸만 바꿈) ──
//   🔴 20261225 갈래 B(⑫ · G-6) — 뜻이 바뀜: 역할은 손대지 않고(User 그대로) 「회계」 · 「수금」 조회를 켠다. 끝에 그 두 줄을 지운다.
async function sceneSales(st) {
  const step = { now: '준비 확인' };
  let kb = null;
  let granted = false;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] step.now = '판매 역할로 바꿈(시험 DB 사원 역할 칸)'; setSalesRole(st);
    step.now = '회계 · 수금 조회 권한 켬(시험 DB 권한 두 줄)';
    granted = true; // 넣다가 서도 끝에서 지운다
    grantCards(st);
    step.now = '브라우저 열기 · 화면 로그인';
    kb = await openCtx(st, 'S3SALES');
    const s = await loginScreen(kb, ID.fresh, st.freshPw);
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const salesTok = jwtHasRole(kb.tok.access, SALES_ROLE);
    // ⬛ if (kb.login.seen === 0 || kb.login.terms !== false || !salesTok) {
    // ⬛   throw new K.KitStepError(`못 만듦 — 판매 역할 로그인 아님(로그인 응답 ${kb.login.seen}회 · 약관 필요=${kb.login.terms} · 출입증 역할 판매=${salesTok})`);
    // ⬛ }
    //   역할 명단(화면 거름 목록) 밖 역할이어야 이 장면이 뜻이 있다 — 명단으로 되돌리면 카드가 숨어 빨강.
    const staffTok = jwtHasRole(kb.tok.access, STAFF_ROLE) && !jwtHasRole(kb.tok.access, SALES_ROLE);
    if (kb.login.seen === 0 || kb.login.terms !== false || !staffTok) {
      throw new K.KitStepError(`못 만듦 — 역할 User 로그인 아님(로그인 응답 ${kb.login.seen}회 · 약관 필요=${kb.login.terms} · 출입증 역할 User=${staffTok})`);
    }
    const bf = await briefLook(kb.page); // 닫기 전에 본다
    await DC.closeBriefing(kb.page, kb.br, 3000);
    const lk = await landLook(kb, s.landAt);
    const cd = await cards(kb.page);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const o = gather(kb, s, lk, await docsNow(kb), { hero: cd.hero, labels: cd.labels, notice: cd.notice, role: SALES_ROLE });
    const docs = await docsNow(kb);
    const sn = snackTally(await seenSnacks(kb.page)); // 🔴 갈래 B2(D17 ⓒ)
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const o = gather(kb, s, lk, docs, { hero: cd.hero, labels: cd.labels, notice: cd.notice, role: SALES_ROLE, ...sn });
    const o = gather(kb, s, lk, docs, { hero: cd.hero, labels: cd.labels, notice: cd.notice, role: STAFF_ROLE, ...sn, ...bf, ...(await calLook(kb.page)) });
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const pass = JUDGE.sales(o);
    const pass = JUDGE.sales(o) && CAL_JUDGE.open(o);
    sceneLog(kb, 'sales-home', { ...o, pass });
    console.log(`K 닫힌문 장면 sales-home ${calShow(o)}`);
    // ⬛ [낡은 줄 · 갈래 B2 이전] const got = gotOf(o, ['where', 'path', 'hero', 'labels', 'notice', 'sf403', 'sfReq', 'band3', 'band10', 'appErr']);
    // ⬛ [낡은 줄 · B2 고침 1 이전] const got = gotOf(o, ['where', 'path', 'hero', 'labels', 'notice', 'sf403', 'sfReq', 'band3', 'band10', 'appErr', 'f403n', 'h403', 'forbidSeen', 'f403list']);
    // ⬛ [낡은 줄 · 20261225 갈래 B ⑫] const got = gotOf(o, ['where', 'path', 'hero', 'labels', 'notice', 'sf403', 'sfReq', 'band3', 'band10', 'appErr', 'f403n', 'h403', 'forbidSeen', 'seenErr', 'mcReq', 'f403list']);
    const got = gotOf(o, ['where', 'path', 'hero', 'labels', 'notice', 'calDenied', 'briefDenied', 'briefNoView', 'sf403', 'sfReq', 'band3', 'band10', 'appErr', 'f403n', 'h403', 'forbidSeen', 'seenErr', 'mcReq', 'f403list']);
    rec(st, 'sales', { pass, got: pass ? got : { ...got, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'sales', step, e);
  } finally {
    if (kb) await closeKb(st, kb);
    if (granted) revokeCards(st); // 뒤 장면(approval-view-home · back-restore)은 권한 0 직원 그대로
  }
}

// ── 🔴 B2 고침 1 ⑦(N7 · 설계 7-2-8 가설 G13) — 「결재 보기」 받은 직원 첫 화면(기록만 · 키 아님 · 판정기 기대 키 틀 그대로) ──
//   시험 DB 에 권한 1행(user_permissions APPROVAL can_view=1 · 출하 DDL installer/hitpan_db_clean.sql :4302 칸 확인 #13)을 넣고
//   같은 새 직원으로 로그인 → 사이드바가 결재 대기를 부르는지(GET /api/approval/pending 1 이상) · 그 403 0 · 「403 알림 0」 세 겹 · 메인PC 표 요청 0.
//   끝에 그 행을 지운다(뒤 장면 영향 0 · 이 장면은 판매 역할 장면 뒤 맨 끝). 실패해도 다른 키 판정 손 0 — 기록 줄만 남김.
const G13_MENU = 'APPROVAL';
// G13 기대 꼴(순수 · 자체시험 K-C29j) — 기록 줄의 「기대대로」 칸
const g13Ok = (o) => o.pendReq >= 1 && o.pend403 === 0 && no403(o) && noMc(o);
async function sceneApprovalView(st) {
  let kb = null;
  let granted = false;
  let uid = null;
  let t = null;
  try {
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    uid = idOk(st.freshUid, '새 직원 번호');
    t = idOk(st.tid, '회사 번호');
    const before = dbCount(`SELECT COUNT(*) FROM user_permissions WHERE tenant_id = '${t}' AND user_id = '${uid}' AND menu_code = '${G13_MENU}';`);
    if (before !== 0) throw new K.KitStepError(`못 만듦 — 결재 권한 행이 이미 ${before}개(0 이어야 함)`);
    dbq(`INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view) VALUES (UUID(), '${t}', '${uid}', '${G13_MENU}', 1);`);
    granted = true;
    kb = await openCtx(st, 'S3APPR');
    const s = await loginScreen(kb, ID.fresh, st.freshPw);
    if (kb.login.seen === 0 || kb.login.terms !== false) {
      throw new K.KitStepError(`로그인 상태 이상(로그인 응답 ${kb.login.seen}회 · 약관 필요=${kb.login.terms} · status=${kb.login.status})`);
    }
    await DC.closeBriefing(kb.page, kb.br, 3000);
    await K.sleep(Math.max(0, s.landAt + 10000 - Date.now())); // 사이드바 my-level → 결재 대기 부름 몫(+10초 · 첫 화면 장면과 같은 끝 시각)
    const sn = snackTally(await seenSnacks(kb.page));
    const o = { where: s.where, path: s.path, pendReq: kb.gt.pendReq, pend403: kb.gt.pend403, f403n: kb.gt.f403n, h403: kb.gt.h403, mcReq: kb.gt.mcReq, ...sn };
    console.log(`K 닫힌문 장면 approval-view-home(기록 · 키 아님) 기대대로=${g13Ok(o)} · 착지 ${o.where}@${L.sanitize(String(o.path), 80)}`
      + ` · 결재 대기 부름 ${o.pendReq} · 그중 403 ${o.pend403} · 403 수 ${o.f403n} · 처리기 경고 ${o.h403} · 처리기 알림 ${o.forbidSeen}`
      + ` · 뜬 알림 보기 실패 ${o.seenErr} · 메인PC 표 요청 ${o.mcReq} · 403 ${L.sanitize(kb.gt.f403.join(', ') || '없음', 200)}`);
  } catch (e) {
    console.log(`K 닫힌문 장면 approval-view-home(기록 · 키 아님) 못 봄 — ${e instanceof K.KitStepError ? L.sanitize(e.message, 160) : `예외 ${L.errorName(e)}`}`);
  } finally {
    if (kb) await closeKb(st, kb);
    if (granted) {
      try {
        const n = dbCount(`DELETE FROM user_permissions WHERE tenant_id = '${t}' AND user_id = '${uid}' AND menu_code = '${G13_MENU}'; SELECT ROW_COUNT();`);
        console.log(`K 닫힌문 장면 approval-view-home 결재 권한 행 지움 ${n}`);
      } catch (e) {
        console.log(`K 닫힌문 결재 권한 행 지우기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 120) : L.errorName(e)}`);
      }
    }
  }
}

// ── 장면 5: 휴대폰 /m/device-register(옛 QR 주소 · 로그인 없음) ──
async function scenePhone(st) {
  const step = { now: '휴대폰 화면 열기' };
  let kb = null;
  try {
    kb = await openCtx(st, 'S3PHONE', { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, userAgent: PHONE_UA });
    const t = crypto.randomBytes(32).toString('hex'); // 어디에도 없는 값(서버 표에 없음 · 비밀 아님)
    // ⬛ [낡은 몸 · 고침 1] 로그인 없이 열고 안내 글을 기다렸다(notice 참이어야 통과) — 런 46118135957 got path=/login.
    //   사유: 그 화면은 [AllowAnonymous] 지만 기본 틀 MainLayout(:2 [Authorize] · :106 ~ :108 RedirectToLogin)이 로그인 창으로 보낸다(main 같음 · 설계 화면 손 0).
    // ⬛ await kb.page.goto(`${K.BASE}/m/device-register?t=${t}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    // ⬛ const notice = await seen(kb.page, PHONE_NOTICE);
    // ⬛ await K.sleep(2000);
    // ⬛ const ask = await kb.page.getByText(PHONE_OLD_ASK, { exact: false }).count();
    // ⬛ const band = await errBand(kb.page);
    // ⬛ const at = K.pathOf(kb.page.url()).split('?')[0];
    // ⬛ rec(st, 'phone', { pass: notice && ask === 0 && kb.oldReq === 0 && band === false, got: { notice, oldAsk: ask, oldRequests: kb.oldReq, path: at, errBand: band } });
    // 🔴 고침 2 ③ — ㉮ 로그인 없음 → /login 착지(로그인 창 칸이 보임) ㉯ 같은 휴대폰으로 로그인 → 같은 옛 주소 → 안내. 둘 다 옛 물음 0 · 옛 요청 0 · 흰 띠 0.
    await kb.page.goto(`${K.BASE}/m/device-register?t=${t}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    const loginField = await kb.page.getByLabel('아이디', { exact: true }).first()
      .waitFor({ state: 'visible', timeout: TEXT_MS }).then(() => true, () => false);
    await K.sleep(2000); // 옛 화면이었다면 등록 요청이 나갈 몫
    const anon = {
      path: K.pathOf(kb.page.url()).split('?')[0],
      loginField,
      notice: (await kb.page.getByText(PHONE_NOTICE, { exact: false }).count()) > 0,
      oldAsk: await kb.page.getByText(PHONE_OLD_ASK, { exact: false }).count(),
      oldRequests: kb.oldReq,
      errBand: await errBand(kb.page),
    };
    const anonPass = anon.path === '/login' && anon.loginField && anon.oldAsk === 0 && anon.oldRequests === 0 && anon.errBand === false;
    // ㉯ 로그인한 휴대폰(새 직원 · 이미 첫 로그인 지남) — 갈 곳은 판정하지 않는다(새 기기 알림 경합은 장면 4 진단 몫)
    step.now = '휴대폰 로그인';
    if (!st.prepOk) throw new K.KitStepError(`준비 실패 — ${st.prepWhy}`);
    await kb.page.getByLabel('아이디', { exact: true }).fill(ID.fresh, { timeout: 60000 });
    await kb.page.getByLabel('비밀번호', { exact: true }).fill(st.freshPw);
    await kb.page.getByLabel('비밀번호', { exact: true }).press('Tab');
    await kb.page.getByRole('button', { name: '로그인', exact: true }).click();
    const lend = Date.now() + 30000;
    while (kb.login.seen === 0 && Date.now() < lend) await K.sleep(250);
    await K.waitMasked(kb.tok);
    if (kb.login.seen === 0 || !kb.tok.access) throw new K.KitStepError(`휴대폰 로그인 안 됨(로그인 응답 ${kb.login.seen}회 · status=${kb.login.status})`);
    await K.sleep(3000); // 로그인 뒤 이동이 끝날 몫(갈 곳 무판정)
    step.now = '로그인한 휴대폰 옛 주소';
    const before = kb.oldReq;
    await kb.page.goto(`${K.BASE}/m/device-register?t=${t}`, { waitUntil: 'domcontentloaded', timeout: 60000 });
    // ⬛ [낡은 줄 · 12-25 주소 닫음(DF-E-001-③)] const notice = await seen(kb.page, PHONE_NOTICE);
    const homeEnd = Date.now() + TEXT_MS;
    while (K.pathOf(kb.page.url()).split('?')[0] !== HOME_PATH && Date.now() < homeEnd) await K.sleep(250);
    await K.sleep(2000);
    const signed = {
      path: K.pathOf(kb.page.url()).split('?')[0],
      notice: await kb.page.getByText(PHONE_NOTICE, { exact: false }).count(),
      oldAsk: await kb.page.getByText(PHONE_OLD_ASK, { exact: false }).count(),
      oldRequests: kb.oldReq - before,
      errBand: await errBand(kb.page),
    };
    // ⬛ [낡은 줄 · 12-25 주소 닫음] const signedPass = signed.notice && signed.oldAsk === 0 && signed.oldRequests === 0 && signed.errBand === false;
    const signedPass = JUDGE.phoneSigned(signed);
    const pass = anonPass && signedPass;
    rec(st, 'phone', { pass, got: pass ? { anon, signed } : { anon, signed, dx: diag(kb) } });
  } catch (e) {
    dev(st, 'phone', step, e);
  } finally {
    if (kb) await closeKb(st, kb); // 로그인 없음 — 컨텍스트만 닫힌다
  }
}

// ── 장면 6 · 7: 닫힌 두 서버 문 — 처리기 도달 0(시험 DB 행 변화 0) ──
async function probes(st) {
  const step = { now: '대표 API 로그인' };
  let p = null;
  try {
    p = await apiOpen(st, 'PARENT', ID.parent, PW.parent);
    const tid = idOk(jwtClaim(p.token, 'tenant_id'), '회사 번호');
    step.now = 'mobile-token 앞 셈';
    const before = counts(tid);
    step.now = 'POST mobile-token';
    const r = await rawCall('POST', '/api/devices/mobile-token', p, {});
    const after = counts(tid);
    console.log(`K 닫힌문 mobile-token status=${r.status} · 꼴 ${r.contentType || '-'} · 본문 ${r.bodyLength}자 · 토큰 행 ${before.tokens}→${after.tokens} · 기기 행 ${before.devices}→${after.devices}`);
    const pass = after.tokens === before.tokens && after.devices === before.devices && r.handlerWords === 0;
    rec(st, 'token', { pass, got: { ...r, tokenRows: `${before.tokens}→${after.tokens}`, deviceRows: `${before.devices}→${after.devices}` } });
  } catch (e) {
    dev(st, 'token', step, e);
  }
  const step2 = { now: '쓸 수 있는 토큰 심기' };
  let hash = null;
  try {
    if (!p) throw new K.KitStepError('대표 세션 없음 — 앞에서 섰다');
    const tid = idOk(jwtClaim(p.token, 'tenant_id'), '회사 번호');
    const by = idOk(jwtClaim(p.token, 'user_id'), '대표 번호');
    const plain = crypto.randomBytes(32).toString('hex');
    L.maskAndRegister('S3_QR_PLAIN', plain); // 열쇠 꼴 값 — 가리고 누출 검사 대상
    hash = crypto.createHash('sha256').update(plain, 'utf8').digest('hex'); // TenantDeviceService.Sha256Hex 와 같은 꼴(소문자 16진)
    if (!SAFE_HEX.test(hash)) throw new K.KitStepError('토큰 해시 꼴 이상');
    // 서비스 발급(IssueMobileRegisterTokenAsync)과 같은 칸 · 같은 10분 만료
    dbq(`INSERT INTO device_register_tokens (token_id, tenant_id, token_hash, issued_by, issued_at, expires_at) VALUES (UUID(), '${tid}', '${hash}', '${by}', NOW(6), DATE_ADD(NOW(6), INTERVAL 10 MINUTE));`);
    const before = counts(tid);
    const body = { token: plain, deviceName: 'ci-s3-phone', fingerprint: `ci-s3-fp-${crypto.randomBytes(6).toString('hex')}` };
    step2.now = 'POST mobile-register(대표 세션)';
    const r = await rawCall('POST', '/api/devices/mobile-register', p, body);
    step2.now = 'POST mobile-register(로그인 없음 · 기록만)';
    const anon = await rawCall('POST', '/api/devices/mobile-register', null, body);
    const after = counts(tid);
    const row = dbq(`SELECT (used_at IS NULL) + 0, (used_device_id IS NULL) + 0 FROM device_register_tokens WHERE token_hash = '${hash}';`);
    const unused = row.length === 1 && row[0][0] === '1' && row[0][1] === '1';
    console.log(`K 닫힌문 mobile-register status=${r.status} · 꼴 ${r.contentType || '-'} · 본문 ${r.bodyLength}자 · 로그인 없음 status=${anon.status} · 심은 토큰 안 쓰임=${unused} · 기기 행 ${before.devices}→${after.devices}`);
    const pass = unused && after.devices === before.devices && r.handlerWords === 0 && anon.handlerWords === 0;
    rec(st, 'register', {
      pass,
      got: { ...r, anonStatus: anon.status, anonBodyLength: anon.bodyLength, anonHandlerWords: anon.handlerWords, plantedUnused: unused, deviceRows: `${before.devices}→${after.devices}`, tokenRows: `${before.tokens}→${after.tokens}` },
    });
  } catch (e) {
    dev(st, 'register', step2, e);
  } finally {
    if (hash) {
      try {
        dbq(`DELETE FROM device_register_tokens WHERE token_hash = '${hash}';`);
      } catch (e) {
        console.log(`K 닫힌문 심은 토큰 지우기 실패 ${e instanceof K.KitStepError ? L.sanitize(e.message, 120) : L.errorName(e)}`);
      }
    }
    if (p) await apiClose(st, p);
  }
}

// 끝 정리 — 연 브라우저 세션 · API 세션 모두 로그아웃 · 브라우저 닫기. 실패는 수만 센다(던지지 않음).
async function cleanup(st) {
  if (st.cleaned) return;
  st.cleaned = true;
  for (const kb of st.kbs) await closeKb(st, kb);
  for (const s of [...st.apiSess]) await apiClose(st, s);
  if (st.br) await st.br.close().catch((e) => console.log(`K 닫힌문 브라우저 닫기 실패 ${L.errorName(e)}`));
  // 🔴 HQA 보류 고침 · 길 B — 복원 캐시 켠 브라우저(장면이 처음 열 때만 생김)
  if (st.brB) await st.brB.close().catch((e) => console.log(`K 닫힌문 복원 캐시 브라우저 닫기 실패 ${L.errorName(e)}`));
}

const st0 = {
  r: null, br: null, kbs: [], apiSess: [], logoutFail: 0, cleaned: false,
  tid: null, parentUid: null, freshUid: null, freshPw: null, prepOk: false, prepWhy: null,
  termsPw: null, termsOk: false, termsWhy: null, // 🔴 갈래 T — 약관 미동의 직원
  itemId: null, itemWhy: '준비가 앞에서 섰다', // 20261227 (⑬ · G-15) — 시험 상품
  brB: null, brBNote: '-', // 🔴 HQA 보류 고침 · 길 B — 복원 캐시 켠 브라우저
};

async function main() {
  const st = st0;
  st.r = L.loadResult();
  L.bindAutosave(st.r);
  const allKeys = Object.values(KEY);
  let fatalOnce = false;
  const fatal = (where) => (e) => {
    if (fatalOnce) return;
    fatalOnce = true;
    try {
      console.log(`K 닫힌문 프로세스 밖 예외(${where}) ${L.errorName(e)}`);
      K.fillDevice(st.r, allKeys, `단언 전 실패 — 프로세스 밖 예외(${where})`, e);
      L.saveResult(st.r);
    } catch (e2) {
      console.log(`⚫ K 닫힌문 끊긴 자리 기록 실패 (${L.errorName(e2)})`);
    }
    // 세션 놓기 — 10초 상한 뒤 무조건 종료
    setTimeout(() => process.exit(1), 10000).unref();
    cleanup(st).then(() => process.exit(1), () => process.exit(1));
  };
  process.on('unhandledRejection', fatal('unhandledRejection'));
  process.on('uncaughtException', fatal('uncaughtException'));
  for (const sig of ['SIGTERM', 'SIGINT']) process.on(sig, () => fatal(`신호 ${sig}`)(new K.KitStepError(`신호 ${sig}`)));
  setTimeout(() => fatal('닫힌문 전체 시간 상한')(new K.KitStepError(`닫힌문 전체 시간 상한 ${S3_TOTAL_MS / 60000}분`)), S3_TOTAL_MS).unref();

  let pre = null;
  try {
    const pw = require('playwright');
    st.br = await pw[BROWSER].launch();
  } catch (e) {
    pre = `브라우저 기동 실패 ${L.errorName(e)}`;
  }
  try {
    await prep(st);
    st.prepOk = true;
  } catch (e) {
    st.prepWhy = e instanceof K.KitStepError ? L.sanitize(e.message, 160) : `예외 ${L.errorName(e)}`;
    console.log(`K 닫힌문 준비 실패 — ${st.prepWhy}`);
  }
  // ⬛ [낡은 줄 · §8-12 main 합침 뒤 계정 자리 — 약관 미동의 직원을 prep 바로 뒤(활성 6번째)에 만들어 409. 아래 장면 묶음 끝(prep 치운 뒤)으로 옮김]
  // ⬛ // 🔴 갈래 T — 약관 미동의 직원(실패는 약관 두 장면만 장치 거짓)
  // ⬛ try {
  // ⬛   await prepTerms(st);
  // ⬛   st.termsOk = true;
  // ⬛ } catch (e) {
  // ⬛   st.termsWhy = e instanceof K.KitStepError ? L.sanitize(e.message, 160) : `예외 ${L.errorName(e)}`;
  // ⬛   console.log(`K 닫힌문 약관 미동의 직원 준비 실패 — ${st.termsWhy}`);
  // ⬛ }
  if (pre) {
    console.log(`K 닫힌문 시작 전 실패 — ${pre}`);
    // ⬛ [낡은 줄 · 고침 3] K.fillDevice(st.r, [KEY.home, KEY.update, KEY.welcome, KEY.phone, KEY.gate], `단언 전 실패 — ${pre}`);
    K.fillDevice(st.r, [KEY.home, KEY.update, KEY.welcome, KEY.phone, KEY.gate,
      KEY.termsFirst, KEY.termsSlow, KEY.relogin, KEY.loginDirect, KEY.dialog, KEY.owner, KEY.owner503, KEY.sales,
      // ⬛ [낡은 줄 · HQA 보류 고침 전]   KEY.ownerJson], `단언 전 실패 — ${pre}`); // 🔴 갈래 B2 — 새 키 owner-json
      KEY.ownerJson, KEY.termsSlowProg, KEY.stopAfterLogin, KEY.backRestore, KEY.companyPlan, KEY.companyPlan503, KEY.termsGate, KEY.termsGateOpen, KEY.termsLogout, KEY.termsSaveFail,
      KEY.ownerItemBom, KEY.staffItemView, KEY.staffItemUpdate, KEY.staffNoPermission, KEY.staffEmployeesView], `단언 전 실패 — ${pre}`); // 🔴 갈래 B2 — 새 키 owner-json · 🔴 HQA 보류 고침 — 새 키 셋
  } else {
    await sceneHome(st);
    await sceneUpdate(st);
    await scenePhone(st);
    // 🔴 갈래 T — 판정 장면 7(새 직원 장면은 판매 역할 바꿈 전에 · 판매 역할은 맨 끝)
    // ⬛ [낡은 줄 · §8-12 — 약관 두 장면은 prep 직원을 쓰는 장면이 다 끝나고 prep 을 치운 뒤로 옮김] await sceneTerms(st);
    await sceneRelogin(st);
    await sceneDialog(st);
    await sceneOwner(st);
    await sceneSales(st);
    await sceneApprovalView(st); // 🔴 B2 고침 1 ⑦ — 기록만(키 아님) · 맨 끝(권한 행 넣고 지움)
    await sceneStaffMenus(st); // 20261227 (⑬ · G-15) — prep 직원 · 권한 한 줄 넣고 지움
    await sceneStaffDoors(st); // 20261229 (⑭ · 결함 10) — prep 직원 · 권한 0 → 「인사」 조회 한 줄 넣고 지움
    // 🔴 HQA 보류 고침 · 길 B(⑪) — prep 직원(relogin-home 과 같은 직원)을 쓰는 마지막 장면 · 치우기 전 · 새 계정 0(계정 자리 5 한도 · §8-12)
    await sceneBackRestore(st);
    // 🔴 §8-12 (가) 만든 몸이 치운다 — 여기서부터 prep 직원을 쓰는 장면 0(장면 끝마다 화면 세션 로그아웃 · API 세션도 닫힘).
    //   prep 계정 사용 안 함(자리 돌려줌) → 약관 미동의 직원 만들기 → 약관 두 장면. 치우기 · 만들기 실패 = 약관 두 장면만 장치 거짓(종전 꼴 그대로).
    //   약관 두 장면은 다른 직원 · 새 창이라 앞 장면에 기대는 것 없음(기기 한도 판정은 10/5 슬롯 폐기로 없음 · 판매 역할 · 결재 권한 행은 prep 직원 것).
    try {
      await releasePrep(st);
      await prepTerms(st);
      st.termsOk = true;
    } catch (e) {
      st.termsWhy = e instanceof K.KitStepError ? L.sanitize(e.message, 160) : `예외 ${L.errorName(e)}`;
      console.log(`K 닫힌문 약관 미동의 직원 준비 실패 — ${st.termsWhy}`);
    }
    await sceneTerms(st);
    // 🔴 HQA 보류 고침 · 길 A2(⑪) — 약관 미동의 직원 그대로(약관 두 장면 뒤 · 새 계정 0)
    await sceneStopAfterLogin(st);
    // DF-E-323-⑷ (12-25) — 이 직원의 마지막 장면(끝에 약관에 동의한다)
    await sceneTermsGate(st);
  }
  await probes(st); // 브라우저 없이도 돈다
  K.fillDevice(st.r, allKeys, '경우 끝 뒤 남은 키(있으면 장치 오류)');
  await cleanup(st);
  // ⬛ [낡은 줄 · 고침 2] const mine = st.r.rows.filter((x) => x.scope === 'K' && String(x.id || '').startsWith('K35-S3'));
  // ⬛ [낡은 줄 · 고침 2] const bad = mine.filter((x) => x.pass !== true).length;
  // ⬛ [낡은 줄 · 고침 2] console.log(`K 닫힌문 본문 끝: 줄 ${mine.length} · 거짓 ${bad} · 로그아웃 실패 ${st.logoutFail}`);
  // ⬛ [낡은 줄 · 고침 2] L.saveResult(st.r);
  // ⬛ [낡은 줄 · 고침 2] process.exit(bad === 0 && st.logoutFail === 0 ? 0 : 1);
  // 🔴 고침 3 — 끝 코드 = endCode(판정기 면제 함수 그대로) · 끝 줄에 알려진 결함 수
  const mine = myRows(st.r.rows);
  const bad = mine.filter((x) => x.pass !== true).length;
  const known = mine.filter((x) => J.knownDefectFail(x)).length;
  console.log(`K 닫힌문 본문 끝: 줄 ${mine.length} · 거짓 ${bad} · 로그아웃 실패 ${st.logoutFail} · 알려진 결함 ${known}(거짓 수 안 · 끝 코드에서 뺌)`);
  L.saveResult(st.r);
  process.exit(endCode(st.r.rows, st.logoutFail));
}

// 🔴 고침 3 — 이 몸의 줄 · 끝 코드(순수 함수 · 자체시험 K-C27h). 거짓 줄 중 판정기 knownDefectFail 참인 줄은 뺀다 · 로그아웃 실패는 그대로 1.
function myRows(rows) {
  return (Array.isArray(rows) ? rows : []).filter((x) => x && x.scope === 'K' && String(x.id || '').startsWith('K35-S3'));
}
function endCode(rows, logoutFail) {
  const bad = myRows(rows).filter((x) => x.pass !== true && !J.knownDefectFail(x)).length;
  return bad === 0 && logoutFail === 0 ? 0 : 1;
}

if (require.main === module) main();
// ⬛ [낡은 줄 · 고침 2] module.exports = { KEY, HANDLER_WORDS, isWelcome };
// ⬛ [낡은 줄 · 고침 3] module.exports = { KEY, HANDLER_WORDS, isWelcome, endCode, homeKnown, updateKnown }; // 고침 3 — endCode · 알려진 꼴 두 식
// 🔴 갈래 T — 판정 함수 JUDGE · 문서 이동 1건 · 알림 글 예외 꼴(자체시험 K-C28a)
// ⬛ [낡은 줄 · 갈래 B2 이전] module.exports = { KEY, HANDLER_WORDS, isWelcome, endCode, homeKnown, updateKnown, JUDGE, oneDoc, snackBadCount, HOLD_MS, OWNER_LABELS };
// 🔴 갈래 B2 — 뜬 알림 셈 · 초기 스크립트 · 처리기 글 머리(자체시험 K-C29a ~ e)
// ⬛ [낡은 줄 · B2 고침 1 이전] module.exports = { KEY, HANDLER_WORDS, isWelcome, endCode, homeKnown, updateKnown, JUDGE, oneDoc, snackBadCount, HOLD_MS, OWNER_LABELS,
// ⬛ [낡은 줄 · B2 고침 1 이전]   snackTally, SNACK_SEEN_INIT, FORBID_TEXT, H403_TAG, DASH_FAIL_TEXT };
// 🔴 B2 고침 1 — 진행 그림 콘솔 꼴(⑥ K-C29i) · G13 기대 꼴(⑦ K-C29j)
module.exports = { KEY, HANDLER_WORDS, isWelcome, endCode, homeKnown, updateKnown, JUDGE, oneDoc, snackBadCount, HOLD_MS, OWNER_LABELS,
  snackTally, SNACK_SEEN_INIT, FORBID_TEXT, H403_TAG, DASH_FAIL_TEXT,
  // ⬛ [낡은 줄 · HQA 보류 고침 전]   PROG_WATCH, PROG_TAG, PROG_TICKS, progParse, progSum, g13Ok };
  PROG_WATCH, PROG_TAG, PROG_TICKS, progParse, progSum, g13Ok,
  // 🔴 HQA 보류 고침 · 물러남(⑪ · 자체시험 K-C30a) — 표본기 · 해석 · 끝 꼴
  // ⬛ [낡은 줄 · 고침 3 전]   STALL_INIT, STALL_TAG, STALL_MIN_SAMPLES, stallParse, formBack, stallShape };
  STALL_INIT, STALL_TAG, STALL_MIN_SAMPLES, stallParse, formBack, stallShape,
  // 🔴 고침 3(§8-14 ② · 자체시험 K-C30b) — 물러남 요약
  // ⬛ [낡은 줄 · 고침 4 전]   stallSum };
  // 🔴 고침 4(§8-15 ① ② ④ · 자체시험 K-C30a ~ c) — 두 꼴 밖 식 · 화면 안 눈금 셈 · 착지 상한 성립
  // ⬛ [낡은 줄 · 고침 5 전]   stallSum, stallOther, stallRelMs, backLandOk };
  // 🔴 고침 5(§8-16 ③ · 자체시험 K-C30a) — 누름 기준 불성립 칸
  // 🔴 고침 7(HQA 질문 2) — 제품 쪽 신호 판정을 자체시험에 내보낸다
  stallSum, stallOther, stallRelMs, backLandOk, fallClickTooLate, productSideFail };
// 🔴 DF-E-382 v2 CI S3BACK(12-21) — 저장소 출입증 풀기 · 대체 길을 자체시험(K-C382a ~ b)이 직접 잰다(위 내보냄 줄은 그대로 · 덧붙임만)
module.exports.decodeStoredToken = decodeStoredToken;
module.exports.tokFromStore = tokFromStore;
// 🔴 DF-E-382 v2 [4] 반려(12-21) — 거절 → 로그아웃 실패 1 → endCode 1 을 자체시험(K-C382c)이 closeKb 로 직접 잰다(덧붙임만)
module.exports.closeKb = closeKb;
// 🔴 20261225 갈래 B(⑫ · G-8) — 달력 판정(순수 · 덧붙임만)
module.exports.CAL_JUDGE = CAL_JUDGE;
// DF-E-323-⑷ (12-25) — 틀 감시 스크립트를 자체시험(K-C32a)이 실제로 돌린다(덧붙임만)
module.exports.SHELL_INIT = SHELL_INIT;
// ⬛ [낡은 줄 · 20261227] module.exports.PATHS = Object.freeze({ HOME_PATH, UPDATE_PATH, WELCOME_PATH, TERMS_PATH, BIZ_PATH, CHAT_PATH, LOGIN_PATH }); // 자체시험 K-C32b
module.exports.PATHS = Object.freeze({ HOME_PATH, UPDATE_PATH, WELCOME_PATH, TERMS_PATH, BIZ_PATH, CHAT_PATH, LOGIN_PATH, ITEMS_PATH, BOM_PATH }); // 자체시험 K-C32b
module.exports.MENU_JUDGE = MENU_JUDGE; // 20261227 (⑬ · 자체시험 K-C33a)
module.exports.DOOR_JUDGE = DOOR_JUDGE; // 20261229 (⑭ · 자체시험 K-C34a)
module.exports.DOOR_PATHS = Object.freeze([...DOOR_PATHS]);
