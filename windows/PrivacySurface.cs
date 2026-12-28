using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Glass {
    // Session-local rules follow the Page object, not the numerical tab ID.
    // No sync, profile writes, system flags, network calls or fingerprint spoofing.
    sealed class PrivacySurfaceRule {
        public PrivacySurfaceRule(){}
        internal string activeRestrictedOrigin;
        internal readonly HashSet<string> origins=new HashSet<string>(StringComparer.Ordinal);
    }
    readonly ConditionalWeakTable<Page,PrivacySurfaceRule> privacySurfaceRules=new ConditionalWeakTable<Page,PrivacySurfaceRule>();
    static string PrivacySurfaceOrigin(string source){
        Uri u;
        if(!Uri.TryCreate(source,UriKind.Absolute,out u)||!u.IsAbsoluteUri||
            (u.Scheme!="http"&&u.Scheme!="https")||String.IsNullOrEmpty(u.Host)||
            !String.IsNullOrEmpty(u.UserInfo))return null;
        return u.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
    }
    bool PrivacySurfaceRestricted(Page p,string source){
        string origin=PrivacySurfaceOrigin(source);
        PrivacySurfaceRule rule;
        return p!=null&&origin!=null&&privacySurfaceRules.TryGetValue(p,out rule)&&rule.origins.Contains(origin);
    }
    // Called after navigation is accepted, including redirects. WebView2
    // documents capture IsScriptEnabled at the start of top-level navigation.
    bool ApplyPrivacySurface(Page p,CoreWebView2 core,string uri){
        bool enabled=!PrivacySurfaceRestricted(p,uri);
        try{
            if(core.Settings.IsScriptEnabled!=enabled)core.Settings.IsScriptEnabled=enabled;
            if(core.Settings.IsScriptEnabled==enabled){
                PrivacySurfaceRule state;
                if(privacySurfaceRules.TryGetValue(p,out state))state.activeRestrictedOrigin=enabled?null:PrivacySurfaceOrigin(uri);
                return true;
            }
        }catch{}
        // Never knowingly navigate with the opposite of the selected rule.
        Note("Не удалось изменить режим JavaScript. Переход отменён.");
        return false;
    }
    bool PrivacySurfaceCurrent(Page p,CoreWebView2 core,string origin,ulong navigation){
        Page live;
        try{
            return p!=null&&p.id>0&&p.loaded&&!p.loading&&p.committed&&!p.provisionalPopup&&
                !p.downloadNavigationKnown&&!p.domainCancelled&&p.domainWarning==null&&
                ModeActive&&!resetting&&!Frame.profileBlocked&&!Frame.profilePromptOpen&&!FrameIconic()&&
                pages.TryGetValue(p.id,out live)&&object.ReferenceEquals(live,p)&&p.navigation==navigation&&
                p.view!=null&&!p.view.IsDisposed&&p.view.CoreWebView2==core&&p.view.Visible&&layout.ContainsKey(p.id)&&
                origin!=null&&origin==PrivacySurfaceOrigin(core.Source)&&origin==PrivacySurfaceOrigin(p.committedUri);
        }catch{return false;}
    }
    bool PrivacySurfaceSet(Page p,CoreWebView2 core,string origin,ulong navigation,bool restrict){
        if(!PrivacySurfaceCurrent(p,core,origin,navigation))return false;
        var rule=privacySurfaceRules.GetOrCreateValue(p);
        bool previous=rule.origins.Contains(origin);
        if(previous==restrict)return false;
        if(restrict&&rule.origins.Count>=32){Note("Лимит режима: 32 сайта в этой вкладке. Разрешите JavaScript на одном из них.");return false;}
        if(restrict)rule.origins.Add(origin);else rule.origins.Remove(origin);
        try{
            if(ApplyPrivacySurface(p,core,core.Source)){
                core.Reload();
                return true;
            }
        }catch{}
        if(previous)rule.origins.Add(origin);else rule.origins.Remove(origin);
        try{core.Settings.IsScriptEnabled=!previous;rule.activeRestrictedOrigin=previous?origin:null;}catch{}
        Note("Режим JavaScript не изменён.");
        return false;
    }
    #if TEST
    Func<bool> privacySurfaceFixtureConfirm;
    #endif
    void AttachPrivacySurface(Page p,CoreWebView2 core,CoreWebView2Environment env){
        // Registered before the native Glass context renderer. The action is
        // offered only by a real site context menu, not by site JavaScript.
        if(p.id<=0)return;
        // The script preference can leave cross-origin subframes executable.
        // On the optional restricted document, prevent foreign and opaque
        // frame navigations through the native engine event (incl. redirects).
        // Ordinary mode never cancels frames. Do not claim service worker,
        // host injected code or universal anti-fingerprinting coverage.
        core.FrameNavigationStarting+=(s,e)=>{
            PrivacySurfaceRule rule;
            if(privacySurfaceRules.TryGetValue(p,out rule)&&rule.activeRestrictedOrigin!=null&&
                PrivacySurfaceOrigin(e.Uri)!=rule.activeRestrictedOrigin)e.Cancel=true;
        };
        core.ContextMenuRequested+=(s,e)=>{
            if(e.Handled||e.ContextMenuTarget.Kind!=CoreWebView2ContextMenuTargetKind.Page)return;
            var origin=PrivacySurfaceOrigin(core.Source);
            ulong nav=p.navigation;
            if(!PrivacySurfaceCurrent(p,core,origin,nav))return;
            bool restricted=PrivacySurfaceRestricted(p,core.Source);
            var menu=env.CreateContextMenuItem(restricted?"Разрешить скрипты и встраивания":"Без JavaScript и сторонних встраиваний",null,CoreWebView2ContextMenuItemKind.Command);
            menu.CustomItemSelected+=delegate{
                // Native menu deferral/close must complete before opening the dialog.
                try{BeginInvoke(new Action(()=>{
                    if(!PrivacySurfaceCurrent(p,core,origin,nav)||PrivacySurfaceRestricted(p,core.Source)!=restricted)return;
                    string question=restricted?
                        "Вернуть обычную работу скриптов и сторонних встраиваний этого сайта в текущей вкладке и перезагрузить страницу?":
                        "Отключить JavaScript и загрузку сторонних встраиваний для этого сайта в текущей вкладке и перезагрузить страницу?\n\n"+
                        "Glass ограничит скрипты основной страницы и навигацию вложенных страниц на другие сайты. Вход, видео, виджеты и интерактивные функции могут не работать. "+
                        "HTTP-запросы, куки и другие способы отслеживания остаются возможными. Это не полная защита от отпечатков или блокировка WebRTC.\n\n"+
                        "Вернуть обычную работу можно в этом же меню. При закрытии вкладки правило исчезает.";
                    bool consent;
#if TEST
                    if(privacySurfaceFixtureConfirm!=null)consent=privacySurfaceFixtureConfirm();
                    else
#endif
                    consent=MessageBox.Show(this,question,"Glass · JavaScript",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                    if(!consent)return;
                    PrivacySurfaceSet(p,core,origin,nav,!restricted);
                }));}catch{}
            };
            e.MenuItems.Add(menu);
        };
    }
}
