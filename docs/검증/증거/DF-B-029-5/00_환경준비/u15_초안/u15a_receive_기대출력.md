# u15a_receive.ps1 기대 출력 (작4 순서 ② 세움 1/5 · 실측 PC) · 실측팀

| 칸 | 값 |
|---|---|
| 근거 | 실측계획 §3 C2 · §4 공통(실행본 해시 · 스키마 해시) · §7 P2 · P8 |
| 입력 | `-BundleZip`(기본 `C:\R1\u15\in\u15_bundle_355837e9.zip`) · `-ExpectZipSha` · `-ExpectManifestSha` — 운반 길이 정해지고 PM 이 최종 묶음을 만든 뒤 그 값으로 바꿈(지금 기본값 = 12-23 개발 PC 시험 묶음 run1) |
| 쓰는 것 | `C:\R1\u15\pub\` 새 폴더(있으면 멈춤 · 덮어쓰기 0) 한 곳뿐 |
| 안 하는 것 | 실행 파일 실행 · DB · 네트워크 · 환경 변수 · 서비스 · 방화벽 · 레지스트리 · `exit` |

| 키 | 기대 꼴 | 뜻 · 멈춤 |
|---|---|---|
| `U15A_begin_utc/kst` · `ENV_psver` · `ENV_osver` | 시각 · `5.1.x` · `10.0.22631.0` | 머리 |
| `A1_zip_found` · `A1_zip_bytes` · `A1_zip_sha256` · `A1_zip_sha_match` | yes · 숫자 · 64 hex · yes | **no → `HALT=yes reason=zip_sha`** |
| `A2_pub_exists_before` · `A2_expanded_files` | no · 193(run1: MANIFEST 1 + 192) | yes → `HALT reason=pub_exists` |
| `A3_manifest_sha256` · `A3_manifest_sha_match` | 64 hex · yes | no → HALT |
| `A3_manifest_lines` · `A3_hash_ok` · `A3_hash_mismatch` · `A3_missing_count` · `A3_extra_count` | 192 · 192 · 0 · 0 · 0 | 셋 중 하나라도 >0 → `HALT reason=manifest_diff` (어긋난 파일 이름이 `A3_mismatch=` 등으로 앞에 찍힘) |
| `A4_hash api/HitPan.Backoffice.API.dll` 등 4 줄 | 64 hex | 증거 `04_대상.txt` 재료 |
| `A4_schema_count` · `A4_schema <이름>=` 16 줄 | 16 · sha256 | 개발 PC run1 값과 같아야 함(00_설계메모 §3 표) |
| `C2_cfg_file_count` | 2 | api · web 의 appsettings.json |
| `C2 <파일> Cloudflare_section= BaseDomain_key= cf_env_name_lines=` | False · False · 0 (run1 개발 PC 대조 값) | 관찰만 — 계획 §3 C2 · 값 0 |
| `C2_*_total` 3 줄 | 0 · 0 · 0 | 관찰만 |
| `ERR_count` · `HALT_final` · `DONE exit=0` | 0 · False · 끝 줄 | `ERR` 줄 = 예외 형식 이름만 |

- 줄 수: HALT 없을 때 47 줄(흉내 실행 실측).
- 멈춤이면 그 자리에서 회신 — 뒤 덩어리(u15b) 돌리지 않음.
