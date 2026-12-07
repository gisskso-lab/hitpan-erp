# J-4 #1-덧 step generator (실측팀). argv: <J-4 md path> <this folder path (OS path)>
# Reads J-4 §3 code lines by line number, fills placeholders, replaces only the ssh span of H0 · A1 · H1.
# Writes 00_j4_s3_lines.txt (template bytes) and <attempt>_drv/steps/NN_*.sh (ran bytes, one step per file).
import sys, os

J4, OUT = sys.argv[1], sys.argv[2]
PB = "/tmp/claude/s/682724267558/scratchpad/wt94/docs/검증/증거/시험성적서_R1/T-01/0_실측전/P16_덧리허설_J4"
PQ = "/tmp/claude/s/682724267558/scratchpad/wt94/docs/개발문서/06_통합_인수시험/시험성적서_R1_별첨_운영읽기질의.sql"
CO = "리허설시험사"
CL = '"/c/Program Files/MySQL/MySQL Server 8.4/bin/mysql.exe"'

with open(J4, encoding="utf-8", newline="") as f:
    L = f.read().split("\n")
def ln(n): return L[n - 1]
T = {"P0a": ln(70), "P0b": ln(71), "P0c": ln(72), "P0d": "\n".join(ln(i) for i in range(73, 77)),
     "H0": ln(85), "A1": ln(93), "BCHK": ln(99), "B00": ln(100), "B01": ln(101),
     "R": ln(109), "K": ln(115), "H1": ln(123), "Z": ln(129)}
LINES = {"P0a": "70", "P0b": "71", "P0c": "72", "P0d": "73-76", "H0": "85", "A1": "93", "BCHK": "99",
         "B00": "100", "B01": "101", "R": "109", "K": "115", "H1": "123", "Z": "129"}
with open(os.path.join(OUT, "00_j4_s3_lines.txt"), "w", encoding="utf-8", newline="") as f:
    for k, v in T.items():
        f.write("## " + k + " J-4 :" + LINES[k] + "\n" + v + "\n")

SSH_A1 = "ssh -T -o UserKnownHostsFile=\"<known_hosts 경로>\" -o StrictHostKeyChecking=yes root@<주소> 'mysql --default-character-set=utf8mb4 --skip-reconnect -B -n -v hitpan_backoffice'"
SSH_H = "ssh -T -o UserKnownHostsFile=\"<known_hosts 경로>\" -o StrictHostKeyChecking=yes root@<주소> 'mysql --version; stat -c \"%n|%s|%Y\" -- \"${MYSQL_HISTFILE:-$HOME/.mysql_history}\"'"
assert T["A1"].count(SSH_A1) == 1 and T["H0"].count(SSH_H) == 1 and T["H1"].count(SSH_H) == 1
LOC_A1 = CL + " --host=127.0.0.1 --port=3306 --user=hitpan --default-character-set=utf8mb4 --skip-reconnect -B -n -v information_schema"
LOC_A1_NODB = CL + " --host=127.0.0.1 --port=3306 --user=hitpan --default-character-set=utf8mb4 --skip-reconnect -B -n -v"
def LOC_H(home): return "HOME=\"" + home + "\" sh -c '" + CL + " --version; stat -c \"%n|%s|%Y\" -- \"${MYSQL_HISTFILE:-$HOME/.mysql_history}\"'"

RANGES = {"B02": "80,136", "B03": "138,194"}  # J-4 §3 B02 ~ B11 list (B01 form · range and name only)

def fill(s, att, q):
    return s.replace("<시도 폴더>", PB + "/" + att).replace("<질의>", q).replace("<시험회사>", CO)

def step(key, att, q, home=None, nodb=False):
    if key in ("B02", "B03"):
        s = T["B01"].replace("'22,78p'", "'" + RANGES[key] + "p'").replace("B01 append", key + " append")
    else:
        s = T[key]
    if key == "A1":
        s = s.replace(SSH_A1, LOC_A1_NODB if nodb else LOC_A1)
    if key in ("H0", "H1"):
        s = s.replace(SSH_H, LOC_H(PB + "/" + home))
    return fill(s, att, q)

P0 = ["P0a", "P0b", "P0c", "P0d"]
PLAN = {
    "R-a":  (PB + "/src/ra_source.sql", "R-a_home", False, P0 + ["H0", "A1", "BCHK", "B00", "BCHK", "R", "B01", "BCHK", "B02", "BCHK", "B03", "BCHK", "K", "H1", "Z"]),
    "R-b1": (PB + "/src/rb_source.sql", "R-b1_home", False, P0 + ["H0", "A1", "BCHK", "B01", "BCHK", "B02", "K", "H1", "Z"]),
    "R-b2": (PB + "/src/rb_source.sql", "R-b2_home", True, P0 + ["H0", "A1", "BCHK", "B01", "BCHK", "B02", "K", "H1", "Z"]),
    "R-c1": (PQ, "R-c1_home", False, P0 + ["H0", "H1", "Z"]),
    "R-c2": (PQ, "R-c2_home", False, P0 + ["H0", "H1", "Z"]),
    "R-d":  (PQ, None, False, P0 + ["B00", "R", "Z"]),
}
for att, (q, home, nodb, keys) in PLAN.items():
    d = os.path.join(OUT, att + "_drv", "steps")
    os.makedirs(d)
    for i, k in enumerate(keys):
        with open(os.path.join(d, "%02d_%s.sh" % (i, k)), "w", encoding="utf-8", newline="") as f:
            f.write(step(k, att, q, home, nodb) + "\n")
print("ok")
