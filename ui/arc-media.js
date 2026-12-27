 'use strict';
const glassMedia=(()=>{
 let seq=0,request=0,timer=0,stamp='',tabRows=[];
 function refresh(){
   if(modal!=='glassMedia'||!$('glassMediaList')){clearInterval(timer);return}
   if(document.hidden)return;
   host('mediaCenterScan',{request:++seq});request=seq;
 }
 function render(){
   const list=$('glassMediaList');if(!list||modal!=='glassMedia')return;
   const rows=tabRows.filter(v=>tabs.get(v.id)?.uri===v.uri);
   const html=rows.map(v=>{
      const t=tabs.get(v.id);
      return '<div class="mediaCard"><div class="mediaCaption">'+tabIcon(t)+'<div><b>'+h(t.title||domain(v.uri))+'</b><small>'+h(domain(v.uri))+'</small></div></div><div class="mediaControls">'+
       '<button data-media="open" data-id="'+v.id+'">Перейти</button>'+
       (v.available?'<button data-media="'+(v.playing?'pause':'play')+'" data-id="'+v.id+'">'+(v.playing?'Пауза':'Играть')+'</button>':'')+
       '<button data-media="mute" data-id="'+v.id+'">'+(v.muted?'Включить звук':'Выключить звук')+'</button>'+
       (v.video||v.pip?'<button data-media="pip" data-id="'+v.id+'">'+(v.pip?'Закрыть PiP':'Поверх окон')+'</button>':'')+'</div></div>';
   }).join('')||'<p class="muted">В проверенных вкладках нет доступного плеера. Вложенные плееры могут требовать управления на самом сайте.</p>';
   if(html!==stamp){const focus=document.activeElement, key=list.contains(focus)?[focus.dataset.media,focus.dataset.id]:null;list.innerHTML=html;stamp=html;
      if(key)list.querySelector('[data-media="'+key[0]+'"][data-id="'+Number(key[1])+'"]')?.focus({preventScroll:true});}
 }
 function open(){
   if(modal)dismiss();
   dialog('glassMedia','Медиацентр','volume-2','<p>Плееры этого окна: пауза, звук и настоящее видео поверх окон. Спящие вкладки не пробуждаются. Вложенные плееры могут быть ограничены.</p><div id="glassMediaList"><p>Проверяем вкладки…</p></div><button id="glassMediaRefresh">Обновить</button><button id="glassMediaEco">Фоновые ресурсы</button><p id="glassMediaEcoState"></p>');
   if(!$('glassMediaList'))return;
   clearInterval(timer);stamp='';tabRows=[];
   $('glassMediaRefresh').onclick=refresh;
   const updateEco=()=>{$('glassMediaEcoState').textContent=pref.pc.eco?'Ограничение включено: неактивные вкладки приостанавливаются через 2 минуты.':'Ограничение выключено; обычный автосон: '+(pref.pc.rest?pref.pc.rest+' мин':'выключен');$('glassMediaEco').textContent=(pref.pc.eco?'Выключить':'Включить')+' ограничение фоновых ресурсов'};
   $('glassMediaEco').onclick=()=>{if(incognito)return toast('Настройка доступна в обычном режиме.');perfAction('eco');updateEco()};updateEco();
   $('glassMediaList').onclick=e=>{
     const b=e.target.closest('button[data-media]');if(!b)return;
     const v=tabRows.find(x=>x.id===Number(b.dataset.id));if(!v||tabs.get(v.id)?.uri!==v.uri)return;
     const command=b.dataset.media;
     if(command==='open'||command==='pip'){
       dismiss();switchToTab(v.id);
       if(command==='pip')requestAnimationFrame(()=>requestAnimationFrame(()=>{if(activeTabId===v.id&&active()?.uri===v.uri)host('floatVideo',{tabId:v.id})}));
     }else if(['play','pause','mute'].includes(command)){host('mediaCenterControl',{tabId:v.id,command,uri:v.uri});setTimeout(refresh,400)}
   };
   refresh();timer=setInterval(refresh,5000);
 }
 function event(m,a){
   if(m!=='mediaCenterState')return false;
   if(a.request===1999999){window.topbar?.media(a.rows||[]);return true}
   if(modal==='glassMedia'&&Array.isArray(a.rows)&&a.request<=request&&a.request>0){tabRows=a.rows;render()}return true;
 }
 return {open,event};
})();
const glassPdf=(()=>{
 let task=null,doc=null,fileKey='',marks=[],page=1,token=0,renderTask=null,observer=null;
 const validMark=m=>m&&Number.isInteger(m.page)&&m.page>=1&&m.page<=200&&typeof m.note==='string'&&m.note.length<=1000&&(!m.rect||(Array.isArray(m.rect)&&m.rect.length===4&&m.rect.every(x=>Number.isFinite(x)&&x>=0&&x<=1)&&m.rect[2]>m.rect[0]&&m.rect[3]>m.rect[1]));
 function close(){
   ++token;try{renderTask?.cancel()}catch{}renderTask=null;
   if(task)task.destroy().catch(()=>{});
   task=null;doc=null;marks=[];fileKey='';observer?.disconnect();observer=null;
 }
 function state(s){if($('glassPdfStatus'))$('glassPdfStatus').textContent=s}
 function refreshMarks(){
   const layer=$('glassPdfMarks'),list=$('glassPdfNotes');if(!layer||!list)return;
   layer.replaceChildren();list.replaceChildren();
   marks.forEach((m,i)=>{
     if(m.page!==page)return;
     if(m.rect){const n=document.createElement('span'),[x,y,r,b]=m.rect;n.className='pdfMark';Object.assign(n.style,{left:x*100+'%',top:y*100+'%',width:(r-x)*100+'%',height:(b-y)*100+'%'});layer.append(n)}
     const item=document.createElement('div'),txt=document.createElement('span'),del=document.createElement('button');
     txt.textContent=m.note||'Выделение';del.textContent='Удалить';del.onclick=()=>{marks.splice(i,1);refreshMarks()};item.append(txt,del);list.append(item);
   });
   if(!list.children.length)list.textContent='Нет заметок на странице.';
 }
 async function view(n){
   if(!doc||n<1||n>doc.numPages||modal!=='glassPdf')return;
   const id=++token;try{renderTask?.cancel()}catch{}renderTask=null;
   page=n;state('Рисуем страницу…');
   try{
     const p=await doc.getPage(n);if(id!==token||modal!=='glassPdf')return;
     const base=p.getViewport({scale:1}),scale=Math.min(2,1100/base.width,1700/base.height,Math.sqrt(2400000/(base.width*base.height)));
     if(!Number.isFinite(scale)||scale<=0)throw Error();
     const vp=p.getViewport({scale}),canvas=$('glassPdfCanvas');
     canvas.width=Math.ceil(vp.width);canvas.height=Math.ceil(vp.height);
     renderTask=p.render({canvasContext:canvas.getContext('2d',{alpha:false}),viewport:vp});
     await renderTask.promise;if(id!==token||modal!=='glassPdf')return;
     $('glassPdfPage').textContent='Страница '+page+' / '+doc.numPages;
     $('glassPdfPrev').disabled=page===1;$('glassPdfNext').disabled=page===doc.numPages;
     $('glassPdfStage').hidden=false;$('glassPdfTools').hidden=false;
     refreshMarks();state('Файл на этом компьютере; выделения не изменяют оригинал. '+(incognito?'При закрытии заметки исчезнут.':'Перед закрытием сохраните JSON, иначе заметки исчезнут.'));
     p.cleanup();
   }catch(e){if(id===token)state('Не удалось показать страницу. '+(e?.name==='PasswordException'?'Файл защищён паролем.':''))}
 }
 async function load(file){
   if(!file||!/[.]pdf$/i.test(file.name)||file.size>20*1024*1024){state('Выберите PDF до 20 МБ.');return}
   ++token;try{renderTask?.cancel()}catch{};if(task)task.destroy().catch(()=>{});
   fileKey='';marks=[];doc=null;const id=token;
   $('glassPdfStage').hidden=true;$('glassPdfTools').hidden=true;
   state('Читаем локальный PDF…');
   try{
      const data=new Uint8Array(await file.arrayBuffer());if(id!==token)return;
      const hash=await crypto.subtle.digest('SHA-256',data);if(id!==token)return;
      const pdf=await import('./pdf/pdf.js');if(id!==token)return;
      pdf.GlobalWorkerOptions.workerSrc=new URL('./pdf/worker.js',location.href).href;
      task=pdf.getDocument({data,isEvalSupported:false,useWasm:false,disableFontFace:true});
      const next=await task.promise;if(id!==token)return;
      if(next.numPages<1||next.numPages>200){task.destroy().catch(()=>{});task=null;state('Поддерживается до 200 страниц.');return}
      doc=next;fileKey=Array.from(new Uint8Array(hash),v=>v.toString(16).padStart(2,'0')).join('');view(1);
   }catch(e){if(id===token)state(e?.name==='PasswordException'?'PDF защищён паролем.':'Не удалось прочитать PDF.')}
 }
 function open(){
   if(modal)dismiss();close();
   dialog('glassPdf','PDF и заметки','file','<label class="mediaFile">Локальный PDF<input id="glassPdfFile" type="file" accept=".pdf,application/pdf"></label><p id="glassPdfStatus" role="status">PDF до 20 МБ и 200 страниц. Ничего не отправляется.</p><div id="glassPdfTools" hidden><div class="line"><button id="glassPdfPrev">Назад</button><b id="glassPdfPage"></b><button id="glassPdfNext">Далее</button></div><p>Проведите мышью по странице, чтобы выделить область.</p><div class="line"><input id="glassPdfNote" maxlength="1000" placeholder="Заметка к странице" aria-label="Заметка к странице"><button id="glassPdfAdd">Добавить</button></div><div id="glassPdfNotes"></div>'+(!incognito?'<button id="glassPdfSave">Сохранить заметки JSON…</button><label class="mediaFile">Загрузить заметки<input id="glassPdfImport" type="file" accept=".json,application/json"></label>':'<p>В инкогнито заметки только в этом окне до закрытия.</p>')+'</div><div id="glassPdfStage" hidden><div id="glassPdfSheet"><canvas id="glassPdfCanvas" aria-label="Страница PDF"></canvas><div id="glassPdfMarks"></div></div></div>');
   if(!$('glassPdfFile'))return;
   $('glassPdfFile').onchange=e=>load(e.target.files[0]);$('glassPdfPrev').onclick=()=>view(page-1);$('glassPdfNext').onclick=()=>view(page+1);
   $('glassPdfAdd').onclick=()=>{if(!doc||marks.length>=200)return;const input=$('glassPdfNote'),note=input.value.trim();if(note){marks.push({page,note});input.value='';refreshMarks()}};
   const sheet=$('glassPdfSheet');let origin=null;
   const point=e=>{const b=sheet.getBoundingClientRect();return [Math.max(0,Math.min(1,(e.clientX-b.left)/b.width)),Math.max(0,Math.min(1,(e.clientY-b.top)/b.height))]};
   sheet.onpointerdown=e=>{if(doc&&e.button===0&&e.isPrimary){origin=point(e);sheet.setPointerCapture(e.pointerId)}};
   sheet.onpointerup=e=>{if(!origin)return;const [x,y]=origin,[r,b]=point(e);origin=null;if(marks.length>=200||Math.abs(x-r)<.004||Math.abs(y-b)<.004)return;marks.push({page,note:'',rect:[Math.min(x,r),Math.min(y,b),Math.max(x,r),Math.max(y,b)]});refreshMarks()};
   sheet.onlostpointercapture=()=>{origin=null};
   if(!incognito){
      $('glassPdfSave').onclick=()=>{if(fileKey&&doc)host('savePdfMarks',{data:JSON.stringify({format:'glass-pdf-marks-v1',fileKey,marks})})};
      $('glassPdfImport').onchange=async e=>{const f=e.target.files[0];if(!f||f.size>500000||!fileKey)return;const key=fileKey;try{const data=JSON.parse(await f.text());if(modal!=='glassPdf'||fileKey!==key)return;if(data.format!=='glass-pdf-marks-v1'||data.fileKey!==key||!Array.isArray(data.marks)||data.marks.length>200||!data.marks.every(m=>validMark(m)&&m.page<=doc.numPages)){state('Заметки не соответствуют открытому PDF.');return}marks=data.marks.map(m=>({page:m.page,note:m.note,...(m.rect?{rect:m.rect.slice()}:{} )}));refreshMarks();state('Заметки загружены из файла.')}catch{state('Не удалось прочитать файл заметок.')}};
   }
   observer=new MutationObserver(()=>{if(modal!=='glassPdf'||!$('glassPdfFile'))close()});observer.observe($('dialog'),{childList:true});
 }
 return {open};
})();
