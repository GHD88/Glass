using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    void RoundFrame(){
        if(modeHost!=null||dwmRoundsFrame||WindowState!=FormWindowState.Normal||FrameIconic()){if(Region!=null)Region=null;return;}
        int d=Math.Min(Math.Min(ClientSize.Width,ClientSize.Height),Math.Max(28,DeviceDpi*28/96));
        if(d<=0)return;
        using(var path=RoundedBox(ClientRectangle,d))Region=new Region(path);
    }
    static GraphicsPath RoundedBox(Rectangle r,int d){
        var path=new GraphicsPath();
        path.AddArc(r.Left,r.Top,d,d,180,90);
        path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
        path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
    string searchColor="";
    void SetSearchTint(Args a){
        string color=Convert.ToString(a["color"]);
        searchColor=System.Text.RegularExpressions.Regex.IsMatch(color,@"^#[0-9a-fA-F]{6}$")?color:"";
        foreach(var p in pages.Values)Tint(p);
    }
    static bool IsResults(string address){
        Uri u;
        if(!Uri.TryCreate(address,UriKind.Absolute,out u)||u.Scheme!="https")return false;
        string host=u.Host.StartsWith("www.")?u.Host.Substring(4):u.Host;
        #if TEST
        if(host=="sample.invalid"&&u.AbsolutePath=="/page.html")return true;
#endif
        if(host=="duckduckgo.com")return u.AbsolutePath=="/"&&u.Query.Contains("q=");
        if(host=="yandex.ru"||host=="ya.ru"||host=="yandex.com")return u.AbsolutePath.TrimEnd('/')=="/search";
        return (host=="google.com"||host=="google.ru"||host=="google.de"||host=="google.co.uk"||host=="google.fr"||host=="google.kz"||host=="bing.com")&&u.AbsolutePath=="/search";
    }
    async void Tint(Page page){
        if(page.id<=0||page.view.IsDisposed||page.view.CoreWebView2==null)return;
        try{
            var core=page.view.CoreWebView2;
            bool apply=IsResults(core.Source)&&searchColor!="";
            if(!apply&&!page.tinted)return;
            page.tinted=apply;
            string css=apply?@"
                @media (forced-colors:none) {
                  /* Both ellipses reach transparency inside their own bounds. */
                  body {
                    background-image:radial-gradient(ellipse min(76vw,930px) 310px at 26% 0,ACCENT30 0%,ACCENT12 46%,transparent 100%),
                      radial-gradient(ellipse min(43vw,720px) 195px at 94% 0,ACCENT19,transparent 100%)!important;
                    background-repeat:no-repeat!important;
                    background-size:100% 315px,100% 200px!important;
                    background-position:top left!important;
                  }
                  :is(.RNNXgb,.b_searchboxForm,.search2__input,form[role=search]:not(:has(.RNNXgb,.b_searchboxForm,.search2__input))){
                    background-image:linear-gradient(112deg,ACCENT27,ACCENT08 58%,ACCENT19)!important;
                    box-shadow:inset 0 0 0 1px ACCENT68,inset 0 1px 0 #ffffff20,0 5px 24px ACCENT19!important;
                    border-radius:26px!important;
                  }
                  :is(.RNNXgb,.b_searchboxForm,.search2__input,form[role=search]:not(:has(.RNNXgb,.b_searchboxForm,.search2__input))):focus-within{
                    box-shadow:inset 0 0 0 1px ACCENTaa,0 0 0 3px ACCENT20,0 6px 26px ACCENT29!important;
                  }
                  .RNNXgb :is(.SDkEP,.fM33ce,.dRYYxd,.BKRPef,.ACRAdd,.XDyW0e,.Tg7LZd),
                  .RNNXgb :is(.dRYYxd,.fM33ce,.SDkEP > :last-child) :is(div,button){
                    background-color:transparent!important;
                    box-shadow:none!important;
                  }
                  :is(input[name=q],textarea[name=q],input[name=text],input[type=search]){caret-color:ACCENT!important}
                  :is(#search a h3,#b_results h2 a,.OrganicTitle-Link,[data-testid=result-title-a]){
                    -webkit-text-fill-color:color-mix(in srgb,currentColor 80%,ACCENT)!important;
                    text-decoration-color:ACCENT!important;
                  }
                  :is(#search a:hover h3,#b_results h2 a:hover,.OrganicTitle-Link:hover,[data-testid=result-title-a]:hover){
                    -webkit-text-fill-color:color-mix(in srgb,currentColor 68%,ACCENT)!important;
                  }
                  :is(#search a:hover h3,#b_results h2 a:hover,.OrganicTitle-Link:hover,[data-testid=result-title-a]:hover){
                    text-decoration:underline solid ACCENT99 2px!important;text-underline-offset:4px;
                  }
                  :is(#search a,#b_results h2 a,.OrganicTitle-Link,[data-testid=result-title-a]):focus-visible{
                    outline:2px solid ACCENT!important;outline-offset:4px;border-radius:4px;
                  }
                  :is(#search a h3,#b_results h2 a,.OrganicTitle-Link,[data-testid=result-title-a])::selection{
                    background-color:ACCENT45;
                  }
                  :is(#hdtb,#b_header,nav[aria-label]) [aria-current=page]{box-shadow:inset 0 -2px ACCENT!important}
                  @media(prefers-reduced-motion:no-preference){:is(.RNNXgb,.b_searchboxForm,.search2__input,form[role=search]){
                    transition:box-shadow .18s ease,background-color .2s ease!important}}
                }".Replace("ACCENT",searchColor):"";
            await core.ExecuteScriptAsync(@"(()=>{const id='glass-search-style',old=document.getElementById(id);
                const css="+json.Serialize(css)+@";
                if(!css){old?.remove();return}
                if(!document.body||!document.head)return;
                // DOMContentLoaded and NavigationCompleted can both tint one
                // document. Preserve an unchanged stylesheet instead of
                // forcing a redundant style/layout/paint on the result page.
                if(old?.tagName==='STYLE'&&old.parentNode===document.head){
                    if(old.textContent!==css)old.textContent=css;
                    return;
                }
                old?.remove();
                const s=document.createElement('style');s.id=id;
                s.textContent=css;
                document.head.append(s)})()");
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
    }
}
