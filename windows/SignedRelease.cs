using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed partial class Glass {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct TrustFile {
        public uint Size;
        public IntPtr Path,Handle,Subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData {
        public uint Size;
        public IntPtr Callback,Client;
        public uint UI,Revocation,Choice;
        public IntPtr File;
        public uint State;
        public IntPtr StateData,Url;
        public uint Flags,Context;
        public IntPtr Policy;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,ref TrustData data);
    static bool TrustedExecutable(string path){
        var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var file=new TrustFile{Size=(uint)Marshal.SizeOf(typeof(TrustFile)),Path=Marshal.StringToCoTaskMemUni(path)};
        var data=new TrustData{Size=(uint)Marshal.SizeOf(typeof(TrustData)),UI=2,Revocation=1,Choice=1,File=Marshal.AllocCoTaskMem((int)file.Size)};
        try{
            Marshal.StructureToPtr(file,data.File,false);
            return WinVerifyTrust(new IntPtr(-1),ref action,ref data)==0;
        }finally{Marshal.FreeCoTaskMem(file.Path);Marshal.FreeCoTaskMem(data.File);}
    }
    static bool SamePublisher(string path){
        if(!TrustedExecutable(Application.ExecutablePath)||!TrustedExecutable(path))return false;
        using(var current=X509Certificate.CreateFromSignedFile(Application.ExecutablePath))
        using(var candidate=X509Certificate.CreateFromSignedFile(path))
            return current.GetRawCertData().SequenceEqual(candidate.GetRawCertData());
    }
    static Version SetupVersion(string file){
        var info=FileVersionInfo.GetVersionInfo(file);
        return info.FileDescription=="GLASS — Установка"?new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart):new Version(0,0);
    }
    string pendingSetup;
    bool checkingRelease;
    async void PrepareRelease(string folder){
        if(incognito||Shell.Contains("?")||checkingRelease||pendingSetup!=null)return;
        checkingRelease=true;
        string staged=Path.Combine(DeviceRoot,"GlassUpdate-"+Guid.NewGuid().ToString("N")+".exe");
        try{
            bool matched=await Task.Run(()=>{
                if(!TrustedExecutable(Application.ExecutablePath))return false;
                var candidate=Directory.EnumerateFiles(folder,"Glass-*-Setup.exe").Take(250)
                    .Where(x=>(File.GetAttributes(x)&FileAttributes.ReparsePoint)==0&&new FileInfo(x).Length<256L*1024*1024)
                    .OrderByDescending(SetupVersion).FirstOrDefault();
                if(candidate==null||SetupVersion(candidate)<=typeof(Glass).Assembly.GetName().Version)return false;
                File.Copy(candidate,staged,false);
                return SetupVersion(staged)>typeof(Glass).Assembly.GetName().Version&&SamePublisher(staged);
            });
            if(!matched){Note("Автообновление недоступно без подтверждённых подписей Glass и установщика.");return;}
            if(!IsDisposed&&ModeActive&&StoreLocation("releases")==folder&&MessageBox.Show(Frame,"Установить обновление Glass "+SetupVersion(staged)+" при закрытии браузера?","Обновление Glass",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)pendingSetup=staged;
        }catch(Exception){Note("Обновление не подготовлено. Проверьте папку и подпись.");}
        finally{
            checkingRelease=false;
            if(pendingSetup!=staged)DeleteStagedUpdate(staged);
        }
    }
    void LaunchPending(){
        if(pendingSetup==null||resetting)return;
        try{
            if((File.GetAttributes(pendingSetup)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            using(var locked=new FileStream(pendingSetup,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(SamePublisher(pendingSetup)&&SetupVersion(pendingSetup)>typeof(Glass).Assembly.GetName().Version)
                    Process.Start(new ProcessStartInfo(pendingSetup){UseShellExecute=false,WorkingDirectory=DeviceRoot});
            }
        }catch(Exception){MessageBox.Show("Не удалось запустить обновление Glass.");}
    }
}
