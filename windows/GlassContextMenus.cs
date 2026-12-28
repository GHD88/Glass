using System.Linq;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    Color contextAccent=Color.FromArgb(164,88,255);
    bool contextLight;
    string contextTheme="Violet";
    NativeContext contextMenu;
    void ApplySiteAppearance(CoreWebView2 view){
        if(view==null)return;
        try{
            var expected=contextLight?CoreWebView2PreferredColorScheme.Light:CoreWebView2PreferredColorScheme.Dark;
            if(view.Profile.PreferredColorScheme!=expected)view.Profile.PreferredColorScheme=expected;
        }catch(InvalidOperationException){ /* Controller is closing. */ }
    }
    void SetContextAppearance(Args a){
        bool wasLight=contextLight;
        contextAccent=incognito?Color.FromArgb(174,180,194):PeekAccent(a);
        contextLight=!incognito&&PeekText(a,"light",8).Equals("true",StringComparison.OrdinalIgnoreCase);
        contextTheme=incognito?"Obsidian":PeekText(a,"theme",16);
        if(wasLight!=contextLight){
            foreach(var p in pages.Values){
                if(p.view!=null&&!p.view.IsDisposed&&p.loaded)ApplySiteAppearance(p.view.CoreWebView2);
            }
        }
        if(trayBackgroundMenu!=null&&!trayBackgroundMenu.Visible)StyleContext(trayBackgroundMenu);
    }
    static int ContextPx(float value,int dpi){
        return Math.Max(1,(int)Math.Round(value*Math.Max(96,dpi)/96f));
    }
    static Padding ContextRowPadding(int dpi){
        return new Padding(ContextPx(6,dpi),ContextPx(5,dpi),ContextPx(12,dpi),ContextPx(5,dpi));
    }
    // Ordinary ToolStripMenuItems keep accessibility, keyboard navigation,
    // built-in popup positioning, command IDs and the standard click lifecycle.
    sealed class GlassContextRow:ToolStripMenuItem{
        readonly int logicalDpi;
        internal GlassContextRow(string caption,int dpi):base(caption){
            logicalDpi=dpi;Padding=ContextRowPadding(dpi);
            Margin=Padding.Empty;TextAlign=ContentAlignment.MiddleLeft;
        }
        public override Size GetPreferredSize(Size constraint){
            var preferred=base.GetPreferredSize(constraint);
            // Long labels and keyboard shortcuts may still grow to fit.
            return new Size(Math.Max(preferred.Width,ContextPx(264,logicalDpi)),Math.Max(preferred.Height,ContextPx(30,logicalDpi)));
        }
    }
    sealed class GlassMenuRenderer:ToolStripProfessionalRenderer{
        internal readonly Color background,foreground,muted,edge,hover,accent;
        internal GlassMenuRenderer(Color tint,bool light,string theme){
            accent=tint;
            bool clay=theme=="Clay",privateTheme=theme=="Obsidian";
            // Match the same effective surface and ink used by the tab flyout.
            // These are the CSS palette's sRGB mixtures, not a second glass effect.
            if(light){
                background=clay?Color.FromArgb(233,221,207):BlendPeek(Color.FromArgb(232,231,230),tint,7);
                foreground=clay?Color.FromArgb(48,37,31):BlendPeek(Color.FromArgb(29,32,39),tint,7);
                muted=clay?Color.FromArgb(101,80,68):BlendPeek(Color.FromArgb(69,71,80),tint,9);
            }else{
                background=privateTheme?Color.FromArgb(25,27,32):clay?Color.FromArgb(46,33,28):
                    theme=="Orange"?Color.FromArgb(36,21,15):BlendPeek(BlendPeek(Color.FromArgb(16,14,32),tint,10),Color.Black,5);
                foreground=clay?Color.FromArgb(248,238,227):Color.FromArgb(250,248,255);
                muted=clay?Color.FromArgb(223,196,177):theme=="Orange"?Color.FromArgb(224,195,176):Color.FromArgb(192,185,209);
            }
            edge=BlendPeek(background,light?foreground:tint,light?19:31);
            hover=BlendPeek(background,tint,light?13:16);
            RoundedEdges=false;
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){
            var box=new Rectangle(0,0,e.ToolStrip.Width,e.ToolStrip.Height);
            if(box.Width<1||box.Height<1)return;
            // The row host paints the same surface. A gradient on the popup and
            // an opaque child panel would otherwise create a visible dark band.
            using(var b=new SolidBrush(background))e.Graphics.FillRectangle(b,box);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            var box=new RectangleF(.5f,.5f,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
            if(box.Width<1||box.Height<1)return;
            var smooth=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var shape=PeekRound(box,ContextPx(26,e.ToolStrip.DeviceDpi)))
            using(var pen=new Pen(edge))e.Graphics.DrawPath(pen,shape);
            e.Graphics.SmoothingMode=smooth;
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){} // the whole popup shares one material
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(!e.Item.Selected||!e.Item.Enabled)return;
            int dpi=e.Item.Owner==null?96:e.Item.Owner.DeviceDpi;
            int x=ContextPx(2,dpi),y=ContextPx(1,dpi);
            var box=new RectangleF(x,y,e.Item.Width-2*x,e.Item.Height-2*y);
            if(box.Width<1||box.Height<1)return;
            var smooth=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=PeekRound(box,ContextPx(14,dpi)))using(var b=new SolidBrush(hover))e.Graphics.FillPath(b,path);
            e.Graphics.SmoothingMode=smooth;
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            var row=e.Item as ToolStripMenuItem;
            bool shortcut=row!=null&&!String.IsNullOrEmpty(row.ShortcutKeyDisplayString)&&e.Text==row.ShortcutKeyDisplayString;
            e.TextColor=!e.Item.Enabled?BlendPeek(muted,background,35):shortcut?muted:foreground;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){
            var r=e.ArrowRectangle;
            float x=r.Left+r.Width*.5f,y=r.Top+r.Height*.5f;
            int dpi=e.Item.Owner==null?96:e.Item.Owner.DeviceDpi;
            float a=ContextPx(3,dpi),b=ContextPx(4,dpi);
            PointF[] points;
            switch(e.Direction){
                case ArrowDirection.Left: points=new[]{new PointF(x+a,y-b),new PointF(x-a,y),new PointF(x+a,y+b)};break;
                case ArrowDirection.Up: points=new[]{new PointF(x-b,y+a),new PointF(x,y-a),new PointF(x+b,y+a)};break;
                case ArrowDirection.Down: points=new[]{new PointF(x-b,y-a),new PointF(x,y+a),new PointF(x+b,y-a)};break;
                default: points=new[]{new PointF(x-a,y-b),new PointF(x+a,y),new PointF(x-a,y+b)};break;
            }
            var smooth=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(e.Item.Enabled?muted:BlendPeek(muted,background,35),Math.Max(1.25f,dpi*1.35f/96f))){
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;e.Graphics.DrawLines(pen,points);
            }
            e.Graphics.SmoothingMode=smooth;
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            int dpi=e.Item.Owner==null?96:e.Item.Owner.DeviceDpi;
            int margin=ContextPx(8,dpi);
            using(var pen=new Pen(BlendPeek(edge,background,25)))e.Graphics.DrawLine(pen,margin,e.Item.Height/2,Math.Max(margin,e.Item.Width-margin),e.Item.Height/2);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){
            var r=e.ImageRectangle;var state=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(foreground,1.8f)){
                if(String.Equals(Convert.ToString(e.Item.Tag),"radio",StringComparison.Ordinal)){
                    using(var b=new SolidBrush(foreground))e.Graphics.FillEllipse(b,r.X+r.Width/2f-3,r.Y+r.Height/2f-3,6,6);
                }else e.Graphics.DrawLines(pen,new[]{new PointF(r.X+3,r.Y+r.Height/2f),new PointF(r.X+r.Width*.44f,r.Bottom-4),new PointF(r.Right-3,r.Y+4)});
            }
            e.Graphics.SmoothingMode=state;
        }
    }
    // One top-level popup and ordinary ToolStripMenuItems only. No hosted
    // WinForms child controls: third-party visual styles can paint them over
    // the menu surface and capture focus independently of the popup.
    sealed class RoundedGlassMenu:ContextMenuStrip{
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            if(key==Keys.Escape){Close(ToolStripDropDownCloseReason.Keyboard);return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
        internal readonly int contextDpi;
        internal RoundedGlassMenu(int dpi=96){
            contextDpi=Math.Max(96,dpi);
            Padding=new Padding(ContextPx(5,contextDpi));
            int icon=ContextPx(16,contextDpi);ImageScalingSize=new Size(icon,icon);
            ShowCheckMargin=false;ShowImageMargin=true;
            AutoClose=true;
        }
        void ClipCorners(){
            var previous=Region;
            if(SystemInformation.HighContrast||Width<=2||Height<=2){Region=null;}
            else using(var path=PeekRound(new RectangleF(0,0,Width,Height),ContextPx(26,DeviceDpi))){Region=new Region(path);}
            if(previous!=null&&previous!=Region)previous.Dispose();
        }
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);ClipCorners();}
        protected override void OnOpened(EventArgs e){ClipCorners();base.OnOpened(e);}
    }
    void StyleContext(ContextMenuStrip menu){
        if(SystemInformation.HighContrast){
            menu.RenderMode=ToolStripRenderMode.System;
            menu.BackColor=SystemColors.Menu;menu.ForeColor=SystemColors.MenuText;
            return;
        }
        var renderer=new GlassMenuRenderer(contextAccent,contextLight,contextTheme);
        menu.Renderer=renderer;menu.BackColor=renderer.background;menu.ForeColor=renderer.foreground;
        // The small tray menus use regular ToolStripMenuItems; those also get
        // padded rows and identical material without changing their actions.
        foreach(var item in menu.Items.OfType<ToolStripMenuItem>()){
            if(item is GlassContextRow)continue;
            item.Padding=ContextRowPadding(menu.DeviceDpi);
            item.Margin=Padding.Empty;item.TextAlign=ContentAlignment.MiddleLeft;
        }
    }
    // WebView2 uses a separate native child window; WinForms AutoClose may
    // miss a press delivered to that window. Watch only while this popup is
    // visible. Never consume mouse input or retain/log coordinates.
    delegate IntPtr ContextMouseProc(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll",EntryPoint="SetWindowsHookExW",SetLastError=true)]
    static extern IntPtr ContextInstallMouse(int kind,ContextMouseProc callback,IntPtr module,uint thread);
    [DllImport("user32.dll",EntryPoint="UnhookWindowsHookEx")]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool ContextUninstallMouse(IntPtr hook);
    [DllImport("user32.dll",EntryPoint="CallNextHookEx")]
    static extern IntPtr ContextNextMouse(IntPtr hook,int code,IntPtr message,IntPtr data);
    [DllImport("kernel32.dll",EntryPoint="GetModuleHandleW",CharSet=CharSet.Unicode)]
    static extern IntPtr ContextModule(string name);

    sealed class NativeContext{
        internal WebView2 owner;
        internal CoreWebView2 core;
        internal Page page;
        internal string source;
        internal ulong navigation;
        internal RoundedGlassMenu menu;
        internal CoreWebView2ContextMenuRequestedEventArgs args;
        internal CoreWebView2Deferral deferral;
        internal int picked=-1;
        internal bool invalid,finished,scheduled,outsideQueued;
        internal ContextMouseProc outsideProc;
        internal IntPtr outsideHook;
        internal Timer outsideFallback;
#if TEST
        internal List<string> names=new List<string>();
#endif
    }
    bool ContextValid(NativeContext current){
        try{
            return !current.invalid&&!IsDisposed&&!Disposing&&!Frame.profileBlocked&&!Frame.profilePromptOpen&&!FrameIconic()&&ModeActive&&!shellFailed&&!resetting&&
                current.owner!=null&&!current.owner.IsDisposed&&current.owner.Visible&&current.core.Source==current.source&&
                (current.page==null?current.core.Source==Shell:current.page.navigation==current.navigation&&layout.ContainsKey(current.page.id));
        }catch{return false;}
    }
    static bool ContextContainsPoint(ToolStripDropDown popup,Point at){
        if(popup==null||popup.IsDisposed||!popup.Visible)return false;
        var local=popup.PointToClient(at);
        if(popup.ClientRectangle.Contains(local)&&(popup.Region==null||popup.Region.IsVisible(local)))return true;
        foreach(var item in popup.Items.OfType<ToolStripDropDownItem>())
            if(item.HasDropDownItems&&item.DropDown.Visible&&ContextContainsPoint(item.DropDown,at))return true;
        return false;
    }
    void ContextOutsideDown(NativeContext current,Point at){
        if(contextMenu!=current||current.finished||current.invalid||current.picked>=0||current.outsideQueued||!current.menu.Visible||
           ContextContainsPoint(current.menu,at))return;
        current.outsideQueued=true;
        // Defer the cancellation out of the system hook. A new right click may
        // open a different menu; never close that replacement or swallow its input.
        try{BeginInvoke(new Action(()=>{
            if(contextMenu==current&&!current.finished&&current.picked<0)CancelNativeContext();
        }));}catch{current.outsideQueued=false;}
    }
    void StopContextOutside(NativeContext current){
        if(current.outsideFallback!=null){current.outsideFallback.Stop();current.outsideFallback.Dispose();current.outsideFallback=null;}
        if(current.outsideHook!=IntPtr.Zero){
            ContextUninstallMouse(current.outsideHook);current.outsideHook=IntPtr.Zero;
        }
        // Keep the delegate rooted for this context until its lifetime ends.
    }
    void WatchContextOutside(NativeContext current){
        current.outsideProc=(code,message,data)=>{
            try{
                long msg=message.ToInt64();
                if(code>=0&&(msg==0x0201||msg==0x0204||msg==0x0207||msg==0x020B))
                    ContextOutsideDown(current,new Point(Marshal.ReadInt32(data,0),Marshal.ReadInt32(data,4)));
            }catch{}
            return ContextNextMouse(IntPtr.Zero,code,message,data);
        };
        try{current.outsideHook=ContextInstallMouse(14,current.outsideProc,ContextModule(null),0);}catch{}
        // The hook can install successfully yet fail to deliver some mouse
        // presses on customized Windows desktops. Independently poll only
        // while the context is visible. Loss of browser context and Escape also cancel.
        int[] keys={1,2,4,5,6};
        bool[] held=keys.Select(GestureKeyDown).ToArray();
        bool escapeHeld=GestureKeyDown(0x1B);

        current.outsideFallback=new Timer{Interval=15};
        current.outsideFallback.Tick+=delegate{
            if(contextMenu!=current||current.finished){StopContextOutside(current);return;}
            if(!current.menu.Visible){CancelNativeContext();return;}

            bool escape=GestureKeyDown(0x1B);
            if(!ContextValid(current)||(escape&&!escapeHeld)){
                CancelNativeContext();return;
            }
            escapeHeld=escape;
            for(int i=0;i<keys.Length;i++){
                bool down=GestureKeyDown(keys[i]),began=down&&!held[i];held[i]=down;
                if(began)ContextOutsideDown(current,Cursor.Position);
            }
        };
        current.outsideFallback.Start();
    }
    void CompleteContext(NativeContext current){
        if(current.finished)return;current.finished=true;
        StopContextOutside(current);
        if(contextMenu==current)contextMenu=null;
        try{
            if(current.picked>=0&&ContextValid(current))current.args.SelectedCommandId=current.picked;
        }catch{}
        finally{
            // The deferral may synchronously trigger a native command or a
            // custom Glass callback. No stale menu may cover the resulting UI.
            try{HideContextChildren(current.menu.Items);}catch{}
            try{if(current.menu.Visible)current.menu.Hide();}catch{}
            try{current.menu.Dispose();}catch{}
            try{current.deferral.Complete();}catch{}
        }
    }
    void ScheduleContextFinish(NativeContext current){
        if(current.scheduled||current.finished)return;
        current.scheduled=true;
        // ToolStrip closes a dropdown before some item Click handlers run.
        // Complete after the same UI dispatch so keyboard and mouse both work.
        try{BeginInvoke(new Action(()=>CompleteContext(current)));}
        catch{current.invalid=true;CompleteContext(current);}
    }
    static void HideContextChildren(ToolStripItemCollection items){
        foreach(var item in items.OfType<ToolStripDropDownItem>()){
            if(!item.HasDropDownItems||!item.DropDown.Visible)continue;
            HideContextChildren(item.DropDownItems);
            item.HideDropDown();
        }
    }
    void ChooseNativeContext(NativeContext current,int command,bool enabled){
        if(!enabled||current.finished||current.picked>=0)return;
        if(ContextValid(current))current.picked=command;
        else current.invalid=true;
        // A hosted Button and a nested leaf do not necessarily participate in
        // ToolStrip's automatic close path. Always dismiss the entire popup
        // hierarchy; keep the actual WebView selection on next UI dispatch.
        try{HideContextChildren(current.menu.Items);}catch{}
        try{if(current.menu.Visible)current.menu.Close(ToolStripDropDownCloseReason.ItemClicked);}catch{}
        try{if(current.menu.Visible)current.menu.Hide();}catch{}
        ScheduleContextFinish(current);
    }
    void CancelNativeContext(WebView2 owner=null){
        var current=contextMenu;
        if(current==null||(owner!=null&&current.owner!=owner))return;
        current.invalid=true;
        try{HideContextChildren(current.menu.Items);}catch{}
        try{if(current.menu.Visible)current.menu.Close(ToolStripDropDownCloseReason.CloseCalled);}catch{}
        try{if(current.menu.Visible)current.menu.Hide();}catch{}
        CompleteContext(current);
    }
    // Значки Segoe MDL2 Assets (есть в Windows 10 и 11) по внутренним именам команд WebView2
    static string ContextGlyph(string name,string label=null){
        switch(name){
            case "back":return "\uE72B";case "forward":return "\uE72A";case "reload":return "\uE72C";
            case "saveAs":case "saveImageAs":case "saveLinkAs":case "saveVideoAs":case "saveAudioAs":return "\uE74E";
            case "print":return "\uE749";case "copy":case "copyImage":return "\uE8C8";case "cut":return "\uE8C6";
            case "paste":case "pasteAndMatchStyle":return "\uE77F";case "selectAll":return "\uE8B3";
            case "undo":return "\uE7A7";case "redo":return "\uE7A6";
            case "copyLinkLocation":case "copyImageLocation":case "copyVideoLocation":case "copyAudioLocation":return "\uE71B";
            case "openLinkInNewWindow":case "openLinkInNewTab":case "openLinkInNewInPrivateWindow":case "openImageInNewTab":return "\uE8A7";
            case "share":return "\uE72D";case "inspectElement":return "\uE943";case "glassAI":return "\uE734";
        }
        var text=(label??"").Replace("&","").Trim();
        if(text.StartsWith("Glass AI",StringComparison.OrdinalIgnoreCase)){
            if(text.IndexOf("Перевести",StringComparison.OrdinalIgnoreCase)>=0)return "\uE774";
            if(text.IndexOf("Улучшить",StringComparison.OrdinalIgnoreCase)>=0)return "\uE70F";
            if(text.IndexOf("Пересказать",StringComparison.OrdinalIgnoreCase)>=0)return "\uE8A5";
            return "\uE897";
        }
        switch(text){
            case "Поиск на странице":return "\uE721";
            case "Перевести страницу":return "\uE774";
            case "Данные и разрешения сайта":return "\uE72E";
            case "Открыть рядом":return "\uE8A7";
            case "Добавить в закладки":return "\uE734";
            case "Glass · Черновик для поля":return "\uE70F";
            case "Glass · Инструменты картинки":return "\uEB9F";
            // Some Chromium commands have localized names but no stable Name.
            default:return null;
        }
    }
    static Bitmap GlyphImage(string glyph,Color color,int size){
        var image=new Bitmap(size,size);
        using(var g=Graphics.FromImage(image))
        using(var font=new Font("Segoe MDL2 Assets",size*.8f,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))
        using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawString(glyph,font,brush,new RectangleF(0,0,size,size),format);
        }
        return image;
    }
    void PopulateContext(NativeContext current,ToolStripItemCollection output,IList<CoreWebView2ContextMenuItem> input){
        ToolStripMenuItem aiGroup=null;
        bool separator=false;
        bool navigationRows=false;
        var navigationNames=new HashSet<string>{"back","forward","reload","saveAs","print"};
        foreach(var item in input){
            if(item.Kind==CoreWebView2ContextMenuItemKind.Separator){if(output.Count>0)separator=true;continue;}
            if(output==current.menu.Items){
                bool navigation=navigationNames.Contains(item.Name??"");
                if(navigationRows&&!navigation)separator=true;
                navigationRows=navigation;
            }
            if(separator){if(output.Count>0&&!(output[output.Count-1] is ToolStripSeparator))output.Add(new ToolStripSeparator());separator=false;}
            var button=new GlassContextRow(item.Label??"",current.menu.contextDpi){Enabled=item.IsEnabled,Name=item.Name??""};
            if(item.Kind==CoreWebView2ContextMenuItemKind.CheckBox||item.Kind==CoreWebView2ContextMenuItemKind.Radio){
                button.Checked=item.IsChecked;
                button.Tag=item.Kind==CoreWebView2ContextMenuItemKind.Radio?"radio":"check";
            }
            try{button.ShortcutKeyDisplayString=item.ShortcutKeyDescription??"";}catch{}
            var look=current.menu.Renderer as GlassMenuRenderer;
            var glyph=ContextGlyph(item.Name,item.Label);
            if(glyph!=null&&look!=null&&button.Tag==null)
                button.Image=GlyphImage(glyph,item.IsEnabled?look.foreground:look.muted,ContextPx(16,current.menu.contextDpi));
            else if(button.Tag==null)try{using(var stream=item.Icon){if(stream!=null)using(var image=Image.FromStream(stream,false,true)){button.Image=new Bitmap(image);}}}catch{}
            if(button.Image!=null){var image=button.Image;button.Disposed+=delegate{image.Dispose();};}
            if(item.Kind==CoreWebView2ContextMenuItemKind.Submenu){
                var submenu=new RoundedGlassMenu(current.menu.contextDpi);StyleContext(submenu);submenu.ImageScalingSize=current.menu.ImageScalingSize;button.DropDown=submenu;
                PopulateContext(current,submenu.Items,item.Children);
            }else{
                int id=item.CommandId;
                button.Click+=delegate{ChooseNativeContext(current,id,button.Enabled);};
            }
#if TEST
            current.names.Add(button.Name);
#endif
            if(button.Text.Replace("&","").TrimStart().StartsWith("Glass AI",StringComparison.OrdinalIgnoreCase)){
                if(aiGroup==null){
                    aiGroup=new GlassContextRow("Glass AI",current.menu.contextDpi){Name="glassAIGroup"};
                    var popup=new RoundedGlassMenu(current.menu.contextDpi);StyleContext(popup);popup.ImageScalingSize=current.menu.ImageScalingSize;aiGroup.DropDown=popup;
                    var palette=current.menu.Renderer as GlassMenuRenderer;
                    if(palette!=null){
                        var star=GlyphImage(ContextGlyph("glassAI"),palette.foreground,ContextPx(16,current.menu.contextDpi));
                        aiGroup.Image=star;aiGroup.Disposed+=delegate{star.Dispose();};
                    }
                    output.Add(aiGroup);
                }
                var caption=button.Text.TrimStart().Substring(8).TrimStart(' ',':','—','-','·');
                if(caption.Length>0)button.Text=caption;
                aiGroup.DropDownItems.Add(button);
            }else output.Add(button);
        }
    }
    void AttachGlassContext(WebView2 view,CoreWebView2 core,Page page=null){
        view.VisibleChanged+=delegate{if(!view.Visible)CancelNativeContext(view);};
        view.GotFocus+=delegate{
            var active=contextMenu;
            if(active!=null&&active.owner==view&&active.menu.Visible&&
               (GestureKeyDown(1)||GestureKeyDown(2)||GestureKeyDown(4)))
                ContextOutsideDown(active,Cursor.Position);
        };
        view.Disposed+=delegate{CancelNativeContext(view);};
        core.NavigationStarting+=delegate{CancelNativeContext(view);};
        core.SourceChanged+=delegate{CancelNativeContext(view);};
        core.ProcessFailed+=delegate{CancelNativeContext(view);};
        core.ContextMenuRequested+=(s,e)=>{
            // Earlier handlers own policy: shell input allow-list, gestures and
            // page-specific command extensions. Never undo their suppression.
            if(e.Handled||e.MenuItems.Count==0)return;
            if(!view.Visible||FrameIconic()||!ModeActive||Frame.profileBlocked||Frame.profilePromptOpen){e.Handled=true;return;}
            // High-contrast Windows retains its own accessible menu palette.
            if(SystemInformation.HighContrast)return;
            CancelNativeContext();
            NativeContext current=null;
            try{
                current=new NativeContext{owner=view,core=core,page=page,source=core.Source,navigation=page==null?0:page.navigation,menu=new RoundedGlassMenu(view.DeviceDpi),args=e};
                StyleContext(current.menu);
                int icons=ContextPx(16,current.menu.contextDpi);current.menu.ImageScalingSize=new Size(icons,icons);
                PopulateContext(current,current.menu.Items,e.MenuItems);
                if(current.menu.Items.Count==0){current.menu.Dispose();return;}
                current.deferral=e.GetDeferral();
                e.Handled=true;
                contextMenu=current;
                current.menu.Closed+=delegate{StopContextOutside(current);ScheduleContextFinish(current);};
                HidePeek();
                current.menu.Show(view,e.Location);
                if(current.menu.Visible&&!current.finished)WatchContextOutside(current);
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--glass-context-fixture")>=0)Log("Native context established: "+String.Join(",",current.names));
#endif
            }catch{
                // Preserve the WebView's already-filtered native menu if custom
                // rendering failed before a choice. Never invent a command ID.
                if(current!=null){
                    if(contextMenu==current)contextMenu=null;
                    current.finished=true;current.invalid=true;StopContextOutside(current);
                    try{current.menu.Dispose();}catch{}
                    try{e.Handled=false;if(current.deferral!=null)current.deferral.Complete();}catch{}
                }
            }
        };
    }
}