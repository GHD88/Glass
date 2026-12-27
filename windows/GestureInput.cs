using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    // Use real Windows button state only; no page script, host object, global hook
    // or WebMessage channel is ever exposed to web content to trigger gestures.
    [DllImport("user32.dll",EntryPoint="GetAsyncKeyState")] static extern short GestureKey(int key);
    [DllImport("user32.dll",EntryPoint="WindowFromPoint")] static extern IntPtr GestureWindowAt(Point point);
    [DllImport("user32.dll",EntryPoint="IsChild")] static extern bool GestureIsChild(IntPtr parent,IntPtr window);
    static bool GestureKeyDown(int key){return (GestureKey(key)&0x8000)!=0;}
    static bool GestureModifier(){return GestureKeyDown(0x12)&&!GestureKeyDown(0x11)&&!GestureKeyDown(0x10)&&!GestureKeyDown(0x5B)&&!GestureKeyDown(0x5C);}
    readonly Timer gestureTimer=new Timer{Interval=22};
    Timer chatMonitor;
    ContextMouseProc chatOutsideProc;
    IntPtr chatOutsideHook;
    bool chatWatched,chatWatchInitialized,chatPressOnPage;
    int chatWatchGeneration;
    long chatDownButton;
    bool ChatPageAt(Point point){
        if(!ready||!ModeActive||FrameIconic()||Frame.profileBlocked)return false;
        var hit=GestureWindowAt(point);
        if(hit==IntPtr.Zero)return false;
        foreach(var page in pages.Values){
            var v=page.view;
            if(page.id>0&&v!=null&&!v.IsDisposed&&v.Visible&&v.IsHandleCreated&&
                v.RectangleToScreen(v.ClientRectangle).Contains(point)&&(hit==v.Handle||GestureIsChild(v.Handle,hit)))return true;
        }
        return false;
    }
    void ChatPointerReleased(){
        if(!chatPressOnPage)return;
        chatPressOnPage=false;
        int generation=chatWatchGeneration;
        try{BeginInvoke(new Action(()=>{if(chatWatched&&generation==chatWatchGeneration)Send("dismissPageChat",new{});}));}catch{}
    }
    void StopChatWatch(){
        chatWatched=false;chatPressOnPage=false;chatDownButton=0;chatWatchGeneration++;
        if(chatMonitor!=null){chatMonitor.Stop();chatMonitor.Dispose();chatMonitor=null;}
        if(chatOutsideHook!=IntPtr.Zero){ContextUninstallMouse(chatOutsideHook);chatOutsideHook=IntPtr.Zero;}
    }
    void WatchChatDismissal(bool visible){
        if(!visible){if(chatWatched)StopChatWatch();return;}
        if(chatWatched)return;
        chatWatched=true;chatWatchGeneration++;
        if(!chatWatchInitialized){chatWatchInitialized=true;FormClosing+=delegate{StopChatWatch();};Disposed+=delegate{StopChatWatch();};}
        // Watch only while the ordinary chat is visible. The WebView child
        // receives actual mouse clicks; do not capture or consume them.
        chatOutsideProc=(code,message,data)=>{
            try{
                long msg=message.ToInt64();
                if(code>=0&&chatWatched){
                    if(msg==0x0201||msg==0x0204||msg==0x0207){
                        chatDownButton=msg;
                        chatPressOnPage=ChatPageAt(new Point(System.Runtime.InteropServices.Marshal.ReadInt32(data,0),System.Runtime.InteropServices.Marshal.ReadInt32(data,4)));
                    }else if(chatDownButton!=0&&msg==chatDownButton+1){chatDownButton=0;ChatPointerReleased();}
                }
            }catch{}
            return ContextNextMouse(IntPtr.Zero,code,message,data);
        };
        try{chatOutsideHook=ContextInstallMouse(14,chatOutsideProc,ContextModule(null),0);}catch{}
        if(chatOutsideHook!=IntPtr.Zero)return;
        // The older polling path remains a fallback if Windows blocks the hook.
        chatMonitor=new Timer{Interval=16};
        bool held=GestureKeyDown(1)||GestureKeyDown(2)||GestureKeyDown(4);
        chatMonitor.Tick+=delegate{
            bool down=GestureKeyDown(1)||GestureKeyDown(2)||GestureKeyDown(4);
            if(down==held)return;
            held=down;
            if(down)chatPressOnPage=ChatPageAt(Cursor.Position);
            else ChatPointerReleased();
        };
        chatMonitor.Start();
    }
    readonly Dictionary<string,string> gestureActions=new Dictionary<string,string>();
    static readonly HashSet<string> gestureAllowed=new HashSet<string>(new[]{"none","back","forward","new","reload","next","previous","close","restore","home"},StringComparer.Ordinal);
    bool gestureEnabled,gestureInitialized,gestureWasDown;
    Page gesturePage,gestureMenuPage;
    Point gestureStart,gestureEnd;
    string gestureUri,gestureMenuUri;
    ulong gestureNavigation,gestureMenuNavigation;
    DateTime gestureStarted,gestureMenuUntil;
    bool gestureMenuConsumed;
    static string GestureDirection(int dx,int dy,int threshold){
        long x=Math.Abs((long)dx),y=Math.Abs((long)dy);
        if(Math.Max(x,y)<threshold)return "";
        if(x*10>=y*16)return dx<0?"left":"right";
        if(y*10>=x*16)return dy<0?"up":"down";
        return "";
    }
    void ConfigureGestures(Args a){
        gestureEnabled=a.ContainsKey("enabled")&&a["enabled"] is bool&&(bool)a["enabled"];
        gestureActions.Clear();
        foreach(var key in new[]{"left","right","up","down"}){
            string action=a.ContainsKey(key)?a[key] as string:null;
            if(action!=null&&gestureAllowed.Contains(action))gestureActions[key]=action;
        }
        if(!gestureInitialized){
            gestureInitialized=true;
            gestureTimer.Tick+=delegate{try{PollGesture();}catch(Exception){CancelGesture();}};
            FormClosing+=delegate{gestureEnabled=false;gestureTimer.Stop();CancelGesture();};
            Disposed+=delegate{gestureTimer.Dispose();};
        }
        CancelGesture();gestureMenuPage=null;
        gestureWasDown=GestureKeyDown(0x02);
        if(gestureEnabled&&gestureActions.Count>0)gestureTimer.Start();else gestureTimer.Stop();
    }
    void CancelGesture(){gesturePage=null;gestureUri=null;gestureMenuConsumed=false;}
    bool GestureWindowActive(){
        return gestureEnabled&&ready&&shellPresented&&!shellFailed&&!resetting&&ModeActive&&!FrameIconic()&&
            !IsDisposed&&!Disposing&&surface.Visible&&DockForegroundWindow()==Frame.Handle;
    }
    bool GesturePageReady(Page p){
        return p!=null&&p.id>0&&p.loaded&&!p.loading&&!p.parkedPopup&&!p.suspending&&p.view!=null&&
            !p.view.IsDisposed&&p.view.Visible&&p.view.CoreWebView2!=null&&!p.view.CoreWebView2.IsSuspended&&
            IsWeb(p.view.CoreWebView2.Source)&&layout.ContainsKey(p.id);
    }
    bool GestureOverPage(Page p,Point point){
        if(!GesturePageReady(p)||!p.view.RectangleToScreen(p.view.ClientRectangle).Contains(point)||!p.view.IsHandleCreated)return false;
        IntPtr at=GestureWindowAt(point),view=p.view.Handle;
        return at!=IntPtr.Zero&&(at==view||GestureIsChild(view,at));
    }
    bool GestureStillValid(Page p,Point point){
        return GestureWindowActive()&&GestureOverPage(p,point)&&p.navigation==gestureNavigation&&
            p.view.CoreWebView2.Source==gestureUri&&DateTime.UtcNow-gestureStarted<TimeSpan.FromSeconds(4);
    }
    string GestureChoice(Page page,Point end,out string direction){
        direction=GestureDirection(end.X-gestureStart.X,end.Y-gestureStart.Y,Math.Max(36,Frame.DeviceDpi*56/96));
        string selected;
        return gestureActions.TryGetValue(direction,out selected)&&selected!="none"?selected:null;
    }
    void PollGesture(){
        bool down=GestureKeyDown(0x02),began=down&&!gestureWasDown;
        gestureWasDown=down;
        if(!GestureWindowActive()){CancelGesture();gestureMenuPage=null;gestureTimer.Interval=100;return;}
        gestureTimer.Interval=22;
        Point point=Cursor.Position;
        if(began){
            gestureMenuPage=null;CancelGesture();
            if(!GestureModifier()||GestureKeyDown(0x1B))return;
            foreach(var p in pages.Values){
                if(!GestureOverPage(p,point))continue;
                gesturePage=p;gestureStart=point;gestureUri=p.view.CoreWebView2.Source;
                gestureNavigation=p.navigation;gestureStarted=DateTime.UtcNow;break;
            }
        }
        var page=gesturePage;
        if(page==null)return;
        if(!GestureModifier()||GestureKeyDown(0x1B)||!GestureStillValid(page,point)){CancelGesture();return;}
        if(down)return;
        string direction,action=GestureChoice(page,point,out direction);
        string uri=gestureUri;ulong nav=gestureNavigation;bool consumed=gestureMenuConsumed;
        CancelGesture();
        if(action==null)return;
        if(!consumed){
            gestureMenuPage=page;gestureMenuUri=uri;gestureMenuNavigation=nav;gestureEnd=point;
            gestureMenuUntil=DateTime.UtcNow.AddMilliseconds(180);
        }
        Send("glassGesture",new{tabId=page.id,uri,direction,action});
    }
    void AttachGestures(Page p,CoreWebView2 core){
        if(p.id<=0)return;
        core.ContextMenuRequested+=(s,e)=>{
            if(!GestureWindowActive())return;
            Point point=Cursor.Position;
            if(gesturePage==p&&GestureModifier()&&GestureStillValid(p,point)){
                string direction;
                if(GestureChoice(p,point,out direction)!=null){e.Handled=true;gestureMenuConsumed=true;return;}
                // Short clicks, unmapped movements and ambiguous diagonals still
                // get the site's regular menu; no delayed gesture is possible.
                CancelGesture();
            }
            if(gestureMenuPage==p&&gestureMenuUri==core.Source&&gestureMenuNavigation==p.navigation&&
                DateTime.UtcNow<=gestureMenuUntil&&GestureModifier()&&!GestureKeyDown(0x02)&&
                Math.Abs(point.X-gestureEnd.X)<10&&Math.Abs(point.Y-gestureEnd.Y)<10){
                e.Handled=true;gestureMenuPage=null;
            }
        };
    }
}
