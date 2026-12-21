const fs=require('fs'),path=require('path');
const read=f=>fs.readFileSync(path.join(__dirname,'../ui',f));
const word=String(read('index.html')).match(/<svg viewBox="0 0 360[\s\S]*?<\/svg>/)[0].replace('<svg ','<svg class="word" ').replace('id="t"','id="wordGradient"').replace('url(#t)','url(#wordGradient)');
const css=['Violet','Ocean','Rose','Orange','Emerald'].map(n=>'--'+n+':url(data:image/png;base64,'+read('wall/'+n+'.png').toString('base64')+');').join('');
const notice=['Lucide.txt','SimpleIcons.md','LobeIcons.txt'].map(f=>String(read('../licenses/'+f))).join('\n').replaceAll('-->','-- >');
let html=fs.readFileSync(path.join(__dirname,'demo.html'),'utf8').replace('@ICONS',()=>String(read('icons.js'))).replaceAll('@LOGO',read('glass.svg').toString('base64')).replace('@WORD',word.replace(/\s+/g,' ')).replace('</style>',()=>':root{'+css+'}</style>');
fs.writeFileSync(process.argv[2]||'GLASS-Demo.html',html+'\n<!--\n'+notice+'\n-->');

