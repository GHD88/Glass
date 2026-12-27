#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task WelcomeReinstallFixture(string mode){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        var marker=Path.Combine(DeviceRoot,"fresh-welcome.pending");
        bool normal=mode=="first"||mode=="forced"||mode=="after-private";
        if(normal){
            for(int i=0;i<50&&await Eval("modal==='glassTour'")!="true";i++)await Task.Delay(100);
            await AssertUI("Welcome renders after clean profile", "modal==='glassTour'&&!!$('glassTourTitle')");
            await AssertUI("Web storage recorded", "localStorage.getItem('glass.welcome')==='1'");
            for(int i=0;i<20&&File.Exists(marker);i++)await Task.Delay(100);
            Check("Native marker acknowledged only after tour",!File.Exists(marker));
            if(mode=="first"){
                await Eval("Object.assign(pref.theme,{name:'Orange',bg:'Orange',color:themes.Orange[0]});apply(pref.theme);save();dismiss()");
            }
        }else if(mode=="retained"){
            Check("No pending marker",!File.Exists(marker));
            await AssertUI("Retained data does not reopen welcome","modal!=='glassTour'&&localStorage.getItem('glass.welcome')==='1'&&pref.theme.name==='Orange'");
        }else{
            Check("Pending marker retained",File.Exists(marker));
            await AssertUI("Private or deep-link launch not interrupted","modal!=='glassTour'");
        }
        Log("WELCOME REINSTALL FIXTURE PASS "+mode);
    }
}
#endif
