/* Glass motion layer: launch, wordmark, vignette/grain, pointer depth, tiles and ripples. */
(() => {
  'use strict';
  const root=document.body,home=document.getElementById('home'),quick=document.getElementById('quick');
  if(!home||!quick)return;
  const reduced=matchMedia('(prefers-reduced-motion: reduce)'),fine=matchMedia('(hover: hover) and (pointer: fine)');
  const still=()=>reduced.matches||root.classList.contains('still')||root.classList.contains('eco');
  root.classList.add('qFirst','motionDraw');
  setTimeout(()=>root.classList.remove('motionDraw'),2400);
  setTimeout(()=>root.classList.remove('qFirst'),1400);
  const index=()=>quick.querySelectorAll('.quick').forEach((el,i)=>el.style.setProperty('--i',Math.min(i,8)));
  index();new MutationObserver(index).observe(quick,{childList:true});
  home.querySelectorAll('.top>*').forEach((e,i)=>e.style.setProperty('--i',Math.min(i,6)));
  const svgPath=home.querySelector('.word svg g path');
  if(svgPath&&!reduced.matches){
    const parts=(svgPath.getAttribute('d')||'').split(/(?=M)/).filter(Boolean);
    if(parts.length>1){
      for(const [i,d] of parts.entries()){const p=svgPath.cloneNode(false);p.setAttribute('d',d.trim());p.setAttribute('pathLength','1');p.style.setProperty('--i',i);svgPath.before(p)}
      svgPath.remove();
    }
  }
  const fx=(parent,id,cls)=>{
    const d=document.createElement('span');
    if(id)d.id=id;if(cls)d.className=cls;d.setAttribute('aria-hidden','true');
    parent.prepend(d);return d;
  };
  for(const id of ['fx-vignette','fx-grain'])fx(home,id);
  const ambient=fx(home,'motionAmbient');
  fx(ambient,null,'motionAmbientFirst');fx(ambient,null,'motionAmbientSecond');
  for(const surface of home.querySelectorAll('.glass.glow')){
    const halo=document.createElement('span'),clip=document.createElement('span');
    halo.className='motionHalo';clip.className='motionSheenClip';
    halo.setAttribute('aria-hidden','true');clip.setAttribute('aria-hidden','true');
    fx(clip,null,'motionSheenBeam');
    // Keep original first/last controls and selector semantics unchanged.
    surface.firstElementChild?.after(halo,clip);
  }
  let frame=0,last=null,lastTile=null,lastMag=null,homeActive=false,pointerAllowed=false;
  let wallX=null,wallY=null,wallActive=false;
  const clearTile=()=>{if(lastTile){lastTile.style.transform='';lastTile=null}};
  const clearMag=()=>{if(lastMag){lastMag.style.translate='';lastMag=null}};
  const clearWall=()=>{
    if(!wallActive)return;
    root.style.removeProperty('--mx');root.style.removeProperty('--my');
    wallX=wallY=null;wallActive=false;
  };
  function reset(){
    if(frame){cancelAnimationFrame(frame);frame=0}
    last=null;clearWall();clearTile();clearMag();
  }
  function refresh(){
    // Read visibility only on actual state changes, never force layout on every mouse move.
    pointerAllowed=!still()&&!document.hidden&&fine.matches;
    homeActive=pointerAllowed&&!home.hidden;
    root.classList.toggle('motionInactive',still()||document.hidden||home.hidden);
    root.classList.toggle('motionBackground',document.hidden);
    if(!pointerAllowed)reset();else if(!homeActive) {clearWall();clearTile()}
  }
  const observe=new MutationObserver(refresh);
  observe.observe(root,{attributes:true,attributeFilter:['class']});
  observe.observe(home,{attributes:true,attributeFilter:['hidden','class']});
  reduced.addEventListener('change',refresh);fine.addEventListener('change',refresh);
  document.addEventListener('visibilitychange',refresh);refresh();
  const paint=()=>{
    frame=0;const ev=last;last=null;if(!ev||!pointerAllowed){reset();return}
    const {tile,mag,inHome,x,y}=ev;
    // Read all geometry before writing styles; no interleaved DOM writes/layout reads.
    const tr=tile?.isConnected?tile.getBoundingClientRect():null;
    const mr=mag?.isConnected?mag.getBoundingClientRect():null;
    if(inHome&&homeActive&&root.classList.contains('living')){
      const mx=(Math.round(((x/Math.max(1,innerWidth)-.5)*-18)*2)/2)+'px';
      const my=(Math.round(((y/Math.max(1,innerHeight)-.5)*-18)*2)/2)+'px';
      if(mx!==wallX){root.style.setProperty('--mx',mx);wallX=mx}
      if(my!==wallY){root.style.setProperty('--my',my);wallY=my}
      wallActive=true;
    }else clearWall();
    if(lastTile!==tile)clearTile();
    if(tr){
      const tx=(x-tr.left)/Math.max(1,tr.width),ty=(y-tr.top)/Math.max(1,tr.height);
      const value='perspective(500px) rotateX('+((.5-ty)*10).toFixed(1)+'deg) rotateY('+((tx-.5)*10).toFixed(1)+'deg)';
      if(tile.style.transform!==value)tile.style.transform=value;
      lastTile=tile;
    }
    if(lastMag!==mag)clearMag();
    if(mr){
      const value=((x-mr.left-mr.width/2)*.08).toFixed(1)+'px '+((y-mr.top-mr.height/2)*.10).toFixed(1)+'px';
      if(mag.style.translate!==value)mag.style.translate=value;
      lastMag=mag;
    }
  };
  document.addEventListener('pointermove',ev=>{
    if(!pointerAllowed||!(ev.target instanceof Element))return;
    const target=ev.target,inHome=homeActive&&home.contains(target);
    const tile=inHome?target.closest('.quick .tile'):null;
    const mag=target.closest('#strip button:not(:disabled),#home .glass.circle:not(:disabled),#home .glass.pill:not(:disabled)');
    // Active tabs and menus with no pointer-driven effects do not enqueue a frame.
    if(!inHome&&!mag&&!wallActive&&!lastTile&&!lastMag&&!frame)return;
    last={tile,mag,inHome,x:ev.clientX,y:ev.clientY};
    if(!frame)frame=requestAnimationFrame(paint);
  },{passive:true});
  document.addEventListener('pointerout',ev=>{if(!ev.relatedTarget)reset()});
  document.addEventListener('pointercancel',reset);
  window.addEventListener('blur',reset);
  // Resolution/DPI changes invalidate prior pointer geometry. Keep the hover
  // animation enabled, but do not retain its offset after resizing.
  window.addEventListener('resize',()=>{
    if(lastMag?.matches('[data-act=new]')||last?.mag?.matches('[data-act=new]'))reset();
  },{passive:true});
  document.addEventListener('pointerdown',ev=>{
    if(ev.button!==0||still()||document.hidden||home.hidden||!(ev.target instanceof Element))return;
    const tile=ev.target.closest('#home .quick .tile,#home .glass.circle,#home .glass.pill');
    if(!tile)return;
    const old=tile.querySelector('.ripple');if(old)old.remove();
    const r=tile.getBoundingClientRect(),size=Math.max(r.width,r.height)*2,ring=document.createElement('span');
    ring.className='ripple';ring.setAttribute('aria-hidden','true');
    Object.assign(ring.style,{width:size+'px',height:size+'px',left:(ev.clientX-r.left-size/2)+'px',top:(ev.clientY-r.top-size/2)+'px'});
    tile.appendChild(ring);
    const remove=()=>ring.remove();ring.addEventListener('animationend',remove,{once:true});setTimeout(remove,850)
  });
})();
