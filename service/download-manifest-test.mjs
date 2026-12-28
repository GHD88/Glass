import assert from 'node:assert/strict';
import {mkdtemp,copyFile,writeFile,rm} from 'node:fs/promises';
import {fileURLToPath,pathToFileURL} from 'node:url';
import {join} from 'node:path';
import express from 'express';
const work=await mkdtemp(fileURLToPath(new URL('./manifest-fixture-',import.meta.url)));
try{
 const modulePath=join(work,'downloads.mjs');await copyFile(fileURLToPath(new URL('./downloads.mjs',import.meta.url)),modulePath);await copyFile(fileURLToPath(new URL('./security.mjs',import.meta.url)),join(work,'security.mjs'));
 const {registerDownload}=await import(pathToFileURL(modulePath).href);
 const manifest={sha256:'b'.repeat(64),bytes:4,parts:[{size:4,hash:'c'.repeat(64)}],uploadHash:'d'.repeat(64)};
 const write=patch=>writeFile(join(work,'release-download.json'),JSON.stringify({...manifest,...patch}));
 for(const patch of [{uploadHash:undefined},{uploadHash:'broken'},{uploadHash:['d'.repeat(64)]},{sha256:['b'.repeat(64)]},{parts:[null]},{parts:[]},{bytes:0}]){
   await write(patch);await assert.rejects(registerDownload(express(),{run:async()=>{throw Error('DB must not run')}}),/Invalid release manifest/);
 }
 await write({});let ran=0;await registerDownload(express(),{run:async()=>{++ran}});assert.equal(ran,1);
 console.log('PASS malformed upload hash and part manifest rejected before SQL or route setup; valid manifest registers.');
}finally{await rm(work,{recursive:true,force:true})}
