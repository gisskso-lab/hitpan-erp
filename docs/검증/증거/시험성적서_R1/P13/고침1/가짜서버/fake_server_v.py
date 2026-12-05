# P13 고침 1 재검토 — 검증팀 독립 가짜 MariaDB 서버 (개발팀 fake_server_check.py 를 쓰지 않고 새로 씀)
# 사용: py -I fake_server_v.py <new_tool.ps1> <old_tool.ps1> <work_dir> <result_tsv>
# - 127.0.0.1 임의 포트에만 붙는다(3306 아님). 자격 글자는 실행 때 무작위로 만든다(파일에 자격 글 0).
# - 도구 사본 = 자격 파일 자리 한 줄만 바꾼 것(줄 수 1 을 센다).
import os, sys, socket, struct, threading, subprocess, secrets, hashlib

CONF_LINE = b"$ConfPath = 'C:\\Program Files\\HitPan\\db.conf'"
PS = os.path.join(os.environ.get('SystemRoot', r'C:\Windows'), r'System32\WindowsPowerShell\v1.0\powershell.exe')

# DESCRIBE 에 돌려줄 칸 이름(도구 Need 칸의 합집합 이상)
COLS = ['tenant_id', 'is_parent', 'agree_service', 'agree_privacy', 'agree_subscription', 'agree_data_ownership',
        'terms_version', 'agreed_at', 'client_ip', 'latest_version', 'applied_version', 'id']

CAPS = 0x1 | 0x4 | 0x8 | 0x200 | 0x2000 | 0x8000 | 0x80000


def lenenc_str(b):
    assert len(b) < 251
    return bytes([len(b)]) + b


class Conn:
    def __init__(self, s, mode):
        self.s, self.mode = s, mode
        self.carry = 0   # seq_carry: 명령 사이에 순서 번호를 되돌리지 않는 서버

    def send(self, payload, seq):
        self.s.sendall(struct.pack('<I', len(payload))[:3] + bytes([seq & 0xFF]) + payload)

    def recv(self):
        h = b''
        while len(h) < 4:
            c = self.s.recv(4 - len(h))
            if not c:
                return None, None
            h += c
        n = h[0] | (h[1] << 8) | (h[2] << 16)
        d = b''
        while len(d) < n:
            c = self.s.recv(n - len(d))
            if not c:
                return None, None
            d += c
        return h[3], d

    def coldef(self, name):
        p = b''.join(lenenc_str(x) for x in [b'def', b'p13', b't', b't', name.encode(), name.encode()])
        p += b'\x0c' + struct.pack('<HIBHB', 33, 64, 253, 0, 0) + b'\x00\x00'
        return p

    def resultset(self, names, rows, seq0=1, row_seq_skip=False, extra_field=False, empty_row=False):
        seq = seq0
        self.send(bytes([len(names)]), seq); seq += 1
        for nm in names:
            self.send(self.coldef(nm), seq); seq += 1
        self.send(b'\xfe\x00\x00\x02\x00', seq); seq += 1
        for i, r in enumerate(rows):
            if empty_row:
                payload = b''
            else:
                payload = b''.join(lenenc_str(v.encode()) for v in r)
                if extra_field:
                    payload += lenenc_str(b'7')
            if row_seq_skip and i == 0:
                seq += 1
            self.send(payload, seq); seq += 1
        self.send(b'\xfe\x00\x00\x02\x00', seq); seq += 1
        return seq

    def ok(self, seq):
        self.send(b'\x00\x00\x00\x02\x00\x00\x00', seq)

    def run(self):
        m = self.mode
        scr = secrets.token_bytes(20).replace(b'\x00', b'\x01')
        hs = b'\x0a' + b'5.5.5-11.4.10-P13fake\x00' + struct.pack('<I', 7) + scr[:8] + b'\x00'
        hs += struct.pack('<H', CAPS & 0xFFFF) + b'\x2d' + struct.pack('<H', 2) + struct.pack('<H', CAPS >> 16)
        hs += bytes([21]) + b'\x00' * 10 + scr[8:] + b'\x00' + b'mysql_native_password\x00'
        self.send(hs, 1 if m == 'seq_handshake' else 0)
        seq, _ = self.recv()
        if seq is None:
            return
        self.ok(3 if m == 'seq_login' else 2)
        self.carry = 3
        while True:
            seq, d = self.recv()
            if seq is None or not d:
                return
            if d[0] == 1:   # QUIT
                return
            q = d[1:].decode('utf-8', 'replace')
            base = 1
            if m == 'seq_carry':
                base = self.carry   # 앞 명령 뒤 번호를 이어서 씀(되돌림 안 함)
            if q.startswith('START TRANSACTION') or q.startswith('ROLLBACK'):
                self.ok(base); self.carry = base + 1
            elif q.startswith('DESCRIBE'):
                self.carry = self.resultset(['Field'], [[c] for c in COLS], seq0=base)
            elif q.startswith('SELECT COUNT'):
                if m == 'cols2':
                    self.carry = self.resultset(['a', 'b'], [['7', '7']], seq0=base)
                elif m == 'extra_field':
                    self.carry = self.resultset(['c'], [['7']], seq0=base, extra_field=True)
                elif m == 'seq_query':
                    self.carry = self.resultset(['c'], [['7']], seq0=base + 1)
                elif m == 'seq_row':
                    self.carry = self.resultset(['c'], [['7']], seq0=base, row_seq_skip=True)
                elif m == 'rows2':
                    self.carry = self.resultset(['c'], [['7'], ['7']], seq0=base)
                elif m == 'empty_row':
                    self.carry = self.resultset(['c'], [['7']], seq0=base, empty_row=True)
                else:
                    self.carry = self.resultset(['c'], [['7']], seq0=base)
            else:
                self.send(b'\xff\x28\x04#42000x', base)


