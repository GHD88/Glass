'use strict';
// A locally selected password export is deliberately parsed without storage or network access.
const glassPasswordCsv=(()=>{
    const maxFile=3*1024*1024,maxRows=5000;
    function parseCsv(text){
        const rows=[];let row=[],field='',quoted=false,closed=false,started=false;
        function push(){
            if(row.length>=32||field.length>16384)throw Error('Слишком много столбцов или слишком длинное поле CSV.');
            row.push(field);field='';closed=false;started=false;
        }
        function line(){
            push();
            if(row.some(value=>value!=='')){
                if(rows.length>=maxRows+1)throw Error('Разделите файл на части до 5 000 записей.');
                rows.push(row);
            }
            row=[];
        }
        for(let i=0;i<text.length;i++){
            const ch=text[i];
            if(quoted){
                if(ch==='"'&&text[i+1]==='"'){field+='"';i++;}
                else if(ch==='"'){quoted=false;closed=true;}
                else field+=ch;
            }else if(ch===',')push();
            else if(ch==='\r'||ch==='\n'){if(ch==='\r'&&text[i+1]==='\n')i++;line();}
            else if(ch==='"'&&!started&&!closed){started=true;quoted=true;}
            else if(ch==='"'||closed)throw Error('Некорректный формат CSV.');
            else{started=true;field+=ch;}
            if(field.length>16384)throw Error('Слишком длинное поле CSV.');
        }
        if(quoted)throw Error('В CSV есть незакрытое поле в кавычках.');
        if(row.length||started||closed)line();
        return rows;
    }
    function parse(text){
        const rows=parseCsv(text.replace(/^\uFEFF/,''));
        if(!rows.length)throw Error('CSV-файл пуст.');
        const header=rows.shift().map(x=>x.trim().toLowerCase());
        const required=['url','username','password'];
        const columns=required.map(key=>header.indexOf(key));
        if(columns.some((i,at)=>i<0||i!==header.lastIndexOf(required[at])))throw Error('Нужен CSV из Chrome или Edge с колонками url, username и password.');
        let invalid=0;const items=[];
        for(const row of rows){
            const [url,login,secret]=columns.map(i=>row[i]);
            if(row.length!==header.length||!url||url.length>2048||!login||!login.trim()||login.length>320||
               !secret||secret.length>1024||/[\u0000-\u001f\u007f]/.test(url+login)||secret.includes('\u0000')){
                invalid++;continue;
            }
            let origin='';
            try{const parsed=new URL(url.trim());if(parsed.protocol==='https:'&&!parsed.username&&!parsed.password&&parsed.origin.length<=250)origin=parsed.origin;}catch{}
            if(!origin){invalid++;continue;}
            items.push({origin,login,secret});
        }
        return {items,invalid};
    }
    async function read(file){
        if(!file||!file.name.toLowerCase().endsWith('.csv'))throw Error('Выберите CSV-файл.');
        if(file.size<1||file.size>maxFile)throw Error('Выберите непустой CSV-файл до 3 МБ.');
        const bytes=new Uint8Array(await file.arrayBuffer());
        try{
            let text;
            try{text=new TextDecoder('utf-8',{fatal:true}).decode(bytes);}
            catch{throw Error('Сохраните CSV в кодировке UTF-8.');}
            return parse(text);
        }finally{bytes.fill(0);}
    }
    function plan(batch,accounts){
        const key=row=>JSON.stringify([row.origin,row.login]);
        const saved=new Set(accounts.map(key)),seen=new Map(),clashing=new Set();
        let duplicates=0;
        for(const row of batch.items){
            const id=key(row);
            if(saved.has(id)){duplicates++;continue;}
            if(seen.has(id)){
                if(seen.get(id).secret!==row.secret)clashing.add(id);
                duplicates++;continue;
            }
            seen.set(id,row);
        }
        for(const id of clashing){seen.delete(id);duplicates++;}
        return {items:[...seen.values()],conflicts:duplicates,invalid:batch.invalid};
    }
    function attach({node,accounts,isCurrent,fits,save}){
        const button=document.createElement('button');button.type='button';button.className='secondary';
        button.id='importPasswordCsv';button.textContent='Импорт CSV из Chrome или Edge';
        const list=node.querySelector('#credentialList');
        if(list)list.before(button);else node.append(button);
        let panel=null,serial=0;
        button.onclick=()=>{
            serial++;
            panel?.remove();
            panel=document.createElement('div');panel.className='credentialImport';
            panel.innerHTML='<p>Выберите CSV, который вы сами экспортировали из Chrome или Edge. В исходном файле пароли не защищены: не отправляйте его и удалите после импорта.</p><p>Новые записи будут доступны в «Паролях Glass» на подключённых к этому аккаунту устройствах. Нажмите «Заполнить» на том же HTTPS-сайте. Существующие записи не заменяются, а пароли, сохранённые только WebView2, здесь не появятся.</p><label>CSV-файл <input type="file" id="passwordCsvFile" accept=".csv,text/csv"></label><p id="passwordCsvStatus" role="status"></p><button type="button" class="secondary" id="cancelPasswordCsv">Закрыть</button><button type="button" class="primary" id="confirmPasswordCsv" hidden>Импортировать</button>';
            button.after(panel);
            const view=panel,pick=view.querySelector('input'),status=view.querySelector('[role=status]'),ok=view.querySelector('#confirmPasswordCsv');
            let pending=null,previewAccounts=null;
            const live=()=>view.isConnected&&panel===view&&isCurrent();
            view.querySelector('#cancelPasswordCsv').onclick=()=>{serial++;pending=null;previewAccounts=null;view.remove();button.focus()};
            function preview(){
                previewAccounts=accounts();
                const p=plan(pending,previewAccounts);
                status.textContent=`К добавлению: ${p.items.length}. Пропущено совпадений и конфликтов: ${p.conflicts}. Неподдерживаемых или неполных строк: ${p.invalid}.`;
                const oversize=p.items.length>0&&!fits(previewAccounts,p.items);
                if(oversize)status.textContent+=" Безопасное хранилище не вместит все выбранные пароли. Уменьшите число строк в CSV и выберите его заново. Ничего не отправлено.";
                ok.hidden=!p.items.length||oversize;
            }
            pick.onchange=async()=>{
                const current=++serial,file=pick.files[0];pick.value='';pending=null;previewAccounts=null;ok.hidden=true;
                if(!file||!live())return;
                status.textContent='Проверяем CSV на этом устройстве…';
                try{
                    const parsed=await read(file);
                    if(current!==serial||!live())return;
                    pending=parsed;preview();
                }catch(error){if(current===serial&&live())status.textContent=error.message||'Не удалось прочитать CSV.';}
            };
            ok.onclick=async()=>{
                if(ok.disabled||!pending||!live())return;
                if(previewAccounts!==accounts()){
                    preview();status.textContent='Список паролей изменился. Проверьте числа ещё раз. '+status.textContent;return;
                }
                const add=plan(pending,previewAccounts).items;
                if(!add.length||!fits(previewAccounts,add))return;
                ok.disabled=true;pick.disabled=true;
                let done=false;
                try{done=await save(add,message=>{if(live())status.textContent=message});}
                catch{if(live())status.textContent='Не удалось сохранить пароли. Сделайте новую попытку.';}
                if(!live())return;
                ok.disabled=false;pick.disabled=false;
                if(!done)return;
                pending=null;previewAccounts=null;view.remove();button.focus();
            };
            pick.focus();
        };
    }
    return {read,parse,plan,attach};
})();
