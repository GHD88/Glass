import {readFileSync,existsSync} from 'node:fs';
import {createHash,timingSafeEqual} from 'node:crypto';
import {fileURLToPath} from 'node:url';
import express from 'express';

const digest=value=>createHash('sha256').update(value).digest('hex');
export async function registerDownload(app,db){
    const path=fileURLToPath(new URL('./release-download.json',import.meta.url));
    if(!existsSync(path))return;
    const manifest=JSON.parse(readFileSync(path,'utf8'));
    const {sha256,bytes,parts,uploadHash}=manifest;
    if(!/^[a-f0-9]{64}$/.test(sha256)||!Number.isSafeInteger(bytes)||!Array.isArray(parts)||
       parts.some(p=>!Number.isInteger(p.size)||p.size<1||p.size>524288||!/^[a-f0-9]{64}$/.test(p.hash))||
       parts.reduce((sum,p)=>sum+p.size,0)!==bytes)throw Error('Invalid release manifest');
    await db.run('CREATE TABLE IF NOT EXISTS release_parts (release TEXT NOT NULL, part INTEGER NOT NULL, body BYTEA NOT NULL, PRIMARY KEY (release,part))');
    const complete=async()=>Number((await db.get('SELECT COUNT(*) AS count FROM release_parts WHERE release=?',sha256)).count)===parts.length;
    app.post('/release-upload/:part',express.raw({type:'application/octet-stream',limit:524288}),async(req,res)=>{
        const token=(req.get('Authorization')||'').replace(/^Bearer /,'');
        if(!timingSafeEqual(Buffer.from(digest(token)),Buffer.from(uploadHash)))return res.sendStatus(401);
        const index=Number(req.params.part),expected=parts[index],body=req.body;
        if(!Number.isInteger(index)||!expected||!Buffer.isBuffer(body)||body.length!==expected.size||digest(body)!==expected.hash)return res.sendStatus(400);
        await db.run('INSERT INTO release_parts VALUES (?,?,?) ON CONFLICT(release,part) DO NOTHING',sha256,index,body);
        return res.json({part:index,complete:await complete()});
    });
    app.get('/Glass-1.0-Setup-x64.exe',async(req,res)=>{
        if(!await complete())return res.status(503).send('Установщик ещё загружается. Попробуйте позже.');
        const rows=await db.all('SELECT part,body FROM release_parts WHERE release=? ORDER BY part',sha256);
        const file=Buffer.concat(rows.map(r=>Buffer.from(r.body)));
        if(file.length!==bytes||digest(file)!==sha256)return res.sendStatus(503);
        res.set({'Content-Type':'application/octet-stream','Content-Disposition':'attachment; filename="Glass-1.0-Setup-x64.exe"','Content-Length':String(bytes),'Cache-Control':'public, max-age=300'});
        res.send(file);
    });
}
