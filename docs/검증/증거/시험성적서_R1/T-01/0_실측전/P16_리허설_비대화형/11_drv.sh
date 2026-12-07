#!/usr/bin/env bash
# P16 리허설 구동기 (실측팀 · 레포 밖 · 비밀번호는 호출 때 MYSQL_PWD 환경 변수로만 · 이 파일에 없음)
# 쓰는 DB 문장 = SELECT 1 류 · SLEEP · 일부러 낸 1046 · 1049 뿐 · 쓰기 0
set -u
E="$1"; CL="$2"; MODE="$3"; shift 3
CLN="$(basename "$(dirname "$(dirname "$CL")")")"
COMMON=(--host=127.0.0.1 --port=3306 --user=hitpan --default-character-set=utf8mb4 --skip-reconnect)
ts() { date +%Y-%m-%dT%H:%M:%S.%3N%:z; }
sz() { printf '%s bytes=%s lines=%s' "$(ts)" "$(wc -c < "$1")" "$(wc -l < "$1")"; }
meta_head() { # $1=dir $2=cmd-text
  { echo "client=$CL"; echo "client_version=$("$CL" --version | tr -d '\r')"; echo "cmd=$2"; echo "secret=MYSQL_PWD=<자리표> (환경 변수 · 명령줄 · 파일에 없음)"; } > "$1/meta.txt"; }

# 블록 원본: 두 덩어리(1~3 줄 · 4~6 줄)
make_src() { printf 'SELECT 1 AS blk1_a;\nSELECT SLEEP(5) AS blk1_sleep;\nSELECT 2 AS blk1_b;\nSELECT 3 AS blk2_a;\nSELECT SLEEP(5) AS blk2_sleep;\nSELECT 4 AS blk2_b;\n' > "$1"; }

feed() { # $1=name  rest=extra opts
  local n="$1"; shift; local d="$E/$n"; mkdir -p "$d"
  make_src "$d/source_blocks.sql"; : > "$d/input.sql"
  local cmdtxt="sh -c 'echo \$\$ > tail.pid; exec tail -n +1 -f input.sql' | MYSQL_PWD=<자리표> \"$CL\" ${COMMON[*]} $* information_schema > out.txt 2> err.txt"
  meta_head "$d" "$cmdtxt"
  ( cd "$d" && sh -c 'echo $$ > tail.pid; exec tail -n +1 -f input.sql' | "$CL" "${COMMON[@]}" "$@" information_schema > out.txt 2> err.txt ) &
  local pp=$!
  echo "start=$(ts)" >> "$d/meta.txt"
  sleep 2; echo "tail_pid_file=$(cat "$d/tail.pid" 2>/dev/null)" >> "$d/meta.txt"
  { echo "## 표본(시각 · out.txt 크기)"; echo "before_any_append $(sz "$d/out.txt")"
    echo "APPEND blk1 at $(ts) : sed -n '1,3p' source_blocks.sql >> input.sql"
    ( cd "$d" && sed -n '1,3p' source_blocks.sql >> input.sql )
    for i in 1 2 3 4 5 6 7 8; do sleep 1; echo "t+$i $(sz "$d/out.txt")"; done
    echo "APPEND blk2 at $(ts) : sed -n '4,6p' source_blocks.sql >> input.sql"
    ( cd "$d" && sed -n '4,6p' source_blocks.sql >> input.sql )
    for i in 1 2 3 4 5 6 7 8; do sleep 1; echo "t+$i $(sz "$d/out.txt")"; done
    echo "STOP tail at $(ts) : kill \$(cat tail.pid)"
  } >> "$d/meta.txt"
  kill "$(cat "$d/tail.pid")"
  wait $pp; local rc=$?
  { echo "after_stop $(sz "$d/out.txt")"; echo "end=$(ts)"; echo "rc=$rc (괄호 안 파이프라인 끝 코드 = mysql 것)"; } >> "$d/meta.txt"
}

