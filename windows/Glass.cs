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
[assembly:System.Reflection.AssemblyVersion("1.0.0.10")]

sealed partial class Glass : Form {
    readonly string Shell = "https://glass.invalid/index.html";
    readonly bool incognito;
#if TEST
    bool testReceiver;
#endif
    string initialUrl,moveTicket;
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GlassBrowser");
    readonly JavaScriptSerializer json = new JavaScriptSerializer {MaxJsonLength=32000000};
    readonly Dictionary<int,Page> pages = new Dictionary<int,Page>();
    readonly Dictionary<int,Rectangle> layout = new Dictionary<int,Rectangle>();
    readonly Color dark = Color.FromArgb(12,9,24);
    WebView2 ui;
    Lazy<Task<CoreWebView2Environment>> webEnv;
    Task<CoreWebView2Environment> content {get{return webEnv.Value;}}
    bool ready,escapePanel;
    struct Cutout { public Rectangle box; public int diameter; public bool pagesOnly; }
    readonly List<Cutout> cutouts=new List<Cutout>();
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
        public ulong navigation;
    }
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr wp,IntPtr lp);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value,int size);

    [STAThread] static void Main(string[] args) {
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
#if TEST
        if(args.Length==3&&args[0]=="--verify-update"){VerifyUpdateFixture(args[1],args[2]);return;}
#endif
        bool primary;
#if TEST
        using(var mutex=new System.Threading.Mutex(true,"Local\\Glass.Test."+Guid.NewGuid().ToString("N"),out primary))
#else
        using(var mutex=new System.Threading.Mutex(true,"Local\\Glass.Browser.03."+(Array.IndexOf(args,"--private")>=0?"Private":"Regular"),out primary))
#endif
            {var glass=new Glass(args,primary);Application.Run(glass);if(!glass.LaunchOnlinePending())glass.LaunchPending();}
    }
    Glass(string[] args,bool primary) {
        incognito=Array.IndexOf(args,"--private")>=0;
        if(incognito) Shell+="?private";
        else if(!primary) Shell+="?extra";
        int ticket=Array.IndexOf(args,"--move");
        if(ticket>=0&&args.Length>ticket+1)moveTicket=args[ticket+1];
        if(args.Length==1&&IsWeb(args[0]))initialUrl=args[0];
        if(args.Length==2&&args[0]=="--link"&&IsWeb(args[1]))initialUrl=args[1];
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
        SizeChanged+=delegate{RoundFrame();};RoundFrame();
        Resize += delegate { if(modeHost==null)SyncFrame(); };
        LocationChanged += delegate { if(modeHost==null)SyncFrame(); };
        FormClosing += delegate { ready=false;foreach(var task in translations.Values)task.stop.Cancel();DisposeAlternate();timer.Dispose();localClient.Dispose();online.Dispose();gemKey=""; };
    }
    protected override CreateParams CreateParams {
        get { var p=base.CreateParams; if(TopLevel)p.Style |= 0x20000 | 0x10000 | 0x80000; return p; }
    }
    WebView2 MakeView(bool shell) {
        WebView2 v = new WebView2();
        v.DefaultBackgroundColor = shell ? dark : Color.White;
        v.AllowExternalDrop = false;
        v.Visible = shell;
        v.KeyDown += Shortcut;
        if (shell) v.Dock=DockStyle.Fill;
        surface.Controls.Add(v);
        v.BringToFront();
        return v;
    }
    async void Start(object sender, EventArgs ev) {
        try {
            shownAt=startup.ElapsedMilliseconds;
            int rounded = 2;
            if(modeHost==null)DwmSetWindowAttribute(Handle,33,ref rounded,4);
            var loadRules=SharedRules.Value;
            var data = Data;
#if TEST
            data = Path.Combine(Root,"testing");
#endif
            ui=MakeView(true);
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(data,"Shell"));
            webEnv=new Lazy<Task<CoreWebView2Environment>>(()=>WebEnvironment(data));
            await InitializeView(ui,env);
            var core=ui.CoreWebView2;
            core.SetVirtualHostNameToFolderMapping("glass.invalid", Path.Combine(Root,"ui"), CoreWebView2HostResourceAccessKind.Deny);
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreBrowserAcceleratorKeysEnabled=false;
            core.Settings.IsZoomControlEnabled=false;
            core.Settings.IsPinchZoomEnabled=false;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.IsStatusBarEnabled=false;
            core.NavigationStarting+=(s,e)=>{e.Cancel=e.Uri!=Shell;};
            core.NewWindowRequested+=(s,e)=>{e.Handled=true;};
            core.WebMessageReceived+=MessageFromUI;
            rules=await loadRules;
            if(IsDisposed)return;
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
#if TEST
            File.WriteAllText(Path.Combine(Root,"failure.txt"),ex.ToString()); Close();
#else
            if(!IsDisposed) { MessageBox.Show("Не удалось запустить GLASS. Проверьте установку Microsoft Edge WebView2 Runtime и файлы приложения.\n\n"+ex.Message,"GLASS");Close(); }
#endif
        }
    }
    void Shortcut(object s, KeyEventArgs e) {
        string action = null;
        if(e.Control && !e.Alt) {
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
                case Keys.K: action=e.Shift?"findWords":"menu"; break;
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
        if(ready && !IsDisposed && ui.CoreWebView2!=null && ui.CoreWebView2.Source==Shell)
            ui.CoreWebView2.PostWebMessageAsJson(json.Serialize(new {message,args}));
    }
    static bool IsWeb(string text) {
        Uri u;
        return text!=null && text.Length<=32768 && Uri.TryCreate(text,UriKind.Absolute,out u) &&
            (u.Scheme=="http" || u.Scheme=="https") && !String.IsNullOrEmpty(u.Host) && u.UserInfo.Length==0;
    }
    static string Assistant(int id) {return id==-2?"https://gemini.google.com/app":"https://chatgpt.com/";}
    static int Number(Args a,string k) {return a.ContainsKey(k)?Convert.ToInt32(a[k]):0;}
    void MessageFromUI(object sender,CoreWebView2WebMessageReceivedEventArgs e) {
        if(resetting||!ready || e.Source!=Shell || ui.CoreWebView2.Source!=Shell) return;
        try {
            Args m=json.Deserialize<Args>(e.WebMessageAsJson);
            var args=(Args)m["args"];
            int id=Number(args,"tabId");
            Page p; pages.TryGetValue(id,out p);
            var c=p!=null && p.loaded?p.view.CoreWebView2:null;
            switch(m["message"].ToString()) {
                case "launchAddon":if(!incognito)LaunchAddon(Convert.ToString(args["id"]));break;
                case "account":if(!incognito)AccountRequest(args);break;
                case "sendFeedback":SendFeedback(args);break;
                case "rememberAccount":if(!incognito)SaveAccount(args);break;
                case "fillSavedLogin":if(!incognito&&ModeActive&&id>0&&p!=null&&p.loaded)FillSavedLogin(p,args);break;
                case "10": case "1":
                    if (id==0 || id < -2) break;
                    string uri=id<0?Assistant(id):Convert.ToString(args["uri"]);
                    if(!IsWeb(uri))break;
                    if(p==null) Open(id,uri);
                    else if(c!=null)c.Navigate(uri);
                    else p.pending=uri;
                    break;
                case "3": if(c!=null && c.CanGoForward)c.GoForward();break;
                case "4": if(c!=null && c.CanGoBack)c.GoBack();break;
                case "7": if(c!=null)c.Reload();break;
                case "8": if(c!=null)c.Stop();break;
                case "12": break;
                case "13": ForgetTranslation(id);if(p!=null) {pages.Remove(id);p.view.Dispose();}break;
                case "14": if(ModeActive)Frame.BeginInvoke(new Action(Frame.Close));break;
                case "themeIcon": SetThemeIcon((string)args["name"]);break;
                case "layout":
                    var affected=new HashSet<int>(layout.Keys);
                    layout.Clear();
                    foreground.Clear();
                    if(args.ContainsKey("keep"))foreach(var key in (System.Collections.ArrayList)args["keep"])foreground.Add(Convert.ToInt32(key));
                    escapePanel=args.ContainsKey("escape") && Convert.ToBoolean(args["escape"]);
                    cutouts.Clear();
                    foreach(object entry in (System.Collections.ArrayList)args["rects"]) {
                        var r=(Args)entry;
                        var area=new Rectangle(Number(r,"x"),Number(r,"y"),Number(r,"w"),Number(r,"h"));
                        if(Number(r,"id")==0){
                            int d=Math.Min(Math.Min(area.Width,area.Height),Number(r,"diameter"));
                            cutouts.Add(new Cutout{box=area,diameter=d,pagesOnly=r.ContainsKey("pagesOnly")});
                        }
                        else layout[Number(r,"id")]=area;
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
                case "webHints":Suggest(args);break;
                case "gemKey":BeginInvoke(new Action(KeyPrompt));break;
                case "gemForget":if(gemRequest!=null)gemRequest.Cancel();gemKey="";Send("gemStatus",new{available=false});break;
                case "gemCancel":if(gemRequest!=null)gemRequest.Cancel();break;
                case "gemSend":SendGem(args);break;
                case "retryPage":
                    if(id<=0||!IsWeb(Convert.ToString(args["uri"])))break;
                    if(p!=null){pages.Remove(id);p.view.Dispose();}
                    Open(id,Convert.ToString(args["uri"]));break;
                case "shelfDrop":ui.AllowExternalDrop=(bool)args["on"];break;
                case "focus": if(p!=null && p.view.Visible)p.view.Focus();else ui.Focus();break;
                case "maximize": ToggleMax(); break;
                case "minimize": Frame.WindowState=FormWindowState.Minimized;break;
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
    void Position(Page p) {
        Rectangle r;
        if(!layout.TryGetValue(p.id,out r) || r.Width<=0 || r.Height<=0) {
            if(p.view.Visible){p.hiddenSince=DateTime.UtcNow;p.previewTicket++;}
            p.view.Visible=false;return;
        }
        var wasHidden=!p.view.Visible;
        if(wasHidden)Resume(p);
        var bounds=Rectangle.Intersect(ClientRectangle,r);
        if(p.view.Bounds!=bounds)p.view.Bounds=bounds;
        Region clip=null;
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
        if(wasHidden && p.loaded && !p.loading)ScheduleImage(p);
    }
    void UpdateState(Page p,object message) {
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
    async void Open(int id,string uri) {
        var p=new Page {id=id,view=MakeView(false),pending=uri};
        pages.Add(id,p);
        Position(p);
        try {
            var env=await content;
            if(p.view.IsDisposed)return;
            await InitializeView(p.view,env);
            if(p.view.IsDisposed)return;
            var c=p.view.CoreWebView2;
            c.Settings.AreHostObjectsAllowed=false;
            c.Settings.IsWebMessageEnabled=false;
            c.Settings.IsStatusBarEnabled=true;
            FormOptions(c);
            c.Profile.PreferredColorScheme=CoreWebView2PreferredColorScheme.Dark;
            AttachFeatures(p,c,env);DailyAttach(p,c,env);
            p.view.GotFocus+=delegate{Send("contentFocus",new{tabId=id});};
            c.NavigationStarting+=(s,e)=>{
                if(!IsWeb(e.Uri)){e.Cancel=true;return;}
                FormOptions(c,e.Uri);ForgetTranslation(id);p.checkVideo=false;p.hits=0;p.loading=true; p.status=0;p.navigation=e.NavigationId;
                Send(5,new { tabId=id,uri=e.Uri });
            };
            c.NewWindowRequested+=(s,e)=>{
                e.Handled=true;
                if(e.IsUserInitiated && IsWeb(e.Uri)) Send("popup",new {uri=e.Uri});
            };
            c.WindowCloseRequested+=(s,e)=>Send(13,new {tabId=id});
            c.DocumentTitleChanged+=(s,e)=>UpdateState(p,11);
            c.SourceChanged+=(s,e)=>{UpdateStoreOffer(p);UpdateState(p,2);if(!e.IsNewDocument)Tint(p);};
            c.DOMContentLoaded+=(s,e)=>Tint(p);
            c.HistoryChanged+=(s,e)=>UpdateState(p,2);
            c.NavigationCompleted+=(s,e)=>{
                if(p.navigation!=e.NavigationId)return;
                p.loading=false;p.status=e.HttpStatusCode;
                UpdateState(p,6);
                if(e.IsSuccess){UpdateStoreOffer(p);DetectLanguage(p);if(id>0&&firstPageAt==0)firstPageAt=startup.ElapsedMilliseconds;Tint(p);ScheduleImage(p);ReadTabIcon(p,c,true);}
                else if(e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled){
                    RecordIssue("Ошибка сети");Send("pageError",new{tabId=id,kind="network"});
                }
            };
            c.FaviconChanged+=(s,e)=>ReadTabIcon(p,c,false);
            c.ProcessFailed+=(s,e)=>{
                if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited)
                    {RecordIssue("Остановка страницы");Send("pageError",new {tabId=id,kind="renderer"});}
            };
            p.loaded=true;
            c.Navigate(p.pending);
        } catch(Exception) {
            if(!p.view.IsDisposed){pages.Remove(id);p.view.Dispose();RecordIssue("Сбой открытия вкладки");Send("pageError",new {tabId=id,kind="create"});}
        }
    }
}
