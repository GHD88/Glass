from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
import subprocess,os,threading,json
class Mock(BaseHTTPRequestHandler):
 def reply(self,v):
  b=json.dumps(v).encode()
  self.send_response(200);self.send_header('Content-Type','application/json');self.send_header('Content-Length',str(len(b)));self.end_headers();self.wfile.write(b)
 def do_GET(self):
  assert self.path=='/api/tags'
  self.reply(dict(models=[dict(name='fixture'),dict(name='skip:cloud')]))
 def do_POST(self):
  req=json.loads(self.rfile.read(int(self.headers['Content-Length'])))
  assert self.path=='/api/chat' and req['model']=='fixture' and ('Second example' in req['messages'][-1]['content'] or 'Переведи на' in req['messages'][-1]['content'])
  self.reply(dict(message=dict(role='assistant',content='OK')))
with ThreadingHTTPServer(('127.0.0.1',11434),Mock) as server:
 threading.Thread(target=server.serve_forever,daemon=True).start()
 subprocess.run(['pwsh','-NoProfile','-File','windows/check.ps1','-Output','work/checks'],env=dict(os.environ,GLASS_TEST_MOCK='1'),check=True)
 server.shutdown()
