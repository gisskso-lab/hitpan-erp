# R1 실측 스크립트 — T-02 · T-03 (플레이라이트)

> 근거 = `docs/운영기록/20261213작2_신뢰도95_실측검증기준상향_정체금지_작업지시서.md` §2-2 · §3 · 결정 대장 DC-697 · 증거 경로 DC-657
> 원천 걸음 = `docs/개발문서/06_통합_인수시험/통합시험_ERP.md` §2(T-02) · §3(T-03) · ID 목록 = 같은 폴더 `필수시험목록_v1.0.md` 1 ~ 37
> 상태 = 쓰기만 함 · 문법 확인(`node --check`)만 함 · **실제 서버에 붙여 돌린 적 없음**(첫 실행이 곧 첫 실측)

## 이 스크립트가 하는 일 · 안 하는 일

| 한다 | 안 한다 |
|---|---|
| 걸음마다 화면 조작 · 화면에서 읽은 글(관찰값) · 화면 사진 · trace · sha256 | 통과 · 실패 판정(= 검증팀 · SoD) |
| 걸음마다 「DB 앞 · 뒤 질의 자리」 파일을 만든다(볼 표 이름만) | DB 접속 · 질의(실측 PC 의 읽기 질의로 따로) |
| 입력값은 설정 파일에서 읽는다 | 기대값을 담지 않는다(기대값 = `docs/검증/선행/20261213_R1_T02-T08_기대값/`) |
| 끝에 로그아웃 + 브라우저 종료 | 월마감 · 창고 끄기 · 판매 같은 전제 만들기(예 걸음의 전제는 실측자가 먼저 갖춘다) |

## 설치 (실측 PC · 아르고스 각자)

```
cd scripts/playwright-r1
npm init -y            # package.json 이 없을 때만
npm i playwright@1.60  # 기존 scripts/playwright-audit 와 같은 줄기
npx playwright install chromium
```

- 꾸러미 = `playwright` 하나. `node_modules` 는 깃에 올리지 않는다.
- Node 18 이상(이 스크립트는 Node 22 에서 문법 확인).
- 이미 받아 둔 크로미움을 쓰려면 환경 변수 `HITPAN_R1_CHROME` 에 실행 파일 경로.

## 환경 변수 (값은 문서 · 코드 · 증거 어디에도 적지 않는다)

| 이름 | 뜻 | 꼭 |
|---|---|---|
| `HITPAN_R1_USER` · `HITPAN_R1_PASS` | 실측 전용 계정(첫 사람) | 꼭 |
| `HITPAN_R1_USER2` · `HITPAN_R1_PASS2` | 두 번째 사람 — 동시 걸음(T-02 예-2 · 예-3 ⑵ · T-03 예-6)에만 · 없으면 그 걸음은 「실행하지 않음」으로 남김 | 덧 |
| `HITPAN_R1_DEVICE_ID` · `HITPAN_R1_DEVICE_ID2` | 승인된 기기 값(미승인 기기면 403 이 쏟아져 빈 화면을 결함으로 잘못 읽는다) | 덧 |
| `HITPAN_R1_CHROME` | 크로미움 실행 파일 경로 | 덧 |

- 로그인은 trace 를 켜기 **전에** 끝낸다 — trace 에 입력 글자가 남지 않는다. 로그인 화면 사진도 찍지 않는다.
- 사진 · trace 에는 화면 우측 위 계정 표시가 찍힐 수 있다 — 그래서 실측 전용 계정만 쓴다.

## 실행

```
node run-r1.js --base https://{고객사ID}.hitpan.kr ^
  --out ..\..\docs\검증\증거\시험성적서_R1 --round 1 --config my-config.json ^
  --suite all --target-sha <대상 SHA> --package-sha256 <후보 패키지 해시> --app-version <판> --env-label ENV-1
```

| 인자 | 뜻 |
|---|---|
| `--base` | 터널 도메인 `https://{고객사ID}.hitpan.kr` 또는 그 PC 의 로컬 주소(끝 `/` 없이) — 유효 조건은 공식 경로(성적서 ②) |
| `--out` | 증거 뿌리 — `docs/검증/증거/시험성적서_R1` 을 주면 걸음 폴더가 DC-657 꼴로 생긴다 |
| `--round` | 회차(숫자) |
| `--config` | 입력값 설정(`config.example.json` 을 베껴 이름 · 값만 바꿈) |
| `--suite` | `T-02` · `T-03` · `all`(기본) |
| `--only` | 시험 ID 몇 개만 — 쉼표로(예 `"T-02 걸음 1,T-02 걸음 2"`) |
| `--target-sha` · `--package-sha256` · `--app-version` · `--env-label` | 대상 표시 — 스크립트가 셈하지 않고 받은 그대로 적는다(해시 일치 확인은 실측자) |
| `--headed` | 창을 띄워 돌림 |

- 순서: T-02 걸음 1 ~ 11 → 예-1 ~ 예-9 → T-03 걸음 1 ~ 9 → 예-1 → **예-3 → 예-2**(예-2 가 새 반품을 만들므로 예-3 먼저) → 예-4 ~ 예-8.
- 걸음 사이의 번호(발주 번호 · 매입 번호 · 반품 id)는 `{out}/_r1_state_{회차}.json` 에 남겨 다음 걸음 · `--only` 재실행이 이어 쓴다.
- 예 걸음(예-2 ~ 예-9 등)은 새 발주 · 매입을 따로 만든다 — 본 걸음 값(T-02 걸음 4 · T-03 걸음 2 등의 재고 · 분개)을 읽은 **뒤**에 돈다. 값이 이어지는 T-04 이후를 생각하면 예 걸음을 별 회차 · 별 회사로 돌릴지는 PM · 검증팀이 정한다(이 스크립트는 정하지 않는다).

