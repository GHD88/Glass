using System;
using System.IO;

sealed partial class Glass {
    // A native marker belongs to the exact Glass profile, not to the installation.
    // Once acknowledged it is absent on normal updates and keep-data reinstalls.
    string freshWelcomePath;
    static bool OrdinaryWelcomeDirectory(string path){
        try {
            for(var d=new DirectoryInfo(path);d!=null;d=d.Parent){
                if(!d.Exists)continue;
                if((d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            }
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    void PrepareFreshWelcome(string data){
        try{
            if(!String.Equals(Path.GetFullPath(data),Path.GetFullPath(DeviceRoot),StringComparison.OrdinalIgnoreCase)||!OrdinaryWelcomeDirectory(data))return;
            freshWelcomePath=Path.Combine(data,"fresh-welcome.pending");
            // Do not fabricate a new installation when existing profile data is retained.
            if(Directory.Exists(data)&&Directory.GetFileSystemEntries(data).Length!=0)return;
            Directory.CreateDirectory(data);
            if(!OrdinaryWelcomeDirectory(data))return;
            using(new FileStream(freshWelcomePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read)){}
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    bool FreshWelcomePending(){
        try{
            return freshWelcomePath!=null&&OrdinaryWelcomeDirectory(Path.GetDirectoryName(freshWelcomePath))&&
                File.Exists(freshWelcomePath)&&(File.GetAttributes(freshWelcomePath)&(FileAttributes.ReparsePoint|FileAttributes.Directory))==0;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    void AcknowledgeFreshWelcome(){
        if(!welcomeUiReady||!welcomeShellPresented||!welcomeSignalSent||incognito||Shell.Contains("?")||!FreshWelcomePending())return;
        try{File.Delete(freshWelcomePath);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
