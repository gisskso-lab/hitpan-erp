# R1 T-01 회차 2 입력 — a2 → K1 → G 실측 PC 회신 원문

> 2026-12-11 02:11(KST) · PM 브라운킴(창 hitpan-erp-3e) → 실측 PC(dhrkd-2b · 「피엠 연결」) · PL-178 · 대표 「승인」(이 창 · K10 합격 뒤 진행 승인)
> 근거 = 지시문 :654 `a2` · :670 차례(a2 → K1 → g → np → 대표 메모장 → ap) · :880 `g` · 개정 17 초안 §2-1 · 앞 = K10 합격([판정서](../../../../../병렬이슈/20261211_R1_T-01_P11개정17_K10_검증팀.md) · `223b5658`)
> 판정 0(PM 은 옮겨 적기만) · 값 · 해시 · 파일 이름 출력 0

## 1. 전달 방식 (새 · 아르고스 Q3 로 의뢰 7594069169)

사본을 메시지에 다시 치지 않고, 실측 PC 가 클론(M2 · K10 합격) 안 지시문에서 `<!-- 사본 시작 · 끝: id -->` 사이 줄을 꺼내 펜스 줄을 빼고 LF 로 이은 글의 sha256 을 PM 기대값과 맞댄 뒤 같을 때만 `& ([ScriptBlock]::Create($t))` 로 실행.

| id | 줄 | 기대 sha256 (개발 PC · M2 blob = CRLF 작업본 같음 · 파싱 참) |
|---|---|---|
| a2 | 1 | `66cc8d7d14e2e4dab4e234c61267e6952604fbd1b9dacb3f2901f0eb68de185f` |
| g | 49 | `d4b72400602a37dff28bc3523dddd43536b47e6b011bccb38d8d66c7e69c6369` |
| np | 1 | `acabede72a691c9d5d1987485290af422dcdc8afa9b77a2964da7cd7b63aec78` |
| ap | 67 | `d3f3f6d4c26576bff062c95545f67a1014e8e176f697cb7a6f68adf2ebe657b3` |

K1 = 지시문에 따로 사본 없음 → PM 이 읽기만 한 줄로 만듦(`g` 안 `$k1` 과 같은 비교 · 해시 출력 0).

## 2. 회신 원문

```
[RUN] at = 2026-12-11 02:11:29
[RUN] a2 lines = 1 | copy_sha_eq = True
[PIC2] = True
[K1] at = 2026-12-11 02:11:37
[K1] keep = True | in01 = True | in01_eq_keep = True
[RUN] at = 2026-12-11 02:11:38
[RUN] g lines = 49 | copy_sha_eq = True
[G] keep = True | in01_eq_keep = True | gen_draft_approved_start_absent = True
[G] keep json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[G] repo_files report = 1
[G] report_eq_IN01 = True
[G] keep_domain_form = True
[G] gen_written = True | draft_eq_gen = True
[G] gen json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[G] co_eq_IN01 = True | form = True | not_round1_ne_domain = True | eq_round1_email_bizNo_plan = True | G = True
END_G
```

실측 PC 스스로 적은 지킴 어긋남: K1 과 G 를 한 차례에 함께 실행(K1 결과를 PM 이 본 뒤 G 시작 아님). K1 = 기대와 같음 · G 안에서 같은 점검(`in01_eq_keep = True`)을 다시 거침 → PM: 다시 돌림 0 · 다음부터 덩어리마다 회신 뒤 다음.

## 2-1. np 회신 원문

```
[RUN] at = 2026-12-11 02:12:07
[RUN] np lines = 1 | copy_sha_eq = True
[NP] opened = True
```

실측 PC: 메모장 글 읽음 · 출력 0 · 대표께 메모장 보시도록 안내함 · 「다 봤다」 말씀 · 시각을 회신 예정.

## 2-2. 대표 메모장 보기 · ap 승인 창 회신 원문

- 대표 「다 봤다」(PM 창 · 02:1x) → PM `ap` 보냄.
- 첫 실행 = 메모장 열림으로 멈춤(쓰기 0 · 창 안 뜸 · 바른 동작):

```
[RUN] at = 2026-12-11 02:17:00
[RUN] ap lines = 67 | copy_sha_eq = True
[AP] notepad_closed = False
[STOP] AP notepad open -> close notepad -> run ap again
[RUN] end = 2026-12-11 02:17:00
```

- 대표 「닫았다」(실측 PC 화면) → 실측 PC 가 같은 덩어리 한 번 다시 실행 · 뒤에 온 PM 「다시」는 버림(두 번 실행 0) · 대표가 승인 창에서 「승인」(대표 PM 창에도 「승인 눌렀다」):

```
[RUN] at = 2026-12-11 02:19:14
[RUN] ap lines = 67 | copy_sha_eq = True
[AP] notepad_closed = True
[AP] keep = True | gen = True | draft = True | in01_eq_keep = True | approved_absent = True | start_absent = True | pre = True
[AP] draft json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[AP] gen json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[AP] keep json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[AP] draft co_eq_IN01 = True | form = True | not_round1_ne_domain = True
[AP] clicked = OK
[AP] shown_sha_eq_approved_sha = True
[AP] disk_same_as_shown = True
[AP] keep = True | gen = True | draft = True | in01_eq_keep = True | approved_absent = True | start_absent = True | pre = True
[AP] shown_sha_eq_approved_sha = True | approved_sha_eq_written_sha = True | written = True | approved_saved = True | edited_keys = 0 ()
END_AP
[RUN] end = 2026-12-11 02:19:21
```

- 아르고스 Q2 정의 이의 0(7594103097 · 17:13Z) → CTO 판정 §6 「`ap` 전 재판정」 조건 안 걸림.

## 3. 다음

`np`(메모장 · 쓰기 0) → 대표 메모장 보기(고침 = 저장 · 닫음 · 「다 봤다」) → 아르고스 Q2 정의 이의 확인(CTO 판정 §6 조건) → `ap`(대표 손 · 「10 분 안에 눌러 주십시오」).

게이트 등급 0 · 「막는다」 글 0 · 지움 0.