## 출력 꼴 (걸음 하나 = 폴더 하나)

```
{out}/T-02_걸음1/{회차}/
  관찰값.txt          시험 ID · 원천 줄 · 대상(주소 · SHA · 패키지 해시 · 판) · 시각 · [실행 전] · [관찰] 줄 · 「판정: 적지 않음」
  observation.json    같은 내용 + 입력값 · 환경(node · playwright · OS) · 400 이상 응답 · 페이지 오류 · 실행 예외
  01-….png …          화면 사진(전체 쪽)
  trace-A.zip         플레이라이트 trace(걸음 하나 조각 · `npx playwright show-trace trace-A.zip`)
  trace-B.zip         두 번째 사람 세션이 있던 걸음만
  db_앞_질의자리.txt  실측 PC 의 읽기 질의 결과를 붙일 자리(볼 표 이름만 적혀 있음)
  db_뒤_질의자리.txt
  sha256.txt          이 폴더 파일들의 sha256
{out}/_sha256_{회차}_{시각}.txt   모든 걸음 파일 + 스크립트 파일 5개의 sha256
```

- 폴더 이름 = 시험 ID 의 첫 빈칸을 `_` 로, 나머지 빈칸은 뺀다: `T-02 걸음 1` → `T-02_걸음1` · `T-03 예-6` → `T-03_예-6`.
- 파일 하나가 10MB 를 넘으면(대개 trace) 깃에는 요약 + 해시만 올린다(DC-657 · Q4) — 해시는 `sha256.txt` 에 이미 있다.
- 사진 · trace 에 자격증명 · 개인정보가 비치면 올리기 전에 가린다.

## 화면 선택자 근거 (글자 · 역할 우선)

| 화면 | 경로 | 근거 파일 | 쓰는 글자 |
|---|---|---|---|
| 로그인 | `/login` | `Pages/Login.razor` | 「아이디」 칸 · 비밀번호 칸 · 「로그인」 단추 |
| 발주서 | `/purchase-orders` | `Pages/Purchase/PurchaseOrderPage.razor` · `Components/Purchase/PurchaseOrderGrid.razor` · `PurchaseOrderList.razor` | 「공급처」 · 표 머리 품명 · 수량 · 단가 · 「저장」 · 「매입전환」(확인 창 「전환」) · 「목록」(창 · 「조회」 · 「전표번호」 칸 두 번 누름) |
| 매입명세서 | `/purchases` | `PurchaseReceiptPage.razor(.cs)` · `PurchaseReceiptGrid.razor` · `PurchaseReceiptList.razor` | 「입고창고 (기본)」 · 「입고일」 · 「확정」(확인 창 「확정」) · 「반품전환」(확인 창 「전환」 → `/returns?id=`) · 「삭제」 |
| 반품 | `/returns?id=` | `ReturnPage.razor(.cs)` · `PurchaseReturnGrid.razor` | 표 머리 「반품수량」 · 「저장」 · 「반품확정」 · 「반품취소」(확인 창 같은 글자) |
| 지급 | `/payments` | `Pages/Finance/PaymentPage.razor` | 「총 미지급금」 · 거래처 줄 「전표 보기」 · 전표 줄 「지급」 · 「지급 금액」 · 「결제수단」 · 「지급 처리」 · 「지급 이력 보기」 |
| 관찰만 | `/stock` · `/stock/ledger` · `/accounting/ledger` · `/dashboard` · `/partners/ledger` · `/purchase-status` · `/purchase-order-status` · `/purchase/ranking` · `/purchase/statistics` · `/accounting/purchase-sales` · `/accounting/vat` · `/return-status` · `/accounting/integrity` · `/accounting/monthly-closing` | 각 `.razor` 의 `@page` | 낱말(공급처 · 품목 · 계정 번호)이 든 표 줄 · 글 줄을 그대로 읽음 |

- 알림 글은 `.mud-snackbar` · 확인 창은 `.mud-dialog` 에서 읽는다(MudBlazor 꼴).
- 설정의 `accounts`(계정 번호)는 회계장부에서 **줄을 찾는 낱말**일 뿐 기대값이 아니다.

## 덮은 시험 ID · 전제가 있는 걸음

- 덮음: T-02 걸음 1 ~ 11 · 예-1 ~ 예-9(20) · T-03 걸음 1 ~ 9 · 예-1 ~ 예-8(17) = **37 / 37**.
- 전제가 없으면 「실행하지 않음」을 관찰값에 남기고 지나가는 걸음:
  - T-02 예-2 · 예-3 ⑵ · T-03 예-6 — 두 번째 계정 환경 변수
  - T-02 예-6 — 설정 `itemB`(두 번째 품목)
  - T-02 예-7 · T-03 예-8 — 닫힌 달(월마감은 실측자가 먼저) · `입고일` 칸이 글자를 받지 않으면 날짜를 손으로 고른 뒤 `--only` 로 다시
  - T-03 예-4 — 판매로 재고가 줄어든 매입 번호 `t03.ex4ReceiptNo`
  - T-03 예-5 — 반품이 **확정 상태**인 매입 번호 `t03.ex5ReceiptNo`(비우면 T-02 매입을 쓰지만 걸음 8 뒤엔 그 반품이 취소 상태)
  - T-03 예-7 — 입고 창고를 쉬게 한 매입 번호 `t03.ex7ReceiptNo`
- 화면 길이 안 보이는 걸음(관찰만 남김): T-02 예-8 지급 삭제(지급 이력 줄의 단추 목록을 적고 「삭제 · 취소」 단추가 있을 때만 누름) · T-02 예-9 전표 지정 없는 지급(거래처 줄 · 전표 보기 창의 단추 목록만 적음).
