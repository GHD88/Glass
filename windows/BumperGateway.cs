using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    // Optional OpenAI-compatible gateway, explicitly configured in the assistant.
    // The browser never discovers or reads keys from another app. HTTP remains
    // loopback-only; the gateway itself may forward reviewed text to a provider.
    const string GatewayRoot = "http://127.0.0.1:31415/v1/";
    const int GatewayMaxBody = 1024*1024;
    static readonly Regex GatewayModelId = new Regex(@"^[A-Za-z0-9][A-Za-z0-9_.:/@-]{0,159}$", RegexOptions.CultureInvariant);
    static readonly Regex GatewayToken = new Regex(@"^[\x21-\x7e]{1,1024}$", RegexOptions.CultureInvariant);
    static readonly HttpClient bumperGatewayClient = MakeBumperGatewayClient();
    static HttpClient MakeBumperGatewayClient() {
        var handler = new HttpClientHandler {
            AllowAutoRedirect=false, UseProxy=false, UseCookies=false,
            UseDefaultCredentials=false, AutomaticDecompression=DecompressionMethods.None
        };
        return new HttpClient(handler) { Timeout=TimeSpan.FromSeconds(110) };
    }
    int bumperGatewayId;
    bool bumperGatewayCloseWired;
#if TEST
    HttpClient bumperGatewayTestClient;
