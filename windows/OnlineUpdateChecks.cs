#if TEST
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass {
    sealed class UpdateRouteFixture:HttpMessageHandler{
        readonly string kind,githubBody,mirrorBody;
        public int GitHubCalls, MirrorCalls;
        public UpdateRouteFixture(string kind,string githubBody=null,string mirrorBody=null){this.kind=kind;this.githubBody=githubBody;this.mirrorBody=mirrorBody;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
            var uri=req.RequestUri;
            if(uri.Host=="glass-browser.host67.com"){
                MirrorCalls++;
                if(kind=="mirror-outage")throw new HttpRequestException("Synthetic mirror connection failure.");
                if(kind=="mirror-tls")throw new HttpRequestException("Synthetic mirror trust failure.",new WebException("Synthetic trust failure.",WebExceptionStatus.TrustFailure));
                if(kind=="mirror-gateway")return Reply(req,HttpStatusCode.BadGateway);
                if(kind=="mirror-auth")return Reply(req,HttpStatusCode.Unauthorized);
                if(kind=="mirror-proxy")return Reply(req,(HttpStatusCode)407);
                if(kind=="mirror-abort"){
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                }
                if(kind=="mirror-redirect"){
                    var redirect=new HttpResponseMessage(HttpStatusCode.Redirect){RequestMessage=req};
                    redirect.Headers.Location=new Uri(OfficialUpdateOrigin+MirrorInstallerPath);
                    return Task.FromResult(redirect);
                }
                return Reply(req,kind=="mirror-missing"?HttpStatusCode.NotFound:HttpStatusCode.OK,mirrorBody);
            }
            if(uri.Host!="github.com")throw new InvalidOperationException("Unexpected transport request.");
            GitHubCalls++;
            if(kind=="outage")throw new HttpRequestException("Synthetic connection failure.");
            if(kind=="stall"){
                var blocked=new TaskCompletionSource<HttpResponseMessage>();
                cancel.Register(()=>blocked.TrySetCanceled());
                return blocked.Task;
            }
            if(kind=="tls")throw new HttpRequestException("Synthetic trust failure.",new WebException("Synthetic trust failure.",WebExceptionStatus.TrustFailure));
            if(kind=="redirect"){
                var r=new HttpResponseMessage(HttpStatusCode.Redirect){RequestMessage=req};
                r.Headers.Location=new Uri("https://elsewhere.invalid/file");
                return Task.FromResult(r);
            }
            return Reply(req,kind=="gateway"?HttpStatusCode.BadGateway:kind=="forbidden"?HttpStatusCode.Forbidden:kind=="legal"?(HttpStatusCode)451:kind=="missing"?HttpStatusCode.NotFound:HttpStatusCode.OK,githubBody);
        }
        static Task<HttpResponseMessage> Reply(HttpRequestMessage req,HttpStatusCode status,string body=null){
            return Task.FromResult(new HttpResponseMessage(status){RequestMessage=req,Content=body==null?null:new StringContent(body)});
        }
    }
    static void VerifyUpdateRouting(){
        foreach(var mode in new[]{"ok","outage","gateway","forbidden","legal","missing","redirect","tls","cancel"}){
            var route=new UpdateRouteFixture(mode=="cancel"?"outage":mode);
            using(var client=new HttpClient(route))
            using(var stop=new CancellationTokenSource()){
                if(mode=="cancel")stop.Cancel();
                try{
                    using(var result=GetUpdateWithMirror(client,"latest/download/glass-update.json",MirrorManifestPath,stop.Token).GetAwaiter().GetResult()){
                        if(mode=="tls"||mode=="redirect"||mode=="cancel")throw new Exception("Disallowed retry accepted: "+mode);
                        bool fallback=mode=="outage"||mode=="gateway"||mode=="forbidden"||mode=="legal";
                        if(route.MirrorCalls!=(fallback?1:0)||route.GitHubCalls!=1||
                            result.StatusCode!=(mode=="missing"?HttpStatusCode.NotFound:HttpStatusCode.OK))
                            throw new Exception("Routing check failed: "+mode);
                    }
                }catch(InvalidDataException){if(mode!="redirect"||route.MirrorCalls!=0)throw;}
                catch(HttpRequestException){if(mode!="tls"||route.MirrorCalls!=0)throw;}
                catch(OperationCanceledException){if(mode!="cancel"||route.MirrorCalls!=0)throw;}
            }
        }
        if(IsOfficialMirrorUrl(new Uri("http://glass-browser.host67.com/glass-update.json"))||
           IsOfficialMirrorUrl(new Uri("https://glass-browser.host67.com/elsewhere"))||
           IsOfficialMirrorUrl(new Uri("https://glass-browser.host67.com/glass-update.json?q=1"))||
           !IsOfficialMirrorUrl(new Uri(OfficialUpdateOrigin+MirrorInstallerPath)))throw new Exception("Mirror allowlist check failed.");
    }
    static void VerifyRouteBudget(){
        var route=new UpdateRouteFixture("stall");
        using(var client=new HttpClient(route))
        using(var stop=new CancellationTokenSource(TimeSpan.FromSeconds(35))){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            using(var response=GetUpdateWithMirror(client,"latest/download/glass-update.json",MirrorManifestPath,stop.Token).GetAwaiter().GetResult()){
                if(response.StatusCode!=HttpStatusCode.OK||route.GitHubCalls!=1||route.MirrorCalls!=1||stop.IsCancellationRequested||
                   watch.Elapsed<TimeSpan.FromSeconds(10)||watch.Elapsed>TimeSpan.FromSeconds(30))
                    throw new Exception("Separate upstream/mirror budget check failed.");
            }
        }
        // An HTTP application response outside the eligible list (e.g. 401) cannot become
        // a transport fallback. A 200 with a malformed signature stays fail-closed.
    }
    static void VerifyStalePrimary(string older,string newer){
        var json=new JavaScriptSerializer();
        var old=ReadUpdateManifest(json.Deserialize<Args>(older)).Version;
        var current=ReadUpdateManifest(json.Deserialize<Args>(newer)).Version;
        if(old>=current)throw new ArgumentException("Fixtures must be two ascending approved signed manifests.");
        foreach(var mode in new[]{"promote","equal","lower","latest-primary","missing","invalid-primary","invalid-mirror","mirror-missing","mirror-redirect","mirror-outage","mirror-tls","mirror-gateway","mirror-auth","mirror-proxy","mirror-abort"}){
            var invalid=json.Deserialize<Args>(newer);
            invalid["version"]="1.0.0.999";
            var bad=json.Serialize(invalid);
            var route=new UpdateRouteFixture(mode,mode=="invalid-primary"?bad:mode=="latest-primary"?newer:older,
                mode=="invalid-mirror"?bad:mode=="equal"?older:newer);
            var installed=mode=="lower"?current:old;
            using(var client=new HttpClient(route)){
                try{
                    var selected=SelectOnlineManifest(client,installed,json,CancellationToken.None).GetAwaiter().GetResult();
                    if(mode=="invalid-primary"||mode=="invalid-mirror"||mode=="mirror-redirect"||mode=="mirror-tls"||mode=="mirror-auth"||mode=="mirror-proxy")throw new Exception("Invalid routing accepted: "+mode);
                    bool mirrorCall=mode!="latest-primary"&&mode!="missing";
                    if(route.GitHubCalls!=1||route.MirrorCalls!=(mirrorCall?1:0))throw new Exception("Unexpected routing: "+mode);
                    if(mode=="missing"?selected!=null:selected==null||selected.Version!=(mode=="promote"||mode=="latest-primary"?current:old)||selected.FromMirror!=(mode=="promote"))
                        throw new Exception("Wrong selected version: "+mode);
                }catch(InvalidDataException){
                    if(mode!="invalid-primary"&&mode!="invalid-mirror"&&mode!="mirror-redirect"&&mode!="mirror-proxy")throw;
                    if(route.MirrorCalls!=(mode=="invalid-primary"?0:1))throw;
                }catch(HttpRequestException){
                    if((mode!="mirror-tls"&&mode!="mirror-auth")||route.MirrorCalls!=1)throw;
                }
            }
        }
    }
    // Actual .NET Framework HttpClient + loopback TCP, with no network endpoint added to production routing.
    static async Task TestInstallerStream(string mode,bool longRun){
        string path=Path.Combine(Root,"update-fixture-"+Guid.NewGuid().ToString("N")+".exe");
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        int port=((IPEndPoint)listener.LocalEndpoint).Port;
        var writer=Task.Run(async ()=>{
            using(var peer=await listener.AcceptTcpClientAsync())
            using(var stream=peer.GetStream()){
                // Consume request until its CRLF CRLF terminator.
                int marker=0,b;
                while((b=stream.ReadByte())!=-1){marker=b=="\r\n\r\n"[marker]?marker+1:b==13?1:0;if(marker==4)break;}
                string headers=mode=="length"?"HTTP/1.1 200 OK\r\nContent-Length: 9\r\nConnection: close\r\n\r\n":"HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n";
                byte[] bytes=Encoding.ASCII.GetBytes(headers);
                await stream.WriteAsync(bytes,0,bytes.Length);
                if(mode=="stall"||mode=="cancel"){await Task.Delay(1500);return;}
                if(mode=="length")return;
                string[] chunks=mode=="overflow"?new[]{"ab","cd","ef","gh","ij"}:mode=="short"?new[]{"ab","cd"}:new[]{"ab","cd","ef","gh"};
                foreach(var chunk in chunks){
                    if(mode=="moving")await Task.Delay(longRun?8500:120);
                    byte[] data=Encoding.ASCII.GetBytes(chunk.Length.ToString("X")+"\r\n"+chunk+"\r\n");
                    await stream.WriteAsync(data,0,data.Length);
                }
                byte[] done=Encoding.ASCII.GetBytes("0\r\n\r\n");
                await stream.WriteAsync(done,0,done.Length);
            }
        });
        try{
            using(var client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false})){
                client.Timeout=Timeout.InfiniteTimeSpan;
                using(var reply=await client.GetAsync("http://127.0.0.1:"+port+"/fixture",HttpCompletionOption.ResponseHeadersRead))
                using(var cancel=new CancellationTokenSource()){
                    if(mode=="cancel")cancel.CancelAfter(200);
                    var watch=Stopwatch.StartNew();
                    int last=-1;
                    try{
                        await WriteInstaller(reply,new OnlineManifest{Bytes=8},path,cancel.Token,mode=="moving"&&longRun?TimeSpan.FromSeconds(15):TimeSpan.FromMilliseconds(700),percent=>last=percent);
                        if(mode!="moving")throw new Exception("Unexpected successful transfer: "+mode);
                        if(File.ReadAllText(path)!="abcdefgh"||last!=100||longRun&&watch.Elapsed<TimeSpan.FromSeconds(30))throw new Exception("Progress or slow transfer mismatch.");
                    }catch(InvalidDataException e){
                        string expected=mode=="stall"?"Загрузка остановилась":mode=="short"?"Загрузка прервана":mode=="overflow"?"Установщик больше":mode=="length"?"Размер установщика":null;
                        if(expected==null||!e.Message.StartsWith(expected)||(mode=="stall"&&watch.Elapsed>TimeSpan.FromSeconds(3)))throw;
                    }catch(OperationCanceledException){if(mode!="cancel"||watch.Elapsed>TimeSpan.FromSeconds(3))throw;}
                }
            }
        }finally{
            listener.Stop();
            DeleteStagedUpdate(path);
            if(File.Exists(path))throw new Exception("Partial transfer not cleaned.");
        }
        try{await writer;}catch(IOException){if(mode=="moving")throw;}
        catch(SocketException){if(mode=="moving")throw;}
    }
    sealed class NonCooperativeUpdateStream:Stream{
        readonly byte[] data;readonly int chunk;readonly int milliseconds;
        int offset;
        public NonCooperativeUpdateStream(byte[] data,int chunk,int milliseconds){this.data=data;this.chunk=chunk;this.milliseconds=milliseconds;}
        public override bool CanRead{get{return true;}}
        public override bool CanSeek{get{return false;}}
        public override bool CanWrite{get{return false;}}
        public override long Length{get{throw new NotSupportedException();}}
        public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
        public override void Flush(){throw new NotSupportedException();}
        public override long Seek(long n,SeekOrigin origin){throw new NotSupportedException();}
        public override void SetLength(long n){throw new NotSupportedException();}
        public override void Write(byte[] buffer,int index,int count){throw new NotSupportedException();}
        public override int Read(byte[] buffer,int index,int count){throw new NotSupportedException();}
        // Deliberately ignores cancellation to reproduce the worst-case .NET network stream.
        public override async Task<int> ReadAsync(byte[] buffer,int index,int count,CancellationToken cancel){
            await Task.Delay(milliseconds).ConfigureAwait(false);
            int size=Math.Min(Math.Min(count,chunk),data.Length-offset);
            Array.Copy(data,offset,buffer,index,size);offset+=size;
            return size;
        }
    }
    static void VerifySyntheticTransfer(){
        foreach(var mode in new[]{"moving","stall","cancel","short","overflow","length"}){
            string path=Path.Combine(Root,"update-fixture-"+Guid.NewGuid().ToString("N")+".exe");
            string payload=mode=="short"?"abcd":mode=="overflow"?"abcdefghij":"abcdefgh";
            using(var reply=new HttpResponseMessage(HttpStatusCode.OK))
            using(var source=new NonCooperativeUpdateStream(Encoding.ASCII.GetBytes(payload),2,mode=="stall"||mode=="cancel"?800:90))
            using(var cancel=new CancellationTokenSource()){
                reply.Content=new StreamContent(source);if(mode=="length")reply.Content.Headers.ContentLength=9;
                if(mode=="cancel")cancel.CancelAfter(100);
                var watch=Stopwatch.StartNew();
                int last=-1;
                try{
                    WriteInstaller(reply,new OnlineManifest{Bytes=8},path,cancel.Token,TimeSpan.FromMilliseconds(250),percent=>last=percent).GetAwaiter().GetResult();
                    if(mode!="moving"||last!=100||File.ReadAllText(path)!="abcdefgh"||watch.Elapsed<TimeSpan.FromMilliseconds(250))throw new Exception("Synthetic transfer mismatch: "+mode);
                }catch(InvalidDataException e){
                    string expected=mode=="stall"?"Загрузка остановилась":mode=="short"?"Загрузка прервана":mode=="overflow"?"Установщик больше":mode=="length"?"Размер установщика":null;
                    if(expected==null||!e.Message.StartsWith(expected)||(mode=="stall"&&watch.Elapsed>TimeSpan.FromMilliseconds(750)))throw;
                }catch(OperationCanceledException){if(mode!="cancel"||watch.Elapsed>TimeSpan.FromMilliseconds(750))throw;}
                finally{DeleteStagedUpdate(path);if(File.Exists(path))throw new Exception("Synthetic partial file not cleaned.");}
            }
        }
    }
    static void VerifyInstallerTransfer(){
        using(var client=NewUpdateClient(true))if(client.Timeout!=Timeout.InfiniteTimeSpan||InstallerOverallBudget!=TimeSpan.FromMinutes(20)||InstallerIdleBudget!=TimeSpan.FromSeconds(60))throw new Exception("Installer time budget mismatch.");
        VerifySyntheticTransfer();
        bool longRun=Environment.GetEnvironmentVariable("GLASS_TEST_LONG_TRANSFER")=="1";
        if(longRun||Environment.GetEnvironmentVariable("GLASS_TEST_HTTP_LOOPBACK")=="1"){
            foreach(var mode in new[]{"moving","stall","cancel","short","overflow","length"})
                TestInstallerStream(mode,mode=="moving"&&longRun).GetAwaiter().GetResult();
        }
        // File cleanup must not escape from async void finally if a product-owned staged file is read-only.
        string readOnly=Path.Combine(Root,"update-fixture-"+Guid.NewGuid().ToString("N")+".exe");
        File.WriteAllText(readOnly,"fixture");
        try{
            File.SetAttributes(readOnly,FileAttributes.ReadOnly);
            DeleteStagedUpdate(readOnly);
        }finally{if(File.Exists(readOnly)){File.SetAttributes(readOnly,FileAttributes.Normal);File.Delete(readOnly);}}
    }
    static void VerifyUpdateFixture(string manifestPath,string setupPath){
        string report=Path.Combine(Root,"update-check.txt");
        try{
            VerifyUpdateRouting();
            VerifyInstallerTransfer();
            if(Environment.GetEnvironmentVariable("GLASS_TEST_ROUTE_BUDGET")=="1")VerifyRouteBudget();
            var data=new JavaScriptSerializer().Deserialize<Args>(File.ReadAllText(manifestPath));
            var manifest=ReadUpdateManifest(data);
            using(var input=File.OpenRead(setupPath)){
                if(!VerifyUpdate(input,manifest,setupPath))throw new InvalidDataException("Authentic payload rejected.");
                manifest.Hash=new string('0',64);
                if(VerifyUpdate(input,manifest,setupPath))throw new InvalidDataException("Altered payload accepted.");
            }
            data["version"]="1.0.0.999";
            bool rejected=false;
            try{ReadUpdateManifest(data);}catch(InvalidDataException){rejected=true;}
            if(!rejected)throw new InvalidDataException("Altered manifest accepted.");
            var older=Environment.GetEnvironmentVariable("GLASS_TEST_PRIOR_MANIFEST_FILE");
            if(!String.IsNullOrWhiteSpace(older))VerifyStalePrimary(File.ReadAllText(older),File.ReadAllText(manifestPath));
            File.WriteAllText(report,"Update routing, installer stream transfer, cancellation, idle, truncation, overflow, length, cleanup, signature, installer version, SHA-256 and tamper rejection passed."+(Environment.GetEnvironmentVariable("GLASS_TEST_LONG_TRANSFER")=="1"?" Actual >30s HTTP loopback and failures passed.":Environment.GetEnvironmentVariable("GLASS_TEST_HTTP_LOOPBACK")=="1"?" Actual HTTP loopback and failures passed.":"")+(!String.IsNullOrWhiteSpace(older)?" Stale signed primary and mirror selection passed.":""));
        }catch(Exception e){File.WriteAllText(report,e.ToString());Environment.ExitCode=1;}
    }
}
#endif
