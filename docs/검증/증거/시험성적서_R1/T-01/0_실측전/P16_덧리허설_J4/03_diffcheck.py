# J-4 §3 template bytes <-> ran step bytes (실측팀). argv: <J-4 md path> <this folder path (OS path)>
# Ran step = <시도>_drv/steps/NN_KEY.sh. Placeholder values are put back (<시도 폴더> · <질의> · <시험회사>),
# then each step is compared byte for byte with the J-4 line. A differing step must be H0 · A1 · H1 and the
# differing middle (after common prefix / suffix) must lie inside the ssh span `ssh -T … root@<주소> '…'`.
import sys, os, glob

J4, OUT = sys.argv[1], sys.argv[2]
PB = "/tmp/claude/s/682724267558/scratchpad/wt94/docs/검증/증거/시험성적서_R1/T-01/0_실측전/P16_덧리허설_J4"
PQ = "/tmp/claude/s/682724267558/scratchpad/wt94/docs/개발문서/06_통합_인수시험/시험성적서_R1_별첨_운영읽기질의.sql"
CO = "리허설시험사"
with open(J4, encoding="utf-8", newline="") as f:
    L = f.read().split("\n")
ln = lambda n: L[n - 1]
T = {"P0a": ln(70), "P0b": ln(71), "P0c": ln(72), "P0d": "\n".join(ln(i) for i in range(73, 77)),
     "H0": ln(85), "A1": ln(93), "BCHK": ln(99), "B00": ln(100), "B01": ln(101),
     "R": ln(109), "K": ln(115), "H1": ln(123), "Z": ln(129)}
T["B02"] = T["B01"].replace("'22,78p'", "'80,136p'").replace("B01 append", "B02 append")   # J-4 :104 list
T["B03"] = T["B01"].replace("'22,78p'", "'138,194p'").replace("B01 append", "B03 append")  # J-4 :104 list
SSH_A1 = "ssh -T -o UserKnownHostsFile=\"<known_hosts 경로>\" -o StrictHostKeyChecking=yes root@<주소> 'mysql --default-character-set=utf8mb4 --skip-reconnect -B -n -v hitpan_backoffice'"
SSH_H = "ssh -T -o UserKnownHostsFile=\"<known_hosts 경로>\" -o StrictHostKeyChecking=yes root@<주소> 'mysql --version; stat -c \"%n|%s|%Y\" -- \"${MYSQL_HISTFILE:-$HOME/.mysql_history}\"'"
SRC = {"R-a": PB + "/src/ra_source.sql", "R-b1": PB + "/src/rb_source.sql", "R-b2": PB + "/src/rb_source.sql",
       "R-c1": PQ, "R-c2": PQ, "R-d": PQ}
out = []; bad = 0; nsteps = 0; nsame = 0; ndiff = 0
for att in ["R-a", "R-b1", "R-b2", "R-c1", "R-c2", "R-d"]:
    for p in sorted(glob.glob(os.path.join(OUT, att + "_drv", "steps", "*.sh"))):
        key = os.path.basename(p)[:-3].split("_", 1)[1]
        with open(p, encoding="utf-8", newline="") as f:
            ran = f.read()
        assert ran.endswith("\n"); ran = ran[:-1]
        back = ran.replace(SRC[att], "<질의>").replace(PB + "/" + att, "<시도 폴더>").replace(CO, "<시험회사>")
        t = T[key]; nsteps += 1
        if back == t:
            nsame += 1; out.append("%s %s same(bytes after placeholder put-back)" % (att, os.path.basename(p))); continue
        ndiff += 1
        i = 0
        while i < min(len(t), len(back)) and t[i] == back[i]: i += 1
        j = 0
        while j < min(len(t), len(back)) - i and t[-1 - j] == back[-1 - j]: j += 1
        span = SSH_A1 if key == "A1" else SSH_H if key in ("H0", "H1") else None
        ok = False
        if span is not None and t.count(span) == 1:
            s0 = t.find(span); s1 = s0 + len(span)
            ok = (i >= s0) and (len(t) - j <= s1)
        if not ok: bad += 1
        out.append("%s %s DIFF inside_ssh_span=%s prefix_same=%d suffix_same=%d" % (att, os.path.basename(p), "yes" if ok else "NO", i, j))
        out.append("    J-4 middle : " + t[i:len(t) - j])
        out.append("    ran middle : " + back[i:len(back) - j])
out.append("steps=%d same=%d diff=%d diff_outside_ssh_span=%d" % (nsteps, nsame, ndiff, bad))
with open(os.path.join(OUT, "04_diff_result.txt"), "w", encoding="utf-8", newline="") as f:
    f.write("\n".join(out) + "\n")
print(out[-1])
