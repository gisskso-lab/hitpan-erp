# u15a_receive_v2.ps1 기대 출력 (작4 순서 ② 세움 1/5 · T2 판 · 실측 PC) · 실측팀

| 칸 | 값 |
|---|---|
| 옛 판 | `u15a_receive.ps1`(zip 받는 꼴 · T1/T3) 그대로 둠 |
| 대상 파일 | `u15a_receive_v2.ps1` · UTF-8 BOM · LF · 221 줄 · sha256 `fff8d50f62b549c6159def51950c747e94eb1f0fcf2b480ca9b8d2be73291915` |
| 입력 | `-ExpectManifestSha` = ①′ 회신의 `B7_manifest_sha256`(PM 이 넘김 · 비면 멈춤) · `-ExpectSelfSha` |
| 쓰는 것 | `C:\R1\u15\pub\` 새 폴더(있으면 멈춤 · 덮어쓰기 0) — `build\bundle` 을 복사 · u15b ~ u15e 는 그대로 `pub` 을 읽음 |
| 안 하는 것 | 실행 파일 실행 · DB · 네트워크 · 환경 변수 · 서비스 · 방화벽 · 레지스트리 · `exit` |

| 키 | 기대 꼴 | 멈춤 |
|---|---|---|
| `A0_self_sha256` · `A0_self_sha_match` · `A0_root_ok` · `A0_expect_manifest_given` | yes · yes · yes | 아니면 HALT |
| `A1_bundle_manifest_found` · `A1_bundle_manifest_sha256` · `A1_bundle_manifest_match` · `A1_bundle_files` | yes · ①′ 값 · yes · 193 | no → `HALT reason=bundle_manifest_sha` |
| `A2_pub_exists_before` · `A2_copied_files` | no · 193 | yes → `HALT reason=pub_exists` |
| `A3_manifest_sha_match` · `A3_manifest_lines` · `A3_hash_ok` · `A3_hash_mismatch` · `A3_missing_count` · `A3_extra_count` | yes · 192 · 192 · 0 · 0 · 0 | >0 → `HALT reason=manifest_diff` |
| `A4_hash …` 4 줄 | 64 hex | 증거 `04_대상.txt` 재료 |
| `A4_schema <이름>=<sha256> const_match= src_same=` 16 줄 · `A4_schema_const_match_count` · `A4_schema_src_same_count` | yes · yes · 16/16 · 16 | const 16/16 아니면 `HALT reason=schema_const` |
| `C2_cfg_file_count` · `C2 …` · `C2_*_total` | 2 · False/False/0 · 0 · 0 · 0 | 관찰만 |
| `ERR_count` · `HALT_final` · `HALT_reason` · **`DONE exit=0 code=OK`** | 0 · False · none | — |

- 스키마 상수 = 고정 SHA 의 git blob 바이트 그대로. **개발 PC run1 묶음 값(`00_설계메모` §3 · `u15_0_make_bundle_실행출력.txt` 의 `MK_schema`)과 다르다** — 개발 PC 는 `core.autocrlf=true` 라 `git archive` 가 CRLF 로 바꿔 냈음(예 `00_backoffice_core.sql` run1 `5c1da73f…` ↔ blob `ddc83637…`). 옛 u15a 의 「run1 값과 같아야 함」 칸은 T2 에선 쓰지 않음.
- 줄 수: 끝까지 가면 55 줄(흉내 실측).
