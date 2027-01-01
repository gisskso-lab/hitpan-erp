# 요구사항 추적표 — ERP

> ⚙️ **생성 문서 — 손으로 고치지 않는다.** 원천을 고치고 다시 뽑는다.
> 원천 = `요구사항추적표.md` 한 장(`d2ecde45`)의 ERP 줄을 **글자 그대로** 옮기고 오른쪽 다섯 칸을 더함 · 통합시험 거래 = `06_통합_인수시험/통합시험*.md` · 나무 `d2ecde45`
> 🔴 **「요구 근거」 칸은 요구의 출처가 아니다** — 옛 한 장의 글을 글자 그대로 둔 것이고 닿기만 한 번호가 섞여 있다. 출처 = 맨 오른쪽 「요구 출처(정의서)」 = [요구사항정의서](../01_대표요구사항/요구사항정의서_통합.md) 네 벌의 「출처」 칸(`(범위)` = 닫음 · 미룸 · 뺌을 정한 결정 · `☐` = 요구 미확인).
> 🔴 **읽는 법** — 줄 하나 = 기능 머리 하나(번호 여럿을 품은 머리는 첫 번호). 「**빔**」은 **그 칸에서 못 찾은 것**이지 「없다」가 아니다. 「단위시험」은 이름이 적혀 있다는 것까지이고 통과 · 걸음이 아니다(걸음 = 단위시험결과서). 「통합시험」 = 시나리오의 「기능」 줄에 이 번호가 있는 거래이고 **돌렸다는 뜻이 아니다**. 관찰 = 전부 미측정 · 인수 · 배포 판 = 잇는 칸이 아직 전부 ☐.

## §1 [합]

| 벌 | 기능(머리) | 기능(번호) | 요구 확인 머리(정의서) | 범위를 정한 결정만 있는 머리 | 「요구 근거」 글이 적힌 머리(옛 칸 — 출처 아님) | 구현 커밋이 적힌 머리 | 단위시험 이름이 적힌 머리(증거 아님) | 판이 적힌 머리 | 거래에 걸린 머리 | 개발·검증완료 머리 | WBS 옛 값(머리) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| ERP | 209 | 223 | 141 | 13 | 169 | 187 | 108 | 37 | 127 | 0 | 개발완료·미검증 117 · 개발중 63 · 행 없음 18 · 개발완료·검증중 7 · 미개발 4 |

## §2 [줄]

### 설정관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-001 회사 정보 조회 · 수정 (사업자등록증 8칸 잠금 포함) | DC-164 · PL-001 · #2 | 01 Stage1 · 05 §1.1(표 이름 `tenants` = 낡음 · 실제 `local_company`) · 범위표 01 | `SettingsController` · `SettingsService` · `CompanyController` · 외 1 | `b6530185` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-164 · PL-001 |
| FN-E-002 회사 로고 · 직인 · 출력 머리 그림 올리기 · 상태 · 지우기 | DC-175 | 05 §1.1(로고) · 범위표 01a-7 · REQ-E-002 | `SettingsController` · `SettingsService` | `03d55cf9` | `CompanyImageStoreGateTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-003 직원 계정 목록 · 등록 · 수정 · 계정폐기 | DC-001 · DC-002 · DC-054 · DC-055 · DC-211 · PL-058 · #38 · #40 | 01 Stage1 · 범위표 01a-3 · REQ-E-003(05 에는 `/users` 절이 없다) | `UserController` · `UserService` · `AccountSeatGuard` | `161a21ec` | `AccountSeatGateTests` · `AccountSeatGateSeal1Tests` · `EmployeeAccountLinkGateDbTests` | 1.3.53 | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | DC-001 · DC-002 · DC-054 · DC-055 · DC-211 |
| FN-E-004 계정 「사용 안 함」 · 「다시 사용」 | PL-020 | 범위표 01a-3 · REQ-E-004 | `UserController` · `UserService` | `161a21ec` | `AccountSeatGateTests` · `EmployeeAccountLinkGateDbTests` | **빔** | 🟢 | 개발완료·미검증 | T-10 · T-11 | 미측정 | ☐ | ☐ | DC-055 |
| FN-E-005 계정 비밀번호 초기화 | PL-042 · #40 | 범위표 01a-3 · REQ-E-005 | `UserController` · `UserService` | **빔** | `AccountSeatGateSeal1Tests` | **빔** | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-006 계정 엑셀 일괄 등록 (양식 받기 · 올리기) | **빔** | 범위표 01a-3 · REQ-E-006 | `UserController` · `UserService` | `161a21ec` | `AccountSeatGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-007 사원 ↔ 계정 연결 (연결할 수 있는 사원 조회 · 사원에게 계정 만들기) | DC-204 | 범위표 01a-3 · 01a-11 · REQ-E-007 | `UserController` · `UserService` | `161a21ec` #455 | `EmployeeAccountLinkGateDbTests` | 1.3.53 | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | DC-204 |
| FN-E-008 계정 한도(좌석) 조회 · 「구독계정추가」 창 · 자식 계정 입구 2 | DC-055 · DC-002 · DC-054 · DC-063 | 범위표 01a-3 · 01a-5 · REQ-E-008(대장 상태 ❔ → 이 문서 🟡) | `UserController` · `UserService` | `161a21ec` | `AccountSeatGateTests` | **빔** | 🟡 | 개발중 | T-11 | 미측정 | ☐ | ☐ | DC-055 · DC-002 · DC-054 |
| FN-E-009 사용자별 권한 설정 조회 · 저장 | DC-120 · DC-204 · DC-174 · PL-056 · #11 | 01 Stage1 · 05 §1.4 · 범위표 01a-4 · REQ-E-009 | `PermissionController` · `PermissionService` | `161a21ec` | `PermissionEnforcementGuardTests` · `MainPcLocalPermissionGateTests` | 1.3.53 | 🟡 | 개발중 | T-11 | 미측정 | ☐ | ☐ | DC-120 · DC-230 · DC-204 · DC-174 · DC-269 · DC-270 · DC-263 |
| FN-E-010 옛 권한 화면 | #1 | 문서 미등재 · REQ-E-010(대장 🟡 → 이 문서 🟢 — 화면 · 입구 · 표가 이어져 있다) | `PermissionController` | **빔** | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-015 접속기기 확인 (조회만) | DC-002 · DC-055 · DC-189 · DC-216 · PL-032 | 05 §1.8(「기기 등록 · 티어별 한도」 = 낡음) · 범위표 01a-5 · REQ-E-015 | `AccessStatusController` · `DeviceController` | `c6f0ade1` | **빔** | 1.3.52 | 🟢 | 개발완료·검증중 | **빔** | 미측정 | ☐ | ☐ | DC-002 · DC-055 · DC-189 · DC-299 · DC-335 |
| FN-E-016 자동 로그아웃 설정 (세 칸) | DC-187 | 문서 미등재(01 · 02 · 05 에 없음) · REQ-E-016 | `SettingsController` · `SettingsService` · `CooltimeController` | `e421ef79` | `CooltimeDbGateTests` · `CooltimeSettingsPlaceGateTests` | **빔** | 🟢 | 개발완료·검증중 | **빔** | 미측정 | ☐ | ☐ | DC-187 |
| FN-E-017 사용환경 설정 (22칸) · FN-E-018 단가 검증 · 강제수정 비밀번호 확인 | DC-173 · DC-187 · PL-061 · #1 | 범위표 01a-6 · REQ-E-017 · 018(대장 🟡 → 이 문서 ⚫) | — | `e94ffc12` | `BetaClosedRoutesGateTests` | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-173 · (범위) DC-187 |
| FN-E-019 인쇄 공통 설정 (워터마크 4칸) · 문서별 인쇄 설정 | DC-175 · DC-179 · DC-181 · DC-186 · DC-155 | 01 Stage1 · 05 §1.10 · 범위표 01a-7 · REQ-E-019(대장 🟢 → 이 문서 🟡) | `SettingsController` · `SettingsService` · `PrintSettingsPage` | `8bbc3b45` | `PrintWork3RecurrenceGateTests` · `DocumentPrintPreviewGateTests` | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-175 · DC-329 · DC-330 |
| FN-E-020 양식 템플릿 (순백지 · 양식용지) | DC-176 · DC-177 · DC-178 · DC-179 · DC-180 · DC-076 · 외 1 | 05 §1.11 · 범위표 01a-8 · REQ-E-020 | `FormTemplateController` · `FormTemplateService` | `64fbc781` | `FormYMigrationNoCoordsGateDbTests` · `FormTemplateServiceTests` · `GateTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-176 · DC-177 · DC-178 · DC-179 · DC-180 · DC-076 · DC-330 |
| FN-E-021 이메일(SMTP) 설정 · 시험 발송 | DC-149 | 05 §1.9 · 범위표 01a-9 · REQ-E-021 | `EmailController` · `EmailService` | `4e185348` | `ReturnEmailKeyGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-10 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-022 도우미 연동 | **빔** | **빔** | — | **빔** | **빔** | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | DC-325 · DC-323 · (범위) DC-173 |
| FN-E-023 본인 정보 · 비밀번호 변경 (「사용자정보」) | PL-042 | 05 §1.2 · 02 §2.1 · REQ-E-023 | — | **빔** | **빔** | **빔** | ⬜ | 미개발 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-304 자동 로그아웃 · 「계속 쓰시겠습니까」 (쿨타임) | DC-187 · DC-161 · PL-061 | 문서 미등재 · 대장 REQ-E-304 · A1 REQ-E-016 | `CooltimeController` · `SettingsController` · `CooltimeService` | `5c77dc66` | **빔** | 1.3.69 | 🟢 | 개발완료·검증중 | **빔** | 미측정 | ☐ | ☐ | DC-187 · DC-161 · DC-299 |
| FN-E-325 기기 확인 관문 (기기 승인제) | DC-002 · DC-054 · DC-055 · #1 | 05 §1.8(「기기 등록 · 티어별 한도」 — 옛 과금 꼴) · 범위표 01a-5 · 대장 REQ-E-325 | — | `761e1ffe` | **빔** | 1.3.52 | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-002 · (범위) DC-054 · (범위) DC-055 |
| FN-E-326 접속 현황 · 접속 경보 보기 | DC-054 · DC-055 · PL-029 | 범위표 01a-5 · 대장 REQ-E-326 | `AccessStatusController` | `761e1ffe` | **빔** | 1.3.52 | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-054 · DC-055 |
| FN-E-347 챗봇 외부 연동 설정 | DC-173 · PL-010 · #1 | 범위표 01a-10 · 대장 REQ-E-347 | — | `e94ffc12` | **빔** | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-173 |
| FN-E-354 닫힌 화면 안내 (베타 동안 닫은 6주소) | DC-173 · DC-185 · PL-011 · PL-061 · PL-010 · #1 · #37 | 범위표 01a-6 · 01a-10 · 01b-06 · 01b-11 · 01b-27 · S18 · 대장 REQ-E-354 | — | `15d32292` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-173 · (범위) DC-185 |
| FN-E-372 내 계정 단계 · 메뉴 가름 값 (`my-level`) | DC-085 | 대장에 없음 — 서버 입구 전수 대조에서 찾음(§6-1) | — | **빔** | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | DC-273 |

