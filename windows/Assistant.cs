using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Text;
using Args = System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    readonly HttpClient localClient=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false}){
        BaseAddress=new Uri("http://127.0.0.1:11434/"),Timeout=TimeSpan.FromMinutes(4),MaxResponseContentBufferSize=2000000
    };
    CancellationTokenSource generation;
    HashSet<string> modelNames=new HashSet<string>();
    sealed class ModelInfo {
        public string name {get;set;}
        public string remote_host {get;set;}
        public string remote_model {get;set;}
    }
    sealed class Models {public ModelInfo[] models {get;set;}}
    sealed class Reply {public Dictionary<string,string> message {get;set;}}
    async void Local(string command,Args a) {
        if(command=="cancelLocal"){if(generation!=null)generation.Cancel();return;}
        if(generation!=null)return;
        var source=generation=new CancellationTokenSource();
        try{
            if(command=="models"){
                using(var response=await localClient.GetAsync("api/tags",source.Token)){
                    response.EnsureSuccessStatusCode();
                    var models=json.Deserialize<Models>(await response.Content.ReadAsStringAsync()).models;
                    modelNames=new HashSet<string>(models.Where(m=>!String.IsNullOrEmpty(m.name)&&
                        String.IsNullOrEmpty(m.remote_host)&&String.IsNullOrEmpty(m.remote_model)&&
                        !m.name.ToLowerInvariant().Contains("cloud")).Select(m=>m.name));
                    Send("local",new{models=modelNames.ToArray()});
                }
            }else{
                var name=Convert.ToString(a["model"]);
                if(!modelNames.Contains(name))throw new ArgumentException();
                var messages=new List<object>();
                foreach(Args item in (System.Collections.ArrayList)a["turns"]){
                    var role=Convert.ToString(item["role"]);var text=Convert.ToString(item["content"]);
                    if((role!="user"&&role!="assistant")||text.Length>32000||messages.Count>=9)throw new ArgumentException();
                    messages.Add(new{role,content=text});
                }
                var payload=json.Serialize(new{model=name,messages,stream=false,options=new{num_predict=1536}});
                using(var body=new StringContent(payload,Encoding.UTF8,"application/json"))
                using(var response=await localClient.PostAsync("api/chat",body,source.Token)){
                    response.EnsureSuccessStatusCode();
                    var result=json.Deserialize<Reply>(await response.Content.ReadAsStringAsync());
                    var answer=result.message["content"];
                    if(String.IsNullOrWhiteSpace(answer))throw new InvalidDataException();
                    Send("local",new{answer});
                }
            }
        }catch(OperationCanceledException){Send("local",new{error=source.IsCancellationRequested?"Запрос остановлен":"Время ожидания истекло"});}
        catch(Exception){Send("local",new{error=command=="models"?"Ollama недоступна. Запустите её на этом компьютере и обновите список моделей.":"Модель не ответила. Проверьте Ollama и попробуйте ещё раз."});}
        finally{generation=null;source.Dispose();}
    }

    async void ExtractTabs(Args a){
        int epoch=aiAccessEpoch;
        var parts=new List<object>();
        try{
            foreach(Args item in (System.Collections.ArrayList)a["sources"]){
                if(!aiPageAccess||epoch!=aiAccessEpoch)return;
                Page p;
                int id=Number(item,"id");
                if(id<1||parts.Count>=4||!pages.TryGetValue(id,out p)||!p.loaded||p.loading||p.view.IsDisposed)break;
                var c=p.view.CoreWebView2;
                string url=c.Source;
                if(url!=Convert.ToString(item["uri"])||!IsWeb(url))break;
                bool asleep=c.IsSuspended;
                if(asleep)c.Resume();
                try{
                    var data=await c.ExecuteScriptAsync("(()=>{const root=document.querySelector('article,main,[role=main]')||document.body;return (root?.innerText||'').trim().slice(0,2801)})()");
                    if(p.view.IsDisposed||c.Source!=url)break;
                    string text=json.Deserialize<string>(data);
                    if(String.IsNullOrWhiteSpace(text))break;
                    bool cut=text.Length>2800;
                    if(cut)text=text.Substring(0,Char.IsHighSurrogate(text[2799])?2799:2800);
                    parts.Add(new{id,text,cut});
                }finally{if(asleep&&!p.view.IsDisposed)Suspend(p,false);}
            }
        }catch(Exception){parts.Clear();}
        if(aiPageAccess&&epoch==aiAccessEpoch)Send("extracted",new{parts,token=Number(a,"token")});
    }
}
