# u15a_prime_build.ps1 기대 출력 (덩어리 ①′ · 작4 순서 ② 세움 1′/5 · T2 · 실측 PC) · 실측팀

| 칸 | 값 |
|---|---|
| 근거 | `00_설계메모.md` §8 Q1 = T2 · 실측계획 §7 P2 · P8 개정 |
| 대상 파일 | `u15a_prime_build.ps1` · UTF-8 BOM · LF · 571 줄 · sha256 `1becf515302dd628ac64d35c98f912242b7d4163cbec354d20f4ec28ee1e591a` (PM 이 `-ExpectSelfSha` 로 넘김) |
| 실행 꼴 | `powershell -NoProfile -ExecutionPolicy Bypass -File C:\R1\u15_in\u15a_prime_build.ps1 -ExpectSelfSha <위 값>` (덩어리 파일을 둘 자리는 PM 이 정함 · `C:\R1\u15` 안에 두면 안 됨 = `src`/`build` 가드와 무관하나 폐기 때 같이 지워짐) |
| SDK 상수 | `dotnet-sdk-8.0.428-win-x64.zip` · `https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.428/dotnet-sdk-8.0.428-win-x64.zip` · SHA512 `cce1dc5c…35b51c21`(덩어리 안 128 자) · 출처 = 마이크로소프트 공식 `https://builds.dotnet.microsoft.com/dotnet/release-metadata/8.0/releases.json`(12-23 받음 · 그 파일 sha256 `3d181532…0a990` · release 8.0.34 · 2026-11-10 · 런타임 8.0.34 = 실측 PC u14 런타임과 같음) · HEAD 응답 크기 285,304,526 바이트 · 2차 출처(GitHub dotnet/core 8.0.34.json) 404 → 1 출처 대조 |
| 원본 상수 | SHA `355837e90ecad72aca83ec68d50a646422c9f3e4` · 길 4 개(`Directory.Build.props` · `src/HitPan.Backoffice.API` · `src/HitPan.Backoffice` · `installer/backoffice`) · 233 파일 · 원본 목록 sha256 `8af5d434…fc93`(목록 파일 = `u15ap_SRC_MANIFEST_기대_355837e9.sha256` · git blob 바이트 그대로 = `core.autocrlf=false`) |
| 쓰는 것 | `C:\R1\u15\` 아래 `dl` · `sdk` · `sdk.ok` · `home` · `nuget` · `nuget-http` · `nuget-plugins` · `tmp` · `src` · (길 B 일 때) `repo` · `build\bundle` · `build\logs` · `nuget.config` |
| 안 하는 것 | PATH · 레지스트리 · 사용자/시스템 환경 변수 영구 변경 · 서비스 · 방화벽 · DNS · 3306 · 히트판 서비스 · cloudflared · DB · 앱 실행 · msi/exe 설치 · 레포 사본(`C:\R1\hitpan-erp`) 쓰기(fetch · checkout 0 · 읽기 `cat-file` · `archive` 만) · `exit` |

| 키 | 기대 꼴 | 멈춤 |
|---|---|---|
| `U15AP_begin_*` · `ENV_*` · `ENV_mock` | 시각 · 5.1.x · 10.0.22631.0 · False | — |
| `P0_self_sha256` · `P0_self_sha_match` | 64 hex · yes | no → `HALT reason=self_sha` |
| `G1_root=C:\R1\u15` · `G1_root_ok=yes` · `G1_const_override_count=0` · `G1_paths_outside_root=0` | — | 루트 다름 · 상수 덮음 → HALT (C:\R1 쓰기 전) |
| `C1_*` 9 줄 · `C1_set_count` · `C1_HALT` | unset · 0 · no | set → `C1_HALT=yes` · HALT |
| `P1_disk_free_GB` · `P1_git_found` · `P1_git_version` · `P1_tar_found` · `P1_curl_found` · `P1_repo_dir` | ≥6 · yes? · — · yes · yes · yes? | 디스크 <6 → HALT · git 유무 = 첫 관찰 |
| `P1_*_exists_before` 6 줄 | 모두 no (첫 실행) | `src` · `repo` · `build` 있음 → HALT |
| `P1_test_rows_sha256` · `P1_test_rows_eol` · `P1_test_rows_match` | `3e4b04fc…210d`(git 원본 LF 판) 또는 `a8b57e8c…1a7b`(autocrlf=true 작업 사본의 CRLF 판) · `lf` / `crlf` · yes | 없음 / 둘 다 아님(`eol=unknown`) → HALT (SDK 받기 전) · 옛 칸 = `a8b57e8c…1a7b` 한 값(CRLF 판만 받던 꼴 · 12-23 PM 점검 지적으로 바꿈) |
| `P1_trace_*_before` 5 줄 · `P1_path_user_fp` · `P1_path_machine_fp` | 있음/없음 · 12 hex | 관찰만 |
| `B1_zip_reused` · `B1_download_tool=curl exit=0` · `B1_zip_bytes` · `B1_zip_sha512` · `B1_sha512_match` | no · 0 · 285304526 · 128 hex · yes | no → `HALT reason=sdk_sha512` (zip 남김 · 지우지 않음) |
| `B2_sdk_reused` · `B2_sdk_files` · `B2_dotnet_exe` · `B2_dotnet_version` · `B2_runtime_*` | no · 수천 · yes · 8.0.428 · aspnet/netcore 8.0.34 = 1 · 1 | 판 다름 → HALT |
| `B3_repo_has_sha` · `B3_route` | yes → A / no+git → B / git 없음 → C | 길 A 레포에 SHA 없음 → 자동 B |
| `B3_archive_exit` · `B3_untar_exit` (A·B) / `B3_C_download_exit` · `B3_C_zip_sha256` · `B3_C_entries_taken` (C) | 0 · 0 / 0 · 64 hex(관찰만 · GitHub zip 바이트는 고정 보장 없음) · 233 | — |
| `B3_src_files` · `B3_src_manifest_sha256` · `B3_src_match` | 233 · `8af5d434…fc93` · yes | no → `HALT reason=src_manifest` (계산 목록 = `build\logs\SRC_MANIFEST.sha256`) |
| `B4_restore_{api,web}_exit= log_lines= warn= err=` · `B4_publish_{api,web}_exit= … warn_lines= err_lines=` | 0 · >0 · 0 · 0 | exit ≠ 0 → HALT · `log_lines=0` 이면 셈이 빈 로그 위 0 (거짓 0 주의) |
| `B4_build_errors_total` · `B4_build_warnings_total` · `B4_build_server_shutdown_exit` | 0 · 0 · 0 | 관찰 (판정은 검증팀) |
| `B5_bcrypt_net35_sha256` · `B5_bcrypt_net35_match` · `B5_test_rows_src_eol` · `B5_test_rows_copied_sha256` · `B5_test_rows_lf_match` | `79aba09d…86fa` · yes · `lf` / `crlf`(P1 과 같음 · crlf 면 메모리에서 LF 로 바꿔 씀) · `3e4b04fc…210d`(어느 판을 받아도 LF 판) · yes | no → HALT (`test_rows_sha_b5` · `test_rows_lf_b5`) · 옛 칸 = `B5_test_rows_copied_sha256` `a8b57e8c…`(작업 사본 그대로 복사 → u15d `D2_rows_sql_sha256` 기대 `3e4b04fc` 와 어긋남) |
| `CFG_file_count` · `CFG api/appsettings.json …` · `CFG_CLOUDFLARE_env_name_lines` | 2 · 최상위 10 키 · Cloudflare_section=False · cs 2 개 각 7 조각 · secret_seg_nonempty=1 + 1 (레포 공개 개발 값 · 값 안 찍음) · 0 | 관찰만 — u15c 가 둘 다 시험 DB 로 덮음 |
| `B7_manifest_files` · `B7_manifest_sha256` · `B7_bundle_MB` · `B7_hash …` 4 줄 · `MAN <sha256>  <경로>` 192 줄 | 192 · 64 hex (**이 값을 PM 이 u15a v2 `-ExpectManifestSha` 로 넘김**) · ≈54 | 개발 PC 값과 같을 필요 없음 (SDK 판 다름) |
| `Z_trace_*_after` · `Z_path_user_same` · `Z_path_machine_same` · `Z_sdk_processes_left` · `Z_process_env_not_restored` | before 와 같음 · yes · yes · 0 · 0 | 관찰 |
| `ERR_count` · `HALT_final` · `HALT_reason` · **`DONE exit=0 code=OK`** | 0 · False · none | 끝 줄 `code=HALT` / `code=ERR` 이면 그 자리 회신 · u15a v2 돌리지 않음 |

- 줄 수: 끝까지 가면 약 298 줄(12-23 줄끝 고침 뒤 흉내 실측 · `MAN` 192 줄 포함 · 옛 값 약 295 줄 = `P1_test_rows_eol` · `B5_test_rows_src_eol` · `B5_test_rows_lf_match` 3 줄 더하기 전). `-NoFullManifest` 면 약 106 줄(옛 약 103 줄 + 3 · 셈값 · 흉내로 재지 않음).
- 다시 돌릴 때: `dl` zip 은 SHA512 다시 대조해 재사용 · `sdk` 는 `sdk.ok` 표지가 같으면 재사용 · `src` · `repo` · `build` 가 있으면 멈춤(지우기는 PM 덩어리).
