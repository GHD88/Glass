using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Glass {
    // The local shell must both load and acknowledge initialization. Navigation
    // success alone is not proof that its JavaScript finished starting.
    bool shellDocumentReady,shellHandshakeReady,shellFailed,shellPresented,viewsMinimized,visibilityRestorePending,shellProbePending,restoreQueued;
    int restoreGeneration;
    Stopwatch shellBoot;
    Timer shellWatch;
    Panel shellStatusPanel;
    Label shellStatusTitle,shellStatusDetail;
    Button shellStatusClose;
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr window,IntPtr rect,IntPtr region,uint flags);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    bool FrameIconic(){var frame=Frame;return frame.IsHandleCreated?IsIconic(frame.Handle):frame.WindowState==FormWindowState.Minimized;}

    void BeginShellReadiness(){
        shellBoot=Stopwatch.StartNew();
        shellWatch=new Timer{Interval=250};
        shellWatch.Tick+=delegate{
            if(IsDisposed||Disposing||shellPresented||shellFailed){StopShellReadiness();return;}
            var elapsed=shellBoot.ElapsedMilliseconds;
            if(elapsed>=20000){FailShell("Интерфейс не ответил за 20 секунд.");return;}
            // A normal startup already has a branded native cover. Never
            // replace it just because initialization takes more than 2 seconds.
            // The status panel is an accessible fallback only for modes which
            // do not show that cover, or a genuine startup/renderer failure.
            if(elapsed>=2000&&startupCover==null&&shellStatusPanel==null)
                ShowShellStatus(false,"Glass загружается…","Готовим интерфейс. Это может занять несколько секунд.");
        };
        shellWatch.Start();
    }
    void StopShellReadiness(){
        if(shellWatch!=null){shellWatch.Stop();shellWatch.Dispose();shellWatch=null;}
    }
    void ShellUiHandshake(){shellHandshakeReady=true;PresentReadyShell();}
    void PresentReadyShell(){
        if(IsDisposed||Disposing||shellFailed||shellPresented||!shellDocumentReady||!shellHandshakeReady)return;
        shellPresented=true;
        StopShellReadiness();
        ClearShellStatus();
        RevealStartupShell();
        welcomeShellPresented=true;
        TrySendStartupWelcome();
        BeginFirstPageStandby();
    }
    void ClearShellStatus(){
        var status=shellStatusPanel;
        shellStatusPanel=null;shellStatusTitle=null;shellStatusDetail=null;shellStatusClose=null;
        if(status!=null){surface.Controls.Remove(status);status.Dispose();}
    }
    void ShowShellStatus(bool failed,string title,string detail){
        if(IsDisposed||Disposing)return;
        if(shellStatusPanel==null){
            shellStatusPanel=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(24,16,42),AccessibleName="Статус запуска Glass"};
            var stack=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(20),BackColor=shellStatusPanel.BackColor};
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            stack.RowStyles.Add(new RowStyle(SizeType.Percent,50));
            for(int i=0;i<4;i++)stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.Percent,50));
            var brand=new Label{Text="GLASS",ForeColor=Color.FromArgb(190,153,245),Font=new Font("Segoe UI Light",34),AutoSize=true,Anchor=AnchorStyles.None,Margin=new Padding(8,8,8,22)};
            shellStatusTitle=new Label{ForeColor=Color.White,Font=new Font("Segoe UI",15,FontStyle.Bold),AutoSize=true,MaximumSize=new Size(420,0),TextAlign=ContentAlignment.MiddleCenter,Anchor=AnchorStyles.None};
            shellStatusDetail=new Label{ForeColor=Color.FromArgb(211,199,230),Font=new Font("Segoe UI",10),AutoSize=true,MaximumSize=new Size(420,0),TextAlign=ContentAlignment.MiddleCenter,Anchor=AnchorStyles.None,Margin=new Padding(6,14,6,16)};
            shellStatusClose=new Button{Text="Закрыть окно",AutoSize=true,MinimumSize=new Size(160,42),Anchor=AnchorStyles.None,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(74,41,116),ForeColor=Color.White,Margin=new Padding(8),Visible=failed};
            shellStatusClose.FlatAppearance.BorderColor=Color.FromArgb(160,112,249);
            shellStatusClose.Click+=delegate{Close();};
            stack.Controls.Add(brand,0,1);stack.Controls.Add(shellStatusTitle,0,2);stack.Controls.Add(shellStatusDetail,0,3);stack.Controls.Add(shellStatusClose,0,4);
            shellStatusPanel.Controls.Add(stack);
            surface.Controls.Add(shellStatusPanel);
        }
        shellStatusClose.Visible=failed;
        shellStatusTitle.Text=title;
        shellStatusDetail.Text=detail+(failed?(incognito||Shell.Contains("?")?"\nЗакройте это окно и откройте Glass снова.":"\nЗакройте окно и запустите Glass снова. Доступные сохранённые вкладки можно восстановить."):"");
        shellStatusPanel.BringToFront();
        // A genuine failure must remain readable and actionable even if the
        // Chromium renderer is dead. During an ordinary load there is no second
        // close/cancel page over the brand cover.
        if(failed)HideStartupCover();
    }
    void FailShell(string reason){
        if(shellFailed||IsDisposed||Disposing)return;
        shellFailed=true;ready=false;
        StopExternalLinkListener();StopShellReadiness();
        timer.Stop();powerCheck.Stop();watchCtrl.Stop();
        CancelGoogleIdentity();CancelPasskey();CancelSyncWatch();
        if(ui!=null&&!ui.IsDisposed)ui.Visible=false;
        foreach(var p in pages.Values)if(!p.view.IsDisposed)p.view.Visible=false;
        ShowShellStatus(true,"Интерфейс Glass остановился",reason);
    }
    void ShellProcessFailed(CoreWebView2ProcessFailedKind kind){
        if(IsDisposed||Disposing||shellFailed)return;
        if(kind==CoreWebView2ProcessFailedKind.RenderProcessUnresponsive){
            // A temporary stall is not a crashed renderer. Verify responsiveness before blocking the UI.
            try{BeginInvoke(new Action(ProbeShellResponsiveness));}
            catch(InvalidOperationException){}
            return;
        }
        if(kind==CoreWebView2ProcessFailedKind.BrowserProcessExited||
           kind==CoreWebView2ProcessFailedKind.RenderProcessExited){
            // Do not reload or dispose a WebView while its callback is on the stack.
            try{BeginInvoke(new Action(()=>FailShell("Компонент WebView2 перестал отвечать.")));}
            catch(InvalidOperationException){}
        }
    }

    bool CanProbeShell(){return !IsDisposed&&!Disposing&&!shellFailed&&ModeActive&&!FrameIconic()&&ui!=null&&!ui.IsDisposed&&ui.Visible;}
    async void ProbeShellResponsiveness(){
        if(shellProbePending||!CanProbeShell())return;
        shellProbePending=true;
        try{
            var core=ui.CoreWebView2;
            if(core==null)return;
            var ping=core.ExecuteScriptAsync("document.readyState");
            var ended=await Task.WhenAny(ping,Task.Delay(8000));
            if(ended!=ping)ObserveLateFault(ping);
            if(!CanProbeShell()||ui.CoreWebView2!=core)return;
            if(ended!=ping){FailShell("Интерфейс WebView2 продолжает не отвечать.");return;}
            await ping;
            RepaintViewHosts();
        }catch(Exception){if(CanProbeShell())FailShell("Не удалось восстановить отклик WebView2.");}
        finally{shellProbePending=false;}
    }

    // WinForms Resize/Activated are not a complete taskbar restore signal. WM_SIZE
    // and IsIconic are authoritative, including a restore to the same bounds.
    protected override void WndProc(ref Message m){
        bool frameSize=modeHost==null&&m.Msg==0x0005; // WM_SIZE
        int kind=frameSize?m.WParam.ToInt32():-1;
        base.WndProc(ref m);
        if(modeHost==null&&!IsDisposed&&!Disposing){
            if(m.Msg==0x0018||m.Msg==0x0047||m.Msg==0x0006||m.Msg==0x0112){
                string reason=m.Msg==0x0018?"WM_SHOWWINDOW":m.Msg==0x0047?"WM_WINDOWPOSCHANGED":m.Msg==0x0006?"WM_ACTIVATE":"WM_SYSCOMMAND";
                DockStateChanged(reason);
            }
        }
        if(frameSize&&!IsDisposed&&!Disposing){
            RecordDockState("WM_SIZE "+kind);
            if(kind==1)MarkViewsMinimized(); // SIZE_MINIMIZED
            else if(kind==0||kind==2)QueueViewRestore(); // SIZE_RESTORED / SIZE_MAXIMIZED
        }
    }
    bool NeedsViewRestore(){
        return viewsMinimized||visibilityRestorePending||
            (!shellFailed&&shellPresented&&ModeActive&&surface.Visible&&ui!=null&&!ui.IsDisposed&&!ui.Visible);
    }
    void MarkViewsMinimized(){
        if(restoreQueued||!viewsMinimized){restoreGeneration++;restoreQueued=false;}
        if(startupHandoff!=null)CloseStartupHandoff();
        UpdateViewVisibility(true,false);
        if(alternate!=null&&!alternate.IsDisposed)alternate.UpdateViewVisibility(true,false);
    }
    void SyncWebViewVisibility(){
        if(IsDisposed||Disposing||!IsHandleCreated)return;
        if(FrameIconic()){
            // A queued SIZE_RESTORED is still settling; only a new native
            // SIZE_MINIMIZED message should cancel that queued restore.
            if(!restoreQueued)MarkViewsMinimized();
        }else QueueViewRestore();
    }
    void QueueViewRestore(){
        if(IsDisposed||Disposing||!IsHandleCreated||restoreQueued)return;
        if(!NeedsViewRestore()&&(alternate==null||alternate.IsDisposed||!alternate.NeedsViewRestore()))return;
        restoreQueued=true;int ticket=++restoreGeneration;
        try{BeginInvoke(new Action(()=>RestoreViewHosts(ticket)));}
        catch(InvalidOperationException){restoreQueued=false;}
    }
    async void RestoreViewHosts(int ticket){
        // Wait until WM_SIZE, the parent layout, and the taskbar restore have settled.
        // On slower compositors IsIconic can remain true briefly after SIZE_RESTORED.
        for(int i=0;i<8;i++){
            await Task.Delay(i==0?25:35);
            if(ticket!=restoreGeneration||IsDisposed||Disposing)return;
            if(!FrameUnavailable())break;
        }
        restoreQueued=false;
        if(IsDisposed||Disposing||FrameUnavailable())return;
        try{RoundFrame();surface.PerformLayout();}catch(InvalidOperationException){}
        UpdateViewVisibility(false,true);
        if(alternate!=null&&!alternate.IsDisposed){alternate.surface.PerformLayout();alternate.UpdateViewVisibility(false,true);}
        RepairFrameChildGeometry();
        var shown=alternateOn?alternate:this;
        if(shown!=null)shown.RecommitVisibleViewports();
        NotifyWebViewParentPosition();
        SyncFrame();
        RecordDockState("restore complete");
        // Another presentation pass after Chromium has consumed the new visibility/bounds.
        await Task.Delay(100);
        if(ticket==restoreGeneration&&!IsDisposed&&!Disposing&&!FrameUnavailable()){
            var current=alternateOn?alternate:this;
            RepairFrameChildGeometry();
            NotifyWebViewParentPosition();
            if(current!=null)current.RepaintViewHosts();
        }
    }
    void RecommitViewport(WebView2 view){
        if(view==null||view.IsDisposed||!view.Visible||view.CoreWebView2==null)return;
        var bounds=view.Bounds;
        if(bounds.Width<4||bounds.Height<4)return;
        // A genuine bounds change re-submits the controller size to DirectComposition.
        // Keep the existing WebView, all document state, and final bounds; no navigation.
        var dock=view.Dock;
        try{
            if(dock!=DockStyle.None)view.Dock=DockStyle.None;
            view.Bounds=new Rectangle(bounds.X,bounds.Y,bounds.Width-1,bounds.Height);
            view.Bounds=bounds;
        }finally{
            if(dock!=DockStyle.None)view.Dock=dock;
        }
        view.Invalidate(true);
    }
    void RecommitVisibleViewports(){
        if(!ModeActive||!surface.Visible||FrameIconic()||shellFailed||IsDisposed||Disposing)return;
        // The current shell may not yet be visible if the first restore notification
        // raced with WinForms effective child visibility. Reassert on the settled UI thread.
        if(ui!=null&&!ui.IsDisposed)ui.Visible=true;
        surface.SuspendLayout();
        try{
            RecommitViewport(ui);
            foreach(var p in pages.Values)if(!p.view.IsDisposed&&p.view.Visible)RecommitViewport(p.view);
        }catch(InvalidOperationException){}catch(COMException){}
        finally{surface.ResumeLayout(true);}
        RepaintViewHosts();
    }
    void UpdateViewVisibility(bool minimized,bool force){
        if(!force&&viewsMinimized==minimized&&!visibilityRestorePending)return;
        viewsMinimized=minimized;
        if(shellFailed)return;
        if(ui!=null&&!ui.IsDisposed)ui.Visible=!minimized;
        if(minimized){
            visibilityRestorePending=false;
            foreach(var p in pages.Values)if(!p.view.IsDisposed)p.view.Visible=false;
        }else if(ModeActive&&surface.Visible){
            visibilityRestorePending=false;
            foreach(var p in pages.Values)Position(p);
            RepaintViewHosts();
        }else{
            // The currently inactive mode is positioned by ShowMode when the user switches back.
            visibilityRestorePending=ModeActive;
        }
    }
    void RepaintViewHosts(){
        if(!ModeActive||FrameIconic()||IsDisposed||Disposing||shellFailed)return;
        // Redraw the actual child HWNDs after bringing the browser back from OAuth or other apps.
        const uint redraw=0x0001|0x0080; // INVALIDATE | ALLCHILDREN (no synchronous repaint stall)
        if(ui!=null&&!ui.IsDisposed&&ui.Visible&&ui.IsHandleCreated)RedrawWindow(ui.Handle,IntPtr.Zero,IntPtr.Zero,redraw);
        foreach(var p in pages.Values)if(!p.view.IsDisposed&&p.view.Visible&&p.view.IsHandleCreated)
            RedrawWindow(p.view.Handle,IntPtr.Zero,IntPtr.Zero,redraw);
    }
    void RefreshPresentedViews(){
        SyncWebViewVisibility();
        var current=alternateOn?alternate:this;
        if(current!=null)current.RepaintViewHosts();
    }
}
