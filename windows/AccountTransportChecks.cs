#if TEST
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
sealed partial class Glass {
    // Read-only provider discovery on a disposable profile. No login or account creation.
    async Task AccountLiveFixture(){
        Check("Disposable profile",DeviceRoot==System.IO.Path.Combine(Root,"testing")&&accountToken==null);
        await Eval("dismiss();accountPanel(false)");
        for(int i=0;i<220&&await Eval("glassIdentityCache!==null")!="true";i++)await Task.Delay(100);
        Log("Providers "+await Eval("[glassIdentityCache?.status,glassIdentityCache?.network]"));
        await AssertUI("Real provider discovery","glassIdentityCache.status===200&&!!glassIdentityCache.providers.google&&!!$('glassIdentityOptions')");
        await Eval("$('glassIdentityOptions').lastElementChild.click()");
        for(int i=0;i<220&&await Eval("glassIdentityRequest===null")!="true";i++)await Task.Delay(100);
        await AssertUI("Manual connectivity check","$('glassIdentityStatus').textContent.includes('доступен')&&!glassLogin");
        await WindowPreview("CheckServer");
        Log("ACCOUNT LIVE PASS");Close();
    }
    sealed class SampleService : HttpMessageHandler {
        public int calls;
        public int initial;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
            if(req.RequestUri.Host!="sample.invalid"||req.Headers.ExpectContinue==true)throw new InvalidOperationException();
            if(++calls==1&&initial==0)throw new HttpRequestException("reset",new WebException("test",WebExceptionStatus.ConnectionClosed));
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)(calls==1?initial:200)));
        }
    }
    async Task AccountTransportFixture(){
        foreach(bool safe in new[]{true,false})foreach(int code in new[]{502,503,504,401,409,429,0}){
            var service=new SampleService{initial=code};
            int expected=safe&&(AccountTransient(code)||code==0)?200:code;
            using(var client=new HttpClient(service)){
                try{
                    using(var result=await PostAccountJson(client,new Uri("https://sample.invalid/api/account"),"{}",safe,null,CancellationToken.None)){
                        Check("Response "+code+" safe="+safe,(int)result.StatusCode==expected&&service.calls==(expected==200?2:1));
                    }
                }catch(HttpRequestException e){Check("No duplicate registration",!safe&&code==0&&service.calls==1&&NetworkFailureCode(e)=="reset");}
            }
        }
        await AssertUI("Name resolution and reset are distinct","glassConnectionError({network:'reset'})!==glassConnectionError({network:'dns'})");
        Log("ACCOUNT TRANSPORT PASS");Close();
    }
}
#endif
