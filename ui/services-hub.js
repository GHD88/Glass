(() => {
'use strict';
const catalog = [
 {id:'google',name:'Google',mark:'G',tone:'#75a8ff',description:'Документы, файлы, расписание и почта',services:[['docs','Документы','https://docs.google.com/','Создавайте и редактируйте документы'],['drive','Диск','https://drive.google.com/','Открывайте свои файлы'],['calendar','Календарь','https://calendar.google.com/','Просматривайте расписание'],['mail','Gmail','https://mail.google.com/','Открывайте почту']]},
 {id:'yandex',name:'Яндекс',mark:'Я',tone:'#ff8174',description:'Российские сервисы для работы и жизни',services:[['disk','Диск','https://disk.yandex.ru/','Открывайте свои файлы'],['calendar','Календарь','https://calendar.yandex.ru/','Просматривайте расписание'],['mail','Почта','https://mail.yandex.ru/','Открывайте почту'],['maps','Карты','https://yandex.ru/maps/','Стройте маршруты']]},
 {id:'apple',name:'Apple',mark:'A',tone:'#e0d9eb',description:'Ваши приложения iCloud через веб',services:[['drive','iCloud Drive','https://www.icloud.com/iclouddrive/','Открывайте свои файлы'],['notes','Заметки','https://www.icloud.com/notes/','Работайте с заметками'],['calendar','Календарь','https://www.icloud.com/calendar/','Просматривайте расписание'],['photos','Фото','https://www.icloud.com/photos/','Открывайте медиатеку']]},
 {id:'microsoft',name:'Microsoft',mark:'M',tone:'#83b9fc',description:'Office, файлы и почта',services:[['word','Word','https://word.cloud.microsoft/','Документы'],['excel','Excel','https://excel.cloud.microsoft/','Таблицы'],['onedrive','OneDrive','https://onedrive.live.com/','Файлы'],['outlook','Outlook','https://outlook.live.com/','Почта и календарь']]},
 {id:'github',name:'GitHub',mark:'G',tone:'#d6ccef',description:'Работа над кодом',services:[['repositories','Репозитории','https://github.com/','Проекты и код'],['issues','Issues','https://github.com/issues','Задачи'],['pulls','Pull requests','https://github.com/pulls','Изменения'],['notifications','Уведомления','https://github.com/notifications','Обновления проектов']]}
];
const node=(tag,cls,content)=>{const e=document.createElement(tag);if(cls)e.className=cls;if(content!==undefined)e.textContent=content;return e};
function mount(root,bridge){
 if(!root || !bridge || (bridge.privateMode===true)) return false;
 let focused='all'; root.replaceChildren();root.classList.add('glassServicesHub');
 const header=node('header','gsHeader');header.append(node('span','gsEyebrow','GLASS / СЕРВИСЫ'),node('h2','', 'Всё под рукой'),node('p','','Открывайте любимые веб-сервисы и закрепляйте их на главной. Подключение аккаунта и доступ к данным настраиваются отдельно.'));root.append(header);
 const switcher=node('nav','gsSwitcher');switcher.setAttribute('aria-label','Выбор сервисов');root.append(switcher);
 const cards=node('div','gsCards'), status=node('p','gsStatus');status.setAttribute('role','status');root.append(cards,status);
 const note=node('p','gsNote','Открытие сайта не привязывает аккаунт к Glass. Панель не читает почту, файлы, календарь и пароли. Доступ к данным будет отдельным, добровольным разрешением.');root.append(note);
 function render(){
  switcher.replaceChildren();for(const [id,title] of [['all','Все'],...catalog.map(p=>[p.id,p.name])]){
   const b=node('button','gsSwitch',title);b.type='button';b.setAttribute('aria-pressed',String(focused===id));b.onclick=()=>{focused=id;render();[...switcher.children].find(i=>i.textContent===title)?.focus()};switcher.append(b);
  }
  cards.replaceChildren();const connected=new Set((bridge.connectedProviders?.()||[]).filter(id=>catalog.some(p=>p.id===id)));const providers=focused==='all'?[...catalog].sort((a,b)=>Number(connected.has(b.id))-Number(connected.has(a.id))):catalog.filter(p=>p.id===focused);
  for(const p of providers){
   const card=node('section','gsProvider');card.style.setProperty('--provider-tone',p.tone);const title=node('div','gsProviderHead');const mark=node('span','gsMark',p.mark);mark.setAttribute('aria-hidden','true');const text=node('div','');text.append(node('h3','',p.name),node('p','',p.description));title.append(mark,text);card.append(title);
   const auth=node('p','gsComing',connected.has(p.id)?'Подключённый аккаунт · сервисы доступны как ссылки':(bridge.canSignIn?.(p.id)===true?'Можно войти через '+p.name:'Вход через '+p.name+': пока недоступен'));card.append(auth);if(!connected.has(p.id)&&bridge.canConnect?.(p.id)===true&&typeof bridge.connect==='function'){const connect=node('button','gsConnect',bridge.signInMode===true?'Войти через '+p.name:'Подключить аккаунт');connect.type='button';connect.onclick=()=>bridge.connect(p.id);card.append(connect);}
   const list=node('div','gsServiceList');for(const [id,name,url,detail] of p.services){
    const row=node('div','gsService');const launch=node('button','gsLaunch');launch.type='button';launch.append(node('strong','',name),node('small','',detail));launch.setAttribute('aria-label','Открыть '+p.name+' · '+name);launch.onclick=()=>bridge.open(url);launch.onauxclick=e=>{if(e.button===1&&typeof bridge.openBackground==='function'){e.preventDefault();bridge.openBackground(url)}};
    const pinned=bridge.hasPin(url),pin=node('button','gsPin',pinned?'✓':'+');pin.type='button';pin.setAttribute('aria-pressed',String(pinned));pin.setAttribute('aria-label',(pinned?'Убрать ярлык ':'Закрепить ')+p.name+' · '+name);pin.title=pinned?'Убрать ярлык':'Закрепить на главной';pin.onclick=()=>{const result=bridge.togglePin({title:p.name+' · '+name,uri:url});if(result===false){status.textContent='Не удалось изменить ярлык.';return;}status.textContent=(!pinned?'Закреплено: ':'Ярлык убран: ')+p.name+' · '+name;render();[...cards.querySelectorAll('.gsPin')].find(x=>x.getAttribute('aria-label')?.endsWith(p.name+' · '+name))?.focus()};row.append(launch,pin);list.append(row);
   }card.append(list);cards.append(card);
  }
 }
 render();return true;
}
function openInGlass(){
 if(typeof incognito==='undefined'||incognito||typeof isDesktop==='undefined'||!isDesktop||typeof dialog!=='function')return false;
 if(typeof space!=='function'||!Array.isArray(space().quick)||typeof createNewTab!=='function'||typeof save!=='function'||typeof drawHome!=='function')return false;
 dialog('glassServices','Сервисы','folder-open','<div id="glassServicesHubMount"></div>');
 const root=document.getElementById('glassServicesHubMount');const render=()=>mount(root,{
   connectedProviders:()=>typeof glassConnectedProviders==='function'?glassConnectedProviders():[],
   canSignIn:p=>typeof glassIdentityCan==='function'&&glassIdentityCan(p,'login'),
   canConnect:p=>typeof glassIdentityCan==='function'&&glassIdentityCan(p,glassLogin?'link':'login'),
   signInMode:!glassLogin, connect:p=>{if(p==='google')accountPanel(false,false)},
   open:url=>{dismiss();createNewTab(true,url)},openBackground:url=>{if(!incognito&&web(url))createNewTab(false,url)},hasPin:url=>space().quick.some(x=>x.uri===url),
   togglePin:entry=>{if(incognito)return false;const list=space().quick;const idx=list.findIndex(x=>x.uri===entry.uri);if(idx>=0)list.splice(idx,1);else list.push(entry);save();drawHome();if(typeof position==='function')position();return true;}
 });
 const result=render();if(typeof requestGlassIdentityProviders==='function')requestGlassIdentityProviders(()=>{if(document.getElementById('glassServicesHubMount')===root)render()});return result;
}
window.glassServicesHub=Object.freeze({mount,open:openInGlass});
})();
