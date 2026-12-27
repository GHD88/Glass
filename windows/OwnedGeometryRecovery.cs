using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed partial class Glass {
    [StructLayout(LayoutKind.Sequential)] struct NativeRectangle{public int left,top,right,bottom;}
    [DllImport("user32.dll",EntryPoint="GetWindowRect")] static extern bool ActualWindowRect(IntPtr hwnd,out NativeRectangle rect);
    [DllImport("user32.dll",EntryPoint="GetParent")] static extern IntPtr ActualParent(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr insertAfter,int x,int y,int cx,int cy,uint flags);
    const uint KeepOrderAndActivation=0x0004|0x0010; // SWP_NOZORDER|SWP_NOACTIVATE
    // Repair only HWNDs owned by Glass's own WinForms host. We never move the
    // Chromium-owned descendants; they inherit the corrected parent geometry.
    bool RepairOwnedGeometry(Control c,Rectangle? intended=null){
        if(c==null||c.IsDisposed||!c.IsHandleCreated||c.Parent==null||!c.Parent.IsHandleCreated)return false;
        if(ActualParent(c.Handle)!=c.Parent.Handle||c.Width<=0||c.Height<=0)return false;
        // A child SetWindowPos uses client coordinates in its immediate parent.
        var b=intended??(c.Dock==DockStyle.Fill?c.Parent.ClientRectangle:c.Bounds);
        if(b.Width<=0||b.Height<=0)return false;
        Point expected=c.Parent.PointToScreen(b.Location);
        NativeRectangle actual;
        if(!ActualWindowRect(c.Handle,out actual))return false;
        int w=actual.right-actual.left,h=actual.bottom-actual.top;
        if(actual.left==expected.X&&actual.top==expected.Y&&w==b.Width&&h==b.Height)return false;
        RecordDockState("owned HWND geometry mismatch");
        if(!SetWindowPos(c.Handle,IntPtr.Zero,b.X,b.Y,b.Width,b.Height,KeepOrderAndActivation))return false;
        // If a dock/host retained a stale coordinate cache, a genuine one-pixel
        // change to this *owned* panel location followed by the exact target
        // forces Windows to recalculate child placement; no page navigation.
        if(ActualWindowRect(c.Handle,out actual)&&(actual.left!=expected.X||actual.top!=expected.Y)){
            SetWindowPos(c.Handle,IntPtr.Zero,b.X+1,b.Y,b.Width,b.Height,KeepOrderAndActivation);
            SetWindowPos(c.Handle,IntPtr.Zero,b.X,b.Y,b.Width,b.Height,KeepOrderAndActivation);
        }
        RecordDockState("owned HWND geometry corrected");
        return true;
    }
    void RepairFrameChildGeometry(){
        if(modeHost!=null||IsDisposed||Disposing||FrameUnavailable())return;
        bool repaired=RepairOwnedGeometry(surface);
        if(alternate!=null&&!alternate.IsDisposed){
            repaired=RepairOwnedGeometry(alternate)||repaired;
            repaired=alternate.RepairOwnedGeometry(alternate.surface)||repaired;
        }
        var shown=alternateOn?alternate:this;
        if(shown!=null){
            repaired=shown.RepairOwnedGeometry(shown.ui)||repaired;
            foreach(var p in shown.pages.Values)if(p.view.Visible)
                repaired=shown.RepairOwnedGeometry(p.view)||repaired;
            if(repaired){NotifyWebViewParentPosition();shown.RepaintViewHosts();}
        }
    }
}
