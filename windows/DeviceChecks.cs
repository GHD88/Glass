#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
sealed partial class Glass{
    async Task VerifyDevices(){
        var shared=Directory.CreateDirectory(Path.Combine(DeviceRoot,"Exchange")).FullName;
        StoreLocation("sync",shared);
        await Eval("host('deviceInfo');act('connect')");
        await Task.Delay(650);
        await AssertUI("Device panel","!!$('devicePage')&&deviceFolder.endsWith('Exchange')");
        const string send="$('deviceSecret').value='fixture only 095';$('exchangeForm').requestSubmit()";
        await Eval("$('deviceAlias').value='Ноутбук';$('sendTabs').checked=true;"+send);
        for(int i=0;i<60&&await Eval("!!exchange")=="true";i++)await Task.Delay(200);
        Log(await Eval("$('syncNote').textContent"));
        await AssertUI("Snapshot saved","$('syncNote').textContent.includes('Копия сохранена')");
        string one=Directory.GetFiles(shared,"*.glsync").Single();
        string blob=File.ReadAllText(one);
        Check("Encrypted snapshot",blob.StartsWith("G1.")&&!blob.Contains("sample.invalid"));
        File.Copy(one,Path.Combine(shared,"Glass-"+Guid.NewGuid().ToString("N")+".glsync"));
        await Eval("$('deviceSecret').value='wrong passphrase';$('exchangeForm').requestSubmit()");
        for(int i=0;i<60&&await Eval("!!exchange")=="true";i++)await Task.Delay(200);
        Check("Wrong phrase preserves snapshot",File.ReadAllText(one)==blob);
        await AssertUI("Rejected phrase","$('syncNote').textContent.includes('Не удалось')");
        await Eval("$('deviceAlias').value='Рабочий компьютер';"+send);
        for(int i=0;i<85&&await Eval("!!exchange")=="true";i++)await Task.Delay(200);
        Log(await Eval("$('syncNote').textContent"));
        await AssertUI("Remote bookmarks and tabs","!!document.querySelector('[data-act=receiveMarks]')&&!!document.querySelector('[data-act=receiveTab]')&&$('peers').textContent.includes('Ноутбук')");
        await Eval("$('peers').scrollIntoView({block:'end'})");
        await Task.Delay(450);
        await WindowPreview("Devices095");
        await Eval("act('forgetSync')");
        await Task.Delay(350);
        Check("Disconnect leaves data",StoreLocation("sync")==""&&File.Exists(one));
        var old=Environment.GetEnvironmentVariable("GLASS_OLD_INSTALLER");
        if(File.Exists(old)){
            File.Copy(old,Path.Combine(shared,"Glass-0.9.4-Setup.exe"));
            Check("Older update ignored",LatestVersion(shared).Contains("нет версии"));
        }
    }
}
#endif
