cd "/tmp/claude/s/682724267558/scratchpad/wt94/docs/검증/증거/시험성적서_R1/T-01/0_실측전/P16_덧리허설_J4/R-b2" && cat > meta.txt <<'EOF'
cmd=sh -c 'echo $$ > tail.pid; exec tail -n +1 -f input.sql' | ssh -T -o UserKnownHostsFile="<known_hosts 경로>" -o StrictHostKeyChecking=yes root@<주소> 'mysql --default-character-set=utf8mb4 --skip-reconnect -B -n -v hitpan_backoffice' > out.txt 2> err.txt
query_sha256=2d9a45c0d5557110fa9ab1e8a905088f66c3f5613a35ad2c1bb24e4e5f61fc50
EOF
