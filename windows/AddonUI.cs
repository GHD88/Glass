using System;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.Web.WebView2.WinForms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    readonly HashSet<string> installedStoreIds=new HashSet<string>();
    void UpdateStoreOffer(Page site){
        var view=site.view;
        if(incognito||view.IsDisposed||view.CoreWebView2==null)return;
        var id=storePage.Match(view.CoreWebView2.Source??"").Groups[1].Value;
        var b=view.Controls["glassStoreOffer"] as Button;
        if(id==""){if(b!=null)b.Visible=false;return;}
        if(b==null){
            b=new Button{Name="glassStoreOffer",FlatStyle=FlatStyle.Flat,Width=236,Height=44,
                BackColor=Color.FromArgb(95,49,207),ForeColor=Color.White,Cursor=Cursors.Hand,
                Font=new Font("Segoe UI",10,FontStyle.Bold),Anchor=AnchorStyles.Bottom|AnchorStyles.Right};
            b.FlatAppearance.BorderSize=0;
            view.Controls.Add(b);
            b.Click+=delegate{
                if(b.Tag as string==storePage.Match(view.CoreWebView2.Source).Groups[1].Value)StoreInstall(site);
            };
        }
        b.Tag=id;b.Location=new Point(Math.Max(0,view.Width-b.Width-28),Math.Max(0,view.Height-72));
        b.Visible=true;b.BringToFront();
        b.Enabled=!storeBusy&&!installedStoreIds.Contains(id);
        b.Text=storeBusy?"Загрузка и проверка…":installedStoreIds.Contains(id)?"Добавлено в Glass":"Установить в Glass";
    }
    Form addonWindow;
    async void FitAddon(Form window,WebView2 view){
        try{
            for(int i=0;i<3;i++){
                await System.Threading.Tasks.Task.Delay(i==0?80:420);
                if(window.IsDisposed||view.IsDisposed||window!=addonWindow)return;
                var core=view.CoreWebView2;
                if(!core.Source.StartsWith("chrome-extension://",StringComparison.Ordinal))return;
                var result=await core.ExecuteScriptAsync(@"(()=>{
                    const body=document.body, rects=[...body.children].map(c=>c.getBoundingClientRect()).filter(r=>r.height>0);
                    const bottom=rects.reduce((n,r)=>Math.max(n,r.bottom),0);
                    return [Math.ceil(Math.max(body.scrollWidth,document.documentElement.scrollWidth)),
                        Math.ceil(Math.max(bottom,body.getBoundingClientRect().height,body.scrollHeight))];
                })()");
                if(window.IsDisposed||view.IsDisposed||window!=addonWindow)return;
                int[] size=json.Deserialize<int[]>(result);
                if(size==null||size.Length!=2)continue;
                var area=Screen.FromControl(Frame).WorkingArea;
                double scale;
                using(var graphics=view.CreateGraphics())scale=graphics.DpiX/96.0*view.ZoomFactor;
                int right=window.Right;
                int width=Math.Min(area.Width-40,(int)(Math.Min(800,Math.Max(320,size[0]))*scale));
                int height=Math.Min(area.Height-70,(int)(Math.Min(650,Math.Max(150,size[1]+4))*scale));
                window.ClientSize=new Size(width,height);
                window.Location=new Point(Math.Max(area.Left,Math.Min(right,area.Right)-window.Width),
                    Math.Max(area.Top,Math.Min(window.Top,area.Bottom-window.Height)));
            }
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e);}
    }
    async void LaunchAddon(string id){
        if(!System.Text.RegularExpressions.Regex.IsMatch(id,"^[a-p]{32}$"))return;
        if(addonWindow!=null&&!addonWindow.IsDisposed){
            bool same=Equals(addonWindow.Tag,id);
            addonWindow.Close();if(same)return;
        }
        var win=new Form{StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,Text="Glass",Tag=id,
            FormBorderStyle=FormBorderStyle.SizableToolWindow,ClientSize=new Size(398,160)};
        addonWindow=win;
        var v=new WebView2{Dock=DockStyle.Fill};
        win.Controls.Add(v);
        var bounds=Screen.FromControl(Frame).WorkingArea;
        win.Location=new Point(Math.Max(bounds.Left,Math.Min(Frame.Right-445,bounds.Right-win.Width)),Math.Max(bounds.Top,Math.Min(Frame.Top+86,bounds.Bottom-win.Height)));
        win.Show(Frame);
        try{
            await InitializeView(v,await content);
            if(win.IsDisposed)return;
            var c=v.CoreWebView2;
            var ext=(await c.Profile.GetBrowserExtensionsAsync()).FirstOrDefault(x=>x.Id==id&&x.IsEnabled);
            if(win.IsDisposed)return;
            if(ext==null||!File.Exists(Marker(c.Profile,id)))throw new InvalidDataException();
            win.Text=ext.Name;
            var key=StoreKey(c.Profile,id);
            var folder=key==""?File.ReadAllText(Marker(c.Profile,id)):Path.Combine(StoreRoot(c.Profile),key);
            if(!Path.IsPathRooted(folder))throw new InvalidDataException();
            var manifest=json.Deserialize<Args>(File.ReadAllText(Path.Combine(folder,"manifest.json")));
            string path="";
            foreach(var pair in new[]{"action/default_popup","browser_action/default_popup","options_ui/page"}){
                string[] parts=pair.Split('/');
                if(!manifest.ContainsKey(parts[0]))continue;
                var section=manifest[parts[0]] as Args;
                if(section!=null&&section.ContainsKey(parts[1]))path=Convert.ToString(section[parts[1]]);
                if(path!="")break;
            }
            if(path==""&&manifest.ContainsKey("options_page"))path=Convert.ToString(manifest["options_page"]);
            if(String.IsNullOrWhiteSpace(path))throw new InvalidDataException();
            string origin="chrome-extension://"+id+"/";
            c.Settings.IsWebMessageEnabled=false;
            c.NavigationStarting+=(s,e)=>{if(!e.Uri.StartsWith(origin,StringComparison.Ordinal)){e.Cancel=true;if(IsWeb(e.Uri))Send("popup",new{uri=e.Uri});}};
            c.NewWindowRequested+=(s,e)=>{e.Handled=true;if(e.IsUserInitiated&&IsWeb(e.Uri))Send("popup",new{uri=e.Uri});};
            c.PermissionRequested+=(s,e)=>e.State=Microsoft.Web.WebView2.Core.CoreWebView2PermissionState.Deny;
            c.NavigationCompleted+=(s,e)=>{if(!win.IsDisposed&&!e.IsSuccess&&e.WebErrorStatus!=Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.OperationCanceled){win.Close();Note("WebView2 не открыл окно расширения.");}};
            c.NavigationCompleted+=(s,e)=>{if(e.IsSuccess&&!win.IsDisposed)FitAddon(win,v);};
            c.Navigate(origin+path.TrimStart('/'));
            win.Deactivate+=delegate{if(!win.IsDisposed)win.Close();};
        }catch(Exception){if(!win.IsDisposed){win.Close();Note("У расширения нет доступного окна или страницы настроек.");}}
    }
}
