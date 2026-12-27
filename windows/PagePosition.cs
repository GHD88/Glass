using System;
using System.Globalization;
using Microsoft.Web.WebView2.Core;
using Args = System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass {
    async void CaptureOrdinaryPagePosition(Page p,Args a) {
        try {
            if(incognito||p==null||p.id<=0||!p.loaded||p.loading||p.provisionalPopup||p.view.IsDisposed)return;
            var c=p.view.CoreWebView2; string uri=Convert.ToString(a["uri"]);
            if(!IsWeb(uri)||c.Source!=uri)return;
            ulong nav=p.navigation;
            var value=await c.ExecuteScriptAsync("Math.max(0,Math.round(window.scrollY||0))");
            double y;
            if(!Double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out y)||y<0||y>50000000)return;
            if(p.view.IsDisposed||p.navigation!=nav||c.Source!=uri)return;
            Send("pagePositionSaved",new{tabId=p.id,uri,y});
        }catch(Exception){}
    }
    async void ApplyOrdinaryPagePosition(Page p,Args a) {
        try {
            if(incognito||p==null||p.id<=0||!p.loaded||p.loading||p.provisionalPopup||p.view.IsDisposed)return;
            var c=p.view.CoreWebView2; string uri=Convert.ToString(a["uri"]);int y=Number(a,"y");
            if(!IsWeb(uri)||c.Source!=uri||y<0||y>50000000)return;
            // Do not override restored browser navigation state or a user's own scrolling.
            await c.ExecuteScriptAsync("(()=>{if(Math.abs(window.scrollY||0)<4)window.scrollTo(0,"+y.ToString(CultureInfo.InvariantCulture)+");})()");
        }catch(Exception){}
    }
}
