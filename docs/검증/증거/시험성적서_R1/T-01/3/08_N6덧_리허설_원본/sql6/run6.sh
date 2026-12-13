#!/usr/bin/env bash
# N6-dot cell 6 runner - scratch MySQL 8.4 on 127.0.0.1:3399 only (never 3306/3307), made-up values
export HITPAN_DB_HOST=127.0.0.1 HITPAN_DB_PORT=1
W=/c/r1n6d/work
MB="/c/Program Files/MySQL/MySQL Server 8.4/bin/mysql"
DB=bo_reh
X(){ "$MB" --no-defaults -h127.0.0.1 -P3399 --protocol=TCP -uroot --default-character-set=utf8mb4 "$@"; }
ADDR='n6reh@example.invalid'; CO='N6RehCo'
reset(){ X $DB -e "DELETE FROM serial_verify_attempts; DELETE FROM bo_email_send_history; DELETE FROM landing_signups; DELETE FROM tenants;"; }
seed6(){ reset
  X $DB -e "INSERT INTO landing_signups (signup_token,biz_no_hash,company_name,email,phone,agree_terms,agree_privacy,status,submitted_at) VALUES ('tok-n6d-1','hash-n6d','$CO','$ADDR','000-0000-0000',1,1,'submitted',UTC_TIMESTAMP());"
  X $DB -e "INSERT INTO tenants (tenant_id,tenant_code,company_name,status,license_key_hash,domain_alias) VALUES ('n6d-ten-0001','N6DREH01','$CO','pending','fakehash-n6d-0001','n6dreh');"
}
change1(){ X $DB -e "UPDATE tenants SET license_key_hash='fakehash-n6d-0002' WHERE tenant_id='n6d-ten-0001';"; }
WAITQ="SELECT SLEEP(4) AS n6d_wait_marker;"
OBS="SELECT (@t_prev <> SHA2('',256)) AS obs_t_prev_nonempty, (@lic_prev <> SHA2('',256)) AS obs_lic_prev_nonempty, (@t_prev IS NULL) AS obs_t_prev_null;"
waitmarker(){ local i n; for i in $(seq 1 60); do n=$(X -N -e "SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE INFO LIKE 'SELECT SLEEP(4) AS n6d%'"); [ "$n" = 1 ] && return 0; done; echo "WAITMARKER_TIMEOUT"; return 1; }
runmain(){ local name=$1; shift; local d=$W/runs/$name
  if [ -e "$d" ]; then local i=1; while [ -e "${d}_bad$i" ]; do i=$((i+1)); done; mv "$d" "${d}_bad$i"; fi
  mkdir -p $d; : > $d/input.sql
  for f in "$@"; do case "$f" in WAIT) echo "$WAITQ" >> $d/input.sql ;; OBS) echo "$OBS" >> $d/input.sql ;; *) cat $W/$f.sql >> $d/input.sql; echo >> $d/input.sql ;; esac; done
  X $DB -B --column-names < $d/input.sql > $d/out.txt 2> $d/err.txt & local pid=$!
  if [ -n "$MID" ]; then waitmarker && $MID && echo "mid=$MID done" >> $d/runner_log.txt; fi
  wait $pid; echo "rc=$?" > $d/rc.txt
  X $DB -B --column-names -e "SELECT tenant_id, status, CHAR_LENGTH(license_key_hash) AS lic_len, (license_key_hash='fakehash-n6d-0002') AS lic_changed FROM tenants; SELECT COUNT(*) AS ls_n FROM landing_signups;" > $d/seed_rows.txt 2> $d/runner_err.txt
  echo "$name $(cat $d/rc.txt) session_err_lines=$(grep -c '^ERROR' $d/err.txt) session_err_bytes=$(wc -c < $d/err.txt) runner_err_bytes=$(wc -c < $d/runner_err.txt) input_sha=$(sha256sum < $d/input.sql | cut -c1-16)"
}
case "$1" in
  K6a) seed6; MID= runmain K6a_change0 b00 b00x bb OBS WAIT b05 OBS ;;
  K6b) seed6; MID=change1 runmain K6b_change1 b00 b00x bb OBS WAIT b05 OBS ;;
esac
