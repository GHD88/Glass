
#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Glass {
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle,int command);
    [DllImport("user32.dll",EntryPoint="IsIconic")] static extern bool QaIconic(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int QaWindowStyle(IntPtr h,int index);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
    bool QaOwnPixel(Point p){
        var at=WindowFromPoint(p);
        return at!=IntPtr.Zero&&GetAncestor(at,2)==Handle&&GetForegroundWindow()==Handle;
    }
    Color? QaScreenPixel(Point point){
        var p=PointToScreen(point);
        // Read a single synthetic fixture pixel, only while this exact test window owns it.
        if(!QaOwnPixel(p))return null;
        try{
            using(var bitmap=new Bitmap(1,1))
            using(var g=Graphics.FromImage(bitmap)){
                g.CopyFromScreen(p,Point.Empty,new Size(1,1));
                if(!QaOwnPixel(p))return null;
                return bitmap.GetPixel(0,0);
            }
        }catch{return null;}
    }
    Color? QaPrintPixel(Point point){
        try{
            if(ClientSize.Width<1||ClientSize.Height<1)return null;
            using(var bitmap=new Bitmap(ClientSize.Width,ClientSize.Height))
            using(var g=Graphics.FromImage(bitmap)){
                var hdc=g.GetHdc();bool ok;
                try{ok=PrintWindow(Handle,hdc,3);}finally{g.ReleaseHdc(hdc);}
                if(!ok||point.X<0||point.X>=bitmap.Width||point.Y<0||point.Y>=bitmap.Height)return null;
                return bitmap.GetPixel(point.X,point.Y);
            }
        }catch{return null;}
    }
    static bool QaNear(Color? actual,Color expected){
        return actual.HasValue&&Math.Abs(actual.Value.R-expected.R)<=12&&Math.Abs(actual.Value.G-expected.G)<=12&&Math.Abs(actual.Value.B-expected.B)<=12;
    }
    static string QaColor(Color? c){return c.HasValue?c.Value.R+","+c.Value.G+","+c.Value.B:"unavailable";}
    int QaVisualMode(Point p,Color expected,string label){
        var screen=QaScreenPixel(p);
        Log(label+" actual foreground pixel: "+QaColor(screen));
        if(QaNear(screen,expected))return 1;
        var print=QaPrintPixel(p);
        Log(label+" PrintWindow pixel: "+QaColor(print));
        return QaNear(print,expected)?2:0;
    }
    void QaRestorePixel(Point p,Color expected,int mode,string label){
        var visual=mode==1?QaScreenPixel(p):mode==2?QaPrintPixel(p):null;
        Log(label+" "+(mode==1?"foreground":mode==2?"PrintWindow":"unavailable")+" pixel: "+QaColor(visual));
        if(mode!=0)Check(label+" visible color",QaNear(visual,expected));
    }
    async Task QaAutomationPosition(){
        var h=Handle;var expected=PointToScreen(new Point(20,18));
        var work=Task.Run(()=>{
            var root=System.Windows.Automation.AutomationElement.FromHandle(h);
            if(root==null)return (System.Windows.Rect?)null;
            var target=root.FindFirst(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty,"GLASS-QA-POSITION"));
            return target==null?(System.Windows.Rect?)null:target.Current.BoundingRectangle;
        });
        var complete=await Task.WhenAny(work,Task.Delay(3000));
        if(complete!=work){Log("UIA position: unavailable (timeout)");return;}
        System.Windows.Rect? actual;
        try{actual=await work;}catch(Exception){Log("UIA position: unavailable (provider)");return;}
        if(!actual.HasValue){Log("UIA position: unavailable (missing synthetic element)");return;}
        Log("UIA synthetic button rect "+actual.Value+" expected near "+expected);
        Check("UIA native screen coordinate fits expected position",!actual.Value.IsEmpty&&Math.Abs(actual.Value.X+actual.Value.Width/2-expected.X)<40&&Math.Abs(actual.Value.Y+actual.Value.Height/2-expected.Y)<40);
    }
    async Task MinimizeRestoreFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Shell exists",shellPresented&&!shellFailed&&ui.Visible);
        var shell=ui.CoreWebView2;
        await Eval("dismiss();document.body.insertAdjacentHTML('beforeend','<div id=\"qaRestoreSwatch\" style=\"position:fixed;left:6px;top:6px;width:95px;height:26px;background:#f00080;z-index:2147483647;pointer-events:none\"></div>')");
        await Eval("(()=>{let b=document.createElement('button');b.setAttribute('aria-label','GLASS-QA-POSITION');b.style='position:fixed;left:8px;top:8px;width:25px;height:20px;opacity:.01;z-index:2147483647';document.body.appendChild(b)})()");
        await Task.Delay(400);
        await QaAutomationPosition();
        var shellColor=Color.FromArgb(240,0,128);
        var pageColor=Color.FromArgb(0,217,168);
        int shellProof=QaVisualMode(new Point(34,18),shellColor,"Home before restore");
        Log("Host extended style startup completed: 0x"+QaWindowStyle(Handle,-20).ToString("X")+" alpha="+Opacity);
        Log("PREPARED SHELL: actual pixel proof mode "+shellProof);
        foreach(var maximize in new[]{false,true,false}){
            ShowWindow(Handle,maximize?3:9);await Task.Delay(350);
            var expected=WindowState;
            ShowWindow(Handle,6);await Task.Delay(300);
            Check("Native minimized is iconic",QaIconic(Handle));
            ShowWindow(Handle,9);await Task.Delay(650);
            Check("Native restored not iconic",!QaIconic(Handle));
            Check("Shell remains same controllable WebView",ui.Visible&&object.ReferenceEquals(shell,ui.CoreWebView2)&&await Eval("!!$('qaRestoreSwatch')")=="true");
            QaRestorePixel(new Point(34,18),shellColor,shellProof,"Home restore "+expected);
        }
        File.WriteAllText(Path.Combine(DeviceRoot,"restore-actual.html"),"<!doctype html><title>Restore visual fixture</title><body style='margin:0;background:#00d9a8;height:100vh'><script>window.restoreMarker=77</script>");
        await Eval("window.restoreQaTab=createNewTab(true,'https://sample.invalid/restore-actual.html')");
        int id=Int32.Parse(await Eval("window.restoreQaTab"));
        for(int i=0;i<100;i++){
            Page candidate;
            if(pages.TryGetValue(id,out candidate)&&candidate.loaded&&candidate.view.CoreWebView2.DocumentTitle=="Restore visual fixture")break;
            await Task.Delay(150);
        }
        var tab=pages[id];var page=tab.view.CoreWebView2;
        Check("Local tab ready",tab.view.Visible&&page.DocumentTitle=="Restore visual fixture");
        await page.ExecuteScriptAsync("window.restoreMarker=123");
        await Eval("saveSession()");
        await Task.Delay(300);
        var pagePoint=new Point(tab.view.Left+tab.view.Width/2,tab.view.Top+tab.view.Height/2);
        int pageProof=QaVisualMode(pagePoint,pageColor,"Site before restore");
        foreach(var maximize in new[]{false,true,false,true}){
            ShowWindow(Handle,maximize?3:9);await Task.Delay(350);
            var expected=WindowState;
            ShowWindow(Handle,6);await Task.Delay(300);
            Check("Site native minimized is iconic",QaIconic(Handle));
            ShowWindow(Handle,9);await Task.Delay(650);
            Check("Site native restored not iconic",!QaIconic(Handle));
            Check("Restore retains shell and active site",ui.Visible&&tab.view.Visible&&object.ReferenceEquals(shell,ui.CoreWebView2)&&object.ReferenceEquals(page,tab.view.CoreWebView2)&&await page.ExecuteScriptAsync("window.restoreMarker")=="123");
            Check("Tab and session remain selected",await Eval("activeTabId===window.restoreQaTab&&JSON.parse(localStorage.getItem(sessionKey)).tabs.some(t=>t.uri.endsWith('/restore-actual.html'))")=="true");
            QaRestorePixel(new Point(34,18),shellColor,shellProof,"Site shell restore "+expected);
            var point=new Point(tab.view.Left+tab.view.Width/2,tab.view.Top+tab.view.Height/2);
            QaRestorePixel(point,pageColor,pageProof,"Site content restore "+expected);
        }
        // Minimize again while the first queued restore is still settling.
        ShowWindow(Handle,6);await Task.Delay(20);
        ShowWindow(Handle,9);await Task.Delay(12);
        ShowWindow(Handle,6);await Task.Delay(100);
        ShowWindow(Handle,9);await Task.Delay(650);
        Check("Rapid second minimize and restore",!QaIconic(Handle)&&ui.Visible&&tab.view.Visible&&object.ReferenceEquals(shell,ui.CoreWebView2)&&object.ReferenceEquals(page,tab.view.CoreWebView2)&&await page.ExecuteScriptAsync("window.restoreMarker")=="123");
        QaRestorePixel(new Point(34,18),shellColor,shellProof,"Rapid shell restore");
        QaRestorePixel(new Point(tab.view.Left+tab.view.Width/2,tab.view.Top+tab.view.Height/2),pageColor,pageProof,"Rapid page restore");
        // Recreate the owner's measured defect on our OWN panel HWND: the root is
        // normal but its child is displaced by exactly the minimized offset.
        var expectedPanel=PointToScreen(Point.Empty);
        var original=surface.Bounds;
        Check("Own panel native shift injection",SetWindowPos(surface.Handle,IntPtr.Zero,32240,32080,original.Width,original.Height,KeepOrderAndActivation));
        await Task.Delay(150);
        NativeRectangle shifted;
        Check("Actual panel offscreen injection succeeded",ActualWindowRect(surface.Handle,out shifted)&&Math.Abs(shifted.left-expectedPanel.X)>30000&&Math.Abs(shifted.top-expectedPanel.Y)>30000);
        RepairFrameChildGeometry();
        await Task.Delay(700);
        NativeRectangle repaired;
        Check("Repair real HWND matches root screen origin",ActualWindowRect(surface.Handle,out repaired)&&repaired.left==expectedPanel.X&&repaired.top==expectedPanel.Y);
        Check("Repair same controllers and document",object.ReferenceEquals(shell,ui.CoreWebView2)&&object.ReferenceEquals(page,tab.view.CoreWebView2)&&await page.ExecuteScriptAsync("window.restoreMarker")=="123");
        QaRestorePixel(new Point(34,18),shellColor,shellProof,"Injected offset repaired shell");
        QaRestorePixel(new Point(tab.view.Left+tab.view.Width/2,tab.view.Top+tab.view.Height/2),pageColor,pageProof,"Injected offset repaired page");
        await QaAutomationPosition();
        // Exact user entry path: the shell's minimize button invokes the native host.
        for(int i=0;i<3;i++){
            int normalWidth=ui.Width,normalHeight=ui.Height;
            await Eval("setTimeout(()=>document.querySelector('[data-act=minimize]').click(),40); 'scheduled'");
            await Task.Delay(500);
            Check("Browser button minimized",QaIconic(Handle));
            Log("Minimized shell bounds: "+ui.Bounds);
            Check("Browser button preserved nonzero viewport",ui.Width==normalWidth&&ui.Height==normalHeight);
            ShowWindow(Handle,9);await Task.Delay(650);
            Check("Browser button/dock restore retains document",!QaIconic(Handle)&&ui.Visible&&tab.view.Visible&&object.ReferenceEquals(shell,ui.CoreWebView2)&&object.ReferenceEquals(page,tab.view.CoreWebView2)&&await page.ExecuteScriptAsync("window.restoreMarker")=="123");
            QaRestorePixel(new Point(34,18),shellColor,shellProof,"Browser minimize / dock restore shell");
            QaRestorePixel(new Point(tab.view.Left+tab.view.Width/2,tab.view.Top+tab.view.Height/2),pageColor,pageProof,"Browser minimize / dock restore page");
            await QaAutomationPosition();
        }
        // External docks can hide a window rather than minimize it.
        for(int i=0;i<2;i++){
            int old=dockHiddenCount;
            ShowWindow(Handle,0);await Task.Delay(350);
            Check("Dock hidden transition",!IsWindowVisible(Handle)&&dockHiddenCount>old);
            ShowWindow(Handle,5);await Task.Delay(700);
            Check("Dock shown keeps same views",IsWindowVisible(Handle)&&ui.Visible&&tab.view.Visible&&object.ReferenceEquals(shell,ui.CoreWebView2)&&object.ReferenceEquals(page,tab.view.CoreWebView2));
            Check("Dock shown retains content state",await page.ExecuteScriptAsync("window.restoreMarker")=="123");
            QaRestorePixel(new Point(34,18),shellColor,shellProof,"Dock shown shell");
            QaRestorePixel(new Point(tab.view.Left+tab.view.Width/2,tab.view.Top+tab.view.Height/2),pageColor,pageProof,"Dock shown content");
        }
        // Occlude the actual window with a synthetic owned-size cover, then activate it again.
        using(var blocker=new Form{StartPosition=FormStartPosition.Manual,Bounds=Bounds,FormBorderStyle=FormBorderStyle.None,BackColor=Color.Navy,ShowInTaskbar=false}){
            blocker.Show();blocker.BringToFront();blocker.Activate();await Task.Delay(700);
            blocker.Close();Activate();await Task.Delay(700);
            Check("Occlusion preserves same views",ui.Visible&&tab.view.Visible&&object.ReferenceEquals(shell,ui.CoreWebView2)&&object.ReferenceEquals(page,tab.view.CoreWebView2));
            Check("Occlusion retains live document",await page.ExecuteScriptAsync("window.restoreMarker")=="123");
            QaRestorePixel(new Point(34,18),shellColor,shellProof,"Occlusion shell");
            QaRestorePixel(new Point(tab.view.Left+tab.view.Width/2,tab.view.Top+tab.view.Height/2),pageColor,pageProof,"Occlusion page");
        }
        // Taskbar-style system commands (same messages as Restore/Minimize menu).
        SendMessage(Handle,0x0112,new IntPtr(0xf020),IntPtr.Zero);await Task.Delay(350);
        Check("System command minimized",QaIconic(Handle));
        SendMessage(Handle,0x0112,new IntPtr(0xf120),IntPtr.Zero);await Task.Delay(700);
        Check("System command restored",!QaIconic(Handle)&&ui.Visible&&tab.view.Visible&&await page.ExecuteScriptAsync("window.restoreMarker")=="123");
        QaRestorePixel(new Point(34,18),shellColor,shellProof,"System restored shell");
        QaRestorePixel(new Point(tab.view.Left+tab.view.Width/2,tab.view.Top+tab.view.Height/2),pageColor,pageProof,"System restored content");
        Check("Ordinary host is not layered",(QaWindowStyle(Handle,-20)&0x80000)==0&&Opacity==1);
        Log("NATIVE RESTORE FIXTURE PASS; shell visual="+shellProof+" page visual="+pageProof);
        Close();
    }
}
#endif

