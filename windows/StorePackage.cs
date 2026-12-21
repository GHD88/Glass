using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// CRX3 framing and Web Store publisher key from Chromium components/crx_file.
static class StorePackage {
    const string Publisher="61f7f2a6bfcf74cd0bc1fe2497cc9b04254c658f79f2145392867ea8366367cf";
    public const int Limit=48*1024*1024;
    static void Require(bool ok){if(!ok)throw new InvalidDataException("Пакет или подпись расширения не прошли проверку.");}
    static int VarInt(BinaryReader r){
        int n=0;
        for(int shift=0;shift<=28;shift+=7){
            int b=r.ReadByte();Require(shift<28||b<8);
            n|=(b&127)<<shift;if(b<128)return n;
        }
        throw new InvalidDataException();
    }
    static IEnumerable<byte[]> Fields(byte[] data,int field){
        using(var r=new BinaryReader(new MemoryStream(data))){
            while(r.BaseStream.Position<data.Length){
                int tag=VarInt(r);Require((tag&7)==2);
                int n=VarInt(r);Require(n<=data.Length-r.BaseStream.Position);
                byte[] value=r.ReadBytes(n);
                if(tag>>3==field)yield return value;
            }
        }
    }
    static BinaryReader Reader(byte[] data){return new BinaryReader(new MemoryStream(data));}
    static byte[] Der(BinaryReader r,int tag){
        Require(r.ReadByte()==tag);
        int n=r.ReadByte();
        if(n==129)n=r.ReadByte();
        else if(n==130)n=r.ReadByte()*256+r.ReadByte();
        else Require(n<128);
        Require(n<=r.BaseStream.Length-r.BaseStream.Position);
        return r.ReadBytes(n);
    }
    static byte[] Integer(BinaryReader r){
        var b=Der(r,2);Require(b.Length>0&&(b[0]&128)==0);
        return b.SkipWhile(v=>v==0).ToArray();
    }
    static bool Verify(byte[] key,byte[] sig,byte[] hash,bool ec){
        using(var seq=Reader(Der(Reader(key),48))){
            byte[] algorithm=Der(seq,48),bits=Der(seq,3);
            Require(bits.Length>1&&bits[0]==0&&seq.BaseStream.Position==seq.BaseStream.Length);
            if(!ec){
                Require(BitConverter.ToString(algorithm)=="06-09-2A-86-48-86-F7-0D-01-01-01-05-00");
                using(var pair=Reader(Der(Reader(bits.Skip(1).ToArray()),48)))
                using(var rsa=new RSACng()){
                    rsa.ImportParameters(new RSAParameters{Modulus=Integer(pair),Exponent=Integer(pair)});
                    return rsa.VerifyHash(hash,sig,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                }
            }
            Require(BitConverter.ToString(algorithm)=="06-07-2A-86-48-CE-3D-02-01-06-08-2A-86-48-CE-3D-03-01-07"&&bits.Length==66&&bits[1]==4);
            var blob=new byte[]{69,67,83,49,32,0,0,0}.Concat(bits.Skip(2)).ToArray();
            using(var pair=Reader(Der(Reader(sig),48)))
            using(var k=CngKey.Import(blob,CngKeyBlobFormat.EccPublicBlob))
            using(var verifier=new ECDsaCng(k)){
                var raw=new byte[64];
                for(int i=1;i<=2;i++){var part=Integer(pair);Require(part.Length<=32);Array.Copy(part,0,raw,32*i-part.Length,part.Length);}
                return verifier.VerifyHash(hash,raw);
            }
        }
    }
    public static void Extract(byte[] data,string id,string folder){
        Require(data.Length>12&&data.Length<=Limit&&Encoding.ASCII.GetString(data,0,4)=="Cr24"&&BitConverter.ToInt32(data,4)==3);
        int n=BitConverter.ToInt32(data,8);Require(n>0&&n<=1024*1024&&n+12<data.Length);
        byte[] header=data.Skip(12).Take(n).ToArray(),signed=Fields(header,10000).Single(),appId=Fields(signed,1).Single();
        Require(appId.Length==16&&String.Concat(appId.Select(b=>""+(char)('a'+(b>>4))+(char)('a'+(b&15))))==id);
        bool developer=false,store=false;
        using(var sha=SHA256.Create()){
            byte[] prefix=Encoding.ASCII.GetBytes("CRX3 SignedData\0").Concat(BitConverter.GetBytes(signed.Length)).Concat(signed).ToArray();
            sha.TransformBlock(prefix,0,prefix.Length,prefix,0);
            sha.TransformFinalBlock(data,12+n,data.Length-12-n);
            var digest=sha.Hash;
            sha.Initialize();
            foreach(int type in new[]{2,3})foreach(var proof in Fields(header,type)){
                byte[] key=Fields(proof,1).Single(),signature=Fields(proof,2).Single();
                Require(Verify(key,signature,digest,type==3));
                var fingerprint=sha.ComputeHash(key);
                developer|=fingerprint.Take(16).SequenceEqual(appId);
                store|=BitConverter.ToString(fingerprint).Replace("-","").ToLowerInvariant()==Publisher;
            }
        }
        Require(developer&&store);
        string root=Path.GetFullPath(folder)+Path.DirectorySeparatorChar;
        using(var stream=new MemoryStream(data,n+12,data.Length-n-12,false))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            Require(zip.Entries.Count<=8000);
            long remaining=160L*1024*1024;
            var buffer=new byte[65536];
            foreach(var entry in zip.Entries){
                string name=entry.FullName.TrimEnd('/');
                Require(name.Length>0&&!name.Contains("\\")&&!name.Contains(":")&&!name.Split('/').Any(s=>s.Length==0||s.EndsWith(".")||s.EndsWith(" ")||Regex.IsMatch(s,@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",RegexOptions.IgnoreCase)));
                string path=Path.GetFullPath(Path.Combine(root,name));
                Require(path.StartsWith(root,StringComparison.OrdinalIgnoreCase)&&entry.Length<=remaining);
                if(entry.FullName.EndsWith("/")||name.StartsWith("_metadata/",StringComparison.OrdinalIgnoreCase))continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var input=entry.Open())using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
                    int count;while((count=input.Read(buffer,0,buffer.Length))>0){
                        remaining-=count;Require(remaining>=0);output.Write(buffer,0,count);
                    }
                }
            }
        }
        Require(File.Exists(Path.Combine(root,"manifest.json")));
    }
}
