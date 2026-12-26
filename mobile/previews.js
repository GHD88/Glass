'use strict';
// A separate local cache for open tabs. Never include a snapshot in bookmarks,
// history, AI context, settings, clipboard or sync packets.
const cards=(()=>{
    const key=()=>Array.from(crypto.getRandomValues(new Uint32Array(4)),x=>x.toString(16).padStart(8,'0')).join('');
    const db=new Promise(resolve=>{
        try{
            const r=indexedDB.open('glass.mobile.cards',1);
            r.onupgradeneeded=()=>r.result.createObjectStore('images');
            r.onsuccess=()=>resolve(r.result);
            r.onerror=r.onblocked=()=>resolve(null);
        }catch{resolve(null)}
    });
    const readWrite=async fn=>{
        const conn=await db;
        if(!conn)return;
        try{fn(conn.transaction('images','readwrite').objectStore('images'))}catch{}
    };
    function update(t){
        const el=document.getElementById('preview-'+t.id);
        if(!el||!t.preview)return;
        const img=new Image();
        img.alt='';img.decoding='async';
        img.onload=()=>{
            if(img.src===t.preview&&el.isConnected)el.replaceChildren(img);
        };
        img.src=t.preview;
    }
    function load(tabs){
        const alive=new Map(tabs.filter(t=>t.uri).map(t=>[t.card,t]));
        readWrite(s=>{
            const cursor=s.openCursor();
            cursor.onsuccess=()=>{
                const entry=cursor.result;
                if(!entry)return;
                const t=alive.get(entry.key);
                if(!t||t.card!==entry.key||t.uri!==entry.value.uri)entry.delete();
                else if(!t.preview&&valid(entry.value.image)){
                    t.preview=entry.value.image;
                    update(t);
                }
                entry.continue();
            };
        });
    }
    function forget(t){
        const old=t.card;
        t.card=key();t.preview=null;t.frame=0;
        readWrite(s=>s.delete(old));
    }
    function valid(data){
        return typeof data==='string'&&data.length<260000&&data.startsWith('data:image/jpeg;base64,');
    }
    function accept(t,packet){
        const {uri,image,frame}=packet;
        if(!t||t.id<=0||t.uri!==web(uri)||!valid(image)||!Number.isSafeInteger(frame)||frame<=(t.frame||0))return;
        const card=t.card;
        const img=new Image();
        img.onload=()=>{
            if(card!==t.card||t.uri!==web(uri)||frame<=(t.frame||0))return;
            // Do not replace a good frame with an empty compositor surface.
            const c=document.createElement('canvas');c.width=12;c.height=16;
            const ctx=c.getContext('2d');ctx.drawImage(img,0,0,12,16);
            const rgb=ctx.getImageData(0,0,12,16).data;
            if(!rgb.some((n,i)=>i%4!==3&&Math.abs(n-rgb[i%4])>12))return;
            t.frame=frame;
            if(t.preview===image)return;
            t.preview=image;
            update(t);
            readWrite(s=>s.put({uri:t.uri,image},card));
        };
        img.src=image;
    }
    return {key,load,forget,accept};
})();
