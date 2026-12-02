# 04_설계

여기에 쌓이는 문서: 화면 설계서 · 권한 설계서 · 데이터베이스 ERD · DB 설계서(테이블 정의) · 인터페이스 설계서

🟢 **랜딩의 DB · 인터페이스 · 권한은 어느 장이 덮나**(1차본 v1.0 · 하브루타 R2 N13): 랜딩은 **자기 DB 가 없다** — `src/HitPan.Landing` 에 DB 연결 코드 0(`grep -rl -E 'MySqlConnection|DbContext|ConnectionStrings|Dapper' src/HitPan.Landing --include=*.cs --include=*.csproj --include=*.json` 빈 출력) · 본사 API 를 부르는 HttpClient 하나뿐(`src/HitPan.Landing/Program.cs:15~20`). 가입 값이 들어가는 표(`landing_signups` 등)는 [DB설계서_ERD_백오피스](DB설계서_ERD_백오피스.md) · 랜딩 → 본사 선(가입 · 요금 읽기 · 주소 확인 등)은 [인터페이스_설계서_통합](인터페이스_설계서_통합.md) §2 · 그 본사 익명 입구의 막힘은 [인터페이스_권한설계서_백오피스](인터페이스_권한설계서_백오피스.md) §2 ⑤ · 「DB · 권한 설계 = 해당 없음」의 까닭은 [화면설계서_랜딩](화면설계서_랜딩.md) 「DB · 권한 설계 — 해당 없음」 절이 덮는다. 그래서 랜딩만의 DB 설계서 · 권한 설계서는 따로 두지 않는다.

문서 목록 · 상태 · 그때까지 볼 곳은 [`../00_목차.md`](../00_목차.md) 의 이 폴더 절이 정본이다. 이 파일에는 상태를 적지 않는다(상태는 한 곳에서만 바꾼다).
