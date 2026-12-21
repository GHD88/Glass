using System;
using System.Windows.Forms;

sealed partial class Glass {
    // Each mode owns an isolated shell, tab set and WebView2 profile.
    // Only the outer form has a taskbar entry, window frame and screen bounds.
    readonly Panel surface=new Panel { Dock=DockStyle.Fill };
    Glass modeHost,alternate;
    bool alternateOn;
    Glass Frame { get {return modeHost??this;} }
    bool ModeActive { get {return Frame.alternateOn==(modeHost!=null);} }

    void SyncFrame(){
        if(!ready||WindowState==FormWindowState.Minimized)return;
        var bounds=Screen.FromControl(this).Bounds;
        var gap=Math.Max(0,bounds.Bottom-Bottom);
        var state=new {max=WindowState==FormWindowState.Maximized,bottom=Math.Max(0,dockSpace-gap)};
        Send("resize",state);
        if(alternate!=null)alternate.Send("resize",state);
    }
    void SwitchMode(){
        if(!ModeActive||IsDisposed)return;
        HidePeek();
        Frame.ShowMode(modeHost==null);
    }
    void ShowMode(bool useAlternate){
        if(useAlternate&&alternate==null){
            alternate=new Glass(incognito?new string[0]:new[]{"--private"},false){
                modeHost=this,TopLevel=false,ShowInTaskbar=false,Region=null,Dock=DockStyle.Fill
            };
            alternate.FormClosed+=(s,e)=>{
                if(alternate==s){
                    alternate=null;
                    if(!IsDisposed&&ready)ShowMode(false);
                }
            };
            Controls.Add(alternate);
        }
        alternateOn=useAlternate;
        var current=useAlternate?alternate:this;
        surface.Visible=!useAlternate;
        if(alternate!=null){
            if(useAlternate){alternate.BringToFront();alternate.Show();}
            else alternate.Hide();
            alternate.RefreshPower();
        }
        Text=current.incognito?"GLASS — Инкогнито":"GLASS";
        RefreshPower();
        SyncFrame();
        if(current.ready){
            foreach(var p in current.pages.Values)current.Position(p);
            current.ui.Focus();
        }
    }
    void EndPrivate(){
        if(!ModeActive||IsDisposed)return;
        if(modeHost==null){Close();return;}
        modeHost.ShowMode(false);
        modeHost.DisposeAlternate();
    }
    void DisposeAlternate(){
        var child=alternate;
        alternate=null;
        if(child!=null){child.Close();child.Dispose();}
    }
}
