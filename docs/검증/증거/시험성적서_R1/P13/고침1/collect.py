# 증거 모음 · 가림 · 민감값 점검 · SHA256SUMS (검증팀 · 2026-12-05)
import os, sys, shutil, hashlib, re

S = sys.argv[1]           # scratchpad 뿌리
E = sys.argv[2]           # 증거 뿌리 …/시험성적서_R1/P13
FIX, PRE = os.path.join(E, '고침1'), os.path.join(E, '고침전')
USERNAME = os.environ['P13V_MASK1']     # 가릴 글(파일에 적지 않음)
PCNAME = os.environ['P13V_MASK2']
DENY_NAMES = {'db.conf', 'probe_copy.ps1', 'probe_new.ps1', 'probe_old.ps1', '20261204_r1_localdb_probe.ps1', '20261205_r1_localdb_probe_control.ps1'}
ALLOW = re.compile(r'(로컬DB_L[1-4]\.txt|대조군_결과\.txt|.*\.tsv|.*\.py|.*_stdout\.txt)$')


def copy_tree(src, dst):
    n = 0
    for root, _, files in os.walk(src):
        for f in files:
            if f in DENY_NAMES or not ALLOW.match(f):
                continue
            rel = os.path.relpath(os.path.join(root, f), src)
            d = os.path.join(dst, rel)
            os.makedirs(os.path.dirname(d), exist_ok=True)
            shutil.copyfile(os.path.join(root, f), d)
            n += 1
    return n


def copy_file(src, dst):
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    shutil.copyfile(src, dst)


def oem_to_utf8(src, dst):
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    t = open(src, 'rb').read().decode('cp949', 'replace')
    open(dst, 'w', encoding='utf-8-sig', newline='\n').write(t.replace('\r\n', '\n'))


V2 = os.path.join(S, 'p13v2')
cnt = {}
cnt['대조군'] = copy_tree(os.path.join(V2, 'ctlA'), os.path.join(FIX, '대조군_AE'))
oem_to_utf8(os.path.join(V2, 'ctlA.stdout'), os.path.join(FIX, '대조군_AE', '러너_stdout.txt'))
for m in ('mutA_stderr_user', 'mutB_error_pw', 'mutC_cmdlet_pw'):
    cnt[m] = copy_tree(os.path.join(V2, m, 'run'), os.path.join(FIX, '되돌림', m))
    oem_to_utf8(os.path.join(V2, m + '.stdout'), os.path.join(FIX, '되돌림', m, '러너_stdout.txt'))
copy_file(os.path.join(V2, 'mkmut.py'), os.path.join(FIX, '되돌림', 'mkmut.py'))
cnt['가짜서버'] = copy_tree(os.path.join(V2, 'fake'), os.path.join(FIX, '가짜서버'))
copy_file(os.path.join(V2, 'fake_server_v.py'), os.path.join(FIX, '가짜서버', 'fake_server_v.py'))
copy_file(os.path.join(V2, 'fake_result.tsv'), os.path.join(FIX, '가짜서버', 'fake_result.tsv'))
copy_file(os.path.join(V2, 'count_truth.py'), os.path.join(FIX, '정답대조', 'count_truth.py'))
copy_file(os.path.join(V2, 'cnt_compare.tsv'), os.path.join(FIX, '정답대조', 'cnt_compare.tsv'))
copy_file(os.path.join(V2, 'cnt_compare_perturb.tsv'), os.path.join(FIX, '정답대조', 'cnt_compare_perturb.tsv'))
copy_file(os.path.join(V2, 'cnt', 'out', '로컬DB_L1.txt'), os.path.join(FIX, '정답대조', '도구출력_로컬DB_L1.txt'))
copy_file(os.path.join(V2, 'collect.py'), os.path.join(FIX, 'collect.py'))
cnt['고침전_ctl1'] = copy_tree(os.path.join(S, 'p13run', 'ctl1'), os.path.join(PRE, '개발팀_ctl1'))
cnt['고침전_ctl2'] = copy_tree(os.path.join(S, 'p13run', 'ctl2'), os.path.join(PRE, '개발팀_ctl2'))
cnt['고침전_v_run1'] = copy_tree(os.path.join(S, 'p13v', 'run1'), os.path.join(PRE, '검증팀_run1'))
for m in ('mutA_stderr_user', 'mutB_error_pw', 'mutC_cmdlet_pw'):
    cnt['고침전_v_' + m] = copy_tree(os.path.join(S, 'p13v', m, 'run'), os.path.join(PRE, '검증팀_되돌림', m))
print('copied', cnt)

# 가림 + 민감값 점검
NEEDLES = ['p13' + '_canary', 'P13-CAN' + 'ARY', 'p13' + '_planted', 'P13-PLAN' + 'TED', 'P13-DE' + 'COY', 'P13-ROW' + 'VALUE',
           'Hitpan' + '2025', 'Admin' + '1234', 'test' + '1234', 'IDENTIFIED' + ' BY', 'DB_PASSWORD' + '=', 'DB_USER' + '=',
           'JWT_SECRET' + '=', '-u' + 'root', "'" + 'root' + "'", USERNAME, PCNAME]
masked, hits, big = {}, {}, []
for base in (FIX, PRE):
    for root, _, files in os.walk(base):
        for f in files:
            p = os.path.join(root, f)
            if f == 'SHA256SUMS.txt':
                continue
            b = open(p, 'rb').read()
            if len(b) > 10 * 1024 * 1024:
                big.append(p)
            try:
                t = b.decode('utf-8')
            except UnicodeDecodeError:
                t = None
            if t is not None:
                k = t.count(USERNAME) + t.count(PCNAME)
                if k:
                    t = t.replace(USERNAME, '<사용자>').replace(PCNAME, '<PC>')
                    open(p, 'wb').write(t.encode('utf-8'))
                    masked[os.path.relpath(p, E)] = k
                for nd in NEEDLES:
                    c = t.count(nd)
                    if c and nd not in ('IDENTIFIED' + ' BY', 'DB_PASSWORD' + '=', 'DB_USER' + '=', 'JWT_SECRET' + '='):
                        hits.setdefault(os.path.relpath(p, E), {})['needle#%d' % NEEDLES.index(nd)] = c
                    elif c:
                        hits.setdefault(os.path.relpath(p, E), {})['shape#%d' % NEEDLES.index(nd)] = c
print('masked', masked)
print('hits', hits)
print('over10MB', big)

for base in (FIX, PRE):
    lines = []
    for root, _, files in os.walk(base):
        for f in sorted(files):
            if f == 'SHA256SUMS.txt':
                continue
            p = os.path.join(root, f)
            lines.append('%s  %s' % (hashlib.sha256(open(p, 'rb').read()).hexdigest(), os.path.relpath(p, base).replace('\\', '/')))
    open(os.path.join(base, 'SHA256SUMS.txt'), 'w', encoding='utf-8', newline='\n').write('\n'.join(sorted(lines, key=lambda x: x[66:])) + '\n')
    print(base[-6:], 'sha lines', len(lines))
