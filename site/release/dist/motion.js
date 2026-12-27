(() => {
  'use strict';
  const root = document.documentElement;
  const reduce = matchMedia('(prefers-reduced-motion: reduce)');
  const fine = matchMedia('(hover: hover) and (pointer: fine)');
  const still = () => reduce.matches || root.classList.contains('paused');
  const $ = (s, c = document) => c.querySelector(s);
  const $$ = (s, c = document) => [...c.querySelectorAll(s)];
  const el = (tag, cls, parent) => {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    if (parent) parent.appendChild(e);
    return e;
  };
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v));

  // Stagger indices
  $$('.tools article').forEach((e, i) => e.style.setProperty('--i', i));
  $$('#nav a').forEach((e, i) => e.style.setProperty('--i', i));

  // Scroll progress + parallax offset (one update per frame)
  const progress = el('div', '', document.body);
  progress.id = 'progress';
  progress.setAttribute('aria-hidden', 'true');
  let pending = false,maxScroll=0,oldProgress=null,oldY=null;
  const measureScroll=()=>{maxScroll=Math.max(0,document.documentElement.scrollHeight-innerHeight)};
  const onScroll = () => {
    pending = false;
    const y=Math.round(scrollY),progress=maxScroll>0?Math.min(1,Math.max(0,y/maxScroll)).toFixed(4):'0';
    const parallax=still()?0:y;
    if(progress!==oldProgress){root.style.setProperty('--p',progress);oldProgress=progress}
    if(parallax!==oldY){root.style.setProperty('--py',parallax);oldY=parallax}
  };
  addEventListener('scroll', () => { if (!pending) { pending = true; requestAnimationFrame(onScroll); } }, { passive: true });
  addEventListener('resize',()=>{measureScroll();onScroll()},{passive:true});
  new ResizeObserver(()=>{measureScroll();if(!pending){pending=true;requestAnimationFrame(onScroll)}}).observe(document.body);
  measureScroll();onScroll();

  // Split headings into words so they can rise one by one
  const splitWords = (node, counter) => {
    for (const child of [...node.childNodes]) {
      if (child.nodeType === 3) {
        const frag = document.createDocumentFragment();
        for (const part of child.textContent.split(/(\s+)/)) {
          if (!part) continue;
          if (/^\s+$/.test(part)) { frag.appendChild(document.createTextNode(part)); continue; }
          const w = el('span', 'w');
          w.textContent = part;
          w.style.setProperty('--i', counter.n++);
          frag.appendChild(w);
        }
        child.replaceWith(frag);
      } else if (child.nodeName === 'EM') {
        // Keep the text on its gradient's own layer during the reveal.
        child.classList.add('w');
        child.style.setProperty('--i', counter.n++);
      } else if (child.nodeType === 1 && child.tagName !== 'BR') {
        splitWords(child, counter);
      }
    }
  };
  if (!still()) $$('h2').forEach(h => { if (h.closest('.reveal')) splitWords(h, { n: 0 }); });

  // Only local card tilt/glare and hero parallax follow the pointer; no global cursor cloud.
  const pointerMoves = [];

  // Hero: starfield canvas and floating orbs with pointer depth
  const overview = $('#overview');
  if (overview && !still()) {
    const c = el('canvas', '', overview);
    c.id = 'stars';
    c.setAttribute('aria-hidden', 'true');
    const ctx = c.getContext('2d');
    let W = 0, H = 0, stars = [], vis = true, raf = 0, wasStill = false, previousFrame = 0, lastDraw = 0;
    let overviewRect = null;
    const mouse = { x: -999, y: -999 };
    const size = () => {
      const r = overview.getBoundingClientRect();
      W = r.width; H = r.height;
      overviewRect = r;
      // Decorative dots retain their density; cap only the canvas backing resolution.
      const d = Math.max(.75, Math.min(1.5, devicePixelRatio || 1, Math.sqrt(1400000 / Math.max(1,W*H))));
      c.width = Math.ceil(W * d); c.height = Math.ceil(H * d);
      ctx.setTransform(d, 0, 0, d, 0, 0);
      const n = clamp(Math.round((W * H) / 14000), 24, 90);
      stars = Array.from({ length: n }, () => ({
        x: Math.random() * W, y: Math.random() * H,
        r: Math.random() * 1.6 + 0.4,
        vx: (Math.random() - 0.5) * 0.12, vy: -(Math.random() * 0.12 + 0.02),
        a: Math.random() * 0.5 + 0.2,
      }));
    };
    const draw = (step) => {
      ctx.clearRect(0, 0, W, H);
      for (const s of stars) {
        const dx = s.x - mouse.x, dy = s.y - mouse.y, d2 = dx * dx + dy * dy;
        if (d2 < 14400) { const f = (1 - Math.sqrt(d2) / 120) * 0.8; s.x += dx * f * 0.05 * step; s.y += dy * f * 0.05 * step; }
        s.x += s.vx * step; s.y += s.vy * step;
        if (s.y < -4) { s.y = H + 4; s.x = Math.random() * W; }
        if (s.x < -4) s.x = W + 4;
        if (s.x > W + 4) s.x = -4;
        ctx.beginPath();
        ctx.fillStyle = `rgba(105,54,238,${s.a})`;
        ctx.arc(s.x, s.y, s.r, 0, Math.PI * 2);
        ctx.fill();
      }
    };
    const tick = now => {
      raf = 0;
      if (!vis || document.hidden || still()) { previousFrame=lastDraw=0; return; }
      // Slow stars run at 30 updates/sec, independent of display refresh rate.
      // All interface movement and CSS transitions remain full refresh rate.
      if(!lastDraw || now-lastDraw>=31){
        const step=previousFrame?Math.min(3,(now-previousFrame)/16.667):1;
        previousFrame=lastDraw=now;draw(step);
      }
      raf=requestAnimationFrame(tick);
    };
    const stop=()=>{if(raf)cancelAnimationFrame(raf);raf=previousFrame=lastDraw=0};
    const resume=()=>{
      if(vis&&!document.hidden&&!still()){if(!raf)raf=requestAnimationFrame(tick)}
      else stop();
    };
    size();
    let resizePending=false;
    const queueSize=()=>{
      if(resizePending)return;resizePending=true;
      requestAnimationFrame(()=>{resizePending=false;size();resume()});
    };
    addEventListener('resize',queueSize,{passive:true});
    addEventListener('scroll',()=>{overviewRect=null},{passive:true});
    new IntersectionObserver(([e])=>{vis=e.isIntersecting;resume()}).observe(overview);
    document.addEventListener('visibilitychange',resume);
    new MutationObserver(resume).observe(root,{attributes:true,attributeFilter:['class']});
    reduce.addEventListener('change',resume);resume();
    pointerMoves.push(e=>{
      if(!vis)return;
      const r=overviewRect||(overviewRect=overview.getBoundingClientRect());
      mouse.x=e.clientX-r.left;mouse.y=e.clientY-r.top;
    });

    const orbs = [
      { w: 460, h: 460, l: '-8%', t: '-10%', c: '#8b5cf6', dx: 40, dy: -30, dur: 18, depth: 18 },
      { w: 340, h: 340, l: '72%', t: '18%', c: '#38bdf8', dx: -30, dy: 40, dur: 22, depth: -12 },
      { w: 260, h: 260, l: '40%', t: '55%', c: '#f472b6', dx: 25, dy: -50, dur: 15, depth: 26 },
    ].map(o => {
      const d = el('div', 'orb', overview);
      Object.assign(d.style, {
        width: o.w + 'px', height: o.h + 'px', left: o.l, top: o.t,
        background: `radial-gradient(circle at 35% 35%, ${o.c}, transparent 70%)`,
        animationDuration: o.dur + 's',
      });
      d.style.setProperty('--dx', o.dx + 'px');
      d.style.setProperty('--dy', o.dy + 'px');
      return { d, depth: o.depth };
    });
    pointerMoves.push(e => {
      if(!vis)return;
      const nx = e.clientX / innerWidth - 0.5, ny = e.clientY / innerHeight - 0.5;
      for (const o of orbs) o.d.style.translate = `${(nx * o.depth).toFixed(1)}px ${(ny * o.depth).toFixed(1)}px`;
    });
  }

  // Ticker strip between hero and features
  const features = $('#features');
  if (features) {
    const t = document.createElement('section');
    t.className = 'ticker';
    t.setAttribute('aria-hidden', 'true');
    const track = el('div', 'ticker-track', t);
    const items = ['Перевод на странице', 'Дуэт', 'ИИ рядом', 'Группы вкладок', 'Инкогнито «Обсидиан»', 'Темы оформления', 'Возврат вкладок', 'Разделить экран'];
    for (let k = 0; k < 2; k++) items.forEach(s => { el('span', '', track).textContent = s; });
    features.before(t);
  }

  // One pointer frame for hero, buttons, cards and showcase; read all geometry first.
  if(fine.matches){
    let frame=0,last=null,lastMag=null,lastCard=null,lastBrowser=null;
    const showcase=$('#showcase'),browser=showcase&&$('.browser',showcase);
    const clear=()=>{
      if(lastMag)lastMag.style.translate='';
      if(lastCard)lastCard.style.transform='';
      if(lastBrowser){lastBrowser.style.transform='';lastBrowser.classList.remove('tilting')}
      lastMag=lastCard=lastBrowser=null;
    };
    const paint=()=>{
      frame=0;
      if(!last||still()||document.hidden){clear();return}
      const e=last, t=e.target instanceof Element?e.target:null;
      const mag=t?.closest('.cta,.secondary,#nav a,footer a,.brand');
      const card=t?.closest('.tools article');
      const box=showcase&&t&&showcase.contains(t)?showcase:null;
      const mr=mag?.getBoundingClientRect(),cr=card?.getBoundingClientRect(),br=box?.getBoundingClientRect();
      pointerMoves.forEach(fn=>fn(e));
      if(lastMag&&lastMag!==mag)lastMag.style.translate='';
      if(lastCard&&lastCard!==card)lastCard.style.transform='';
      if(lastBrowser&&!br){lastBrowser.style.transform='';lastBrowser.classList.remove('tilting')}
      lastMag=mag;lastCard=card;lastBrowser=br?browser:null;
      if(mr){
        const isButton=mag.matches('.cta,.secondary');
        const value=((e.clientX-mr.left-mr.width/2)*(isButton ? .18 : .12)).toFixed(1)+'px '+((e.clientY-mr.top-mr.height/2)*(isButton ? .25 : .2)).toFixed(1)+'px';
        if(mag.style.translate!==value)mag.style.translate=value;
      }
      if(cr){
        const x=(e.clientX-cr.left)/Math.max(1,cr.width),y=(e.clientY-cr.top)/Math.max(1,cr.height);
        card.style.setProperty('--gx',(x*100).toFixed(1)+'%');card.style.setProperty('--gy',(y*100).toFixed(1)+'%');
        card.style.transform='perspective(900px) rotateX('+((.5-y)*5).toFixed(2)+'deg) rotateY('+((x-.5)*7).toFixed(2)+'deg)';
      }
      if(br&&browser){
        const x=(e.clientX-br.left)/Math.max(1,br.width),y=(e.clientY-br.top)/Math.max(1,br.height);
        browser.style.setProperty('--gx',(x*100).toFixed(1)+'%');browser.style.setProperty('--gy',(y*100).toFixed(1)+'%');
        browser.style.transform='perspective(1400px) rotateX('+((.5-y)*4).toFixed(2)+'deg) rotateY('+((x-.5)*6).toFixed(2)+'deg)';
        if(!browser.classList.contains('tilting'))browser.classList.add('tilting');
      }
    };
    addEventListener('pointermove',e=>{if(still()||document.hidden)return;last=e;if(!frame)frame=requestAnimationFrame(paint)},{passive:true});
    const reset=()=>{if(frame)cancelAnimationFrame(frame);frame=0;last=null;clear()};
    addEventListener('pointerout',e=>{if(!e.relatedTarget)reset()});
    addEventListener('blur',reset);document.addEventListener('visibilitychange',()=>{if(document.hidden)reset()});
    reduce.addEventListener('change',()=>{if(still())reset()});
    new MutationObserver(()=>{if(still())reset()}).observe(root,{attributes:true,attributeFilter:['class']});
  }

  // Press ripples
  document.addEventListener('pointerdown', e => {
    if (still()) return;
    const host = e.target.closest('.cta, .secondary, .swatches button > b, details summary');
    if (!host) return;
    const r = host.getBoundingClientRect();
    const s = Math.max(r.width, r.height) * 2.2;
    const rip = el('span', 'ripple', host);
    Object.assign(rip.style, {
      width: s + 'px', height: s + 'px',
      left: (e.clientX - r.left - s / 2) + 'px', top: (e.clientY - r.top - s / 2) + 'px',
    });
    rip.addEventListener('animationend', () => rip.remove(), {once:true});setTimeout(()=>rip.remove(),900);
  });

  // Theme change: colour wash from the chosen swatch
  const wash = el('div', '', document.body);
  wash.id = 'wash';
  wash.setAttribute('aria-hidden', 'true');
  let washTimer = 0;
  document.addEventListener('click', e => {
    const btn = e.target.closest('.swatches button');
    if (!btn || still()) return;
    const b = btn.querySelector('b');
    const r = b.getBoundingClientRect();
    wash.style.setProperty('--wx', (r.left + r.width / 2) + 'px');
    wash.style.setProperty('--wy', (r.top + r.height / 2) + 'px');
    wash.style.setProperty('--wc', getComputedStyle(b).backgroundColor);
    wash.classList.add('on');
    clearTimeout(washTimer);
    washTimer = setTimeout(() => wash.classList.remove('on'), 850);
  });

  // Download: burst of sparks from the button
  document.addEventListener('click', e => {
    const a = e.target.closest('a.cta[download]');
    if (!a || still()) return;
    const r = a.getBoundingClientRect();
    const cx = r.left + r.width / 2, cy = r.top + r.height / 2;
    const colors = ['#8043fc', '#b168ff', '#ffffff', '#d6c2ff', '#5a2de2'];
    for (let i = 0; i < 36; i++) {
      const s = el('i', 'spark', document.body);
      s.style.background = colors[i % colors.length];
      s.style.left = cx + 'px';
      s.style.top = cy + 'px';
      const ang = Math.random() * Math.PI * 2;
      const dist = 60 + Math.random() * 120;
      const dx = Math.cos(ang) * dist, dy = Math.sin(ang) * dist - 40;
      s.animate([
        { transform: 'translate(-50%,-50%) scale(1)', opacity: 1 },
        { transform: `translate(calc(-50% + ${dx}px), calc(-50% + ${dy + 120}px)) scale(.4) rotate(${dx}deg)`, opacity: 0 },
      ], { duration: 900 + Math.random() * 500, easing: 'cubic-bezier(.2,.7,.3,1)', fill: 'forwards' })
        .onfinish = () => s.remove();
    }
  });

  // Count-up numbers when they scroll into view
  const countUp = node => {
    const end = Number(node.dataset.count);
    const start = performance.now();
    const step = t => {
      const k = Math.min(1, (t - start) / 900);
      if(still()){node.textContent=String(end);return;}node.textContent = Math.round(end * (1 - Math.pow(1 - k, 3)));
      if (k < 1) requestAnimationFrame(step);
    };
    requestAnimationFrame(step);
  };
  const io = new IntersectionObserver(entries => entries.forEach(e => {
    if (e.isIntersecting) { countUp(e.target); io.unobserve(e.target); }
  }), { threshold: 0.6 });
  $$('[data-count]').forEach(node => {
    if (still()) return;
    io.observe(node);
  });
})();

