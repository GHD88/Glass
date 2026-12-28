using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    sealed class SourceProfile {
        public string dir,name;
        public bool chrome;
    }
    readonly List<SourceProfile> sources=new List<SourceProfile>();
    readonly List<string> chromeFolders=new List<string>();
    string MigrationRoot {
        get {
#if TEST
            return Path.Combine(Root,"testing","SampleProfiles");
#else
            return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#endif
        }
    }
    // Import reads only the selected browser's ordinary profile paths. Never
    // follow a link/reparse point in a vendor, profile, extension or file path.
    static string MigrationPath(string root,string path,bool directory){
        root=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
        path=Path.GetFullPath(path);
        string prefix=root+Path.DirectorySeparatorChar;
        if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException("Import path outside profile root.");
        string current=root;string[] parts=path.Substring(prefix.Length).Split(Path.DirectorySeparatorChar);
        for(int i=0;i<parts.Length;i++){
            current=Path.Combine(current,parts[i]);var attr=File.GetAttributes(current);
            if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked import path.");
            if((i<parts.Length-1||directory)!=((attr&FileAttributes.Directory)!=0))throw new IOException("Invalid import path.");
        }
        return path;
    }
    static string ReadMigrationText(string root,string path,int limit){
        path=MigrationPath(root,path,false);
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(stream.Length<1||stream.Length>limit)throw new IOException("Import document too large.");
            byte[] data=new byte[(int)stream.Length];int offset=0;
            while(offset<data.Length){int n=stream.Read(data,offset,data.Length-offset);if(n==0)throw new EndOfStreamException();offset+=n;}
            if(stream.ReadByte()!=-1)throw new IOException("Import document changed.");
            using(var memory=new MemoryStream(data,false))
            using(var reader=new StreamReader(memory,Encoding.UTF8,true))return reader.ReadToEnd();
        }
    }
    void Discover(){
        sources.Clear();chromeFolders.Clear();
        foreach(string vendor in new[]{@"Google\Chrome",@"Microsoft\Edge",@"BraveSoftware\Brave-Browser",@"Yandex\YandexBrowser"}){
            string root=Path.Combine(MigrationRoot,vendor,"User Data");
            if(!Directory.Exists(root))continue;
            try{MigrationPath(MigrationRoot,root,true);}catch(Exception){continue;}
            foreach(string path in Directory.GetDirectories(root).OrderBy(x=>x)){
                string folder=Path.GetFileName(path);
                if(folder!="Default"&&!folder.StartsWith("Profile "))continue;
                try{MigrationPath(MigrationRoot,path,true);}catch(Exception){continue;}
                sources.Add(new SourceProfile{dir=path,chrome=vendor.StartsWith("Google"),name=Path.GetFileName(vendor)+" · "+(folder=="Default"?"Основной":folder.Replace("Profile ","Профиль "))});
            }
        }
        Send("profileList",new {items=sources.Select(x=>new{x.name,x.chrome,bookmarks=File.Exists(Path.Combine(x.dir,"Bookmarks")),history=File.Exists(Path.Combine(x.dir,"History"))}).ToArray()});
    }
    [DllImport("winsqlite3.dll",CharSet=CharSet.Unicode,ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CharSet=CharSet.Unicode,ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int len,out IntPtr query,IntPtr tail);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr q);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr q,int i);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern long sqlite3_column_int64(IntPtr q,int i);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr q);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
    static object ReadVisits(string path){
        IntPtr db=IntPtr.Zero,q=IntPtr.Zero;
        try{
            if(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0)throw new IOException();
            if(sqlite3_prepare16_v2(db,"SELECT url,substr(title,1,240),last_visit_time FROM urls WHERE (url LIKE 'https://%' OR url LIKE 'http://%') AND length(url)<4096 ORDER BY last_visit_time DESC LIMIT 2000",-1,out q,IntPtr.Zero)!=0)throw new IOException();
            var visits=new List<object>();
            int status;
            while((status=sqlite3_step(q))==100)
                visits.Add(new{url=Marshal.PtrToStringUni(sqlite3_column_text16(q,0)),title=Marshal.PtrToStringUni(sqlite3_column_text16(q,1)),time_usec=sqlite3_column_int64(q,2)-11644473600000000L});
            if(status!=101)throw new IOException();
            return new Args{{"Browser History",visits}};
        }finally{if(q!=IntPtr.Zero)sqlite3_finalize(q);if(db!=IntPtr.Zero)sqlite3_close(db);}
    }
    void ChromeApps(SourceProfile source) {
        chromeFolders.Clear();
        if(!source.chrome)return;
        var list=new List<object>();
        string root=Path.Combine(source.dir,"Extensions");
        if(Directory.Exists(root))MigrationPath(MigrationRoot,root,true);
        if(Directory.Exists(root))foreach(var folder in Directory.GetDirectories(root)){
            string id=Path.GetFileName(folder);
            if(!System.Text.RegularExpressions.Regex.IsMatch(id,"^[a-p]{32}$"))continue;
            try{
                MigrationPath(MigrationRoot,folder,true);
                var latest=Directory.GetDirectories(folder).OrderByDescending(Directory.GetLastWriteTimeUtc).FirstOrDefault();
                if(latest==null||!File.Exists(Path.Combine(latest,"_metadata","verified_contents.json")))continue;
                MigrationPath(MigrationRoot,latest,true);MigrationPath(MigrationRoot,Path.Combine(latest,"_metadata","verified_contents.json"),false);
                var m=json.Deserialize<Args>(ReadMigrationText(MigrationRoot,Path.Combine(latest,"manifest.json"),1048576));
                if(m.ContainsKey("theme")||m.ContainsKey("app"))continue;
                string name=Convert.ToString(m["name"]);
                if(name.StartsWith("__MSG_")&&name.EndsWith("__")){
                    string key=name.Substring(6,name.Length-8);
                    foreach(var lang in new[]{"ru","en","en_US"}){
                        var loc=Path.Combine(latest,"_locales",lang,"messages.json");
                        if(!File.Exists(loc))continue;
                        var names=new Dictionary<string,object>(json.Deserialize<Args>(ReadMigrationText(MigrationRoot,loc,1048576)),StringComparer.OrdinalIgnoreCase);
                        if(names.ContainsKey(key)){name=Convert.ToString(((Args)names[key])["message"]);break;}
                    }
                }
                list.Add(new{name,id,version=Convert.ToString(m["version"])});
                chromeFolders.Add(latest);
            }catch(Exception ex){Debug.WriteLine(ex.GetType().Name);}
        }
        Send("chromeApps",new {items=list});
    }
    sealed class MigrationCopyBudget{public long Bytes;public int Entries;}
    static void CopyPackage(string from,string to,int depth=0,MigrationCopyBudget budget=null){
        if(depth>32||(File.GetAttributes(from)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        if(budget==null)budget=new MigrationCopyBudget();
        Directory.CreateDirectory(to);
        foreach(var file in Directory.GetFileSystemEntries(from)){
            var attr=File.GetAttributes(file);
            if(++budget.Entries>20000||(attr&FileAttributes.ReparsePoint)!=0)throw new IOException();
            var name=Path.GetFileName(file);
            if(depth==0&&name=="_metadata")continue;
            var dest=Path.Combine(to,name);
            if((attr&FileAttributes.Directory)!=0)CopyPackage(file,dest,depth+1,budget);
            else{
                using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] buffer=new byte[65536];int count;
                    while((count=input.Read(buffer,0,buffer.Length))>0){
                        budget.Bytes+=count;if(budget.Bytes>250L*1024*1024)throw new IOException("Extension import too large.");
                        output.Write(buffer,0,count);
                    }
                }
            }
        }
    }
    async void Migrate(string command,Args a){
        if(incognito||Frame.profileBlocked||Frame.profilePromptOpen||IsDisposed||resetting)return;
        try{
            if(command=="profiles"){Discover();return;}
            if(command=="store"){
                const string url="https://chromewebstore.google.com/";
                foreach(var baseDir in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}){
                    var exe=Path.Combine(Environment.GetFolderPath(baseDir),@"Google\Chrome\Application\chrome.exe");
                    if(File.Exists(exe)){Process.Start(new ProcessStartInfo(exe,url){UseShellExecute=false});return;}
                }
                Send("popup",new{uri=url});return;
            }
            int index=Number(a,"index");
            if(command=="chromeCopy"){
                string src=MigrationPath(MigrationRoot,chromeFolders[index],true);
                if(MessageBox.Show(this,"Добавить копию расширения в Glass? Оно может читать и менять данные сайтов и чатов. Glass не проверяет подпись этой локальной копии и не обновляет её через Chrome.\n\n"+src,"GLASS",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                using(var view=MakeView(false)){
                    await InitializeView(view,await content);
                    var profile=view.CoreWebView2.Profile;
                    string dest=Path.Combine(profile.ProfilePath,"GlassPackages",Guid.NewGuid().ToString("N"));
                    await Task.Run(()=>CopyPackage(MigrationPath(MigrationRoot,src,true),dest));
                    if(Frame.profileBlocked||IsDisposed||resetting)return;
                    await InstallAddon(profile,dest);
                }
                Extensions("extList",a);return;
            }
            var source=sources[index];
            if(command=="chromeList"){ChromeApps(source);return;}
            bool history=Convert.ToBoolean(a["history"]);
            var file=MigrationPath(MigrationRoot,Path.Combine(source.dir,history?"History":"Bookmarks"),false);
            if(history&&new FileInfo(file).Length>1024L*1024*1024)throw new IOException();
            string data=await Task.Run(()=>history?new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=24000000}.Serialize(ReadVisits(MigrationPath(MigrationRoot,file,false))):ReadMigrationText(MigrationRoot,file,24000000));
            if(!Frame.profileBlocked&&!Frame.profilePromptOpen&&!IsDisposed&&!resetting)Send("profileResult",new {data,token=Number(a,"token")});
        }catch(Exception ex){
            Debug.WriteLine(ex.GetType().Name);
            Send("error",new{detail=command=="profileData"?"Не удалось прочитать профиль. Закройте исходный браузер и повторите.":"Не удалось выполнить действие. Проверьте профиль и совместимость расширения."});
        }
    }
}
