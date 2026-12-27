"""Temporary local database only. Pass a directory with PostgreSQL 17 tools."""
from pathlib import Path
import tempfile, os, subprocess as sp, socket, secrets, sys, time, urllib.request as req, urllib.error, json, shutil
binary=Path(sys.argv[1]).resolve()
service=Path(__file__).resolve().parents[1]/'service'
env={k:v for k,v in os.environ.items() if not k.startswith(('GLASS','SMTP','HOST67','PG','DATABASE_URL','GOOGLE'))}
def port():
    with socket.socket() as s:
        s.bind(('127.0.0.1',0))
        return str(s.getsockname()[1])
def tool(name,*args):
    sp.run([str(binary/name),*args],check=True,cwd=binary,env=env,timeout=45,stdout=sp.DEVNULL)
with tempfile.TemporaryDirectory(prefix='glass-local-',dir='C:/Temp' if os.name=='nt' and Path('C:/Temp').is_dir() else None) as parent:
    d=Path(parent)
    if os.name=='nt' and not str(binary).isascii():
        shutil.copytree(binary.parent,d/'pg')
        binary=d/'pg/bin'
    db=d/'data'
    password=secrets.token_hex(24)
    pwd=d/'pw'
    pwd.write_text(password+'\n',encoding='ascii')
    tool('initdb','-D',db,'-U','glassqa','--auth=scram-sha-256','--pwfile',pwd,'--no-locale','-E','UTF8')
    pwd.unlink()
    p=port()
    def start():
        tool('pg_ctl','-D',db,'-l',d/'log','-o','-h 127.0.0.1 -p '+p,'-w','start')
    def stop():
        tool('pg_ctl','-D',db,'-m','fast','-w','stop')
    start()
    child=None
    try:
        env.update(GLASS_BIND='127.0.0.1',GLASS_REQUIRE_POSTGRES='1',DATABASE_URL='postgresql://glassqa:'+password+'@127.0.0.1:'+p+'/postgres')
        sp.run(['node','check.mjs'],cwd=service,env=env,check=True,timeout=65)
        env['PORT']=port()
        child=sp.Popen(['node','server.mjs'],cwd=service,env=env,stdout=sp.PIPE)
        assert b'Glass service ready' in child.stdout.readline()
        def query(route='healthz',body=None,token='',status=200):
            call=req.Request('http://127.0.0.1:'+env['PORT']+'/'+route,data=json.dumps(body).encode() if body else None,headers={'content-type':'application/json','Authorization':'Bearer '+token})
            try:
                with req.urlopen(call,timeout=15) as result:
                    assert result.status==status
                    return json.load(result)
            except urllib.error.HTTPError as error:
                assert error.code==status,error.code
        assert query()['database']=='postgres'
        login={'login':'glass-restart','password':secrets.token_hex(24)}
        a=query('api/account',dict(login,action='register'))['token']
        b=query('api/account',dict(login,action='login'))['token']
        payload=secrets.token_hex(300)
        assert query('api/sync',dict(action='push',scope='history',payload=payload,rev=0),a)['rev']==1
        stop()
        time.sleep(.5)
        query(status=503)
        start()
        assert query()['ok']
        assert query('api/sync',dict(action='pull',scope='history'),b)['payload']==payload
        print('PASS PostgreSQL offline 503, same server survived, second device recovered revision')
    finally:
        if child is not None:child.terminate();child.wait(timeout=10)
        if (db/'postmaster.pid').exists():stop()
