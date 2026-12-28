using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.IO;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
internal static class SafeIO{
    public static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static string Hex(byte[] h){return BitConverter.ToString(h).Replace("-","").ToLowerInvariant();}
    // Windows CNG implementation: same SHA-256 digest as the managed class, several times faster on large files.
    public static string Digest(Stream f){
        using(var h=new SHA256Cng()){
            var buffer=new byte[80*1024];int n;
            while((n=f.Read(buffer,0,buffer.Length))>0)h.TransformBlock(buffer,0,n,null,0);
            h.TransformFinalBlock(buffer,0,0);return Hex(h.Hash);
        }
    }
    public static string Digest(byte[] b){using(var h=new SHA256Cng())return Hex(h.ComputeHash(b));}
    public static string HashFile(string p){using(var f=File.OpenRead(p))return Digest(f);}
    public static string Plan(params string[] args){return Digest(Utf.GetBytes(new JavaScriptSerializer().Serialize(args)));}
    public static string Local(string input){
        if(String.IsNullOrWhiteSpace(input)||input.StartsWith(@"\\")||input.StartsWith("//")||Regex.IsMatch(input,@"^[A-Za-z]:[^\\/]")||input.Split('\\','/').Any(s=>s==".."||s.EndsWith(" ")||s.EndsWith(".")&&s!="."))
            throw App.Fail("unsafe_path","Expected an ordinary local path without traversal or device aliases.");
        var p=Path.GetFullPath(input);var root=Path.GetPathRoot(p);
        if(!Regex.IsMatch(root,@"^[a-zA-Z]:\\$")||p.Substring(root.Length).Contains(":")||new DriveInfo(root).DriveType==DriveType.Network)throw App.Fail("unsafe_path","Alternate streams and network paths not allowed.");
        var dir=root;
        foreach(var part in p.Substring(root.Length).Split('\\')){
            if(part=="")continue;
            if(part.IndexOfAny(Path.GetInvalidFileNameChars())>=0||Regex.IsMatch(part,@"^(AUX|CON|NUL|PRN|COM[0-9]|LPT[0-9])(\.|$)",RegexOptions.IgnoreCase))throw App.Fail("unsafe_path","Reserved filename.");
            dir=Path.Combine(dir,part);
            try{if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw App.Fail("unsafe_path","Reparse points are not accepted.");}
            catch(DirectoryNotFoundException){}catch(FileNotFoundException){}
        }return p;
    }
    public static string Output(string dest,string baseDir,string ext){
        var root=Local(baseDir??Environment.CurrentDirectory);
        if(!Directory.Exists(root))throw App.Fail("workspace_missing","Workspace must exist.");
        if(dest.StartsWith("\\")||dest.StartsWith("/"))throw App.Fail("unsafe_path","Use a relative or drive-qualified output.");
        var p=Local(Path.IsPathRooted(dest)?dest:Path.Combine(root,dest));
        if(!p.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))throw App.Fail("outside_workspace","Output not inside workspace.");
        if(!String.Equals(Path.GetExtension(p),ext,StringComparison.OrdinalIgnoreCase))throw App.Fail("wrong_extension","Expected "+ext+" output.");
        if(!Directory.Exists(Path.GetDirectoryName(p)))throw App.Fail("parent_missing","Output parent does not exist.");
        if(File.Exists(p)||Directory.Exists(p))throw App.Fail("output_exists","Refusing to overwrite: "+p);
        return p;
    }
    public static void Publish(string p,byte[] data,string expected,bool svg){
        var stage=Path.Combine(Path.GetDirectoryName(p),".affinity-"+Guid.NewGuid().ToString("N")+".tmp");bool ours=false;
        try{
            using(var f=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)){ours=true;f.Write(data,0,data.Length);f.Flush(true);}
            if(HashFile(stage)!=expected)throw new IOException("Staged digest mismatch.");
            if(svg)using(var f=File.OpenRead(stage)){Assets.InspectSvg(f);}
            Local(p);File.Move(stage,p);ours=false;
        }finally{if(ours)File.Delete(stage);}
    }
}
