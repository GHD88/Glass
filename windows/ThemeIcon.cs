using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

sealed partial class Glass {
    string iconTheme;
    void SetThemeIcon(string name) {
        if(name==iconTheme || Array.IndexOf(new[]{"Violet","Ocean","Emerald","Rose","Orange","Lagoon","Ruby","Clay"},name)<0)return;
        string file=Path.Combine(Application.StartupPath,"ui","icons",name+".ico");
        try {
            var next=new Icon(file,SystemInformation.IconSize);
            var prior=Icon;
            Icon=next;
            iconTheme=name;
            if(prior!=null)prior.Dispose();
        } catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex);return; }
#if !TEST
        if(incognito || !File.Exists(Path.Combine(Application.StartupPath,"Uninstall.exe")))return;
        foreach(var folder in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs}){
            try {
                string link=Path.Combine(Environment.GetFolderPath(folder),"Glass.lnk");
                if(File.Exists(link))UpdateGlassShortcut(link,file);
            } catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }
#endif
    }
    static void UpdateGlassShortcut(string path,string file) {
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(path);
        if(!String.Equals((string)link.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)
            || (string)link.Description!="GLASS Browser")return;
        string desired=file+",0";
        if(((string)link.IconLocation).Replace(", ",",")==desired)return;
        link.IconLocation=desired;
        link.Save();
    }
}