#endif
    CancellationTokenSource bumperGatewayPending;
    bool bumperGatewayAllowed,bumperGatewayPageScoped;
    void BumperGatewayRevoke(){
        bumperGatewayAllowed=false;
        if(bumperGatewayPending!=null)bumperGatewayPending.Cancel();
    }
    bool BumperGatewayNetworkAllowed(){return bumperGatewayAllowed&&GeminiAvailable();}

    static bool GatewayRequestId(int id) { return id<=-3500000 && id>=-2100000000; }
    static bool GatewayArg(Args a,string key,int max,out string value) {
        object item; value="";
        if(!a.TryGetValue(key,out item))return false;
        value=item as string;
        return value!=null && value.Length<=max;
    }
    static bool GatewayKeyValid(string key) { return key!=null && (key.Length==0 || GatewayToken.IsMatch(key)); }
    static bool GatewayModelValid(string model) { return model!=null && GatewayModelId.IsMatch(model); }

    static async Task<string> ReadGatewayBody(HttpResponseMessage response,CancellationToken cancel) {
        if(response.Content==null)throw new IOException("Empty response");
        var length=response.Content.Headers.ContentLength;
        if(length.HasValue&&(length.Value<0||length.Value>GatewayMaxBody))throw new IOException("Response too large");
        // ResponseHeadersRead is not a body deadline. Close the response on
        // cancellation so a stalled or hostile provider cannot hold the request.
        using(cancel.Register(()=>{try{response.Dispose();}catch{}}))
        using(var stream=await response.Content.ReadAsStreamAsync())
        using(var buffer=new MemoryStream()) {
            var data=new byte[8192];
            while(true) {
                cancel.ThrowIfCancellationRequested();
                int n=await stream.ReadAsync(data,0,data.Length,cancel);
                cancel.ThrowIfCancellationRequested();
                if(n==0)break;
                if(buffer.Length+n>GatewayMaxBody)throw new IOException("Response too large");
                buffer.Write(data,0,n);
            }
            return new UTF8Encoding(false,true).GetString(buffer.ToArray());
        }
    }
    static object GatewayField(object v,string name) {
        var dict=v as Dictionary<string,object>; object x;
        return dict!=null && dict.TryGetValue(name,out x)?x:null;
    }
    static object[] GatewayArray(object value) {
        var array=value as object[];if(array!=null)return array;var list=value as System.Collections.ArrayList;return list==null?new object[0]:list.ToArray();
    }
    static string[] GatewayParseModels(object root) {
        return GatewayArray(GatewayField(root,"data"))
            .Take(1000).Select(x=>GatewayField(x,"id") as string)
            .Where(GatewayModelValid).Distinct(StringComparer.Ordinal).Take(120).ToArray();
    }
    static string GatewayParseText(object root) {
        var choices=GatewayArray(GatewayField(root,"choices"));
        if(choices.Length==0)return null;
        string content=GatewayField(GatewayField(choices[0],"message"),"content") as string;
        return !String.IsNullOrWhiteSpace(content)&&content.Length<=50000?content:null;
    }
    async void BumperGateway(string command,Args a) {
        if(command=="bumperGatewayAllow"){
            if(VideoBool(a,"allowed")&&GeminiAvailable())bumperGatewayAllowed=true;
            else BumperGatewayRevoke();
            return;
        }
        int request=Number(a,"request");
        if(!GatewayRequestId(request))return;
        if(command=="bumperGatewayCancel") {
            if(bumperGatewayPending!=null&&bumperGatewayId==request)bumperGatewayPending.Cancel();
            return;
        }
        bool chat=command=="bumperGatewayChat";
        if(!chat&&command!="bumperGatewayModels")return;
        if(!BumperGatewayNetworkAllowed()||!VideoBool(a,"consent")||!BumperPageContextAllowed(a)){
            Send("bumperGatewayResult",new{request,error="Сначала разрешите шлюз и выбранный контекст в обычном активном окне."});return;
        }
        int grant=aiAccessEpoch;
        string key,model="",prompt="";
        if(!GatewayArg(a,"key",1024,out key)||!GatewayKeyValid(key)||
            (chat&&(!GatewayArg(a,"model",160,out model)||!GatewayModelValid(model)||!GatewayArg(a,"prompt",24000,out prompt)||String.IsNullOrWhiteSpace(prompt)))) {
            Send("bumperGatewayResult",new {request,error="Проверьте выбранную модель, текст и ключ шлюза."});return;
        }
        if(bumperGatewayPending!=null) {
            Send("bumperGatewayResult",new {request,error="Другой запрос уже выполняется. Дождитесь ответа или остановите его."});return;
        }
        if(!bumperGatewayCloseWired){bumperGatewayCloseWired=true;FormClosed+=delegate{BumperGatewayRevoke();};}
        var cts=new CancellationTokenSource();
        bumperGatewayPending=cts;bumperGatewayId=request;bumperGatewayPageScoped=BumperPageScoped(a);
        cts.CancelAfter(TimeSpan.FromSeconds(chat?100:15));
        try {
            var endpoint=GatewayRoot+(chat?"chat/completions":"models");
            using(var req=new HttpRequestMessage(chat?HttpMethod.Post:HttpMethod.Get,endpoint)) {
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                if(key.Length>0) req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
                if(chat) {
                    var payload=json.Serialize(new {
                        model, messages=new[]{new {role="user",content=prompt}},
                        stream=false, max_tokens=1024
                    });
                    req.Content=new StringContent(payload,Encoding.UTF8,"application/json");
                }
                var client=bumperGatewayClient;
#if TEST
                if(bumperGatewayTestClient!=null)client=bumperGatewayTestClient;
#endif
                if(!BumperGatewayNetworkAllowed()||!BumperPageContextAllowed(a)||bumperGatewayPageScoped&&grant!=aiAccessEpoch)throw new OperationCanceledException();
                using(var response=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,cts.Token)) {
                    if(!response.IsSuccessStatusCode) {
                        var status=(int)response.StatusCode;
                        string error=status==401||status==403?"Шлюз отклонил запрос. Проверьте настройку и ключ.":
                            status==429?"Лимит провайдера исчерпан. Попробуйте позже.":
                            status>=300&&status<400?"Перенаправление шлюза отклонено.":
                            "Шлюз ответил HTTP "+status+". Проверьте выбранного провайдера.";
                        Send("bumperGatewayResult",new {request,error});return;
                    }
                    string body=await ReadGatewayBody(response,cts.Token);
                    if(cts.IsCancellationRequested||!BumperGatewayNetworkAllowed()||!BumperPageContextAllowed(a)||bumperGatewayPageScoped&&grant!=aiAccessEpoch)return;
                    object root=json.DeserializeObject(body);
                    if(chat) {
                        string text=GatewayParseText(root);
                        if(text==null)Send("bumperGatewayResult",new {request,error="Ответ шлюза пустой или имеет неподдерживаемый формат."});
                        else Send("bumperGatewayResult",new {request,text});
                    } else {
                        string[] models=GatewayParseModels(root);
                        Send("bumperGatewayResult",new {request,models});
                    }
                }
            }
        } catch(OperationCanceledException) {
            Send("bumperGatewayResult",new {request,error="Запрос остановлен или истёк срок ожидания."});
        } catch(Exception) {
            // Do not log request content or provider responses: they can contain
            // credentials, private text, or a remote provider's diagnostic data.
            Send("bumperGatewayResult",new {request,error="Нет ответа от локального шлюза. Проверьте FreeLLMAPI и провайдера."});
        } finally {
            if(Object.ReferenceEquals(bumperGatewayPending,cts)) {
                bumperGatewayPending=null;bumperGatewayId=0;bumperGatewayPageScoped=false;
            }
            cts.Dispose();
        }
    }
}
