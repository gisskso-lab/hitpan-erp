# P13 고침 1 재검토 — 알려진 COUNT 정답 대조(검증팀 · 2026-12-05)
# 하위 명령:
#   seed    <tool.ps1>                      p13_cnt 에 표마다 서로 다른 줄 수를 심는다(시험 서버 3398 만)
#   run     <tool.ps1> <work_dir>           도구 사본(자격 자리 한 줄만 바꿈)을 p13_cnt 에 돌린다 · 계정은 실행 때 무작위로 만들고 끝에 지움
#   compare <tool_out.txt> <result.tsv> [--perturb]
#           도구 출력의 숫자 줄을 줄마다, 검증팀이 따로 쓴 SQL(도구 SQL 과 다른 꼴)로 mariadb.exe 클라이언트가 센 값과 대조
#           --perturb = 정답 하나를 일부러 +1 (비교 스크립트가 빨강을 내는지 보는 되돌림)
# 관리 계정 이름은 환경 변수 P13V_ADMIN 에서 읽는다(파일에 계정 글 0) · 포트 3306 이면 멈춘다.
import os, sys, re, random, subprocess, secrets, hashlib

MDB = r'C:\Program Files\MariaDB 11.4\bin\mariadb.exe'
PS = os.path.join(os.environ.get('SystemRoot', r'C:\Windows'), r'System32\WindowsPowerShell\v1.0\powershell.exe')
PORT = 3398
DB = 'p13_cnt'
assert PORT != 3306
CONF_LINE = b"$ConfPath = 'C:\\Program Files\\HitPan\\db.conf'"


