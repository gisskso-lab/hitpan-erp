# 단위시험 결과서 — ERP

> ⚙️ **생성 문서 — 손으로 고치지 않는다.** 원천을 고치고 다시 뽑는다.
> 원천 = `단위시험결과서.md` 한 장(`d2ecde45` · 묶음 293 · main `eb05fe48` · 런 Build & Test `46579047383`)의 줄을 벌로 가름 + 기능정의서의 「처리」 · 「검증 상태」 · 「◆ 확인 범위」 칸 · 나무 `d2ecde45`
> 🔴 「통과」는 그 시험이 본 만큼만 참이다(꼴 = 글자 / 모의 / 진짜 DB / 계산 / 파일). **보는 걸음이 글에 없으면 「걸음 미확인」이고 그 기능의 증거로 세지 않는다.** 줄 하나 = 시험 묶음(클래스) — **시험 이름 단위는 아직 없다**(CI 산출물을 다시 받아 뽑아야 한다 · 남은 일).
> 벌을 가른 법 = 닿는 기능의 머리가 하나면 그 벌 · 둘 이상이고 통합 번호가 있거나 ERP 와 백오피스에 걸치면 통합 · 나머지는 시험 소스가 더 많이 가리키는 제품. 다른 벌의 장은 §3 에서 가리키기만 한다.

## §1 [합]

| 벌 | 시험 묶음(줄) | 빌드 갈래 통과(시험 수) | DB 갈래 통과(시험 수) | 가리키는 줄 |
|---|---:|---:|---:|---:|
| ERP | 241 | 3360 | 777 | 7 |

## §2 [줄] 시험 묶음

