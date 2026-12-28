// Glass. The WebView2Browser multi-WebView host and its message protocol
// ported to WinForms, with a second content pane for the AI sites.
// See licenses/WebView2Browser.txt.
using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Args = System.Collections.Generic.Dictionary<string,object>;
[assembly:System.Reflection.AssemblyTitle("GLASS")]
[assembly:System.Reflection.AssemblyProduct("GLASS Browser")]
[assembly:System.Reflection.AssemblyVersion("1.0.0.58")]

sealed partial class Glass : Form {
    readonly string Shell = "https://glass.invalid/index.html";
    readonly bool incognito;
#if TEST
    bool testReceiver;
#endif
    string initialUrl,moveTicket;
    string recoveryMarker;
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GlassBrowser");
    readonly JavaScriptSerializer json = new JavaScriptSerializer {MaxJsonLength=32000000};
    readonly Dictionary<int,Page> pages = new Dictionary<int,Page>();
    readonly Dictionary<int,Rectangle> layout = new Dictionary<int,Rectangle>();
    readonly Color dark = Color.FromArgb(12,9,24);
    WebView2 ui;
    WebView2 firstPageStandby;
    Task<bool> firstPageStandbyReady;
    bool firstPageStandbyAttempted;
    Lazy<Task<CoreWebView2Environment>> webEnv;
    Task<CoreWebView2Environment> content {get{return webEnv.Value;}}
    bool ready,escapePanel,dwmRoundsFrame;
    struct Cutout { public Rectangle box; public int diameter; public bool pagesOnly; }
    readonly List<Cutout> cutouts=new List<Cutout>();
    readonly Dictionary<int,Cutout> pageFrameClips=new Dictionary<int,Cutout>();
#if TEST
    Rectangle exclusion { get {return cutouts.Count>0?cutouts[0].box:Rectangle.Empty;} }
#endif
    sealed class Page {
        public WebView2 view;
        public string pending;
        public int id;
        public bool loaded;
        public bool loading,tinted,checkVideo;
        public int status,hits;
        public DateTime hiddenSince=DateTime.UtcNow;
        public bool suspending,keepAwake;
        public int previewTicket,iconTicket;
        public DateTime previewAt;
        public ulong previewNavigation;
        public bool capturing;
        public ulong navigation,downloadNavigation,documentNavigation,completedNavigation;
        public bool provisionalPopup,committed,downloadNavigationKnown,parkedPopup;
        // A fresh tab must initialize and load even without a shell layout.
        public bool initialLoadPending=true,popupCandidate,downloadRestored;
        public int popupSourceTab;
        // Only a shell-created background URL's initial GET is eligible.
        public string retryInitialUri;
        public ulong retryInitialNavigation;
        public InitialRetryEvidence retryEvidence;
        public string committedUri,committedTitle,popupDownloadOrigin;
        public int committedStatus;
        public string storeNonce,storeBridgeId;
        public int storeEpoch;
        public DomainWarningRequest domainWarning;
        public string domainPermit;
        public ulong domainCancelledNavigation;
        public bool domainCancelled;
        public int rendererProbeTicket;
        public bool rendererProbePending,rendererProbeSlow,rendererProbeNotified;
    }
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr wp,IntPtr lp);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value,int size);

    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [STAThread] static void Main(string[] args) {
#if TEST
        if(Array.IndexOf(args,"--dock-diagnostics")>=0||Array.IndexOf(args,"--dock-fixture")>=0)SetCurrentProcessExplicitAppUserModelID("Glass.QA.Dock.OwnedGeometry");
#endif
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
#if TEST
        if(args.Length==3&&args[0]=="--verify-update"){VerifyUpdateFixture(args[1],args[2]);return;}
#endif
        if(InvalidExternalArguments(args))return;
        var externalUri=ExternalLinkArgument(args);
        bool primary,privateMode=Array.IndexOf(args,"--private")>=0;
        using(var mutex=new System.Threading.Mutex(false,BrowserMutexName(privateMode))){
            try{primary=mutex.WaitOne(0);}catch(System.Threading.AbandonedMutexException){primary=true;}
            try{
                if(!primary&&!privateMode&&externalUri!=null&&ForwardExternalLink(externalUri))return;
                // The old primary may have exited during the bounded pipe retry.
                if(!primary&&!privateMode&&externalUri!=null){
                    try{primary=mutex.WaitOne(0);}catch(System.Threading.AbandonedMutexException){primary=true;}
                }
                var glass=new Glass(args,primary);
#if TEST
                if(Array.IndexOf(args,"--profile-security-reopen")>=0)glass.profileFixturePin="58392047";
#endif
                if(!glass.BootProfileAccess()){glass.Dispose();return;}
                glass.BeginProfileGateWatch();
                if(primary&&!privateMode)glass.StartExternalLinkListener();
#if TEST
                if(Array.IndexOf(args,"--external-link-protocol-fixture")>=0){
                    try{glass.ExternalLinkProtocolFixture();}finally{glass.StopExternalLinkListener();glass.Dispose();}
                    return;
                }
                if(Array.IndexOf(args,"--external-link-fixture")>=0)glass.ExternalLinkFixtureBeforeRun();
#endif
                glass.PrepareStartupEntrance();Application.Run(glass);glass.EndRecoverySession();
                if(!glass.LaunchOnlinePending())glass.LaunchPending();
            }finally{if(primary)mutex.ReleaseMutex();}
        }
    }
    Glass(string[] args,bool primary) {
        incognito=Array.IndexOf(args,"--private")>=0;
        if(incognito) Shell+="?private";
        else if(!primary) Shell+="?extra";
        int ticket=Array.IndexOf(args,"--move");
        if(ticket>=0&&args.Length>ticket+1)moveTicket=args[ticket+1];
        initialUrl=ExternalLinkArgument(args);
        Text = incognito?"GLASS — Инкогнито":"GLASS";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle = FormBorderStyle.None;
        BackColor = dark;
        Controls.Add(surface);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        var a = Screen.PrimaryScreen.WorkingArea;
        MinimumSize = new Size(480,430);
        Size = new Size(Math.Min(1440,a.Width-40),Math.Min(920,a.Height-36));
        Shown += Start;
        Shown += delegate{BeginDockWatch();};
        SizeChanged+=delegate{RoundFrame();};RoundFrame();
        Resize += delegate { if(modeHost==null){SyncWebViewVisibility();SyncFrame();} };
        Activated += delegate { if(modeHost==null)RefreshPresentedViews(); };
        LocationChanged += delegate { if(modeHost==null)SyncFrame(); };
        InitMini();
        FormClosing += delegate { ClearSiteNotices();StopVideoAll();SaveClosedWindowHistory();CancelExternalApp(false);CancelGoogleIdentity();CancelPasskey();StopDockWatch();StopShellReadiness();ClearQuickShot(); HideStartupCover();ready=false;foreach(var task in translations.Values)task.stop.Cancel();DisposeAlternate();timer.Dispose();localClient.Dispose();online.Dispose();gemKey=""; };
    }
    protected override CreateParams CreateParams {
        get { var p=base.CreateParams; if(TopLevel)p.Style |= 0x20000 | 0x10000 | 0x80000; return p; }
    }
    WebView2 MakeView(bool shell) {
        WebView2 v = new StableViewport(this);
        v.DefaultBackgroundColor = shell ? dark : Color.White;
        v.AllowExternalDrop = false;
        v.Visible = shell;
        v.KeyDown += Shortcut;
        if (shell) v.Dock=DockStyle.Fill;
        surface.Controls.Add(v);
        v.BringToFront();
        return v;
    }
    Lazy<Task<CoreWebView2Environment>> NewContentEnvironment() {
        var data=Data;
#if TEST
        data=Path.Combine(Root,"testing");
#endif
        return new Lazy<Task<CoreWebView2Environment>>(()=>WebEnvironment(data));
    }
    bool BeginRecoverySession(string data) {
        if(incognito||Shell.Contains("?")||modeHost!=null)return false;
        try {
            var marker=Path.Combine(data,"regular-session-open");
            Directory.CreateDirectory(data);
            bool interrupted=File.Exists(marker);
            // The regular primary process owns this marker; extra/private windows never touch it.
            using(new FileStream(marker,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read)) {}
            recoveryMarker=marker;
            return interrupted;
        } catch(IOException) {return false;}
          catch(UnauthorizedAccessException) {return false;}
    }
    void EndRecoverySession() {
        if(recoveryMarker==null||shellFailed||!shellPresented)return; // A failed shell cannot save a clean session on close.
        try {File.Delete(recoveryMarker);}
        catch(IOException) {}
        catch(UnauthorizedAccessException) {}
    }
    async void Start(object sender, EventArgs ev) {
        try {
            shownAt=startup.ElapsedMilliseconds;
            BeginShellReadiness();
            ShowStartupCover();
            int rounded = 2;
            if(modeHost==null){dwmRoundsFrame=DwmSetWindowAttribute(Handle,33,ref rounded,4)==0;RoundFrame();}
            var loadRules=SharedRules.Value;
            var data = Data;
#if TEST
            data = Path.Combine(Root,"testing");
#endif
            var loadDomainList=GlassDomainList.StartBundled(Root,DeviceRoot);
            PrepareFreshWelcome(data);
            ui=MakeView(true);
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(data,"Shell"));
            if(IsDisposed||shellFailed)return;
            webEnv=NewContentEnvironment();
            await InitializeView(ui,env);
            if(IsDisposed||shellFailed)return;
            var core=ui.CoreWebView2;
            if(core==null)throw new InvalidOperationException("Shell WebView2 not initialized.");
            UpdateViewVisibility(FrameIconic(),true);
            core.SetVirtualHostNameToFolderMapping("glass.invalid", Path.Combine(Root,"ui"), CoreWebView2HostResourceAccessKind.Deny);
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreBrowserAcceleratorKeysEnabled=false;
            core.Settings.IsZoomControlEnabled=false;
            core.Settings.IsPinchZoomEnabled=false;
            core.Settings.AreDefaultContextMenusEnabled=true;
            // Keep native editing actions for trusted browser inputs, not the shell's page/navigation commands.
            core.ContextMenuRequested+=(s,e)=>{
                if(core.Source!=Shell||!e.ContextMenuTarget.IsEditable){e.Handled=true;return;}
                for(int i=e.MenuItems.Count-1;i>=0;i--){
                    var item=e.MenuItems[i];var name=item.Name;
                    if(name!="cut"&&name!="copy"&&name!="paste"&&name!="pasteAndMatchStyle"&&name!="selectAll"&&name!="undo"&&name!="redo")e.MenuItems.RemoveAt(i);
                }
                if(e.MenuItems.Count==0)e.Handled=true;
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--download-history-reopen-fixture")>=0){
                    Log("Shell edit menu: "+String.Join(",",System.Linq.Enumerable.Select(e.MenuItems,item=>item.Name)));
                    e.Handled=true;
                }
#endif
            };
            AttachGlassContext(ui,core);
            core.Settings.IsStatusBarEnabled=false;
            core.NavigationStarting+=(s,e)=>{e.Cancel=e.Uri!=Shell;};
            // The privileged shell never embeds navigable documents, grants web
            // permissions or launches protocol handlers via WebView2 defaults.
            // Retain CSP as another independent layer.
            core.FrameNavigationStarting+=(s,e)=>{e.Cancel=true;};
            core.LaunchingExternalUriScheme+=(s,e)=>{e.Cancel=true;};
            core.PermissionRequested+=(s,e)=>{e.SavesInProfile=false;e.State=CoreWebView2PermissionState.Deny;};
            core.NewWindowRequested+=(s,e)=>{e.Handled=true;};
            core.WebMessageReceived+=MessageFromUI;
            core.NavigationCompleted+=(s,e)=>{
                if(!e.IsSuccess){if(!IsDisposed&&!Disposing&&e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)FailShell("Не удалось открыть интерфейс Glass.");return;}
                if(core.Source==Shell){shellDocumentReady=true;PresentReadyShell();}
            };
            core.ProcessFailed+=(s,e)=>ShellProcessFailed(e.ProcessFailedKind);
            rules=await loadRules;
            await loadDomainList;
            if(IsDisposed||shellFailed)return;
            var recover=BeginRecoverySession(data);
            if(recover)await core.AddScriptToExecuteOnDocumentCreatedAsync("if(window===window.top)window.glassInterruptedSession=true;");
            if(IsDisposed||shellFailed)return;
            ready=true;
            StartFeatures(); StartIdeas();
            core.Navigate(Shell);
