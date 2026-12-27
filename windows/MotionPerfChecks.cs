#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task MotionPerfFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();document.body.classList.remove('still','eco');act('home')");
        await Task.Delay(2600);
        await Eval("window.qaPerf=null;(()=>{const root=document.body,home=$('home'),input=$('query'),foreign=$('address');let bounds=0,rects=0,writes=0,classes=0;const br=Element.prototype.getBoundingClientRect,rs=Element.prototype.getClientRects;Element.prototype.getBoundingClientRect=function(){bounds++;return br.call(this)};Element.prototype.getClientRects=function(){rects++;return rs.call(this)};const ob=new MutationObserver(records=>{for(const r of records){if(r.attributeName==='style')writes++;if(r.attributeName==='class')classes++}});ob.observe(root,{attributes:true,subtree:true,attributeFilter:['style','class']});let i=0,begin=performance.now();const tick=()=>{if(i>=180){Element.prototype.getBoundingClientRect=br;Element.prototype.getClientRects=rs;ob.disconnect();window.qaPerf={bounds,rects,writes,classes,elapsed:Math.round(performance.now()-begin),cloud:!!document.getElementById('hglow')};return}const target=i<100?input:foreign;const x=i<100?180+(i%40)*12:300,y=i<100?340+(i%12)*4:20;target.dispatchEvent(new PointerEvent('pointermove',{bubbles:true,clientX:x,clientY:y,pointerType:'mouse'}));i++;requestAnimationFrame(tick)};requestAnimationFrame(tick)})()");
        for(int i=0;i<150&&await Eval("qaPerf!==null")!="true";i++)await Task.Delay(100);
        string data=await Eval("qaPerf");Check("Benchmark complete",data!="null");
        Log("MOTION PERF "+data);File.WriteAllText(Path.Combine(Root,"motion-perf.json"),data);
        Close();
    }
}
#endif
