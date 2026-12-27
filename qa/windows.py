"""Run local TEST builds with independent, disposable profiles. Never run an installed browser."""
from pathlib import Path
import tempfile, os, shutil, subprocess, sys
root=Path(__file__).resolve().parents[1]
output=Path(tempfile.mkdtemp(prefix='glass-qa-',dir=os.environ.get('GLASS_QA_DIR')))
sdk=Path(os.environ.get('GLASS_WEBVIEW_SDK',root/'packages/WebView2')).resolve()
env={k:v for k,v in os.environ.items() if not k.startswith('GLASS_')}
print(output,flush=True)
subprocess.run(['pwsh','-NoProfile','-File',str(root/'windows/build.ps1'),'-Sdk',str(sdk),'-Destination',str(output/'build'),'-TestBuild'],check=True,env=env)
tests=sys.argv[1:] or 'arc-layout clay home-pins glass-context dialog-fit tab-hover panel-side motion tab-tree foreground-popup download-flow background-links avatar-editor shell-audit search-gesture'.split()
failed=[]
for f in tests:
    if not f.replace('-','').isalnum():raise ValueError(f)
    d=output/f
    shutil.copytree(output/'build',d)
    if f=='store-bridge' and os.environ.get('GLASS_QA_CRX'):
        for crx in Path(os.environ['GLASS_QA_CRX']).glob('*.crx'):shutil.copy2(crx,d)
    try:
        args={'desktop':[],'private':['--private'],'modes':['--mode-check']}.get(f,['--'+f+'-fixture'])
        r=subprocess.run([str(d/'Glass.exe'),*args],cwd=d,env=env,timeout=330 if f=="desktop" else 155,creationflags=subprocess.CREATE_NO_WINDOW)
        if f=='profile-security' and not r.returncode and not (d/'failure.txt').exists():
            r=subprocess.run([str(d/'Glass.exe'),'--profile-security-reopen'],cwd=d,env=env,timeout=90,creationflags=subprocess.CREATE_NO_WINDOW)
        log=(d/'run.log').read_text('utf-8-sig',errors='replace') if (d/'run.log').exists() else ''
        failure=d/'failure.txt'
        if failure.exists():raise RuntimeError(failure.read_text('utf-8-sig',errors='replace')[:320])
        if r.returncode or not log:raise RuntimeError('exit '+str(r.returncode))
        print(f,len(log.splitlines()),log.strip().splitlines()[-1],flush=True)
    except Exception as e:
        print(f,'FAILED',str(e)[:320],flush=True);failed.append(f)
print('Failures:',failed)
sys.exit(bool(failed))