direct() { # $1=name $2=dbarg(or -) $3=input-text  rest=extra opts  (표준 입력 = 파일 · tail 없음)
  local n="$1" db="$2" txt="$3"; shift 3; local d="$E/$n"; mkdir -p "$d"
  printf '%b' "$txt" > "$d/input.sql"
  local dbv=(); [ "$db" != "-" ] && dbv=("$db")
  meta_head "$d" "MYSQL_PWD=<자리표> \"$CL\" ${COMMON[*]} $* ${dbv[*]} < input.sql > out.txt 2> err.txt"
  echo "start=$(ts)" >> "$d/meta.txt"
  ( cd "$d" && "$CL" "${COMMON[@]}" "$@" "${dbv[@]}" < input.sql > out.txt 2> err.txt ); local rc=$?
  { echo "end=$(ts)"; echo "rc=$rc"; } >> "$d/meta.txt"
}

feed_err() { # tail 꼴로 1046 — mysql 이 끝난 뒤 tail 이 남나
  local n="$1"; shift; local d="$E/$n"; mkdir -p "$d"; : > "$d/input.sql"
  printf 'SELECT 1 AS before_err;\nSELECT * FROM no_such_tbl_rehearsal;\nSELECT 2 AS after_err;\n' > "$d/source_blocks.sql"
  meta_head "$d" "sh -c 'echo \$\$ > tail.pid; exec tail -n +1 -f input.sql' | MYSQL_PWD=<자리표> \"$CL\" ${COMMON[*]} $* > out.txt 2> err.txt   (DB 이름 없음)"
  ( cd "$d" && sh -c 'echo $$ > tail.pid; exec tail -n +1 -f input.sql' | "$CL" "${COMMON[@]}" "$@" > out.txt 2> err.txt ) &
  local pp=$!; echo "start=$(ts)" >> "$d/meta.txt"; sleep 2
  { echo "APPEND 1~3 at $(ts)"; ( cd "$d" && sed -n '1,3p' source_blocks.sql >> input.sql ); sleep 3
    echo "after_append $(sz "$d/out.txt")"
    echo "tail_alive_after_mysql_err=$(ps -p "$(cat "$d/tail.pid")" >/dev/null 2>&1 && echo yes || echo no) at $(ts)"
    echo "mysql_jobs_alive=$(jobs -r | wc -l) (괄호 하위 셸 · tail 포함)"; echo "mysql_exe_count=$(tasklist //FI "IMAGENAME eq mysql.exe" //NH | grep -ci mysql.exe) at $(ts)"
    echo "APPEND probe line (SELECT 9 AS probe;) at $(ts) — 끊긴 관에 쓰면 tail 이 끝나나"; ( cd "$d" && printf 'SELECT 9 AS probe;\n' >> input.sql ); sleep 3
    echo "tail_alive_after_probe=$(ps -p "$(cat "$d/tail.pid")" >/dev/null 2>&1 && echo yes || echo no) at $(ts)"
  } >> "$d/meta.txt"
  ps -p "$(cat "$d/tail.pid")" >/dev/null 2>&1 && { echo "kill tail at $(ts)" >> "$d/meta.txt"; kill "$(cat "$d/tail.pid")"; }
  wait $pp; local rc=$?; { echo "end=$(ts)"; echo "rc=$rc"; } >> "$d/meta.txt"
}

case "$MODE" in
  connect) direct 00_connect - 'SELECT 1 AS connect_ok, DATABASE() AS db, VERSION() AS ver;\n' ;;
  feedbuf) feed 01_feed_no_unbuffered ;;
  feedunbuf) feed 02_feed_unbuffered -n ;;
  feedbatch) feed 02b_feed_unbuffered_batch -n -B ;;
  feedverbose) feed 03_feed_unbuffered_verbose -n -v ;;
  err1046) direct 04_err1046_direct - 'SELECT 1 AS before_err;\nSELECT * FROM no_such_tbl_rehearsal;\nSELECT 2 AS after_err;\n' -n ;;
  err1046feed) feed_err 05_err1046_feed -n ;;
  err1046feed2) feed_err 05b_err1046_feed_proc -n ;;
  err1046maria) direct 07_err1046_direct_mariadb_client - 'SELECT 1 AS before_err;
SELECT * FROM no_such_tbl_rehearsal;
SELECT 2 AS after_err;
' -n ;;
  err1049) direct 06_err1049_direct no_such_db_rehearsal 'SELECT 1 AS never;\n' -n ;;
  *) echo "mode?"; exit 2 ;;
esac
