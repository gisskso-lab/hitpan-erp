import sys, os, shutil
src_tool, src_runner, outroot = sys.argv[1], sys.argv[2], sys.argv[3]
muts = {
 'mutA_stderr_user': (b'$ub = [System.Text.Encoding]::UTF8.GetBytes($user)', b'$ub = [System.Text.Encoding]::UTF8.GetBytes($user); [Console]::Error.WriteLine($user)'),
 'mutB_error_pw': (b'$tok = [P13Wire]::Scramble($pw, $scr)', b"$tok = [P13Wire]::Scramble($pw, $scr); throw [System.InvalidOperationException]::new('x' + $pw)"),
 'mutC_cmdlet_pw': (b'        $port = 0', b"        Write-Verbose -Message ([string]$cfg['DB_PASSWORD']); $port = 0"),
}
data = open(src_tool,'rb').read()
for name,(a,b) in muts.items():
    n = data.count(a)
    assert n == 1, (name, n)
    d = os.path.join(outroot, name); os.makedirs(d, exist_ok=True)
    open(os.path.join(d,'20261204_r1_localdb_probe.ps1'),'wb').write(data.replace(a,b,1))
    shutil.copyfile(src_runner, os.path.join(d,'20261205_r1_localdb_probe_control.ps1'))
    print(name, 'occurrences', n, 'ok')
