using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Args = System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    bool welcomeUiReady,welcomeShellPresented,welcomeSignalSent;
    void TrySendStartupWelcome(){
        if(!welcomeUiReady||!welcomeShellPresented||welcomeSignalSent||IsDisposed)return;
        welcomeSignalSent=true;
        Send("welcomeReady",new{freshProfile=FreshWelcomePending()});
    }
    readonly Timer timer=new Timer { Interval=900 };
    readonly Dictionary<int,Transfer> downloads=new Dictionary<int,Transfer>();
    HashSet<string> rules;
    bool filter=true,dirty,statDirty;
    int minutes=15,blocked=0,sequence=0;
    sealed class Transfer {
        public int tab;
        public CoreWebView2DownloadOperation op;
        public bool paused,observed,active,complete,resume;
        public string path="",reason="",sourceOrigin="",historyId,savedHistory;
        public long started;
        public bool external,missing,existenceKnown;
        public long historySavedAt;
        public long received;
        public ulong? total;
    }
    void CaptureTransfer(Transfer d){
        var op=d.op;if(op==null)return;
        bool priorObserved=d.observed,priorActive=d.active,priorComplete=d.complete,priorResume=d.resume;long priorBytes=d.received;string priorPath=d.path,priorReason=d.reason;ulong? priorTotal=d.total;
        // State is authoritative. Record it before optional properties, keep
        // a completed snapshot even after its originating WebView is released.
        try{
            var state=op.State;
            d.observed=true;d.active=state==CoreWebView2DownloadState.InProgress&&!d.complete;
            if(state==CoreWebView2DownloadState.Completed){d.complete=true;d.active=false;d.paused=false;d.resume=false;}
        }catch(Exception){}
        try{string path=op.ResultFilePath;if(!String.IsNullOrEmpty(path))d.path=path;}catch(Exception){}
        try{d.received=op.BytesReceived;}catch(Exception){}
        try{d.total=op.TotalBytesToReceive;}catch(Exception){}
        if(!d.complete)try{d.resume=op.CanResume;}catch(Exception){}
        try{d.reason=op.InterruptReason.ToString();}catch(Exception){}
        if(d.complete||d.active)d.reason="";
        if(priorPath!=d.path)d.existenceKnown=false;
        if(priorObserved!=d.observed||priorActive!=d.active||priorComplete!=d.complete||priorResume!=d.resume||priorPath!=d.path||priorReason!=d.reason||priorBytes!=d.received||priorTotal!=d.total)dirty=true;
    }
    bool TransferBusy(Transfer d){CaptureTransfer(d);return !d.observed||d.active;}
    string lastTransferPayload;

    async Task InitializeView(WebView2 v,CoreWebView2Environment env) {
        if(!incognito){await v.EnsureCoreWebView2Async(env);return;}
        var options=env.CreateCoreWebView2ControllerOptions();
        options.ProfileName="GlassPrivate";
        options.IsInPrivateModeEnabled=true;
        await v.EnsureCoreWebView2Async(env,options);
    }
    static readonly Lazy<Task<HashSet<string>>> SharedRules=new Lazy<Task<HashSet<string>>>(()=>Task.Run(()=>ReadRules()));
    static HashSet<string> ReadRules() {
        var rules=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list=Path.Combine(Root,"filters","light.txt");
        if(File.Exists(list))foreach(var line in File.ReadLines(list))
            if(line.Length!=0 && line[0]!='#')rules.Add(line.Trim());
        foreach(var name in new[]{"ad.doubleclick.net","googleads.g.doubleclick.net","pagead2.googlesyndication.com","bat.bing.com","analytics.tiktok.com","mc.yandex.ru","www.google-analytics.com","connect.facebook.net","pixel.wp.com","static.hotjar.com","clarity.ms","api.segment.io"})rules.Add(name);
        return rules;
    }
    void StartFeatures() {
        RefreshDownloadHistory();
        FormClosing+=delegate{SaveDownloadsOnClose();};
        timer.Tick+=delegate {
            if(statDirty)Stats();
            if(dirty||downloads.Values.Any(d=>!d.observed||d.active))Transfers();
            ReleaseDetachedDownloadPages();
#if !TEST
            if(DateTime.UtcNow>=trackerFilterRetry)SyncTrackerFilters(false);
#endif
            Sweep(false);
        };
        timer.Start();
    }
    bool Block(string value){
        if(!filter || (rules.Count==0&&denied.Count==0))return false;
        Uri uri;
        if(!Uri.TryCreate(value,UriKind.Absolute,out uri) || (uri.Scheme!="https"&&uri.Scheme!="http"))return false;
        string host=uri.IdnHost.TrimEnd('.');
        bool result;
        if(decisions.TryGetValue(host,out result))return result;
        if(decisions.Count>=4096)decisions.Clear();
        for(int pos=0;pos<host.Length;){
            if(denied.Contains(host.Substring(pos))||rules.Contains(host.Substring(pos)))return decisions[host]=true;
            int dot=host.IndexOf('.',pos);
            if(dot<0)break;
            pos=dot+1;
        }
        return decisions[host]=false;
    }
    string engineTracking="unknown";
    bool ApplyEngineTracking(CoreWebView2 core,bool enabled){
        try{
            var profile=core.Profile;
            var target=enabled?CoreWebView2TrackingPreventionLevel.Strict:CoreWebView2TrackingPreventionLevel.Balanced;
            if(profile.PreferredTrackingPreventionLevel!=target)profile.PreferredTrackingPreventionLevel=target;
            return profile.PreferredTrackingPreventionLevel==target;
        }catch(NotImplementedException){return false;}
        catch(System.Runtime.InteropServices.COMException){return false;}
        catch(InvalidOperationException){return false;}
    }
    void SyncEngineTracking(IEnumerable<CoreWebView2> cores,bool enabled){
        bool any=false,ok=true;
        foreach(var core in cores){any=true;if(!ApplyEngineTracking(core,enabled))ok=false;}
        // This is a read-back of a profile preference, not a proof of
        // individual request/website protection on all runtime versions.
        engineTracking=!any?"unknown":!ok?"limited":enabled?"strict":"balanced";
        statDirty=true;
    }
    void Stats(){
        statDirty=false;Send("protection",new{size=rules.Count,count=blocked,engineTracking});
    }
    // Keep catch-all resource interception enabled only during protection.
    // TEST still needs interception of locally hosted fixture responses.
