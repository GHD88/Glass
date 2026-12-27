using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using Args = System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass {
    string lastWindowHistoryState;
    string WindowHistoryDir {
        get {
            string root=Data;
#if TEST
            root=Path.Combine(Root,"testing");
#endif
            return Path.Combine(root,"ClosedWindows");
        }
    }
    void SetClosedWindowSnapshot(Args a){
        if(incognito||!Shell.EndsWith("?extra",StringComparison.Ordinal))return;
        try{
            string state=Convert.ToString(a["state"]);Args obj;
            if(ValidWindowState(state,out obj))lastWindowHistoryState=state;
        }catch(Exception){}
    }
    bool ValidWindowState(string state,out Args obj) {
        obj=null;
        if(String.IsNullOrEmpty(state)||state.Length>1500000)return false;
        try {
            obj=json.Deserialize<Args>(state);
            var list=obj["tabs"] as ArrayList;
            if(list==null||list.Count>100)return false;
            foreach(object x in list){
                var tab=x as Args;
                if(tab==null||!tab.ContainsKey("uri")||!IsWeb(Convert.ToString(tab["uri"]))||
                    !tab.ContainsKey("title")||Convert.ToString(tab["title"]).Length>200)return false;
            }
            return true;
        }catch(Exception){return false;}
    }
    string[] WindowHistoryFiles(){
        string dir=WindowHistoryDir;
        if(!Directory.Exists(dir))return new string[0];
        return Directory.GetFiles(dir,"*.json").Where(f=>{Guid id;return Guid.TryParseExact(Path.GetFileNameWithoutExtension(f),"N",out id);})
            .OrderByDescending(f=>File.GetLastWriteTimeUtc(f)).Take(50).ToArray();
    }
    void SaveClosedWindowHistory(){
        if(incognito||!Shell.EndsWith("?extra",StringComparison.Ordinal)||shellFailed||!shellPresented)return;
        Args obj;
        if(!ValidWindowState(lastWindowHistoryState,out obj)||((ArrayList)obj["tabs"]).Count==0)return;
        try{
            string dir=WindowHistoryDir;
            Directory.CreateDirectory(dir);
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
            string file=Path.Combine(dir,Guid.NewGuid().ToString("N")+".json"),tmp=file+".tmp";
            File.WriteAllText(tmp,lastWindowHistoryState);
            File.Move(tmp,file);
            foreach(string old in WindowHistoryFiles().Skip(15)){
                if((File.GetAttributes(old)&FileAttributes.ReparsePoint)==0)File.Delete(old);
            }
        }catch(Exception){}
    }
    void ListClosedWindows(){
        if(incognito)return;
        var list=new List<object>();
        try{
            string dir=WindowHistoryDir;
            if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
            foreach(string f in WindowHistoryFiles().Take(15)){
                try{
                    if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0||new FileInfo(f).Length>6000000)continue;
                    Args obj;if(!ValidWindowState(File.ReadAllText(f),out obj))continue;
                    var tabs=(ArrayList)obj["tabs"];
                    if(tabs.Count==0)continue;
                    int active=Math.Max(0,Math.Min(tabs.Count-1,Number(obj,"active")));
                    var tab=(Args)tabs[active];
                    list.Add(new{id=Path.GetFileNameWithoutExtension(f),title=Convert.ToString(tab["title"]),count=tabs.Count,timestamp=new DateTimeOffset(File.GetLastWriteTimeUtc(f)).ToUnixTimeMilliseconds()});
                }catch(Exception){}
            }
        }catch(Exception){}
        Send("closedWindows",new{items=list});
    }
    void RestoreClosedWindow(Args a){
        if(incognito)return;
        Guid id;
        if(!a.ContainsKey("id")||!Guid.TryParseExact(Convert.ToString(a["id"]),"N",out id))return;
        try{
            string dir=WindowHistoryDir;
            if(!Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
            string file=Path.Combine(dir,id.ToString("N")+".json");
            if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0||new FileInfo(file).Length>6000000)return;
            string state=File.ReadAllText(file);Args obj;
            if(ValidWindowState(state,out obj))Send("closedWindowRestore",new{state});
        }catch(Exception){}
    }
    void ClearClosedWindows(){
        if(incognito)return;
        try{
            string dir=WindowHistoryDir;
            if(!Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
            foreach(string f in WindowHistoryFiles())if((File.GetAttributes(f)&FileAttributes.ReparsePoint)==0)File.Delete(f);
        }catch(Exception){}
    }
}
