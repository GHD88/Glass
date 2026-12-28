#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
sealed partial class Glass {
 sealed class GeminiStub:HttpMessageHandler{
    public int Calls,AudioCalls;public bool ValidAudio;public string Uri,Method,Key,Body,Mode="models";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
        Calls++;Uri=req.RequestUri.AbsoluteUri;Method=req.Method.Method;
        System.Collections.Generic.IEnumerable<string> keys;Key=req.Headers.TryGetValues("x-goog-api-key",out keys)?String.Join(",",keys):"";
        Body=req.Content==null?"":await req.Content.ReadAsStringAsync();
        if(Mode=="slow")await Task.Delay(15000,cancel);
        if(Mode=="redirect")return new HttpResponseMessage(HttpStatusCode.Redirect){Headers={Location=new Uri("https://example.invalid/")} };
        if(Mode=="rate")return new HttpResponseMessage((HttpStatusCode)429);
        if(Mode=="denied")return new HttpResponseMessage(HttpStatusCode.Forbidden);
        if(Mode=="video"&&req.Method==HttpMethod.Post){
            AudioCalls++;
            var root=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=32000000}.DeserializeObject(Body);
            var contents=GatewayArray(GatewayField(root,"contents"));
            var parts=GatewayArray(GatewayField(contents[0],"parts"));
            foreach(var part in parts){var inline=GatewayField(part,"inlineData");if((GatewayField(inline,"mimeType") as string)=="audio/wav"){
                byte[] wav=Convert.FromBase64String((string)GatewayField(inline,"data"));ValidAudio=GeminiWavValid(wav)&&wav.Length==160044;
            }}
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Good morning\"}]}}]}",Encoding.UTF8,"application/json")};
        }
        string body=Mode=="models"||Mode=="video"?"{\"models\":[{\"name\":\"models/gemini-fixture\",\"supportedGenerationMethods\":[\"generateContent\"]},{\"name\":\"models/gemini-fixture\",\"supportedGenerationMethods\":[\"generateContent\"]},{\"name\":\"models/embedding-only\",\"supportedGenerationMethods\":[\"embedContent\"]},{\"name\":\"models/../bad\",\"supportedGenerationMethods\":[\"generateContent\"]}]}":
            Mode=="empty"?"{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}":
            "{\"candidates\":[{\"content\":{\"parts\":[{\"thought\":true,\"text\":\"PRIVATE_THOUGHT\"},{\"text\":\"FIXTURE_ANSWER\"}]}}]}";
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(body,Encoding.UTF8,"application/json")};
    }
 }
 async Task WaitGeminiResult(int id){
    string query="window.qaGemini.some(x=>x.request==="+id+")";
    for(int i=0;i<120;i++){if(await Eval(query)=="true")return;await Task.Delay(100);}
    Check("Gemini result "+id,false);
 }
 static byte[] GeminiSyntheticWav(){
    using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
        w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+3200);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((ushort)1);w.Write((ushort)1);w.Write(16000);w.Write(32000);w.Write((ushort)2);w.Write((ushort)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(3200);w.Write(new byte[3200]);w.Flush();return ms.ToArray();
    }
 }
 async Task BumperGeminiFixture(){
    Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
    Check("Fixed HTTPS origin",GeminiRoot=="https://generativelanguage.googleapis.com/v1beta/");
    Check("Unsafe model identifiers rejected",!GeminiModelValid("../models")&&!GeminiModelValid("https://bad")&&GeminiModelValid("gemini-fixture"));
    Check("Key cannot inject a header",!GeminiKeyValid("BAD\r\nHEADER")&&GeminiKeyValid("fixture-only-key"));
    await Eval("dismiss();window.qaGemini=[];window.qaGeminiState=[];window.chrome.webview.addEventListener('message',e=>{if(e.data.message==='bumperGeminiResult')qaGemini.push(e.data.args);if(e.data.message==='bumperGeminiState')qaGeminiState.push(e.data.args)})");
    var stub=new GeminiStub();geminiTestClient=new HttpClient(stub);
    try{
       if(incognito){
          await Eval("host('bumperGeminiAllow',{allowed:true});host('bumperGeminiModels',{request:-3600001})");await WaitGeminiResult(-3600001);
          Check("Private cannot contact Gemini",stub.Calls==0&&!GeminiConfigured());Close();return;
       }
       Check("Public HTTPS URL gate allows normal public paths",AiPublicHttpsUrl(new Uri("https://example.com/article"),true));
       Check("Private and sensitive URL Context destinations blocked",!AiPublicHttpsUrl(new Uri("https://device.local/article"),true)&&!AiPublicHttpsUrl(new Uri("https://foo.internal/article"),true)&&!AiPublicHttpsUrl(new Uri("https://example.com:8443/article"),true)&&!AiPublicHttpsUrl(new Uri("https://127.0.0.1/article"),true)&&!AiPublicHttpsUrl(new Uri("https://example.com/reset/token"),true)&&!AiPublicHttpsUrl(new Uri("https://example.com/article?token=synthetic"),true));
       GeminiStoreKey("fixture-only-key",true);
       Check("Remembered key protected with DPAPI",File.Exists(GeminiKeyPath)&&!Encoding.UTF8.GetString(File.ReadAllBytes(GeminiKeyPath)).Contains("fixture-only-key"));
       Check("Native decrypt can read its own key",GeminiConfigured()&&GeminiReadKey()=="fixture-only-key");
       await Eval("host('bumperGeminiStatus',{});host('bumperGeminiModels',{request:-3600001})");await WaitGeminiResult(-3600001);
       Check("No network before explicit consent",stub.Calls==0);
       await AssertUI("State does not expose key to UI","qaGeminiState.some(x=>x.configured===true)&&qaGeminiState.every(x=>!Object.hasOwn(x,'key')&&!JSON.stringify(x).includes('fixture-only-key'))");
       await Eval("host('bumperOfflineMode',{offline:false});host('bumperGeminiAllow',{allowed:true});host('bumperGeminiModels',{request:-3600002})");await WaitGeminiResult(-3600002);
       Check("List request fixed host and dedicated auth header",stub.Uri==GeminiRoot+"models?pageSize=100"&&stub.Method=="GET"&&stub.Key=="fixture-only-key");
       await AssertUI("Only generation models and deduped resource names","qaGemini.some(x=>x.request===-3600002&&x.models.length===1&&x.models[0]==='gemini-fixture')");
       await Eval("host('bumperGeminiSelectModel',{model:'gemini-fixture'})");
       await WaitBackground("qaGeminiState.some(x=>x.model==='gemini-fixture'&&x.consent===true)");
       Check("Remembered consent and model share the DPAPI-bound credential record",File.Exists(GeminiAccessPath)&&GeminiReadAccess(GeminiReadKey()).Consent&&GeminiReadAccess(GeminiReadKey()).Model=="gemini-fixture"&&!Encoding.UTF8.GetString(File.ReadAllBytes(GeminiAccessPath)).Contains("gemini-fixture"));
       GeminiClearSession();
       // Reset all in-memory Gemini state: same persisted key and access record
       // used after a normal startup or installation update.
       Check("Native reinitialization restores the remembered permission and model",GeminiRefreshAccess()&&geminiAllow&&GeminiReadAccess(GeminiReadKey()).Model=="gemini-fixture");
       Check("Different credential cannot inherit permission",!GeminiReadAccess("fixture-different-key").Consent);
       GeminiState();
       stub.Mode="chat";
       await Eval("host('bumperGeminiChat',{request:-3600003,model:'gemini-fixture',prompt:'SYNTHETIC_REVIEWED_TEXT'})");await WaitGeminiResult(-3600003);
       Check("Chat request fixed endpoint, no key in URL/body",stub.Uri==GeminiRoot+"models/gemini-fixture:generateContent"&&stub.Method=="POST"&&stub.Key=="fixture-only-key"&&stub.Body.Contains("SYNTHETIC_REVIEWED_TEXT")&&!stub.Body.Contains("fixture-only-key"));
       await AssertUI("Answer excludes thought parts","qaGemini.some(x=>x.request===-3600003&&x.text==='FIXTURE_ANSWER')&&!JSON.stringify(qaGemini).includes('PRIVATE_THOUGHT')");
       int calls=stub.Calls;
       await Eval("host('bumperGeminiChat',{request:-3600004,model:'../invalid',prompt:'never sent'})");await WaitGeminiResult(-3600004);
       Check("Invalid model rejected without HTTP",stub.Calls==calls);
       using(var bitmap=new Bitmap(40,30)){
          using(var g=Graphics.FromImage(bitmap)){g.Clear(Color.White);g.DrawRectangle(Pens.Black,3,3,15,12);}
          string image="data:image/jpeg;base64,"+Convert.ToBase64String(BumperJpeg(bitmap));
          await Eval("host('bumperGeminiChat',{request:-3600005,model:'gemini-fixture',prompt:'SYNTHETIC_IMAGE',image:"+json.Serialize(image)+"})");await WaitGeminiResult(-3600005);
       }
       Check("Reviewed synthetic image uses inline JPEG and text",stub.Body.Contains("image/jpeg")&&stub.Body.Contains("inlineData")&&stub.Body.Contains("SYNTHETIC_IMAGE"));
       byte[] wav=GeminiSyntheticWav();Check("Bounded PCM WAV accepted",GeminiWavValid(wav)&&!GeminiWavValid(new byte[12]));
       string transcribed=await GeminiTranscribeWav(wav,"gemini-fixture",CancellationToken.None);
       Check("Actual native audio API uses inline WAV, speech-only prompt",transcribed=="FIXTURE_ANSWER"&&stub.Body.Contains("audio/wav")&&stub.Body.Contains("only human spoken dialogue")&&!stub.Body.Contains("fixture-only-key"));
       stub.Mode="redirect";await Eval("host('bumperGeminiModels',{request:-3600006})");await WaitGeminiResult(-3600006);
       await AssertUI("Redirect rejected","qaGemini.some(x=>x.request===-3600006&&x.error.includes('Перенаправление'))");
       stub.Mode="rate";await Eval("host('bumperGeminiChat',{request:-3600007,model:'gemini-fixture',prompt:'test'})");await WaitGeminiResult(-3600007);
       await AssertUI("Quota error explicit","qaGemini.some(x=>x.request===-3600007&&x.error.includes('Лимит'))");
       stub.Mode="empty";await Eval("host('bumperGeminiChat',{request:-3600008,model:'gemini-fixture',prompt:'test'})");await WaitGeminiResult(-3600008);
       await AssertUI("Empty filtered response handled","qaGemini.some(x=>x.request===-3600008&&x.error)");
       stub.Mode="slow";await Eval("host('bumperGeminiModels',{request:-3600009})");
       for(int i=0;i<60&&geminiRequest!=-3600009;i++)await Task.Delay(100);
       Check("Slow request active",geminiRequest==-3600009);
       await Eval("host('bumperGeminiCancel',{request:-3600999})");await Task.Delay(150);Check("Old cancellation ignored",geminiPending!=null&&!geminiPending.IsCancellationRequested);
       await Eval("host('bumperOfflineMode',{offline:true})");await WaitGeminiResult(-3600009);Check("Switching offline cancels active request",GeminiOfflineOnly()&&geminiPending==null);
       calls=stub.Calls;
       await Eval("host('bumperGeminiAllow',{allowed:true});host('bumperGeminiChat',{request:-3600010,model:'gemini-fixture',prompt:'never sent'})");await WaitGeminiResult(-3600010);
       Check("Offline cannot enable cloud or send HTTP",stub.Calls==calls&&!geminiAllow);
       bool videoDenied=false;try{await GeminiVideoModels(CancellationToken.None);}catch(InvalidOperationException){videoDenied=true;}Check("Offline blocks video network helper",videoDenied&&stub.Calls==calls);
       await Eval("host('bumperOfflineMode',{offline:false})");await WaitBackground("qaGeminiState.at(-1).allowed===true&&qaGeminiState.at(-1).model==='gemini-fixture'");
       Check("Offline switch retains remembered consent and model without allowing network offline",GeminiRefreshAccess()&&geminiAllow);
       await Eval("host('bumperGeminiAllow',{allowed:false})");await WaitBackground("qaGeminiState.at(-1).consent===false");
       GeminiClearSession();Check("Revocation persists across native reinitialization",!GeminiRefreshAccess()&&!geminiAllow);
       GeminiStoreKey("fixture-replacement-key",true);Check("Replacing key never inherits previous permission",!GeminiRefreshAccess()&&!geminiAllow);
       GeminiRemoveKey();Check("Remove clears key storage and native memory",!File.Exists(GeminiKeyPath)&&!GeminiConfigured());
       GeminiStoreKey("fixture-session-only",false);Check("Session-only key never written",!File.Exists(GeminiKeyPath)&&GeminiConfigured());GeminiClearSession();
       Check("Closing session forgets ephemeral key",!GeminiConfigured());
       Log("BUMPER GEMINI FIXTURE PASS");Close();
    }finally{if(!incognito)GeminiRemoveKey();geminiTestClient.Dispose();geminiTestClient=null;}
 }
}
#endif
