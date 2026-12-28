#if TEST
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

sealed partial class Glass {
    sealed class GatewayStub : HttpMessageHandler {
        public int Calls;
        public string Uri,Method,Auth,Body,Mode="models";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel) {
            Calls++;Uri=req.RequestUri.AbsoluteUri;Method=req.Method.Method;
            Auth=req.Headers.Authorization==null?"":req.Headers.Authorization.ToString();
            Body=req.Content==null?"":await req.Content.ReadAsStringAsync();
            if(Mode=="slow")await Task.Delay(15000,cancel);
            if(Mode=="redirect")return new HttpResponseMessage(HttpStatusCode.Redirect){Headers={Location=new Uri("https://example.invalid/")} };
            if(Mode=="large")return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(new string('x',GatewayMaxBody+1),Encoding.UTF8,"application/json")};
            string result=Mode=="models"?"{\"data\":[{\"id\":\"google/gemini-test\"},{\"id\":\"google/gemini-test\"},{\"id\":\"bad model\"}]}":
                Mode=="invalid"?"{\"choices\":[]}":"{\"choices\":[{\"message\":{\"content\":\"LOCAL_FIXTURE_RESULT\"}}]}";
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(result,Encoding.UTF8,"application/json")};
        }
    }
    async Task WaitGatewayResult(int id){
        string query="window.qaGatewayResults.some(x=>x.request==="+id+")";
        for(int i=0;i<100;i++){if(await Eval(query)=="true")return;await Task.Delay(100);}
        Check("Gateway response received "+id,false);
    }
    async Task BumperGatewayFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Gateway fixed loopback",GatewayRoot=="http://127.0.0.1:31415/v1/");
        Check("Request IDs stay in reserved range",GatewayRequestId(-3500000)&&!GatewayRequestId(1)&&!GatewayRequestId(-100));
        Check("Model and token validated",GatewayModelValid("google/gemini-test")&&!GatewayModelValid("bad model")&&!GatewayKeyValid("BAD\r\nHEADER")&&GatewayKeyValid(""));
        await Eval("dismiss();window.qaGatewayResults=[];window.chrome.webview.addEventListener('message',e=>{if(e.data.message==='bumperGatewayResult')qaGatewayResults.push(e.data.args)})");
        var stub=new GatewayStub();bumperGatewayTestClient=new HttpClient(stub);
        try {
            await Eval("host('bumperGatewayModels',{request:-3500090,key:'',consent:true})");await WaitGatewayResult(-3500090);
            Check("Native gateway without explicit grant rejects before transport",stub.Calls==0);
            await Eval("host('bumperOfflineMode',{offline:false});host('bumperGatewayAllow',{allowed:true});host('bumperGatewayModels',{request:-3500001,key:'',consent:true})");await WaitGatewayResult(-3500001);
            if(incognito) {
                Check("Private gateway rejects before transport",stub.Calls==0);
                await AssertUI("Private result is a clear error","qaGatewayResults.some(x=>x.request===-3500001&&typeof x.error==='string'&&!x.models)");
                Log("BUMPER GATEWAY PRIVATE PASS");Close();return;
            }
            Check("Models GET exact endpoint, no auth",stub.Uri==GatewayRoot+"models"&&stub.Method=="GET"&&stub.Auth=="");
            await AssertUI("Models deduped and malformed entry rejected","qaGatewayResults.some(x=>x.request===-3500001&&x.models.length===1&&x.models[0]==='google/gemini-test')");
            stub.Mode="chat";await Eval("host('bumperGatewayChat',{request:-3500002,model:'google/gemini-test',prompt:'SYNTHETIC_REVIEWED_TEXT',key:'synthetic-fixture',consent:true})");await WaitGatewayResult(-3500002);
            Check("Chat POST exact endpoint and ephemeral explicit token",stub.Uri==GatewayRoot+"chat/completions"&&stub.Method=="POST"&&stub.Auth=="Bearer synthetic-fixture");
            Check("Only reviewed prompt in request, bounded tokens",stub.Body.Contains("SYNTHETIC_REVIEWED_TEXT")&&stub.Body.Contains("\"max_tokens\":1024")&&!stub.Body.Contains("synthetic-fixture"));
            await AssertUI("Actual native result bridge returns text","qaGatewayResults.some(x=>x.request===-3500002&&x.text==='LOCAL_FIXTURE_RESULT')");
            int calls=stub.Calls;
            await Eval("host('bumperGatewayChat',{request:-3500003,model:'bad model',prompt:'never sent',key:'',consent:true})");await WaitGatewayResult(-3500003);
            Check("Invalid model rejected before transport",stub.Calls==calls);
            stub.Mode="redirect";await Eval("host('bumperGatewayModels',{request:-3500004,key:'',consent:true})");await WaitGatewayResult(-3500004);
            Check("Redirect rejected on first response",stub.Calls==calls+1);
            await AssertUI("Redirect explicit error","qaGatewayResults.some(x=>x.request===-3500004&&typeof x.error==='string'&&!x.models)");
            stub.Mode="large";await Eval("host('bumperGatewayModels',{request:-3500005,key:'',consent:true})");await WaitGatewayResult(-3500005);
            await AssertUI("Oversize response rejected","qaGatewayResults.some(x=>x.request===-3500005&&typeof x.error==='string'&&!x.models)");
            stub.Mode="invalid";await Eval("host('bumperGatewayChat',{request:-3500006,model:'google/gemini-test',prompt:'synthetic',key:'',consent:true})");await WaitGatewayResult(-3500006);
            await AssertUI("Malformed chat response rejected","qaGatewayResults.some(x=>x.request===-3500006&&typeof x.error==='string'&&!x.text)");
            stub.Mode="slow";await Eval("host('bumperGatewayModels',{request:-3500007,key:'',consent:true})");
            for(int i=0;i<50&&bumperGatewayId!=-3500007;i++)await Task.Delay(100);
            Check("Slow request active",bumperGatewayId==-3500007);
            await Eval("host('bumperGatewayCancel',{request:-3500099})");await Task.Delay(200);
            Check("Stale cancel cannot cancel active",bumperGatewayPending!=null&&!bumperGatewayPending.IsCancellationRequested);
            await Eval("host('bumperGatewayCancel',{request:-3500007})");await WaitGatewayResult(-3500007);
            await AssertUI("Matching cancel returns error","qaGatewayResults.some(x=>x.request===-3500007&&typeof x.error==='string')");
            Check("Gateway request released",bumperGatewayPending==null);
            calls=stub.Calls;
            await Eval("host('bumperGatewayAllow',{allowed:false});host('bumperGatewayModels',{request:-3500091,key:'',consent:true})");await WaitGatewayResult(-3500091);
            Check("Revoked native gateway grant rejects even explicit request flag",stub.Calls==calls);
            Log("BUMPER GATEWAY FIXTURE PASS");Close();
        }finally{bumperGatewayTestClient.Dispose();bumperGatewayTestClient=null;}
    }
}
#endif
