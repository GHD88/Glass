using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    bool saveForms,saveLogins;
    readonly HashSet<string> denied=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> passwordExceptions=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    void FormOptions(CoreWebView2 core,string uri=null){
        core.Settings.IsGeneralAutofillEnabled=!incognito&&saveForms;
        core.Settings.IsPasswordAutosaveEnabled=!incognito&&saveLogins&&!passwordExceptions.Contains(SiteHost(uri??core.Source));
    }
    void ComfortOptions(Args a){
        saveForms=!incognito&&a.ContainsKey("forms")&&Convert.ToBoolean(a["forms"]);
        saveLogins=!incognito&&a.ContainsKey("logins")&&Convert.ToBoolean(a["logins"]);
        passwordExceptions.Clear();
        if(a.ContainsKey("noPasswords"))foreach(string value in (System.Collections.ArrayList)a["noPasswords"])passwordExceptions.Add(value);
        foreach(var p in pages.Values)if(p.loaded&&!p.view.IsDisposed)FormOptions(p.view.CoreWebView2);
        denied.Clear();
        if(a.ContainsKey("denied"))foreach(string value in (System.Collections.ArrayList)a["denied"])denied.Add(value);
        decisions.Clear();
    }
    async void ClearForms(bool passwords){
        if(incognito)return;
        using(var view=MakeView(false)){
            try{
                await InitializeView(view,await content);
                await view.CoreWebView2.Profile.ClearBrowsingDataAsync(passwords?
                    CoreWebView2BrowsingDataKinds.PasswordAutosave:CoreWebView2BrowsingDataKinds.GeneralAutofill);
                Note(passwords?"Сохранённые пароли удалены":"Данные автозаполнения удалены");
            }catch(Exception){Note("WebView2 не удалось удалить данные");}
        }
    }
    const string ArticleScript=@"(()=>{
        const blocks=[...document.querySelectorAll('article,main,[role=main]')].slice(0,40);
        let source=null,score=0;
        for(const el of blocks){
            if(!el.getClientRects().length)continue;
            const size=[...el.querySelectorAll('p')].reduce((n,p)=>n+p.textContent.length,0);
            const weight=(size||el.innerText.length)*(el.matches('article')?1.4:1);
            if(weight>score){source=el;score=weight}
        }
        source=source||document.body;
        if(!source)return '';
        let content='';
        for(const el of source.querySelectorAll('p,h1,h2,h3,h4,li,blockquote,pre,figcaption')){
            if(el.closest('nav,aside,footer,form,[hidden],[aria-hidden=true]')||el.querySelector('p,li,pre')||!el.getClientRects().length)continue;
            const s=el.innerText.trim();
            if(s)content+=s+'\n\n';
            if(content.length>250000)break;
        }
        return (content.trim()||source.innerText.trim()).slice(0,250001)
    })()";
    const string VideoScript=@"(()=>{
        if(document.pictureInPictureElement){document.exitPictureInPicture().catch(()=>{});return 'closed'}
        const list=[...document.querySelectorAll('video')].filter(v=>!v.disablePictureInPicture&&v.readyState>0&&v.videoWidth);
        if(!list.length)return 'missing';
        const score=v=>(v.paused?0:1e9)+v.clientWidth*v.clientHeight;
        const v=list.sort((a,b)=>score(b)-score(a))[0];
        if(!document.pictureInPictureEnabled||!v.requestPictureInPicture)return 'unsupported';
        const old=document.querySelector('[data-glass-pip-093]');
        if(old)old.remove();
        const panel=document.createElement('div');
        panel.setAttribute('data-glass-pip-093','1');
        panel.style.cssText='position:fixed;top:18px;right:18px;z-index:2147483647';
        const root=panel.attachShadow({mode:'closed'});
        const open=document.createElement('button'),close=document.createElement('button');
        open.textContent='Открыть видео поверх окон';close.textContent='×';close.title='Закрыть';
        root.innerHTML='<style>button{cursor:pointer;background:#28193e;color:white;font:15px Segoe UI;padding:12px;border:1px solid #bc96ff;border-radius:16px;box-shadow:0 6px 24px #0005}button:hover{background:#542a83}</style>';
        root.append(open,close);
        document.documentElement.append(panel);
        close.onclick=()=>panel.remove();
        open.onclick=async()=>{try{await v.requestPictureInPicture();panel.remove()}catch{open.textContent='Недоступно. Запустите видео и повторите'}};
        open.focus({preventScroll:true});setTimeout(()=>panel.remove(),30000);
        return 'ready'
    })()";
    async void FloatVideo(Page p){
        if(p==null||p.id<=0||!p.loaded||p.loading)return;
        try{
            var core=p.view.CoreWebView2;
            var navigation=p.navigation;
            var result=await core.ExecuteScriptAsync(VideoScript);
            if(p.navigation!=navigation)return;
            if(result=="\"ready\"")p.checkVideo=true;
            else if(result=="\"closed\"")p.checkVideo=false;
            else Note(result=="\"missing\""?"Запустите видео на самой странице. Вложенные плееры не поддерживаются.":"Плеер или движок не поддерживает это действие.");
        }catch(Exception){Note("Не удалось открыть видео");}
    }
}
