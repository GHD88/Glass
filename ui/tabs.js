'use strict';

// Adapted from MicrosoftEdge/WebView2Browser, wvbrowser_ui/controls_ui/tabs.js.
// Copyright (C) Microsoft Corporation. See licenses/WebView2Browser.txt.
var tabs=new Map(), tabIdCounter=0, activeTabId=0;
const INVALID_TAB_ID=0, recentlyClosed=[];
function getNewTabId(){return ++tabIdCounter}
function isValidTabId(tabId){return tabId!==INVALID_TAB_ID && tabs.has(tabId)}
function active(){return tabs.get(activeTabId)}
// A native popup may resolve to an attachment rather than a web document.
// It is not a real user-facing tab until native confirms a page (or a real error).
const userTabEntries=()=>[...tabs].filter(([,t])=>!isDesktop||!t.popupIntent);
function createNewTab(shouldBeActive=true,uri='',popup=null){
    const opening=!!uri&&web(uri);
    // Only a user-created blank tab has the decorative drop-in animation.
    // URL navigation must appear in its final location without a pre-paint move.
    const arriving=isDesktop&&!restoring&&activeTabId!==0&&!opening&&!popup;
    const insertAtRail=isDesktop&&!restoring&&activeTabId!==0&&!popup;
    const rail=insertAtRail&&document.body.classList.contains('vertical');
    const plus=arriving&&document.querySelector(rail?'.railHead [data-act=new]':'#strip > [data-act=new]');
    const source=plus&&plus.getBoundingClientRect();
    if(arriving)animateTabLayout();
    const tabId=getNewTabId();
    tabs.set(tabId,{room:pref.space,title:'Новая вкладка',uri:'',home:true,favicon:'',isFavorite:false,isLoading:false,
        canGoBack:false,canGoForward:false,historyItemId:INVALID_HISTORY_ID});
    if(popup)tabs.get(tabId).popupIntent=popup;
    if(rail&&!popup){
        const order=[...tabs],entry=order.pop();
        const first=order.findIndex(([,t])=>inRoom(t)&&!t.pinned);
        order.splice(first<0?order.length:first,0,entry);tabs=new Map(order);
    }
    if(opening){
        if(shouldBeActive)activeTabId=tabId;
        navigate(uri,tabId,true);
        if(shouldBeActive)$('tab-'+tabId)?.scrollIntoView({block:'nearest',inline:'nearest'});
    }else if(shouldBeActive)switchToTab(tabId,false);
    else drawTabs(true);
    if(arriving)dropTab(tabId,source,rail);
    return tabId;
}
function dropTab(id,source,rail){
    if(!motionAllowed()||!source?.width)return;
    const node=$('tab-'+id);
    if(!node||node.hidden)return;
    requestAnimationFrame(()=>{
        if(!node.isConnected||dragTab||!motionAllowed())return;
        const to=node.getBoundingClientRect();
        if(!to.width||!to.height)return;
        const x=source.left+source.width/2-to.left-to.width/2;
        const y=source.top+source.height/2-to.top-to.height/2;
        // Animate a separate drop outside the clipped strip. Leave the label at its natural scale.
        const drop=document.createElement('span');
        drop.className='glassDrop';drop.setAttribute('aria-hidden','true');
        Object.assign(drop.style,{width:to.width+'px',height:to.height+'px',top:to.top+'px',left:to.left+'px'});
        document.body.append(drop);
        const width=Math.min(.65,13/to.width),height=Math.min(.72,13/to.height);
        const fall=drop.animate([
            {transform:'translate('+x+'px,'+y+'px) scale('+width+','+height+')',borderRadius:'50%',opacity:.8},
            {transform:'translate('+x*.5+'px,'+y*.52+'px) scale('+(rail?width*2+','+.82:'.26,.64')+')',borderRadius:'50%',opacity:.86,offset:.35},
            {transform:'translate(0,0) scale(.86,.95)',borderRadius:'18px',opacity:.46,offset:.68},
            {transform:'scale(1,1)',borderRadius:'11px',opacity:0}
        ],{duration:380,easing:'cubic-bezier(.27,.71,.26,1)'});
        fall.onfinish=fall.oncancel=()=>drop.remove();
        node.arrival=node.animate([
            {opacity:0,clipPath:rail?'inset(0 0 84% 0 round 10px)':'inset(22% 43% round 20px)'},{opacity:0,offset:.19},
            {opacity:1,clipPath:'inset(0 0 round 10px)',offset:.8},{opacity:1,clipPath:'inset(0 round 9px)'}
        ],{duration:385,easing:'cubic-bezier(.25,.68,.29,1)'});

    });
}
function switchToTab(id,updateOnHost=true){
    if(!isValidTabId(id)||isDesktop&&tabs.get(id).popupIntent)return;
    if(id!==activeTabId)$('homeAsk')?.closeQuestion();
    if(isDesktop){
        if(id!==activeTabId)capturePagePosition(activeTabId);
        clearMatches();
        if(id!==activeTabId&&!restoring)featureSelectGroup(tabs.get(id));
        const g=liveGroup(tabs.get(id));if(g&&!restoring)featureFold(g,false);
        if(tabs.get(id).config&&active()&&!active().config)previousConfig=activeTabId;
        if(!inRoom(tabs.get(id))){pref.space=tabs.get(id).room;save();drawHome();pair=[]}
    }
    activeTabId=id;
    wakeTab(id);
    requestBackgroundRetry(id);
    if(updateOnHost)host(commands.MG_SWITCH_TAB,{tabId:id});
    if(modal!=='sessionRecovery'){
        if($('overlay').hidden===false)dismiss();
        document.activeElement?.blur();
    }
    drawTabs(true);
    updateNavigationUI();
    $('tab-'+id)?.scrollIntoView({block:'nearest',inline:'nearest'});
}
function closeTab(id,remember=true){
    if(!isValidTabId(id))return;
    const ids=isDesktop?roomTabs().map(([key])=>key):Array.from(tabs.keys()),idx=ids.indexOf(id);
    const old=tabs.get(id);
    if(isDesktop&&!restoring&&!old.popupIntent)animateTabLayout(id);
    if(old.popupIntent)remember=false;
    if(remember&&web(old.uri))recentlyClosed.unshift({title:old.title,uri:old.uri,pinned:old.pinned,room:pref.spaces[old.room??0],idx:[...tabs.keys()].indexOf(id),group:old.group});
    recentlyClosed.length=Math.min(25,recentlyClosed.length);
    if(isDesktop&&!old.popupIntent&&web(old.uri))persistClosed();
    if(isDesktop)treeDetach(id);
    tabs.delete(id);
    if(isDesktop)clips=clips.filter(v=>v.id!==id);
    host(commands.MG_CLOSE_TAB,{tabId:id});
    if(isDesktop&&pair.includes(id)){const peer=pair.find(key=>key!==id);pair=[];position();if(id===activeTabId&&tabs.has(peer)){switchToTab(peer);return}}
    if(!tabs.size||(isDesktop&&!roomTabs().length))createNewTab(true);
    else if(id===activeTabId)switchToTab(ids[idx+1]||ids[idx-1]);
    else drawTabs(true);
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
function navigate(uri,id=activeTabId,newTab=false){
    if(!isValidTabId(id)||!web(uri))return;
    let tab=tabs.get(id),fresh=!tab.uri||tab.failure;
    delete tab.failure;delete tab.reputation;delete tab.backgroundRetryToken;delete tab.backgroundRetryPending;
    if(tab.config)return createNewTab(true,uri);
    Object.assign(tab,{uri,title:domain(uri),home:false,isLoading:true,favicon:sameSiteIcon(tab.uri,uri)?tab.favicon:'',isFavorite:false,lazy:false,sleeping:false,pending:''});
    thumbnails.delete(id);
    // Start the native request before dismissal, layout, and tab-strip rendering.
    host(fresh?commands.MG_CREATE_TAB:commands.MG_NAVIGATE,{tabId:id,uri,active:id===activeTabId,backgroundInitial:isDesktop&&newTab&&id!==activeTabId&&!tab.popupIntent?.foreground,popup:!!tab.popupIntent,popupSourceTab:tab.popupIntent?.sourceTab||0,popupSourceOrigin:tab.popupIntent?.downloadOrigin||''});
    if(isDesktop&&tab.popupIntent)return; // classified by popupReady or downloadNavigation
    if(id===activeTabId){
        if(newTab&&isDesktop)clearMatches();
        dismiss();document.activeElement?.blur();
    }
    drawTabs(true);
    if(id===activeTabId)updateNavigationUI();else if(isDesktop&&pair.includes(id))position();
}
// One native-issued token may be consumed only when the failed background
// tab becomes active. Do not issue Reload (which could resubmit a form).
function requestBackgroundRetry(id){
    if(!isDesktop||id!==activeTabId)return false;
    const t=tabs.get(id),token=t?.backgroundRetryToken;
    if(!t||t.home||t.config||t.lazy||t.popupIntent||t.reputation||t.isLoading||
        !['network','create','timeout','renderer'].includes(t.failure)||typeof token!=='string'||!/^[a-f0-9]{32}$/.test(token))return false;
    delete t.backgroundRetryToken;t.backgroundRetryPending=token;
    host('retryBackgroundPage',{tabId:id,token});return true;
}
function backgroundRetryResult(a){
    const t=tabs.get(a.tabId);
    if(!t||t.backgroundRetryPending!==a.token)return;
    delete t.backgroundRetryPending;
    if(a.started===true&&t.failure&&!t.reputation&&!t.home&&!t.config){
        delete t.failure;t.isLoading=true;t.pending=t.uri;t.keepSent=undefined;
        drawTabs();if(a.tabId===activeTabId)updateNavigationUI();else if(pair.includes(a.tabId))position();
    }
}
// Several native source/history/title/icon/completion events can describe one
// navigation. Keep the model/history synchronous; batch only the display.
// Direct navigation, switch, close, and other user actions remain immediate.
const pendingNavigationPaint=new Set();
let navPaintFrame=0,navPaintTimer=0;
function paintNativeNavigation(){
    if(navPaintFrame)cancelAnimationFrame(navPaintFrame);
    if(navPaintTimer)clearTimeout(navPaintTimer);
    navPaintFrame=navPaintTimer=0;
    const ids=[...pendingNavigationPaint];
    pendingNavigationPaint.clear();
    if(!ids.some(id=>tabs.has(id)))return;
    drawTabs();
    if(ids.includes(activeTabId))updateNavigationUI();
    else if(isDesktop&&ids.some(id=>pair.includes(id)))position();
}
function scheduleNativeNavigationPaint(id){
    if(!isDesktop||restoring){
        drawTabs();
        if(id===activeTabId)updateNavigationUI();
        else if(isDesktop&&pair.includes(id))position();
        return;
    }
    pendingNavigationPaint.add(id);
    if(!navPaintFrame&&!navPaintTimer){
        navPaintFrame=requestAnimationFrame(paintNativeNavigation);
        // Keep session updates moving when animation frames are throttled.
        navPaintTimer=setTimeout(paintNativeNavigation,80);
    }
}
const favoriteLookup=new WeakMap();
function refreshNavigationFavorite(id,t,uri){
    if(favoriteLookup.get(t)?.uri===uri)return;
    const ticket={uri,before:t.isFavorite};
    favoriteLookup.set(t,ticket);
    isFavorite(uri,value=>{
        if(favoriteLookup.get(t)!==ticket)return;
        favoriteLookup.delete(t);
        // A bookmark action may have completed while the read was pending.
        // Never overwrite that more recent user action with the old lookup.
        if(tabs.get(id)!==t||t.uri!==uri||t.isFavorite!==ticket.before)return;
        t.isFavorite=!!value;
        if(id===activeTabId)updateStar();
    });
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
        if(t.favicon!==a.icon){t.favicon=a.icon;if(!isDesktop||!t.popupIntent)scheduleNativeNavigationPaint(id)}return;
    }
    if(message===5){delete t.language;delete t.scale;delete t.failure;delete t.reputation;delete t.backgroundRetryToken;delete t.backgroundRetryPending;t.isLoading=true;t.pending=a.uri;thumbnails.delete(id)}
    if([2,6,11].includes(message)&&web(a.uri)){
        if(t.uri!==a.uri&&!sameSiteIcon(t.uri,a.uri))t.favicon='';
        Object.assign(t,{uri:a.uri,title:a.title||domain(a.uri),canGoBack:a.canGoBack,canGoForward:a.canGoForward,isLoading:a.isLoading});
        if(message===6||!a.isLoading)t.pending='';
        if(isDesktop&&message===6&&t.receipt){
            if(a.status>=200&&a.status<400)channel.postMessage(t.receipt);
            delete t.receipt;
        }
        if(message!==11)refreshNavigationFavorite(id,t,a.uri);
        if(!incognito&&(!isDesktop||!t.popupIntent)&&(message===6 || (message===2 && !a.isLoading))&&t.visited!==a.uri&&a.status>0){
            t.visited=a.uri;
            t.historyItemId=INVALID_HISTORY_ID;
            addHistoryItem(historyItemFromTab(id),k=>{if(t.visited===a.uri)t.historyItemId=k});
        }else if(message===11&&t.historyItemId>0&&t.visited===a.uri)updateHistoryItem(t.historyItemId,historyItemFromTab(id));
    }
    if(message===6&&isDesktop&&transferPending?.received&&transferPending.id===id){
        finishConfirmedMove(id);
        if(!tabs.has(id))return;
    }
    if(message===6&&isDesktop&&!t.failure&&a.status>=200&&a.status<400&&web(t.uri))sendPagePosition(id,t.uri);
    if(isDesktop&&t.popupIntent)return;
    // Keep committed navigation durable even if the native shell crashes
    // before the next animation frame. A loading selected tab keeps the
    // existing 180-ms session debounce in drawTabs; closing also saves on
    // pagehide. Do not delay a completed navigation's recovery record.
    if(isDesktop&&!restoring&&(message===6||message===2&&!a.isLoading)&&!active()?.isLoading)saveSession();
    scheduleNativeNavigationPaint(id);
}
