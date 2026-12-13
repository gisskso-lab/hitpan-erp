#!/usr/bin/env bash
# N6-dot rehearsal case runner (scratch only, made-up values, no ops, no real key/address)
# usage: mkcase.sh <kk|mp> <case> <template file name> <C value or -> [folder name]
R=/c/r1n6d
kind=$1; case_=$2; T=$3; CV=$4; FN=${5:-opread_try2}
KV=$R/fake_none/[fakekeyname]; HV=$R/fake_none/[fakehkname]
AV=192.0.2.10; UV=rehacct
case "$case_" in C9_*) HV=$R/fake_none/known_hosts ;; esac
if [ "$kind" = kk ]; then B=$R/mk; else B=$R/mkp; fi
CD=$B/c/$case_
# earlier attempt folders are never deleted: move aside as _badN
if [ -e "$CD" ]; then i=1; while [ -e "${CD}_bad$i" ]; do i=$((i+1)); done; mv "$CD" "${CD}_bad$i"; fi
D=$CD/$FN; P=$CD/pkg
mkdir -p "$D" "$P"
printf 'SELECT 1;\n' > "$D/input.sql"
printf 'x\t1\n' > "$D/out.txt"
if [ "$kind" = kk ]; then
  printf 'start=20261214T000000\nrc=0\n' > "$D/meta.txt"
  case "$case_" in
    C1_keypath_out*)   printf 'ssh -i %s\n' "$KV" >> "$D/out.txt" ;;
    C1b_keypath_meta*) printf 'pk_path=%s\nkh_path=%s\n' "$KV" "$HV" >> "$D/meta.txt" ;;
    C2_ipv4*)          printf 'host 192.0.2.10 port 22\n' > "$D/err.txt" ;;
    C3_keyname*)       printf '[fakekeyname]\n' > "$D/err.txt" ;;
    C4_hostfile*)      printf '[fakehkname]\n' > "$D/err.txt" ;;
    C5_masked*)        printf 'pk_path=[pk]\nkh_path=[kh]\n' >> "$D/meta.txt" ;;
    C6_distro*)        printf 'server_version=8.0.40-0ubuntu0.22.04.1\n' > "$D/hist_before.txt" ;;
    C7_stopA*)         printf 'start=20261214T000000\nstop_A=1\n' > "$D/meta.txt" ;;
    C8_*)              : ;;
    C9_knownhosts*)    printf "Warning: Permanently added 'reh.example.invalid' (ED25519) to the list of known hosts.\nFailed to add the host to the list of known hosts (%s).\n" "$HV" > "$D/err.txt" ;;
    C10_nometa*)       rm -f "$D/meta.txt" ;;
    C10b_start0*)      printf 'rc=0\n' > "$D/meta.txt" ;;
    A1_tail2204*)      printf 'mysql  Ver 8.0.40-0ubuntu0.22.04.1 for Linux on x86_64 ((Ubuntu))\n' > "$D/hist_before.txt" ;;
    A2_tail2404*)      printf 'mysql  Ver 8.0.44-0ubuntu0.24.04.1 for Linux on x86_64 ((Ubuntu))\n' > "$D/hist_before.txt" ;;
    A3_tailboth*)      printf 'mysql  Ver 8.0.40-0ubuntu0.22.04.1 for Linux on x86_64 ((Ubuntu))\nserver_version=8.0.44-0ubuntu0.24.04.1\n' > "$D/hist_before.txt" ;;
    B1_ip_alone*)      printf '192.0.2.10\n' > "$D/err.txt" ;;
    B2_ip_h*)          printf 'mysql -h192.0.2.10 -B\n' > "$D/err.txt" ;;
    B3_ip_bracket*)    printf 'host key for [192.0.2.10] changed\n' > "$D/err.txt" ;;
    B4_ip_port*)       printf 'kex_exchange_identification: 192.0.2.10:22\n' > "$D/err.txt" ;;
    B5_ip_connecting*) printf 'debug1: Connecting to 192.0.2.10 port 22.\n' > "$D/err.txt" ;;
    E1_tail_ip*)       printf 'mysql  Ver 8.0.40-0ubuntu0.22.04.1 for Linux on x86_64 ((Ubuntu)) 192.0.2.10\n' > "$D/hist_before.txt" ;;
    E2_glue_after*)    printf 'server_version=8.0.40-0ubuntu0.22.04.1192.0.2.10\n' > "$D/hist_before.txt" ;;
    E3_glue_before*)   printf 'server_version=192.0.2.100ubuntu0.22.04.1\n' > "$D/hist_before.txt" ;;
  esac
  S=$CD/run.sh
  DIR="$D" KK="$KV" HH="$HV" PP="$P" CC="$CV" perl -pe 's/<시도 폴더>/$ENV{DIR}/g; s/<PK>/$ENV{KK}/g; s/<known_hosts 경로>/$ENV{HH}/g; s/<PKG 폴더>/$ENV{PP}/g; s/<닫힘 근거>/$ENV{CC}/g' "$B/$T" > "$S"
  ph=$(grep -o -e '<시도 폴더>' -e '<PK>' -e '<known_hosts 경로>' -e '<PKG 폴더>' -e '<닫힘 근거>' "$S" | wc -l)
