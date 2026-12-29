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
    static SHA256 Hasher(){
#if AFFINITY_MAC
        return SHA256.Create();   // CommonCrypto-backed on macOS
#else
        return new SHA256Cng();
#endif
    }
    // Windows CNG implementation: same SHA-256 digest as the managed class, several times faster on large files.
    public static string Digest(Stream f){
        using(var h=Hasher()){
            var buffer=new byte[80*1024];int n;
            while((n=f.Read(buffer,0,buffer.Length))>0)h.TransformBlock(buffer,0,n,null,0);
            h.TransformFinalBlock(buffer,0,0);return Hex(h.Hash);
        }
    }
    public static string Digest(byte[] b){using(var h=Hasher())return Hex(h.ComputeHash(b));}
    public static string HashFile(string p){using(var f=File.OpenRead(p))return Digest(f);}
    public static string Plan(params string[] args){return Digest(Utf.GetBytes(new JavaScriptSerializer().Serialize(args)));}
#if AFFINITY_MAC
    // macOS paths: absolute after resolution, local volume, no traversal, symbolic links or resource-fork names.
    // Backslashes are refused because the host script and the Windows edition treat them as separators.
    public static string Local(string input){
        if(String.IsNullOrWhiteSpace(input)||input.StartsWith("//")||input.IndexOf('\\')>=0||input.Any(Char.IsControl)||input.Split('/').Any(s=>s==".."||s=="..namedfork"))
            throw App.Fail("unsafe_path","Expected an ordinary local path without traversal, backslashes or control characters.");
        var p=Mac.SystemAlias(Path.GetFullPath(input));if(p.Length>1)p=p.TrimEnd('/');
        var dir="/";
        foreach(var part in p.Split('/')){
            if(part=="")continue;
            dir=Path.Combine(dir,part);
            try{if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw App.Fail("unsafe_path","Symbolic links are not accepted: "+dir);}
            catch(DirectoryNotFoundException){}catch(FileNotFoundException){}
        }
        if(Mac.NetworkVolume(p))throw App.Fail("unsafe_path","Network volumes are not allowed.");
        return p;
    }
    // Comparison form for paths inside the host: composed Unicode (the same name on APFS/HFS+) and no /private prefix.
    const string WindowsForm="replace(/\\\\/g,'/')",MacForm="normalize('NFC').replace(/^\\/private(?=\\/(?:tmp|var|etc)\\/)/,'')";
    internal static string HostScript(string body){
        string s=body.Replace("replace(/\\\\/g, '/')",WindowsForm);int at=s.IndexOf(WindowsForm,StringComparison.Ordinal);
        if(at<0||s.IndexOf(WindowsForm,at+1,StringComparison.Ordinal)>=0)throw new IOException("Host path comparison not found in the fixed recipe.");
        return s.Replace(WindowsForm,MacForm);
    }
#else
    internal static string HostScript(string body){return body;}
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
#endif
    public static string Output(string dest,string baseDir,string ext){
        var root=Local(baseDir??Environment.CurrentDirectory);
        if(!Directory.Exists(root))throw App.Fail("workspace_missing","Workspace must exist.");
        if(Path.DirectorySeparatorChar=='\\'&&(dest.StartsWith("\\")||dest.StartsWith("/")))throw App.Fail("unsafe_path","Use a relative or drive-qualified output.");
        var p=Local(Path.IsPathRooted(dest)?dest:Path.Combine(root,dest));
        if(!p.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw App.Fail("outside_workspace","Output not inside workspace.");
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
            Local(p);
#if AFFINITY_MAC
            Mac.MoveNew(stage,p);
#else
            File.Move(stage,p);
#endif
            ours=false;
        }finally{if(ours)File.Delete(stage);}
    }
}