// ---------- v3: scroll-linked, dividers, magnetic links ----------
(() => {
  'use strict';
  const root = document.documentElement;
  const reduce = matchMedia('(prefers-reduced-motion: reduce)');
  const fine = matchMedia('(hover: hover) and (pointer: fine)');
  const still = () => reduce.matches || root.classList.contains('paused');
  const $ = (s, c = document) => c.querySelector(s);
  const $$ = (s, c = document) => [...c.querySelectorAll(s)];
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v));

  // Brand and swatch indices are styled by CSS; nothing to prepare for them.
  if (still()) {
    // Honour reduced motion/pause: no scroll-linked motion at all.
    return;
  }

  // Drawn dividers before major sections
  const draws = [];
  ['.tools', '#themes', '#privacy', '#faq'].forEach(sel => {
    const s = $(sel);
    if (!s) return;
    const d = document.createElement('div');
    d.className = 'draw';
    d.setAttribute('aria-hidden', 'true');
    s.before(d);
    draws.push(d);
  });
  const drawIO = new IntersectionObserver(entries => entries.forEach(e => {
    if (e.isIntersecting) { e.target.classList.add('in'); drawIO.unobserve(e.target); }
  }), { threshold: 0.5 });
  draws.forEach(d => drawIO.observe(d));

  // Scroll-linked motion: header hide, showcase lift, hero fade, depth parallax
  const header = $('header');
  const showcase = $('#showcase');
  const intro = $('#overview .intro');
  const depth = [[$('.finish h2'), 0.06]].filter(([e]) => e);
  const privacy = $('#privacy'), obsidian = $('.obsidian'), shield = $('.glass-shield');
  let lastY = scrollY, hidden = false, ticking = false;

  const reset = () => {
    header.style.translate = '';
    if (showcase) showcase.style.translate = '';
    if (intro) { intro.style.opacity = ''; intro.style.translate = ''; }
    for (const [e] of depth) e.style.translate = '';
    if (obsidian) obsidian.style.translate = '';
    if (shield) shield.style.removeProperty('--shield-drift');
  };

  const onScroll = () => {
    ticking = false;
    if (still()) { reset(); hidden=false; return; }
    const y = scrollY, vh = innerHeight;
    if (y > lastY && y > 200 && !hidden && !header.contains(document.activeElement)) { hidden = true; header.style.translate = '0 -100%'; }
    else if (y < lastY - 4 && hidden) { hidden = false; header.style.translate = ''; }
    lastY = y;
    if (showcase) {
      const p = clamp((vh - showcase.getBoundingClientRect().top) / (vh * 0.9), 0, 1);
      showcase.style.translate = `0 ${((1 - p) * 70).toFixed(1)}px`;
    }
    if (intro) {
      const p = clamp(y / (vh * 0.8), 0, 1);
      intro.style.opacity = (1 - p * 0.85).toFixed(3);
      intro.style.translate = `0 ${(-p * 90).toFixed(1)}px`;
    }
    // Bounded local motion keeps the emblem within its frame.
    if (privacy && obsidian && shield) {
      const r = privacy.getBoundingClientRect();
      const p = clamp((r.top + r.height / 2 - vh / 2) / Math.max(1, vh / 2), -1, 1);
      obsidian.style.translate = '0 ' + (p * 12).toFixed(1) + 'px';
      shield.style.setProperty('--shield-drift', (-p * 8).toFixed(1) + 'px');
    }
    for (const [e, k] of depth) {
      const r = e.getBoundingClientRect();
      e.style.translate = `0 ${((r.top + r.height / 2 - vh / 2) * k).toFixed(1)}px`;
    }
  };
  const queueScroll = () => { if (!ticking) { ticking = true; requestAnimationFrame(onScroll); } };
  addEventListener('scroll', queueScroll, {passive:true});
  addEventListener('resize', queueScroll, {passive:true});
  reduce.addEventListener('change', queueScroll);
  new MutationObserver(queueScroll).observe(root,{attributes:true,attributeFilter:['class']});
  onScroll();


})();

