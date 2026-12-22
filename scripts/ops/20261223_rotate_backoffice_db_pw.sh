#!/usr/bin/env bash
# 20261223작1 — 백오피스 DB 계정(hitpan_back@localhost) 비밀번호 교체 (NCP · root 로 실행)
# 근거: docs/운영기록/20261223작1_백오피스DB비밀번호_교체_작업지시서.md · 대표 승인 12-22 · CTO 조건부 결재 12-23(고칠 것 8 반영) · #29 · #39
# 🔴 값은 어디에도 출력하지 않는다 — 출력 = 단계 · 개수 · 상태 코드뿐.
#    값은 셸 변수 · 내장 printf → stdin · 환경변수(perl · MYSQL_PWD)로만 다룬다 — 외부 명령의 인자(argv)로 넘기지 않는다.
# 실행(서버에서 떼어 냄 — ssh 가 끊겨도 끝까지 돈다):
#   1) 이 파일을 root 전용 경로(/root/rotate-bodb.sh · 600)에 둔다
#   2) setsid nohup bash /root/rotate-bodb.sh > /root/rotate-bodb.log 2>&1 < /dev/null &
#   3) 로그를 본다 — 마지막 줄 「끝 — 교체 성공」 또는 「E코드」
# 끝 코드: 0 성공 · 10~19 바꾸기 전 멈춤(바뀐 것 0) · 20~29 중간 실패 → 되돌림 성공 · 90 되돌림 실패(수동 확인)
set -Eeuo pipefail
umask 077
trap '' HUP PIPE

F=/opt/hitpan/backoffice-api/appsettings.Production.json
SVC=hitpan-backoffice-api
HZ=http://127.0.0.1:5258/api/landing/pricing/public   # DB 를 읽는 공개 끝점(요금표)
TS=$(date +%Y%m%d-%H%M%S)
B=/root/rotate-bodb-$TS
say(){ echo "[$(date +%T)] $*"; }
code_of(){ curl -s -o /dev/null -w '%{http_code}' --max-time 10 "$1" || echo 000; }
# 값을 stdin 으로 grep 에 넘겨 개수를 센다(값이 argv 에 안 실림)
cnt(){ printf '%s\n' "$1" | { grep -oF -f - "$2" || true; } | wc -l; }
# hitpan_back 접속 시험: 0 = 됨 · 1 = 1045 거절 · 2 = 그 밖 오류
try_login(){
  local out rc=0
  out=$(MYSQL_PWD="$1" mysql -u hitpan_back -N -e 'SELECT 1' 2>&1 >/dev/null) || rc=$?
  if [ "$rc" = 0 ]; then return 0; fi
  case "$out" in *"ERROR 1045"*) return 1;; *) return 2;; esac
}
alter_to(){ printf "ALTER USER 'hitpan_back'@'localhost' IDENTIFIED BY '%s';\n" "$1" | mysql; }
swap_in(){ A="$1" Z="$2" perl -pi -e 's/\Q$ENV{A}\E/$ENV{Z}/g' "$3"; }
wait200(){ local c=000; for _ in $(seq 1 18); do sleep 5; c=$(code_of "$HZ"); if [ "$c" = 200 ]; then break; fi; done; echo "$c"; }
hb_conns(){ mysql -N -e "SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE USER='hitpan_back'"; }