#if !TEST
            if(!incognito&&modeHost==null&&!Shell.Contains("?"))CheckOnlineUpdate();
#endif
#if TEST
            if(!testReceiver&&modeHost==null)await Exercise();
#endif
        } catch(Exception ex) {
            HideStartupCover();
#if TEST
            File.WriteAllText(Path.Combine(Root,"failure.txt"),ex.ToString()); Close();
#else
            if(!IsDisposed&&!Disposing) {Debug.WriteLine(ex.GetType().Name);FailShell("Не удалось запустить интерфейс. Проверьте Microsoft Edge WebView2 Runtime.");}
#endif
        }
    }
    void Shortcut(object s, KeyEventArgs e) {
        if(Frame.profileBlocked){e.Handled=true;e.SuppressKeyPress=true;return;}
        string action = null;
        if(e.Control && e.Alt && !e.Shift && e.KeyCode==Keys.G)action="toggleAllGroups";
        else if(e.Control && !e.Alt) {
            if(!e.Shift && e.KeyCode>=Keys.D1 && e.KeyCode<=Keys.D9)
                action="tabNumber"+(e.KeyCode-Keys.D0);
            switch(e.KeyCode) {
                case Keys.T: action=e.Shift?"restore":"new"; break;
                case Keys.W: action="close"; break;
                case Keys.L: action="address"; break;
                case Keys.R: action="reload"; break;
                case Keys.H: action="history"; break;
                case Keys.J: action="downloads"; break;
                case Keys.D: action=e.Shift?"split":"bookmark"; break;
                case Keys.B: action=e.Shift?"toggleMarks":"favorites"; break;
                case Keys.Tab: action=e.Shift?"recentBack":"recentNext"; break;
                case Keys.P: if(e.Shift)action="floatVideo";break;
                case Keys.K: action=e.Shift?"findWords":"tablist"; break;
                case Keys.M: if(e.Shift)action="tasks"; break;
                case Keys.F: action=e.Shift?"focusMode":"pageFind";break;
                case Keys.Add:case Keys.Oemplus:action="zoomIn";break;
                case Keys.Subtract:case Keys.OemMinus:action="zoomOut";break;
                case Keys.D0:case Keys.NumPad0:action="zoomReset";break;
                case Keys.A: if(e.Shift)action="ai"; break;
                case Keys.N: if(e.Shift)action="incognito";break;
                case Keys.E: if(e.Shift)action="overview";break;
                case Keys.S: if(e.Shift)action="prompt";break;
                case Keys.U: if(e.Shift)action="orientation";break;
                case Keys.Oemcomma: if(!e.Shift)action="settings";break;
            }
        } else if(e.Alt) {
            if(e.KeyCode==Keys.Left)action="back";
            if(e.KeyCode==Keys.Right)action="forward";
            if(e.KeyCode==Keys.Home)action="home";
        } else if(e.KeyCode==Keys.F9)action="article";
        else if(e.KeyCode==Keys.Escape && s!=ui && escapePanel)action="escape";
        else if(e.KeyCode==Keys.F5)action="reload";
        else if(e.KeyCode==Keys.F11)action="maximize";
        if(action!=null) {
            e.Handled=true; e.SuppressKeyPress=true;
            int origin=0;
            foreach(var pair in pages)if(pair.Value.view==s)origin=pair.Key;
            BeginInvoke(new Action(()=>{Send("shortcut",new {action,origin});if(action=="recentNext"||action=="recentBack")watchCtrl.Start();}));
        }
    }
    void Send(object message,object args) {
        if(!ready||shellFailed||IsDisposed||Disposing||ui==null||ui.IsDisposed)return;
        try{
            var core=ui.CoreWebView2;
            if(core!=null&&core.Source==Shell)core.PostWebMessageAsJson(json.Serialize(new {message,args}));
        }catch(InvalidOperationException){/* WebView2 may be shutting down; ProcessFailed or the readiness watchdog owns recovery. */}
        catch(COMException){/* Avoid a second crash on a stale renderer. */}
    }
    static bool IsWeb(string text) {
        Uri u;
        return text!=null && text.Length<=32768 && text==text.Trim() &&
            !System.Linq.Enumerable.Any(text,ch=>Char.IsControl(ch)||ch=='\\') && Uri.TryCreate(text,UriKind.Absolute,out u) &&
            (u.Scheme=="http" || u.Scheme=="https") && !String.IsNullOrEmpty(u.Host) && u.UserInfo.Length==0;
    }
    static string Assistant(int id) {return id==-2?"https://gemini.google.com/app":"https://chatgpt.com/";}
    static int Number(Args a,string k) {return a.ContainsKey(k)?Convert.ToInt32(a[k]):0;}
    void MessageFromUI(object sender,CoreWebView2WebMessageReceivedEventArgs e) {
        if(Frame.profileBlocked||Frame.profilePromptOpen||resetting||!ready||shellFailed||IsDisposed||Disposing||ui==null||ui.IsDisposed)return;
        try {
            var core=ui.CoreWebView2;
            if(core==null||!ReferenceEquals(sender,core)||e.Source!=Shell||core.Source!=Shell)return;
            Args m=json.Deserialize<Args>(e.WebMessageAsJson);
            var args=(Args)m["args"];
            int id=Number(args,"tabId");
            Page p; pages.TryGetValue(id,out p);
            var c=p!=null && p.loaded?p.view.CoreWebView2:null;
            switch(m["message"].ToString()) {
                case "closedWindowSnapshot":SetClosedWindowSnapshot(args);break;
                case "closedWindowList":ListClosedWindows();break;
                case "closedWindowRestore":RestoreClosedWindow(args);break;
                case "closedWindowClear":ClearClosedWindows();break;
                case "pagePositionCapture":CaptureOrdinaryPagePosition(p,args);break;
                case "pagePositionApply":ApplyOrdinaryPagePosition(p,args);break;
                case "externalAppDecision":CompleteExternalApp(args);break;
                case "screenshotCapture":if(args.ContainsKey("full")&&Convert.ToBoolean(args["full"]))CaptureFullShot(p,Number(args,"request"));else CaptureQuickShot(p,Number(args,"request"));break;
                case "mediaCenterScan":ScanMedia(Number(args,"request"));break;
                case "videoScan":ScanVideo(p,Number(args,"ticket"),Convert.ToString(args["uri"]));break;
                case "videoGeminiModels":VideoGeminiModelList(p,args);break;
                case "videoStart":StartVideo(p,args);break;
                case "videoStop":if(videoJob!=null&&videoJob.page==p&&videoJob.id==Convert.ToString(args["id"]))EndVideo(videoJob,"Перевод видео остановлен.");break;
                case "videoTranscript":VideoTranscript(p,args);break;
                case "videoJump":JumpVideo(p,args);break;
                case "mediaCenterControl":MediaControl(p,Convert.ToString(args["command"]),Convert.ToString(args["uri"]));break;
                case "savePdfMarks":SavePdfMarks(args);break;
                case "screenshotDiscard":if(shotRequest==Number(args,"request")){shotRequest=0;ClearQuickShot();}break;
                case "screenshotCopy":ExportQuickShot(false,Number(args,"request"),args);break;
                case "screenshotSave":ExportQuickShot(true,Number(args,"request"),args);break;
                case "launchAddon":if(!incognito)LaunchAddon(Convert.ToString(args["id"]));break;
                case "account":if(!incognito)AccountRequest(args);break;
                case "sendFeedback":SendFeedback(args);break;
                case "rememberAccount":if(!incognito)SaveAccount(args);break;
                case "fillSavedLogin":if(!incognito&&ModeActive&&id>0&&p!=null&&p.loaded)BeginInvoke(new Action(()=>FillSavedLogin(p,args)));break;
                case "10": case "1":
                    if (id==0 || id < -2) break;
                    string uri=id<0?Assistant(id):Convert.ToString(args["uri"]);
                    if(!IsWeb(uri))break;
                    autoRetryOffers.Remove(id);
                    if(p==null) Open(id,uri,args.ContainsKey("popup")&&Convert.ToBoolean(args["popup"]),Number(args,"popupSourceTab"),args.ContainsKey("popupSourceOrigin")?Convert.ToString(args["popupSourceOrigin"]):null,0,
                        id>0&&args.ContainsKey("backgroundInitial")&&Convert.ToBoolean(args["backgroundInitial"])&&args.ContainsKey("active")&&!Convert.ToBoolean(args["active"]));
                    else {
                        ClearInitialRetry(p);
                        if(!p.provisionalPopup)p.popupCandidate=false;
                        NavigateTab(p,uri);
                    }
                    break;
                case "3": ClearInitialRetry(p);autoRetryOffers.Remove(id);if(c!=null && c.CanGoForward)c.GoForward();break;
                case "4": ClearInitialRetry(p);autoRetryOffers.Remove(id);if(c!=null && c.CanGoBack)c.GoBack();break;
                case "7": ClearInitialRetry(p);autoRetryOffers.Remove(id);if(c!=null)ReloadTab(p);break;
                case "8": ClearInitialRetry(p);autoRetryOffers.Remove(id);if(c!=null)c.Stop();break;
                case "12": break;
                case "13": autoRetryOffers.Remove(id);if(p!=null)StopVideoFor(p);ForgetTranslation(id);if(p!=null) CloseContentPage(p);break;
                case "14": if(ModeActive)Frame.BeginInvoke(new Action(Frame.Close));break;
                case "themeIcon": SetThemeIcon((string)args["name"]);break;
                case "contextAppearance": SetContextAppearance(args);break;
                case "layout":
                    var affected=new HashSet<int>(layout.Keys);
                    layout.Clear();
                    foreground.Clear();
                    if(args.ContainsKey("keep"))foreach(var key in (System.Collections.ArrayList)args["keep"])foreground.Add(Convert.ToInt32(key));
                    CheckVideoForeground();
                    escapePanel=args.ContainsKey("escape") && Convert.ToBoolean(args["escape"]);
                    cutouts.Clear();pageFrameClips.Clear();
                    foreach(object entry in (System.Collections.ArrayList)args["rects"]) {
                        var r=(Args)entry;
                        var area=new Rectangle(Number(r,"x"),Number(r,"y"),Number(r,"w"),Number(r,"h"));
                        if(Number(r,"id")==0){
                            int d=Math.Min(Math.Min(area.Width,area.Height),Number(r,"diameter"));
                            cutouts.Add(new Cutout{box=area,diameter=d,pagesOnly=r.ContainsKey("pagesOnly")});
                        }
                        else {
                            int pageId=Number(r,"id");layout[pageId]=area;
                            Args f=pageId>0&&r.ContainsKey("frame")?r["frame"] as Args:null;
                            if(f!=null){var box=new Rectangle(Number(f,"x"),Number(f,"y"),Number(f,"w"),Number(f,"h"));int diameter=Math.Min(Math.Min(box.Width,box.Height),Number(f,"diameter"));
                                if(diameter>0&&box.IntersectsWith(area))pageFrameClips[pageId]=new Cutout{box=box,diameter=diameter};}
                        }
                    }
                    foreach(var session in translations.Values)session.client.Place();
                    affected.UnionWith(layout.Keys);
                    foreach(int key in affected){
                        Page changed;
                        if(pages.TryGetValue(key,out changed))Position(changed);
                    }
                    break;
                #if TEST
                case "testError":Log(Convert.ToString(args["message"]));break;
#endif
                case "diagnostics":Diagnostics();break;
                case "dockSpace":
                    if(!incognito||modeHost==null){Frame.SetDock(Number(args,"size"));Frame.SyncFrame();}
                    break;
                case "arcWeatherSearch":if(!incognito)ArcWeatherSearch(args);break;
                case "arcWeatherCurrent":if(!incognito)ArcWeatherCurrent(args);break;
                case "arcCurrencyRates":if(!incognito)ArcCurrencyRates(args);break;
                case "webHints":Suggest(args);break;
                case "domainReputationConfig":ConfigureDomainProtection(args);break;
                case "domainReputationStatus":RefreshDomainStatus();break;
                case "domainReputationDecision":CompleteDomainDecision(p,args);break;
                case "cancelWebHints":CancelHints(args);break;
                case "gesturePreferences":ConfigureGestures(args);break;
                case "gemKey":BeginInvoke(new Action(KeyPrompt));break;
                case "gemForget":if(gemRequest!=null)gemRequest.Cancel();gemKey="";Send("gemStatus",new{available=false});break;
                case "gemCancel":if(gemRequest!=null)gemRequest.Cancel();break;
                case "gemSend":SendGem(args);break;
                case "retryBackgroundPage":
                    RetryBackgroundPage(id,args.ContainsKey("token")?Convert.ToString(args["token"]):"");break;
                case "retryPage":
                    if(id<=0||!IsWeb(Convert.ToString(args["uri"])))break;
                    autoRetryOffers.Remove(id);
                    if(p!=null){pages.Remove(id);p.view.Dispose();}
                    Open(id,Convert.ToString(args["uri"]));break;
                case "shelfDrop":ui.AllowExternalDrop=(bool)args["on"];break;
                case "focus": if(p!=null && p.view.Visible)p.view.Focus();else ui.Focus();break;
                case "maximize": ToggleMax(); break;
                case "minimize": Frame.DeferNativeMinimize();break;
                case "drag": case "size":
                    int edge=Number(args,"edge");
                    if (edge<0 || edge>8 || (edge!=0 && Frame.WindowState==FormWindowState.Maximized))break;
                    BeginInvoke(new Action(delegate {
                        ReleaseCapture();
                        SendMessage(Frame.Handle,0x112,(IntPtr)(edge==0?0xf012:0xf000+edge),IntPtr.Zero);
                    }));
                    break;
                default: FeatureCommand(m["message"].ToString(),args,p);break;
                case "external":
                    if(id==-1 || id==-2) Process.Start(new ProcessStartInfo(Assistant(id)){UseShellExecute=true});
                    break;
            }
        } catch(Exception ex) {Send("error",new {detail=ex.Message});}
    }
    void ToggleMax(){
        if(modeHost!=null){Frame.ToggleMax();return;}
        if(WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;
        else {
            SetDock(dockSpace);
            WindowState=FormWindowState.Maximized;
        }
    }
    void ParkLoadingView(WebView2 view){
        view.TabStop=false;
        int w=Math.Max(320,ClientSize.Width),h=Math.Max(240,ClientSize.Height-80);
        view.Bounds=new Rectangle(-w-16,-h-16,w,h);
        var hidden=new Region();hidden.MakeEmpty();view.Region=hidden;
        view.SendToBack();view.Visible=true;
    }
    void Position(Page p) {
        if(p.domainWarning!=null){if(p.view!=null&&!p.view.IsDisposed)p.view.Visible=false;return;}
        if(p.view.IsDisposed)return;
        if(shellFailed||FrameIconic()){p.view.Visible=false;return;}
        Rectangle r;
        if(!layout.TryGetValue(p.id,out r) || r.Width<=0 || r.Height<=0) {
            // Keep fresh background controllers clipped until their first load.
            if(p.id>0&&(p.initialLoadPending||p.provisionalPopup&&!p.committed)&&ModeActive&&surface.Visible){
                if(!p.parkedPopup){p.parkedPopup=true;ParkLoadingView(p.view);}
                else p.view.Visible=true;
                return;
            }
            if(p.parkedPopup){p.view.Visible=false;p.parkedPopup=false;p.view.TabStop=true;p.view.Region=null;p.view.BringToFront();p.hiddenSince=DateTime.UtcNow;p.previewTicket++;}
            if(p.view.Visible){p.hiddenSince=DateTime.UtcNow;p.previewTicket++;}
            p.view.Visible=false;return;
        }
        if(p.parkedPopup){p.view.Visible=false;p.parkedPopup=false;p.view.TabStop=true;p.view.Region=null;p.view.BringToFront();}
        var wasHidden=!p.view.Visible;
        if(wasHidden)Resume(p);
        var bounds=Rectangle.Intersect(ClientRectangle,r);
        if(p.view.Bounds!=bounds)p.view.Bounds=bounds;
        Region clip=null;Cutout frameClip;
        if(pageFrameClips.TryGetValue(p.id,out frameClip)){
            var box=frameClip.box;box.Offset(-p.view.Left,-p.view.Top);
            using(var path=RoundedBox(box,frameClip.diameter))clip=new Region(path);
            clip.Intersect(p.view.ClientRectangle);
        }
        foreach(var item in cutouts){
            if(item.pagesOnly&&p.id<0)continue;
            var box=item.box;
            if(!box.IntersectsWith(p.view.Bounds))continue;
            if(clip==null)clip=new Region(p.view.ClientRectangle);
            // Clip the whole rounded menu, even if it straddles the toolbar or two pages.
            box.Offset(-p.view.Left,-p.view.Top);
            if(item.diameter<=0)clip.Exclude(box);
            else using(var path=RoundedBox(box,item.diameter))
                using(var hole=new Region(path))clip.Exclude(hole);
        }
        if(clip!=null||p.view.Region!=null)p.view.Region=clip;
        p.view.Visible=true;
        NotifyPageUnresponsive(p);
        if(wasHidden && p.loaded && !p.loading)ScheduleImage(p);
    }
    void UpdateState(Page p,object message) {
        if(p.domainWarning!=null)return;
        if(p.view.IsDisposed || !p.loaded)return;
        var c=p.view.CoreWebView2;
        Send(message,new {tabId=p.id,uri=c.Source,title=c.DocumentTitle,canGoBack=c.CanGoBack,canGoForward=c.CanGoForward,
            isLoading=p.loading,status=p.status});
    }
    // The favicon may arrive before the first source update or after navigation completes.
    async void ReadTabIcon(Page p,CoreWebView2 core,bool afterLoad){
        if(p.id<1)return;
        int ticket=++p.iconTicket;
        ulong navigation=p.navigation;
        try{
            if(afterLoad)await Task.Delay(180);
            if(p.view.IsDisposed||p.navigation!=navigation||ticket!=p.iconTicket)return;
            string url=core.Source;
            if(!IsWeb(url)||String.IsNullOrEmpty(core.FaviconUri))return;
            using(var data=await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png)){
                if(data==null||p.view.IsDisposed||p.navigation!=navigation||ticket!=p.iconTicket)return;
                // Some WebView2 stream wrappers implement Read but not Seek or Length.
                using(var png=new MemoryStream()){
                    var chunk=new byte[8192];
                    int n;
                    while((n=data.Read(chunk,0,chunk.Length))>0){
                        if(png.Length+n>1024*1024)return;
                        png.Write(chunk,0,n);
                    }
                    if(png.Length==0)return;
                    png.Position=0;
                    using(var image=Image.FromStream(png))
                    using(var small=new Bitmap(image,32,32))
                    using(var buffer=new MemoryStream()){
                        small.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);
                        Send(20,new {tabId=p.id,uri=url,icon="data:image/png;base64,"+Convert.ToBase64String(buffer.ToArray())});
                    }
                }
            }
        }catch(Exception ex){
#if TEST
            Log("Icon read "+ex);
#endif
            Debug.WriteLine(ex.Message);
        }
    }
    void BeginFirstPageStandby() {
        // Only the main, ordinary window warms a blank controller; never touch a web origin.
        if(firstPageStandbyAttempted||incognito||modeHost!=null||Shell.Contains("?")||
            IsDisposed||Disposing||pages.Count!=0)return;
        firstPageStandbyAttempted=true;
        var view=MakeView(false);
        if(ModeActive&&surface.Visible&&!FrameIconic())ParkLoadingView(view);
        firstPageStandby=view;
        firstPageStandbyReady=InitializeFirstPageStandby(view);
    }
    async Task<bool> InitializeFirstPageStandby(WebView2 view) {
        try {
            var env=await content;
            if(view.IsDisposed)return false;
            await InitializeView(view,env);
            return !view.IsDisposed;
        } catch(Exception) {
            // An unclaimed failed standby must not prevent a later normal Open.
            if(firstPageStandby==view){
                if(content.IsFaulted)webEnv=NewContentEnvironment();
                DropFirstPageStandby(view);
            }
            return false;
        }
    }
    void DropFirstPageStandby(WebView2 view) {
        firstPageStandby=null;
        firstPageStandbyReady=null;
        if(!view.IsDisposed)view.Dispose();
    }
    async void Open(int id,string uri,bool popup=false,int sourceTab=0,string sourceOrigin=null,int openAttempts=0,bool backgroundRetry=false) {
        var standby=id>0 ? firstPageStandby : null;
        var standbyReady=standby==null ? null : firstPageStandbyReady;
        if(standby!=null){
            firstPageStandby=null;
            firstPageStandbyReady=null;
        } else if(firstPageStandby!=null)DropFirstPageStandby(firstPageStandby);
        Page opener;
        string popupOrigin=popup?DownloadOrigin(sourceOrigin):"";
        if(popup&&String.IsNullOrEmpty(popupOrigin)&&pages.TryGetValue(sourceTab,out opener)&&opener.committed)popupOrigin=DownloadOrigin(opener.committedUri);
        var p=new Page {id=id,pending=uri,provisionalPopup=popup,popupCandidate=popup,
            popupDownloadOrigin=popupOrigin,popupSourceTab=sourceTab,retryInitialUri=backgroundRetry&&id>0?uri:null};
        using(var quit=new System.Threading.CancellationTokenSource()){
        var deadline=Task.Delay(TabStartupTimeout,quit.Token);
        var environment=webEnv;
        try {
            p.view=standby??MakeView(false);
            p.parkedPopup=standby!=null&&standby.Region!=null;
            pages.Add(id,p);
            Position(p);
            if(standbyReady!=null && !await AwaitTabStartup(standbyReady,deadline)){
                if(p.view.IsDisposed)return;
                p.view.Dispose();
                p.view=MakeView(false);
                p.parkedPopup=false;
                Position(p);
                // Replace a faulted lazy environment, not the environment shared by other views.
                RefreshFailedTabEnvironment(environment,false);
                environment=webEnv;
                standby=null;
            }
            var env=await AwaitTabStartup(environment.Value,deadline);
            if(p.view.IsDisposed)return;
            if(standby==null)await AwaitTabStartup(InitializeView(p.view,env),deadline);
            if(p.view.IsDisposed)return;
            var c=p.view.CoreWebView2;
            c.Settings.AreHostObjectsAllowed=false;
            c.Settings.IsWebMessageEnabled=false;
            // Keep WebView2's default SmartScreen request enabled. Windows
            // policy/user settings may override it; no policy/registry changes.
            try{c.Settings.IsReputationCheckingRequired=true;domainSmartScreenRequested=c.Settings.IsReputationCheckingRequired;}
            catch(NotImplementedException){}catch(System.Runtime.InteropServices.COMException){}
            c.Settings.IsStatusBarEnabled=true;
            FormOptions(c);
            ApplySiteAppearance(c);
            AttachFeatures(p,c,env);DailyAttach(p,c,env);AttachGestures(p,c);AttachPrivacySurface(p,c,env);AttachGlassContext(p.view,c,p);AttachSiteNotifications(p,c);AttachDomainFrames(p,c);
            p.view.GotFocus+=delegate{if(!p.parkedPopup&&layout.ContainsKey(id))Send("contentFocus",new{tabId=id,mouse=GestureKeyDown(1)||GestureKeyDown(2)||GestureKeyDown(4)});};
            c.NavigationStarting+=(s,e)=>{
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--foreground-popup-fixture")>=0)Log("Nav start "+id+" "+e.NavigationId+" "+e.Uri);
#endif
                // A new/redirected navigation invalidates a prior retry offer.
                Page navOwner;
                if(!pages.TryGetValue(id,out navOwner)||!object.ReferenceEquals(navOwner,p)){e.Cancel=true;return;}
                autoRetryOffers.Remove(id);
                TrackInitialRetry(p,e);
                if(HandleStoreRequest(p,c,e)){ClearInitialRetry(p);return;}
                if(!IsWeb(e.Uri)){ClearInitialRetry(p);e.Cancel=true;QueueExternalApp(e.Uri,c.Source,e.IsUserInitiated,false,c);return;}
                // Expire approvals as soon as a new document is attempted,
                // even when a reload keeps Source unchanged.
                if(!e.IsRedirected)InvalidateExternalAppSource(c);
                if(BlockDomainNavigation(p,e)){ClearInitialRetry(p);return;}
                if(!ApplyPrivacySurface(p,c,e.Uri)){ClearInitialRetry(p);e.Cancel=true;return;}
                CookiePrivacyNavigationStarting(p,c,e);
                p.domainCancelled=false;
                if(!e.IsRedirected||p.navigation!=e.NavigationId)ResetPageRendererProbe(p);
                ResetStoreBridge(p);
                if(!e.IsRedirected){
                    p.downloadNavigationKnown=false;p.downloadNavigation=0;p.downloadRestored=false;p.documentNavigation=0;
                }
                p.pending=e.Uri;
                StopVideoFor(p);FormOptions(c,e.Uri);ForgetTranslation(id);p.checkVideo=false;p.hits=0;p.loading=true; p.status=0;p.navigation=e.NavigationId;
                Send(5,new { tabId=id,uri=e.Uri });
            };
            string backgroundMarker=await AwaitTabStartup(AttachBackgroundLinks(c),deadline);
            if(p.view.IsDisposed)return;
            c.LaunchingExternalUriScheme+=(s,e)=>{e.Cancel=true;QueueExternalApp(e.Uri,e.InitiatingOrigin,e.IsUserInitiated,true,c);};
            c.NewWindowRequested+=(s,e)=>HandleLinkPopup(e,backgroundMarker,c,p);
            c.WindowCloseRequested+=(s,e)=>Send(13,new {tabId=id});
            c.DocumentTitleChanged+=(s,e)=>{
                ReleaseDownloadStateGuard(p,c);
                if(p.downloadNavigationKnown)return;
                if(p.committed&&(p.documentNavigation==p.navigation||p.downloadRestored))p.committedTitle=c.DocumentTitle;
                UpdateState(p,11);
            };
            c.SourceChanged+=(s,e)=>{
                CheckExternalAppSource(c);ReleaseDownloadStateGuard(p,c);if(p.downloadNavigationKnown)return;
                if(!e.IsNewDocument&&p.committed&&(p.documentNavigation==p.navigation||p.downloadRestored)&&IsWeb(c.Source))p.committedUri=c.Source;
                UpdateStoreOffer(p);UpdateState(p,2);if(!e.IsNewDocument)Tint(p);
            };
            c.ContentLoading+=(s,e)=>{
                if(!e.IsErrorPage&&e.NavigationId==p.navigation&&!p.downloadNavigationKnown&&(e.NavigationId==0||p.downloadNavigation!=e.NavigationId)&&IsWeb(c.Source)){
                    ClearInitialRetry(p);
                    p.documentNavigation=e.NavigationId;
                    p.committed=true;p.committedUri=c.Source;p.committedTitle=c.DocumentTitle;p.committedStatus=p.status;
                    p.popupCandidate=false;
                    if(p.provisionalPopup){p.provisionalPopup=false;UpdateState(p,2);Send("popupReady",new{tabId=id});}
                }
            };
            c.DOMContentLoaded+=(s,e)=>{
                // Error documents can emit DOMContentLoaded; never promote on it.
                if(p.documentNavigation==e.NavigationId&&!p.downloadNavigationKnown){p.committedTitle=c.DocumentTitle;Tint(p);}
            };
            c.HistoryChanged+=(s,e)=>{ReleaseDownloadStateGuard(p,c);if(!p.downloadNavigationKnown)UpdateState(p,2);};
            c.NavigationCompleted+=(s,e)=>{
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--foreground-popup-fixture")>=0)Log("Nav completed "+id+" "+e.NavigationId+" "+c.Source+" ok="+e.IsSuccess);
#endif
                if(p.domainCancelled&&p.domainCancelledNavigation==e.NavigationId){CookiePrivacyNavigationCompleted(p,c,e);return;}
                if(p.navigation!=e.NavigationId)return;
                CookiePrivacyNavigationCompleted(p,c,e);
                p.completedNavigation=e.NavigationId;
                p.loading=false;p.initialLoadPending=false;
                if(e.NavigationId!=0&&p.downloadNavigation==e.NavigationId){RestoreDownloadNavigation(p,c);return;}
                p.status=e.HttpStatusCode;
                if(e.IsSuccess&&IsWeb(c.Source)){
                    ClearInitialRetry(p);
                    p.documentNavigation=e.NavigationId;
                    p.committed=true;p.committedUri=c.Source;p.committedTitle=c.DocumentTitle;p.committedStatus=p.status;
                    p.popupCandidate=false;UpdateState(p,6);
                    if(p.provisionalPopup){p.provisionalPopup=false;Send("popupReady",new{tabId=id});}
                    Position(p);UpdateStoreOffer(p);DetectLanguage(p);if(id>0&&firstPageAt==0)firstPageAt=startup.ElapsedMilliseconds;Tint(p);ScheduleImage(p);ReadTabIcon(p,c,true);
                }else{
                    Position(p);
                    if(!e.IsSuccess&&e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled){ClearInitialRetry(p);FinishCanceledNavigation(p,c,e.NavigationId);}
                    else if(!e.IsSuccess)ReportNavigationFailure(p,e.NavigationId,e.WebErrorStatus);
                    else UpdateState(p,6);
                }
            };
            c.FaviconChanged+=(s,e)=>ReadTabIcon(p,c,false);
            c.ProcessFailed+=(s,e)=>{
                var kind=e.ProcessFailedKind;
                if(kind==CoreWebView2ProcessFailedKind.RenderProcessUnresponsive){
                    // Hung scripts often recover; never dispose the page on this event.
                    ulong nav=p.navigation;
                    int ticket=p.rendererProbeTicket;
                    if(!IsDisposed&&!Disposing)try{BeginInvoke(new Action(()=>ProbePageResponsiveness(p,c,nav,ticket)));}
                    catch(InvalidOperationException){}
                    return;
                }
                if(kind==CoreWebView2ProcessFailedKind.BrowserProcessExited||
                    kind==CoreWebView2ProcessFailedKind.RenderProcessExited){
                    if(kind==CoreWebView2ProcessFailedKind.BrowserProcessExited)
                        RefreshFailedTabEnvironment(environment,true);
                    // A genuine process exit still uses existing recovery, off callback stack.
                    if(!IsDisposed&&!Disposing)try{BeginInvoke(new Action(()=>FailTab(p,"renderer")));}
                    catch(InvalidOperationException){}
                }
            };
            // Some Chromium network failures arrive as WebErrorStatus.Unknown.
            // Collect only this background GET's main-document network reason.
            await StartInitialRetryEvidence(p,c);
            if(p.view.IsDisposed)return;
            await PrepareInitialCookiePrivacy(p,c);
            if(p.view.IsDisposed)return;
            p.loaded=true;
            NavigateTab(p,p.pending);
        } catch(Exception ex) {
            RefreshFailedTabEnvironment(environment,ex is TimeoutException);
            // Retry creation once only, never reissue a started navigation.
            Page current;
            if(id>0&&openAttempts==0&&!p.loaded&&!layout.ContainsKey(id)&&
                !IsDisposed&&!Disposing&&!shellFailed&&pages.TryGetValue(id,out current)&&object.ReferenceEquals(p,current)){
                pages.Remove(id);
                if(p.view!=null&&!p.view.IsDisposed)p.view.Dispose();
                Open(id,p.pending,popup,sourceTab,sourceOrigin,1,p.retryInitialUri!=null);
            }else if(p.view==null)Send("pageError",new{tabId=id,kind="create",uri=p.pending,retryToken=OfferInitialRetry(p,false,0)});
            else FailTab(p,ex is TimeoutException?"timeout":"create");
        } finally {quit.Cancel();}
        }
    }
}