def serve(lsock, mode):
    try:
        lsock.settimeout(60)
        s, _ = lsock.accept()
        s.settimeout(60)
        try:
            Conn(s, mode).run()
        except (ConnectionError, OSError):
            pass   # 도구가 규약 오류로 끊음 = 정상 갈래
        finally:
            s.close()
    except socket.timeout:
        pass
    finally:
        lsock.close()


def make_copy(src, dst, conf):
    data = open(src, 'rb').read()
    n = data.count(CONF_LINE)
    assert n == 1, ('conf line count', src, n)
    new = b"$ConfPath = '" + conf.encode('utf-8') + b"'"
    open(dst, 'wb').write(data.replace(CONF_LINE, new, 1))
    return hashlib.sha256(data).hexdigest()


def main():
    new_tool, old_tool, work, out_tsv = sys.argv[1:5]
    os.makedirs(work, exist_ok=True)
    conf = os.path.join(work, 'db.conf')
    copies = {}
    for tag, src in (('new', new_tool), ('old', old_tool)):
        dst = os.path.join(work, 'probe_%s.ps1' % tag)
        copies[tag] = (dst, make_copy(src, dst, conf))
    modes = ['normal', 'cols2', 'extra_field', 'seq_handshake', 'seq_login', 'seq_query', 'seq_row', 'seq_carry', 'rows2', 'empty_row']
    lines = ['mode\ttool\ttool_sha256\texit\tstdout_line\tout_file_last_line']
    for mode in modes:
        for tag in ('old', 'new'):
            lsock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
            lsock.bind(('127.0.0.1', 0))
            lsock.listen(1)
            port = lsock.getsockname()[1]
            assert port != 3306
            with open(conf, 'w', encoding='utf-8', newline='\n') as f:
                f.write('DB_HOST=127.0.0.1\nDB_PORT=%d\nDB_NAME=p13fake\nDB_US' 'ER=%s\nDB_PASS' 'WORD=%s\n'
                        % (port, 'u' + secrets.token_hex(6), secrets.token_hex(12)))
            th = threading.Thread(target=serve, args=(lsock, mode), daemon=True)
            th.start()
            od = os.path.join(work, 'out_%s_%s' % (mode, tag))
            os.makedirs(od, exist_ok=True)
            p = subprocess.run([PS, '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', copies[tag][0], '-OutDir', od, '-Point', 'L1'],
                               stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=180)
            th.join(70)
            so = p.stdout.decode('mbcs', 'replace').strip()
            last = ''
            fp = os.path.join(od, '로컬DB_L1.txt')
            if os.path.exists(fp):
                ls = open(fp, encoding='utf-8-sig').read().splitlines()
                last = ls[-1] if ls else ''
            lines.append('%s\t%s\t%s\t%d\t%s\t%s' % (mode, tag, copies[tag][1][:16], p.returncode, so, last))
            print(mode, tag, p.returncode, flush=True)
    os.remove(conf)
    with open(out_tsv, 'w', encoding='utf-8-sig', newline='\n') as f:
        f.write('\n'.join(lines) + '\n')


if __name__ == '__main__':
    main()
