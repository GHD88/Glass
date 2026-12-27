using System;
using System.Net.Http;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    readonly HttpClient online=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(60),MaxResponseContentBufferSize=1024*1024};
    CancellationTokenSource hintsRequest,gemRequest;
    int hintToken;
    string gemKey="";
    int dockSpace=72;
    readonly System.Diagnostics.Stopwatch startup=System.Diagnostics.Stopwatch.StartNew();
    long shownAt,inputAt,firstPageAt;
    readonly System.Collections.Generic.Queue<string> problems=new System.Collections.Generic.Queue<string>();
    void RecordIssue(string name){
        if(incognito)return;
        if(problems.Count>=40)problems.Dequeue();
        problems.Enqueue(DateTime.Now.ToString("HH:mm:ss")+" · "+name);
    }
    void Diagnostics(){
        Send("diagnostics",new{version=Application.ProductVersion,runtime=ui.CoreWebView2.Environment.BrowserVersionString,os=Environment.OSVersion.Version.ToString(),shownAt,inputAt,firstPageAt,issues=problems.ToArray()});
    }
    void SetDock(int value){
        dockSpace=Math.Max(0,Math.Min(180,value));
        var s=Screen.FromControl(this);
        var bounds=s.Bounds;var area=s.WorkingArea;
        // A borderless monitor-sized window can trigger fullscreen handling
        // in auto-hide taskbars and third-party docks. Leave one physical edge pixel.
        MaximizedBounds=new Rectangle(area.Left-bounds.Left,area.Top-bounds.Top,area.Width,area.Height-(area==bounds?1:0));
    }
    void KeyPrompt(){
        using(var form=new Form{Text="Glass · Gemini API",StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(440,155),MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
            var field=new TextBox{Left=16,Top=62,Width=408,UseSystemPasswordChar=true,MaxLength=512};
            var ok=new Button{Text="Использовать",Left=290,Top=108,Width=134,Height=32,DialogResult=DialogResult.OK};
            var cancel=new Button{Text="Отмена",Left=184,Top=108,Width=100,Height=32,DialogResult=DialogResult.Cancel};
            form.Controls.AddRange(new Control[]{new Label{Left=16,Top=12,Width=408,Height=45,Text="Введите ключ Google AI Studio. Он останется в памяти этого окна до закрытия. Запросы могут тарифицироваться Google."},field,ok,cancel});
            form.AcceptButton=ok;form.CancelButton=cancel;
            if(form.ShowDialog(this)==DialogResult.OK&&field.Text.Trim().Length>0)gemKey=field.Text.Trim();
            field.Clear();Send("gemStatus",new{available=gemKey.Length>0});
        }
    }
    void CancelHints(Args a){if(hintsRequest!=null&&hintToken==Number(a,"token"))hintsRequest.Cancel();}
    async void Suggest(Args a){
        if(incognito||!ModeActive||FrameIconic()||!shellPresented)return;
        var q=Convert.ToString(a["text"]);
        if(q.Length<1||q.Length>64||!System.Text.RegularExpressions.Regex.IsMatch(q,@"\A[\p{L}\p{M}]+(?: +[\p{L}\p{M}]+)*\z"))return;
        if(hintsRequest!=null)hintsRequest.Cancel();
        hintToken=Number(a,"token");
        var token=hintToken;
        var request=hintsRequest=new CancellationTokenSource(3800);
        try{
            string engine=Convert.ToString(a["engine"]),url;
            switch(engine){
                case "Яндекс":url="https://suggest.yandex.ru/suggest-ff.cgi?part=";break;
                case "Bing":url="https://www.bing.com/osjson.aspx?query=";break;
                case "DuckDuckGo":url="https://duckduckgo.com/ac/?type=list&q=";break;
                case "Google":url="https://suggestqueries.google.com/complete/search?client=firefox&hl=ru&ie=utf-8&oe=utf-8&q=";break;
                default:return;
            }
            using(var response=await online.GetAsync(url+Uri.EscapeDataString(q),request.Token)){
                #if TEST
                Log("Hint status "+response.StatusCode);
#endif
                if(!response.IsSuccessStatusCode||request.IsCancellationRequested)return;
                var data=json.Deserialize<object[]>(Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()));
                var items=((IEnumerable)data[1]).Cast<object>().OfType<string>().Where(x=>x.Length<=160).Take(5).ToArray();
                if(hintsRequest==request&&!request.IsCancellationRequested&&ModeActive&&!FrameIconic())Send("webHints",new{token,engine,text=q,items});
            }
        }catch(Exception ex){
#if TEST
            Log("Hints "+ex.GetBaseException().GetType().Name);
#endif
            if(!request.IsCancellationRequested&&ex!=null)RecordIssue("Подсказки недоступны");
        }finally{if(hintsRequest==request)hintsRequest=null;request.Dispose();}
    }
    async void SendGem(Args a){
        if(gemRequest!=null||String.IsNullOrEmpty(gemKey)){
            Send("gemAnswer",new{answer="",error=gemRequest!=null?"Дождитесь остановки запроса":"Введите API-ключ",token=Number(a,"token")});return;
        }
        var cancel=gemRequest=new CancellationTokenSource();
        string error="Не удалось подключиться к Gemini",answer="";
        try{
            var model=Convert.ToString(a["model"]);
            if(!System.Text.RegularExpressions.Regex.IsMatch(model,@"^gemini-[a-zA-Z0-9.\-]{1,60}$"))throw new ArgumentException();
            var contents=((IEnumerable)a["turns"]).Cast<Args>().Take(21).Select(t=>new{role=Convert.ToString(t["role"])=="user"?"user":"model",parts=new[]{new{text=Convert.ToString(t["text"])}}}).ToArray();
            using(var msg=new HttpRequestMessage(HttpMethod.Post,"https://generativelanguage.googleapis.com/v1beta/models/"+model+":generateContent")){
                msg.Headers.Add("x-goog-api-key",gemKey);
                msg.Content=new StringContent(json.Serialize(new{contents}),Encoding.UTF8,"application/json");
                using(var response=await online.SendAsync(msg,cancel.Token)){
                    int code=(int)response.StatusCode;
                    if(!response.IsSuccessStatusCode)error=code==429?"Лимит запросов Gemini":code==404?"Модель не найдена":code==403||code==400?"Проверьте ключ, модель и доступ":"Ошибка Google · "+code;
                    else{
                        error="Gemini не вернул текст";
                        var body=json.Deserialize<Args>(await response.Content.ReadAsStringAsync());
                        var first=(Args)((IList)body["candidates"])[0];
                        var parts=(IEnumerable)((Args)first["content"])["parts"];
                        answer=String.Concat(parts.Cast<Args>().Where(t=>t.ContainsKey("text")&&!t.ContainsKey("thought")).Select(t=>Convert.ToString(t["text"])));
                    }
                }
            }
        }catch(OperationCanceledException){error=cancel.IsCancellationRequested?"Запрос отменён":"Истекло время ожидания";}
        catch(Exception){}
        finally{gemRequest=null;cancel.Dispose();}
        Send("gemAnswer",new{answer,error,token=Number(a,"token")});
    }
}