def q(sql, db=DB, ok_fail=False):
    a = [MDB] + (['--force'] if ok_fail else []) + ['-h127.0.0.1', '-P%d' % PORT, '-u' + os.environ['P13V_ADMIN'], '--batch', '--skip-column-names', db]
    p = subprocess.run(a, input=sql.encode('utf-8'), stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    err = '\n'.join(l for l in p.stderr.decode('utf-8', 'replace').splitlines() if 'ssl-verify-server-cert' not in l)
    if p.returncode != 0 and not ok_fail:
        raise SystemExit('mariadb error: ' + err[:300])
    return [l.split('\t') for l in p.stdout.decode('utf-8').splitlines()], err


def tool_lists(tool):
    t = open(tool, encoding='utf-8-sig').read()
    b88 = re.findall(r"'([a-z_0-9]+)'", t[t.index('$Business88 = @('):t.index('# ⑵ 뼈대 5')])
    sk5 = re.findall(r"'([a-z_0-9]+)'", t[t.index('$Skeleton5 = @('):t.index(')', t.index('$Skeleton5 = @('))])
    return b88, sk5


CHECK_TABLES = ['local_company', 'local_subscription', 'users', 'user_sessions', 'partners', 'user_terms_consent',
                'local_update_status', 'local_update_apply_status']


def seed(tool):
    b88, sk5 = tool_lists(tool)
    assert len(b88) == 88 and len(sk5) == 5, (len(b88), len(sk5))
    tables = []
    for t in CHECK_TABLES + b88 + sk5:
        if t not in tables:
            tables.append(t)
    rnd = random.Random(20261205)
    vals = list(range(len(tables)))
    rnd.shuffle(vals)
    target = dict(zip(tables, vals))
    # local_company 는 partners 대조용으로 2 줄 이상
    if target['local_company'] < 2:
        other = [t for t in tables if target[t] == 5][0]
        target[other], target['local_company'] = target['local_company'], 5
    # NULL 줄을 심을 수 있게 p13_cnt 에서만 다섯 칸을 NULL 허용으로 바꾼다(출하 DDL = NOT NULL · 대조 목적만)
    q("ALTER TABLE user_terms_consent MODIFY terms_version varchar(20) NULL, MODIFY client_ip varchar(45) NULL, MODIFY agreed_at datetime(3) NULL;"
      "ALTER TABLE local_update_status MODIFY latest_version varchar(20) NULL;"
      "ALTER TABLE local_update_apply_status MODIFY applied_version varchar(20) NULL;")
    cols, _ = q("SELECT table_name,column_name,data_type,is_nullable,IFNULL(column_default,'<none>'),extra,column_type,IFNULL(character_maximum_length,0) "
                "FROM information_schema.columns WHERE table_schema='%s' ORDER BY table_name, ordinal_position" % DB)
    uniq, _ = q("SELECT table_name,column_name FROM information_schema.statistics WHERE table_schema='%s' AND non_unique=0" % DB)
    ucols = set((a, b) for a, b in uniq)
    bycol = {}
    for r in cols:
        bycol.setdefault(r[0], []).append(r)
    lc_ids = ['p13t-lc-%d' % i for i in range(target['local_company'])]

    def special(t, c, i):
        if t == 'local_company' and c == 'tenant_id': return lc_ids[i]
        if t == 'users' and c == 'is_parent': return 1 if i % 3 == 0 else 0
        if t == 'partners' and c == 'tenant_id': return lc_ids[i % len(lc_ids)] if i % 2 == 0 else 'p13t-other-%d' % i
        if t == 'user_terms_consent':
            if c == 'agree_service': return 0 if i % 4 == 1 else 1
            if c == 'agree_privacy': return 0 if i % 5 == 2 else 1
            if c == 'agree_subscription': return 1
            if c == 'agree_data_ownership': return 0 if i % 7 == 3 else 1
            if c == 'terms_version': return [None, '', 'v1'][i % 3]
            if c == 'client_ip': return [None, '', '10.0.0.1', '10.0.0.2'][i % 4]
            if c == 'agreed_at': return None if i % 5 == 0 else '2026-12-01 00:00:00'
        if t == 'local_update_status' and c == 'latest_version': return ['1.3.69', '1.3.68', None, '1.3.690'][i % 4]
        if t == 'local_update_apply_status' and c == 'applied_version':   # 유일 키 칸 — NULL 만 겹칠 수 있음
            return '1.3.69' if i == 0 else ('' if i == 2 else (None if i % 3 == 1 else '1.3.%d' % (70 + i)))
        if t == 'journal_lines' and c == 'debit_amount': return i + 1
        if t == 'journal_lines' and c == 'credit_amount': return 0
        return KeyError

    def gen(r, i):
        t, c, dt, nul, dflt, extra, ctype, mlen = r
        s = special(t, c, i)
        if s is not KeyError: return s
        if 'auto_increment' in extra or 'GENERATED' in extra.upper(): return KeyError
        need = (t, c) in ucols or (nul == 'NO' and dflt == '<none>')
        if not need: return KeyError
        if dt in ('tinyint', 'smallint', 'mediumint', 'int', 'bigint', 'decimal', 'float', 'double'): return i + 1
        if dt in ('date',): return '2026-01-01'
        if dt in ('datetime', 'timestamp'): return '2026-01-01 00:00:00'
        if dt == 'time': return '00:00:00'
        if dt == 'year': return 2026
        if dt in ('enum', 'set'): return re.findall(r"'([^']*)'", ctype)[0]
        if dt in ('json', 'longtext') and 'json' in ctype.lower(): return '{}'
        if dt == 'bit': return 1
        if dt == 'uuid': return '00000000-0000-0000-0000-%012d' % (i + 1)
        m = int(mlen or 0)
        if m == 36: return '00000000-0000-4000-8000-%012d' % (i + 1)   # UUID 꼴(partner_special_prices 트리거가 UUID() 와 IF 로 섞어 UUID 꼴 아니면 NULL 로 바꿈)
        v = 'k%d' % i
        return v[:m] if m else v

    def lit(v):
        if v is None: return 'NULL'
        if isinstance(v, int): return str(v)
        return "'" + str(v).replace("'", "''") + "'"

    sql = ["SET SESSION sql_mode=''; SET FOREIGN_KEY_CHECKS=0;"]
    for t in tables:
        n = target[t]
        if n == 0: continue
        cl = bycol[t]
        rows, names = [], None
        for i in range(n):
            pairs = [(r[1], gen(r, i)) for r in cl]
            pairs = [(a, b) for a, b in pairs if b is not KeyError]
            names = [a for a, _ in pairs]
            rows.append('(' + ','.join(lit(b) for _, b in pairs) + ')')
        sql.append('INSERT INTO `%s` (%s) VALUES %s;' % (t, ','.join('`%s`' % x for x in names), ','.join(rows)))
    _, err = q('\n'.join(sql), ok_fail=True)
    print('seed errors:', [l[:160] for l in err.splitlines() if l.startswith('ERROR')] or '(none)')
    got = {}
    for t in tables:
        got[t] = int(q('SELECT COUNT(*) FROM `%s`' % t)[0][0][0])
    bad = [t for t in tables if got[t] != target[t]]
    print('tables', len(tables), 'target==got', len(tables) - len(bad), 'differ', bad)
    print('distinct counts', len(set(got.values())))


def run(tool, work):
    os.makedirs(work, exist_ok=True)
    conf = os.path.join(work, 'db.conf')
    data = open(tool, 'rb').read()
    assert data.count(CONF_LINE) == 1
    cp = os.path.join(work, 'probe_copy.ps1')
    open(cp, 'wb').write(data.replace(CONF_LINE, b"$ConfPath = '" + conf.encode('utf-8') + b"'", 1))
    u, pw = 'p13v_' + secrets.token_hex(4), secrets.token_hex(16)
    q("CREATE USER '%s'@'localhost' IDENTI" "FIED BY '%s'; GRANT SELECT ON %s.* TO '%s'@'localhost';" % (u, pw, DB, u))
    try:
        with open(conf, 'w', encoding='utf-8', newline='\n') as f:
            f.write('DB_HOST=127.0.0.1\nDB_PORT=%d\nDB_NAME=%s\nDB_US' 'ER=%s\nDB_PASS' 'WORD=%s\nJWT_SEC' 'RET=%s\n' % (PORT, DB, u, pw, secrets.token_hex(8)))
        od = os.path.join(work, 'out')
        os.makedirs(od, exist_ok=True)
        p = subprocess.run([PS, '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', cp, '-OutDir', od, '-Point', 'L1'],
                           stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=300)
        print('tool exit', p.returncode, 'stdout', p.stdout.decode('mbcs', 'replace').strip(), 'stderr_len', len(p.stderr))
        out = open(os.path.join(od, '로컬DB_L1.txt'), encoding='utf-8-sig').read()
        print('leak user', out.count(u), 'leak pw', out.count(pw))
    finally:
        if os.path.exists(conf): os.remove(conf)
        q("DROP USER '%s'@'localhost';" % u)
        print('conf removed, user dropped')


# 검증팀이 따로 쓴 SQL — 도구 SQL(COUNT(*) · WHERE · IN) 과 일부러 다른 꼴(SUM · COUNT(칸) · JOIN)
ONE = "SELECT COALESCE(SUM(1),0) FROM `%s`"
MINE = {
    'local_company · 줄 수': ONE % 'local_company',
    'local_subscription · 줄 수': ONE % 'local_subscription',
    'users · 줄 수': ONE % 'users',
    'users · is_parent=1 줄 수': "SELECT COALESCE(SUM(is_parent=1),0) FROM users",
    'user_sessions · 줄 수': ONE % 'user_sessions',
    'partners · 줄 수': ONE % 'partners',
    'partners · tenant_id 가 local_company 의 tenant_id 와 같은 줄 수':
        "SELECT COUNT(p.tenant_id) FROM partners p JOIN (SELECT DISTINCT tenant_id FROM local_company) l ON l.tenant_id = p.tenant_id",
    'user_terms_consent · 줄 수': ONE % 'user_terms_consent',
    'user_terms_consent · agree_service · agree_privacy · agree_subscription · agree_data_ownership 모두 1 인 줄 수':
        "SELECT COALESCE(SUM(agree_service=1 AND agree_privacy=1 AND agree_subscription=1 AND agree_data_ownership=1),0) FROM user_terms_consent",
    'user_terms_consent · terms_version IS NOT NULL 줄 수': "SELECT COUNT(terms_version) FROM user_terms_consent",
    'user_terms_consent · terms_version 빈 글 아님 줄 수': "SELECT COALESCE(SUM(CHAR_LENGTH(terms_version) > 0),0) FROM user_terms_consent",
    'user_terms_consent · agreed_at IS NOT NULL 줄 수': "SELECT COUNT(agreed_at) FROM user_terms_consent",
    'user_terms_consent · client_ip IS NOT NULL 줄 수': "SELECT COUNT(client_ip) FROM user_terms_consent",
    'user_terms_consent · client_ip 빈 글 아님 줄 수': "SELECT COALESCE(SUM(CHAR_LENGTH(client_ip) > 0),0) FROM user_terms_consent",
    'local_update_status · 줄 수': ONE % 'local_update_status',
    'local_update_status · latest_version = 1.3.69 줄 수': "SELECT COALESCE(SUM(latest_version='1.3.69'),0) FROM local_update_status",
    'local_update_apply_status · 줄 수': ONE % 'local_update_apply_status',
    'local_update_apply_status · applied_version = 1.3.69 줄 수': "SELECT COALESCE(SUM(applied_version='1.3.69'),0) FROM local_update_apply_status",
}


def compare(out_file, tsv, perturb):
    lines = open(out_file, encoding='utf-8-sig').read().splitlines()
    rows = [('kind', 'label', 'tool_value', 'direct_value', 'match')]
    first = True
    b88 = []
    for ln in lines[1:-1]:
        m = re.match(r'^\[걸음 11 업무 표 88\] ([a-z_0-9]+) · 줄 수 = (.*)$', ln)
        m2 = re.match(r'^\[뼈대 5 · 판정 안 씀\] ([a-z_0-9]+) · 줄 수 = (.*)$', ln)
        ms = re.match(r'^\[걸음 11 업무 표 88\] 표 수 = (.*)$', ln)
        mc = re.match(r'^\[([^\]]+)\] (.+) = ([^=]*)$', ln)
        if m or m2:
            mm = m or m2
            t, tv = mm.group(1), mm.group(2)
            dv = q(ONE % t)[0][0][0]
            if m: b88.append((t, int(dv)))
            kind = 'business88' if m else 'skeleton5'
            label = t
        elif ms:
            zero = sum(1 for _, v in b88 if v == 0)
            dv = '%d · 읽은 표 = %d · 0 줄 표 = %d · 칸 없음 표 = 0 · 못 읽음 표 = 0 · 88 표 모두 0 = %s' % (
                len(b88), len(b88), zero, '참' if zero == len(b88) else '거짓')
            tv, kind, label = ms.group(1), 'summary88', '표 수 …'
        elif mc and mc.group(2) in MINE:
            label, tv = mc.group(2), mc.group(3)
            dv = q(MINE[label])[0][0][0]
            kind = 'check'
        else:
            rows.append(('UNMAPPED', ln, '', '', 'NO'))
            continue
        if perturb and first and kind == 'check':
            dv = str(int(dv) + 1)   # 일부러 틀린 정답 하나
            first = False
        rows.append((kind, label, tv, dv, 'YES' if tv == dv else 'NO'))
    n = len(rows) - 1
    ok = sum(1 for r in rows[1:] if r[4] == 'YES')
    with open(tsv, 'w', encoding='utf-8-sig', newline='\n') as f:
        for r in rows: f.write('\t'.join(r) + '\n')
        f.write('# lines %d · match %d · mismatch %d · tool last line = %s · perturb = %s\n' % (n, ok, n - ok, lines[-1], perturb))
    print('lines', n, 'match', ok, 'mismatch', n - ok, 'last', lines[-1].encode('unicode_escape').decode())
    sys.exit(0 if n == ok and n > 0 else 1)


if __name__ == '__main__':
    cmd = sys.argv[1]
    if cmd == 'seed': seed(sys.argv[2])
    elif cmd == 'run': run(sys.argv[2], sys.argv[3])
    elif cmd == 'compare': compare(sys.argv[2], sys.argv[3], '--perturb' in sys.argv)
