using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed partial class Glass {
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
    void DeferNativeMinimize(){
        if(IsDisposed||Disposing||!IsHandleCreated)return;
        // Never initiate the host's WM_SIZE/layout/destruction of visible widgets
        // synchronously on the WebView2 WebMessageReceived callback stack.
        try{BeginInvoke(new Action(()=>{
            if(IsDisposed||Disposing||!IsHandleCreated||FrameIconic())return;
            RecordDockState("deferred shell minimize");
            PostMessage(Handle,0x0112,new IntPtr(0xf020),IntPtr.Zero); // WM_SYSCOMMAND / SC_MINIMIZE
        }));}catch(InvalidOperationException){}
    }
#if TEST
    [StructLayout(LayoutKind.Sequential)] struct ChildRect{public int left,top,right,bottom;}
    delegate bool ChildEnumerator(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent,ChildEnumerator callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out ChildRect rect);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder buffer,int max);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hwnd);
    void RecordChildGeometry(string reason){
        if(!IsHandleCreated||IsDisposed||Disposing||modeHost!=null)return;
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--dock-diagnostics")<0&&Array.IndexOf(Environment.GetCommandLineArgs(),"--dock-fixture")<0)return;
        var log=new StringBuilder();int count=0;
        EnumChildWindows(Handle,(h,arg)=>{
            if(++count>40)return false;
            ChildRect r;
            if(!GetWindowRect(h,out r))return true;
            var cls=new StringBuilder(160);GetClassName(h,cls,cls.Capacity);
            log.Append(" child=0x").Append(h.ToString("X")).Append(" parent=0x").Append(GetParent(h).ToString("X")).Append(" class=").Append(cls).Append(" visible=").Append(IsWindowVisible(h)).Append(" rect=").Append(r.left).Append(",").Append(r.top).Append(",").Append(r.right).Append(",").Append(r.bottom).AppendLine();
            return true;
        },IntPtr.Zero);
        try{
            var path=Path.Combine(Root,"dock-child-geometry.log");
            if(File.Exists(path)&&new FileInfo(path).Length>256*1024)return;
            File.AppendAllText(path,DateTime.UtcNow.ToString("O")+" "+reason+" root="+Handle.ToString("X")+" bounds="+Bounds+Environment.NewLine+log);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
#endif
}
