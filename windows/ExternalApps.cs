using System;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass{
    sealed class ExternalAppRequest{
        public string id,raw,sourceUrl,scheme,origin,app;
        public CoreWebView2 source;
        public Page page;
        public ulong navigation;
        public DateTime expires;
    }
    ExternalAppRequest externalAppRequest;
    Timer externalAppTimeout;
    static readonly System.Collections.Generic.HashSet<string> deniedExternalSchemes=
        new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase){
            "http","https","file","data","blob","javascript","vbscript","about","chrome","chrome-extension","edge","edge-extension","microsoft-edge","msedge",
            "shell","cmd","powershell","ms-settings","ms-msdt","ms-appinstaller","ms-officecmd","search","search-ms","ms-search","intent",
            "ms-windows-store","ms-actioncenter","ms-quick-assist","ms-get-started","ms-device-enrollment","ms-screenclip","ms-screensketch"
        };
    static bool AppUri(string raw,out Uri uri){
        uri=null;
        if(String.IsNullOrEmpty(raw)||raw.Length>8192||raw.Any(c=>Char.IsControl(c)||c=='\u007f'||c=='\u202e'||c=='\u202d'||c=='\u202c'||c=='\u202b'||c=='\u202a'||c>='\u2066'&&c<='\u2069'))return false;
        if(!Uri.TryCreate(raw,UriKind.Absolute,out uri)||deniedExternalSchemes.Contains(uri.Scheme))return false;
        if(uri.Scheme.Length>48||!Char.IsLetter(uri.Scheme[0])||uri.Scheme.StartsWith("ms-",StringComparison.OrdinalIgnoreCase))return false;
        for(int i=0;i+2<raw.Length;i++)if(raw[i]=='%'){
            int n;
            if(Int32.TryParse(raw.Substring(i+1,2),System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out n)&&(n<32||n==127))return false;
        }
        return true;
    }
    static bool RegisteredAppScheme(string scheme){
        try{
            using(var key=Registry.ClassesRoot.OpenSubKey(scheme,false))
                return key!=null&&key.GetValueNames().Any(n=>String.Equals(n,"URL Protocol",StringComparison.OrdinalIgnoreCase));
        }catch{return false;}
    }
    static string ExternalAppName(string scheme){
        switch(scheme){
            case "claude":return "Claude";case "tg":return "Telegram";case "discord":return "Discord";case "steam":return "Steam";
            case "spotify":return "Spotify";case "slack":return "Slack";case "zoommtg":return "Zoom";
            case "msteams":return "Microsoft Teams";case "mailto":return "Почта";case "whatsapp":return "WhatsApp";
            case "notion":return "Notion";case "obsidian":return "Obsidian";case "vscode":return "Visual Studio Code";
            default:return "Приложение";
        }
    }
    static string ExternalWebOrigin(string raw){
        Uri u;
        if(!IsWeb(raw)||!Uri.TryCreate(raw,UriKind.Absolute,out u))return "";
        return u.Scheme+"://"+u.IdnHost.ToLowerInvariant()+":"+u.Port;
    }
    Page ExternalAppOwner(CoreWebView2 source){
        if(source==null)return null;
        return pages.Values.FirstOrDefault(p=>p.loaded&&p.view!=null&&!p.view.IsDisposed&&ReferenceEquals(p.view.CoreWebView2,source));
    }
    bool ExternalAppPageAllowed(Page p,CoreWebView2 source){
        Page live;
        return p!=null&&pages.TryGetValue(p.id,out live)&&ReferenceEquals(live,p)&&p.view!=null&&!p.view.IsDisposed&&
            ReferenceEquals(p.view.CoreWebView2,source)&&p.committed&&p.documentNavigation==p.navigation&&p.domainWarning==null&&foreground.Contains(p.id);
    }
    bool ExternalAppStillValid(ExternalAppRequest request){
        try{return request!=null&&DateTime.UtcNow<=request.expires&&!IsDisposed&&!Disposing&&ready&&shellPresented&&!shellFailed&&ModeActive&&!FrameIconic()&&
            !Frame.profileBlocked&&!Frame.profilePromptOpen&&request.source!=null&&ExternalAppPageAllowed(request.page,request.source)&&
            request.page.navigation==request.navigation&&request.source.Source==request.sourceUrl;}
        catch(Exception){return false;}
    }
    void CancelExternalApp(bool notify){
        var request=externalAppRequest;externalAppRequest=null;
        if(externalAppTimeout!=null){externalAppTimeout.Stop();externalAppTimeout.Dispose();externalAppTimeout=null;}
        if(notify&&request!=null)Send("externalAppExpired",new{request=request.id});
    }
    void InvalidateExternalAppSource(CoreWebView2 source){
        if(externalAppRequest!=null&&ReferenceEquals(externalAppRequest.source,source))CancelExternalApp(true);
    }
    void CheckExternalAppSource(CoreWebView2 source){
        var request=externalAppRequest;
        if(request!=null&&request.source==source){try{if(source.Source!=request.sourceUrl)CancelExternalApp(true);}catch{CancelExternalApp(true);}}
    }
    void QueueExternalApp(string raw,string origin,bool userInitiated,bool registeredByEngine,CoreWebView2 content=null){
        Uri uri,source;
#if TEST
        if(testExternalApp)Log("External request: gesture="+userInitiated+" pending="+(externalAppRequest!=null)+" private="+incognito+" ready="+ready+" presented="+shellPresented+" active="+ModeActive+" iconic="+FrameIconic());
#endif
        if(!userInitiated||externalAppRequest!=null||content==null||!AppUri(raw,out uri)||
           !Uri.TryCreate(origin,UriKind.Absolute,out source)||(source.Scheme!="https"&&source.Scheme!="http"))return;
        bool registered=registeredByEngine||RegisteredAppScheme(uri.Scheme);
#if TEST
        if(testExternalApp&&uri.Scheme=="claude")registered=true;
#endif
        if(!registered){Note("Windows не нашла приложение для ссылки "+uri.Scheme+":");return;}
        string sourceUrl;Page page;
        try{
            sourceUrl=content.Source;page=ExternalAppOwner(content);
            string topOrigin=ExternalWebOrigin(sourceUrl);
            if(topOrigin==""||ExternalWebOrigin(origin)!=topOrigin||!ExternalAppPageAllowed(page,content))return;
        }catch{return;}
        var request=new ExternalAppRequest{id=Guid.NewGuid().ToString("N"),raw=raw,source=content,sourceUrl=sourceUrl,page=page,navigation=page.navigation,scheme=uri.Scheme,
            origin=source.IdnHost+(source.IsDefaultPort?"":":"+source.Port),app=ExternalAppName(uri.Scheme),expires=DateTime.UtcNow.AddSeconds(60)};
        externalAppRequest=request;
        try{
            BeginInvoke(new Action(()=>{
                if(externalAppRequest!=request)return;
                if(!ExternalAppStillValid(request)){
#if TEST
                    if(testExternalApp)Log("External request no longer valid: ready="+ready+" presented="+shellPresented+" active="+ModeActive+" iconic="+FrameIconic()+" sameSource="+(request.source.Source==request.sourceUrl));
#endif
                    CancelExternalApp(false);return;}
                externalAppTimeout=new Timer{Interval=60000};
                externalAppTimeout.Tick+=delegate{CancelExternalApp(true);};externalAppTimeout.Start();
#if TEST
                if(testExternalApp)testExternalAppPrompts++;
#endif
                // The raw URI, query and fragment stay native. Only a random
                // request identifier, scheme, app label and source host enter
                // the trusted shell UI. Content WebMessages remain disabled.
                Send("externalAppConfirm",new{request=request.id,origin=request.origin,scheme=request.scheme,app=request.app});
            }));
        }catch{CancelExternalApp(false);}
    }
    void CompleteExternalApp(Args args){
        var request=externalAppRequest;
        if(request==null||!args.ContainsKey("request")||!(args["request"] is string)||!String.Equals((string)args["request"],request.id,StringComparison.Ordinal))return;
        bool allow=args.ContainsKey("allow")&&args["allow"] is bool&&(bool)args["allow"];
        bool valid=ExternalAppStillValid(request);
        CancelExternalApp(false); // consume before executing; never replay.
        if(!allow||!valid)return;
        try{
#if TEST
            if(testExternalApp){testExternalAppLaunches++;return;}
#endif
            Process.Start(new ProcessStartInfo(request.raw){UseShellExecute=true,Verb="open"});
        }catch(Exception){Note("Не удалось открыть приложение. Проверьте, что оно установлено.");}
    }
}
