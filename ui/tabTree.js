'use strict';
// Local-only tab relationships and workspace grouping.
function treeParent(id){
    const t=tabs.get(id),parent=t?.treeParent,p=tabs.get(parent);
    return p&&p.room===t.room&&parent!==id?parent:0;
}
function treeDepth(id){
    let n=0,seen=new Set([id]),k=id;
    while((k=treeParent(k))&&!seen.has(k)&&n<5){seen.add(k);n++}
    return n;
}
function treeAttach(id,intent){
    if(!isDesktop||!intent||id===intent.sourceTab)return;
    const t=tabs.get(id),p=tabs.get(intent.sourceTab);
    if(!t||!p||!web(t.uri)||!web(p.uri)||p.config||t.config)return;
    t.room=p.room;t.treeParent=intent.sourceTab;
    if(pref.pc.autoChildGroups!==false&&!p.pinned&&!t.pinned){
        let g=liveGroup(p);
        if(!g){g={live:true,key:crypto.randomUUID(),title:(p.title||domain(p.uri)||'Связанные вкладки').slice(0,32),color:nextGroupColor(p.room??0),folded:false,autoChild:true};p.group=g}
        t.group=g;
    }
    moveChildNearParent(id,intent.sourceTab);
    arrangeGroups(p.room??0);
}
function moveChildNearParent(id,parent){
    const child=tabs.get(id),items=[...tabs].filter(([key])=>key!==id);
    let at=items.findIndex(([key])=>key===parent);
    let last=at;
    for(let i=at+1;i<items.length;i++){
        let k=items[i][0],seen=new Set();
        while(k&&!seen.has(k)&&k!==parent){seen.add(k);k=treeParent(k)}
        if(k===parent||(items[at][1].pinned&&items[i][1].pinned&&items[i][1].room===child.room))last=i;
        else if(items[i][1].room===child.room)break;
    }
    items.splice(last+1,0,[id,child]);tabs=new Map(items);
}
function treeRestore(records,mapped){
    const valid=new Map(records.map(({v,index})=>[index,v]));
    for(const {v,index} of records){
        const id=mapped.get(index),parent=mapped.get(v.parent),t=tabs.get(id),p=tabs.get(parent);
        if(!t||!p||parent===id||p.room!==t.room)continue;
        let k=v.parent,seen=new Set([index]),safe=true;
        while(valid.has(k)){if(seen.has(k)){safe=false;break}seen.add(k);k=valid.get(k).parent}
        if(safe)t.treeParent=parent;
    }
}
function treeDetach(id){
    const parent=treeParent(id);
    for(const [key,t] of tabs)if(t.treeParent===id)t.treeParent=parent&&key!==parent?parent:0;
}
function groupTopic(t){
    const host=new URL(t.uri).hostname.replace(/^www\./,'').toLowerCase();
    const text=(host+' '+t.title).toLowerCase();
    const categories=[
        ['Разработка',/\b(github|gitlab|stackoverflow|npmjs|developer|python|javascript|typescript|coding)\b|программирован|разработк/],
        ['Медиа',/\b(youtube|vimeo|twitch|spotify|music|netflix)\b|музык|видео|фильм/],
        ['Покупки',/\b(ozon|wildberries|aliexpress|amazon|market|shop)\b|магазин|покупк|товар/],
        ['Новости',/\b(news|reuters|bbc|rbc)\b|новости|новостн/],
        ['Учёба',/\b(coursera|udemy|wikipedia|edu|learn)\b|обучен|учеб|учёб|энциклопед/],
        ['ИИ',/\b(chatgpt|gemini|claude|copilot|openai|grok)\b|нейросет/],
        ['Общение',/\b(vk|telegram|discord|reddit|instagram|facebook)\b|мессенджер/]
    ];
    const hit=categories.find(([,re])=>re.test(text));return hit?hit[0]:host;
}
function smartGroupTabs(){
    const bags=new Map();
    for(const [id,t] of roomTabs()){
        if(t.pinned||t.config||t.home||t.popupIntent||liveGroup(t)||!web(t.uri))continue;
        try{const topic=groupTopic(t);if(!bags.has(topic))bags.set(topic,[]);bags.get(topic).push(id)}catch{}
    }
    const proposed=[...bags].filter(([,ids])=>ids.length>=2);
    if(!proposed.length)return toast('Нет новых совпадений по сайту или теме');
    dialog('smartGroups','Умная группировка','folder', '<p>По локальным признакам сайта и названия. Уже заданные группы и закреплённые вкладки не меняются.</p><div id="smartGroupList">'+
        proposed.map(([topic,ids],i)=>'<label class="smartGroupChoice"><input type="checkbox" checked value="'+i+'"><span>'+h(topic)+'</span><small>'+ids.length+' вкладок</small></label>').join('')+
        '</div><button class="primary" id="smartGroupApply">Сгруппировать</button>');
    $('smartGroupApply').onclick=()=>{
        let count=0;
        for(const box of $$('#smartGroupList input:checked')){
            const [topic,ids]=proposed[+box.value],members=ids.map(id=>tabs.get(id)).filter(t=>t&&web(t.uri)&&inRoom(t)&&!t.home&&!t.config&&!t.pinned&&!liveGroup(t)&&!t.popupIntent);
            if(members.length<2)continue;
            const g={live:true,key:crypto.randomUUID(),title:topic.slice(0,32),color:count%groupColors.length,folded:false};members.forEach(t=>t.group=g);count++;
        }
        dismiss();arrangeGroups();drawTabs(true);toast('Создано групп: '+count)
    }
}
function treeSettings(){
    return '<label class="setting">Дерево вкладок в боковой панели<input id="tabTreeSetting" type="checkbox" '+(pref.pc.treeTabs===true?'checked':'')+'></label>'+
        '<label class="setting">Автоматически группировать вкладки, открытые из одной страницы<input id="autoChildGroups" type="checkbox" '+(pref.pc.autoChildGroups!==false?'checked':'')+'></label>'+
        (!incognito?'<label class="setting">Восстанавливать место на странице<input id="pageResumeSetting" type="checkbox" '+(pref.pc.pageResume!==false?'checked':'')+'></label>':'')+
        row('smartGroups','folder','Умная группировка')+row('overview','layout-grid','Обзор вкладок')+(incognito?'':row('closedWindows','history','История закрытых окон'));
}
function bindTreeSettings(){
    for(const [id,key] of [['tabTreeSetting','treeTabs'],['autoChildGroups','autoChildGroups'],['pageResumeSetting','pageResume']]){
        const el=$(id);if(!el)continue;el.onchange=()=>{pref.pc[key]=el.checked;save();renderStrip();if(key==='pageResume'&&!el.checked)clearPagePositions()}
    }
}
const pagePosKey='glass.pagePositions.v1';
function readPagePositions(){
    if(incognito||pref.pc.pageResume===false)return [];
    try{const list=JSON.parse(localStorage.getItem(pagePosKey)||'[]');return Array.isArray(list)?list.filter(x=>x&&web(x.uri)&&Number.isFinite(x.y)&&x.y>=0&&x.y<=50000000).slice(0,100):[]}catch{return []}
}
function savePagePosition(a){
    if(incognito||pref.pc.pageResume===false||tabs.get(a.tabId)?.uri!==a.uri||!Number.isFinite(a.y)||a.y<0||a.y>50000000||!web(a.uri))return;
    try{const records=readPagePositions().filter(x=>x.uri!==a.uri);if(a.y>4)records.unshift({uri:a.uri,y:Math.round(a.y)});localStorage.setItem(pagePosKey,JSON.stringify(records.slice(0,100)))}catch{}
}
function sendPagePosition(id,uri){
    if(incognito||pref.pc.pageResume===false||!web(uri))return;
    const saved=readPagePositions().find(x=>x.uri===uri);
    if(saved)host('pagePositionApply',{tabId:id,uri,y:saved.y});
}
function capturePagePosition(id){
    if(incognito||pref.pc.pageResume===false)return;
    const t=tabs.get(id);if(web(t?.uri)&&!t.lazy&&!t.sleeping&&!t.isLoading)host('pagePositionCapture',{tabId:id,uri:t.uri});
}
function clearPagePositions(){try{localStorage.removeItem(pagePosKey)}catch{}}
function treeEvent(message,a){
    if(message==='closedWindows'){if(modal==='closedWindows')drawClosedWindows(a.items);return true}
    if(message==='closedWindowRestore'){restoreClosedWindow(a);return true}
    if(message==='pagePositionSaved'){savePagePosition(a);return true}
    return false;
}
function treeAction(action,arg){
    if(!isDesktop)return false;
    switch(action){
    case 'closedWindows':showClosedWindows();return true;
    case 'restoreClosedWindow':if(!incognito&&modal==='closedWindows'&&/^[0-9a-f]{32}$/i.test(arg))host('closedWindowRestore',{id:arg});return true;
    case 'clearClosedWindows':if(!incognito)confirmAction('Очистить историю закрытых окон?','Открытые вкладки не изменятся.',()=>{host('closedWindowClear');showClosedWindows()});return true;
    case 'smartGroups':smartGroupTabs();return true;
    default:return false;
    }
}