### 그룹웨어

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-011 사원 목록 · 등록 · 수정 | DC-204 · DC-212 · DC-001 · DC-211 · PL-032 | 01 Stage1 · 05 §1.3(권한 표기 낡음) · 범위표 01a-11 · REQ-E-011 | `EmployeeController` · `EmployeeService` | `161a21ec` | `DeptPositionAutoCreateGuardTests` | 1.3.53 | 🟢 | 개발완료·검증중 | T-11 | 미측정 | ☐ | ☐ | DC-204 · DC-212 · DC-001 · DC-211 |
| FN-E-012 사원 퇴사 사전 점검 · 퇴사 처리 | DC-211 · DC-003 · #1 | 범위표 01a-11 · REQ-E-012 | `EmployeeController` · `EmployeeService` | `f5378ee6` | `EmployeeAccountLinkGateDbTests` · `AccountSeatGateSeal1Tests` | **빔** | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | DC-211 · DC-267 |
| FN-E-013 사원 연차 일수 수정 | #4 | REQ-E-013(옛 문서 대응 없음) | `EmployeeController` · `EmployeeService` | **빔** | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-269 |
| FN-E-014 직책(직급) 목록 · 등록 · 수정 · 삭제 | DC-207 · DC-212 · #37 · #11 | 05 §1.5 · REQ-E-014(대장 🟡 → 이 문서 🟢 — 메뉴 내림은 결재된 것) | `PositionController` · `PositionService` · `EmployeeService` | `17b40cc3` | `OwnerPositionGuardTests` · `DeptPositionAutoCreateGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | DC-207 · DC-212 |
| FN-E-024 부서 목록 · 등록 · 수정 · 삭제 · 사원 등록 때 자동 만들기 | DC-212 | 05 §7.2 · 범위표 14 조각 01b-28 · REQ-E-024 | `DepartmentController` · `DepartmentService` | `0dd701f6` | `GroupwareStage4GuardTests` · `DeptPositionAutoCreateGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | DC-212 |
| FN-E-270 급여 조회 (직원 본인 것) | DC-209 · DC-075 · PL-016 · DC-174 | 01b-29 · REQ-E-270 | `PayrollController` | `787c4d9a` | `PayrollScreenSeparationGateTests` · `PayslipDownloadGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-10 | 미측정 | ☐ | ☐ | DC-209 · DC-075 · DC-174 |
| FN-E-280 결재 설정 (문서 종류별 켬/끔 · 결재선 = 사람) | DC-207 · DC-208 · DC-205 · DC-204 · PL-018 · #37 · #11 | 05 §1.7 · 01a-12 · REQ-E-280 | `ApprovalController` · `EmployeeService` · `EmployeeController` | `a45254a0` | `ApproverCandidateGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-207 · DC-208 · DC-205 · DC-267 |
| FN-E-281 결재라인 설정 (옛 화면) | #1 | 05 §1.6 · REQ-E-281 | `ApprovalLineController` · `ApprovalLineService` | `b8889903` | **빔** | **빔** | ⚫ | 행 없음 | T-09 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-282 🔴 결재 올리기 (상신) | DC-205 · DC-208 | 05 §8 · 01b-37 · REQ-E-282 | `ApprovalTriggerHelper` · `ApprovalService` · `AbsenceService` · 외 8 | `05b9a1b4` | `ErpApprovalSeparationGateTests` · `GroupwareStage4GuardTests` · `ApprovalDocTypeWiringGuardTests` · 외 1 | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-205 · DC-208 · DC-206 |
| FN-E-283 결재관리 (대기 · 완료 · 반려 · 모든 결재 · 문서 종류 거름) | DC-206 · #1 | 05 §8.1 ~ 8.3 · 01b-37 · REQ-E-283 | `ApprovalController` · `ApprovalPendingPage` · `ApprovalSentPage` · 외 1 | `6114efe6` | `ApprovalRetiredAccessGateDbTests` · `MyLevelApprovalViewGateTests` · `ApprovalRetiredAccessGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-206 · DC-266 |
| FN-E-284 🔴 결재 처리 (승인 · 반려 → 원본 반영) | DC-210 · DC-004 · DC-213 · #6 | 05 §8 · 01b-37 · REQ-E-284 | `ApprovalController` · `LeaveBalanceHelper` · `ChatService` | `05b9a1b4` | `ApprovalDocTypeWiringGuardTests` · `ResignApprovalLineGuardTests` · `GroupwareStage4GuardTests` | **빔** | 🟡 | 개발중 | T-09 | 미측정 | ☐ | ☐ | DC-210 · DC-004 · DC-207 · DC-214 · DC-272 |
| FN-E-285 실시간 알림 (알림 종) | DC-213 · DC-194 | 범위표 06-14 · 06-19 · 06-27 · REQ-E-285 | — | `88fa8abb` | `ApprovalNotifyGuardTests` · `ChatNotificationRouteTests` · `DeviceApprovalNotifyGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-213 · DC-174 |
| FN-E-286 부서 관리 (지도의 024 와 같은 화면) | DC-212 | 05 §7.2 · 01b-28 · REQ-E-286(= REQ-E-024) | `DepartmentController` · `DepartmentService` · `EmployeeService` | `0dd701f6` | `DeptPositionAutoCreateGuardTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-212 |
| FN-E-287 직원 현황 · 직위 화면 | DC-207 · DC-212 · #37 · #11 | 05 §7.1 · §7.3 · REQ-E-287 | — | `86c6a938` | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-207 · DC-212 |
| FN-E-288 근태 — 출근 · 퇴근 찍기 · 목록 | DC-204 · DC-187 · PL-060 | 05 §7.4 · §7.5(낡음 — 달력 따로) · 01b-30 · REQ-E-288 · 범위표 K23(근태 조회 = 본인 + | `HrController` | `6caea108` | `GroupwareStage0GuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-204 · DC-187 · DC-174 |
| FN-E-289 근태 대리 입력 · 퇴근 시각 고치기 · 고친 이력 | DC-204 | 01b-30 · REQ-E-289 | `HrController` | `72710399` | `AttendanceProxyGuardTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-204 · DC-187 · DC-270 |
| FN-E-290 초과근무 신청 · 목록 · 승인 | DC-206 · DC-213 · DC-004 | 05 §7.7 · 01b-31 · REQ-E-290 | `HrController` | `39119824` | `OvertimeApproverGateGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-206 · DC-213 · DC-004 · DC-214 |
| FN-E-291 연차 신청 · 승인 · 반려 · 휴가 달력 · 전사 현황 | DC-173 · PL-015 · #20 | 05 §7.6(낡음 — 화면 셋) · 01b-32 · REQ-E-291 | `LeaveRequestController` · `LeaveRequestService` · `LeaveBalanceHelper` | `255fcc58` | `GroupwareStage4GuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-174 · DC-269 · (범위) DC-173 |
| FN-E-292 연차 부여 — 제안값 → 확정 · 부여 내역 · 회사 연차 정책 | DC-003 · #11 | 05 §7.6 · REQ-E-292 | `AnnualLeaveController` | `255fcc58` | `AnnualLeaveEngineGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-269 · DC-265 |
| FN-E-293 휴직 신청 · 상신 · 승인 · 반려 · 취소 · 복직 | DC-210 | 01b-33 · REQ-E-293(05 에 절 없음) | `AbsenceController` · `AbsenceService` | `39119824` | `AbsenceGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-210 · DC-004 |
| FN-E-294 보고서관리 (일일 · 주간 · 월간 · 경위서 · 출장/외근) | DC-213 · DC-204 | 01b-34 · REQ-E-294(05 에 절 없음) | `WorkReportController` · `WorkReportService` | `2bee68f0` | `WorkReportGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-213 |
| FN-E-295 경비 신청 (직원) · 내 신청 현황 | DC-209 · DC-074 · PL-059 | 05 §7.8 · 01b-35 · REQ-E-295 | `HrController` | `50d9f546` | `HrExpenseScopeGateTests` · `ExpenseLinkGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-09 | 미측정 | ☐ | ☐ | DC-209 · DC-214 · DC-213 · (범위) DC-074 |
| FN-E-296 ~ FN-E-299 사내 메신저 (방 · 메시지 · 파일 · 문서 붙이기) | DC-213 · DC-204 · DC-173 · DC-171 · DC-094 · PL-006 · 외 1 | 범위표 06-1 ~ 06-26 · REQ-E-296 ~ 299(05 에 메신저 절 없음) | `ChatController` · `ChatService` | `15d32292` #1022 | `BetaClosedChatGateTests` · `BetaClosedChatHttpGateTests` · `ChatGuardTests` · 외 4 | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-213 · DC-272 · DC-174 · DC-171 · (범위) DC-173 |
| FN-E-300 근로계약서 작성 · 발송 · 서명 / FN-E-301 전자서명 이력 · 서명 · 무효화 / FN-E-303 간편 인증 대화창 | DC-211 · DC-221 · PL-041 | 05 §7.9 · §7.10 · 01b-36 · REQ-E-300 · 301 · 303 | `LaborContractController` · `ESignController` · `LaborContractService` · 외 1 | `255fcc58` | **빔** | **빔** | 🟡 | 개발중 | T-06 · T-10 · T-11 | 미측정 | ☐ | ☐ | DC-211 |
| FN-E-302 전자 퇴직서 작성 · 제출 · 철회 · 수리 | DC-211 | 01b-36 · REQ-E-302(05 에 절 없음) | `ResignationController` · `ResignationService` · `EmployeeService` | `a45254a0` | `ResignApprovalLineGuardTests` · `ResignedLoginGateGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | DC-211 |

### 업체관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-030 업체 목록 · 검색 · 쪽 나눠 보기 · 한 건 조회 | PL-034 · DC-096 | 01 Stage2 · 05 §2.1 · 범위표 01a-13 · REQ-E-030 | `PartnerController` · `PartnerService` | `bcb0ff68` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-031 업체 등록 · 수정 | #20 | 05 §2.1 · 범위표 01a-13 · REQ-E-031 | `PartnerController` · `PartnerService` | `bf0f7c85` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-032 업체 삭제 (지움 표시) | DC-174 · #1 | 범위표 01a-13 · REQ-E-032(대장 🟢 → 이 문서 🟡 — 결재와 코드가 다르다) | `PartnerController` · `PartnerService` | `f09db6ab` | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-174 |
| FN-E-033 업체 목록 엑셀 내보내기 | **빔** | 문서 미등재 · REQ-E-033 | `GridExportController` · `ExcelExportService` · `GridExportService` | `6b5653c3` | `GridExcelFormatGuardTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-276 |
| FN-E-034 업체 연락처(명함) 관리 | **빔** | **빔** | — | **빔** | **빔** | **빔** | ⬜ | 미개발 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-035 업체 × 품목 특별단가 조회 · 저장 · 삭제 | **빔** | 05 §2.3 · 범위표 01a-14 · REQ-E-035(대장 🟢 → 이 문서 🟡) | `PartnerController` · `PartnerService` | `30c7554d` | `SpecialPriceEntryGateTests` | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-280 |
| FN-E-036 업체 특별단가 — 「마스터용」 두 번째 입구 | #1 | 문서 미등재 · REQ-E-036 | `PartnerController` · `PartnerService` | **빔** | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-037 전표 입력 때 단가 안내 (특별단가 · 최근 단가) | DC-003 · #16 | 05 §2.3 「우선순위」 · REQ-E-037 | `PartnerController` · `PartnerService` | `30c7554d` | `SpecialPriceEntryGateTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-280 · DC-215 |
| FN-E-038 업체별 원장 | DC-174 | 05 §2.2(낡음) · 범위표 01a-15 · REQ-E-038(대장 🟡 → 이 문서 🟢 — 지금 화면이 결재된 꼴이다) | `ReportController` | `e2a18a25` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-07 · T-15 | 미측정 | ☐ | ☐ | DC-174 · DC-240 |
| FN-E-039 업체 미수 연령 분석 · 잔액 조회 | DC-110 | REQ-E-039(대장 ❔ → 이 문서 🟢 — 부르는 화면 2곳을 찾았다) | `PartnerController` | `7372f7ff` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |

### 상품관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-040 상품 목록 · 검색 · 한 건 조회 | **빔** | 01 Stage2 · 05 §2.4 · 범위표 01a-16 · REQ-E-040 | `ItemController` · `ItemService` | `4bff3e4c` | `ItemMasterDtoTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-252 |
| FN-E-041 상품 등록 · 수정 | DC-070 · DC-071 · DC-003 · DC-196 · PL-054 · #4 | 05 §2.4 · 범위표 01a-16 · REQ-E-041 | `ItemController` · `ItemService` · `BomService` | `42ddd7e4` | `ItemMasterDtoTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-070 · DC-071 · DC-196 · DC-254 |
| FN-E-042 상품 삭제 (지움 표시) | **빔** | 범위표 01a-16 · REQ-E-042(대장 🟢 → 이 문서 🟡) | `ItemController` · `ItemService` | `a56713cf` | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-174 |
| FN-E-043 상품 분류(그룹) | **빔** | 05 §2.4 「카테고리」 · REQ-E-043 | `ItemController` · `ItemService` | **빔** | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-044 상품 규격 목록 · 등록 · 수정 · 끄기 | **빔** | 05 §3.1 「규격 콤보」 한 줄 · REQ-E-044 | `ItemSpecController` · `ItemSpecService` | `dec42b29` | `ItemSpecServiceTests` · `ItemSpecDtoTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-045 상품 특별단가 조회 · 저장 · 삭제 | DC-174 | 05 §2.6 · 범위표 01a-18 · REQ-E-045 | `ItemController` · `ItemService` | `1b58bc33` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-174 · DC-215 · DC-280 |
| FN-E-046 상품별 원장(수불) | **빔** | 05 §2.5 · 범위표 01a-19 · REQ-E-046 | `ReportController` | `0847cfdf` | `LedgerDuplicateGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-07 | 미측정 | ☐ | ☐ | DC-240 |
| FN-E-047 BOM 목록 · 상세 조회 | **빔** | 01 Stage2 · 05 §2.7 · 범위표 01a-17 · REQ-E-047 | `BomController` · `BomService` | `4bff3e4c` | `BomLevelProducibleGateTests` · `BomWorkflowTests` | **빔** | 🟢 | 개발완료·미검증 | T-06 | 미측정 | ☐ | ☐ | DC-258 · DC-254 |
| FN-E-048 BOM 등록 · 수정 · 삭제 | **빔** | 05 §2.8 · 범위표 01a-17 · REQ-E-048(대장 🟢 → 이 문서 🟡) | `BomController` · `BomService` | `68b74be1` | `BomWorkflowTests` · `SalesPurchaseVoucherGateDbTests`(BomSave) | **빔** | 🟢 | 개발중 | T-06 | 미측정 | ☐ | ☐ | DC-254 |
| FN-E-049 BOM 을 상품으로 등록 | **빔** | 문서 미등재 · REQ-E-049 | `BomController` · `BomService` | `68b74be1` | `SalesPurchaseVoucherGateDbTests`(BomSave) | **빔** | 🟢 | 개발완료·미검증 | T-06 | 미측정 | ☐ | ☐ | DC-254 |
| FN-E-050 🔴 BOM 조립(생산) — 가능 점검 · 조립 | DC-016 · DC-070 · DC-071 · #3 · #20 | 01 Stage2 「동일 트랜잭션」 · 범위표 01a-40 · REQ-E-050 | `BomController` · `BomService` | `4dfd711c` | `BomWarehouseResolutionGateTests` · `SalesPurchaseVoucherGateDbTests`(BomSave) | **빔** | 🟢 | 개발완료·미검증 | T-06 | 미측정 | ☐ | ☐ | DC-254 · DC-253 |
| FN-E-051 BOM 해체 | #3 | 범위표 01a-40 · REQ-E-051 | `BomController` · `BomService` | `4dfd711c` | `BomWarehouseResolutionGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-06 | 미측정 | ☐ | ☐ | DC-254 |
| FN-E-052 안전재고 알림 조회 · 무시 · 알림에서 바로 발주 | DC-003 · DC-073 · #20 | 05 §2.4 「안전재고, 자동발주」 · 범위표 01a-20 · REQ-E-052 | `BomController` · `BomService` · `IPurchaseService` | `4bff3e4c` | `StockAlertIdempotencyGateTests` · `AutoChainPolicyGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-06 | 미측정 | ☐ | ☐ | DC-073 · DC-255 · DC-256 · DC-257 |

### 판매관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-200 견적서 등록 · 수정 · 삭제 · 조회 | PL-019 · #6 | 01 Stage4 · 05 §4.1 · 범위표 01b-01 · 대장 REQ-E-200 | `QuotationController` · `QuotationService` | `44a79450` | `SalesChainLinkGateTests` · `SalesChainNoDuplicateGateTests` · `SalesPurchaseVoucherGateDbTests`(ChainCopy) · `SalesPurchaseVoucherGateDbTests`(QuoteConvert) · `DoublePressGateTests` · `VatRoundingScreenGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-04 · T-10 | 미측정 | ☐ | ☐ | DC-263 · DC-786 |
| FN-E-201 견적 → 수주 전환 | **빔** | 05 §4.1 · 01b-01 · REQ-E-201 | `QuotationController` | `6f2f39bc` | `VoucherSaveItemTenantGateDbTests` · `SalesChainDupGuardGateTests` · `SalesPurchaseVoucherGateDbTests`(ChainCopy) · `SalesPurchaseVoucherGateDbTests`(QuoteConvert) · `DoublePressGateTests` | **빔** | 🟢 | 개발중 | T-04 | 미측정 | ☐ | ☐ | ☐(요구 미확인) · DC-786 |
| FN-E-202 견적현황 | **빔** | 05 §4.2 · 01b-02 · REQ-E-202 | `ReportController` · `ReportService` | `88890f6a` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-203 수주서 등록 · 수정 · 삭제 · 조회 | **빔** | 01 Stage4 · 05 §4.3 · 01b-01 · REQ-E-203 | `SalesController` | `1951cafb` | `VoucherSaveItemTenantGateDbTests` · `SalesWorkflowTests` · `SalesOrderDtoTests` · `SalesPurchaseVoucherGateDbTests`(ChainCopy · PartnerLock) · `DoublePressGateTests` | **빔** | 🟢 | 개발중 | T-04 | 미측정 | ☐ | ☐ | DC-243 · DC-242 · DC-263 · DC-786 |
| FN-E-204 수주 → 거래명세서 전환 (잔량만큼) | DC-159 · DC-242 | 05 §4.3 · 01b-01 · REQ-E-204 | `SalesController` | `8f56c714` | `SalesRemainingQtyGateTests` · `SalesPurchaseVoucherGateDbTests`(ChainCopy) · `DoublePressGateTests` | 1.3.30 | 🟢 | 개발완료·미검증 | T-04 | 미측정 | ☐ | ☐ | DC-243 · DC-242 · DC-786 |
| FN-E-205 수주현황 | **빔** | 05 §4.4 · 01b-03 · REQ-E-205 | `ReportController` · `ReportService` | `88890f6a` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-206 거래명세서 등록 · 수정 · 삭제(저장분) · 조회 | DC-191 · DC-246 · PL-064 · #6 | 01 Stage4 · 05 §4.5 · 01b-01 · REQ-E-206 | `SalesController` | `290e77c3` | `VoucherSaveItemTenantGateDbTests` · `DeliveryUpdateRowCountGateTests` · `P0DeliveryPathGateTests` · 외 2 · `SalesPurchaseVoucherGateDbTests`(SourceLine · ChainCopy · PartnerLock · DirectReceipt · SameKeySale) · `VoucherPartnerLockScreenGateTests` | 1.3.30 | 🟢 | 개발중 | T-04 · T-05 | 미측정 | ☐ | ☐ | DC-215 · DC-243 · DC-246 · DC-247 · DC-191 · DC-259 · DC-285 · DC-071 · DC-263 · DC-786 |
| FN-E-207 🔴 거래명세서 확정 → 재고 차감 · 수불 원장 · 분개 · 거래처 잔액 · 월 집계 | DC-240 · PL-034 · PL-064 · #3 | 01 Stage4 · 05 §4.5 · 01b-01 · REQ-E-207 · 표준 `00_표준_차수별핵심문서_전환기준.md`  | `SalesController` · `MonthlySummaryGuard` · `AutoJournalHelper` | `e74cd217` | `SalesWorkflowTests` · `StockNegativeGuardTests` · `StockLedgerInsertOnlyTests` · 외 3 · `SalesPurchaseVoucherGateDbTests`(Overlap · DeletedMaster · SourceLine) | 1.3.30 | 🟢 | 개발중 | T-04 · T-06 · T-09 | 미측정 | ☐ | ☐ | DC-240 · DC-243 · DC-246 · DC-247 · DC-251 · DC-263 |
| FN-E-208 판매 확정 때 조립품 자재 자동 출고 | #20 | 01b-01 · 01a-40 · REQ-E-208 | — | `beb591ce` | `BomWarehouseResolutionGateTests` · `BomLevelProducibleGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-06 | 미측정 | ☐ | ☐ | DC-259 · DC-251 · DC-071 |
| FN-E-209 확정 거래명세서 취소 (재고 · 분개 · 잔액 되돌림) | DC-159 · DC-246 · #3 | 05 §4.5 · 01b-01 · REQ-E-209 | `SalesController` | `bf0f7c85` | `LegacyBalanceFormulaGateTests` · `ReturnDeliveryLinkGateTests` | 1.3.30 | 🟢 | 개발중 | T-05 | 미측정 | ☐ | ☐ | DC-246 · DC-247 · DC-285 · DC-263 |
| FN-E-210 부족 자재 자동 발주 묻기 · 만들기 | DC-003 · #20 | 옛 문서 미등재 · REQ-E-210 | `SalesController` | `42ddd7e4` | `AutoChainPolicyGateTests` · `OrderAutoCreateAndCreatedByGateTests` · `SalesPurchaseVoucherGateDbTests`(SalesAutoOrder) | **빔** | 🟢 | 개발완료·미검증 | T-06 | 미측정 | ☐ | ☐ | DC-256 · DC-257 · DC-073 · DC-255 · DC-786 |
| FN-E-211 판매반품 (마이너스 전표) 등록 · 수정 · 확정 · 취소 · 삭제 | DC-072 · DC-159 · DC-179 · DC-241 · DC-186 · #3 | 01 Stage4(「판매반품」) · 01b-01 · REQ-E-211 | `SalesController` · `SalesService` · `DeliveryService` | `9a6a20b1` | `SalesReturnDetailItemTenantGateDbTests` · `VoucherSaveItemTenantGateDbTests` · `TaxInvoiceMigratedLockGateTests` | 1.3.30 · 1.3.13 · 1.3.15 | 🟢 | 개발중 | T-05 | 미측정 | ☐ | ☐ | DC-072 · DC-241 · DC-242 · DC-243 · DC-244 · DC-245 · DC-246 · DC-260 · DC-347 · DC-348 · DC-263 |
| FN-E-212 판매반품 현황 (전용 화면) | DC-072 | 옛 문서 미등재 · REQ-E-212 | `ReportController` | `7945c2b7` | **빔** | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | DC-215 · (범위) DC-072 |
| FN-E-213 판매현황 · FN-E-214 판매순위표 · FN-E-216 판매통계 | **빔** | 05 §4.6 · 01b-04 · REQ-E-213 / 01b-05 · REQ-E-214 / 01b-07 · REQ-E-216 | `ReportController` | `2fed81d5` | **빔** | **빔** | 🟢 | 개발중 | T-07 | 미측정 | ☐ | ☐ | DC-261 · DC-246 |
| FN-E-215 판매수익성분석 | DC-173 · PL-011 | 05 §4.6(현행 기능으로 적혀 있음 — 낡음) · 01b-06 · REQ-E-215 | `ReportController` · `ReportService` · `SalesProfitabilityPage` | `c2cb10dd` | `BetaClosedRoutesGateTests` · `BetaClosedServerGateTests` | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-173 |
| FN-E-217 엑셀 올려서 전표 일괄 등록 | **빔** | 05 §4.7(「일괄 등록」이라 적음 — 코드와 다름) · REQ-E-217 | `DocumentController` · `ExcelImportPage` | **빔** | **빔** | **빔** | 🎭 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-218 전표 PDF · 엑셀 내려받기 · 인쇄 미리보기 | DC-175 · DC-176 · DC-177 · DC-178 · DC-181 · PL-019 · 외 1 | 05 §1.10 · 01a-7 · REQ-E-218 | `DocumentController` | `b09cab91` | `DocumentPrintPreviewGateTests` · `TaxInvoicePdfRenderGuardTests` | **빔** | 🟢 | 개발중 | T-04 | 미측정 | ☐ | ☐ | DC-175 · DC-176 · DC-177 · DC-178 · DC-181 · DC-276 · DC-328 · DC-329 · DC-332 · DC-333 |
| FN-E-219 전표 메일 발송 · 발송 이력 · 거래처 메일 주소 불러오기 | **빔** | 05 §1.9 · 01a-9 · REQ-E-219 | `EmailController` · `EmailService` | `8863d5ab` | `ReturnEmailKeyGateTests` | **빔** | 🟢 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-281 · DC-328 |
| FN-E-220 전표 팩스 발송 · 팩스 설정 · 이력 | **빔** | 옛 문서 미등재 · REQ-E-220 | `FaxController` · `FaxService` | `42ddd7e4` | **빔** | **빔** | 🎭 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-281 |
| FN-E-230 거래명세서 여러 장 한 번에 저장 | **빔** | 옛 문서 미등재 · REQ-E-230 | `DeliveryBatchController` · `DeliveryBatchService` | `06f627c6` | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-232 옛 주소 `/quotes` | **빔** | REQ-E-232 | — | **빔** | **빔** | **빔** | ⬜ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |

### 매입관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-070 발주서 등록(임시저장) | DC-070 · DC-186 · DC-205 · #2 | 01 Stage3 · 05 §3.1 · 범위표 01a-39 | `PurchaseController` · `PurchaseService` | `6e16f7dd` | `VoucherSaveItemTenantGateDbTests` · `DoublePressGateTests` | 1.3.30 | 🟢 | 개발완료·미검증 | T-02 · T-06 | 미측정 | ☐ | ☐ | ☐(요구 미확인) · DC-786 |
| FN-E-071 발주서 목록 · 단건 조회 | DC-215 | 05 §3.1 | — | `d03ca9e7` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-02 | 미측정 | ☐ | ☐ | DC-215 · DC-257 |
| FN-E-072 발주서 수정 | **빔** | 05 §3.1(수정 언급 없음) | `PurchaseController` · `PurchaseService` | **빔** | `SalesPurchaseVoucherGateDbTests`(OrderUpdate) | **빔** | 🟢 | 행 없음 | **빔** | 미측정 | ☐ | ☐ | DC-263 |
| FN-E-073 발주서 삭제 | DC-215 · PL-042 | 대장: 기존 문서 대응 없음 | `PurchaseService` | `469d79ed` | `PurchaseChainGuardGateTests` | 1.3.28 | 🟢 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-215 · DC-249 · DC-263 |
| FN-E-074 발주 → 매입 전환 | DC-071 · DC-215 · DC-003 · #6 | 05 §3.3 「발주에서 가져오기」 · 범위표 01a-39 | `PurchaseService` | `b3f8b8b5` | `PurchaseChainGuardGateTests` · `PurchaseWorkflowTests` · `VoucherSaveItemTenantGateDbTests` · `DoublePressGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-02 | 미측정 | ☐ | ☐ | DC-071 · DC-215 · DC-256 · DC-786 |
| FN-E-075 발주현황 | **빔** | 05 §3.2 · 범위표 01a-20 | `ReportController` · `ReportService` | `5e52c7db` | **빔** | **빔** | 🟢 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-076 매입(입고) 전표 등록(임시저장) | DC-071 · DC-070 · #6 | 01 Stage3 · 05 §3.3 · 범위표 01a-39 | `PurchaseController` · `PurchaseService` | `6e16f7dd` | `VoucherSaveItemTenantGateDbTests` · `SalesPurchaseVoucherGateDbTests`(SourceLine · ChainCopy · DirectReceipt · PartnerLock) · `VoucherPartnerLockScreenGateTests` · `SalesPurchaseVoucherGateDbTests`(SaveKey) | 1.3.30 | 🟢 | 개발중 | T-02 | 미측정 | ☐ | ☐ | DC-070 · DC-071 · DC-253 · DC-786 |
| FN-E-077 매입 전표 목록 · 단건 조회 | DC-215 | 05 §3.3 | — | `44ebaedf` | `PurchaseReturnLinkDisplayGateTests` · `PurchaseReceiptReturnStatusGateTests` | 1.3.30 · 1.3.20 | 🟢 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-215 |
| FN-E-078 매입 전표 수정 | **빔** | 없음 | `PurchaseController` · `PurchaseService` | **빔** | `SalesPurchaseVoucherGateDbTests`(DirectReceipt) | **빔** | 🟢 | 미개발 | **빔** | 미측정 | ☐ | ☐ | DC-263 · DC-786 |
| FN-E-079 매입 확정 → 재고 입고 · 수불 원장 · 분개 · 미지급 반영 | DC-073 · DC-205 · PL-034 · PL-042 · #3 | 01 Stage3 · 05 §3.3 · 범위표 01a-39 | `PurchaseController` · `PurchaseService` · `AutoJournalHelper` · 외 1 | `290e77c3` | `PurchaseWorkflowTests` · `PurchaseChainGuardGateTests` · `PurchaseParityGateTests` · 외 3 · `SalesPurchaseVoucherGateDbTests`(DeletedMaster · SourceLine) | 1.3.30 | 🟢 | 개발중 | T-02 · T-06 | 미측정 | ☐ | ☐ | DC-240 · DC-248 · DC-073 · DC-205 · DC-263 · DC-786 · DC-787 |
| FN-E-080 매입 확정취소 | DC-159 · PL-042 | 서버 안내 문구에만 | — | `1be60136` | **빔** | **빔** | ⬜ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | DC-263 |
| FN-E-081 매입 전표 삭제 | DC-215 | 대장: 없음 | `PurchaseService` | `bf0f7c85` | `PurchaseChainGuardGateTests` | 1.3.28 | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-215 · DC-249 · DC-263 · DC-786 |
| FN-E-082 매입 → 반품 전환 | DC-215 · #6 | 05 §3.5 「매입에서 가져오기」 | `PurchaseService` | `6e16f7dd` | `PurchaseReturnConvertGateTests` | 1.3.19 | 🟢 | 개발완료·미검증 | T-03 | 미측정 | ☐ | ☐ | DC-215 |
| FN-E-083 매입반품 등록 · 수정(임시저장) | DC-072 · DC-186 · #6 | 01 Stage3 · 05 §3.5 | — | `6e16f7dd` | `VoucherSaveItemTenantGateDbTests` · `PurchaseReturnListParityGateTests` · `PurchaseReturnTests` · 외 1 | 1.3.30 | 🟢 | 개발중 | T-03 | 미측정 | ☐ | ☐ | DC-260 · DC-263 |
| FN-E-084 매입반품 확정 → 재고 차감 · 수불 원장 · 역분개 · 미지급 차감 | DC-215 · DC-205 · PL-034 · #3 | 05 §3.5 「재고 차감」 · 범위표 01a-39 | `PurchaseController` · `PurchaseService` | `9314eaee` | `PurchaseWorkflowTests` · `ReturnReportConfirmedOnlyGateTests` · `ReturnDoubleClickGuardTests` | 1.3.30 | 🟢 | 개발중 | T-03 | 미측정 | ☐ | ☐ | DC-215 · DC-240 · DC-248 · DC-250 · DC-263 |
| FN-E-085 매입반품 확정취소 | #3 | 범위표 01a-22 「취소는 역 INSERT」 · 옛 01 · 05 에 없음(대장 §3-3) | `PurchaseController` · `PurchaseService` | `91f18ee5` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-03 | 미측정 | ☐ | ☐ | DC-263 |
| FN-E-086 매입반품 삭제 | **빔** | 대장: 없음 | `PurchaseService` | `b3f8b8b5` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-03 | 미측정 | ☐ | ☐ | DC-249 · DC-263 |
| FN-E-087 반품 사유 목록 | DC-120 · #11 | 05 §3.5 「6종 사유 + 메모」(낡음) | `PurchaseService` | `d03ca9e7` | `PurchaseReturnReasonTests` | **빔** | 🟢 | 개발완료·미검증 | T-03 | 미측정 | ☐ | ☐ | DC-260 |
| FN-E-088 매입현황 | DC-215 | 05 §3.4 · 범위표 01a-21 | `ReportController` · `ReportService` | `4be2478a` | `PurchaseReturnInReportsGateTests` | 1.3.30 | 🟢 | 개발중 | T-02 · T-07 | 미측정 | ☐ | ☐ | DC-262 · DC-261 |
| FN-E-089 반품현황 | DC-215 | 05 §3.6 · 범위표 01a-22 | `ReportController` · `ReportService` | `9314eaee` | `ReturnReportConfirmedOnlyGateTests` · `PurchaseReturnListSqlGateTests` · `PurchaseReturnListParityGateTests` | 1.3.19 | 🟢 | 개발완료·미검증 | T-03 | 미측정 | ☐ | ☐ | DC-215 · DC-261 |
| FN-E-090 매입순위표 · 매입통계 | DC-215 | 05 §3.4 · 범위표 01a-23 · 01a-24 | — | `142d7753` | **빔** | 1.3.30 | 🟢 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-262 · DC-261 |
| FN-E-091 매입 요약 | **빔** | 02 §2.3 · 05 §3.4 | — | `8e381a97` | **빔** | **빔** | 🟡 | 행 없음 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-092 「매입」 머리 화면 | **빔** | 문서 미등재 | — | `10909bd0` | **빔** | **빔** | ⬜ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-093 초과입고 허용 · 마이너스재고 허용 규칙 | DC-173 | 범위표 01a-6(「22칸이 흐름에 안 이어짐」) | `SalesService` | `604318c5` | `StockNegativeGuardTests` | **빔** | 🟡 | 개발중 | T-02 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-094 매입 · 반품 확정 뒤 결재 문서 자동 만들기 | DC-205 · DC-208 | 05 §3.1 「결재 라인 통합」(낡음) · 범위표 01a-12 | `ApprovalTriggerHelper` · `ApprovalService` | `6114efe6` | **빔** | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-205 · (범위) DC-208 |

### 계산서관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-221 세금계산서 발행 (확정 거래명세서에서) | DC-160 · DC-199 · DC-097 · PL-004 · #6 | 01 Stage4(그림이 「거래명세서 → 재고 차감 → 세금계산서 → 매출」로 적혀 있음 — 낡음) · 01b-09 · REQ | `TaxInvoiceController` | `44098aaa` | `TaxInvoiceMigratedLockGateTests` · `TaxInvoiceWorkflowTests` | 1.3.30 | 🟡 | 개발중 | T-04 | 미측정 | ☐ | ☐ | DC-097 · DC-285 · (범위) DC-160 · (범위) PL-004 |
| FN-E-222 세금계산서 발행이력 조회 · 취소 | DC-159 | 01b-08 · REQ-E-222 | `TaxInvoiceController` | `c60de6f5` | `TaxInvoiceMigratedLockGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-04 · T-05 | 미측정 | ☐ | ☐ | DC-159 · DC-246 |
| FN-E-223 마이너스 계산서 (수정세금계산서 · 판매반품에서) | DC-159 | 옛 문서 미등재 · REQ-E-223 | `TaxInvoiceController` | `f0f86e13` | `TaxInvoiceMigratedLockGateTests` · `CreditNoteChainGateTests` | **빔** | 🟡 | 개발중 | T-05 | 미측정 | ☐ | ☐ | DC-241 · DC-244 · DC-159 |
| FN-E-224 세금계산서 통계 | DC-185 · PL-011 · #20 | 01b-11 · REQ-E-224 | — | `e94ffc12` | `BetaClosedRoutesGateTests` | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-185 |
| FN-E-225 범용인증서 관리 · FN-E-226 전자세금계산서 인증서 | DC-160 · PL-004 · #1 | 01b-10 · REQ-E-225 / 01a-25 · REQ-E-226 | `CertificateController` · `TenantCertificateService` · `TaxInvoiceCertController` | `c185412f` | **빔** | **빔** | 🟡 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-160 |
| FN-E-227 「전자세금계산서 관리」 · 「홈택스 연동 설정」 | DC-160 · PL-004 | 01b-09 주변 · REQ-E-227 | — | **빔** | **빔** | **빔** | 📌 | 미개발 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-160 · (범위) PL-004 |

### 재고관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-053 창고 목록 · 등록 · 수정 · 삭제 | DC-070 · DC-071 | 05 §5.6 · 범위표 01a-31 · REQ-E-053 | `WarehouseController` | `e657a1e2` | `WarehousePickingGateTests` | **빔** | 🟢 | 개발중 | T-07 | 미측정 | ☐ | ☐ | DC-070 · DC-071 · DC-253 · DC-282 |
| FN-E-054 🔴 재고 실사 · 조정 · 조정 이력 | #3 | 05 §5.3(「`adjust_history` 별도 추적」 = 낡음) · 범위표 01a-28 · REQ-E-054 | `StockController` · `StockService` | `0847cfdf` | `StockIntegrityTests` · `StockNegativeGuardTests` · `WarehouseDeleteGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-07 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-055 🔴 재고 이송 · 이송 현황 | DC-071 · DC-003 | 05 §5.4 · §5.5 · 범위표 01a-29 · 01a-30 · REQ-E-055 | `StockController` · `StockService` | `4c4f8fc6` | **빔** | **빔** | 🟢 | 개발중 | T-07 · T-11 | 미측정 | ☐ | ☐ | DC-071 · DC-251 |
| FN-E-056 재고 현황(7종) · 각종 수불부 | DC-110 | 05 §5.1 · §5.2(입출고 유형 낱말 = 낡음) · 범위표 01a-26 · 01a-27 · REQ-E-056 | `ReportController` · `StockController` · `StockService` | `a45f8406` #014 | `StockWarehouseIntegrityGateTests` · `StockLedgerInsertOnlyTests` · `StockStatusGateTests` | **빔** | 🟢 | 개발중 | T-07 | 미측정 | ☐ | ☐ | DC-252 |
| FN-E-057 창고분리 (자사 / 3PL) 보기 | #1 | 05 §5.7(낡음) · 범위표 01a-32 · REQ-E-057 | `StockController` · `StockService` | `e657a1e2` | `StockStatusGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-07 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |

### 회계관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-228 수금 등록 · 삭제 · 목록 | PL-034 · PL-076 · DC-236 | 01 Stage6 · 05 §6.13 · 01b-14 · REQ-E-228 | `CollectionController` | `bf0f7c85` | `MoneyFlowJournalGateTests` · `LegacyBalanceMatchGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-04 · T-05 · T-15 | 미측정 | ☐ | ☐ | DC-240 · DC-214 |
| FN-E-229 미수금 목록 (명세서별 잔액) | DC-196 | 05 §6.13 · 01b-14 · REQ-E-229 | `CollectionController` | `bf0f7c85` | `LegacyBalanceMatchGateTests` | **빔** | 🟢 | 개발중 | T-04 · T-05 | 미측정 | ☐ | ☐ | DC-240 · DC-246 · DC-196 |
| FN-E-244 옛 주소 `/accounting` | **빔** | 05 §6.1 | — | `10909bd0` | **빔** | **빔** | ⬜ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-250 회계장부 (합계잔액시산표) | DC-214 · PL-034 · #3 | 01 Stage6 · 05 §6.1(낡음 — `/accounting` 은 빈 화면 · 대장 §3-1 #5) · 01b-12 · | `FinanceController` · `FinanceService` | `37419882` | `TrialBalanceGateTests` | 1.3.24 · 1.3.26 | 🟢 | 개발완료·미검증 | T-02 · T-04 · T-05 · T-08 · T-09 · T-10 | 미측정 | ☐ | ☐ | DC-214 |
| FN-E-251 🔴 자동 분개 (업무 사건 → 분개 16개) | DC-214 · PL-059 · PL-015 · #3 | 01 Stage6 · 01b-12 · REQ-E-251 | `AutoJournalHelper` · `MdbMigrationService` | `bf0f7c85` | `MoneyFlowJournalGateTests` · `SalesReturnJournalSourceTypeGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-02 · T-03 · T-04 · T-05 · T-08 · T-09 · T-10 | 미측정 | ☐ | ☐ | DC-214 · DC-240 |
| FN-E-252 정합성 검사 | DC-015 · PL-034 · PL-035 | 01b-13 · REQ-E-252(05 에 절 없음) | `FinanceController` · `FinanceService` · `IntegrityCheckService` | `73eeb705` | `ChainIntegrityCheckGateTests` · `StockWarehouseIntegrityGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-03 · T-07 · T-08 | 미측정 | ☐ | ☐ | DC-240 · DC-252 |
| FN-E-253 지급 등록 · 삭제 · 목록 | DC-214 · DC-110 · PL-034 · PL-076 · DC-236 | 01 Stage6 · 05 §6.14 · 01b-15 · REQ-E-253 | `CollectionController` · `AutoJournalHelper` | `bf0f7c85` | `MoneyFlowJournalGateTests` · `LegacyBalanceMatchGateTests` | 1.3.24 · 1.3.26 | 🟢 | 개발완료·미검증 | T-02 · T-15 | 미측정 | ☐ | ☐ | DC-214 · DC-240 |
| FN-E-254 미지급 목록 | DC-110 | 05 §6.14 · 01b-15 · REQ-E-254 | `CollectionController` | `bf0f7c85` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-02 | 미측정 | ☐ | ☐ | DC-240 · DC-110 |
| FN-E-255 현금출납장 등록 · 삭제 · 조회 | DC-214 | 05 §6.12 · 01b-16 · REQ-E-255 | `FinanceController` | `de17c9ab` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-08 | 미측정 | ☐ | ☐ | DC-214 |
| FN-E-256 매입매출장 | **빔** | 05 §6.6 · 01b-17 · REQ-E-256 | `FinanceController` | `4be2478a` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-05 · T-08 | 미측정 | ☐ | ☐ | DC-214 · DC-185 |
| FN-E-257 부가세 신고자료 | DC-160 · PL-004 | 05 §6.7 · 01b-18 · REQ-E-257 | `FinanceController` | `4be2478a` | **빔** | **빔** | 🟢 | 개발중 | T-08 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-258 🔴 경비 처리 (회계 쪽 — 등록 · 승인 → 분개) | DC-213 · PL-059 · DC-074 · #6 | 01 Stage6 · 05 §6.3 · 01b-20 · REQ-E-258 | `FinanceController` · `AutoJournalHelper` | `f8416b4f` | `MoneyFlowJournalGateTests` · `ExpenseLinkGuardTests` · `HrExpenseScopeGateTests` | **빔** | 🟡 | 개발중 | T-09 | 미측정 | ☐ | ☐ | DC-214 · DC-074 |
| FN-E-259 손익 현황 | **빔** | 05 §6.5 · 01b-21 · REQ-E-259 | `FinanceController` | `142d7753` | **빔** | **빔** | 🟢 | 개발중 | T-08 · T-09 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-260 어음 관리 · FN-E-261 카드 결제 · FN-E-262 은행 거래내역 | PL-015 · DC-173 · DC-174 · DC-214 | 05 §6.11 · §6.10 · §6.9(낡음 — 표 이름) · 01b-22 · 01b-23 · 01b-24 · REQ-E- | `BillsCardsBankController` · `BillsCardsBankService` | `3164817f` | **빔** | **빔** | 🟡 | 개발완료·미검증 | T-08 | 미측정 | ☐ | ☐ | DC-214 · (범위) DC-173 |
| FN-E-263 계정과목 조회 · 등록 · 수정 · 삭제 | #20 | 05 §6.2 · 01b-25 · REQ-E-263 | `FinanceController` | `37419882` | **빔** | **빔** | 🟢 | 개발중 | T-08 | 미측정 | ☐ | ☐ | DC-250 |
| FN-E-264 월마감 · 마감 풀기 · 마감 상태 | PL-060 | 01 Stage6 · 05 §6.4(낡음) · 01b-26 · REQ-E-264 | `MonthlyClosingController` · `MonthlySummaryGuard` | `026ed3c9` | `MonthlySummaryIdempotencyTests` · `MonthlySummaryGuardTests` | **빔** | 🟢 | 개발중 | T-08 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-265 🔴 마감된 달 전표 차단 | PL-060 | 05 §6.4 · REQ-E-265 | `ApprovalTriggerHelper` · `CollectionService` | `bf0f7c85` | **빔** | **빔** | 🟡 | 개발중 | T-08 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-266 세무사 자료 보내기 | DC-173 · PL-041 | 05 §6.8 · 01b-27 · REQ-E-266 | `TaxExportPage` | `395fd2be` | **빔** | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-173 |
| FN-E-267 🔴 급여 관리 (명세 작성 · 확정 · 지급 처리 · 취소) | DC-004 · DC-003 · DC-209 · DC-210 · DC-214 · DC-207 · 외 4 · #5 | 01 Stage6 · 01b-19 · REQ-E-267(05 에 급여 절 없음) · 범위표 K22(명세 보이는 시점 = 확정  | `PayrollController` · `AutoJournalHelper` | `f8416b4f` | `MoneyFlowJournalGateTests` · `PayrollGuardTests` · `PayrollScreenSeparationGateTests` | **빔** | 🟢 | 개발중 | T-10 | 미측정 | ☐ | ☐ | DC-004 · DC-210 · DC-209 · DC-207 · DC-214 · DC-075 |
| FN-E-268 퇴직금 작성 · 확정 | DC-004 | 문서 미등재 · REQ-E-268 | `PayrollController` | `44c3914c` | `PayrollGuardTests` | **빔** | 🟢 | 개발중 | T-10 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-269 급여명세서 PDF 내려받기 · 메일 발송 (미리보기 포함) | DC-003 · DC-209 · DC-214 | 문서 미등재 · REQ-E-269 | `PayrollController` · `PayslipMailService` · `PdfRenderService` | `787c4d9a` | `PayslipDownloadGateTests` · `PayslipMailGateTests` · `PayslipSendPopupGateTests` · 외 1 | 1.3.22 | 🟢 | 개발완료·미검증 | T-10 | 미측정 | ☐ | ☐ | DC-209 · DC-214 · DC-268 |
| FN-E-271 휴직 급여 반영 자료 | DC-210 | 문서 미등재 · REQ-E-271 | `AbsenceController` | `44c3914c` | `AbsenceGuardTests` | **빔** | 🟡 | 개발완료·미검증 | T-10 | 미측정 | ☐ | ☐ | DC-210 · DC-004 |

### 자료관리

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-329 자료이관 — 옛 히트판(MDB)에서 옮겨 오기 | DC-125 · DC-082 · DC-198 · DC-197 · DC-110 · PL-039 · 외 5 · #26 | 05 §1.15 · 범위표 01a-34 · 대장 REQ-E-329 | `MigrationController` · `MdbMigrationService` · `MdbReconciliationService` | `bf0f7c85` | `GateTests` | **빔** | 🟢 | 개발완료·미검증 | T-15 | 미측정 | ☐ | ☐ | DC-125 · DC-082 · DC-198 · DC-110 · DC-197 · DC-283 · DC-284 · DC-286 |
| FN-E-330 기표 안 된 옛 전표 보관함 | DC-110 | 문서 미등재 · 대장 REQ-E-330 | `LegacyUnpostedDocumentService` | `bf0f7c85` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-15 | 미측정 | ☐ | ☐ | DC-284 |
| FN-E-331 이관 전표 잠금 · 이관 잔액 맞추기 | DC-110 · DC-197 | 문서 미등재 · 대장 REQ-E-331 | — | `bf0f7c85` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-15 | 미측정 | ☐ | ☐ | DC-285 · DC-284 · DC-283 · DC-110 |
| FN-E-332 자료 백업 — 설정 · 지금 백업 · 이력 | DC-121 · DC-216 · DC-079 · PL-049 · PL-077 · #18 | 05 §1.13 · 범위표 01a-33 · 대장 REQ-E-332 | `BackupController` · `BackupService` · `DataResetService` | `189c7eb1` | `BackupCredentialGateTests` | 1.3.40 | 🟡 | 개발중 | T-15 · T-13 | 미측정 | ☐ | ☐ | DC-216 · DC-079 · (범위) DC-274 |
| FN-E-333 자료 복구 · 복구 이력 | PL-049 · DC-152 · PL-077 · DC-237 · #1 | 범위표 01a-33(12 조각 2-2 「서비스 맨 앞에서 상수로 거절」 — 이번에 줄을 다시 확인함) · 대장 REQ-E-33 | — | `223d6140` | **빔** | **빔** | 🟡 | 개발중 | T-15 | 미측정 | ☐ | ☐ | DC-152 |
| FN-E-334 모든데이터 초기화 (히트판 자료 포맷) | DC-118 · DC-184 · DC-216 · PL-002 · PL-056 · PL-058 | 범위표 01a-36 · 대장 REQ-E-334 | `DataResetController` · `DataResetService` | `44657a44` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-15 | 미측정 | ☐ | ☐ | DC-118 · DC-184 · DC-216 · PL-002 |
| FN-E-335 ERP 로그 기록 보기 | PL-028 · PL-067 | 05 §1.14 · 범위표 01a-35 · 대장 REQ-E-335 | `LogController` | `2e0e0de1` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |

### 고객지원센터

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-337 업데이트 — 대표가 메뉴에서 직접 누르는 길 | DC-007 · DC-008 · DC-216 · PL-017 | 범위표 01a-37 · 대장 REQ-E-337 | `ManualUpdateController` · `ManualUpdateService` | `c675e435` | **빔** | 1.3.50 · 1.3.51 · 1.3.69 | 🟢 | 개발완료·미검증 | T-13 | 미측정 | ☐ | ☐ | DC-216 · DC-290 · DC-316 |
| FN-E-338 이전 판으로 되돌리기 | DC-112 · PL-049 | 범위표 01a-38 · 대장 REQ-E-338 | `LocalRollbackController` · `LocalRollbackService` | `e987630c` | **빔** | 1.3.50 · 1.3.51 | 🟢 | 개발완료·미검증 | T-13 | 미측정 | ☐ | ☐ | DC-288 · DC-316 |
| FN-E-344 고객지원 요청 — 쪽지 보내기 · 내 문의 · 답변 보기 · 평가 | DC-005 · DC-050 · DC-058 · DC-126 · DC-098 · DC-233 · 외 5 · #30 · #22 · #21 | 범위표 01b-38 · 대장 REQ-E-344 · 05 에 절 없음 | `CsRequestController` · `CsOutboxSenderWorker` · `HeadquartersClient` | `4685f29d` | `CsPipelineRoundTripGateTests` | 1.3.57 | 🟢 | 개발완료·미검증 | T-12 | 미측정 | ☐ | ☐ | DC-005 · DC-058 · DC-233 |
| FN-E-345 본사공지사항 보기 | DC-150 | 범위표 01b-39 · 대장 REQ-E-345 | `CsRequestController` | `e6750a47` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-12 | 미측정 | ☐ | ☐ | DC-150 |

### 메뉴 밖

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-231 모바일 판매 조회 | PL-019 | 05 §10 · 07-6 · 07-8 ~ 07-11 · REQ-E-231 | — | `4c2ad253` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-300 |
| FN-E-240 대시보드 요약 | DC-190 · DC-196 · PL-023 · PL-034 | 05 §9.1 · 범위표 01a-1 | `FinanceController` · `FinanceService` | `e551dbfe` | `LoginStockGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-04 · T-08 | 미측정 | ☐ | ☐ | DC-190 · DC-196 · DC-278 |
| FN-E-241 통합 캘린더 | DC-174 | 05 §9.4 | `UnifiedCalendarController` | `4acbf978` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-279 |
| FN-E-305 구독 결제 (ERP 안의 결제 화면) | DC-153 · DC-147 · PL-024 · PL-025 · PL-012 · PL-026 | 05 §1.12 · 대장 REQ-E-305 | `TossWebhookService` · `RefundService` | `635ab933` | `TossWebhookDtoTests` · `RefundDtoTests` | **빔** | 🟡 | 개발중 | T-16 | 미측정 | ☐ | ☐ | (범위) DC-153 · (범위) DC-344 |
| FN-E-320 로그인(아이디 방식) · 로그아웃 · 토큰 갱신 | DC-053 · DC-134 · DC-132 · DC-054 · DC-055 · PL-020 · 외 2 · #38 · #40 · #20 | 범위표 S15 · S25 · 대장 REQ-E-320 · 05 에 로그인 절 없음 | `AuthController` · `AuthService` | `61737e76` | `MultiTenantIsolationTests` | **빔** | 🟢 | 개발완료·미검증 | T-11 · T-01 | 미측정 | ☐ | ☐ | DC-053 · DC-134 · DC-132 · DC-299 · DC-291 · DC-334 |
| FN-E-321 매 요청 세션 검사 · 요청 횟수 제한 · 중복 요청 방지 | DC-054 · PL-020 · #20 | 01 §4.2 · 대장 REQ-E-321 | — | `761e1ffe` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-11 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-322 중요 작업 전 비밀번호 다시 확인 | PL-056 | 문서 미등재 · 대장 REQ-E-322 | `AuthController` | **빔** | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-247 |
| FN-E-323 첫 로그인 약관 동의 | DC-141 · DC-123 · DC-092 · PL-080 · DC-237 · #24 | 05 §1.16 · 범위표 S16 · 대장 REQ-E-323 | `TermsConsentController` · `TermsConsentService` | `629a99d3` | `TermsConsentDtoTests` | **빔** | 🟢 | 개발완료·미검증 | T-01 | 미측정 | ☐ | ☐ | DC-141 · DC-123 |
| FN-E-324 약관 미동의 사용자 서버 차단 | DC-132 · PL-080 · DC-237 · #20 | 범위표 S17 · 대장 REQ-E-324 | — | `ed46b1fd` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-01 | 미측정 | ☐ | ☐ | DC-141 · DC-132 |
| FN-E-327 자료 보관 컴퓨터(메인 PC) 지정 · 증명 · 확인 | DC-216 · DC-007 · PL-065 · PL-045 | 범위표 S21 · 대장 REQ-E-327 | `DeviceController` · `MainPcProofService` | `8ada1552` | **빔** | **빔** | 🟢 | 개발중 | T-15 | 미측정 | ☐ | ☐ | DC-216 · DC-188 · DC-296 · DC-297 · DC-298 |
| FN-E-328 휴대폰 기기 등록 (QR) | DC-189 · DC-054 · PL-013 | 범위표 07-1 · 대장 REQ-E-328 | — | `3189c485` | **빔** | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-189 |
| FN-E-336 🔴 업데이트 예/아니오 팝업 (헌법 #43 — 이 흐름은 바뀌지 않는다) | DC-136 · DC-216 · DC-007 · DC-009 · PL-017 · PL-049 · 외 1 · #43 | 문서 미등재(헌법 #43) · 대장 REQ-E-336 | `AuthController` | `83fcd2fa` | **빔** | 1.3.51 · 1.3.69 | 🟢 | 개발완료·미검증 | T-13 | 미측정 | ☐ | ☐ | DC-136 · DC-216 · DC-291 · DC-290 |
| FN-E-339 현재 판 번호 보기 | **빔** | 대장 REQ-E-339 | — | `f18f7190` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-13 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-340 워치독 — 상주 감시 · 되살리기 · 터널 자가 복구 | DC-126 · DC-031 · PL-049 · PL-053 · #30 · #27 · #28 · #29 | 01 §4.3 · 범위표 S10 · 대장 REQ-E-340 | — | `ef3067e5` | **빔** | **빔** | 🟢 | 개발완료·검증중 | T-14 | 미측정 | ☐ | ☐ | DC-126 · DC-292 |
| FN-E-341 워치독 자동 업데이트 — 새 판 확인 · 서명 · 백업 · 교체 · 검증 · 되돌림 | DC-136 · DC-079 · DC-007 · DC-008 · DC-011 · DC-080 · 외 2 · #43 | 문서 미등재(헌법 #43) · 대장 REQ-E-341 | `UpdateClient` · `UpdateDiskSpaceGuard` | `05c84d66` | **빔** | 1.3.50 · 1.3.51 | 🟢 | 개발완료·검증중 | T-13 | 미측정 | ☐ | ☐ | DC-136 · DC-079 |
| FN-E-342 텔레메트리 — 워치독이 본사로 보내는 상태 신호 · 업데이트 결과 | DC-168 · DC-091 · PL-029 · PL-030 · PL-028 | 대장 REQ-E-342 | — | `2fcada9f` | `MetaPingClientTests` · `IntegrationLoopTests` | **빔** | 🟡 | 개발중 | T-13 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-343 상태 점검 문(`/health`) · 접근 제한 · 워치독 전용 문 | **빔** | 범위표 S12 · 대장 REQ-E-343 | — | `3f5075cf` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-14 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-346 CS 챗봇 「히트판에게 물어보세요」 | DC-077 · DC-078 · DC-003 · DC-058 · PL-010 · PL-023 | 05 §11 · 범위표 01a-10 · 대장 REQ-E-346 | — | **빔** | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | DC-077 · DC-078 · DC-321 · DC-326 |
| FN-E-348 나중에 라이선스 넣기 · 대표 계정 만들기 (설치 뒤 구제 화면) | PL-001 · PL-049 · #1 | 범위표 S19 · S8 · 대장 REQ-E-348 | `CompanyBootstrapController` | `fa0d8f63` | **빔** | **빔** | 🟡 | 개발중 | T-01 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-349 설치기 → 터널 설정 받기 | DC-105 · DC-141 | 범위표 S9 · 대장 REQ-E-349 | — | `125a66c1` | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-350 본사가 직원 수 · 기기 목록 가져가기 | DC-001 · DC-005 · DC-121 · PL-032 | 3시스템 PRD · 대장 REQ-E-350 | `SyncController` · `SyncService` · `SyncTokenService` · 외 1 | `13e92bf9` | `SyncTokenDtoTests` | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-351 본사 통지 받기 — 구독 상태 · 계정 수 · 기기 칸 | DC-131 · PL-033 · PL-026 · #35 · #37 · #29 · #18 | 대장 REQ-E-351 | — | `2d5a3a4b` | `WebhookAccountVocabGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-16 | 미측정 | ☐ | ☐ | DC-131 |
| FN-E-352 계정 수 한도(좌석) 지키기 | DC-001 · DC-055 · DC-002 · DC-054 · PL-026 | A1 REQ-E-003 주변 · 대장 REQ-E-352 | `AccountSeatGuard` · `UserController` | `2d5a3a4b` #453 | `AccountSeatGateTests` · `AccountSeatGateSeal1Tests` | **빔** | 🟢 | 개발완료·미검증 | T-11 · T-16 | 미측정 | ☐ | ☐ | DC-001 · DC-055 · DC-002 · DC-054 |
| FN-E-353 내 회사 정보 한 줄 (화면 머리용) | **빔** | 대장 REQ-E-353 | — | **빔** | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-355 첫 방문 환영 화면 | DC-173 · PL-013 | 05 §9.2 · 범위표 S18 · 대장 REQ-E-355 | — | `3189c485` | **빔** | **빔** | ⚫ | 행 없음 | **빔** | 미측정 | ☐ | ☐ | (범위) DC-173 |
| FN-E-356 문자 · 메일 알림 보내기 (서버 공통) | **빔** | 대장 REQ-E-356(❔ → 🎭 로 고쳐 적음) | — | **빔** | **빔** | **빔** | 🎭 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-357 옛 첫 화면 · 없는 주소 안내 | **빔** | 대장 REQ-E-357 | — | `ef9c1a50` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-360 · 361 🆕 모바일 상품 조회 · 모바일 업체 조회 | DC-054 · PL-023 · DC-100 | 05 §10 · 범위표 1A(모바일 조각) · 대장에 줄 없음(A2 §5 화면 폴더 대조표가 「A1: 품목·업체·발주·매입·반 | `ItemController` · `PartnerController` | `dc61e672` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-300 |
| FN-E-362 · 363 · 364 🆕 모바일 발주 · 매입 · 반품 조회 | PL-055 · PL-023 | 05 §10 · 범위표 1A · 대장에 줄 없음 | `DeliveryService` | `4c2ad253` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-300 |
| FN-E-365 🆕 본사 발신함 직결 폴러 | #1 · #37 | 대장 REQ-E-344 가 `Messaging/OutboxPublisherService.cs` 로만 스침 | — | **빔** | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-366 🆕 워치독 긴급 → CS 자동 문자 발신 | PL-010 · PL-063 · PL-029 | 대장 REQ-E-344 가 「보내기 `CsAutoDispatchService`」로 적음 — 🔴 **이름만 CS 이고 고객지원  | — | `eadd3143` | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-367 🆕 정합성 자동 점검 (재고 음수 · 월 집계 불일치) | DC-015 · PL-034 | 대장 REQ-E-343 이 「상주 `IntegrityCheckService`」로 이름만 적음 | — | **빔** | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-08 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-368 🆕 판 이력 기록 · 서명 안내 파일 보관 (되돌리기 재료 준비) | **빔** | 대장 REQ-E-337 이 「장부 `InstalledVersionLedger`」로 이름만 적음 | — | `19d6e424` | **빔** | 1.3.51 | 🟢 | 개발완료·미검증 | T-13 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-369 🆕 켜질 때 DB 변경분 자동 적용 + 기동 뒤 배경 옮기기 | DC-125 · DC-007 · PL-048 · #36 · #39 · #30 | 대장에 줄 없음 | — | `709f9585` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-13 | 미측정 | ☐ | ☐ | DC-359 |
| FN-E-370 🆕 설치기 — 고객 PC 에 히트판을 까는 걸음 전체 | DC-047 · DC-048 · DC-006 · DC-081 · DC-010 · DC-053 · 외 12 · #36 · #22 · #40 · #20 | 범위표 S8 · S9 · 대장 G 축 3 ~ 5 의 ERP 칸 · 대장에는 줄 없음 | — | `e2a289ab` | `InstallerBootstrapPreverifyGateTests` | **빔** | 🟢 | 개발완료·검증중 | T-01 | 미측정 | ☐ | ☐ | DC-006 · DC-010 · DC-053 · DC-134 · DC-151 · DC-111 |
| FN-E-371 🆕 대표 계정 심기 — 설치기가 부르는 오프라인 명령 | DC-053 · DC-134 · DC-131 · PL-001 · PL-058 · #40 · #37 | 범위표 S8 · S19 · 대장 REQ-E-348 의 서버 쪽 일부 | — | `761e1ffe` | `AccountSeatGateTests` | **빔** | 🟢 | 개발완료·미검증 | T-01 | 미측정 | ☐ | ☐ | DC-053 · DC-134 · DC-131 |
| FN-E-373 🆕 강제 업데이트 도구 (`force-update.ps1` — 팝업이 못 뜰 때 동의 한 줄을 대신 넣는 예비 길) | DC-216 · #43 · #24 | 대장에 없던 기능(문서 전체 0건이었다) | — | `650ea85f` | `CsToolShippingGuardTests` | **빔** | 🟢 | 개발완료·미검증 | T-13 | 미측정 | ☐ | ☐ | DC-216 · DC-136 · DC-290 |
| FN-E-374 🆕 워치독 지킴이 (`HitPanWatchdogGuardian` — 5분마다 워치독을 살린다) | #28 | 대장에 없던 기능 | — | `ae18dc0c` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-14 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-375 🆕 워치독 인계 교체 (새 판 서버가 옛 워치독을 바꿔 준다) | #20 | 대장에 없던 기능 | — | `62e79118` | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-13 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-376 🆕 예약 작업 되살리기 (ERP 서버 · 화면 서버 — 켜질 때 + 1분마다) | DC-056 · #28 · #29 | 대장에 없던 기능 — FN-E-340 은 워치독의 되살리기다 | — | **빔** | **빔** | **빔** | 🟢 | 개발완료·미검증 | T-14 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-377 🆕 설치 때 백신 예외 · 방화벽 · 그만둔 설치 치우기 | #31 · #20 | 대장에 없던 기능 — FN-E-370 에서 빠져 있었다 | — | **빔** | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-126 |
| FN-E-378 🆕 하루 브리핑 창 (로그인한 날 첫 대시보드) | #22 | 대장에 없던 기능 | `UnifiedCalendarService` | `6129ec00` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-279 |
| FN-E-379 🆕 통신 끊김 배너 (1분마다 상태 확인 · 위쪽 띠) | #27 | 대장에 없던 기능 | — | `83b74e86` | **빔** | **빔** | 🟡 | 개발중 | T-14 | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-380 🆕 작업 탭 (전표를 탭 다섯까지 열어 둔다) | **빔** | 대장에 없던 기능 | `WorkTabService` | `ec55a4bb` | **빔** | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-381 🆕 화면 오류 띠(흰 띠)와 처리한 오류의 기록 | #15 · #43 | 대장에 없던 기능 — 공정표 대응(2026-12-01)에서 「닿는 기능을 못 정함」으로 드러나 세움 | — | `a0c15541` #1032 | **빔** | **빔** | 🟡 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |

### 자리 미정

| 기능 | 요구 근거(결정 · 계획 · 헌법) | 옛 설계 문서 | 구현 자리 | 마지막 구현 커밋 | 단위시험(이름까지) | 판정이 걸린 판 | 구현 | WBS(옛 값) | 통합시험 거래 | 관찰 | 인수(판 · 범위) | 배포 판 | 요구 출처(정의서) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| FN-E-242 재고 부족 알림 기록 | DC-073 | 문서 미등재 | `BomService` | `4bff3e4c` | `StockAlertIdempotencyGateTests` | 1.3.30 | 🟢 | 개발중 | **빔** | 미측정 | ☐ | ☐ | ☐(요구 미확인) |
| FN-E-243 목록 화면 엑셀 내보내기(공통) | **빔** | 문서 미등재 | `GridExportController` | `95583e30` | `GridExcelFormatGuardTests` · `GridBorderRenderGateTests` | **빔** | 🟢 | 개발완료·미검증 | **빔** | 미측정 | ☐ | ☐ | DC-276 |
