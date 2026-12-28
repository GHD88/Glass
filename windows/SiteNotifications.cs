using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Glass {
    // Official WebView2 DOM Notification event. No page injection, message polling,
    // service-worker emulation, HTTP requests or persistence of site notification text.
    readonly List<SiteToast> siteToasts=new List<SiteToast>();
    readonly Queue<DateTime> siteToastRate=new Queue<DateTime>();
    SiteToast sitePermission;
    static string NoticeOrigin(string value){
        Uri u;
        if(!IsWeb(value)||!Uri.TryCreate(value,UriKind.Absolute,out u))return "";
        if(u.Scheme!="https"&&!(u.Scheme=="http"&&u.IsLoopback))return "";
        return u.Scheme+"://"+(u.HostNameType==UriHostNameType.IPv6?"["+u.IdnHost.Trim('[',']')+"]":u.IdnHost)+(u.IsDefaultPort?"":":"+u.Port);
    }
    static string NoticeText(string value,int max){
        if(String.IsNullOrEmpty(value))return "";
        // Remove invisible format/control chars, preventing spoofed directions,
        // fake origin labels, and arbitrarily tall notification cards.
        var b=new System.Text.StringBuilder(Math.Min(max,value.Length));
        foreach(char ch in value){
            if(b.Length>=max)break;
            var cat=Char.GetUnicodeCategory(ch);
            if(Char.IsWhiteSpace(ch))b.Append(' ');
            else if(cat!=System.Globalization.UnicodeCategory.Control&&cat!=System.Globalization.UnicodeCategory.Format)b.Append(ch);
        }
        var result=b.ToString().Trim();
        if(result.Length>0&&Char.IsHighSurrogate(result[result.Length-1]))result=result.Substring(0,result.Length-1);
        return result;
    }
    void AttachSiteNotifications(Page page,CoreWebView2 core){
        // Notifications do NOT receive the default WebView2 browser prompt.
        // Explicit per-origin allow/deny via a nonmodal browser-owned card.
        core.PermissionRequested+=(sender,e)=>{
            if(e.PermissionKind==CoreWebView2PermissionKind.Notifications)PromptSitePermission(page,core,e);
        };
        try{core.NotificationReceived+=(s,e)=>ReceiveSiteNotice(page,core,e);}
        catch(NotImplementedException){} // Older runtimes retain their standard UI.
        catch(System.Runtime.InteropServices.COMException){}
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="GetForegroundWindow")]
    static extern IntPtr NoticeForegroundWindow();
    bool CanPromptSitePermission(Page page,CoreWebView2 core,string origin){
        IntPtr front=NoticeForegroundWindow();
        // Request creation still requires the Glass frame to be foreground.
        // Windows may activate the browser-owned permission card itself on
        // Show/click. Treat only that exact live card as Glass during a choice;
        // another application's window is never accepted.
        bool ownForeground=front==Frame.Handle||(sitePermission!=null&&!sitePermission.IsDisposed&&sitePermission.IsHandleCreated&&front==sitePermission.Handle);
        return CanDisplaySiteNotice(page,core,origin)&&foreground.Contains(page.id)&&layout.ContainsKey(page.id)&&page.view.Visible&&Frame.Visible&&!FrameIconic()&&!Frame.trayHidden&&ownForeground;
    }
    async void PromptSitePermission(Page page,CoreWebView2 core,CoreWebView2PermissionRequestedEventArgs e){
        string origin=NoticeOrigin(e.Uri);
        // Dismissed/invalid requests should not revoke an existing permission.
        if(!e.IsUserInitiated||!CanPromptSitePermission(page,core,origin)||sitePermission!=null){e.SavesInProfile=false;e.State=CoreWebView2PermissionState.Deny;return;}
        // Binding to the origin alone permits a stale same-origin document to
        // approve a permission after navigation. Capture the document identity.
        ulong navigation=page.navigation;
        Func<bool> current=()=>page.navigation==navigation&&CanPromptSitePermission(page,core,origin);
        var deferral=e.GetDeferral();
        SiteToast card=null;
        bool complete=false,persist=false;
        var decision=CoreWebView2PermissionState.Deny;
        // With a deferral, set the chosen state exactly once, just before
        // completing. Never pre-set Deny while the user is still deciding.
        Action finish=delegate{
            if(complete)return;complete=true;
            try{e.SavesInProfile=persist;e.State=decision;
#if TEST
                Log("Site permission explicit state="+e.State+" saves="+e.SavesInProfile);
#endif
            }finally{deferral.Complete();}
        };
        try{
            var saved=await core.Profile.GetNonDefaultPermissionSettingsAsync();
            if(!current()||sitePermission!=null){finish();return;}
            var prior=saved.FirstOrDefault(x=>x.PermissionKind==CoreWebView2PermissionKind.Notifications&&NoticeOrigin(x.PermissionOrigin)==origin);
            if(prior!=null&&prior.PermissionState!=CoreWebView2PermissionState.Default){decision=prior.PermissionState;finish();return;}
            card=new SiteToast(origin,"Разрешить уведомления?","Сайт сможет показывать уведомления, пока работает Glass.",NoticeAccent(),true);
            sitePermission=card;
            card.StillAllowed=current;
            card.OpenRequested=delegate{
                if(current()){
                    decision=CoreWebView2PermissionState.Allow;persist=true;
                }
#if TEST
                else Log("Site permission card click no longer valid");
#endif
                card.Close();
            };
            card.DeniedRequested=delegate{
                if(current())persist=true;
                card.Close();
            };
            card.FormClosed+=delegate{
                if(ReferenceEquals(sitePermission,card))sitePermission=null;
                try{finish();}catch{}PlaceSiteToasts();
            };
            PlaceSiteToasts();card.Show();
        }catch{
            if(card!=null&&!card.IsDisposed)card.Dispose();
            if(ReferenceEquals(sitePermission,card))sitePermission=null;
            try{finish();}catch{}
        }
    }
    bool CanDisplaySiteNotice(Page page,CoreWebView2 core,string origin){
        Page live;
        return !incognito&&ModeActive&&!Frame.profileBlocked&&!Frame.profilePromptOpen&&!IsDisposed&&!Disposing&&ready&&
            page.id>0&&pages.TryGetValue(page.id,out live)&&ReferenceEquals(live,page)&&page.view!=null&&!page.view.IsDisposed&&
            ReferenceEquals(page.view.CoreWebView2,core)&&page.committed&&page.documentNavigation==page.navigation&&page.domainWarning==null&&
            origin!=""&&origin==NoticeOrigin(core.Source);
    }
    Color NoticeAccent(){
        switch(iconTheme){
            case "Ocean":return Color.FromArgb(67,158,255);case "Emerald":return Color.FromArgb(39,217,153);
            case "Rose":return Color.FromArgb(255,88,166);case "Orange":return Color.FromArgb(255,133,43);
            case "Lagoon":return Color.FromArgb(24,211,218);case "Ruby":return Color.FromArgb(255,71,94);
            case "Clay":return Color.FromArgb(218,146,118);default:return Color.FromArgb(164,88,255);
        }
    }
    void ReceiveSiteNotice(Page page,CoreWebView2 core,CoreWebView2NotificationReceivedEventArgs e){
        // Prevent duplicates, private prompts and untrusted cross-origin spoofing.
        // Do not call ReportShown for suppressed notifications.
        e.Handled=true;
        var origin=NoticeOrigin(e.SenderOrigin);
        if(!CanDisplaySiteNotice(page,core,origin))return;
        ulong navigation=page.navigation;
        Func<bool> current=()=>page.navigation==navigation&&CanDisplaySiteNotice(page,core,origin);
        var now=DateTime.UtcNow;
        while(siteToastRate.Count>0&&now-siteToastRate.Peek()>TimeSpan.FromSeconds(10))siteToastRate.Dequeue();
        if(siteToastRate.Count>=6)return;
        siteToastRate.Enqueue(now);
        var notice=e.Notification;
        string title=NoticeText(notice.Title,120),body=NoticeText(notice.Body,280);
        if(title=="")title="Новое уведомление";
        while(siteToasts.Count>=3)siteToasts[0].Close();
        var toast=new SiteToast(origin,title,body,NoticeAccent());
        bool fromSite=false,shown=false;
        EventHandler<object> closeRequested=null;
        closeRequested=(s,a)=>{fromSite=true;if(!toast.IsDisposed)toast.Close();};
        try{
            notice.CloseRequested+=closeRequested;
            toast.FormClosed+=delegate{
                siteToasts.Remove(toast);
                try{notice.CloseRequested-=closeRequested;if(shown&&!fromSite)notice.ReportClosed();}catch{}
                PlaceSiteToasts();
            };
            toast.OpenRequested+=delegate{
                if(!current()){toast.Close();return;}
                try{
                    if(Frame.trayHidden)Frame.RestoreTrayBackground(false);
                    else if(!Frame.Visible)Frame.Show();
                    if(FrameIconic())ShowWindowAsync(Frame.Handle,9);
                    Frame.Activate();SetForegroundWindow(Frame.Handle);
                    Send("siteNoticeOpen",new{tabId=page.id,origin});
                    notice.ReportClicked();
                }catch{}
                toast.Close();
            };
            toast.StillAllowed=current;
            siteToasts.Add(toast);
            PlaceSiteToasts();
            ShowPassiveNotice(toast);
            notice.ReportShown();shown=true;
            // Keep only an origin/time marker in volatile notification centre.
            // Personal title and body are not sent to shell or written to disk.
            Send("siteNoticeMarker",new{origin,tabId=page.id,time=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()});
        }catch{if(!toast.IsDisposed){toast.Close();toast.Dispose();}}
    }
    void ShowPassiveNotice(SiteToast toast){
#if TEST
        IntPtr before=NoticeForegroundWindow();
#endif
        toast.ShowPassive();
#if TEST
        Log("Passive native Show preserved foreground="+(NoticeForegroundWindow()==before)+" toastFocused="+(NoticeForegroundWindow()==toast.Handle));
#endif
    }
    void PlaceSiteToasts(){
        if(IsDisposed||Disposing)return;
        var area=Screen.FromControl(Frame).WorkingArea;int bottom=area.Bottom-14;
        if(sitePermission!=null&&!sitePermission.IsDisposed){
            sitePermission.PlaceWithoutActivation(new Point(area.Right-sitePermission.Width-14,Math.Max(area.Top+8,bottom-sitePermission.Height)));
            bottom-=sitePermission.Height+9;
        }
        for(int i=siteToasts.Count-1;i>=0;i--){
            var toast=siteToasts[i];if(toast.IsDisposed)continue;
            toast.PlaceWithoutActivation(new Point(area.Right-toast.Width-14,Math.Max(area.Top+8,bottom-toast.Height)));
            bottom-=toast.Height+9;
        }
    }
    void ClearSiteNotices(){
        if(sitePermission!=null&&!sitePermission.IsDisposed)sitePermission.Close();
        foreach(var toast in siteToasts.ToArray())if(!toast.IsDisposed)toast.Close();
        siteToastRate.Clear();Send("siteNoticeClear",new{});
    }
    sealed class SiteToast:Form{
        readonly System.Windows.Forms.Timer life=new System.Windows.Forms.Timer{Interval=250};
        readonly DateTime deadline;
        readonly Color accent,back=Color.FromArgb(28,24,39);
        readonly bool permissionCard;
        public Action OpenRequested,DeniedRequested;
        public Func<bool> StillAllowed;
        public SiteToast(string origin,string title,string body,Color color,bool permission=false){
            deadline=DateTime.UtcNow.AddSeconds(permission?30:12);accent=color;permissionCard=permission;
            ShowInTaskbar=false;if(permission)TopMost=true;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(350,150);BackColor=back;
            ForeColor=Color.FromArgb(248,245,255);DoubleBuffered=true;Font=new Font("Segoe UI",10f);
            using(var shape=new GraphicsPath()){
                int d=22,w=Width,h=Height;
                shape.AddArc(0,0,d,d,180,90);shape.AddArc(w-d-1,0,d,d,270,90);
                shape.AddArc(w-d-1,h-d-1,d,d,0,90);shape.AddArc(0,h-d-1,d,d,90,90);shape.CloseFigure();
                Region=new Region(shape);
            }
            var brand=TextLabel(permission?"GLASS · Запрос разрешения":"GLASS · Уведомление сайта",new Rectangle(15,8,296,22),9f,FontStyle.Bold,accent);
            var source=TextLabel(origin,new Rectangle(15,31,319,19),9f,FontStyle.Regular,Color.FromArgb(190,185,208));
            var heading=TextLabel(title,new Rectangle(15,54,319,23),11f,FontStyle.Bold,ForeColor);
            var text=TextLabel(body,new Rectangle(15,78,319,36),9.5f,FontStyle.Regular,Color.FromArgb(229,224,242));
            var open=new Button{Text=permission?"Разрешить":"Открыть сайт",AccessibleName=permission?"Разрешить уведомления":"Открыть уведомление сайта",Location=new Point(15,117),Size=new Size(130,24),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(49,39,66),ForeColor=ForeColor,Font=new Font(Font,FontStyle.Bold),Cursor=Cursors.Hand};
            open.FlatAppearance.BorderColor=accent;open.Click+=delegate{if(OpenRequested!=null)OpenRequested();};Controls.Add(open);
            if(permission){
                var deny=new Button{Text="Запретить",AccessibleName="Запретить уведомления",Location=new Point(155,117),Size=new Size(130,24),FlatStyle=FlatStyle.Flat,BackColor=back,ForeColor=ForeColor,Cursor=Cursors.Hand};
                deny.FlatAppearance.BorderColor=Color.FromArgb(120,110,141);deny.Click+=delegate{if(DeniedRequested!=null)DeniedRequested();};Controls.Add(deny);
            }
            var close=new Button{Text="×",AccessibleName="Закрыть уведомление",Location=new Point(315,7),Size=new Size(27,25),FlatStyle=FlatStyle.Flat,ForeColor=ForeColor,BackColor=back,Cursor=Cursors.Hand};
            close.FlatAppearance.BorderSize=0;close.Click+=delegate{Close();};Controls.Add(close);
            if(!permission)foreach(var l in new[]{brand,source,heading,text}){l.Cursor=Cursors.Hand;l.Click+=delegate{if(OpenRequested!=null)OpenRequested();};}
            life.Tick+=delegate{bool allowed=false;try{allowed=StillAllowed==null||StillAllowed();}catch{}if(!allowed||DateTime.UtcNow>=deadline)Close();};
            Shown+=delegate{life.Start();};
            FormClosed+=delegate{life.Stop();life.Dispose();};
        }
        Label TextLabel(string value,Rectangle bounds,float size,FontStyle style,Color color){
            var l=new Label{Text=value,Bounds=bounds,UseMnemonic=false,AutoEllipsis=true,ForeColor=color,BackColor=Color.Transparent,Font=new Font("Segoe UI",size,style)};
            Controls.Add(l);return l;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="SetWindowPos",SetLastError=true)]
        static extern bool NoticeSetWindowPos(IntPtr hwnd,IntPtr insertAfter,int x,int y,int cx,int cy,uint flags);
        const uint NoticeNoSize=0x1,NoticeNoMove=0x2,NoticeNoZ=0x4,NoticeNoActivate=0x10,NoticeShow=0x40,NoticeNoOwnerZ=0x200;
        public void PlaceWithoutActivation(Point p){
            if(!IsHandleCreated){Location=p;return;}
            NoticeSetWindowPos(Handle,IntPtr.Zero,p.X,p.Y,0,0,NoticeNoSize|NoticeNoZ|NoticeNoActivate|NoticeNoOwnerZ);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="GetWindowLongW")]
        static extern int NoticeGetWindowLong(IntPtr hwnd,int index);
        public bool NativeTopMost{get{return IsHandleCreated&&(NoticeGetWindowLong(Handle,-20)&8)!=0;}}
        public void ShowPassive(){
            // Do not set WinForms Form.TopMost for passive notices; internally
            // it can make a SetWindowPos call without SWP_NOACTIVATE. The
            // CreateParams flags and ShowWithoutActivation keep the window
            // nonactivating while Form.Show correctly initializes visibility
            // and children. Native no-activate positioning sets z-order.
            Show();
            if(!NoticeSetWindowPos(Handle,(IntPtr)(-1),0,0,0,0,NoticeNoSize|NoticeNoMove|NoticeNoActivate|NoticeNoOwnerZ))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override void WndProc(ref Message m){
            // Passive toast controls still receive clicks, without activating
            // the toast. The Open action explicitly activates the Glass frame.
            if(!permissionCard&&m.Msg==0x21){m.Result=(IntPtr)3;return;} // WM_MOUSEACTIVATE / MA_NOACTIVATE
            base.WndProc(ref m);
        }
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;if(!permissionCard)p.ExStyle|=8;return p;}
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var p=new Pen(accent,2))e.Graphics.DrawLine(p,4,23,4,Height-20);
        }
    }
}
