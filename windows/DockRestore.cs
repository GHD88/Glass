using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Glass {
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int DockWindowStyle(IntPtr hwnd,int index);
    [DllImport("user32.dll",EntryPoint="GetForegroundWindow")] static extern IntPtr DockForegroundWindow();
    [DllImport("user32.dll",EntryPoint="GetAncestor")] static extern IntPtr DockAncestor(IntPtr h,uint flags);
    Timer dockWatch;
    bool dockHidden,dockObserved;
    int dockHiddenCount;
#if TEST
    string dockLastState="";
#endif

    bool FrameUnavailable(){
        var frame=Frame;
        if(!frame.IsHandleCreated)return frame.WindowState==FormWindowState.Minimized||!frame.Visible;
        if(IsIconic(frame.Handle)||!IsWindowVisible(frame.Handle))return true;
        int cloak;
        try {return DwmGetWindowAttribute(frame.Handle,14,out cloak,4)==0&&cloak!=0;}
        catch(DllNotFoundException){return false;}
        catch(EntryPointNotFoundException){return false;}
    }
    void DockStateChanged(string reason){
        if(modeHost!=null||IsDisposed||Disposing||!IsHandleCreated)return;
        RecordDockState(reason);
        bool hidden=FrameUnavailable();
        if(hidden){
            if(!dockObserved||!dockHidden){
                dockHidden=true;dockObserved=true;dockHiddenCount++;
                MarkViewsMinimized();
            }
        }else{
            bool recover=dockObserved&&dockHidden;
            dockHidden=false;dockObserved=true;
            if(recover){visibilityRestorePending=true;QueueViewRestore();}
        }
    }
    void BeginDockWatch(){
        if(modeHost!=null||dockWatch!=null)return;
        dockWatch=new Timer{Interval=300};
        dockWatch.Tick+=delegate{DockStateChanged("watch");};
        dockWatch.Start();
    }
    void StopDockWatch(){
        if(dockWatch!=null){dockWatch.Stop();dockWatch.Dispose();dockWatch=null;}
    }
    void RecordDockState(string reason){
#if TEST
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--dock-diagnostics")<0&&Array.IndexOf(Environment.GetCommandLineArgs(),"--dock-fixture")<0)return;
        if(modeHost!=null||!IsHandleCreated||IsDisposed||Disposing)return;
        int cloak=-1;
        try{int v;if(DwmGetWindowAttribute(Handle,14,out v,4)==0)cloak=v;}catch{}
        var active=alternateOn?alternate:this;
        string state="pid="+System.Diagnostics.Process.GetCurrentProcess().Id+
            " hwnd="+Handle.ToString("X")+" visible="+IsWindowVisible(Handle)+
            " iconic="+FrameIconic()+" cloak="+cloak+" managed="+Visible+
            " state="+WindowState+" bounds="+Bounds+" alpha="+Opacity+
            " ex=0x"+DockWindowStyle(Handle,-20).ToString("X")+
            " foreground="+(DockAncestor(DockForegroundWindow(),2)==Handle)+
            " ready="+ready+" shellPresented="+shellPresented+" failed="+shellFailed+
            " minimized="+viewsMinimized+" pending="+visibilityRestorePending+" queued="+restoreQueued+
            " surface="+(active!=null&&active.surface.Visible)+
            " ui="+(active!=null&&active.ui!=null&&!active.ui.IsDisposed&&active.ui.Visible)+
            " uiBounds="+(active!=null&&active.ui!=null&&!active.ui.IsDisposed?active.ui.Bounds.ToString():"none");
        if(state==dockLastState&&reason=="watch")return;
        if(state==dockLastState&&reason=="WM_WINDOWPOSCHANGED")return;
        dockLastState=state;
        if(reason=="parent position notification"||reason=="WM_SIZE 1"||reason=="WM_SIZE 0"||reason=="restore complete"||reason.StartsWith("owned HWND geometry"))RecordChildGeometry(reason);
        try{
            var path=Path.Combine(Root,"dock-state.log");
            if(File.Exists(path)&&new FileInfo(path).Length>256*1024)return;
            File.AppendAllText(path,DateTime.UtcNow.ToString("O")+" "+reason+" "+state+Environment.NewLine);
        }catch(IOException){}catch(UnauthorizedAccessException){}
#endif
    }
}