#if !TEST
    readonly Dictionary<CoreWebView2,bool> trackerFilters=new Dictionary<CoreWebView2,bool>();
    DateTime trackerFilterRetry=DateTime.MaxValue;
    void ApplyTrackerFilter(CoreWebView2 core,bool enabled){
        if(trackerFilters[core]==enabled)return;
        if(enabled)core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
        else core.RemoveWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
        trackerFilters[core]=enabled;
    }
    void SyncTrackerFilters(bool notify){
        bool failed=false;
        foreach(var core in trackerFilters.Keys.ToArray()){
            try{ApplyTrackerFilter(core,filter);}
            catch(Exception){failed=true;}
        }
        trackerFilterRetry=failed?DateTime.UtcNow.AddSeconds(5):DateTime.MaxValue;
        // Retry rejected registrations; never silently assume restoration.
        if(failed&&filter&&notify)Note("Не удалось включить защиту в одной из вкладок. Повторяем подключение.");
    }
#endif
    void SetTrackerFilter(bool enabled){
        bool changed=filter!=enabled;
        filter=enabled;
        if(changed)decisions.Clear();
#if !TEST
        if(changed){
            SyncTrackerFilters(true);
            SyncEngineTracking(trackerFilters.Keys.ToArray(),enabled);
        }
#else
        if(changed)SyncEngineTracking(pages.Values.Where(p=>p.loaded&&!p.view.IsDisposed).Select(p=>p.view.CoreWebView2).ToArray(),enabled);
#endif
    }
    static bool ShouldSendGpc(bool enabled,string requestUri,bool document,string source,HashSet<string> allowed){
        Uri uri;
        if(!enabled||!Uri.TryCreate(requestUri,UriKind.Absolute,out uri)||
            (uri.Scheme!="https"&&uri.Scheme!="http"))return false;
        // A main-frame document can arrive before SourceChanged. Use its
        // request host rather than the previous page's exception.
        return allowed.Count==0||!allowed.Contains(document?SiteHost(requestUri):SiteHost(source));
    }
    void AttachFeatures(Page p,CoreWebView2 c,CoreWebView2Environment env){
#if TEST
        c.SetVirtualHostNameToFolderMapping("sample.invalid", Path.Combine(Root,"testing"),CoreWebView2HostResourceAccessKind.Deny);
        c.SetVirtualHostNameToFolderMapping("sample-frame.invalid", Path.Combine(Root,"testing"),CoreWebView2HostResourceAccessKind.Allow);
        c.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
#else
        trackerFilters.Add(c,false);
        p.view.Disposed+=delegate{trackerFilters.Remove(c);};
        ApplyTrackerFilter(c,filter);
#endif
        SyncEngineTracking(new[]{c},filter);
        AttachCookiePrivacy(p,c);
        // Preserve the runtime's normal camera/microphone/location prompt.
        // Private-mode permission decisions must not be written to a profile.
        if(incognito)c.PermissionRequested+=(s,e)=>{
            try{e.SavesInProfile=false;}catch(NotImplementedException){}catch(System.Runtime.InteropServices.COMException){}
        };
        c.WebResourceRequested+=(s,e)=>{
#if TEST
            if(DownloadFlowFixtureResponse(e,env)||ForegroundPopupFixtureResponse(e,env))return;
#endif
            if(!filter)return;
            bool document=e.ResourceContext==CoreWebView2WebResourceContext.Document;
            string uri=e.Request.Uri;
            // Keep the existing Glass exceptions and avoid modifying
            // non-HTTP(S) requests. GPC is a signal, not enforced compliance.
            string source=!document&&exceptions.Count>0?c.Source:null;
            if(!ShouldSendGpc(filter,uri,document,source,exceptions))return;
            try{e.Request.Headers.SetHeader("Sec-GPC","1");}
            catch(NotImplementedException){}
            catch(System.Runtime.InteropServices.COMException){}
            catch(InvalidOperationException){}
            catch(ArgumentException){}
            if(document)return;
            if(Block(uri)){
                e.Response=env.CreateWebResourceResponse(null,403,"Blocked","Content-Length: 0\r\nCache-Control: no-store\r\n");
                p.hits++;blocked++;statDirty=true;
            }
        };
        AttachMediaArtwork(p,c);
        c.IsDocumentPlayingAudioChanged+=(s,e)=>{Media(p);PauseOtherMini(p);};
        c.IsMutedChanged+=(s,e)=>Media(p);
        c.DownloadStarting+=(s,e)=>HandleDownload(p,c,e);
    }
    void Media(Page p){
        if(!p.view.IsDisposed && p.loaded){
            var c=p.view.CoreWebView2;
            Send("media",new {tabId=p.id,audio=c.IsDocumentPlayingAudio,muted=c.IsMuted});
        }
    }
    void Note(string text){Send("notice",new{text});}
    void Resume(Page p){
        if(!p.loaded||p.view.IsDisposed)return;
        var c=p.view.CoreWebView2;
        if(c.IsSuspended){
            Lean(p,false);c.Resume();
            Send("sleeping",new{tabId=p.id,asleep=false});
        }
    }
    async void Suspend(Page p,bool manual){
        if(p==null||!p.loaded||p.view.IsDisposed||p.suspending||Protected(p))return;
        try{
            var c=p.view.CoreWebView2;
            if(c.IsSuspended)return;
            if(Busy(p)){
                if(manual)Note("Вкладка активна · "+SleepReason(p));
                return;
            }
            p.suspending=true;
            // Even muted/silent video or a manually opened PiP must keep playing.
            var navigation=p.navigation;
            var activity=c.ExecuteScriptAsync("!!(document.pictureInPictureElement||[...document.querySelectorAll('video,audio')].some(v=>!v.paused&&!v.ended))");
            if(await System.Threading.Tasks.Task.WhenAny(activity,System.Threading.Tasks.Task.Delay(600))!=activity)return;
            var playing=await activity;
#if TEST
            if(manual)Log("Suspend readiness "+playing+" "+Protected(p)+" visible "+p.view.Visible+" busy "+Busy(p));
#endif
            if(p.view.IsDisposed||p.navigation!=navigation||p.view.Visible||Protected(p)||playing!="false"||Busy(p))return;
            p.checkVideo=false;
            bool asleep=await c.TrySuspendAsync();
#if TEST
            if(manual)Log("Suspend response "+asleep+" protected "+Protected(p)+" busy "+Busy(p));
#endif
            if(p.view.IsDisposed)return;
            if(p.view.Visible||Protected(p)||Busy(p)){Resume(p);return;}
            if(asleep)Lean(p,true);
            Send("sleeping",new{tabId=p.id,asleep});
            if(!asleep&&manual)Note("Эту вкладку пока нельзя приостановить");
        }catch(Exception){if(manual)Note("Не удалось приостановить вкладку");}
        finally{p.suspending=false;}
    }
    static string BuildThumbnail(MemoryStream data){
        data.Position=0;
        using(var src=Image.FromStream(data))
        using(var bmp=new Bitmap(384,216))
        using(var g=Graphics.FromImage(bmp))
        using(var jpeg=new MemoryStream()){
            int h=Math.Max(216,(int)(src.Height*384.0/src.Width));
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src,new Rectangle(0,0,Math.Max(384,(int)(src.Width*216.0/src.Height)),h));
            bmp.Save(jpeg,ImageFormat.Jpeg);
            return "data:image/jpeg;base64,"+Convert.ToBase64String(jpeg.ToArray());
        }
    }
    async void ScheduleImage(Page p){
        if(incognito||p.id<1||saving)return;
        try{
            var version=p.navigation;
            var ticket=++p.previewTicket;
            if(p.previewNavigation==version&&(DateTime.UtcNow-p.previewAt).TotalSeconds<10)return;
            await Task.Delay(750);
            if(ticket!=p.previewTicket)return;
            if(saving||!ready||p.view.IsDisposed||p.capturing||p.navigation!=version||!p.view.Visible||p.view.Width<10)return;
            p.capturing=true;
            try {
                var c=p.view.CoreWebView2;
                string uri=c.Source;
                using(var data=new MemoryStream()){
                    await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg,data);
                    if(p.view.IsDisposed||p.navigation!=version||c.Source!=uri)return;
                    var image=await Task.Run(()=>BuildThumbnail(data));
                    if(!ready||saving||p.view.IsDisposed||p.navigation!=version||p.previewTicket!=ticket||!p.view.Visible||c.Source!=uri)return;
                    p.previewAt=DateTime.UtcNow;p.previewNavigation=version;
                    Send("thumb",new{tabId=p.id,uri,image});
                }
            }finally{p.capturing=false;}
        }catch(Exception){ /* A hidden or closed view has no live preview. */ }
    }
    bool aiPageAccess;
    int aiAccessEpoch;
    bool CanReadForAI(){
        if(aiPageAccess)return true;
        Note("Разрешите чтение вкладок в панели ИИ или в настройках ИИ.");
        return false;
    }
    async void ReadText(Page p,string mode){
        int epoch=aiAccessEpoch;
        if(mode!="snippet"&&!CanReadForAI())return;
        if(p==null||p.id<1||p.view.IsDisposed||!p.loaded)return;
        try{
            var c=p.view.CoreWebView2;
            var url=c.Source;
            if(!IsWeb(url))return;
            const string page="(()=>{const root=document.querySelector('article,main,[role=main]')||document.body;return (root?.innerText||'').trim().slice(0,12001)})()";
            const string selection="(()=>{if(document.activeElement?.matches('input,textarea,[contenteditable=true]'))return '';return String(window.getSelection()||'').trim().slice(0,12001)})()";
            var result=await c.ExecuteScriptAsync((mode=="summary"||mode=="discuss")?page:selection);
            if(p.view.IsDisposed||url!=c.Source||(mode!="snippet"&&epoch!=aiAccessEpoch))return;
            string text=json.Deserialize<string>(result)??"";
            bool cut=text.Length>12000;
            if(cut)text=text.Substring(0,Char.IsHighSurrogate(text[11999])?11999:12000);
            Send("source",new {tabId=p.id,mode,text,cut,uri=url});
        }catch(Exception){Note("Не удалось прочитать фрагмент страницы");}
    }
    void Transfers(bool force=false){
        dirty=false;
        var items=new List<object>();
        foreach(var pair in downloads.OrderByDescending(x=>x.Value.started).ThenByDescending(x=>x.Key)){
            var d=pair.Value;CaptureTransfer(d);SaveTransferHistory(d);
            if(d.complete&&(force||!d.existenceKnown)){d.missing=!File.Exists(d.path);d.existenceKnown=true;}
            if(!d.observed&&String.IsNullOrEmpty(d.path))continue;
            items.Add(new{id=pair.Key,name=Path.GetFileName(d.path),received=d.received,total=d.total,started=d.started,
                sourceOrigin=d.sourceOrigin,missing=d.complete&&d.missing,external=d.external,risky=Risky(d.path),active=!d.observed||d.active,complete=d.complete,paused=d.active&&d.paused,
                resume=d.resume&&(!d.active||d.paused),reason=d.reason,verifying=d.active&&!d.paused&&d.total.HasValue&&d.total.Value>0&&d.received>=0&&(ulong)d.received>=d.total.Value});
        }
        // Poll while active, even if a native byte/state callback is missing.
        // Suppress identical snapshots so the list never steals focus.
        string payload=json.Serialize(items);
        if(force||payload!=lastTransferPayload){lastTransferPayload=payload;Send("transfers",new{items});}
    }
    void ControlTransfer(string name,int id){
        Transfer d;
        if(!downloads.TryGetValue(id,out d))return;
        CaptureTransfer(d);
        try{
            if(name=="pauseFile"&&d.active){d.op.Pause();d.paused=true;d.historySavedAt=0;}
            if(name=="resumeFile"&&d.resume){d.op.Resume();d.paused=false;d.historySavedAt=0;}
            if(name=="cancelFile"&&(d.active||d.resume)){d.op.Cancel();d.paused=false;d.historySavedAt=0;}
            if(name=="visitDownloadSource"){
                var origin=DownloadOrigin(d.sourceOrigin);
                if(!String.IsNullOrEmpty(origin))Send("downloadSource",new{uri=origin});
                return;
            }
            if((name=="showFile"||name=="openFile")&&d.complete){
                string path=d.path;
                if(File.Exists(path)){
                    d.missing=false;d.existenceKnown=true;
#if TEST
                    if(testDownloadActions){Log("Requested "+name+" "+Path.GetFileName(path));return;}
#endif
                    if(name=="openFile"&&Risky(path)&&MessageBox.Show(Frame,"Открыть потенциально опасный файл?\n"+Path.GetFileName(path),"Glass",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    if(name=="openFile")Process.Start(new ProcessStartInfo(path){UseShellExecute=true,Verb="open"});
                    else Process.Start("explorer.exe","/select,\""+path+"\"");
                }else{d.missing=true;d.existenceKnown=true;Note("Файл перемещён или удалён");}
            }
        }catch(Exception){Note("Не удалось выполнить действие с загрузкой");}
        finally{dirty=true;Transfers();}
    }
#if TEST
    bool testDownloadActions;
#endif
    void FeatureCommand(string command,Args a,Page p){
        switch(command){
            case "resetGlass":ResetGlass();break;
            case "findStop":case "findNext":case "findPrev":case "scale":case "pageFind":case "clearOrigin":case "clearGrants":DailyCommand(command,p,a);break;
            case "deviceInfo":case "chooseSync":case "chooseReleases":case "stopReleases":case "forgetSync":case "syncRead":case "syncWrite":case "checkReleases":DeviceCommand(command,a);break;
            case "accessList":case "resetAccess":AccessCard(p,a);break;
            case "pinRule":if(p!=null)p.keepAwake=(bool)a["value"];break;
            case "checkPlaying":CheckPlaying(p);break;
            case "extraWindow":{
                Guid ticket;
                if(Guid.TryParse(Convert.ToString(a["token"]),out ticket))
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath,(incognito?"--private ":"")+"--move "+ticket){UseShellExecute=false});
                break;
            }
            case "vaultEditAuthorize":BeginInvoke(new Action(()=>AuthorizeVaultEdit(a)));break;
            case "cardsManage":BeginInvoke(new Action(ManageLocalCards));break;
            case "cardsFill":BeginInvoke(new Action(()=>FillLocalCard(p,a)));break;
            case "profileLockStatus":ProfileLockCommand(command);break;
            case "profileLockEnable":case "profileLockDisable":case "profileLockNow":BeginInvoke(new Action(()=>ProfileLockCommand(command)));break;
            case "trayBackground":TrayBackgroundOption(a);break;
            case "trayHide":BeginInvoke(new Action(HideTrayBackground));break;
            case "miniCurrent":SetMiniCurrent(Number(a,"tabId"),a);break;
            case "floatVideo":FloatVideo(p);break;
            case "clearForms":if(!incognito)ClearForms((bool)a["passwords"]);break;
            case "searchTint":SetSearchTint(a);break;
            case "profiles":case "profileData":case "chromeList":case "chromeCopy":case "store":Migrate(command,a);break;
            case "inspectUpdate":InspectUpdate();break;
            case "checkOnlineUpdate":CheckOnlineUpdate();break;
            case "onlineUpdateStatus":ReportOnlineUpdate(onlineUpdateStatus,onlineUpdateBusy);break;
            case "translatePage":TranslatePage(p,a);break;
            case "storeInstall":StoreInstall(p);break;
            case "extUpdate":case "extList":case "extAdd":case "extEnable":case "extRemove":Extensions(command,a);break;
            case "readArticle":case "findWords":case "readPage":case "stopReading":ReadForTools(command,a,p);break;
            case "models":case "localChat":case "cancelLocal":Local(command,a);break;
            case "windowLayout":ShareWindowLayout(ArcString(a,"style",16));break;
            case "chatVisible":WatchChatDismissal(a.ContainsKey("visible")&&Object.Equals(a["visible"],true));break;
            case "aiPageAccess":{
                object value;
                bool enabled=a.TryGetValue("enabled",out value)&&value is bool&&(bool)value;
                if(enabled!=aiPageAccess){aiAccessEpoch++;aiPageAccess=enabled;}
                if(!enabled){
                    CancelAiPageRequests();
                    ArcHideHover();arcImage=null;arcImageToken="";arcImageReview=null;arcImageReviewToken="";
                }
                break;
            }
            case "extractTabs":if(CanReadForAI())ExtractTabs(a);break;
            case "arcImagePrefs":ArcPrefs(a);break;
            case "arcExtract":ArcExtract(p,a);break;
            case "arcInsert":ArcInsert(a);break;
            case "arcTranslateReview":ArcTranslateImageReview(a);break;
            case "arcModels":case "arcChat":case "arcOcr":case "arcCancel":ArcModelCommand(command,a);break;
            case "bumperGatewayAllow":case "bumperGatewayModels":case "bumperGatewayChat":case "bumperGatewayCancel":BumperGateway(command,a);break;
            case "bumperGeminiStatus":case "bumperGeminiConfigure":case "bumperGeminiRemove":case "bumperGeminiAllow":case "bumperGeminiSelectModel":case "bumperGeminiModels":case "bumperGeminiChat":case "bumperGeminiCancel":case "bumperOfflineMode":BumperGemini(command,a);break;
            case "bumperSpeechPlay":case "bumperSpeechStop":BumperSpeechCommand(command,a);break;
            case "voiceInputStatus":case "voiceInputStart":case "voiceInputStop":case "voiceWakeReady":case "voiceWakeCancel":case "voicePackInstall":case "voicePackCancel":VoiceInputCommand(command,a);break;
            case "arcShotOcr":ArcShotOcr(Number(a,"request"),a);break;
            case "bumperRead":BumperRead(p,a);break;
            case "bumperCapture":BumperCapture(p,a);break;
            case "bumperOcr":case "bumperImageChat":case "bumperCancel":BumperImageTask(command,a);break;
            case "peek":ShowPeek(a);break;
            case "hidePeek":HidePeek();break;
            case "uiReady":Frame.SyncFrame();if(!incognito)RestoreAccount();welcomeUiReady=initialUrl==null&&moveTicket==null&&!incognito&&modeHost==null&&!Shell.Contains("?");ShellUiHandshake();TrySendStartupWelcome();inputAt=startup.ElapsedMilliseconds;frozen=null;RefreshPower();if(moveTicket!=null){Send("moveReady",new{token=moveTicket});moveTicket=null;}
                if(!incognito)DeviceCommand("deviceInfo",a);
                Stats();
                if(initialUrl!=null){Send("popup",new{uri=initialUrl});initialUrl=null;}
                break;
            case "welcomePresented":AcknowledgeFreshWelcome();break;
            case "measure":Measure();break;
            case "sleepAll":Sweep(true);break;
            case "cookiePrivacyReload":ReloadCookiePrivacy(p,a);break;
            case "preferences":
                ApplyCookiePrivacyOptions(a);
                Options(a);
                minutes=Math.Max(0,Math.Min(120,Number(a,"rest")));SetTrackerFilter(Convert.ToBoolean(a["filter"]));
                Stats();
                break;
            case "source":ReadText(p,Convert.ToString(a["mode"]));break;
            case "incognito":
                Frame.BeginInvoke(new Action(SwitchMode));
                break;
            case "endPrivate":
                if(incognito)Frame.BeginInvoke(new Action(EndPrivate));
                break;
            case "sleep":Suspend(p,true);break;
            case "mute":
                if(p!=null&&p.loaded)p.view.CoreWebView2.IsMuted=!p.view.CoreWebView2.IsMuted;
                break;
            case "forgetDownloads":ClearDownloadHistory();break;
            case "forgetDownload":RefreshDownloadHistory();ForgetDownload(Number(a,"id"));Transfers(true);break;
            case "downloads":RefreshDownloadHistory();Transfers(true);break;
            case "folder":Process.Start("explorer.exe","shell:Downloads");break;
            case "pauseFile":case "resumeFile":case "cancelFile":case "showFile":case "openFile":case "visitDownloadSource":
                ControlTransfer(command,Number(a,"id"));break;
            case "defaultBrowser":
                if(!incognito)BeginInvoke(new Action(RegisterBrowser));
                break;
            case "exportBookmarks":
                if(!incognito)BeginInvoke(new Action(()=>Export(Convert.ToString(a["html"]))));
                break;
        }
    }
    void Export(string html){
        using(var dlg=new SaveFileDialog {FileName="Glass-Bookmarks.html",Filter="Закладки HTML|*.html",DefaultExt="html",AddExtension=true}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            try{
                if(!dlg.FileName.EndsWith(".html",StringComparison.OrdinalIgnoreCase)){Note("Выберите расширение .html");return;}
                File.WriteAllText(dlg.FileName,html,System.Text.Encoding.UTF8);
                Note("Закладки сохранены");
            }catch(Exception ex){Note(ex.Message);}
        }
    }
    void RegisterBrowser(){
        if(MessageBox.Show(this,"Добавить GLASS в список браузеров текущего пользователя Windows? Затем вы сможете сами выбрать его для ссылок HTTP и HTTPS. Файлы приложения должны оставаться по текущему пути.","Браузер по умолчанию",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
        try{
            string exe="\""+Application.ExecutablePath+"\"";
            const string prog="GlassBrowser.Url";
            const string cls=@"Software\Classes\GlassBrowser.Url";
            const string caps=@"Software\Clients\StartMenuInternet\GlassBrowser\Capabilities";
            var root=Microsoft.Win32.Registry.CurrentUser;
            using(var key=root.CreateSubKey(cls)){key.SetValue("","GLASS URL");key.SetValue("URL Protocol","");}
            using(var key=root.CreateSubKey(cls+@"\DefaultIcon"))key.SetValue("",exe+",0");
            using(var key=root.CreateSubKey(cls+@"\shell\open\command"))key.SetValue("",exe+" --link \"%1\"");
            using(var key=root.CreateSubKey(caps)){key.SetValue("ApplicationName","GLASS");key.SetValue("ApplicationIcon",exe+",0");key.SetValue("ApplicationDescription","Браузер GLASS");}
            using(var key=root.CreateSubKey(caps+@"\URLAssociations")){key.SetValue("https",prog);key.SetValue("http",prog);}
            using(var key=root.CreateSubKey(@"Software\RegisteredApplications"))key.SetValue("GLASS",caps);
            Process.Start(new ProcessStartInfo("ms-settings:defaultapps"){UseShellExecute=true});
        }catch(Exception ex){Note(ex.Message);}
    }
}