# ── 0) 사전 점검 (바꾸는 것 0) ──────────────────────────────────────────────
[ "$(id -u)" = 0 ]  || { say "E10 root 아님"; exit 10; }
[ -f "$F" ]         || { say "E11 설정 파일 없음"; exit 11; }
dp=$(pgrep -fc 'deploy-web.sh' || true)
[ "$dp" = 0 ]                                  || { say "E19 배포 스크립트 도는 중($dp)"; exit 19; }
mysql -N -e 'SELECT 1' >/dev/null 2>&1         || { say "E18a root DB 접속 안 됨"; exit 18; }
ph=$(mysql -N -e 'SELECT CONCAT(@@password_history,"/",@@password_reuse_interval)')
[ "$ph" = "0/0" ]                              || { say "E18b 비번 이력 정책 $ph (기대 0/0)"; exit 18; }
ur=$(mysql -N -e "SELECT CONCAT(IFNULL(Password_reuse_history,'N'),'/',IFNULL(Password_reuse_time,'N')) FROM mysql.user WHERE user='hitpan_back' AND host='localhost'")
[ "$ur" = "N/N" ]                              || { say "E18c 계정 이력 설정 $ur (기대 N/N)"; exit 18; }
vp=$(mysql -N -e "SELECT (SELECT COUNT(*) FROM mysql.component WHERE component_urn LIKE '%validate_password%') + (SELECT COUNT(*) FROM information_schema.PLUGINS WHERE PLUGIN_NAME LIKE 'validate_password%' AND PLUGIN_STATUS='ACTIVE')")
[ "$vp" = 0 ]                                  || { say "E18d 비번 검사 정책 켜짐($vp)"; exit 18; }
OLD=$(grep -oE 'Uid=hitpan_back;Pwd=[^;"]+' "$F" | head -1 | sed 's/^Uid=hitpan_back;Pwd=//')
[ -n "$OLD" ]                                  || { say "E12 옛 값 못 찾음"; exit 12; }
[[ "$OLD" =~ ^[A-Za-z0-9!@#$%^\&*_+=-]+$ ]]    || { say "E12b 옛 값에 SQL 따옴표류 글자"; exit 12; }
n_old=$(cnt "$OLD" "$F")
[ "$n_old" = 2 ]                               || { say "E13 옛 값 개수 $n_old (기대 2)"; exit 13; }
c0=$(code_of "$HZ"); [ "$c0" = 200 ]           || { say "E14 사전 상태 $c0 (기대 200)"; exit 14; }
try_login "$OLD"                               || { say "E15 옛 값 접속 안 됨"; exit 15; }
say "0 사전 점검 통과 — 배포 0 · 이력 정책 0/0 · 계정 N/N · 검사 정책 0 · 옛 값 2곳 · 요금표 200 · 옛 값 접속 됨"

# ── 1) 백업 ─────────────────────────────────────────────────────────────────
mkdir -p "$B"; cp -p "$F" "$B/appsettings.Production.json"
say "1 설정 백업 끝 ($B)"

# 새 값: 대 · 소문자 · 숫자 + '_' (연결 문자열 · SQL 안전 글자만) · 44자
NEW="$(openssl rand -base64 48 | tr -d '/+=\n' | cut -c1-40)_Q7k"
[ ${#NEW} -ge 40 ] || { say "E16 새 값 생성 실패"; rm -rf "$B"; exit 16; }

# ── 2) DB 계정 비밀번호 바꿈 (stdin) — 실패하면 바뀐 것 0 이므로 그대로 멈춤 ──
if ! alter_to "$NEW" >/dev/null 2>&1; then say "E17 DB 계정 바꾸기 거절(바뀐 것 0)"; rm -rf "$B"; exit 17; fi
DB_CHANGED=1; CFG_CHANGED=0; ROLLED=0

rollback(){
  if [ "$ROLLED" = 1 ]; then return 0; fi; ROLLED=1
  trap - ERR
  say "🔴 되돌림 시작 (DB=$DB_CHANGED · 설정=$CFG_CHANGED)"
  if alter_to "$OLD" >/dev/null 2>&1; then
    try_login "$OLD" || say "되돌림: 옛 값 접속 확인 안 됨"     # 캐시 데움
    cp -p "$B/appsettings.Production.json" "$F"
    say "되돌림: DB · 설정 모두 옛 값"
  else
    # DB 를 못 되돌리면 설정을 새 값으로 맞춰 짝을 맞춘다
    if [ "$CFG_CHANGED" != 1 ]; then swap_in "$OLD" "$NEW" "$F"; chmod --reference="$B/appsettings.Production.json" "$F"; chown --reference="$B/appsettings.Production.json" "$F"; fi
    try_login "$NEW" || say "되돌림: 새 값 접속 확인 안 됨"     # 캐시 데움
    say "되돌림: DB 되돌리기 실패 → DB · 설정 모두 새 값으로 짝 맞춤(옛 설정 백업 $B 남김)"
  fi
  systemctl restart "$SVC" || true
  rb=$(wait200)
  if [ "$rb" != 200 ]; then say "E90 되돌림 실패 — 되돌림 뒤 요금표 $rb (수동 확인 · 백업 $B 남김)"; exit 90; fi
  say "되돌림 뒤 요금표 200"
  # DB 를 되돌렸으면 백업은 필요 없음 · 못 되돌렸으면 남김
  if [ "$(cnt "$OLD" "$F")" = 2 ]; then rm -rf "$B"; fi
  return 0
}
fail(){ say "$1"; rollback; exit "$2"; }
trap 'rc=$?; fail "E28 중간 실패(명령 rc $rc)" 28' ERR
trap 'fail "E29 중단 신호" 29' INT TERM

# ── 2b) 새 값 접속 확인 (설정 바꾸기 전 · 캐시 데움) ─────────────────────────
try_login "$NEW" || fail "E25 새 값 접속 안 됨" 25
say "2 DB 계정 바꿈 · 새 값 접속 됨"

# ── 3) 설정 두 곳 바꿈 (값은 환경변수로 perl 에) ───────────────────────────
CFG_CHANGED=1
swap_in "$OLD" "$NEW" "$F"
chmod --reference="$B/appsettings.Production.json" "$F"; chown --reference="$B/appsettings.Production.json" "$F"
n_new=$(cnt "$NEW" "$F"); n_old=$(cnt "$OLD" "$F")
{ [ "$n_new" = 2 ] && [ "$n_old" = 0 ]; } || fail "E20 설정 바꿈 개수 새 $n_new · 옛 $n_old" 20
say "3 설정 두 곳 바꿈"

# ── 4) 재기동 · 상태 확인 ──────────────────────────────────────────────────
T_RS=$(date +%s)
systemctl restart "$SVC"
code=$(wait200)
[ "$code" = 200 ]                        || fail "E21 재기동 뒤 요금표 $code" 21
systemctl is-active --quiet "$SVC"       || fail "E22 서비스 비활성" 22
hc=$(hb_conns)
[ "$hc" -ge 1 ]                          || fail "E26 재기동 뒤 앱의 DB 연결 0(요금표 200 이 DB 를 안 봤을 수 있음)" 26
jrc=0; J=$(journalctl -u "$SVC" --since "@$T_RS" --no-pager -o cat 2>/dev/null) || jrc=$?
[ "$jrc" = 0 ]                           || fail "E23a 저널 읽기 실패 rc $jrc" 23
jl=$(printf '%s\n' "$J" | grep -c . || true)
[ "$jl" -ge 1 ]                          || fail "E23b 재기동 뒤 저널 0줄" 23
errs=$(printf '%s\n' "$J" | grep -ciE 'Access denied|Authentication to host .* failed' || true)
[ "$errs" = 0 ]                          || fail "E23 재기동 뒤 DB 인증 오류 $errs 줄" 23
say "4 재기동 · 요금표 200 · 앱 DB 연결 $hc · 저널 $jl 줄 중 DB 인증 오류 0"

# ── 5) 옛 값 거절(1045) · 새 값 접속 ───────────────────────────────────────
lr=0; try_login "$OLD" || lr=$?
[ "$lr" = 1 ]                            || fail "E24 옛 값 판정 $lr (기대 1 = 1045 거절)" 24
try_login "$NEW"                         || fail "E25 새 값 접속 안 됨" 25
say "5 옛 값 거절(1045) · 새 값 접속 됨"
trap - ERR INT TERM

# ── 6) 뒷정리 — 옛 -bak 사본의 죽은 값도 새 값으로 · 남은 곳 셈 ───────────
for g in /opt/hitpan/backoffice-api-bak-*/appsettings.Production.json; do
  if [ -f "$g" ]; then swap_in "$OLD" "$NEW" "$g"; fi
done
left=$(printf '%s\n' "$OLD" | { grep -rIlF -f - --exclude-dir=repo /opt /etc /root /usr/local /var/spool/cron /home 2>/dev/null || true; } | { grep -v "^$B/" || true; } | wc -l)
rm -rf "$B"
say "6 뒷정리 — 옛 값 남은 파일 $left 개(서버 저장소 사본 /opt/hitpan/repo 제외) · 백업 지움"
say "7 공개 확인 — back healthz $(code_of https://back.hitpan.kr/api/backoffice/credentials/healthz) · landing $(code_of https://landing.hitpan.kr/)"
unset OLD NEW
say "끝 — 교체 성공"