let lastClosedWindowState='';
function captureClosedWindowState(){
    if(incognito||!additional||restoring)return;
    const committed=[...tabs].filter(([,t])=>!t.popupIntent&&web(t.uri)&&!t.home&&!t.config).slice(0,100);
    const indices=new Map(committed.map(([id],i)=>[id,i]));
    const state=JSON.stringify({icons:{},active:Math.max(0,indices.get(activeTabId)??0),tabs:committed.map(([id,t])=>({room:t.room,title:String(t.title||domain(t.uri)).slice(0,200),uri:t.uri,pinned:!!t.pinned,cluster:liveGroup(t)||undefined,parent:indices.get(treeParent(id))??-1}))});
    if(state!==lastClosedWindowState){lastClosedWindowState=state;host('closedWindowSnapshot',{state})}
}
function showClosedWindows(){
    if(incognito)return;
    dialog('closedWindows','Закрытые окна','history','<p>Дополнительные окна, закрытые обычным способом. Основное окно Glass восстанавливается отдельно.</p><div id="closedWindowList" role="status">Загрузка…</div>');
    host('closedWindowList');
}
function drawClosedWindows(items){
    const wrapper=$('closedWindowList');if(!wrapper)return;
    const valid=(Array.isArray(items)?items:[]).filter(v=>v&&/^[0-9a-f]{32}$/i.test(v.id)&&Number.isInteger(v.count)&&v.count>0);
    wrapper.innerHTML=valid.length?valid.map(v=>row('restoreClosedWindow','panels-top-left',String(v.title||'Закрытое окно').slice(0,160),v.id,v.count+' вкладок · '+new Date(v.timestamp).toLocaleString('ru-RU'))).join('')+'<p>Выбранное окно откроется набором вкладок в текущем окне.</p>'+row('clearClosedWindows','trash-2','Очистить историю закрытых окон'):'<p>Нет закрытых дополнительных окон</p>';
}
function restoreClosedWindow(a){
    if(incognito||modal!=='closedWindows'||typeof a.state!=='string')return;
    try{
        const state=JSON.parse(a.state),valid=state.tabs.slice(0,100).map((v,index)=>({v,index})).filter(({v})=>v&&typeof v.uri==='string'&&web(v.uri));
        if(!valid.length)return toast('Нет доступных вкладок');
        dismiss();restoreSavedTabs({state,valid});drawTabs(true);toast('Восстановлено вкладок: '+valid.length);
    }catch{toast('Не удалось восстановить окно')}
}
