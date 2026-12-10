# R1 T-01 회차 2 입력 — ⓑ → r4p → r41p → r51p → b2p 진짜 판 · 실측 PC 회신 원문

> 12-11 05:1x(KST) ~ · PM 브라운킴(창 hitpan-erp-a5 · 인계118 이어받음) · 실측 PC 창 dhrkd-c1(「실측PC 인수인계서 12-11 판」)
> 클론 = M2 `fcfd9997cef4e3aa61def7b7728aa664e4a80720`(S0 04:34:49 · 추적 바뀜 0 · 미추적 줄 6) · 지시문 blob `5ca12b0bcc18d099b2629b7c1ddda09525f78a7b`
> 전달기 = [PR #1258 02_전달기_원문_아르고스Q3.md §4](../../0_실측전/P11_개정17/02_전달기_원문_아르고스Q3.md)(ⓑ = 앵커 꼴 · 나머지 = 개수 지정 꼴) · 한 메시지 = 한 덩어리 · 회신 본 뒤 다음
> 순서 근거: 대표 「진행해」(05:1x) — 아르고스 Q3 회신(7598112208 · 재호출 7598403833 · 7598692755 · 7598979390 · 30 분 무회신)을 기다리지 않고 PR #1258 머지(`eba364a8` · 머리 `a708575e` 맞댐 · 통과 13 · 건너뜀 1 · DB 게이트 1 차 = apt 미러 `mariadb-client` 설치 실패 → 실패 잡만 다시 돌려 통과) 뒤 ⓑ 부터
> 판정 0(검증팀 ④ 몫) · 게이트 등급 0 · 지움 0 · 실측 PC 출력 = 참/거짓 · 개수 · 회사 칸 바이트 길이뿐

## S0 — 연결 · 상태 (읽기만)

```
[S0] at = 2026-12-11 04:34:49
[S0] head = fcfd9997cef4e3aa61def7b7728aa664e4a80720
[S0] branch = main
[S0] tracked_changed = 0
[S0] untracked_lines = 6
[S0] end
```

## ⓑ — 입력 칸 대조 (읽기만 · 지시문 :660 · 앵커 꼴)

```
[RUN] at = 2026-12-11 05:16:58
[RUN] b lines = 6 | copy_sha_eq = True
[IN01] JSON 읽힘 = True
[IN01] 맨 위 객체 = True
[IN01] 칸 수 = 6 · 기대 밖 칸 수 = 0
[IN01] email = True
[IN01] company = True
[IN01] bizNo = True
[IN01] domain = True
[IN01] plan = True
[IN01] x1Domain = True
[IN01] x1Domain ≠ domain = True
[LIC] 파일 수 = 1
[PIC] 사진 폴더 = True
[RUN] end = 2026-12-11 05:16:58
```

PM 대조: 기대(인계118 §0-3)와 모두 같음 · STOP 0 · 실측 PC 스스로 적음 = 실행 전 꺼낼 6 줄을 읽어 읽기만 · 참거짓/개수만 출력임을 확인.

## r4p — 되돌린 판 (읽기만 · 지시문 :1025 · 빨강이 나와야 맞는 판)

```
[RUN] at = 2026-12-11 05:17:32
[RUN] r4p take = 1/1 | lines = 52 | copy_sha_eq = True | all_copies_eq = True
[MODE] revert = True
[C0] T json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[C0] OLD json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[C0] edited_list = True | edited_keys = 0 | edited_unknown = 0
[C1] repo_files report = 1 | sql = 1
[C1] co_bytes = 36 | in01_eq_IN01 = False | report_eq_IN01 = True | sql_eq_IN01 = True | C1 = False
[C2] form = True | eq_round1 = True | edited = False | C2 = True
[C3] form = True | eq_round1 = True | edited = False | C3 = True
[C4] eq_round1 = True | edited = False | C4 = True
[C5] form = True | not_round1 = False | C5 = False
[C6] form = True | ne_domain = True | not_round1 = False | C6 = False
[CA] approved_file = True | shown_file = True | shown_eq_approved = True | approved_eq_written = False | approved_eq = False
[REVERT] form_C5_C6 = True | in01_eq_IN01_false = True | not_round1_false_C5 = True | not_round1_false_C6 = True | approved_eq_false = True | all = True
END_C1_C6_CA
[RUN] end = 2026-12-11 05:17:32
```

PM 대조: 판정 줄 :1262 기대 `[REVERT] … approved_eq_false = True | all = True` 와 같음 · STOP 0.

## r41p — C0 판 (읽기만 · 지시문 :1082 · 빨강이 나와야 맞는 판)

```
[RUN] at = 2026-12-11 05:18:26
[RUN] r41p take = 1/1 | lines = 52 | copy_sha_eq = True | all_copies_eq = True
[MODE] revert = False
[C0] T json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[C0] OLD json = True | top_object = True | keys = 3 | extra = 3 | key_once = False | six_named_nonempty = False | trimmed = True
[STOP] C0 = False -> PM
[RUN] end = 2026-12-11 05:18:26
```

PM 대조: 판정 줄 :1262 기대 `[C0] OLD json = True | … six_named_nonempty = False | …` + `[STOP] C0 = False -> PM` 과 같음 · 실측 PC 스스로 적음 = 실행 전 사본을 r4p 와 diff · `$T` · `$OLD` 두 줄만 다름(r4p = `$T` 만 · r41p = `$OLD` 만 b2p 와 다르므로 둘 사이는 두 줄).

## r51p — C2 ~ C4 판 (메모리만 · 디스크 쓰기 0 · 지시문 :1139 · 빨강이 나와야 맞는 판)

```
[RUN] at = 2026-12-11 05:19:01
[RUN] r51p take = 1/1 | lines = 53 | copy_sha_eq = True | all_copies_eq = True
[MODE] revert = False
[C0] T json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[C0] OLD json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[C0] edited_list = True | edited_keys = 0 | edited_unknown = 0
[C1] repo_files report = 1 | sql = 1
[C1] co_bytes = 9 | in01_eq_IN01 = True | report_eq_IN01 = True | sql_eq_IN01 = True | C1 = True
[C2] form = False | eq_round1 = False | edited = False | C2 = False
[C3] form = False | eq_round1 = False | edited = False | C3 = False
[C4] eq_round1 = False | edited = False | C4 = False
[C5] form = True | not_round1 = True | C5 = True
[C6] form = True | ne_domain = True | not_round1 = True | C6 = True
[CA] approved_file = True | shown_file = True | shown_eq_approved = True | approved_eq_written = True | approved_eq = True
[RESULT] trimmed_T = True | C0_to_C6_CA_all_true = False
END_C1_C6_CA
[RUN] end = 2026-12-11 05:19:01
```

PM 대조: 판정 줄 :1262 기대 `[C2] form = False` · `[C3] form = False` · `[C4] eq_round1 = False | edited = False | C4 = False`(edited_keys 0 → plan 고침 없음 → C4 기록만 경우 아님) · `RESULT … = False` 와 같음 · STOP 0 · 실측 PC 스스로 적음 = 실행 전 사본을 r4p 와 diff · `$T` 한 줄 + 메모리만 바꾸는 줄 1 개.

## b2p 진짜 판 (읽기만 · 지시문 :1197 · 1 번째 표지 · 개수 지정 꼴 `$want = 2`)

```
[RUN] at = 2026-12-11 05:19:39
[RUN] b2p take = 1/2 | lines = 52 | copy_sha_eq = True | all_copies_eq = True
[MODE] revert = False
[C0] T json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[C0] OLD json = True | top_object = True | keys = 6 | extra = 0 | key_once = True | six_named_nonempty = True | trimmed = True
[C0] edited_list = True | edited_keys = 0 | edited_unknown = 0
[C1] repo_files report = 1 | sql = 1
[C1] co_bytes = 9 | in01_eq_IN01 = True | report_eq_IN01 = True | sql_eq_IN01 = True | C1 = True
[C2] form = True | eq_round1 = True | edited = False | C2 = True
[C3] form = True | eq_round1 = True | edited = False | C3 = True
[C4] eq_round1 = True | edited = False | C4 = True
[C5] form = True | not_round1 = True | C5 = True
[C6] form = True | ne_domain = True | not_round1 = True | C6 = True
[CA] approved_file = True | shown_file = True | shown_eq_approved = True | approved_eq_written = True | approved_eq = True
[RESULT] trimmed_T = True | C0_to_C6_CA_all_true = True
END_C1_C6_CA
[RUN] end = 2026-12-11 05:19:39
```

PM 대조: 판정 줄 :1262 진짜 판 = `[RESULT] trimmed_T = True | C0_to_C6_CA_all_true = True` · `[STOP]` 0 줄 · `END_C1_C6_CA` 있음 — 모두 같음 → 지시문 :1264 대로 바로 뒤 ⓑ-3 `c7s` · 실측 PC 스스로 적음 = 실행 전 b2p 사본 둘을 꺼내 diff · 두 사본 같음 · r4p 와는 `$T` 한 줄만 다름. 옛 `marker_once` 전달기였다면 여기서 멈췄을 자리(PR #1258 §4 점검 ④).

## c7s — ⓑ-3 C7 시작 (🔴 쓰기 = 레포 밖 시작 해시 파일 하나 · 지시문 :1264 · PL-178 PM 명령)

```
[RUN] at = 2026-12-11 05:20:24
[RUN] c7s take = 1/1 | lines = 1 | copy_sha_eq = True | all_copies_eq = True
[C7] start_saved = True
[RUN] end = 2026-12-11 05:20:24
```

PM 대조: 기대 `[C7] start_saved = True` 와 같음 · `start_file_exists` 0 · `start_hash = False` 0 · 쓰기 = `C:\R1\private\T-01\2\` 아래 한 파일(실측 PC 회신) · 실측 PC 스스로 적음 = 실행 전 사본 1 줄을 읽어 「있으면 STOP · 64 글자일 때만 씀 · 쓴 뒤 맞댐」 확인. 보내기 전 아르고스 Q3 회신 다시 확인 = 없음(대표 「진행해」 범위로 진행).

## r61 — ㄴ 6-1 C7 판 (읽기만 · 지시문 :1278 · 빨강이 나와야 맞는 판)

```
[RUN] at = 2026-12-11 05:20:53
[RUN] r61 take = 1/1 | lines = 1 | copy_sha_eq = True | all_copies_eq = True
[C7] same_as_start = False
[RUN] end = 2026-12-11 05:20:53
```

PM 대조: 기대 `[C7] same_as_start = False` 와 같음 · STOP 0.

## ra — CA 판 (읽기만 · 지시문 :1254 · r61 뒤 · 빨강이 나와야 맞는 판)

```
[RUN] at = 2026-12-11 05:21:20
[RUN] ra take = 1/1 | lines = 1 | copy_sha_eq = True | all_copies_eq = True
[CA] approved_eq = False
[RUN] end = 2026-12-11 05:21:20
```

PM 대조: 기대 `[CA] approved_eq = False` 와 같음 · STOP 0.

## 요약 (PM 대조만 · 판정 = 검증팀 ④)

| 덩어리 | 판 | 기대 | 관찰 | 같음 |
|---|---|---|---|---|
| ⓑ | 참 | 6 칸 True · 기대 밖 0 · x1Domain ≠ domain · PIC True | 같음 | ☑ |
| r4p | 빨강(C1 · C5 · C6 · CA) | `[REVERT] … approved_eq_false = True \| all = True` | 같음 | ☑ |
| r41p | 빨강(C0) | `six_named_nonempty = False` + `[STOP] C0 = False -> PM` | 같음 | ☑ |
| r51p | 빨강(C2 · C3 · C4) | C2 · C3 form False · C4 False · RESULT False | 같음 | ☑ |
| b2p | 참 | `[RESULT] trimmed_T = True \| C0_to_C6_CA_all_true = True` · STOP 0 · END | 같음 | ☑ |
| c7s | 쓰기 | `[C7] start_saved = True` | 같음 | ☑ |
| r61 | 빨강(C7) | `[C7] same_as_start = False` | 같음 | ☑ |
| ra | 빨강(CA) | `[CA] approved_eq = False` | 같음 | ☑ |

기대와 다른 줄 0 · 한 메시지 = 한 덩어리 · 회신 본 뒤 다음(어긋남 0) · 다음 = 검증팀 ④(등급 칸) → 아르고스 대조 → 회차 2 개시.

## PM 덧 (검증팀 ④ 한계 ① ② 반영 · 12-11 05:3x)

**보낸 전달기 원문 값** — 각 덩어리 = PR #1258 [02_전달기_원문_아르고스Q3.md](../../0_실측전/P11_개정17/02_전달기_원문_아르고스Q3.md) §4 꼴 글자 그대로(첫 줄 PATH · 끝 줄 `[RUN] end`) · 바뀐 값만 아래(이 창 SendMessage 원문에서 옮김 · 손 고침 0):

| 덩어리 | 꼴 | `$id` | `$exp` | `$want` · `$k` |
|---|---|---|---|---|
| ⓑ | 앵커 | — | `c40ff588974e57ed464141ce7a718137280419b523884d5fa3b3474f0ce1cf03` | — |
| r4p | 개수 지정 | `r4p` | `badc839334d29228a6493098725fb53fafb6f43f450f6d81b6822b1b87e881a3` | 1 · 0 |
| r41p | 개수 지정 | `r41p` | `97b3e6aa148be34efaacedfddc7d602d4ffebc2a43d599620e8b31fee1045f7a` | 1 · 0 |
| r51p | 개수 지정 | `r51p` | `dc278bf43e557ca5332f6f167e77ad4af562073c38c853dabd0e32b811b62cfc` | 1 · 0 |
| b2p | 개수 지정 | `b2p` | `9d5cc965f805f6986568142ae64099a22584be0ef7a8a1c08493d88fcc2bc713` | 2 · 0 |
| c7s | 개수 지정 | `c7s` | `2aa52c5a7f2d3bf8493d2118f18e4661c20787ec3bae93ec5c687e86b79298e6` | 1 · 0 |
| r61 | 개수 지정 | `r61` | `3f8577c310fb7eefff1394421816fd2a2a7eb60ba8aba13c0b96aaddf7d5e1ef` | 1 · 0 |
| ra | 개수 지정 | `ra` | `a4a4e8cb91c09388cd353b1aaa1a9d366313cbafed1cbb26f88daf833935291f` | 1 · 0 |

**대표 말 · 아르고스 시각** — 대표 「진행해」 = 오더 대장 PL-179. 아르고스 Q3 보완 판정 [7599250812](https://github.com/gisskso-lab/hitpan-erp/pull/1258#issuecomment-7599250812)(20:20:24Z = 05:20:24 KST · **종결** · §4 두 꼴 정적 이의 0 · 「`ap` 끝 시각 줄은 중단 때도 찍혀 성공 표지가 아님」) — c7s 실행 시각(05:20:24)과 같은 초 · PM 은 c7s 를 보낸 뒤에야 봄. 이 문서의 PM 대조는 끝 시각 줄이 아니라 사본 안 판정 줄로만 했다.
