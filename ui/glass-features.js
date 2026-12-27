'use strict';
// A single state path for tab groups. Never replace switchToTab or compete
// with its pointer drag implementation; no timers may overwrite node.hidden.
function featureFold(g,folded){
    if(!g||g.folded===folded)return false;
    if(motionAllowed()&&!restoring){
        animateTabLayout();
        const strip=$(document.body.classList.contains('vertical')?'railTabs':'tabs');
        const box=strip?.getBoundingClientRect();
        // Keep animation visual only. Actual hidden state is committed by renderStrip.
        if(folded&&box?.width&&box.height){
            let budget=8;
            for(const [id,t] of roomTabs()){
                if(liveGroup(t)!==g||id===activeTabId||budget<=0)continue;
                const node=$('tab-'+id),rect=node&&tabVisualBox(node,box);
                if(rect){ghostClosingTab(node,box,rect,strip.id==='railTabs');budget--}
            }
        }
    }
    g.folded=folded;return true;
}
function featureSelectGroup(t){
    const target=liveGroup(t);if(!target||restoring||target===liveGroup(active()))return;
    const groups=new Set([...tabs.values()].filter(v=>(v.room??0)===(t.room??0)).map(liveGroup).filter(Boolean));
    for(const g of groups)featureFold(g,g!==target);
}
function featureToggleAllGroups(){
    const groups=new Set(roomTabs().map(([,t])=>liveGroup(t)).filter(Boolean));
    if(!groups.size){toast('Групп пока нет');return}
    const collapse=[...groups].every(g=>!g.folded);
    groups.forEach(g=>featureFold(g,collapse));
    drawTabs(true);toast(collapse?'Группы свёрнуты · текущая вкладка остаётся':'Группы развёрнуты');
}
function featureGroupDot(node,g,id){
    let dot=node.querySelector('.groupToggle');
    if(!g){dot?.remove();return}
    if(!dot){
        dot=document.createElement('button');dot.type='button';dot.className='groupToggle';
        dot.onclick=e=>{e.preventDefault();e.stopPropagation();const current=liveGroup(tabs.get(id));if(current)groupChips.get(current)?.click()};
        node.insertBefore(dot,node.lastElementChild);
    }
    const label=(g.folded?'Развернуть группу: ':'Свернуть группу: ')+g.title;
    dot.title=label;dot.setAttribute('aria-label',label);dot.setAttribute('aria-expanded',String(!g.folded));
}
function featureRevealMember(node,vertical){
    node.groupReveal?.cancel();
    if(!motionAllowed()||node.hidden)return;
    const inset=vertical?'inset(0 0 82% 0 round 9px)':'inset(0 82% 0 0 round 9px)';
    node.groupReveal=node.animate([{opacity:0,clipPath:inset},{opacity:1,clipPath:'inset(0 round 9px)'}],{duration:200,easing:'cubic-bezier(.2,.7,.3,1)'});
}
function featureGroupWave(node){
    if(!motionAllowed()||!node?.isConnected||node.hidden||restoring)return;
    node.glassGroupWave?.cancel();
    node.glassGroupWave=node.animate([{outline:'2px solid var(--gc)',outlineOffset:'-2px'},{outline:'2px solid transparent',outlineOffset:'5px'}],{duration:420,easing:'ease-out'});
}
function featureExactTab(uri){
    if(!isDesktop||!web(uri)||active()?.uri===uri)return null;
    // Use the canonical URL, not a lowercased string: path, query, hash,
    // port and scheme can identify different pages.
    return roomTabs().find(([id,t])=>id!==activeTabId&&!t.config&&!t.home&&!t.popupIntent&&t.uri===uri)||null;
}
function featureAddress(uri,duplicate=false){
    const found=featureExactTab(uri);
    if(!found)return false;
    if(duplicate){createNewTab(true,uri);return true}
    clearMatches();switchToTab(found[0]);
    toast('Уже открыто: '+(found[1].title||domain(uri))+' · Ctrl+Enter — новая вкладка');
    return true;
}
function initGlassFeatures(){
    if(!isDesktop)return;
    if(!window.chrome?.webview)document.addEventListener('keydown',e=>{
        if(e.defaultPrevented||e.repeat||e.isComposing||modal||e.target.closest?.('input,textarea,[contenteditable=true]'))return;
        if(e.code==='KeyG'&&e.ctrlKey&&e.altKey&&!e.shiftKey&&!e.metaKey){e.preventDefault();featureToggleAllGroups()}
    });
    $('url').addEventListener('keydown',e=>{
        if(e.isComposing||e.defaultPrevented||e.key!=='Enter'||!e.ctrlKey||e.altKey||e.shiftKey||e.metaKey)return;
        const uri=address($('url').value,false);
        if(uri&&featureExactTab(uri)){e.preventDefault();clearMatches();createNewTab(true,uri)}
    });
}
