'use strict';

// Adapted from MicrosoftEdge/WebView2Browser, wvbrowser_ui/controls_ui/tabs.js.
// Copyright (C) Microsoft Corporation. See licenses/WebView2Browser.txt.
var tabs=new Map(), tabIdCounter=0, activeTabId=0;
const INVALID_TAB_ID=0, recentlyClosed=[];
function getNewTabId(){return ++tabIdCounter}
function isValidTabId(tabId){return tabId!==INVALID_TAB_ID && tabs.has(tabId)}
function active(){return tabs.get(activeTabId)}
function createNewTab(shouldBeActive=true,uri=''){
    if(isDesktop&&!restoring)animateTabLayout();
    const tabId=getNewTabId();
    tabs.set(tabId,{room:pref.space,title:'Новая вкладка',uri:'',home:true,favicon:'',isFavorite:false,isLoading:false,
        canGoBack:false,canGoForward:false,historyItemId:INVALID_HISTORY_ID});
    if(shouldBeActive)switchToTab(tabId,false);
    if(uri)navigate(uri,tabId);
    drawTabs();
    if(isDesktop&&!restoring)$('tab-'+tabId)?.classList.add('tabArrive');
    return tabId;
}
function switchToTab(id,updateOnHost=true){
    if(!isValidTabId(id))return;
    if(isDesktop){
        clearMatches();
        const g=liveGroup(tabs.get(id));if(g&&!restoring)g.folded=false;
        if(tabs.get(id).config&&active()&&!active().config)previousConfig=activeTabId;
        if(!inRoom(tabs.get(id))){pref.space=tabs.get(id).room;save();drawHome();pair=[]}
    }
    activeTabId=id;
    wakeTab(id);
    if(updateOnHost)host(commands.MG_SWITCH_TAB,{tabId:id});
    if($('overlay').hidden===false)dismiss();
    document.activeElement?.blur();
    drawTabs();
    updateNavigationUI();
    $('tab-'+id)?.scrollIntoView({block:'nearest',inline:'nearest'});
}
function closeTab(id){
    if(!isValidTabId(id))return;
    const ids=isDesktop?roomTabs().map(([key])=>key):Array.from(tabs.keys()),idx=ids.indexOf(id);
    if(isDesktop&&!restoring)animateTabLayout(id);
    const old=tabs.get(id);
    if(web(old.uri))recentlyClosed.unshift({title:old.title,uri:old.uri,pinned:old.pinned,room:pref.spaces[old.room??0],idx:[...tabs.keys()].indexOf(id),group:old.group});
    recentlyClosed.length=Math.min(25,recentlyClosed.length);
    if(isDesktop&&web(old.uri))persistClosed();
    tabs.delete(id);
    if(isDesktop)clips=clips.filter(v=>v.id!==id);
    host(commands.MG_CLOSE_TAB,{tabId:id});
    if(isDesktop&&pair.includes(id)){const peer=pair.find(key=>key!==id);pair=[];position();if(id===activeTabId&&tabs.has(peer)){switchToTab(peer);return}}
    if(!tabs.size||(isDesktop&&!roomTabs().length))createNewTab(true);
    else if(id===activeTabId)switchToTab(ids[idx+1]||ids[idx-1]);
    else drawTabs();
}
function favoriteFromTab(tabId){
    if(!isValidTabId(tabId))return;
    let tab=tabs.get(tabId);
    return {uri:tab.uri,uriToShow:tab.uri,title:tab.title,savedAt:Date.now(),favicon:validTabIcon(tab.favicon)?tab.favicon:''};
}
function historyItemFromTab(tabId){
    if(!isValidTabId(tabId))return;
    let tab=tabs.get(tabId);
    return {uri:tab.uri,title:tab.title,favicon:'',timestamp:new Date()};
}
function navigate(uri,id=activeTabId){
    if(!isValidTabId(id)||!web(uri))return;
    let tab=tabs.get(id),fresh=!tab.uri||tab.failure;
    delete tab.failure;
    if(tab.config)return createNewTab(true,uri);
    if(id===activeTabId){dismiss();document.activeElement?.blur()}
    Object.assign(tab,{uri,title:domain(uri),home:false,isLoading:true,favicon:sameSiteIcon(tab.uri,uri)?tab.favicon:'',isFavorite:false,lazy:false,sleeping:false,pending:''});
    thumbnails.delete(id);
    host(fresh?commands.MG_CREATE_TAB:commands.MG_NAVIGATE,{tabId:id,uri,active:id===activeTabId});
    drawTabs();
    if(id===activeTabId)updateNavigationUI();else if(isDesktop&&pair.includes(id))position();
}
function navigationEvent(message,a){
    const id=a.tabId;
    if(id<0){
        if(message===13){closeAI();aiPages.delete(id);host(13,{tabId:id});return}
        if(a.uri&&web(a.uri))aiPages.set(id,a.uri);
        if(message===5||message===6){
            document.body.dataset['loading'+Math.abs(id)]=message===5?'1':'0';
            if(id===provider())$('side').classList.toggle('loading',message===5);
        }
        if(id===provider()||paired)showDomain();
        return;
    }
    const t=tabs.get(id);
    if(!t)return;
    if(message===13)return closeTab(id);
    if(message===20){
        if(!validTabIcon(a.icon)||a.uri&&!sameSiteIcon(t.uri,a.uri))return;
        t.favicon=a.icon;drawTabs();return;
    }
    if(message===5){delete t.language;delete t.scale;delete t.failure;t.isLoading=true;t.pending=a.uri;thumbnails.delete(id)}
    if([2,6,11].includes(message)&&web(a.uri)){
        if(t.uri!==a.uri&&!sameSiteIcon(t.uri,a.uri))t.favicon='';
        Object.assign(t,{uri:a.uri,title:a.title||domain(a.uri),canGoBack:a.canGoBack,canGoForward:a.canGoForward,isLoading:a.isLoading});
        if(message===6||!a.isLoading)t.pending='';
        if(isDesktop&&message===6&&t.receipt){
            if(a.status>=200&&a.status<400)channel.postMessage(t.receipt);
            delete t.receipt;
        }
        if(message!==11)isFavorite(t.uri,f=>{if(t.uri===a.uri){t.isFavorite=!!f;if(id===activeTabId)updateStar()}});
        if(!incognito&&(message===6 || (message===2 && !a.isLoading))&&t.visited!==a.uri&&a.status>0){
            t.visited=a.uri;
            t.historyItemId=INVALID_HISTORY_ID;
            addHistoryItem(historyItemFromTab(id),k=>{if(t.visited===a.uri)t.historyItemId=k});
        }else if(message===11&&t.historyItemId>0&&t.visited===a.uri)updateHistoryItem(t.historyItemId,historyItemFromTab(id));
    }
    drawTabs();
    if(id===activeTabId)updateNavigationUI();else if(isDesktop&&pair.includes(id))position();
}
