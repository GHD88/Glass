using System;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;
using System.Reflection;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
[assembly:AssemblyTitle("GLASS — Установка")]
[assembly:AssemblyVersion("1.0.0.58")]
[assembly:AssemblyProduct("Glass 1.0")]

sealed partial class Setup : Form {
    // Keep the original application ID so upgrades replace the old Windows entry.
    static string uninstallKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\GlassBeta";
    static string target, prior, previousTitle, verifyRoot;
    static string removalPath {get{return Path.Combine(target,"Uninstall.exe");}}
    static void Locate(){
        prior=null;
        using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(uninstallKey)){
            if(key!=null){
                string path=key.GetValue("InstallLocation") as string;
                if(!String.IsNullOrEmpty(path)&&Path.IsPathRooted(path)&&File.Exists(Path.Combine(path,"Glass.exe"))
                    &&File.Exists(Path.Combine(path,"Uninstall.exe"))&&File.Exists(Path.Combine(path,"ui","index.html"))
                    &&(string)key.GetValue("UninstallString")=="\""+Path.Combine(path,"Uninstall.exe")+"\" --uninstall"){
                    prior=Path.GetFullPath(path);
                    previousTitle=key.GetValue("DisplayName","Glass").ToString().Replace("Glass 1.0 Beta","Beta");
                }
            }
        }
        target=prior??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Glass","1.0");
    }
    static string Validate(string input){
        input=input.Trim().Trim('"');
        if(input.Length<4||input.Length>159||input[1]!=':'||input[2]!='\\'||input.Substring(2).Contains(":")||input.Contains("/")||
            input.Substring(3).TrimEnd('\\').Split('\\').Any(n=>n.Length==0||n.EndsWith(".")||n.EndsWith(" ")||n.IndexOfAny(Path.GetInvalidFileNameChars())>=0))
            throw new IOException("Введите полный путь к папке на диске (до 159 символов).");
        string path=Path.GetFullPath(input).TrimEnd('\\');
        string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GlassBrowser");
        if((path+"\\").StartsWith(profile+"\\",StringComparison.OrdinalIgnoreCase)||(profile+"\\").StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase)||File.Exists(path))
            throw new IOException("Выберите отдельную папку для установки Glass.");
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Выберите обычную папку без ссылок.");
        OrdinaryPath(path,true);
        if(prior!=null&&!String.Equals(path,prior,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Чтобы перенести Glass, удалите старую версию через Windows. Профиль сохранится.");
        if(Directory.Exists(path)&&Directory.EnumerateFileSystemEntries(path).Any()&&prior==null)
            throw new IOException("Эта папка уже занята. Выберите пустую папку или создайте новую.");
        return path;
    }
    static void Register(){
        using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(uninstallKey)){
            key.SetValue("DisplayName","Glass 1.0");
            key.SetValue("DisplayVersion",Assembly.GetExecutingAssembly().GetName().Version.ToString());
            key.SetValue("InstallLocation",target);
            key.SetValue("DisplayIcon",Path.Combine(target,"Glass.exe"));
            key.SetValue("UninstallString","\""+removalPath+"\" --uninstall");
            key.SetValue("NoModify",1);
            key.SetValue("NoRepair",1);
        }
    }
    // Reject links (including dangling symlinks), ADS, DOS devices and aliased paths.
    static void OrdinaryPath(string path,bool directory){
        var full=Path.GetFullPath(path);
        for(string item=full;item!=null;item=Path.GetDirectoryName(item)){
            FileAttributes attr;
            try{attr=File.GetAttributes(item);}catch(FileNotFoundException){continue;}catch(DirectoryNotFoundException){continue;}
            if((attr&FileAttributes.ReparsePoint)!=0||
                ((attr&FileAttributes.Directory)!=0)!=(directory||!String.Equals(full,item,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Путь установки содержит ссылку или несовместимый тип файла.");
        }
    }
    static string PayloadPath(string root,string name){
        root=Path.GetFullPath(root).TrimEnd('\\');
        string[] parts=name.Replace('/','\\').Split('\\');
        if(parts.Length==0||parts.Any(part=>part.Length==0||part=="."||part==".."||part.EndsWith(".")||part.EndsWith(" ")||
            part.IndexOfAny(Path.GetInvalidFileNameChars())>=0||Regex.IsMatch(part,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]|CONIN\$|CONOUT\$)(\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)))
            throw new InvalidDataException("Недопустимый путь в пакете Glass.");
        string file=Path.GetFullPath(Path.Combine(root,String.Join("\\",parts)));
        if(!file.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)||String.Equals(file,Path.Combine(root,"Uninstall.exe"),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Недопустимый путь в пакете Glass.");
        return file;
    }
    static List<KeyValuePair<ZipArchiveEntry,string>> InspectPayload(ZipArchive zip,string root){
        if(zip.Entries.Count>20000)throw new InvalidDataException("Слишком много элементов в пакете Glass.");
        var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items=new List<KeyValuePair<ZipArchiveEntry,string>>();
        long total=0;
        foreach(var entry in zip.Entries){
            bool directory=entry.FullName.EndsWith("/")||entry.FullName.EndsWith("\\");
            string file=PayloadPath(root,directory?entry.FullName.Substring(0,entry.FullName.Length-1):entry.FullName);
            if(directory){
                if(entry.Length!=0||files.Contains(file))throw new InvalidDataException("Конфликт путей в пакете Glass.");
                dirs.Add(file);
            }else{
                if(!files.Add(file)||dirs.Contains(file)||entry.Length<0||entry.Length>512L*1024*1024||total>1024L*1024*1024-entry.Length)
                    throw new InvalidDataException("Конфликт путей или размер пакета Glass превышен.");
                total+=entry.Length;
                items.Add(new KeyValuePair<ZipArchiveEntry,string>(entry,file));
            }
            for(string dir=Path.GetDirectoryName(file);!String.Equals(dir,Path.GetFullPath(root).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);dir=Path.GetDirectoryName(dir)){
                if(files.Contains(dir))throw new InvalidDataException("Конфликт путей в пакете Glass.");
                dirs.Add(dir);
            }
        }
        return items;
    }
    // Never use recursive Delete on an external/replaced junction or link.
    static void CleanStage(string dir){
        OrdinaryPath(dir,true);
        if(!Directory.Exists(dir))return;
        foreach(string item in Directory.EnumerateFileSystemEntries(dir)){
            var attr=File.GetAttributes(item);
            if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("Временная папка содержит ссылку.");
            if((attr&FileAttributes.Directory)!=0)CleanStage(item);
            else{OrdinaryPath(item,false);File.Delete(item);}
        }
        OrdinaryPath(dir,true);
        Directory.Delete(dir,false);
    }
    static void RemovePayload(string folder,bool verifyOnly=false){
        string prefix=Path.GetFullPath(folder)+"\\";
        var files=new System.Collections.Generic.List<string>();
        var dirs=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Glass.zip"))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            foreach(var item in InspectPayload(zip,folder))files.Add(item.Value);
        }
        files.Add(Path.Combine(folder,"Uninstall.exe"));
        foreach(var file in files){
            for(var d=new DirectoryInfo(Path.GetDirectoryName(file));d!=null;d=d.Parent){
                if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Проверьте путь установки. "+d.FullName);
                if(d.FullName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))dirs.Add(d.FullName);
            }
            OrdinaryPath(file,false);
            if(File.Exists(file))using(var check=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None)){}
        }
        if(verifyOnly)return;
        foreach(var file in files){OrdinaryPath(file,false);if(File.Exists(file))File.Delete(file);}
        foreach(var dir in dirs.OrderByDescending(x=>x.Length).Concat(new[]{folder})){
            OrdinaryPath(dir,true);
            if(Directory.Exists(dir)&&!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
        }
    }
    static string Links(bool start){
        return verifyRoot!=null?Path.Combine(verifyRoot,start?"Start":"Desktop"):
            Environment.GetFolderPath(start?Environment.SpecialFolder.Programs:Environment.SpecialFolder.DesktopDirectory);
    }
    static bool Own(string file){
        if(!File.Exists(file))return false;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(file);
        return (string)link.Description=="GLASS Browser"&&String.Equals((string)link.TargetPath,Path.Combine(target,"Glass.exe"),StringComparison.OrdinalIgnoreCase);
    }
    static bool HasLink(bool start){
        return Own(Path.Combine(Links(start),"Glass.lnk"))||Own(Path.Combine(Links(start),"GLASS 1.0 Beta.lnk"));
    }
    static void Shortcut(bool start,bool enable){
        string dir=Links(start);
        string file=Path.Combine(dir,"Glass.lnk"), old=Path.Combine(dir,"GLASS 1.0 Beta.lnk");
        if(enable){
            Directory.CreateDirectory(dir);
            if(File.Exists(file)&&!Own(file))throw new IOException("Ярлык с таким именем уже существует. "+file);
            string exe=Path.Combine(target,"Glass.exe");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link=shell.CreateShortcut(file);
            link.TargetPath=exe;
            link.WorkingDirectory=target;
            link.Description="GLASS Browser";
            link.IconLocation=exe+",0";
            link.Save();
        }else if(Own(file))File.Delete(file);
        if(Own(old))File.Delete(old);
    }
    static void CleanupLinks(){
        Shortcut(true,false);
        Shortcut(false,false);
        if(verifyRoot!=null){Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(uninstallKey,false);return;}
        string exe=Path.Combine(target,"Glass.exe");
        var root=Microsoft.Win32.Registry.CurrentUser;
        const string cls=@"Software\Classes\GlassBrowser.Url";
        const string app=@"Software\Clients\StartMenuInternet\GlassBrowser";
        using(var k=root.OpenSubKey(cls+@"\shell\open\command"))
            if(k!=null&&(string)k.GetValue("")=="\""+exe+"\" --link \"%1\"")root.DeleteSubKeyTree(cls,false);
        using(var k=root.OpenSubKey(app+@"\Capabilities"))
            if(k!=null&&(string)k.GetValue("ApplicationIcon")=="\""+exe+"\",0"){
                using(var reg=root.OpenSubKey(@"Software\RegisteredApplications",true))
                    if(reg!=null&&(string)reg.GetValue("GLASS")==app+@"\Capabilities")reg.DeleteValue("GLASS",false);
                root.DeleteSubKeyTree(app,false);
            }
        root.DeleteSubKeyTree(uninstallKey,false);
    }
    static int Uninstall(bool worker){
        try{
            using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(uninstallKey))
                if(key==null||(string)key.GetValue("InstallLocation")!=target)return 1;
            if(prior==null)return 1;
            Validate(target);
            if(!worker){
                if(!String.Equals(Application.ExecutablePath,removalPath,StringComparison.OrdinalIgnoreCase))return 1;
                var temp=Path.Combine(Path.GetTempPath(),"Glass-"+Guid.NewGuid().ToString("N")+".exe");
                File.Copy(removalPath,temp);
                Process.Start(new ProcessStartInfo(temp,"--remove-files"){WorkingDirectory=Path.GetTempPath(),UseShellExecute=false});
                return 0;
            }
            bool keep;
            using(var dialog=new RemovalDialog()){
                if(dialog.ShowDialog()!=DialogResult.OK)return 0;
                keep=dialog.KeepData;
            }
            if(!keep&&OtherGlassRunning())throw new IOException("Закройте все открытые окна Glass и повторите попытку.");
            // Verify all installed files before changing the approved profile. If WebView2
            // is still releasing its files, keep the installation and uninstall entry so
            // the owner can close/retry instead of silently retaining the old welcome state.
            RemoveInstalledFiles(target,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),keep);
            CleanupLinks();
            MessageBox.Show(keep?"Glass 1.0 удалён. Профиль сохранён.":"Glass 1.0 и его профиль удалены.","Glass");
            return 0;
        }catch(Exception e){MessageBox.Show("Не удалось завершить удаление. Закройте Glass и повторите попытку.\n"+e.Message,"Glass");return 1;}
    }
    static void RemoveInstalledFiles(string folder,string localData,bool keep){
        RemovePayload(folder,true);
        if(!keep)DeleteGlassProfile(localData);
        RemovePayload(folder);
    }
    static void Unpack(string root, IProgress<int> meter){
        string prefix=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Glass.zip"))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            OrdinaryPath(root,true);
            var items=InspectPayload(zip,root);
            int done=0;
            foreach(var item in items){
                var entry=item.Key;string path=item.Value;
                OrdinaryPath(path,false);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                OrdinaryPath(path,false);
                using(var src=entry.Open())
                using(var dst=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] buffer=new byte[65536];long remaining=entry.Length;int n;
                    while((n=src.Read(buffer,0,buffer.Length))>0){
                        if(n>remaining)throw new InvalidDataException("Неверный размер файла в пакете Glass.");
                        dst.Write(buffer,0,n);remaining-=n;
                    }
                    if(remaining!=0)throw new InvalidDataException("Неверный размер файла в пакете Glass.");
                }
                if(meter!=null)meter.Report(20+70*(++done)/items.Count);
            }
        }
        foreach(string name in new[]{"Glass.exe","WebView2Loader.dll","ui\\index.html","filters\\light.txt"})
            if(!File.Exists(Path.Combine(root,name)))throw new InvalidDataException(name);
    }
    static void RejectDowngrade(string destination){
        string executable=Path.Combine(destination,"Glass.exe");
        OrdinaryPath(executable,false);
        if(!File.Exists(executable))return;
        Version installed;
        if(!Version.TryParse(FileVersionInfo.GetVersionInfo(executable).FileVersion,out installed))throw new IOException("Не удалось определить установленную версию Glass.");
        if(installed>Assembly.GetExecutingAssembly().GetName().Version)throw new IOException("Этот установщик старее установленной версии Glass.");
    }
    static void Stage(string destination,IProgress<int> meter=null){
        destination=Validate(destination);
        RejectDowngrade(destination);
        string id=Guid.NewGuid().ToString("N"),stage=destination+".stage-"+id,old=destination+".backup-"+id;
        bool keepBackup=false;
        var moved=new System.Collections.Generic.List<string>();
        var replaced=new System.Collections.Generic.List<string>();
        try{
            Unpack(stage,meter);
            File.Copy(Application.ExecutablePath,Path.Combine(stage,"Uninstall.exe"));
            if(FileVersionInfo.GetVersionInfo(Path.Combine(stage,"Glass.exe")).FileVersion!=Assembly.GetExecutingAssembly().GetName().Version.ToString())throw new InvalidDataException("Glass.exe");
            Validate(destination);
            RejectDowngrade(destination);
            if(!Directory.Exists(destination)){
                Directory.Move(stage,destination);
                return;
            }
            // Touch only files in the package, even when upgrading an existing version.
            string[] names=Directory.GetFiles(stage,"*",SearchOption.AllDirectories).Select(x=>x.Substring(stage.Length+1)).ToArray();
            foreach(var name in names){
                string path=Path.Combine(destination,name);
                for(var dir=new DirectoryInfo(Path.GetDirectoryName(path));dir!=null&&dir.FullName.Length>destination.Length;dir=dir.Parent)
                    if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Проверьте папку "+dir.FullName);
                OrdinaryPath(path,false);
                if(File.Exists(path))using(var check=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)){}
            }
            try{
                foreach(var name in names){
                    string path=Path.Combine(destination,name),backup=Path.Combine(old,name);
                    OrdinaryPath(path,false);
                    OrdinaryPath(backup,false);
                    if(File.Exists(path)){
                        if(prior==null)throw new IOException("Папка занята.");
                        Directory.CreateDirectory(Path.GetDirectoryName(backup));
                        File.Move(path,backup);
                        replaced.Add(name);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.Move(Path.Combine(stage,name),path);
                    moved.Add(name);
                }
            }catch{
                keepBackup=true;
                foreach(var name in moved){var path=Path.Combine(destination,name);OrdinaryPath(path,false);File.Delete(path);}
                foreach(var name in replaced){var from=Path.Combine(old,name);var to=Path.Combine(destination,name);OrdinaryPath(from,false);OrdinaryPath(to,false);File.Move(from,to);}
                keepBackup=false;
                throw;
            }
        }finally{
            foreach(string path in new[]{stage,old}){
                if(keepBackup&&path==old)continue;
                try{CleanStage(path);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    static void VerifyPayloadSecurity(string root){
        string[][] bad={
            new[]{"../outside.txt"},new[]{"/absolute.exe"},new[]{"C:/outside.exe"},
            new[]{"ui/x.txt:stream"},new[]{"ui/CON.txt"},new[]{"ui/com¹.txt"},
            new[]{"ui/a.txt."},new[]{"ui/a.txt "},new[]{"ui//a.txt"},new[]{"ui/../a.txt"},
            new[]{"ui/a.txt","UI/A.TXT"},new[]{"ui/a","ui/a/b"},new[]{"ui/a/b","ui/a"},
            new[]{"Uninstall.exe"},new[]{"ui/a","ui/a/"}};
        foreach(var entries in bad){
            using(var memory=new MemoryStream()){
                using(var writer=new ZipArchive(memory,ZipArchiveMode.Create,true))
                    foreach(var name in entries)writer.CreateEntry(name);
                memory.Position=0;
                using(var reader=new ZipArchive(memory,ZipArchiveMode.Read,true)){
                    bool rejected=false;
                    try{InspectPayload(reader,root);}catch(InvalidDataException){rejected=true;}
                    if(!rejected)throw new IOException("Synthetic invalid package path accepted.");
                }
            }
        }
        using(var memory=new MemoryStream()){
            using(var writer=new ZipArchive(memory,ZipArchiveMode.Create,true)){
                writer.CreateEntry("ui/");writer.CreateEntry("ui/index.html");writer.CreateEntry("Glass.exe");
            }
            memory.Position=0;
            using(var reader=new ZipArchive(memory,ZipArchiveMode.Read,true))
                if(InspectPayload(reader,root).Count!=2)throw new IOException("Valid synthetic package rejected.");
        }
    }
    static int Verify(){
        verifyRoot=Path.Combine(Environment.CurrentDirectory,"verify-"+Guid.NewGuid().ToString("N"));
        uninstallKey=@"Software\GlassSetupTests\"+Path.GetFileName(verifyRoot);
        Directory.CreateDirectory(verifyRoot);
        try{
            VerifyPayloadSecurity(Path.Combine(verifyRoot,"SecurityPayload"));
            Locate();
            using(var form=new Setup())form.Render("Installer.png");
            using(var dialog=new RemovalDialog()){
                if(!dialog.KeepData)return 11;
                dialog.RenderForVerify("Uninstaller.png");
            }
            var area=new Rectangle(-1920,40,1920,1000);
            if(CenterIn(area,new Size(940,600))!=new Point(-1430,240)||FitTo(area,2,964,622)>=2)return 12;
            string local=Path.Combine(verifyRoot,"FakeLocal");
            string profile=Path.Combine(local,"GlassBrowser");
            Directory.CreateDirectory(Path.Combine(profile,"Sub"));
            string unrelated=Path.Combine(local,"Keep.txt"), synthetic=Path.Combine(profile,"Sub","Test.txt");
            File.WriteAllText(unrelated,"keep");
            File.WriteAllText(synthetic,"synthetic");
            using(var locked=File.OpenRead(synthetic)){try{DeleteGlassProfile(local);return 13;}catch(IOException){}}
            if(!File.Exists(synthetic))return 14;
            DeleteGlassProfile(local);
            if(Directory.Exists(profile)||File.ReadAllText(unrelated)!="keep")return 15;
            DeleteGlassProfile(local);
            target=Path.Combine(verifyRoot,"Моя папка","Glass");
            Stage(target);
            Register();
            using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(uninstallKey,true))
                key.SetValue("DisplayName","Glass 1.0 Beta 7");
            Shortcut(true,true);Shortcut(false,false);
            if(!HasLink(true)||HasLink(false))return 6;
            Locate();
            if(prior==null)return 7;
            string keep=Path.Combine(target,"personal.txt");
            File.WriteAllText(keep,"keep");
            Stage(target);
            Shortcut(true,false);Shortcut(false,true);
            if(HasLink(true)||!HasLink(false))return 8;
            using(var form=new Setup())form.Render("Upgrade.png");
            using(var f=File.OpenRead(Path.Combine(target,"Glass.exe"))){
                try{Stage(target);return 2;}catch(IOException){}
                try{RemovePayload(target);return 5;}catch(IOException){}
            }
            if(!File.Exists(Path.Combine(target,"ui","index.html")))return 3;
            RemovePayload(target);
            CleanupLinks();
            if(HasLink(false)||!File.Exists(keep)||Directory.GetFileSystemEntries(target).Length!=1)return 4;
            Locate();
            try{Stage(Path.GetDirectoryName(keep));return 9;}catch(IOException){}
            return File.ReadAllText(keep)=="keep"?0:10;
        }catch(Exception e){File.WriteAllText("SetupError.log",e.ToString());return 1;}
        finally{Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(uninstallKey,false);}
    }
    [STAThread] static int Main(string[] args){
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==1&&args[0]=="--verify")return Verify();
        Locate();
        if(args.Length==1&&(args[0]=="--uninstall"||args[0]=="--remove-files"))return Uninstall(args[0]=="--remove-files");
        bool update=args.Length==2&&args[0]=="--auto-update";
        if(update){
            int processId;
            if(prior==null||!Int32.TryParse(args[1],out processId))return 1;
            try{
                using(var existing=Process.GetProcessById(processId)){
                    if(!existing.HasExited&&String.Equals(existing.MainModule.FileName,Path.Combine(prior,"Glass.exe"),StringComparison.OrdinalIgnoreCase)){
                        if(!existing.WaitForExit(30000))return 1;
                    }
                }
            }catch(ArgumentException){}
            Version installed;
            if(!Version.TryParse(FileVersionInfo.GetVersionInfo(Path.Combine(prior,"Glass.exe")).FileVersion,out installed)||
                installed>=Assembly.GetExecutingAssembly().GetName().Version)return 1;
        }
        Application.Run(new Setup(update));
        return 0;
    }
}
