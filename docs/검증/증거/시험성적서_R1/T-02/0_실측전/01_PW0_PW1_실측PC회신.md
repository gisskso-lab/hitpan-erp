# R1 T-02 실측 전 — PW0 · PW1 실측 PC 회신 원문 (2026-12-13)

> 근거 = 대표 지시 「실측PC로 t-2 플레이라이트 바로 돌려」(12-13 22:3x) · DC-697 · PL-195 · 작업지시서 20261213작2 §2
> 덩어리 = PM 9A 가 글자 그대로 보냄 · 실측 PC 가 실행 · 회신만(주소 · 사용자 이름은 실측 PC 가 PL-165 ④로 가림) · 운영 접속 0

## 1. PW0 — 읽기만 (22:40:06)

```
PW0 at=22:40:06
node=none npm=none
svc:
listen:
  :::135 svchost
  <LAN-IP>:139 System
  :::445 System
  0.0.0.0:5040 svchost
  :::7680 svchost
  127.0.0.1:7778 ArmouryCrateControlInterface
ms-playwright=True
pw_audit_nm=False
installdirs:
  C:\HitPan=False
  C:\Program Files\HitPan=False
  C:\Program Files (x86)\HitPan=False
  C:\ProgramData\HitPan=False
PW0 end
```

PM 읽음: 히트판 서비스 · DB 서비스 · ERP 포트 · 설치 폴더 0 → **T-02 대상 ERP 없음 = 차단(환경) · 앞선 조건 = T-01 설치**(실측 PC 의 ERP 설치가 곧 T-01 시험).

## 2. PW1 — 별 폴더 `C:\R1\pwr1` 에만 씀 (22:41:35 ~ 22:42:11)

```
PW1 at=22:41:35
tools_node=True
node=v26.14.0 npm=11.21.3
pw_nm=1.65.2
pwr1_HEAD=c9b62208ddb94b9aae8eea3dd6ef184d41f17aa1
r1_files=7

added 2 packages in 2s
npm_exit=0
pw_ver=Version 1.60.0
|■■■…■■■        |  90% of 112.4 MiB
|■■■…■■■| 100% of 112.4 MiB
Chrome Headless Shell 148.0.7778.96 (playwright chromium-headless-shell v1223) downloaded to C:\Users\<PCUSER>\AppData\Local\ms-playwright\chromium_headless_shell-1223
pwinst_exit=0
  check run-r1.js exit=0
  check t02.js exit=0
  check t03.js exit=0
  check common.js exit=0
  check erp.js exit=0
node_left=0
PW1 end at=22:42:11
```

PM 읽음: 스크립트 = 커밋 c9b62208 그대로(7 파일) · playwright 1.60.0 · 크로미움 받음 · 문법 확인 5/5 · 남은 node 프로세스 0(T-01 준비 확인의 `node = 0` 칸에 걸리지 않음) · `C:\R1\pw` · `C:\R1\hitpan-erp` · `C:\R1\private` 손댐 0.

## 3. 다음

T-01 회차 3 설치 끝 → 그 PC 주소로 `run-r1.js --suite T-02` 본 걸음 1 ~ 11 먼저(예 걸음은 다른 회차) · 계정 = 실측 전용 계정 환경 변수.
