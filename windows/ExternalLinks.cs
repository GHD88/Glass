using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

sealed partial class Glass {
    // External Windows URL activations use a narrowly scoped, local IPC. No
    // shell/profile data is exchanged, and explicit new-window commands do not
    // use this channel.
    sealed class ExternalLinkRequest {
        public Guid id;
        public string uri;
    }
    const int ExternalLinkBytes=131072,ExternalQueueLimit=64,ExternalSeenLimit=512;
    static readonly UTF8Encoding ExternalUtf8=new UTF8Encoding(false,true);
    static readonly int ExternalSessionId=Process.GetCurrentProcess().SessionId;
    static readonly SecurityIdentifier ExternalUser=CurrentExternalUser();
    static SecurityIdentifier CurrentExternalUser(){using(var identity=WindowsIdentity.GetCurrent())return identity.User;}
    static string ExternalPipeName {
        get{
            string name="Glass.ExternalLink.v1."+ExternalUser.Value+"."+ExternalSessionId;
#if TEST
            Guid ticket; if(Guid.TryParseExact(Environment.GetEnvironmentVariable("GLASS_TEST_LINK_PIPE"),"N",out ticket))name+=".Test."+ticket.ToString("N");else name+=".Test."+Guid.NewGuid().ToString("N");
#endif
            return name;
        }
    }
    static string BrowserMutexName(bool privateMode){
#if TEST
        Guid ticket;
        if(Guid.TryParseExact(Environment.GetEnvironmentVariable("GLASS_TEST_LINK_PIPE"),"N",out ticket))
            return "Local\\Glass.Test.External."+ticket.ToString("N")+(privateMode?".Private":".Regular");
        return "Local\\Glass.Test."+Guid.NewGuid().ToString("N");
#else
        return "Local\\Glass.Browser.03."+(privateMode?"Private":"Regular");
#endif
    }
    static bool ExternalUrlValid(string value){
        return IsWeb(value)&&value==value.Trim()&&!value.Any(c=>Char.IsControl(c)||c=='\\')&&
            (value.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||value.StartsWith("http://",StringComparison.OrdinalIgnoreCase));
    }
    static string ExternalLinkArgument(string[] args){
        string value=args.Length==2&&args[0]=="--link"?args[1]:args.Length==1?args[0]:null;
        return ExternalUrlValid(value)?value:null;
    }
    static bool InvalidExternalArguments(string[] args){
        return (args.Length>0&&args[0]=="--link"||args.Length==1&&!args[0].StartsWith("--",StringComparison.Ordinal))&&ExternalLinkArgument(args)==null;
    }

    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint id);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,uint processId);
    [DllImport("kernel32.dll",EntryPoint="QueryFullProcessImageNameW",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool ExternalQueryProcessImage(IntPtr process,uint flags,StringBuilder name,ref int length);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint id);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    static bool ExternalSameUserSession(uint id){
        IntPtr process=IntPtr.Zero,token=IntPtr.Zero;
        try{
            using(var p=Process.GetProcessById((int)id))if(p.SessionId!=ExternalSessionId)return false;
            process=OpenProcess(0x1000,false,id); // PROCESS_QUERY_LIMITED_INFORMATION
            if(process==IntPtr.Zero||!OpenProcessToken(process,8,out token))return false;
            // Do not hand potentially sensitive URLs to another executable
            // merely because it runs as the same Windows account.
            var image=new StringBuilder(32768);int length=image.Capacity;
            if(!ExternalQueryProcessImage(process,0,image,ref length)||length<=0)return false;
            if(!String.Equals(Path.GetFullPath(image.ToString()),Path.GetFullPath(Application.ExecutablePath),StringComparison.OrdinalIgnoreCase))return false;
            using(var identity=new WindowsIdentity(token))return ExternalUser.Equals(identity.User);
        }catch(Exception){return false;}
        finally{if(token!=IntPtr.Zero)CloseHandle(token);if(process!=IntPtr.Zero)CloseHandle(process);}
    }
    static bool ExternalReadExact(PipeStream pipe,byte[] buffer,Stopwatch elapsed,int budget){
        int offset=0;
        while(offset<buffer.Length){
            int remaining=budget-(int)elapsed.ElapsedMilliseconds;
            if(remaining<=0)return false;
            var task=pipe.ReadAsync(buffer,offset,buffer.Length-offset);
            if(!task.Wait(remaining))return false;
            if(task.Result<=0)return false;
            offset+=task.Result;
        }
        return true;
    }
    static bool ExternalWrite(PipeStream pipe,byte[] data,Stopwatch elapsed,int budget){
        int remaining=budget-(int)elapsed.ElapsedMilliseconds;
        if(remaining<=0)return false;
        return pipe.WriteAsync(data,0,data.Length).Wait(remaining);
    }
    static byte ExternalSendLink(string name,Guid id,string uri,int timeout){
        try{
            byte[] data=ExternalUtf8.GetBytes(uri);
            if(data.Length==0||data.Length>ExternalLinkBytes)return 2;
            var elapsed=Stopwatch.StartNew();
            using(var pipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous)){
                pipe.Connect(Math.Min(250,timeout));
                uint serverPid;
                if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out serverPid)||!ExternalSameUserSession(serverPid))return 2;
                try{AllowSetForegroundWindow(serverPid);}catch(Exception){}
                byte[] packet=new byte[20+data.Length];
                Buffer.BlockCopy(id.ToByteArray(),0,packet,0,16);
                Buffer.BlockCopy(BitConverter.GetBytes(data.Length),0,packet,16,4);
                Buffer.BlockCopy(data,0,packet,20,data.Length);
                if(!ExternalWrite(pipe,packet,elapsed,timeout))return 0;
                var ack=new byte[1];
                return ExternalReadExact(pipe,ack,elapsed,timeout)?ack[0]:(byte)0;
            }
        }catch(Exception){return 0;}
    }
    static bool ForwardExternalLink(string uri){
        if(!ExternalUrlValid(uri))return false;
        string name=ExternalPipeName;var watch=Stopwatch.StartNew();var id=Guid.NewGuid();
        // Keep one request identifier across retries, including a lost ACK.
        while(watch.ElapsedMilliseconds<2500){
            int remaining=2500-(int)watch.ElapsedMilliseconds;
            byte ack=ExternalSendLink(name,id,uri,Math.Min(700,remaining));
            if(ack==1)return true;
            if(ack==2)return false;
            if(watch.ElapsedMilliseconds<2500)Thread.Sleep(Math.Max(0,Math.Min(80,2500-(int)watch.ElapsedMilliseconds)));
        }
        return false; // Preserve the URL by opening a separate ordinary window if no listener answered.
    }

    readonly object externalGate=new object();
    readonly Queue<ExternalLinkRequest> externalLinks=new Queue<ExternalLinkRequest>();
    readonly HashSet<Guid> externalSeen=new HashSet<Guid>();
    readonly Queue<Guid> externalSeenOrder=new Queue<Guid>();
    volatile bool externalStop;
    NamedPipeServerStream externalServer;
    Thread externalThread;
    System.Windows.Forms.Timer externalDrain;
    string externalName;
    void StartExternalLinkListener(){
        if(incognito||Shell.Contains("?")||modeHost!=null)return;
#if TEST
        if(!Array.Exists(Environment.GetCommandLineArgs(),x=>x=="--external-link-fixture"||x=="--external-link-protocol-fixture"))return;
#endif
        externalName=ExternalPipeName;
        externalThread=new Thread(ExternalPipeLoop){IsBackground=true,Name="Glass external URL listener"};
        externalThread.Start();
        externalDrain=new System.Windows.Forms.Timer{Interval=150};
        externalDrain.Tick+=delegate{DrainExternalLinks();};externalDrain.Start();
        FormClosing+=delegate{StopExternalLinkListener();};
    }
    void StopExternalLinkListener(){
        externalStop=true;
        if(externalDrain!=null){externalDrain.Stop();externalDrain.Dispose();externalDrain=null;}
        lock(externalGate){if(externalServer!=null)try{externalServer.Dispose();}catch(Exception){}}
    }
    byte EnqueueExternalLink(Guid id,string uri){
        if(id==Guid.Empty||!ExternalUrlValid(uri))return 2;
        lock(externalGate){
            if(externalStop)return 2;
            if(externalSeen.Contains(id))return 1;
            if(externalLinks.Count>=ExternalQueueLimit)return 0;
            externalLinks.Enqueue(new ExternalLinkRequest{id=id,uri=uri});
            externalSeen.Add(id);externalSeenOrder.Enqueue(id);
            if(externalSeenOrder.Count>ExternalSeenLimit)externalSeen.Remove(externalSeenOrder.Dequeue());
            return 1;
        }
    }
    void ExternalPipeLoop(){
        PipeSecurity security;
        try{
            security=new PipeSecurity();
            security.SetOwner(ExternalUser);
            security.SetAccessRuleProtection(true,false);
            security.AddAccessRule(new PipeAccessRule(ExternalUser,PipeAccessRights.FullControl,AccessControlType.Allow));
        }catch(Exception){return;} // Unavailable IPC should never prevent ordinary startup.
        while(!externalStop){
            try{
                using(var pipe=new NamedPipeServerStream(externalName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,4096,4096,security)){
                    lock(externalGate){if(externalStop)return;externalServer=pipe;}
                    pipe.WaitForConnection();
                    var elapsed=Stopwatch.StartNew();
                    uint clientPid;
                    if(!GetNamedPipeClientProcessId(pipe.SafePipeHandle,out clientPid)||!ExternalSameUserSession(clientPid))continue;
                    byte[] header=new byte[20];
                    if(!ExternalReadExact(pipe,header,elapsed,1200))continue;
                    int count=BitConverter.ToInt32(header,16);
                    byte result=2;
                    if(count>0&&count<=ExternalLinkBytes){
                        byte[] bytes=new byte[count],key=new byte[16];
                        if(!ExternalReadExact(pipe,bytes,elapsed,1200))continue;
                        Buffer.BlockCopy(header,0,key,0,16);
                        try{result=EnqueueExternalLink(new Guid(key),ExternalUtf8.GetString(bytes));}
                        catch(DecoderFallbackException){}
                    }
                    ExternalWrite(pipe,new[]{result},elapsed,1200);
                }
            }catch(Exception){
                if(!externalStop)Thread.Sleep(100);
            }finally{lock(externalGate){externalServer=null;}}
        }
    }
    void DrainExternalLinks(){
        if(Frame.profileBlocked||incognito||externalStop||!ready||!shellPresented||shellFailed||IsDisposed||Disposing||ui==null||ui.IsDisposed)return;
        ExternalLinkRequest request;
        lock(externalGate){if(externalLinks.Count==0)return;request=externalLinks.Peek();}
        try{
            var core=ui.CoreWebView2;
            if(core==null||core.Source!=Shell)return;
            // External URLs always target the ordinary shell even when it is
            // covered by an InPrivate alternate. Keep private tabs untouched.
            if(alternateOn)ShowMode(false);
            if(trayHidden)RestoreTrayBackground(false);
            else if(!Visible)Show();
            if(FrameIconic())ShowWindowAsync(Handle,9);
            Activate();SetForegroundWindow(Handle);
            core.PostWebMessageAsJson(json.Serialize(new {message="popup",args=new{uri=request.uri,background=false}}));
            lock(externalGate){externalLinks.Dequeue();}
        }catch(InvalidOperationException){}
        catch(COMException){}
    }
}
