#if TEST
using System;
using System.IO;
using System.Web.Script.Serialization;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass {
    static void VerifyUpdateFixture(string manifestPath,string setupPath){
        string report=Path.Combine(Root,"update-check.txt");
        try{
            var data=new JavaScriptSerializer().Deserialize<Args>(File.ReadAllText(manifestPath));
            var manifest=ReadUpdateManifest(data);
            using(var input=File.OpenRead(setupPath)){
                if(!VerifyUpdate(input,manifest,setupPath))throw new InvalidDataException("Authentic payload rejected.");
                manifest.Hash=new string('0',64);
                if(VerifyUpdate(input,manifest,setupPath))throw new InvalidDataException("Altered payload accepted.");
            }
            data["version"]="1.0.0.999";
            bool rejected=false;
            try{ReadUpdateManifest(data);}catch(InvalidDataException){rejected=true;}
            if(!rejected)throw new InvalidDataException("Altered manifest accepted.");
            File.WriteAllText(report,"Update signature, installer version, SHA-256 and tamper rejection passed.");
        }catch(Exception e){File.WriteAllText(report,e.ToString());Environment.ExitCode=1;}
    }
}
#endif
