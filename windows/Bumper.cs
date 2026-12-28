using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    // All methods below are reachable solely from the trusted shell dispatcher
    // or a native context-menu click. No arbitrary page or OS command is accepted.
    bool bumperBusy;
    CancellationTokenSource bumperCancel;
    bool bumperImagePageScoped;
    // Keep page-derived material separate from user-typed text and chosen
    // local files. Refuse stale or revoked context at every provider boundary.
    static bool BumperPageScoped(Args a){return a.ContainsKey("pageTab")||a.ContainsKey("pageUri");}
    bool BumperPageContextAllowed(Args a){
        if(!BumperPageScoped(a))return true;
        try{
            int id=Number(a,"pageTab");string uri=ArcString(a,"pageUri",8192);Page p;
            return aiPageAccess&&ModeActive&&!resetting&&!Frame.profileBlocked&&!Frame.profilePromptOpen&&id>0&&IsWeb(uri)&&
                pages.TryGetValue(id,out p)&&p.loaded&&!p.loading&&!p.view.IsDisposed&&p.view.CoreWebView2!=null&&
                String.Equals(p.view.CoreWebView2.Source,uri,StringComparison.Ordinal);
        }catch{return false;}
    }
    void CancelAiPageRequests(){
        if(bumperImagePageScoped&&bumperCancel!=null)bumperCancel.Cancel();
        if(bumperGatewayPageScoped&&bumperGatewayPending!=null)bumperGatewayPending.Cancel();
        if(geminiPageScoped)GeminiCancel();
        if(arcPageScoped&&arcCancel!=null)arcCancel.Cancel();
    }
    const int BumperRequestMin=-4000000,BumperRequestMax=-3500001;
    static bool BumperRequest(int id){return id>=BumperRequestMin&&id<=BumperRequestMax;}

    async Task<Args> BumperReadMaterial(Page p,string uri,ulong nav,string kind){
        if(!CanReadForAI())return null;
        int epoch=aiAccessEpoch;
        if(!ArcPage(p)||!ArcCurrent(p,nav,uri))return null;
        var c=p.view.CoreWebView2;
        string script;
        const string selection=@"(()=>{const active=document.activeElement,sel=getSelection();
          if(!sel||sel.isCollapsed||!sel.anchorNode||!sel.focusNode||active?.matches('input,textarea,[contenteditable=true],[contenteditable=plaintext-only]'))return {text:'',cut:false};
          const protectedNode=n=>((n.nodeType===1?n:n.parentElement)?.closest('input,textarea,form,[contenteditable],[autocomplete=password],[autocomplete=current-password],[autocomplete=new-password]'));
          if(protectedNode(sel.anchorNode)||protectedNode(sel.focusNode))return {text:'',cut:false};
          const range=sel.getRangeAt(0),part=range.cloneContents();if(part.querySelector('input,textarea,form,[contenteditable]'))return {text:'',cut:false};
          const text=String(sel).trim();return {text:text.slice(0,12000),cut:text.length>12000};})()";
        const string page=@"(()=>{const root=document.querySelector('article,main,[role=main]')||document.body;if(!root)return {text:'',cut:false};
          const walker=document.createTreeWalker(root,NodeFilter.SHOW_TEXT);let count=0,text='',node;
          while((node=walker.nextNode())&&++count<=7000&&text.length<12000){
            const parent=node.parentElement;if(!parent||parent.closest('script,style,noscript,input,textarea,form,[contenteditable],[hidden],[aria-hidden=true]')||parent.getClientRects().length===0)continue;
            const css=getComputedStyle(parent);if(css.visibility==='hidden'||css.visibility==='collapse'||css.display==='none')continue;
            const v=String(node.nodeValue||'').trim();if(v)text+=v+'\n';
          }
          return {text:text.slice(0,12000),cut:count>7000||text.length>12000};})()";
        const string captions=@"(()=>{let out=[],seen=new Set(),length=0;
           const stamp=s=>{const t=Math.max(0,Math.floor(s||0));return String(Math.floor(t/60)).padStart(2,'0')+':'+String(t%60).padStart(2,'0')};
           for(const m of document.querySelectorAll('video,audio'))for(const t of m.textTracks){
             if(t.mode==='disabled'||!t.cues||!['captions','subtitles'].includes(t.kind))continue;
             for(const q of t.cues){if(typeof q.text!=='string')continue;
               const line='['+stamp(q.startTime)+'] '+q.text.trim().replace(/<[^>]*>/g,'');if(seen.has(line))continue;
               seen.add(line);out.push(line);length+=line.length;if(out.length>=300||length>=12000)return {text:out.join('\n').slice(0,12000),cut:true};}
           }
           return {text:out.join('\n'),cut:false};})()";
        switch(kind){
            case "selection":script=selection;break;
            case "page":script=page;break;
            case "caption":script=captions;break;
            default:return null;
        }
        try{
            var data=json.Deserialize<Args>(await c.ExecuteScriptAsync(script));
            if(epoch!=aiAccessEpoch||!ArcCurrent(p,nav,uri)||data==null)return null;
            return data;
        }catch(Exception){return null;}
    }
    static string BumperText(Args a){
        return a==null?"":ArcString(a,"text",12000);
    }
    static bool BumperCut(Args a){object raw;return a!=null&&a.TryGetValue("cut",out raw)&&raw is bool&&(bool)raw;}
    async void BumperRead(Page p,Args a){
        int request=Number(a,"request");
        if(!BumperRequest(request))return;
        if(!ArcPage(p)){Send("bumperContext",new{request,error="Откройте загруженную веб-страницу."});return;}
        string uri=ArcString(a,"uri",8192),kind=ArcString(a,"kind",20);
        ulong nav=p.navigation;
        if(p.view.CoreWebView2.Source!=uri){Send("bumperContext",new{request,error="Страница изменилась."});return;}
        var data=await BumperReadMaterial(p,uri,nav,kind);
        if(data==null){Send("bumperContext",new{request,error="Не удалось получить выбранный материал."});return;}
        Send("bumperContext",new{request,uri,tabId=p.id,text=BumperText(data),cut=BumperCut(data)});
    }
    void BumperAttach(Page p,CoreWebView2 c,CoreWebView2Environment env){
        c.ContextMenuRequested+=(s,e)=>{
            if(!ArcPage(p)||e.ContextMenuTarget.IsEditable)return;
            string uri=c.Source;ulong nav=p.navigation;
            // Do not read selection just to populate the context menu.
            bool selected=String.Equals(e.ContextMenuTarget.Kind.ToString(),"SelectedText",StringComparison.Ordinal);
            var actions=selected?
                new[]{new[]{"explain","Glass AI · Объяснить выделенное"},new[]{"translate","Glass AI · Перевести выделенное"},new[]{"rewrite","Glass AI · Улучшить выделенное"}}:
                new[]{new[]{"summary","Glass AI · Пересказать страницу"}};
            foreach(var pair in actions){
                string kind=pair[0];var entry=env.CreateContextMenuItem(pair[1],null,CoreWebView2ContextMenuItemKind.Command);
                entry.CustomItemSelected+=async delegate{
                    try{
                        if(!ArcCurrent(p,nav,uri))return;
                        if(kind=="summary"){
                            if(CanReadForAI())Send("bumperSiteContext",new{kind,uri,tabId=p.id});
                            return;
                        }
                        var data=await BumperReadMaterial(p,uri,nav,"selection");
                        if(data==null||!ArcCurrent(p,nav,uri))return;
                        string text=BumperText(data);
                        if(String.IsNullOrWhiteSpace(text)){Note("Выделите обычный текст страницы.");return;}
                        Send("bumperContextDirect",new{kind,uri,tabId=p.id,text,cut=BumperCut(data)});
                    }catch(Exception){Note("Не удалось получить материал для помощника.");}
                };
                e.MenuItems.Add(entry);
            }
        };
    }
    static byte[] BumperJpeg(Image image,int max=1600){
        if(image.Width<1||image.Height<1||(long)image.Width*image.Height>36000000)throw new IOException();
        double scale=Math.Min(1,Math.Min(max/(double)image.Width,max/(double)image.Height));
        using(var output=new Bitmap(Math.Max(1,(int)Math.Round(image.Width*scale)),Math.Max(1,(int)Math.Round(image.Height*scale)),PixelFormat.Format24bppRgb))
        using(var g=Graphics.FromImage(output))using(var stream=new MemoryStream()){
            g.Clear(Color.White);g.DrawImage(image,0,0,output.Width,output.Height);output.Save(stream,ImageFormat.Jpeg);
            if(stream.Length>2100000)throw new IOException();return stream.ToArray();
        }
    }
    static byte[] BumperDecodeImage(string data){
        const string prefix="data:image/jpeg;base64,";
        if(String.IsNullOrEmpty(data)||data.Length>3000000||!data.StartsWith(prefix,StringComparison.Ordinal))throw new IOException();
        byte[] bytes=Convert.FromBase64String(data.Substring(prefix.Length));
        // No local file access, no SVG or URLs; only a bounded decoded bitmap.
        if(bytes.Length<10||bytes.Length>2200000||bytes[0]!=255||bytes[1]!=216||bytes[2]!=255)throw new IOException();
        using(var ms=new MemoryStream(bytes,false))using(var image=Image.FromStream(ms,false,true)){
            if(image.Width>1600||image.Height>1600)throw new IOException();
            return BumperJpeg(image);
        }
    }
    async void BumperCapture(Page p,Args a){
        if(!CanReadForAI())return;
        int epoch=aiAccessEpoch;
        int request=Number(a,"request");
        if(!BumperRequest(request))return;
        string uri=ArcString(a,"uri",8192);
        if(bumperBusy||!ArcPage(p)||p.view.CoreWebView2.Source!=uri||p.view.Width<2||p.view.Height<2||(long)p.view.Width*p.view.Height>22000000){
            Send("bumperImage",new{request,error="Снимок недоступен. Откройте видимую страницу."});return;
        }
        ulong nav=p.navigation;bumperBusy=true;
        try{
            using(var data=new MemoryStream()){
                await p.view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,data);
                if(epoch!=aiAccessEpoch||!ArcCurrent(p,nav,uri)||data.Length>96L*1024*1024||data.Length<10)throw new IOException();
                data.Position=0;using(var image=Image.FromStream(data,false,true)){
                    var jpeg=BumperJpeg(image);
                    if(!ArcCurrent(p,nav,uri))throw new IOException();
                    Send("bumperImage",new{request,tabId=p.id,uri,image="data:image/jpeg;base64,"+Convert.ToBase64String(jpeg)});
                }
            }
        }catch(Exception){Send("bumperImage",new{request,error="Не удалось получить снимок текущей вкладки."});}
        finally{bumperBusy=false;}
    }
    async void BumperImageTask(string command,Args a){
        int request=Number(a,"request");if(!BumperRequest(request))return;
        if(command=="bumperCancel"){if(bumperCancel!=null)bumperCancel.Cancel();return;}
        if(bumperBusy||arcBusy||generation!=null){Send("bumperResult",new{request,error="Другой инструмент уже занят."});return;}
        if(!BumperPageContextAllowed(a)){Send("bumperResult",new{request,error="Разрешение чтения вкладок отозвано или страница изменилась."});return;}
        bumperBusy=true;bumperImagePageScoped=BumperPageScoped(a);int grant=aiAccessEpoch;var cancel=bumperCancel=new CancellationTokenSource();
        byte[] image=null;
        try{
            image=BumperDecodeImage(ArcString(a,"image",3000000));
            if(command=="bumperOcr"){
                var text=await ArcRecognize(image,cancel.Token);
                if(cancel.IsCancellationRequested||!BumperPageContextAllowed(a)||bumperImagePageScoped&&grant!=aiAccessEpoch)return;
                Send("bumperResult",new{request,text=text??""});return;
            }
            if(command!="bumperImageChat")throw new ArgumentException();
            string prompt=ArcString(a,"prompt",24000),name=ArcString(a,"model",200);
            if(String.IsNullOrWhiteSpace(prompt)||!arcModels.Contains(name))throw new ArgumentException();
            // The chosen image and reviewed prompt go only to fixed loopback
            // Ollama; cloud aliases were filtered by the existing arcModels list.
            var msg=new Dictionary<string,object>{{"role","user"},{"content",prompt},{"images",new[]{Convert.ToBase64String(image)}}};
            var payload=json.Serialize(new{model=name,messages=new[]{msg},stream=false,options=new{num_predict=1536}});
            using(var body=new StringContent(payload,Encoding.UTF8,"application/json"))
            using(var resp=await localClient.PostAsync("api/chat",body,cancel.Token)){
                resp.EnsureSuccessStatusCode();var reply=json.Deserialize<Reply>(await resp.Content.ReadAsStringAsync());
                var text=reply.message["content"];if(String.IsNullOrWhiteSpace(text)||text.Length>24000)throw new IOException();
                if(cancel.IsCancellationRequested||!BumperPageContextAllowed(a)||bumperImagePageScoped&&grant!=aiAccessEpoch)return;
                Send("bumperResult",new{request,text});
            }
        }catch(OperationCanceledException){Send("bumperResult",new{request,error="Операция отменена."});}
        catch(Exception){Send("bumperResult",new{request,error=command=="bumperOcr"?"OCR недоступно. Проверьте языки распознавания в Windows.":"Модель не ответила или не поддерживает изображения."});}
        finally{if(image!=null)Array.Clear(image,0,image.Length);bumperImagePageScoped=false;bumperCancel=null;cancel.Dispose();bumperBusy=false;}
    }
}
