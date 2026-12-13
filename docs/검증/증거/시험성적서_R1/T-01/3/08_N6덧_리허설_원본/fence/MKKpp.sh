cd "<시도 폴더>" || { echo "MASKK=STOP stop=cd"; exit 1; }
K='<PK>'; H='<known_hosts 경로>'; P='<PKG 폴더>'; C='<닫힘 근거>'; O="$P/maskk_$(date +%Y%m%dT%H%M%S)"
[ -n "$K" ] && [ -n "$H" ] && case "$K$H$P$C" in *'<'*|*'>'*) false;; esac || { echo "MASKK=STOP stop=form"; exit 1; }
case "$P" in /[a-z]/*) [ -d "$P" ] || { echo "MASKK=STOP stop=pkg"; exit 1; };; *) echo "MASKK=STOP stop=notabs"; exit 1;; esac
case "$C" in live) ;; orphan0) [ "${PWD##*/}" = opread_try1 ] || { echo "MASKK=STOP stop=basis"; exit 1; };; *) echo "MASKK=STOP stop=basis"; exit 1;; esac
[ -f meta.txt ] && [ "$(grep -c '^start=' meta.txt)" -ge 1 ] || { echo "MASKK=STOP stop=meta"; exit 1; }
s=$(grep -c '^start=' meta.txt); r=$(grep -c '^rc=' meta.txt); a=$(grep -c '^stop_A=' meta.txt); [ "$s" -gt $((r+a)) ] && [ "$C" != orphan0 ] && { echo "MASKK=STOP stop=alive"; exit 1; }
b="${K##*/}"; b="${b##*\\}"; hb="${H##*/}"; hb="${hb##*\\}"; n=0; m=0
for f in input.sql out.txt tail.pid; do [ -f "$f" ] && grep -qF -e "$K" -e "$H" -- "$f" && { echo "MASKK=STOP stop=other f=$f"; exit 1; }; done
for f in meta.txt hist_before.txt err.txt hist_after.txt; do [ -f "$f" ] || continue; k=$(grep -cF -e "$K" -e "$H" -- "$f"); [ "$k" -eq 0 ] && continue; [ -d "$O" ] || mkdir "$O" || { echo "MASKK=STOP stop=mkdir"; exit 1; }; cp -p -- "$f" "$O/$f" || { echo "MASKK=STOP stop=cp"; exit 1; }; K="$K" H="$H" perl -pi -e 's/\Q$ENV{K}\E/[pk]/g; s/\Q$ENV{H}\E/[kh]/g' -- "$f" || { echo "MASKK=STOP stop=perl"; exit 1; }; [ "$(grep -cF -e "$K" -e "$H" -- "$f")" -eq 0 ] || { echo "MASKK=STOP stop=left f=$f"; exit 1; }; sha256sum -- "$O/$f" "$f" >> "$O/maskk.sha"; n=$((n+k)); m=$((m+1)); done
q=0; for f in *; do [ -f "$f" ] || continue; [ -n "$b" ] && grep -qF -- "$b" "$f" && q=$((q+1)); [ -n "$hb" ] && grep -qF -- "$hb" "$f" && q=$((q+1)); sed -E 's/[0-9]ubuntu[0-9]+(\.[0-9]+)+//g' "$f" | grep -qE '(^|[^0-9.])([0-9]{1,3}\.){3}[0-9]{1,3}([^0-9.]|$)' && q=$((q+1)); done
[ "$q" -eq 0 ] || { echo "MASKK=STOP stop=residue q=$q"; exit 1; }
echo "maskk_files=$m maskk_lines=$n closed_basis=$C" >> meta.txt && echo "MASKK=OK files=$m lines=$n"
