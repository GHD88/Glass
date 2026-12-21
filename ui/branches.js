'use strict';
// A separate rectangle keeps the page live around both parts of the menu.
let branchTrigger=null,branchTimer;
const branchMin=252,branchGap=4;
function closeBranch(returnFocus=false){
    clearTimeout(branchTimer);
    if(!branchTrigger)return false;
    const trigger=branchTrigger;
    branchTrigger=null;
    trigger.setAttribute('aria-expanded','false');
    $('sideMenu')?.remove();
    if(returnFocus&&trigger.isConnected)trigger.focus({preventScroll:true});
    position();
    return true;
}
function branchRoom(){
    const box=$('dialog').getBoundingClientRect();
    const right=innerWidth-box.right-branchGap-8,left=box.left-branchGap-8;
    const width=Math.min(316,Math.max(left,right));
    const onLeft=left>right;
    return {width,onLeft,x:onLeft?box.left-branchGap-width:box.right+branchGap};
}
function layoutBranch(){
    const {width,onLeft,x}=branchRoom();
    $('dialog').dataset.openSide=width<branchMin?'inline':onLeft?'left':'right';
    if(!branchTrigger)return;
    const menu=$('sideMenu'),rect=branchTrigger.getBoundingClientRect();
    if(width<branchMin||!branchTrigger.isConnected||!rect.height)return closeBranch(true);
    const top=$('strip').getBoundingClientRect().bottom+4;
    const bottom=innerHeight-Math.max(8,parseFloat(document.body.style.getPropertyValue('--dockInset'))||0);
    menu.style.left=x+'px';
    menu.style.width=width+'px';
    menu.style.maxHeight=Math.max(80,bottom-top)+'px';
    menu.style.top=Math.max(top,Math.min(rect.top-7,bottom-menu.offsetHeight))+'px';
}
function bindBranch(trigger,markup,inline){
    trigger.setAttribute('aria-haspopup','true');
    trigger.setAttribute('aria-expanded','false');
    trigger.setAttribute('aria-controls','sideMenu');
    function leave(){
        clearTimeout(branchTimer);
        if(branchTrigger)branchTimer=setTimeout(()=>{
            if(!$('sideMenu')?.contains(document.activeElement))closeBranch();
        },260);
    }
    function open(focus){
        clearTimeout(branchTimer);
        if(!trigger.isConnected||!isFlyout()||branchRoom().width<branchMin)return false;
        if(branchTrigger!==trigger){
            closeBranch();
            for(const details of $$('#dialog .tabSub[open]'))details.open=false;
            branchTrigger=trigger;
            trigger.setAttribute('aria-expanded','true');
            const menu=document.createElement('section');
            menu.id='sideMenu';
            menu.setAttribute('aria-label',trigger.textContent.trim());
            menu.innerHTML=markup();
            $('overlay').append(menu);
            menu.onpointerenter=()=>clearTimeout(branchTimer);
            menu.onpointerleave=leave;
            menu.onkeydown=e=>{
                if(e.key==='ArrowLeft'){e.preventDefault();closeBranch(true);return}
                if(e.key!=='ArrowUp'&&e.key!=='ArrowDown')return;
                e.preventDefault();
                const buttons=[...menu.querySelectorAll('button:not(:disabled)')];
                buttons[(buttons.indexOf(e.target)+(e.key==='ArrowDown'?1:-1)+buttons.length)%buttons.length]?.focus();
            };
            layoutBranch();
            position();
        }
        if(focus)$('sideMenu')?.querySelector('button')?.focus({preventScroll:true});
        return true;
    }
    trigger.onpointerenter=e=>{
        if(e.pointerType==='touch')return;
        clearTimeout(branchTimer);
        if(branchTrigger!==trigger)branchTimer=setTimeout(()=>open(false),branchTrigger?175:110);
    };
    trigger.onpointerleave=leave;
    trigger.onclick=e=>{
        if(open(true))e.preventDefault();
        else if(inline)inline();
    };
    trigger.onkeydown=e=>{
        if(e.key==='ArrowRight'){e.preventDefault();trigger.click()}
        if(e.key==='ArrowLeft'&&branchTrigger===trigger){e.preventDefault();closeBranch(true)}
    };
    layoutBranch();
}
document.addEventListener('scroll',e=>{
    if(branchTrigger&&$('dialog').contains(e.target))closeBranch();
},true);
window.addEventListener('resize',()=>{if(isDesktop&&isFlyout())anchorFlyout()});