// ---------- v4: scroll cue ----------
(() => {
  'use strict';
  const reduce = matchMedia('(prefers-reduced-motion: reduce)');
  const overview = document.querySelector('#overview');
  if (!overview || reduce.matches) return;
  const cue = document.createElement('a');
  cue.className = 'cue';
  cue.href = '#features';
  cue.innerHTML = '<span aria-hidden="true">↓</span>Листайте';
  overview.appendChild(cue);
  addEventListener('scroll', () => { cue.hidden = scrollY > 120; }, { passive: true });
})();

// ---------- v5: stagger indices for FAQ and tour ----------
(() => {
  'use strict';
  if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  document.querySelectorAll('#faq details').forEach((e, i) => e.style.setProperty('--i', i));
  document.querySelectorAll('.tour .choices article').forEach((e, i) => e.style.setProperty('--i', i));
})();

// Continuous decorative layers are idle outside the viewport or a visible tab.
(() => {
  const root=document.documentElement;
  const refresh=()=>root.classList.toggle('motionBackground',document.hidden);
  document.addEventListener('visibilitychange',refresh);refresh();
  const io=new IntersectionObserver(entries=>{
    for(const e of entries)e.target.classList.toggle('motionOffscreen',!e.isIntersecting);
  },{rootMargin:'32px'});
  for(const e of document.querySelectorAll('#overview,.ticker,.themes,.cue'))io.observe(e);
})();
