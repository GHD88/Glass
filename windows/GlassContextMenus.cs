using System.Linq;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    Color contextAccent=Color.FromArgb(164,88,255);
    bool contextLight,contextClay;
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
        contextClay=!incognito&&contextLight&&PeekText(a,"theme",16)=="Clay";
        if(wasLight!=contextLight){
            foreach(var p in pages.Values){
                if(p.view!=null&&!p.view.IsDisposed&&p.loaded)ApplySiteAppearance(p.view.CoreWebView2);
            }
        }
        if(trayBackgroundMenu!=null&&!trayBackgroundMenu.Visible)StyleContext(trayBackgroundMenu);
    }
    sealed class GlassMenuRenderer:ToolStripProfessionalRenderer{
        internal readonly Color background,foreground,muted,edge,hover,accent;
        internal GlassMenuRenderer(Color tint,bool light,bool clay){
            accent=tint;
            background=BlendPeek(light?(clay?Color.FromArgb(252,247,239):Color.FromArgb(250,248,255)):Color.FromArgb(22,19,32),tint,light?5:12);
            foreground=light?Color.FromArgb(44,34,41):Color.FromArgb(249,246,255);
            muted=BlendPeek(foreground,background,49);
            edge=BlendPeek(background,tint,light?31:47);
            hover=BlendPeek(background,tint,light?15:25);
            RoundedEdges=false;
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){
            var box=new Rectangle(0,0,e.ToolStrip.Width,e.ToolStrip.Height);
            if(box.Width<1||box.Height<1)return;
            using(var b=new LinearGradientBrush(box,BlendPeek(background,foreground,3),background,LinearGradientMode.ForwardDiagonal))
                e.Graphics.FillRectangle(b,box);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            var box=new RectangleF(.5f,.5f,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
            if(box.Width<1||box.Height<1)return;
            var smooth=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var shape=PeekRound(box,Math.Max(12,e.ToolStrip.DeviceDpi*18f/96f)))
            using(var pen=new Pen(edge))e.Graphics.DrawPath(pen,shape);
            e.Graphics.SmoothingMode=smooth;
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){} // the whole popup shares one material
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(!e.Item.Selected||!e.Item.Enabled)return;
            var box=new RectangleF(2,1,e.Item.Width-4,e.Item.Height-2);
            if(box.Width<1||box.Height<1)return;
            var smooth=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=PeekRound(box,10))using(var b=new SolidBrush(hover))e.Graphics.FillPath(b,path);
            using(var b=new SolidBrush(accent))e.Graphics.FillRectangle(b,3f,e.Item.Height*.28f,3f,e.Item.Height*.44f);
            e.Graphics.SmoothingMode=smooth;
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            e.TextColor=e.Item.Enabled?foreground:muted;base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){
            e.ArrowColor=e.Item.Enabled?foreground:muted;base.OnRenderArrow(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            using(var pen=new Pen(edge))e.Graphics.DrawLine(pen,8,e.Item.Height/2,e.Item.Width-8,e.Item.Height/2);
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
    sealed class RoundedGlassMenu:ContextMenuStrip{
        internal ToolStripControlHost quickHost;
        internal bool NavigateRow(Keys key){
            if(quickHost==null)return false;
            var buttons=quickHost.Control.Controls.Cast<Button>().Where(b=>b.Enabled).OrderBy(b=>b.Left).ToList();
            if(buttons.Count==0)return false;
            int index=buttons.FindIndex(b=>b.Focused);
            if(index<0){
                if(key!=Keys.Up&&key!=Keys.Down)return false;
                var links=Items.OfType<ToolStripMenuItem>().Where(i=>i.Enabled&&i.Available).ToList();
                if(links.Count==0)return false;
                if(!(key==Keys.Up?links.First():links.Last()).Selected)return false;
                quickHost.Select();
                buttons[0].Focus();return true;
            }
            if(key==Keys.Escape){Close();return true;}
            if(key==Keys.Enter){buttons[index].PerformClick();return true;}
            if(key==Keys.Left||key==Keys.Right){
                buttons[(index+(key==Keys.Right?1:-1)+buttons.Count)%buttons.Count].Focus();return true;
            }
            if(key==Keys.Down||key==Keys.Up){
                var links=Items.OfType<ToolStripMenuItem>().Where(i=>i.Enabled&&i.Available).ToList();
                if(links.Count>0){Focus();(key==Keys.Down?links.First():links.Last()).Select();}
                return true;
            }
            return false;
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            return NavigateRow(key)||base.ProcessCmdKey(ref msg,key);
        }
        internal RoundedGlassMenu(){
            Padding=new Padding(5,6,5,6);
            ShowCheckMargin=false;ShowImageMargin=true;
            AutoClose=true;
        }
        void ClipCorners(){
            var previous=Region;
            if(SystemInformation.HighContrast||Width<=2||Height<=2){Region=null;}
            else using(var path=PeekRound(new RectangleF(0,0,Width,Height),Math.Max(12,DeviceDpi*18f/96f))){Region=new Region(path);}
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
        var renderer=new GlassMenuRenderer(contextAccent,contextLight,contextClay);
        menu.Renderer=renderer;menu.BackColor=renderer.background;menu.ForeColor=renderer.foreground;
    }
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
        internal bool invalid,finished,scheduled;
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
    void CompleteContext(NativeContext current){
        if(current.finished)return;current.finished=true;
        if(contextMenu==current)contextMenu=null;
        try{
            if(current.picked>=0&&ContextValid(current))current.args.SelectedCommandId=current.picked;
        }catch{}
        finally{
            try{current.deferral.Complete();}catch{}
            current.menu.Dispose();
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
    void CancelNativeContext(WebView2 owner=null){
        var current=contextMenu;
        if(current==null||(owner!=null&&current.owner!=owner))return;
        current.invalid=true;
        try{current.menu.Close();}catch{}
        CompleteContext(current);
    }
    // Значки Segoe MDL2 Assets (есть в Windows 10 и 11) по внутренним именам команд WebView2
    static string ContextGlyph(string name){
        switch(name){
            case "back":return "\uE72B";case "forward":return "\uE72A";case "reload":return "\uE72C";
            case "saveAs":case "saveImageAs":case "saveLinkAs":return "\uE74E";
            case "print":return "\uE749";case "copy":case "copyImage":return "\uE8C8";case "cut":return "\uE8C6";
            case "paste":case "pasteAndMatchStyle":return "\uE77F";case "selectAll":return "\uE8B3";
            case "undo":return "\uE7A7";case "redo":return "\uE7A6";
            case "copyLinkLocation":case "copyImageLocation":return "\uE71B";
            case "openLinkInNewWindow":return "\uE8A7";case "share":return "\uE72D";case "inspectElement":return "\uE943";
            default:return "\uE734";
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
    // Ряд крупных кнопок «назад, вперёд, обновить, сохранить, печать» вверху меню
    List<CoreWebView2ContextMenuItem> AddQuickRow(NativeContext current,IList<CoreWebView2ContextMenuItem> input){
        var rest=new List<CoreWebView2ContextMenuItem>();var quick=new List<CoreWebView2ContextMenuItem>();
        foreach(var item in input){
            var n=item.Name;
            if(item.Kind==CoreWebView2ContextMenuItemKind.Command&&(n=="back"||n=="forward"||n=="reload"||n=="saveAs"||n=="print"))quick.Add(item);
            else rest.Add(item);
        }
        var renderer=current.menu.Renderer as GlassMenuRenderer;
        if(quick.Count<2||renderer==null)return new List<CoreWebView2ContextMenuItem>(input);
        float k=current.menu.DeviceDpi/96f;int w=(int)(46*k),h=(int)(38*k),icon=(int)(20*k);
        quick.Sort((x,y)=>Array.IndexOf(new[]{"back","forward","reload","saveAs","print"},x.Name).CompareTo(Array.IndexOf(new[]{"back","forward","reload","saveAs","print"},y.Name)));
        var row=new Panel{BackColor=renderer.background,Size=new Size(w*quick.Count,h)};
        var tips=new ToolTip();row.Disposed+=delegate{tips.Dispose();};
        for(int i=0;i<quick.Count;i++){
            var item=quick[i];int id=item.CommandId;
            var label=(item.Label??"").Replace("&","");
            var image=GlyphImage(ContextGlyph(item.Name),item.IsEnabled?renderer.foreground:renderer.muted,icon);
            var b=new Button{FlatStyle=FlatStyle.Flat,Bounds=new Rectangle(i*w,0,w,h),Image=image,Enabled=item.IsEnabled,AccessibleName=label,BackColor=renderer.background};
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=renderer.hover;
            b.Disposed+=delegate{image.Dispose();};
            tips.SetToolTip(b,label);
            b.Click+=delegate{if(ContextValid(current))current.picked=id;current.menu.Close();};
            b.Name=item.Name;
            b.PreviewKeyDown+=(sender,key)=>{if(key.KeyCode==Keys.Left||key.KeyCode==Keys.Right||key.KeyCode==Keys.Up||key.KeyCode==Keys.Down)key.IsInputKey=true;};
            b.KeyDown+=(sender,key)=>{if(((RoundedGlassMenu)current.menu).NavigateRow(key.KeyData))key.SuppressKeyPress=true;};
            b.Enter+=delegate{b.BackColor=renderer.hover;};
            b.Leave+=delegate{b.BackColor=renderer.background;};
#if TEST
            current.names.Add(item.Name);
#endif
            row.Controls.Add(b);
#if TEST
            current.names.Add(item.Name);
#endif
        }
        var host=new ToolStripControlHost(row){AutoSize=false,Size=row.Size,Margin=Padding.Empty,Padding=Padding.Empty,Name="quickRow"};
        ((RoundedGlassMenu)current.menu).quickHost=host;
        current.menu.Items.Add(host);
        current.menu.Items.Add(new ToolStripSeparator());
        return rest;
    }
    void PopulateContext(NativeContext current,ToolStripItemCollection output,IList<CoreWebView2ContextMenuItem> input){
        ToolStripMenuItem aiGroup=null;
        bool separator=false;
        foreach(var item in input){
            if(item.Kind==CoreWebView2ContextMenuItemKind.Separator){if(output.Count>0)separator=true;continue;}
            if(separator){output.Add(new ToolStripSeparator());separator=false;}
            var button=new ToolStripMenuItem(item.Label??""){Enabled=item.IsEnabled,Padding=new Padding(5,6,12,6),Name=item.Name??""};
            if(item.Kind==CoreWebView2ContextMenuItemKind.CheckBox||item.Kind==CoreWebView2ContextMenuItemKind.Radio){
                button.Checked=item.IsChecked;
                button.Tag=item.Kind==CoreWebView2ContextMenuItemKind.Radio?"radio":"check";
            }
            try{button.ShortcutKeyDisplayString=item.ShortcutKeyDescription??"";}catch{}
            try{using(var stream=item.Icon){if(stream!=null)using(var image=Image.FromStream(stream,false,true)){button.Image=new Bitmap(image);}}}catch{}
            var look=current.menu.Renderer as GlassMenuRenderer;
            if(button.Image==null&&look!=null&&button.Tag==null)button.Image=GlyphImage(ContextGlyph(item.Name),item.IsEnabled?look.foreground:look.muted,(int)(18*current.menu.DeviceDpi/96f));
            if(button.Image!=null){var image=button.Image;button.Disposed+=delegate{image.Dispose();};}
            if(item.Kind==CoreWebView2ContextMenuItemKind.Submenu){
                var submenu=new RoundedGlassMenu();StyleContext(submenu);button.DropDown=submenu;
                PopulateContext(current,submenu.Items,item.Children);
            }else{
                int id=item.CommandId;
                button.Click+=delegate{if(button.Enabled&&ContextValid(current))current.picked=id;};
            }
#if TEST
            current.names.Add(button.Name);
#endif
            if(button.Text.Replace("&","").TrimStart().StartsWith("Glass AI",StringComparison.OrdinalIgnoreCase)){
                if(aiGroup==null){
                    aiGroup=new ToolStripMenuItem("Glass AI"){Name="glassAIGroup",Padding=button.Padding};
                    var popup=new RoundedGlassMenu();StyleContext(popup);aiGroup.DropDown=popup;
                    var palette=current.menu.Renderer as GlassMenuRenderer;
                    if(palette!=null){
                        var star=GlyphImage(ContextGlyph("glassAI"),palette.accent,Math.Max(16,current.menu.DeviceDpi*18/96));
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
                current=new NativeContext{owner=view,core=core,page=page,source=core.Source,navigation=page==null?0:page.navigation,menu=new RoundedGlassMenu(),args=e};
                StyleContext(current.menu);
                int icons=(int)(18*current.menu.DeviceDpi/96f);current.menu.ImageScalingSize=new Size(icons,icons);
                PopulateContext(current,current.menu.Items,AddQuickRow(current,e.MenuItems));
                if(current.menu.Items.Count==0){current.menu.Dispose();return;}
                current.deferral=e.GetDeferral();
                e.Handled=true;
                contextMenu=current;
                current.menu.Closed+=delegate{ScheduleContextFinish(current);};
                HidePeek();
                current.menu.Show(view,e.Location);
#if TEST
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--glass-context-fixture")>=0)Log("Native context established: "+String.Join(",",current.names));
#endif
            }catch{
                // Preserve the WebView's already-filtered native menu if custom
                // rendering failed before a choice. Never invent a command ID.
                if(current!=null){
                    if(contextMenu==current)contextMenu=null;
                    current.finished=true;current.invalid=true;
                    try{current.menu.Dispose();}catch{}
                    try{e.Handled=false;if(current.deferral!=null)current.deferral.Complete();}catch{}
                }
            }
        };
    }
}