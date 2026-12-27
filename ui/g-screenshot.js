'use strict';
const glassScreenshot=(()=>{
    let seq=0,shot=null,watch=null,timer=0,restoreFocus=null;
    const full=()=>[0,0,10000,10000];
    const fields=['Left','Top','Right','Bottom'];
    function discard(focus=false){
        const s=shot;shot=null;
        watch?.disconnect();watch=null;clearTimeout(timer);
        if(s)host('screenshotDiscard',{request:s.request});
        if(focus&&restoreFocus?.isConnected)restoreFocus.focus({preventScroll:true});
        restoreFocus=null;
    }
    function good(s){
        const tab=active();
        return shot===s&&activeTabId===s.tabId&&tab?.uri===s.uri&&!tab.isLoading&&!tab.failure;
    }
    function open(fullPage=false){
        if(!isDesktop||!window.chrome?.webview)return;
        const tab=active();
        if(!tab||tab.home||tab.isLoading||tab.failure||activeTabId<=0||!web(tab.uri)){
            dismiss();toast('Откройте сайт и дождитесь его загрузки.');return;
        }
        discard();
        restoreFocus=$('glassCommandButton')||$('logo')||document.querySelector('[data-act=menu]');
        dismiss();
        const s={request:++seq,tabId:activeTabId,uri:tab.uri,rect:full(),waiting:true,busy:false,fullPage:!!fullPage};
        shot=s;
        timer=setTimeout(()=>{if(shot===s&&s.waiting){discard();toast('Не удалось получить снимок. Попробуйте ещё раз.')}},fullPage?20000:9000);
        // Let the menu close and its native WebView clipping update before capture.
        requestAnimationFrame(()=>requestAnimationFrame(()=>{
            if(!good(s)||modal){if(shot===s)discard();return;}
            host('screenshotCapture',{tabId:s.tabId,request:s.request,full:s.fullPage});
        }));
    }
    function render(s,args){
        const cropped=fields.map((key,i)=>`<label>${['Слева','Сверху','Справа','Снизу'][i]} <input id="shot${key}" aria-label="${['Левая граница','Верхняя граница','Правая граница','Нижняя граница'][i]}, в процентах" type="number" min="0" max="100" step="1" value="${i>1?100:0}"></label>`).join('');
        dialog('quickShot',s.fullPage?'Снимок всей страницы':'Быстрый скриншот','camera',
            `<p class="shotIntro">${s.fullPage?'Снимок всей страницы (без прокрутки).':'Снимок видимой части вкладки.'} Выделите область мышью или задайте границы в процентах. Ничего не отправляется.</p>
              <div class="shotStage"><div id="shotMedia"><img id="shotImage" alt="Предпросмотр снимка страницы" draggable="false"><span id="shotCrop" aria-hidden="true"></span></div></div>
              <details class="shotCoordinates"><summary>Задать границы вручную</summary><div>${cropped}</div></details>
              <p id="shotNotice" role="status"></p><div class="shotActions">
                <button id="shotReset">Весь снимок</button><button id="shotOCR">Распознать текст</button><button id="shotCopy">Копировать PNG</button><button id="shotSave" class="primary">Сохранить PNG…</button>
              </div>`);
        if(modal!=='quickShot'||!$('shotImage')){discard();return;}
        const image=$('shotImage'),media=$('shotMedia');
        image.src=args.preview;
        let drag=null;
        const position=e=>{
            const b=image.getBoundingClientRect();
            const p=(n,lo,w)=>Math.max(0,Math.min(10000,Math.round((n-lo)/Math.max(w,1)*10000)));
            return [p(e.clientX,b.left,b.width),p(e.clientY,b.top,b.height)];
        };
        function refresh(){
            const [l,t,r,b]=s.rect, valid=r>l&&b>t;
            $('shotCrop').hidden=!valid;
            if(valid){
                Object.assign($('shotCrop').style,{left:l/100+'%',top:t/100+'%',width:(r-l)/100+'%',height:(b-t)/100+'%'});
                const w=Math.ceil(r*args.width/10000)-Math.floor(l*args.width/10000);
                const h=Math.ceil(b*args.height/10000)-Math.floor(t*args.height/10000);
                $('shotNotice').textContent=w+' × '+h+' пкс';
            }else $('shotNotice').textContent='Правая и нижняя границы должны быть дальше левой и верхней.';
            $('shotOCR').disabled=$('shotCopy').disabled=$('shotSave').disabled=s.busy||!valid;
        }
        function coords(){fields.forEach((key,i)=>{$('shot'+key).value=Math.round(s.rect[i]/100)});refresh()}
        fields.forEach(key=>$('shot'+key).oninput=()=>{
            s.rect=fields.map(key=>{
                const n=$('shot'+key).valueAsNumber;
                return Number.isFinite(n)?Math.min(10000,Math.max(0,Math.round(n*100))):0;
            });
            refresh();
        });
        media.onpointerdown=e=>{
            if(s.busy||e.button!==0||!e.isPrimary||!image.complete||!image.naturalWidth)return;
            e.preventDefault();drag={from:position(e),rect:s.rect.slice()};media.setPointerCapture(e.pointerId);
        };
        media.onpointermove=e=>{
            if(!drag||!media.hasPointerCapture(e.pointerId))return;
            const [x,y]=position(e),[a,b]=drag.from;
            s.rect=[Math.min(x,a),Math.min(y,b),Math.max(x,a),Math.max(y,b)];coords();
        };
        media.onpointerup=e=>{
            if(!drag||!media.hasPointerCapture(e.pointerId))return;
            if(s.rect[2]-s.rect[0]<10||s.rect[3]-s.rect[1]<10)s.rect=drag.rect;
            drag=null;coords();
        };
        media.onlostpointercapture=()=>{if(drag){s.rect=drag.rect;drag=null;coords()}};
        $('shotReset').onclick=()=>{s.rect=full();coords()};
        const send=message=>{
            if(!good(s)){dismiss();discard();toast('Вкладка изменилась. Сделайте новый снимок.');return;}
            const [left,top,right,bottom]=s.rect;
            if(s.busy||left>=right||top>=bottom)return;
            s.busy=true;refresh();host(message,{request:s.request,left,top,right,bottom});
        };
        $('shotOCR').onclick=()=>send('arcShotOcr');
        $('shotCopy').onclick=()=>send('screenshotCopy');
        $('shotSave').onclick=()=>send('screenshotSave');
        s.enable=refresh;refresh();
        $('dialog').querySelector('[data-act=dismiss]')?.focus({preventScroll:true});
        watch=new MutationObserver(()=>{
            if(modal!=='quickShot'||!$('shotImage'))discard(modal==='');
        });
        watch.observe($('dialog'),{childList:true});
        if(typeof glassCommand!=='undefined')glassCommand.tip('screenshot', $('dialog').querySelector('.dialogHead'));
    }
    function event(message,args){
        if(message!=='screenshotResult'&&message!=='screenshotExported')return false;
        const s=shot;
        if(!s||s.request!==args.request)return true;
        if(message==='screenshotResult'){
            if(args.error){
                if(modal==='quickShot')dismiss();
                discard(true);toast(args.error);return true;
            }
            if(!good(s)||!s.waiting||modal){discard();return true;}
            clearTimeout(timer);
            if(!/^data:image\/jpeg;base64,[A-Za-z0-9+/=]+$/.test(args.preview)||args.preview.length>6000000||
               !Number.isInteger(args.width)||!Number.isInteger(args.height)||args.width<2||args.height<2){
                discard();toast('Не удалось открыть предпросмотр.');return true;
            }
            s.waiting=false;render(s,args);return true;
        }
        if(modal==='quickShot'){
            s.busy=false;s.enable?.();
            if(args.error||args.text)$('shotNotice').textContent=args.error||args.text;
            if(typeof args.ocrText==='string'&&args.ocrText){
                let field=$('shotOCRText');
                if(!field){field=document.createElement('textarea');field.id='shotOCRText';field.setAttribute('aria-label','Распознанный текст');field.rows=5;field.style.width='100%';$('shotNotice').after(field)}
                field.value=args.ocrText;field.focus();field.select();
            }
        }
        return true;
    }
    return {open,event};
})();
