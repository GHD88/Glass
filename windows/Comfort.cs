using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    bool saveForms,saveLogins;
    readonly HashSet<string> denied=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> passwordExceptions=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    void FormOptions(CoreWebView2 core,string uri=null){
        core.Settings.IsGeneralAutofillEnabled=!incognito&&saveForms;
        core.Settings.IsPasswordAutosaveEnabled=!incognito&&saveLogins&&!passwordExceptions.Contains(SiteHost(uri??core.Source));
    }
    void ComfortOptions(Args a){
        saveForms=!incognito&&a.ContainsKey("forms")&&Convert.ToBoolean(a["forms"]);
        saveLogins=!incognito&&a.ContainsKey("logins")&&Convert.ToBoolean(a["logins"]);
        passwordExceptions.Clear();
        if(a.ContainsKey("noPasswords"))foreach(string value in (System.Collections.ArrayList)a["noPasswords"])passwordExceptions.Add(value);
        foreach(var p in pages.Values)if(p.loaded&&!p.view.IsDisposed)FormOptions(p.view.CoreWebView2);
        denied.Clear();
        if(a.ContainsKey("denied"))foreach(string value in (System.Collections.ArrayList)a["denied"])denied.Add(value);
        decisions.Clear();
    }
    async void ClearForms(bool passwords){
        if(incognito)return;
        using(var view=MakeView(false)){
            try{
                await InitializeView(view,await content);
                await view.CoreWebView2.Profile.ClearBrowsingDataAsync(passwords?
                    CoreWebView2BrowsingDataKinds.PasswordAutosave:CoreWebView2BrowsingDataKinds.GeneralAutofill);
                Note(passwords?"Сохранённые пароли удалены":"Данные автозаполнения удалены");
            }catch(Exception){Note("WebView2 не удалось удалить данные");}
        }
    }
    const string ArticleScript=@"(()=>{
        const blocks=[...document.querySelectorAll('article,main,[role=main]')].slice(0,40);
        let source=null,score=0;
        for(const el of blocks){
            if(!el.getClientRects().length)continue;
            const size=[...el.querySelectorAll('p')].reduce((n,p)=>n+p.textContent.length,0);
            const weight=(size||el.innerText.length)*(el.matches('article')?1.4:1);
            if(weight>score){source=el;score=weight}
        }
        source=source||document.body;
        if(!source)return '';
        let content='';
        for(const el of source.querySelectorAll('p,h1,h2,h3,h4,li,blockquote,pre,figcaption')){
            if(el.closest('nav,aside,footer,form,[hidden],[aria-hidden=true]')||el.querySelector('p,li,pre')||!el.getClientRects().length)continue;
            const s=el.innerText.trim();
            if(s)content+=s+'\n\n';
            if(content.length>250000)break;
        }
        return (content.trim()||source.innerText.trim()).slice(0,250001)
    })()";
    const string VideoScript=@"(()=>{
        if(document.pictureInPictureElement){document.exitPictureInPicture().catch(()=>{});return 'closed'}
        const list=[...document.querySelectorAll('video')].filter(v=>!v.disablePictureInPicture&&v.readyState>0&&v.videoWidth);
        if(!list.length)return 'missing';
        const score=v=>(v.paused?0:1e9)+v.clientWidth*v.clientHeight;
        const v=list.sort((a,b)=>score(b)-score(a))[0];
        if(!document.pictureInPictureEnabled||!v.requestPictureInPicture)return 'unsupported';
        const old=document.querySelector('[data-glass-pip-093]');
        if(old)old.remove();
        const panel=document.createElement('div');
        panel.setAttribute('data-glass-pip-093','1');
        panel.style.cssText='position:fixed;top:18px;right:18px;z-index:2147483647';
        const root=panel.attachShadow({mode:'closed'});
        const open=document.createElement('button'),close=document.createElement('button');
        open.textContent='Открыть видео поверх окон';close.textContent='×';close.title='Закрыть';
        root.innerHTML='<style>button{cursor:pointer;background:#28193e;color:white;font:15px Segoe UI;padding:12px;border:1px solid #bc96ff;border-radius:16px;box-shadow:0 6px 24px #0005}button:hover{background:#542a83}</style>';
        root.append(open,close);
        document.documentElement.append(panel);
        close.onclick=()=>panel.remove();
        open.onclick=async()=>{try{await v.requestPictureInPicture();panel.remove()}catch{open.textContent='Недоступно. Запустите видео и повторите'}};
        open.focus({preventScroll:true});setTimeout(()=>panel.remove(),30000);
        return 'ready'
    })()";
    // One lifecycle for tab switches and window minimize/restore. Only adopt
    // an already-open PiP after leaving its page; do not close a manual PiP
    // immediately while the user is still on the same tab.
    readonly System.Windows.Forms.Timer miniClock=new System.Windows.Forms.Timer {Interval=250};
    int miniTab,miniLast,miniProbeLast;
    readonly System.Diagnostics.Stopwatch miniProbeClock=System.Diagnostics.Stopwatch.StartNew();
    long miniNextProbe;
    ulong miniNavigation;
    string miniUri="";
    bool miniAway,miniBusy,miniAllowed;
    sealed class MiniRequest{
        internal Page page;
        internal ulong navigation;
        internal string uri;
        internal bool automatic;
        internal int deferCount;
    }
    MiniRequest miniRequest;
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetForegroundWindow")]
    static extern IntPtr MiniForeground();
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowRect")]
    static extern bool MiniRect(IntPtr hwnd,out System.Drawing.Rectangle rect);
    bool MiniCovered(){
        if(FrameIconic()||Frame.WindowState==FormWindowState.Minimized)return true;
        var hwnd=MiniForeground();
        if(hwnd==IntPtr.Zero||hwnd==Frame.Handle||Frame.ContainsFocus)return false;
        System.Drawing.Rectangle r;
        if(!MiniRect(hwnd,out r))return false;
        var screen=Screen.FromHandle(Frame.Handle).Bounds;
        // GetWindowRect writes left, top, right, bottom.
        return r.X<=screen.Left&&r.Y<=screen.Top&&r.Width>=screen.Right&&r.Height>=screen.Bottom;
    }
    void InitMini(){
        miniClock.Tick+=delegate{UpdateMini();};
        FormClosed+=delegate{miniClock.Dispose();};
        miniClock.Start();
    }
    bool MiniPageValid(Page page,ulong navigation,string uri){
        return page!=null&&pages.ContainsKey(page.id)&&pages[page.id]==page&&page.id>0&&page.loaded&&!page.loading&&!page.view.IsDisposed&&
            page.navigation==navigation&&page.view.CoreWebView2!=null&&!page.view.CoreWebView2.IsSuspended&&IsWeb(uri)&&page.view.CoreWebView2.Source==uri;
    }
    void ClearMini(){
        Page old;
        if(pages.TryGetValue(miniTab,out old))old.checkVideo=false;
        miniTab=0;miniNavigation=0;miniUri="";miniNextProbe=0;
    }
    void QueueMini(int tabId,bool automatic){
        Page page;
        if(!pages.TryGetValue(tabId,out page)||!page.loaded||page.loading||page.view.IsDisposed)return;
        var core=page.view.CoreWebView2;
        if(core==null||!IsWeb(core.Source))return;
        miniRequest=new MiniRequest{page=page,navigation=page.navigation,uri=core.Source,automatic=automatic};
    }
    void SetMiniCurrent(int id,Args args){
        bool automatic=args.ContainsKey("automatic")&&Convert.ToBoolean(args["automatic"]);
        int previous=miniLast;bool priorAllowed=miniAllowed;
        miniLast=id>0?id:0;miniAllowed=automatic;
        // A newly selected empty/home tab has no native page yet. Keep its
        // actual ID rather than zero so the next navigation stays tracked.
#if TEST
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--pip-lifecycle-fixture")>=0)Log("PiP current "+previous+" -> "+miniLast+" auto "+automatic+" prior "+priorAllowed);
#endif
        if(previous!=miniLast&&previous>0)QueueMini(previous,priorAllowed);
        // Shell updates the native viewport membership on its next frame.
        // Wait for that committed layout rather than inspecting the old set.

    }
    const string MiniOpenScript=@"(async()=>{
        if(document.pictureInPictureElement)return 'existing';
        if(!document.pictureInPictureEnabled||document.fullscreenElement)return 'unsupported';
        const v=[...document.querySelectorAll('video')].filter(v=>!v.paused&&!v.ended&&v.readyState>=2&&v.videoWidth&&!v.disablePictureInPicture&&v.requestPictureInPicture).sort((a,b)=>b.clientWidth*b.clientHeight-a.clientWidth*a.clientHeight)[0];
        if(!v)return 'missing';
        try{await v.requestPictureInPicture();return 'opened'}catch(e){return 'denied'}
    })()";
    const string MiniExistingScript="!!document.pictureInPictureElement";
    async void UpdateMini(){
        if(miniBusy||IsDisposed||Disposing||!ready||shellFailed||!ModeActive)return;
        miniBusy=true;
        try{
            bool away=MiniCovered(),transition=away!=miniAway,enter=away&&!miniAway;miniAway=away;
            if(enter&&miniLast>0)QueueMini(miniLast,miniAllowed);
            Page page;
            if(miniTab>0){
                if(!pages.TryGetValue(miniTab,out page)||!MiniPageValid(page,miniNavigation,miniUri)){ClearMini();}
                else{
                    var web=page.view.CoreWebView2;
                    if(!away&&miniLast==miniTab){
                        await web.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression="(async()=>{if(document.pictureInPictureElement)await document.exitPictureInPicture();return !document.pictureInPictureElement})()",awaitPromise=true,returnByValue=true}));
                        if(await web.ExecuteScriptAsync(MiniExistingScript)!="true")ClearMini();
                    }else{
                        // Cheap native coverage and tab transitions check
                        // every 250 ms; steady renderer IPC only once per second.
                        if(!transition&&miniProbeLast==miniLast&&miniProbeClock.ElapsedMilliseconds<miniNextProbe)return;
                        miniProbeLast=miniLast;
                        miniNextProbe=miniProbeClock.ElapsedMilliseconds+1000;
                        if(await web.ExecuteScriptAsync(MiniExistingScript)!="true")ClearMini();
                    }
                    if(miniTab>0)return;
                }
            }
            var request=miniRequest;miniRequest=null;
            if(request==null||!MiniPageValid(request.page,request.navigation,request.uri))return;
            if(!away&&miniLast==request.page.id)return;
            // Do not reopen over either side of a visible split view.
            if(!away&&foreground.Contains(request.page.id)){
                // Native layout may still reflect the prior selection. Defer
                // until the next committed layout; a genuinely visible split
                // must not open PiP.
                if(request.page.id!=miniLast&&!layout.ContainsKey(miniLast)&&request.deferCount++<8)miniRequest=request;
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--pip-lifecycle-fixture")>=0)Log("PiP blocked foreground "+request.page.id);
#endif
                return;
            }
            var c=request.page.view.CoreWebView2;
            bool exists=await c.ExecuteScriptAsync(MiniExistingScript)=="true";
            if(!exists&&request.automatic){
                // This is the explicitly enabled browser PiP function, invoked
                // only on a user tab switch or window transition. CDP's user
                // gesture context allows the supported WebView2 PiP API to run
                // even after the browser chrome changed active view.
                var result=await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=MiniOpenScript,awaitPromise=true,returnByValue=true,userGesture=true}));
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--pip-lifecycle-fixture")>=0)Log("PiP request "+request.page.id+" "+result);
#endif
                exists=await c.ExecuteScriptAsync(MiniExistingScript)=="true";
            }
            if(!MiniPageValid(request.page,request.navigation,request.uri))return;
            if(exists){
                miniTab=request.page.id;miniNavigation=request.navigation;miniUri=request.uri;request.page.checkVideo=true;
                miniProbeLast=miniLast;miniNextProbe=miniProbeClock.ElapsedMilliseconds+1000;
                // The user may have returned before the asynchronous opening
                // completed. Do not lose the tracked popup in that race.
                if(!MiniCovered()&&miniLast==miniTab){
                    await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression="(async()=>{if(document.pictureInPictureElement)await document.exitPictureInPicture()})()",awaitPromise=true,returnByValue=true}));
                    if(await c.ExecuteScriptAsync(MiniExistingScript)!="true")ClearMini();
                }
            }else if(request.automatic&&!away&&miniLast!=request.page.id){
                // Offer manual opening only for an actually playing, eligible
                // video, never on a blank or unrelated page.
                var has=await c.ExecuteScriptAsync("!![...document.querySelectorAll('video')].some(v=>!v.paused&&!v.ended&&v.readyState>=2&&v.videoWidth&&!v.disablePictureInPicture)");
                if(has=="true"&&MiniPageValid(request.page,request.navigation,request.uri)&&miniLast!=request.page.id)
                    Send("pipOffer",new{tabId=request.page.id,uri=request.uri});
            }
        }catch(Exception){/* Retain tracked identity for the next tick, unless its page becomes invalid. */}
        finally{miniBusy=false;}
    }
    async void PauseOtherMini(Page source){
        if(!source.view.CoreWebView2.IsDocumentPlayingAudio||source.view.CoreWebView2.IsMuted)return;
        foreach(var page in new List<Page>(pages.Values)){
            if(page==source||!page.loaded||page.view.IsDisposed)continue;
            try{await page.view.CoreWebView2.ExecuteScriptAsync("document.pictureInPictureElement?.pause()");}catch(Exception){}
        }
    }
    async void FloatVideo(Page p){
        if(p==null||p.id<=0||!p.loaded||p.loading)return;
        try{
            var core=p.view.CoreWebView2;
            var navigation=p.navigation;
            var result=await core.ExecuteScriptAsync(VideoScript);
            if(p.navigation!=navigation)return;
            if(result=="\"ready\"")p.checkVideo=true;
            else if(result=="\"closed\"")p.checkVideo=false;
            else Note(result=="\"missing\""?"Запустите видео на самой странице. Вложенные плееры не поддерживаются.":"Плеер или движок не поддерживает это действие.");
        }catch(Exception){Note("Не удалось открыть видео");}
    }
}
