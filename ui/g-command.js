
'use strict';
const glassCommand=(()=>{
    function actions(){
        return [
            ...arcCustom.actions(),
            ['gNotes','pencil','Заметки','','','блокнот текст записать черновик'],
            ['bumperOpen','sparkles',glassBumper.name(),'','','помощник гоша агент чат текст перевод пересказ OCR модели'],
            ['arcAI','sparkles','Glass AI · Инструменты','','','резюме умное имя OCR картинка субтитры история модели'],
            ['gNoise','volume-2','Найти, что шумит','','','звук музыка аудио вкладки'],
            ['gDuplicates','copy','Закрыть дубликаты','','','копии повтор вкладки одинаковые'],
            ['gScreenshot','camera','Быстрый скриншот','','','снимок фото захват обрезка'],
            ['gFullShot','camera','Снимок всей страницы','','','полный длинный скриншот'],
            ['gMediaCenter','volume-2','Медиацентр','','','музыка видео звук воспроизведение'],
            ['gVideoTranslate','languages','Перевод видео','','','озвучка субтитры перевод дубляж расшифровка видео'],
            ['gPiP','monitor','Картинка в картинке','','','видео поверх окон'],
            ['gPdfViewer','file','PDF и заметки','','','чтение просмотр аннотации выделения документа'],
            ...(incognito?[]:[['gSendDevice','external-link','На другое устройство','','','отправить ссылку синхронизация']]),
            ...(incognito?[]:[
                ['gProfile','user-round','Профиль','','Настройки профиля','аккаунт аватар пароли'],
                ['gServices','layers','Сервисы','','','аккаунты google яндекс apple microsoft github notion dropbox telegram spotify почта файлы облако календарь'],
                ['arcCustomize','panels-top-left','Оформление окна','','','arctic arc дизайн компоновка панель инструментов боковая сторона'],
                ['gSearchHistory','history','История поиска','','','запросы посещения'],
                ['gTour','book-open-text','Экскурсия по Glass','','','обучение подсказки помощь обзор']
            ])
        ];
    }
    function search(q){
        const matched=[];
        for(const [name,icon,tags] of (incognito?configPages.slice(0,6):configPages))
            if(wordsMatch(name+' '+tags,q))matched.push(['gSetting',icon,'Настройки · '+name,name]);
        for(const [id,t] of tabs){
            const title=t.home?'Новая вкладка':t.config?'Настройки':t.title||t.uri;
            if(wordsMatch(title+' '+(web(t.uri)?domain(t.uri):''),q))matched.push(['gOpenTab',t.home?'house':'globe',title,id,'Вкладка']);
            if(matched.length>=20)break;
        }
        if(!incognito&&typeof bookmarkLinks!=='undefined'){
            for(let i=0;i<bookmarkLinks.length&&matched.length<24;i++){
                const v=bookmarkLinks[i];
                if(web(v.uri)&&wordsMatch((v.title||'')+' '+domain(v.uri),q))
                    matched.push(['gOpenBookmark','bookmark',v.title||domain(v.uri),encodeURIComponent(v.uri),'Закладка']);
            }
        }
        return matched;
    }
    function render(items){
        return items.map(([name,icon,label,arg='',detail=''])=>{
            // The sixth field is a search index, never a visual description.
            const tooltip=(name==='gProfile'|| /^(?:Ctrl[+,]|Alt\+|Shift\+|F\d{1,2}$)/.test(detail))?detail:'';
            return `<button type="button" class="row glassGRow" data-act="${h(name)}" data-arg="${h(arg)}"${tooltip?' data-glass-tooltip="'+h(tooltip)+'"':''}>${ico(icon)}<span class="glassGTitle">${h(label)}</span></button>`;
        }).join('');
    }
    const wheelWired=new WeakSet();
    function attachWheel(panel){
        if(!panel||wheelWired.has(panel))return;
        wheelWired.add(panel);
        panel.addEventListener('wheel',e=>{
            if(!panel.classList.contains('gMenu')||e.ctrlKey||!e.deltaY||Math.abs(e.deltaX)>Math.abs(e.deltaY))return;
            const list=panel.querySelector('#actions');
            if(!list||list.scrollHeight<=list.clientHeight)return;
            // Redirect wheel over the fixed title/search as well as over results, without moving focus.
            const scale=e.deltaMode===1?16:e.deltaMode===2?list.clientHeight:1;
            e.preventDefault();
            list.scrollTop+=e.deltaY*scale;
        },{passive:false});
    }
    function tip(key,anchor){
        if(!incognito&&typeof glassTour!=='undefined'&&anchor)glassTour.tip(key,anchor);
    }
    function action(actName,arg){
        switch(actName){
        case 'gNotes':openGlassNotes();tip('notes',$('glassNotesHead'));break;
        case 'gNoise':
            if(typeof glassTabTools==='undefined'){toast('Инструмент пока недоступен.');break}
            glassTabTools.noise();tip('noise',$('dialog').querySelector('.dialogHead'));break;
        case 'gDuplicates':
            if(typeof glassTabTools==='undefined'){toast('Инструмент пока недоступен.');break}
            glassTabTools.duplicates();tip('duplicates',$('dialog').querySelector('.dialogHead'));break;
        case 'gFullShot':if(typeof glassScreenshot!=='undefined')glassScreenshot.open(true);break;
        case 'gMediaCenter':glassMedia.open();break;
        case 'gVideoTranslate':glassVideo.open();break;
        case 'gPiP':dismiss();act('floatVideo');break;
        case 'gPdfViewer':glassPdf.open();break;
        case 'gSendDevice':if(!incognito)glassCloud.openHandoff();break;
        case 'gScreenshot':
            if(typeof glassScreenshot==='undefined'){toast('Снимок страницы недоступен.');break}
            glassScreenshot.open();break;
        case 'gProfile':if(!incognito)profileSettings();break;
        case 'gServices':if(!incognito&&typeof glassServicesHub!=='undefined')glassServicesHub.open();break;
        case 'gSearchHistory':if(!incognito)library('history',{searchOnly:true});break;
        case 'gTour':if(!incognito&&typeof glassTour!=='undefined')glassTour.replay();break;
        case 'gSetting':
            if(configPages.some((p,i)=>p[0]===arg&&(!incognito||i<6)))openConfig(arg);
            break;
        case 'gOpenTab':
            if(tabs.has(+arg)){dismiss();closeLibrary(false);switchToTab(+arg)}
            break;
        case 'gOpenBookmark':
            if(!incognito)try{const uri=decodeURIComponent(arg);if(web(uri)){dismiss();closeLibrary(false);createNewTab(true,uri)}}catch{}
            break;
        default:return false;
        }
        return true;
    }
    return {action,actions,search,tip,render,attachWheel};
})();

