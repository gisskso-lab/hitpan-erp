# R1 T-01 회차 3 — 덧 질의 try2 `.sql` 레포에 놓기 기록 (실측팀)

- 시각: 2026-12-14 00:58:45 +0900 · 손 = 실측팀장(별첨 §8 :257 「만드는 손 = 실측팀장」) · 개발 PC 레포 · 운영 접속 0 · 커밋 0(PM 몫)
- 레포 HEAD(놓을 때) = `fa906fa60fe207c827e51cb0da7c2b3f685e6d70`
- 근원 = scratchpad `n5p/dup_try2.sql`(N6 리허설 판 · 검증팀 N6 판정 `docs/검증/병렬이슈/20261214_R1_T-01_회차3_N6리허설_검증팀판정.md` :105 ~ :107)
- 놓은 곳 = `docs/개발문서/06_통합_인수시험/시험성적서_R1_별첨_운영읽기질의_덧try2.sql`(놓기 전 없음 확인)
- 판정 없음 — 관찰값만.

## 명령

```
cp "$S" "$D"
sha256sum "$D" ; wc -l < "$D" ; wc -c < "$D"
tr -dc '\r' < "$D" | wc -c
head -c 3 "$D" | od -An -tx1 ; tail -c 1 "$D" | od -An -tx1
sed -n '1,21p' "$D" | sha256sum   # B00X′
sed -n '22,78p' "$D" | sha256sum  # BB
sed -n '79,139p' "$D" | sha256sum # BV3′
cmp "$S" "$D"
git check-attr -a -- <놓은 곳>
git check-attr text eol crlf -- <놓은 곳>
git ls-files --eol -- docs/개발문서/06_통합_인수시험/시험성적서_R1_별첨_운영읽기질의.sql
git config --show-origin --get-all core.autocrlf
```

## 관찰값

| 칸 | 판정문 :105 ~ :107 적힌 값 | 놓은 파일 관찰값 |
|---|---|---|
| 전체 sha256 | `28387da611f6ef3e7b24eb6cae2a073a59ac2c1fcd4b1c5b35618976ddf3b0df` | `28387da611f6ef3e7b24eb6cae2a073a59ac2c1fcd4b1c5b35618976ddf3b0df` |
| B00X′ `1,21` | `0b4e521c9734a58143dc711afb3ab53bf75120e3a926a9fb33be42df4892e12d` | `0b4e521c9734a58143dc711afb3ab53bf75120e3a926a9fb33be42df4892e12d` |
| BB `22,78` | `36f21a679d94893e03931649726efc9c794cf5a2ad54e2d1011a74091345c3fb` | `36f21a679d94893e03931649726efc9c794cf5a2ad54e2d1011a74091345c3fb` |
| BV3′ `79,139` | `e3a884a8bcefa59fbd66ddd769c61dbcba7a82aa04d5a36db53e0f65b65106d8` | `e3a884a8bcefa59fbd66ddd769c61dbcba7a82aa04d5a36db53e0f65b65106d8` |
| 줄 · 바이트 | 139 줄 | 139 줄 · 8,779 바이트 |
| CR | 0 | 0 |
| BOM | 0 | 첫 세 바이트 `53 45 54`(BOM 없음) · 끝 바이트 `0a` |
| 근원 대비 | — | `cmp` 같음 |

## git 줄끝 속성 (고침 0 · `git add` 0)

| 칸 | 관찰값 |
|---|---|
| `check-attr -a` (놓은 파일) | 출력 없음 — 속성 0 |
| `check-attr text eol crlf` (놓은 파일) | `text: unspecified` · `eol: unspecified` · `crlf: unspecified` |
| 이웃 원 `.sql` (`.gitattributes` :26) | `text: set` · `eol: lf` · `ls-files --eol` = `i/lf w/lf attr/text eol=lf` |
| `core.autocrlf` | `true` — 출처 `C:/Program Files/Git/etc/gitconfig`(system) · local · global 덮음 없음 |
| `.gitattributes` 해당 줄 | :26 은 원 `.sql` 한 파일 이름만 문다 · `_덧try2.sql` 은 걸리는 줄 없음 |
| 읽음(사실 풀이) | 지금 파일은 CR 0 이라 색인에는 LF 로 들어갈 바이트다. 다만 속성이 없어 autocrlf=true 인 PC 에서 체크아웃하면 작업 트리에 CRLF 로 풀릴 수 있다(원 `.sql` 이 :24 에 적은 그 꼴). 속성 줄 추가 여부는 PM · CTO 몫. |
