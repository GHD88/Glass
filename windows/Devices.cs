using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    string DeviceRoot {
        get {
#if TEST
            return Path.Combine(Root,"testing");
#else
            return Data;
#endif
        }
    }
    string StoreLocation(string key,string change=null){
        var config=Path.Combine(DeviceRoot,key+".location");
        if(change!=null)File.WriteAllText(config,change);
        return File.Exists(config)?File.ReadAllText(config):"";
    }
    static string LatestVersion(string folder){
        if(!Directory.Exists(folder))return "Папка недоступна";
        var current=typeof(Glass).Assembly.GetName().Version;
        Version best=current;
        foreach(var path in Directory.EnumerateFiles(folder,"Glass-*-Setup.exe").Take(250)){
            try{
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                var info=FileVersionInfo.GetVersionInfo(path);
                if(info.FileDescription!="GLASS — Установка")continue;
                var v=new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart);
                if(v>best)best=v;
            }catch(IOException){}
        }
        return best>current?"Найдена новая версия Glass "+best:"В папке нет версии новее "+current;
    }
    static void WriteSnapshot(string folder,string id,string sealedData,string expected){
        if(!Directory.Exists(folder)||sealedData.Length>4000000||!sealedData.StartsWith("G1."))throw new IOException();
        var path=Path.Combine(folder,"Glass-"+id+".glsync");
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool exists=File.Exists(path);
        if(exists&&((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0||new FileInfo(path).Length>4000000||File.ReadAllText(path)!=expected))throw new IOException();
        if(!exists&&expected.Length!=0)throw new IOException();
        using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))
        using(var writer=new StreamWriter(stream))writer.Write(sealedData);
        if(exists)File.Replace(tmp,path,null);else File.Move(tmp,path);
    }
    static List<object> ReadSnapshots(string folder,string id){
        var files=new List<object>();long size=0;
        foreach(var path in Directory.EnumerateFiles(folder,"Glass-*.glsync")){
            var f=new FileInfo(path);
            if(!System.Text.RegularExpressions.Regex.IsMatch(f.Name,@"^Glass-[a-f0-9]{32}[.]glsync$"))continue;
            if((f.Attributes&FileAttributes.ReparsePoint)!=0||f.Length>4000000||(size+=f.Length)>16000000||files.Count>=20)throw new IOException();
            files.Add(new {self=f.Name=="Glass-"+id+".glsync",data=File.ReadAllText(path)});
        }
        return files;
    }
    async void DeviceCommand(string command,Args a){
        if(incognito)return;
        try{
            string folder=StoreLocation("sync"),watch=StoreLocation("releases");
            string id=StoreLocation("device");
            if(id.Length==0)id=StoreLocation("device",Guid.NewGuid().ToString("N"));
            Guid parsed;
            if(!Guid.TryParseExact(id,"N",out parsed))throw new InvalidDataException();
            if(command=="chooseSync"||command=="chooseReleases"){
                using(var dialog=new FolderBrowserDialog{Description=command=="chooseSync"?"Общая папка для зашифрованных копий Glass":"Папка с установщиками Glass"}){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    if(command=="chooseSync")folder=StoreLocation("sync",dialog.SelectedPath);
                    else watch=StoreLocation("releases",dialog.SelectedPath);
                }
            }
            if(command=="forgetSync")folder=StoreLocation("sync","");
            if(command=="stopReleases"){watch=StoreLocation("releases","");if(pendingSetup!=null){var cancelled=pendingSetup;pendingSetup=null;File.Delete(cancelled);}}
            if(command=="syncRead"||command=="syncWrite"){
                if(folder==""||folder!=(string)a["folder"])throw new IOException();
                if(command=="syncRead"){
                    var files=await Task.Run(()=>ReadSnapshots(folder,id));
                    Send("syncFiles",new{files,folder});
                }else{
                    string data=(string)a["data"],expected=(string)a["expected"];
                    await Task.Run(()=>WriteSnapshot(folder,id,data,expected));
                    Send("syncSaved",new{folder});
                }
                return;
            }
            Send("devicePaths",new{folder,watch});
            if(watch!=""&&command!="chooseSync"&&command!="forgetSync"){
                var report=await Task.Run(()=>LatestVersion(watch));
                Send("releaseReport",new{watch,report});
                if(report.StartsWith("Найдена")){Note(report);PrepareRelease(watch);}
            }
        }catch(Exception ex){
            Debug.WriteLine(ex);
            Send("deviceError",new{command});
        }
    }
}
