using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net.Http;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    sealed class Translation {
        public string language;
        public GoogleSession client;
        public readonly CancellationTokenSource stop=new CancellationTokenSource();
    }
    readonly Dictionary<int,Translation> translations=new Dictionary<int,Translation>();
    // A document-scoped client avoids keeping a renderer alive for every translated tab.
    // Show an isolated WebView only when Google redirects to an interactive check.
    sealed class GoogleSession : IDisposable {
        readonly Glass host;
        WebView2 browser;
        readonly int tabId;
        public bool waiting;
        readonly bool interactive;
        public GoogleSession(Glass host,int tabId,bool interactive=true){this.host=host;this.tabId=tabId;this.interactive=interactive;}
        public void Place(){
            if(browser==null||browser.IsDisposed)return;
            Rectangle area;
            if(waiting&&host.layout.TryGetValue(-3,out area)&&host.layout.ContainsKey(tabId)&&host.foreground.Contains(tabId)){
                browser.Bounds=area;browser.Visible=true;browser.BringToFront();
            }else browser.Visible=false;
        }
        readonly HttpClient http=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){
            Timeout=TimeSpan.FromSeconds(18),MaxResponseContentBufferSize=1024*1024
        };
        public void Dispose(){http.Dispose();if(browser!=null)browser.Dispose();}
        public async Task<string> Fetch(string url,CancellationToken cancel){
            if(browser==null){
                using(var reply=await http.GetAsync(url,cancel)){
                    if((int)reply.StatusCode==429)throw new IOException("RateLimited");
                    if(reply.IsSuccessStatusCode)return await reply.Content.ReadAsStringAsync();
                    var redirect=reply.Headers.Location;
                    if((int)reply.StatusCode<300||(int)reply.StatusCode>=400||redirect==null||!redirect.IsAbsoluteUri||
                       redirect.Scheme!="https"||!redirect.IsDefaultPort||
                       !(redirect.Host=="consent.google.com"||redirect.Host=="www.google.com"&&redirect.AbsolutePath.StartsWith("/sorry/")))
                        throw new IOException("Translation unavailable");
                }
                if(!interactive)throw new IOException("Google requires confirmation");
                var env=await host.content;
                cancel.ThrowIfCancellationRequested();
                browser=new WebView2{Visible=false,Size=new Size(640,480)};
                host.surface.Controls.Add(browser);
                var options=env.CreateCoreWebView2ControllerOptions();
                options.ProfileName="Translate"+(host.incognito?"Private":"Regular");
                options.IsInPrivateModeEnabled=true;
                await browser.EnsureCoreWebView2Async(env,options);
                var c=browser.CoreWebView2;
                c.Settings.AreHostObjectsAllowed=false;
                c.Settings.IsWebMessageEnabled=false;
                c.Settings.AreDevToolsEnabled=false;
                c.NewWindowRequested+=(s,e)=>{e.Handled=true;};
                c.NavigationStarting+=(s,e)=>{
                    Uri u;
                    if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out u)||u.Scheme!="https"||!u.IsDefaultPort||
                       (u.Host!="translate.googleapis.com"&&u.Host!="www.google.com"&&u.Host!="consent.google.com"))e.Cancel=true;
                };
            }
            cancel.ThrowIfCancellationRequested();
            var core=browser.CoreWebView2;
            var done=new TaskCompletionSource<bool>();
            EventHandler<CoreWebView2NavigationCompletedEventArgs> completed=(s,e)=>{
#if TEST
                host.Log("Google request "+e.HttpStatusCode+" "+e.WebErrorStatus+" "+new Uri(core.Source).Host);
#endif
                var current=new Uri(core.Source);
                if(current.Host=="www.google.com"&&current.AbsolutePath.StartsWith("/sorry/")||current.Host=="consent.google.com"){
                    if(!waiting){
                        waiting=true;
                        host.Send("pageTranslation",new{tabId,language=host.translations.ContainsKey(tabId)?host.translations[tabId].language:"",phase="verify",domain=current.Host});
                        host.Note("Google ограничил запросы. Откройте «Перевод» для проверки.");
                    }
                    return;
                }
                if(e.HttpStatusCode==429)done.TrySetException(new IOException("RateLimited"));
                else done.TrySetResult(e.IsSuccess);
            };
            core.NavigationCompleted+=completed;
            try{
                core.Navigate(url);
                if(await Task.WhenAny(done.Task,Task.Delay(18000,cancel))!=done.Task){
                    if(!waiting||await Task.WhenAny(done.Task,Task.Delay(180000,cancel))!=done.Task)throw new IOException();
                }
                if(!await done.Task)throw new IOException();
                if(waiting){waiting=false;browser.Visible=false;}
                cancel.ThrowIfCancellationRequested();
                if(!core.Source.StartsWith("https://translate.googleapis.com/translate_a/single?",StringComparison.Ordinal)){
                    throw new InvalidDataException("Google requires confirmation");
                }
                string body=await core.ExecuteScriptAsync("document.querySelector('pre')?.textContent||document.body.textContent");
                return host.json.Deserialize<string>(body);
            }finally{if(!browser.IsDisposed)core.NavigationCompleted-=completed;}
        }
    }
    void ForgetTranslation(int id){
        Translation running;
        if(!translations.TryGetValue(id,out running))return;
        translations.Remove(id);running.stop.Cancel();
        Send("pageTranslation",new{tabId=id,language="",phase="original"});
    }
    // Only the visible text nodes of the current document are eligible. No HTML,
    // input values, scripts or form fields go to the translation service.
    const string CollectText=@"(()=>{
        const state=window.__glassTextSession;
        if(!state||!document.body)return [];
        if(!state.dirty)return [];
        state.dirty=false;
        for(const node of state.memory.keys())if(!node.isConnected)state.memory.delete(node);
        const walker=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT);
        let n,total=0;
        const batch=[];
        state.pending=[];
        while((n=walker.nextNode())){
            const p=n.parentElement,s=n.data.trim();
            if(!p||!s||!/\p{L}/u.test(s)||s.length>1700||p.isContentEditable||
                p.closest('input,textarea,select,script,style,svg,noscript,code,pre,form,[translate=no],.notranslate,[hidden],[aria-hidden=true],[role=textbox]'))continue;
            const prev=state.memory.get(n);
            if(prev&&prev.after===n.data)continue;
            const box=p.getBoundingClientRect();
            if(!box.width||!box.height||box.bottom<0||box.top>innerHeight+250||box.left>innerWidth||box.right<0||getComputedStyle(p).visibility!=='visible')continue;
            if(total+s.length>1750||batch.length>=45){state.dirty=true;break;}
            total+=s.length+1;
            batch.push(s.replace(/\s+/g,' '));state.pending.push([n,n.data]);
        }
        return batch;
    })()";
    const string RestoreText=@"(()=>{
        const state=window.__glassTextSession;if(!state)return;
        state.observer.disconnect();window.removeEventListener('scroll',state.refresh,true);window.removeEventListener('resize',state.refresh);
        for(const [node,o] of state.memory)if(node.isConnected&&node.data===o.after)node.data=o.before;
        delete window.__glassTextSession;
    })()";
    const string ApplyText=@"(values=>{
        const state=window.__glassTextSession;if(!state||state.pending.length!==values.length)return;
        state.pending.forEach(([node,before],i)=>{
            if(!node.isConnected||node.data!==before)return;
            const after=before.replace(before.trim(),()=>values[i].trim()||before.trim());
            state.memory.set(node,{before,after});
            if(after!==before)node.data=after;
        });
        state.pending=[];
        state.dirty=true;
    })";
    async Task<string[]> GoogleLines(GoogleSession client,string[] lines,string language,CancellationToken cancel){
#if TEST
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--inline-check")>=0)
            return lines.Select(x=>x=="Good morning"?"Доброе утро":x=="New paragraph"?"Новый абзац":x).ToArray();
#endif
        var output=(await GoogleText(client,lines,language,cancel)).Trim().Replace("\r","").Split('\n');
        if(output.Length!=lines.Length)throw new InvalidDataException();
        return output;
    }
    async Task<string> GoogleText(GoogleSession client,string[] lines,string language,CancellationToken cancel){
        var url="https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl="+language+"&dt=t&q="+Uri.EscapeDataString(String.Join("\n",lines));
        var data=json.Deserialize<object[]>(await client.Fetch(url,cancel));var result=new StringBuilder();
        foreach(IList item in (IList)data[0])if(item.Count>0)result.Append(item[0] as string);
        return result.ToString();
    }
    async void TranslatePage(Page page,Args args){
        if(page==null||page.id<=0||!page.loaded||!page.view.Visible||!ModeActive)return;
        int id=page.id;
        var core=page.view.CoreWebView2;
        if(!IsWeb(core.Source))return;
        string lang=Convert.ToString(args["language"]);
        if(!Regex.IsMatch(lang,@"^(original|ru|en|de|es|fr|it|tr|uk|ja|ko|zh-CN)\z"))return;
        var session=new Translation{language=lang};
        var token=session.stop.Token;
        ForgetTranslation(id);translations[id]=session;

        var client=session.client=new GoogleSession(this,id);
        var cache=new Dictionary<string,string>();
        bool activeTranslation=false;
        try{
            await core.ExecuteScriptAsync(RestoreText);
            if(token.IsCancellationRequested)return;
            if(lang=="original"){ForgetTranslation(id);return;}
            Send("pageTranslation",new{tabId=id,language=lang,phase="loading"});
            await core.ExecuteScriptAsync(@"(()=>{
                const s=window.__glassTextSession={memory:new Map(),pending:[],dirty:true};
                s.refresh=()=>s.dirty=true;
                s.observer=new MutationObserver(s.refresh);
                s.observer.observe(document.body,{childList:true,subtree:true,characterData:true});
                window.addEventListener('scroll',s.refresh,true);window.addEventListener('resize',s.refresh);
            })()");
            while(!token.IsCancellationRequested&&!page.view.IsDisposed){
                if(!ModeActive||!page.view.Visible||Frame.WindowState==System.Windows.Forms.FormWindowState.Minimized){
                    await Task.Delay(750,token);continue;
                }
                var raw=await core.ExecuteScriptAsync(CollectText);
                token.ThrowIfCancellationRequested();
                var lines=json.Deserialize<string[]>(raw);
                if(lines==null||lines.Length>45||lines.Sum(x=>x.Length)>1800)throw new InvalidDataException();
                if(lines.Length==0){
                    if(!activeTranslation){
                        activeTranslation=true;
                        Send("pageTranslation",new{tabId=id,language=lang,phase="active"});
                    }
                    await Task.Delay(850,token);continue;
                }
                // Cache only within this document and target language.
                var missing=lines.Distinct().Where(s=>!cache.ContainsKey(s)).ToArray();
                if(missing.Length>0){
                    var values=await GoogleLines(client,missing,lang,token);
                    token.ThrowIfCancellationRequested();
                    for(int i=0;i<missing.Length;i++)cache[missing[i]]=values[i];
                }
                var output=lines.Select(s=>cache[s]).ToArray();
                if(cache.Count>400)cache.Clear();
                token.ThrowIfCancellationRequested();
                await core.ExecuteScriptAsync(ApplyText+"("+json.Serialize(output)+")");
                if(!token.IsCancellationRequested&&!activeTranslation){
                    activeTranslation=true;
                    Send("pageTranslation",new{tabId=id,language=lang,phase="active"});
                }
                await Task.Delay(850,token);
            }
        }catch(Exception ex){
            if(token.IsCancellationRequested)return;
            System.Diagnostics.Debug.WriteLine(ex);
#if TEST
            Log("Translation error "+ex.GetType().Name);
#endif
            translations.Remove(id);
            Send("pageTranslation",new{tabId=id,language=lang,phase="error"});
            Note(ex.Message=="RateLimited"?"Google временно ограничил перевод. Попробуйте позже.":"Google не вернул перевод. Можно повторить попытку или вернуть оригинал.");
        }finally{client.Dispose();}
    }
}
