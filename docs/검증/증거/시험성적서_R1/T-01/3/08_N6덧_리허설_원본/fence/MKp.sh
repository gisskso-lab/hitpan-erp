cd "<시도 폴더>" || { echo "MASK=STOP stop=cd"; exit 1; }
A='<주소>'; U='<계정>'; P='<PKG 폴더>'; O="$P/mask_$(date +%Y%m%dT%H%M%S)"
[ -n "$A" ] && [ -n "$U" ] && case "$A$U$P" in *'<'*|*'>'*) false;; esac || { echo "MASK=STOP stop=form"; exit 1; }
case "$P" in /[a-z]/*) [ -d "$P" ] || { echo "MASK=STOP stop=pkg"; exit 1; };; *) echo "MASK=STOP stop=notabs"; exit 1;; esac
[ -f meta.txt ] && [ "$(grep -c '^start=' meta.txt)" -ge 1 ] || { echo "MASK=STOP stop=meta"; exit 1; }
s=$(grep -c '^start=' meta.txt); r=$(grep -c '^rc=' meta.txt); a=$(grep -c '^stop_A=' meta.txt); n=0; m=0
for f in input.sql out.txt meta.txt; do [ -f "$f" ] && grep -qF -- "$A" "$f" && { echo "MASK=STOP stop=other f=$f"; exit 1; }; done
for f in hist_before.txt err.txt hist_after.txt; do [ -f "$f" ] || continue; k=$(grep -cF -- "$A" "$f"); [ "$k" -eq 0 ] && continue; [ "$f" = err.txt ] && [ "$s" -gt $((r+a)) ] && { echo "MASK=STOP stop=alive"; exit 1; }; [ -d "$O" ] || mkdir "$O" || { echo "MASK=STOP stop=mkdir"; exit 1; }; cp -p -- "$f" "$O/$f" || { echo "MASK=STOP stop=cp"; exit 1; }; A="$A" U="$U" perl -pi -e 's/\Q$ENV{U}\E\@\Q$ENV{A}\E/[acct]\@[addr]/g; s/\Q$ENV{A}\E/[addr]/g' -- "$f" || { echo "MASK=STOP stop=perl"; exit 1; }; [ "$(grep -cF -- "$A" "$f")" -eq 0 ] || { echo "MASK=STOP stop=left f=$f"; exit 1; }; sha256sum -- "$O/$f" "$f" >> "$O/mask.sha"; n=$((n+k)); m=$((m+1)); done
echo "mask_files=$m mask_lines=$n" >> meta.txt && echo "MASK=OK files=$m lines=$n"