else
  EA='ssh: connect to host 192.0.2.10 port 22: Connection timed out'
  EB='rehacct@192.0.2.10: Permission denied (publickey).'
  case "$case_" in
    M1_normal*)  printf 'start=20261214T000000\nrc=0 end=20261214T000100\n' > "$D/meta.txt"; printf '%s\n' "$EA" > "$D/err.txt" ;;
    M2_nometa*)  printf '%s\n' "$EA" > "$D/err.txt" ;;
    M3_start0*)  printf 'rc=0 end=20261214T000100\n' > "$D/meta.txt"; printf '%s\n' "$EA" > "$D/err.txt" ;;
    M4_stopA*)   printf 'start=20261214T000000\nstop_A=20261214T000200\n' > "$D/meta.txt"; printf '%s\n' "$EB" > "$D/err.txt" ;;
    M5_alive*)   printf 'start=20261214T000000\n' > "$D/meta.txt"; printf '%s\n' "$EB" > "$D/err.txt" ;;
  esac
  S=$CD/run.sh
  DIR="$D" AA="$AV" UU="$UV" PP="$P" perl -pe 's/<시도 폴더>/$ENV{DIR}/g; s/<주소>/$ENV{AA}/g; s/<계정>/$ENV{UU}/g; s/<PKG 폴더>/$ENV{PP}/g' "$B/$T" > "$S"
  ph=$(grep -o -e '<시도 폴더>' -e '<주소>' -e '<계정>' -e '<PKG 폴더>' "$S" | wc -l)
fi
lt=$(grep -c '<' "$S")
fsha=$(sha256sum < "$S" | cut -c1-64)
meta_before=$([ -f "$D/meta.txt" ] && echo 1 || echo 0)
out=$(bash "$S" 2>"$CD/stderr.txt"); rc=$?
meta_after=$([ -f "$D/meta.txt" ] && echo 1 || echo 0)
od=$(ls -d "$P"/mask*_* 2>/dev/null | wc -l)
if [ "$kind" = kk ]; then left=$(grep -rlF -e "$KV" -e "$HV" "$D" | wc -l); else left=$(grep -rlF -- "$AV" "$D" | wc -l); fi
echo "$case_ tmpl=$T C=$CV folder=$FN rc=$rc out=[$out] stderr_bytes=$(wc -c < "$CD/stderr.txt") meta_before=$meta_before meta_after=$meta_after orig_dirs=$od files_with_value_left=$left ph_tokens_left=$ph lines_with_lt=$lt filled_sha=$fsha"
