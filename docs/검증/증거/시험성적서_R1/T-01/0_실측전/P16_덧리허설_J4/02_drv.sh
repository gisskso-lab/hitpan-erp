#!/usr/bin/env bash
# J-4 #1-덧 구동기 (실측팀 · 비밀번호는 호출 때 MYSQL_PWD 환경 변수로만 · 이 파일에 없음)
# 사용: MYSQL_PWD=... bash 02_drv.sh <시도이름>   — <시도이름>_drv/steps/NN_*.sh 를 차례로 bash 로 돌린다(바이트 그대로)
# A1 = 배경(단말 A 갈음) · 나머지 = 앞(단말 B 갈음) · 이 구동기가 하는 일 = 차례 · 기다림 · 표본 · 끝 코드 기록뿐
set -u
E=/tmp/claude/s/682724267558/scratchpad/wt94/docs/검증/증거/시험성적서_R1/T-01/0_실측전/P16_덧리허설_J4
N="$1"; D="$E/${N}_drv"; A="$E/$N"; LOG="$D/drv.log"
ts() { date +%Y-%m-%dT%H:%M:%S.%3N%:z; }
fsz() { [ -e "$1" ] && wc -c < "$1" || echo absent; }
lg() { echo "$(ts) $*" >> "$LOG"; }
realhist() { [ -e "$HOME/.mysql_history" ] && echo yes || echo no; }
procs() { echo "mysql_exe=$(tasklist //FI "IMAGENAME eq mysql.exe" //NH 2>/dev/null | grep -ci mysql.exe) tail=$(ps -ef | grep -c ' [t]ail ')"; }
sample() { local n="$1"; for i in $(seq 1 "$n"); do sleep 1; lg "  t+$i out=$(fsz "$A/out.txt") err=$(fsz "$A/err.txt")"; done; }

: > "$LOG"
lg "attempt=$N client_version=$("/c/Program Files/MySQL/MySQL Server 8.4/bin/mysql.exe" --version | tr -d '\r')"
lg "MYSQL_HISTFILE=${MYSQL_HISTFILE-unset} MYSQL_PWD_set=$([ -n "${MYSQL_PWD-}" ] && echo yes || echo no) real_home_.mysql_history=$(realhist) $(procs)"
A1PID=""
for f in "$D"/steps/*.sh; do
  b="$(basename "$f" .sh)"; k="${b#*_}"
  case "$k" in
    H0) if [ "$N" = "R-c2" ]; then : > "$E/R-c2_home/.mysql_history"; lg "made empty file R-c2_home/.mysql_history (rehearsal HOME · R-c 있음 꼴)"; fi ;;
    H1) if [ "$N" = "R-c2" ] || [ "$N" = "R-c1" ]; then sleep 2; lg "slept 2s before H1 (같은 파일 두 번)"; fi ;;
    B0*) lg "before $k input.sql=$(fsz "$A/input.sql") err=$(fsz "$A/err.txt")" ;;
  esac
  if [ "$k" = "A1" ]; then
    bash "$f" > "$D/$b.stdout" 2> "$D/$b.stderr" &
    A1PID=$!; lg "run $b (background pid $A1PID)"; sleep 2; lg "  after 2s $(procs) out=$(fsz "$A/out.txt")"
    continue
  fi
  bash "$f" > "$D/$b.stdout" 2> "$D/$b.stderr"; rc=$?
  lg "run $b rc=$rc stdout=$(wc -c < "$D/$b.stdout") stderr=$(wc -c < "$D/$b.stderr")"
  case "$k" in
    B0*) lg "after $k input.sql=$(fsz "$A/input.sql")"
         if [ -n "$A1PID" ]; then if [ "$k" = "B02" ] && [ "$N" = "R-a" ]; then sample 9; else sample 4; fi; fi
         if [ -n "$A1PID" ]; then lg "  $(procs)"; fi ;;
    K) for i in $(seq 1 30); do grep -q '^rc=' "$A/meta.txt" && break; sleep 1; done
       lg "rc_line_after_kill: $(grep '^rc=' "$A/meta.txt" | tr '\n' ' ') waited=${i}s"
       wait "$A1PID"; lg "A1 bash wait rc=$? $(procs)"; A1PID="" ;;
  esac
done
lg "end real_home_.mysql_history=$(realhist) $(procs)"
