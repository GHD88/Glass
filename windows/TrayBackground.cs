using System;
using System.Drawing;
using System.Windows.Forms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass{
    // This is a deliberately opt-in warm session, never an autostart or
    // service. The ordinary window's Close still really exits the app.
    NotifyIcon trayBackgroundIcon;
    ContextMenuStrip trayBackgroundMenu;
    Icon trayBackgroundImage;
    bool trayHidden,trayCleanupHooked;
    FormWindowState trayRestoreState=FormWindowState.Normal;
    bool CanUseTrayBackground(){
        return !incognito&&modeHost==null&&!Shell.Contains("?")&&TopLevel&&!IsDisposed&&!Disposing;
    }
    void TrayBackgroundOption(Args a){
        if(!CanUseTrayBackground())return;
        bool enable=a.ContainsKey("enabled")&&a["enabled"] is bool&&(bool)a["enabled"];
        if(enable&&trayBackgroundIcon==null){
            try{
                trayBackgroundImage=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if(trayBackgroundImage==null)throw new InvalidOperationException("No app icon");
                trayBackgroundMenu=new RoundedGlassMenu();StyleContext(trayBackgroundMenu);
                var open=trayBackgroundMenu.Items.Add("Открыть GLASS");
                open.Click+=delegate{if(!alternateOn)RestoreTrayBackground(true);};
                var hide=trayBackgroundMenu.Items.Add("Свернуть в трей");
                hide.Click+=delegate{HideTrayBackground();};
                trayBackgroundMenu.Items.Add(new ToolStripSeparator());
                var exit=trayBackgroundMenu.Items.Add("Выйти из GLASS");
                exit.Click+=delegate{if(CanUseTrayBackground()&&!alternateOn)Close();};
                trayBackgroundMenu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs args){
                    if(!CanUseTrayBackground()||alternateOn){args.Cancel=true;return;}
                    StyleContext(trayBackgroundMenu);hide.Enabled=!trayHidden&&Visible;
                };
                trayBackgroundIcon=new NotifyIcon{Icon=trayBackgroundImage,Text="GLASS — фоновый режим",ContextMenuStrip=trayBackgroundMenu};
                trayBackgroundIcon.MouseClick+=delegate(object sender,MouseEventArgs ev){
                    if(ev.Button==MouseButtons.Left&&!alternateOn)RestoreTrayBackground(true);
                };
                if(!trayCleanupHooked){trayCleanupHooked=true;FormClosed+=delegate{DisposeTrayBackground();};}
                RefreshTrayBackgroundVisibility();
            }catch(Exception){
                DisposeTrayBackground();
                Note("Не удалось создать значок фонового режима");
            }
        }else if(!enable&&trayBackgroundIcon!=null){
            if(trayHidden)RestoreTrayBackground(true);
            DisposeTrayBackground();
        }
        Send("trayModeState",new{enabled=trayBackgroundIcon!=null});
    }
    void RefreshTrayBackgroundVisibility(){
        if(trayBackgroundIcon!=null)trayBackgroundIcon.Visible=CanUseTrayBackground()&&!alternateOn;
    }
    void HideTrayBackground(){
        // Do not conceal private or additional windows. Normal system minimize
        // and close retain their previous behavior.
        if(!CanUseTrayBackground()||alternateOn||!ready||trayBackgroundIcon==null||!trayBackgroundIcon.Visible||trayHidden||!Visible)return;
        HidePeek();
        trayRestoreState=WindowState==FormWindowState.Maximized?FormWindowState.Maximized:FormWindowState.Normal;
        trayHidden=true;
        Hide();
        DockStateChanged("tray-hide");
    }
    void RestoreTrayBackground(bool focus){
        if(!CanUseTrayBackground()||alternateOn)return;
        if(trayHidden){
            trayHidden=false;
            if(!Visible)Show();
            if(WindowState!=trayRestoreState)WindowState=trayRestoreState;
            DockStateChanged("tray-restore");
        }
        else if(WindowState==FormWindowState.Minimized)ShowWindowAsync(Handle,9);
        if(focus){Activate();SetForegroundWindow(Handle);}
    }
    void DisposeTrayBackground(){
        trayHidden=false;
        if(trayBackgroundIcon!=null){
            trayBackgroundIcon.Visible=false;
            trayBackgroundIcon.Dispose();
            trayBackgroundIcon=null;
        }
        if(trayBackgroundMenu!=null){trayBackgroundMenu.Dispose();trayBackgroundMenu=null;}
        if(trayBackgroundImage!=null){trayBackgroundImage.Dispose();trayBackgroundImage=null;}
    }
}
