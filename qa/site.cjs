const {chromium}=require('playwright-core'),path=require('node:path'),{pathToFileURL}=require('node:url'),assert=require('node:assert/strict')
;(async()=>{
 const b=process.env.QA_WEBKIT?await require('playwright-core').webkit.launch():await chromium.launch({channel:'chrome'})
 try{
 for (const [width,height,reduce] of [[1440,900,false],[390,844,false],[320,568,true]]){
   const p=await b.newPage({viewport:{width,height},reducedMotion:reduce?'reduce':'no-preference'})
   const errors=[]
   p.on('pageerror',err=>errors.push(err.message))
   await p.goto(pathToFileURL(path.resolve(__dirname,'../site/release/dist/index.html')).href)
   await p.locator('.finish').scrollIntoViewIfNeeded()
   await p.waitForTimeout(1700)
   const result=await p.locator('.finish h2 em').evaluate(e=>{
    const css=getComputedStyle(e),bounds=e.getBoundingClientRect()
    return [e.textContent,css.webkitTextFillColor,css.opacity,bounds.width,bounds.left,bounds.right]
   })
   console.log(width,result,errors)
   assert(result[0]==='Glass.'&&!result[1].includes('rgba')&&result[2]==='1'&&result[3]>45&&result[4]>=0&&result[5]<=width)
   assert.deepEqual(errors,[])
   await p.locator('.finish').screenshot({path:'site-'+width+'.png'})
   await p.close()
 }
 }finally{await b.close()}
})().catch(err=>{console.error(err);process.exitCode=1})
