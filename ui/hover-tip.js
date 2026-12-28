'use strict';
/* Use existing button descriptions only. Browser page content lives in other WebViews. */
(()=>{
    const selector='button[data-glass-tooltip],button[title]';
    const bubble=document.createElement('div');
    bubble.id='glassHoverTip';
    bubble.setAttribute('role','tooltip');
    bubble.setAttribute('aria-hidden','true');
    document.body.append(bubble);
    let anchor=null, kind='', timer=0, movement=0, oldTitle=null, suppliedLabel=null;

    function clear(){
        clearTimeout(timer);clearInterval(movement);movement=0;
        const wasShown=bubble.classList.contains('shown');
        bubble.classList.remove('shown');
        if(wasShown&&typeof position==='function')position();
        bubble.setAttribute('aria-hidden','true');
        if(!anchor)return;
        const ids=(anchor.getAttribute('aria-describedby')||'').split(/\s+/).filter(x=>x&&x!==bubble.id);
        if(ids.length)anchor.setAttribute('aria-describedby',ids.join(' '));
        else anchor.removeAttribute('aria-describedby');
        if(suppliedLabel!==null&&anchor.getAttribute('aria-label')===suppliedLabel)anchor.removeAttribute('aria-label');
        if(oldTitle!==null&&!anchor.hasAttribute('title'))anchor.setAttribute('title',oldTitle);
        anchor=null;kind='';oldTitle=null;suppliedLabel=null;
    }

    function show(text){
        if(!anchor?.isConnected||!anchor.getClientRects().length)return clear();
        const r=anchor.getBoundingClientRect();
        if(r.bottom<0||r.top>innerHeight||r.right<0||r.left>innerWidth)return clear();
        bubble.textContent=text;
        const b=bubble.getBoundingClientRect(), gap=7;
        const x=Math.max(gap,Math.min(innerWidth-b.width-gap,r.left+(r.width-b.width)/2));
        const y=Math.max(gap,Math.min(innerHeight-b.height-gap,r.bottom+b.height+2*gap<=innerHeight?r.bottom+gap:r.top-b.height-gap));
        bubble.style.left=x+'px';bubble.style.top=y+'px';
        bubble.setAttribute('aria-hidden','false');
        bubble.classList.add('shown');
        // WebView2 child windows sit above the shell; request exactly the
        // rounded tooltip cutout, and restore it as soon as the tip hides.
        if(typeof position==='function')position();
        movement=setInterval(()=>{
            if(!anchor?.isConnected||!anchor.getClientRects().length)return clear();
            const now=anchor.getBoundingClientRect();
            if(Math.abs(now.x-r.x)>.5||Math.abs(now.y-r.y)>.5||Math.abs(now.width-r.width)>.5||Math.abs(now.height-r.height)>.5)return clear();
        },120);
        const ids=(anchor.getAttribute('aria-describedby')||'').trim();
        if(!suppliedLabel)anchor.setAttribute('aria-describedby',ids?ids+' '+bubble.id:bubble.id);
    }

    function start(el,mode){
        if(el?.matches('#tabs [data-act=switch],#railTabs [data-act=switch]')){clear();return}
        if(!el||el===anchor||(mode==='focus'&&!el.matches(':focus-visible')))return;
        clear();
        const desc=el.getAttribute('data-glass-tooltip');
        const title=el.getAttribute('title');
        const text=(desc??title??'').trim();
        if(!text)return;
        anchor=el;kind=mode;oldTitle=title;
        // Don't lose the only accessible name of an icon-only button while its title is suspended.
        if(title&&!el.hasAttribute('aria-label')&&!el.hasAttribute('aria-labelledby')&&!el.textContent.trim()&&!el.querySelector('img[alt]:not([alt=""])')){
            suppliedLabel=title;el.setAttribute('aria-label',title);
        }
        if(title!==null)el.removeAttribute('title');
        timer=setTimeout(()=>show(text),mode==='focus'?180:360);
    }

    document.addEventListener('pointerover',e=>{
        if(e.pointerType==='touch'||(anchor?.contains(e.target)))return;
        start(e.target.closest?.(selector),'pointer');
    });
    document.addEventListener('pointerout',e=>{
        if(kind==='pointer'&&anchor?.contains(e.target)&&!anchor.contains(e.relatedTarget))clear();
    });
    document.addEventListener('focusin',e=>start(e.target.closest?.(selector),'focus'));
    document.addEventListener('focusout',e=>{
        if(kind==='focus'&&anchor?.contains(e.target)&&!anchor.contains(e.relatedTarget))clear();
    });
    document.addEventListener('pointerdown',clear,true);
    document.addEventListener('scroll',clear,true);
    document.addEventListener('keydown',e=>{if(e.key==='Escape')clear()},true);
    window.addEventListener('resize',clear);
    window.addEventListener('blur',clear);
    document.documentElement.addEventListener('pointerleave',()=>{if(kind==='pointer')clear()});
    document.addEventListener('visibilitychange',()=>{if(document.hidden)clear()});
})();