| 시험 묶음 | 본 것의 꼴 | 보는 FN · 걸음(처리 ①②…) | 못 보는 걸음 | 빌드 갈래 통과 | DB 갈래 통과 | 이 장에 둔 까닭 | 런 | 대상 SHA |
|---|---|---|---|---|---|---|---|---|
| `AbsenceGuardTests` | 소스 글자를 읽음 | FN-E-293 걸음 미확인 · FN-E-271 걸음 미확인 | 걸음 미확인 | 23 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `AccountEmployeeLinkGuardTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `AccountSeatGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-003 걸음 미확인 · FN-E-004 걸음 미확인 · FN-E-006 걸음 미확인 · FN-E-008 걸음 미확인 · FN-E-352 걸음 미확인 · FN-E-371 걸음 미확인 · 외 3(옛 한 장이 줄인 수 — 이름은 기능정의서 「검증 상태」) | 걸음 미확인 | 18 | 18 | 기능 머리 | `46579047383` | `eb05fe48` |
| `AiProvider3WayGuardTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 24 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `AiProviderRoutingTests` | 모의 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 19 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `AnnualLeaveEngineGuardTests` | 소스 글자를 읽음 | FN-E-292 걸음 미확인 | 걸음 미확인 | 11 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ApprovalDocTypeWiringGuardTests` | 소스 글자를 읽음 | FN-E-282 걸음 미확인 · FN-E-284 걸음 미확인 | 걸음 미확인 | 7 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ApprovalNotifyGuardTests` | 소스 글자를 읽음 | FN-E-285 걸음 미확인 | 걸음 미확인 | 12 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ApprovalRetiredAccessGateDbTests` | 진짜 DB 글자 있음 · 서버를 띄움 | FN-E-283 걸음 미확인 | 걸음 미확인 | 9 | 9 | 기능 머리 | `46579047383` | `eb05fe48` |
| `ApprovalRetiredAccessGateTests` | 서버를 띄움 · 모의 · 소스 글자를 읽음 | FN-E-283 걸음 미확인 | 걸음 미확인 | 15 | 15 | 기능 머리 | `46579047383` | `eb05fe48` |
| `ApproverCandidateGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-280 걸음 미확인 | 걸음 미확인 | 6 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `AttendanceProxyGuardTests` | 소스 글자를 읽음 | FN-E-289 걸음 미확인 | 걸음 미확인 | 7 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `AutoChainPolicyGateTests` | 진짜 DB 글자 있음 · 모의 · 소스 글자를 읽음 | FN-E-052 걸음 미확인 · FN-E-210 걸음 미확인 | 걸음 미확인 | 21 | 21 | 기능 머리 | `46579047383` | `eb05fe48` |
| `B2EndToEndReportVerdictGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | 4 | 이름 꼴(소스에서 못 찾음) | `46579047383` | `eb05fe48` |
| `BackupCredentialGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-332 걸음 미확인 | 걸음 미확인 | 8 | 8 | 기능 머리 | `46579047383` | `eb05fe48` |
| `BetaClosedChatGateTests` | 모의 · 소스 글자를 읽음 | FN-E-296 걸음 미확인 | 걸음 미확인 | 8 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `BetaClosedChatHttpGateTests` | 서버를 띄움 · 모의 | FN-E-296 걸음 미확인 | 걸음 미확인 | 3 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `BetaClosedDeviceCallerGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `BetaClosedDeviceHttpGateTests` | 모의 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `BetaClosedRoutesGateTests` | 소스 글자를 읽음 | FN-E-017 걸음 미확인 · FN-E-215 걸음 미확인 · FN-E-224 걸음 미확인 | 걸음 미확인 | 44 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `BetaClosedServerGateTests` | 모의 · 소스 글자를 읽음 | FN-E-215 걸음 미확인 | 걸음 미확인 | 58 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `BomLevelProducibleGateTests` | 진짜 DB 글자 있음 · 모의 | FN-E-047 걸음 미확인 · FN-E-208 걸음 미확인 | 걸음 미확인 | 5 | 5 | 기능 머리 | `46579047383` | `eb05fe48` |
| `BomWarehouseResolutionGateTests` | 진짜 DB 글자 있음 · 모의 | FN-E-050 걸음 미확인 · FN-E-051 걸음 미확인 · FN-E-208 걸음 미확인 | 걸음 미확인 | 5 | 5 | 기능 머리 | `46579047383` | `eb05fe48` |
| `BuildManifestGuardGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ChainIntegrityCheckGateTests` | 진짜 DB 글자 있음 | FN-E-252 걸음 미확인 | 걸음 미확인 | 6 | 6 | 기능 머리 | `46579047383` | `eb05fe48` |
| `ChatDocumentColumnGuardTests` | 소스 글자를 읽음 | FN-E-296 걸음 미확인 | 걸음 미확인 | 9 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ChatGuardTests` | 소스 글자를 읽음 | FN-E-296 걸음 미확인 | 걸음 미확인 | 27 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ChatNotificationRouteTests` | 계산만 | FN-E-285 걸음 미확인 · FN-E-296 걸음 미확인 | 걸음 미확인 | 28 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ChatWindowGuardTests` | 소스 글자를 읽음 | FN-E-296 걸음 미확인 | 걸음 미확인 | 5 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `CompanyImageStoreGateTests` | 파일 · 프로세스를 다룸 | FN-E-002 걸음 미확인 | 걸음 미확인 | 31 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ConnectionStringGuidGuardTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 이름 꼴(소스에서 못 찾음) | `46579047383` | `eb05fe48` |
| `CooltimeDbGateTests` | 진짜 DB 글자 있음 · 서버를 띄움 | FN-E-016 걸음 미확인 | 걸음 미확인 | 39 | 39 | 기능 머리 | `46579047383` | `eb05fe48` |
| `CooltimeRuleGateTests` | 서버를 띄움 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 63 | 63 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `CooltimeSettingsPlaceGateTests` | 소스 글자를 읽음 | FN-E-016 걸음 미확인 | 걸음 미확인 | 10 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `CreditNoteChainGateTests` | 소스 글자를 읽음 | FN-E-223 걸음 미확인 | 걸음 미확인 | 7 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `CsToolShippingGuardTests` | 소스 글자를 읽음 | FN-E-373 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `CspFrameSrcGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `DataResetParentOnlyGateDbTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | 14 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `DataResetParentOnlyGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 22 | 22 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `DeliveryUpdateRowCountGateTests` | 소스 글자를 읽음 | FN-E-206 걸음 미확인 | 걸음 미확인 | 2 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `DeptPositionAutoCreateGuardTests` | 소스 글자를 읽음 | FN-E-011 걸음 미확인 · FN-E-014 걸음 미확인 · FN-E-024 걸음 미확인 · FN-E-286 걸음 미확인 | 걸음 미확인 | 9 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `DeviceApprovalGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 25 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `DeviceApprovalNotifyGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-285 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `DeviceSlotSeedGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `DeviceTypeQrGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 15 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `DialogAuthorizeViewGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `DocumentPrintPreviewGateTests` | 소스 글자를 읽음 | FN-E-019 걸음 미확인 · FN-E-218 걸음 미확인 | 걸음 미확인 | 28 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `DynamicCastSafetyGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `EmployeeAccountLinkGateDbTests` | 진짜 DB 글자 있음 | FN-E-003 걸음 미확인 · FN-E-004 걸음 미확인 · FN-E-007 걸음 미확인 · FN-E-012 걸음 미확인 | 걸음 미확인 | 23 | 23 | 기능 머리 | `46579047383` | `eb05fe48` |
| `EmployeeAccountLinkGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | 3 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `EmployeeAccountLinkSeal2GateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ErpApprovalSeparationGateTests` | 계산만 | FN-E-282 걸음 미확인 | 걸음 미확인 | 23 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ErpCsNoticeScreenGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | 6 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ErpCsOriginQueryGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | 7 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ErpCsPurposeFilterGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 11 | 11 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ErpMigrationApplyGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | 7 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ErpSupportCenterMenuGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | 6 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ErpSupportDesignTokenGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | 3 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ErrorMessageDeliveryGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 10 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `EscapeRouteGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ExpenseLinkGuardTests` | 소스 글자를 읽음 | FN-E-295 걸음 미확인 · FN-E-258 걸음 미확인 | 걸음 미확인 | 12 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ExternalAiExportGateDbTests` | 진짜 DB 글자 있음 · 모의 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 10 | 10 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ExternalAiExportGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | 5 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ForbidSchemeMisuseGuardTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormNoCoordsImageOnlyGateTests` | 모의 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 27 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormNoCoordsStoredGateTests` | 모의 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 40 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormPaperSizeAndBackgroundUploadGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 90 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormPreviewOverrideGuardTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 21 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormStylePickerGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormStyleRenderGateTests` | 모의 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 34 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormTemplateExportGuardTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 21 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormYMigrationNoCoordsGateDbTests` | 진짜 DB 글자 있음 · 모의 | FN-E-020 걸음 미확인 | 걸음 미확인 | 15 | 15 | 기능 머리 | `46579047383` | `eb05fe48` |
| `FormYTemplateCoordsKeepGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormalTitleFontEmbedGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `GridBorderRenderGateTests` | 계산만 | FN-E-243 걸음 미확인 | 걸음 미확인 | 6 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `GridExcelFormatGuardTests` | 계산만 | FN-E-033 걸음 미확인 · FN-E-243 걸음 미확인 | 걸음 미확인 | 16 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `GroupwareStage0GuardTests` | 소스 글자를 읽음 | FN-E-288 걸음 미확인 | 걸음 미확인 | 23 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `GroupwareStage4GuardTests` | 소스 글자를 읽음 | FN-E-024 걸음 미확인 · FN-E-282 걸음 미확인 · FN-E-284 걸음 미확인 · FN-E-291 걸음 미확인 | 걸음 미확인 | 16 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `HrExpenseScopeGateTests` | 소스 글자를 읽음 | FN-E-295 걸음 미확인 · FN-E-258 걸음 미확인 | 걸음 미확인 | 3 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `InstallerSqlCommentGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ItemTenantGuardGateDbTests` | 진짜 DB 글자 있음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | 7 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `JsCacheTagGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LedgerDuplicateGateTests` | 소스 글자를 읽음 | FN-E-046 걸음 미확인 | 걸음 미확인 | 3 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `LegacyBalanceFormulaGateTests` | 진짜 DB 글자 있음 · 모의 · 소스 글자를 읽음 | FN-E-209 걸음 미확인 | 걸음 미확인 | 6 | 6 | 기능 머리 | `46579047383` | `eb05fe48` |
| `LegacyBalanceLabelParityGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | 2 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LegacyBalanceMatchGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-228 걸음 미확인 · FN-E-229 걸음 미확인 · FN-E-253 걸음 미확인 | 걸음 미확인 | 24 | 24 | 기능 머리 | `46579047383` | `eb05fe48` |
| `LegacyPdfButtonRenderRouteGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 72 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LegacyUnpostedDdlGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | 4 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LegacyUnpostedViewTenantGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | 3 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LoginInFlightSafetyNetGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LoginStockGateTests` | 소스 글자를 읽음 | FN-E-240 걸음 미확인 | 걸음 미확인 | 11 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `LoginUpdatePromptOrderGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MainPcLocalConsoleGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MainPcLocalPermissionGateTests` | 소스 글자를 읽음 | FN-E-009 걸음 미확인 | 걸음 미확인 | 5 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `MainPcProofRoundTripGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MainPcRestartMarkGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 31 | 31 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MainPcSealProviderGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 21 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MainPcSealRegistryGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | 5 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbLegacyBalanceGateTests` | 진짜 DB 글자 있음 · 모의 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | 2 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbLegacyFinalStockGateDbTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | 3 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbLegacyFinalStockGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 8 | 8 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbLegacyStockRollForwardGateDbTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | 2 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbLegacyStockRollForwardGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 9 | 9 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbLegacyWiringGateDbTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | 5 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbLegacyWiringGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | 2 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbMigrationV2DocmeGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 36 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbMigrationV2MappingGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 66 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbMigrationV2ModeGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 53 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbMigrationV2ReconGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 41 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbOverwriteReseedGateTests` | 진짜 DB 글자 있음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 12 | 12 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbPostingAllPathsGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | 7 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbPostingClassifyGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | 14 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MdbReconPostingGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | 5 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MigrationLocationGuardTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MoneyFlowJournalGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-207 걸음 미확인 · FN-E-228 걸음 미확인 · FN-E-251 걸음 미확인 · FN-E-253 걸음 미확인 · FN-E-258 걸음 미확인 · FN-E-267 걸음 미확인 | 걸음 미확인 | 9 | 9 | 기능 머리 | `46579047383` | `eb05fe48` |
| `MonthlySummaryGuardTests` | 계산만 | FN-E-264 걸음 미확인 | 걸음 미확인 | 8 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `MyLevelApprovalViewGateTests` | 계산만 | FN-E-283 걸음 미확인 | 걸음 미확인 | 5 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `OrderAutoCreateAndCreatedByGateTests` | 소스 글자를 읽음 | FN-E-210 걸음 미확인 | 걸음 미확인 | 10 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `OvertimeApproverGateGuardTests` | 소스 글자를 읽음 | FN-E-290 걸음 미확인 | 걸음 미확인 | 2 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `OwnerPositionGuardTests` | 소스 글자를 읽음 | FN-E-014 걸음 미확인 | 걸음 미확인 | 3 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `P0DeliveryPathGateTests` | 소스 글자를 읽음 | FN-E-206 걸음 미확인 | 걸음 미확인 | 13 | 13 | 기능 머리 | `46579047383` | `eb05fe48` |
| `P0EnvCollectionGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 1 | 1 | 이름 꼴(소스에서 못 찾음) | `46579047383` | `eb05fe48` |
| `PayrollGuardTests` | 소스 글자를 읽음 | FN-E-267 걸음 미확인 · FN-E-268 걸음 미확인 | 걸음 미확인 | 18 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PayrollScreenSeparationGateTests` | 소스 글자를 읽음 | FN-E-270 걸음 미확인 · FN-E-267 걸음 미확인 | 걸음 미확인 | 7 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PayslipDownloadGateTests` | 소스 글자를 읽음 | FN-E-270 걸음 미확인 · FN-E-269 걸음 미확인 | 걸음 미확인 | 11 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PayslipMailGateTests` | 소스 글자를 읽음 | FN-E-269 걸음 미확인 | 걸음 미확인 | 11 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PayslipSendPopupGateTests` | 소스 글자를 읽음 | FN-E-269 걸음 미확인 | 걸음 미확인 | 18 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PayslipSendScreenGateTests` | 소스 글자를 읽음 | FN-E-269 걸음 미확인 | 걸음 미확인 | 11 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PdfConcurrentGenerationGateTests` | 모의 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `PermissionEnforcementGuardTests` | 소스 글자를 읽음 | FN-E-009 걸음 미확인 | 걸음 미확인 | 14 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PreLoginUpdateGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `PreprintCoordGuardTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 21 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `PriceHintWiringGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `PrintWork3RecurrenceGateTests` | 모의 | FN-E-019 걸음 미확인 | 걸음 미확인 | 32 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseChainGuardGateTests` | 소스 글자를 읽음 | FN-E-073 걸음 미확인 · FN-E-074 걸음 미확인 · FN-E-079 걸음 미확인 · FN-E-081 걸음 미확인 | 걸음 미확인 | 10 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseParityGateTests` | 소스 글자를 읽음 | FN-E-079 걸음 미확인 | 걸음 미확인 | 12 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReceiptReturnStatusGateTests` | 소스 글자를 읽음 | FN-E-077 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReturnConvertGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-082 걸음 미확인 | 걸음 미확인 | 18 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReturnInReportsGateTests` | 소스 글자를 읽음 | FN-E-088 걸음 미확인 | 걸음 미확인 | 99 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReturnLinkDisplayGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-077 걸음 미확인 | 걸음 미확인 | 6 | 6 | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReturnListParityGateTests` | 진짜 DB 글자 있음 | FN-E-083 걸음 미확인 · FN-E-089 걸음 미확인 | 걸음 미확인 | 6 | 6 | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReturnListSqlGateTests` | 소스 글자를 읽음 | FN-E-089 걸음 미확인 | 걸음 미확인 | 2 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ResignApprovalLineGuardTests` | 소스 글자를 읽음 | FN-E-284 걸음 미확인 · FN-E-302 걸음 미확인 | 걸음 미확인 | 3 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ResignedLoginGateGuardTests` | 소스 글자를 읽음 | FN-E-302 걸음 미확인 | 걸음 미확인 | 3 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ReturnDeliveryLinkGateTests` | 소스 글자를 읽음 | FN-E-209 걸음 미확인 | 걸음 미확인 | 18 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ReturnDoubleClickGuardTests` | 소스 글자를 읽음 | FN-E-084 걸음 미확인 | 걸음 미확인 | 9 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ReturnEmailKeyGateTests` | 모의 | FN-E-021 걸음 미확인 · FN-E-219 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ReturnMeasuredRejectGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ReturnPrintItemTenantGateDbTests` | 진짜 DB 글자 있음 · 모의 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | 6 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ReturnReportConfirmedOnlyGateTests` | 소스 글자를 읽음 | FN-E-084 걸음 미확인 · FN-E-089 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ReturnTitleKoLabelGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SalesChainDupGuardGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-201 걸음 미확인 | 걸음 미확인 | 8 | 8 | 기능 머리 | `46579047383` | `eb05fe48` |
| `SalesChainLinkGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-200 걸음 미확인 | 걸음 미확인 | 8 | 8 | 기능 머리 | `46579047383` | `eb05fe48` |
| `SalesChainNoDuplicateGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-200 걸음 미확인 | 걸음 미확인 | 5 | 5 | 기능 머리 | `46579047383` | `eb05fe48` |
| `SalesRemainingQtyGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-204 걸음 미확인 | 걸음 미확인 | 7 | 7 | 기능 머리 | `46579047383` | `eb05fe48` |
| `SalesReturnDetailItemTenantGateDbTests` | 진짜 DB 글자 있음 · 모의 | FN-E-211 걸음 미확인 | 걸음 미확인 | 3 | 3 | 기능 머리 | `46579047383` | `eb05fe48` |
| `SalesReturnJournalSourceTypeGateTests` | 소스 글자를 읽음 | FN-E-251 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `SalesReturnMigrationFallbackGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SalesReturnSaveRoutingGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SalesReturnSeparationGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 8 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SalesReturnVisibleInListGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SalesStatusVocabularyGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 12 | 12 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SalesViewTypeReloadGateTests` | 소스 글자를 읽음 | FN-E-206 걸음 미확인 | 걸음 미확인 | 33 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `SeedMigrationLocalTenantGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SessionRecordConcurrentPcGateTests` | 진짜 DB 글자 있음 · 서버를 띄움 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 102 | 102 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SessionValidityLegacyTokenGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `SourceTextStripGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | 7 | 이름 꼴(소스에서 못 찾음) | `46579047383` | `eb05fe48` |
| `SpecialPriceEntryGateTests` | 소스 글자를 읽음 | FN-E-035 걸음 미확인 · FN-E-037 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `SqlStringGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | — | 이름 꼴(소스에서 못 찾음) | `46579047383` | `eb05fe48` |
| `StockAlertIdempotencyGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-052 걸음 미확인 · FN-E-242 걸음 미확인 | 걸음 미확인 | 5 | 5 | 기능 머리 | `46579047383` | `eb05fe48` |
| `StockWarehouseIntegrityGateTests` | 진짜 DB 글자 있음 | FN-E-207 걸음 미확인 · FN-E-056 걸음 미확인 · FN-E-252 걸음 미확인 | 걸음 미확인 | 5 | 5 | 기능 머리 | `46579047383` | `eb05fe48` |
| `StyleRuleWidthLwGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `TaxInvoiceMigratedLockGateTests` | 진짜 DB 글자 있음 · 모의 | FN-E-211 걸음 미확인 · FN-E-221 걸음 미확인 · FN-E-222 걸음 미확인 · FN-E-223 걸음 미확인 | 걸음 미확인 | 19 | 19 | 기능 머리 | `46579047383` | `eb05fe48` |
| `TaxInvoicePdfRenderGuardTests` | 계산만 | FN-E-218 걸음 미확인 | 걸음 미확인 | 111 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `TrialBalanceGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-250 걸음 미확인 | 걸음 미확인 | 7 | 7 | 기능 머리 | `46579047383` | `eb05fe48` |
| `UpdateConsentMainPcGateTests` | 서버를 띄움 · 모의 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 10 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdateIssueJudgeGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 12 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdatePromptGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 15 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdateStatusDdlGateTests` | 진짜 DB 글자 있음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | 4 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `VoucherPrintItemTenantGateDbTests` | 진짜 DB 글자 있음 · 모의 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 18 | 18 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `AutoOrderItemTenantGuardOrderGateTests` | 진짜 DB 글자 있음 · 모의 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 1 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `VoucherSaveItemTenantGateDbTests` | 진짜 DB 글자 있음 · 모의 · 소스 글자를 읽음 | FN-E-201 걸음 미확인 · FN-E-203 걸음 미확인 · FN-E-206 걸음 미확인 · FN-E-211 걸음 미확인 · FN-E-070 걸음 미확인 · FN-E-074 걸음 미확인 · 외 2(옛 한 장이 줄인 수 — 이름은 기능정의서 「검증 상태」) | 걸음 미확인 | 34 | 34 | 기능 머리 | `46579047383` | `eb05fe48` |
| `WarehousePickingGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | FN-E-053 걸음 미확인 | 걸음 미확인 | 10 | 10 | 기능 머리 | `46579047383` | `eb05fe48` |
| `WatchdogApplyStatusDdlGateTests` | 진짜 DB 글자 있음 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | 6 | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WatermarkRenderGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 37 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WorkReportGuardTests` | 소스 글자를 읽음 | FN-E-282 걸음 미확인 · FN-E-294 걸음 미확인 | 걸음 미확인 | 16 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `LocalSwapChatFilesGateTests` | 소스 글자를 읽음 | FN-E-296 걸음 미확인 | 걸음 미확인 | 25 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `LocalSwapDonePopupGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapEventIdGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 1 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapLeftoverGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 78 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapLeftoverLauncherGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapManifestKeepGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 35 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapOnStartGateTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 10 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapOneAtATimeGateTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 9 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapPipelineGateTests` | 모의 · 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 25 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapPrevFetchGateTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 47 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapPrevFetchWorkerGateTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 9 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapRevertGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapSealGateTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 12 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapWiringGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 13 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapWorkerSealGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 21 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `RollbackWatchGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 30 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `LocalSwapUiGateTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 16 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `ManualUpdateSelfCheckTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 12 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `BinaryCryptoServiceAdapterTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `EncryptedBinaryValueConverterTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MultiTenantIsolationTests` | 서버를 띄움 · 모의 | FN-E-320 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `SensitiveFieldMaskingTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 18 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `TermsConsentDtoTests` | 계산만 | FN-E-323 걸음 미확인 | 걸음 미확인 | 10 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `BomWorkflowTests` | 모의 | FN-E-047 걸음 미확인 · FN-E-048 걸음 미확인 | 걸음 미확인 | 6 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `FormTemplateDtoTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 17 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `FormTemplateServiceTests` | 모의 | FN-E-020 걸음 미확인 | 걸음 미확인 | 12 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ItemMasterDtoTests` | 계산만 | FN-E-040 걸음 미확인 · FN-E-041 걸음 미확인 | 걸음 미확인 | 11 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ItemSpecDtoTests` | 계산만 | FN-E-044 걸음 미확인 | 걸음 미확인 | 9 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `ItemSpecServiceTests` | 모의 | FN-E-044 걸음 미확인 | 걸음 미확인 | 6 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReturnDtoTests` | 계산만 | FN-E-083 걸음 미확인 | 걸음 미확인 | 14 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReturnReasonTests` | 계산만 | FN-E-087 걸음 미확인 | 걸음 미확인 | 9 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseReturnTests` | 모의 | FN-E-083 걸음 미확인 | 걸음 미확인 | 9 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `PurchaseWorkflowTests` | 모의 | FN-E-074 걸음 미확인 · FN-E-079 걸음 미확인 · FN-E-084 걸음 미확인 | 걸음 미확인 | 5 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `RefundDtoTests` | 계산만 | FN-E-305 걸음 미확인 | 걸음 미확인 | 6 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `SalesOrderDtoTests` | 계산만 | FN-E-203 걸음 미확인 | 걸음 미확인 | 7 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `SalesWorkflowTests` | 모의 | FN-E-203 걸음 미확인 · FN-E-206 걸음 미확인 · FN-E-207 걸음 미확인 | 걸음 미확인 | 6 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `StockIntegrityTests` | 모의 | FN-E-054 걸음 미확인 | 걸음 미확인 | 4 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `SyncTokenDtoTests` | 계산만 | FN-E-350 걸음 미확인 | 걸음 미확인 | 6 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `TaxInvoiceWorkflowTests` | 모의 | FN-E-221 걸음 미확인 | 걸음 미확인 | 6 | — | 기능 머리 | `46579047383` | `eb05fe48` |
| `DbConfReaderTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 6 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `HealthProbeTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 7 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `MetaPingPayloadTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 3 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdateCheckStampFileTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 14 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdateConsentRuleCTests` | 소스 글자를 읽음 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 48 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdateLockFileTests` | 파일 · 프로세스를 다룸 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 11 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdateProcessGateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 16 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdateSignatureTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 21 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `UpdateVersionCompareTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 17 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WS28A_WindowsUpdateTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 1 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WS28B_PostRebootCheckTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WS28C_TunnelSecretTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WS28D_ServiceReinstallTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 1 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WS28E_HealthCheckTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 4 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WS28F_CoolDownTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 5 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |
| `WS28I_FourProcessTests` | 계산만 | 기능 미확인(기능정의서 「검증 상태」에 이름이 없다) | 걸음 미확인 | 2 | — | 시험 소스가 가리키는 곳 | `46579047383` | `eb05fe48` |

## §3 [가리킴] 본문 줄이 다른 장에 있는 시험

| 시험 묶음 | 이 벌에서 닿는 기능 | 본문 |
|---|---|---|
| `AccountSeatGateSeal1Tests` | FN-E-003 · FN-E-005 · FN-E-012 · FN-E-352 | [단위시험결과서_통합](단위시험결과서_통합.md) |
| `CsPipelineRoundTripGateTests` | FN-E-344 | [단위시험결과서_통합](단위시험결과서_통합.md) |
| `InstallerBootstrapPreverifyGateTests` | FN-E-370 | [단위시험결과서_통합](단위시험결과서_통합.md) |
| `WebhookAccountVocabGateTests` | FN-E-351 | [단위시험결과서_통합](단위시험결과서_통합.md) |
| `TossWebhookDtoTests` | FN-E-305 | [단위시험결과서_통합](단위시험결과서_통합.md) |
| `IntegrationLoopTests` | FN-E-342 | [단위시험결과서_통합](단위시험결과서_통합.md) |
| `MetaPingClientTests` | FN-E-342 | [단위시험결과서_통합](단위시험결과서_통합.md) |
