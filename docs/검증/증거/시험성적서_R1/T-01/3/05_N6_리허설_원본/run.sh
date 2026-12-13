#!/usr/bin/env bash
# N6 rehearsal runner - scratch MySQL 8.4 on 127.0.0.1:3399 only (no 3306)
export HITPAN_DB_HOST=127.0.0.1 HITPAN_DB_PORT=1
W=/c/r1reh/work
MB="/c/Program Files/MySQL/MySQL Server 8.4/bin/mysql"
DB=${DB:-bo_reh}
X(){ "$MB" --no-defaults -h127.0.0.1 -P3399 --protocol=TCP -uroot --default-character-set=utf8mb4 "$@"; }
ADDR='n6reh@example.invalid'
CO='N6RehCo'

reset(){ X $DB -e "DELETE FROM bo_email_send_history; DELETE FROM landing_signups;"; }
signup(){ X $DB -e "INSERT INTO landing_signups (signup_token,biz_no_hash,company_name,email,phone,agree_terms,agree_privacy,status,submitted_at) VALUES ('tok-n6-1','hash-n6','$CO','$ADDR','000-0000-0000',1,1,'submitted','$ANC');"; }
# mail <offset_us relative to anchor> <caller> <reason_code or NULL>
mail(){ local rc="$3"; [ "$rc" = NULL ] || rc="'$rc'"; X $DB -e "INSERT INTO bo_email_send_history (send_id,to_email,subject,result,reason_code,reason,sent_at,caller,has_attachment) VALUES (UUID(),'$ADDR',NULL,'sent',$rc,NULL,TIMESTAMP('$ANC') + INTERVAL $1 MICROSECOND,'$2',0);"; }
# mailnow <caller> <reason_code>  (post-cut, written at insert time)
mailnow(){ X $DB -e "INSERT INTO bo_email_send_history (send_id,to_email,subject,result,reason_code,reason,sent_at,caller,has_attachment) VALUES (UUID(),'$ADDR',NULL,'sent','$2',NULL,UTC_TIMESTAMP(6),'$1',0);"; }
setanc(){ ANC=$(X -N -e "SELECT DATE_FORMAT(UTC_TIMESTAMP() - INTERVAL 600 SECOND, '%Y-%m-%d %H:%i:%s')"); }
WAITQ="SELECT SLEEP(4) AS n6_wait_marker;"
waitmarker(){ local i; for i in $(seq 1 40); do n=$(X -N -e "SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE INFO LIKE 'SELECT SLEEP(4) AS n6%'"); [ "$n" = 1 ] && return 0; done; echo "WAITMARKER_TIMEOUT"; return 1; }

# runmain <name> <files...> ; "WAIT" token inserts sleep marker ; mid-seed function name in MID
runmain(){ local name=$1; shift; local d=$W/runs/$name; mkdir -p $d; : > $d/input.sql
  for f in "$@"; do if [ "$f" = WAIT ]; then echo "$WAITQ" >> $d/input.sql; else cat $W/$f.sql >> $d/input.sql; echo >> $d/input.sql; fi; done
  X $DB -B --column-names < $d/input.sql > $d/out.txt 2> $d/err.txt & local pid=$!
  if [ -n "$MID" ]; then waitmarker && $MID; fi
  wait $pid; echo "rc=$?" > $d/rc.txt
  X $DB -B --column-names -e "SELECT caller, result, reason_code, TIMESTAMPDIFF(MICROSECOND, TIMESTAMP('$ANC'), sent_at)/1000000 AS rel_s_exact FROM bo_email_send_history ORDER BY sent_at" > $d/seed_rows.txt 2>>$d/err.txt
  echo "$name $(cat $d/rc.txt) err_lines=$(grep -c '^ERROR' $d/err.txt) anc_set=$([ -n "$ANC" ] && echo 1 || echo 0)"
}

# seeds
seedRA_pre(){ reset; setanc; mail -3600000000 RehCallerA.Submit ok; mail -1800000000 RehCallerA.Submit ok; }
midRA(){ signup; mail 2000000 RehCallerA.Submit ok; }
midRA2(){ signup; mail 2000000 RehCallerA.Submit ok; mail 5000000 RehCallerB.Other ok; }
seedRB_pre(){ reset; setanc; signup; mail -3600000000 RehCallerA.Submit ok; mail -1800000000 RehCallerA.Submit 'zz@example.invalid'; [ "$NO32400" = 1 ] || mail -32400000000 RehCallerA.Submit ok; mail -1000000 RehCallerA.Submit ok; mail 500000 RehCallerA.Submit ok; mail 2000000 RehCallerA.Submit ok; [ "$GAL" = 1 ] && mail 5000000 RehCallerB.Other ok; return 0; }
midRB(){ mailnow RehCallerA.Submit ok; mailnow RehCallerB.Other smtp_error; }

case "$1" in
  RA)  seedRA_pre; MID=midRA  runmain RA  b00 b01 WAIT b03 b00x bv3 ;;
  RA2) seedRA_pre; MID=midRA2 runmain RA2 b00 b01 WAIT b03 b00x bv3 ;;
  RB)  seedRB_pre; MID=midRB runmain RB b00 b00x bb b05 WAIT bv3 ;;
  RBg) GAL=1 seedRB_pre; MID=midRB runmain RBg b00 b00x bb b05 WAIT bv3 ;;
  R5)  seedRB_pre; MID=midRB runmain R5_rev b00 b00x bb b05 WAIT bv3_r5 ;;
  R6)  NO32400=1 seedRB_pre; MID=midRB runmain R6_rev b00 b00x bb b05 WAIT bv3 ;;
  R7a) seedRB_pre; MID=midRB runmain R7a_rev b00 b00x bb b05 WAIT bv3_r7 ;;
  R7b) seedRB_pre; MID=midRB runmain R7b_rev b00 b00x_r7 bb b05 WAIT bv3 ;;
  R4a) seedRB_pre; MID= runmain R4a_noBB b00 b00x b05 ;;
  R4b) seedRB_pre; MID= runmain R4b_noBB_direct b00 b05 ;;
  R3)  seedRB_pre; MID= runmain R3_dropcol b00 b00x ;;
  R3x) seedRB_pre; MID= runmain R3x_dropcol_bv3_info b00 b00x bv3 ;;
esac
