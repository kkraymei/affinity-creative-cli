using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

internal static class WorkflowOps {
    const string Revision="affinity-workflow/0.5.0/v1";
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=512*1024,RecursionLimit=40};
    static readonly string[] Ops={"layers inspect","doc save-copy","doc export-png","doc render","layer rename","layer visibility","shape fill","text replace"};
    internal static bool Supports(string op){return Ops.Contains(op);}
    internal static bool ReadOnly(string op){return op=="layers inspect";}
    internal static bool WritesFile(string op){return op=="doc save-copy"||op=="doc export-png";}
    // Affinity renders and the CLI writes the file, so no host file permission is involved.
    internal static bool Renders(string op){return op=="doc render";}
    internal static string Flags(string op){
        if(op=="doc render")return " --workspace --out --spread";
        if(op=="layers inspect")return "";
        if(op=="doc save-copy")return " --workspace --out --include-unsaved";
        if(op=="doc export-png")return " --workspace --out --preset";
        if(op=="layer rename")return " --node --name";
        if(op=="layer visibility")return " --node --visible";
        if(op=="shape fill")return " --node --color";
        if(op=="text replace")return " --node --text";
        throw App.Fail("unsupported","Unreviewed workflow command.");
    }
    static string Need(Dictionary<string,string>d,string k){string v;if(!d.TryGetValue(k,out v))throw App.Fail("missing_argument","Required: "+k);return v;}
    // The user's own Pictures folder, wherever the system says it is.
    static string Pictures(){
        string p=Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if(String.IsNullOrEmpty(p)||!Directory.Exists(p))throw App.Fail("workspace_missing",HostText.NoPictures);
        return p;
    }
    static string Limited(string s,int max,string label){if(String.IsNullOrEmpty(s)||s.Length>max||s.Any(Char.IsControl))throw App.Fail("invalid_argument",label+" must be bounded single-line text.");return s;}
    internal static Dictionary<string,object> Parameters(string op,Dictionary<string,string>d){
        var p=new Dictionary<string,object>();
        if(WritesFile(op)){
            string dest=OutputSafety.NewDestination(Need(d,"--workspace"),Need(d,"--out"),op=="doc save-copy"?".af":".png");
            p["output"]=dest;p["outputDir"]=Path.GetDirectoryName(dest);
            if(op=="doc save-copy")p["includeUnsaved"]=d.ContainsKey("--include-unsaved");
            else p["preset"]=Limited(d.ContainsKey("--preset")?d["--preset"]:"PNG",128,"PNG preset");
        }else if(Renders(op)){
            string dest=OutputSafety.NewDestination(d.ContainsKey("--workspace")?d["--workspace"]:Pictures(),Need(d,"--out"),".jpg");
            string spread=d.ContainsKey("--spread")?d["--spread"]:"0";
            if(!Regex.IsMatch(spread,@"\A(?:0|[1-9][0-9]{0,3})\z"))throw App.Fail("invalid_argument","--spread must be a zero-based index from 0 to 9999.");
            p["output"]=dest;p["outputDir"]=Path.GetDirectoryName(dest);p["spread"]=Int32.Parse(spread);
        }else if(!ReadOnly(op)){
            string node=Need(d,"--node");
            if(!Regex.IsMatch(node,@"\A(?:0|[1-9][0-9]{0,2})(?:/(?:0|[1-9][0-9]{0,2})){0,15}\z"))
                throw App.Fail("invalid_node","Use an exact slash-separated hierarchy index from layers inspect.");
            p["node"]=node;
            if(op=="layer rename")p["name"]=Limited(Need(d,"--name"),128,"Layer name");
            else if(op=="layer visibility"){var v=Need(d,"--visible");if(v!="true"&&v!="false")throw App.Fail("invalid_argument","--visible must be true or false.");p["visible"]=v=="true";}
            else if(op=="shape fill"){
                var v=Need(d,"--color");if(!Regex.IsMatch(v,@"\A#?[0-9A-Fa-f]{6}\z"))throw App.Fail("invalid_argument","Provide a six-digit RGB colour.");
                v=v.TrimStart('#');p["rgb"]=Enumerable.Range(0,3).Select(i=>Convert.ToInt32(v.Substring(i*2,2),16)).ToArray();
            }else if(op=="text replace"){string t=Limited(Need(d,"--text"),512,"Replacement text");if(t.IndexOfAny(new[]{'\ufffc','\u2028','\u2029'})>=0)throw App.Fail("invalid_argument","Only ordinary single-line replacement text is supported.");p["text"]=t;}
        }return p;
    }
    static Fault Bad(string msg){return App.Fail("workflow_reply_invalid",msg);}
    static Dictionary<string,object> Obj(object x){return NativeOps.Object(x);}
    static object Field(Dictionary<string,object>d,string k){return NativeOps.Field(d,k);}
    static string StringValue(object x){var s=x as string;if(s==null)throw Bad("Expected bounded SDK string.");return s;}
    static bool Boolean(object x){if(!(x is bool))throw Bad("Expected SDK boolean.");return (bool)x;}
    static double Number(object x){if(!(x is int||x is long||x is double||x is decimal))throw Bad("Expected SDK number.");double n=Convert.ToDouble(x);if(Double.IsNaN(n)||Double.IsInfinity(n))throw Bad("Invalid SDK number.");return n;}
    static int Integer(object x,int max){double n=Number(x);if(n<0||n>max||n!=Math.Floor(n))throw Bad("Invalid bounded SDK integer.");return (int)n;}
    static object[] ArrayValue(object x){var a=x as object[];if(a==null)throw Bad("Expected SDK array.");return a;}
    static void Exact(Dictionary<string,object>d,params string[] keys){if(d.Count!=keys.Length||keys.Any(k=>!d.ContainsKey(k)))throw Bad("Unexpected SDK fields.");}
    static bool Same(object a,object b){return String.Equals(Json.Serialize(a),Json.Serialize(b),StringComparison.Ordinal);}
    static string Body(){
        using(var f=Assembly.GetExecutingAssembly().GetManifestResourceStream("Affinity.Workflow.js")){
            if(f==null)throw new IOException("Embedded SDK recipe missing.");
            using(var r=new StreamReader(f,SafeIO.Utf))return SafeIO.HostScript(r.ReadToEnd().Replace("\r\n","\n").Replace("\r","\n"));
        }
    }
    internal static string Source(NativeRequest req,string nonce,string expected){
        return "'use strict';\nconst TARGET="+Json.Serialize(req.path)+";\nconst MARK="+Json.Serialize("AFFINITY_CLI_"+nonce+":")+";\nconst EXPECTED="+Json.Serialize(expected)+";\nconst OP="+Json.Serialize(req.operation)+";\nconst PARAMS="+Json.Serialize(req.parameters)+";\n"+Body();
    }
    static string HashSource(string path){
        var f=new FileInfo(SafeIO.Local(path));
        if(!f.Exists||f.Length<1||f.Length>256L*1024*1024)throw App.Fail("native_source_invalid","A saved local .af up to 256 MiB is required.");
        return SafeIO.HashFile(f.FullName);
    }
    static void Row(Dictionary<string,object>r){
        Exact(r,"path","kind","name","visible","editable","locked","children");
        if(!Regex.IsMatch(StringValue(r["path"]),@"\A[0-9]{1,3}(?:/[0-9]{1,3}){0,15}\z")||
           !new[]{"shape","artText","text","group","other"}.Contains(StringValue(r["kind"])))
            throw Bad("Invalid hierarchy metadata.");
        if(r["name"]!=null&&StringValue(r["name"]).Length>512)throw Bad("Layer description limit exceeded.");
        if(r["visible"]!=null)Boolean(r["visible"]);Boolean(r["editable"]);Boolean(r["locked"]);Integer(r["children"],256);
    }
    static Dictionary<string,object> Validate(string raw,NativeRequest req){
        if(raw.Length>192*1024)throw Bad("SDK snapshot too large.");
        var d=Obj(Json.DeserializeObject(raw));
        var keys=new List<string>{"sessionUuid","persistentUuid","historyPosition","historySize","dirty","readOnly","embedded","dpi"};
        if(ReadOnly(req.operation)||WritesFile(req.operation))keys.Add("layers");
        if(req.operation=="doc export-png")keys.Add("canvas");if(req.operation=="doc save-copy"&&Boolean(Field(d,"dirty")))keys.Add("observed");
        if(Renders(req.operation))keys.Add("canvas");
        else if(!ReadOnly(req.operation)&&!WritesFile(req.operation)){keys.Add("node");keys.Add("value");if(req.operation=="text replace")keys.Add("textStyle");}
        Exact(d,keys.ToArray());Guid id;
        foreach(var k in new[]{"sessionUuid","persistentUuid"})if(!Guid.TryParse(StringValue(d[k]),out id)||id==Guid.Empty)throw Bad("Saved target identity unavailable.");
        if(Integer(d["historyPosition"],10000000)>Integer(d["historySize"],10000000))throw Bad("Invalid history position.");
        Boolean(d["dirty"]);Boolean(d["readOnly"]);Boolean(d["embedded"]);if(Number(d["dpi"])<=0||Number(d["dpi"])>100000)throw Bad("Invalid DPI.");
        if(d.ContainsKey("layers")){
            var rows=ArrayValue(d["layers"]);if(rows.Length>256)throw Bad("Layer tree too large.");
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(object row in rows){var r=Obj(row);Row(r);if(!seen.Add(StringValue(r["path"])))throw Bad("Duplicate hierarchy path.");}
        }
        if(d.ContainsKey("observed")){
            var observed=ArrayValue(d["observed"]);var layers=ArrayValue(d["layers"]);
            if(observed.Length!=layers.Length)throw Bad("Incomplete observable dirty-document state.");
            for(int i=0;i<observed.Length;i++){
                var row=Obj(observed[i]);var layer=Obj(layers[i]);
                Exact(row,"path","kind","centre","solidRgba","artText");
                if(!Same(row["path"],layer["path"])||!Same(row["kind"],layer["kind"]))throw Bad("Dirty-document observation identity mismatch.");
                if(row["centre"]!=null){var p=ArrayValue(row["centre"]);if(p.Length!=2||p.Any(x=>Math.Abs(Number(x))>1e7))throw Bad("Invalid observed shape centre.");}
                if(row["solidRgba"]!=null){var p=ArrayValue(row["solidRgba"]);if(p.Length!=4)throw Bad("Invalid observed fill.");foreach(var v in p)Integer(v,255);}
                if(row["artText"]!=null&&StringValue(row["artText"]).Length>4096)throw Bad("Observed art text limit exceeded.");
            }
        }        if(req.operation=="doc save-copy"&&(Boolean(d["readOnly"])||Boolean(d["embedded"])||Boolean(d["dirty"])&&!Boolean(req.parameters["includeUnsaved"])))
            throw App.Fail("native_document_dirty","Save-copy of unsaved changes requires explicit --include-unsaved.");
        if(Renders(req.operation)){
            var canvas=Obj(d["canvas"]);Exact(canvas,"width","height","spreads","spread");
            foreach(var k in new[]{"width","height"})if(canvas[k]!=null&&(Number(canvas[k])<1||Number(canvas[k])>1e7))throw Bad("Invalid canvas size.");
            if(!Same(canvas["spread"],req.parameters["spread"])||Integer(canvas["spread"],9999)>=Integer(canvas["spreads"],10000))throw Bad("Requested spread was not confirmed.");
        }
        if(req.operation=="doc export-png"){
            var canvas=Obj(d["canvas"]);Exact(canvas,"width","height","spreads","pages","artboards","preset");
            if(Boolean(d["dirty"])||Boolean(d["embedded"])||Number(canvas["width"])<1||Number(canvas["width"])>4096||Number(canvas["height"])<1||Number(canvas["height"])>4096||
               Integer(canvas["spreads"],1)!=1||Integer(canvas["pages"],1)>1||Boolean(canvas["artboards"])||
               !Same(canvas["preset"],req.parameters["preset"]))throw Bad("PNG export requires one small, clean, saved canvas and an exact preset.");
        }
        if(d.ContainsKey("node")){
            var n=Obj(d["node"]);Row(n);
            if(!Same(n["path"],req.parameters["node"])||!Boolean(n["editable"])||Boolean(n["locked"])||
               Boolean(d["dirty"])||Boolean(d["readOnly"])||Boolean(d["embedded"])||StringValue(n["kind"])=="other")
                throw App.Fail("native_node_unsupported","Target must be an editable unlocked item in a clean saved document.");
            if(req.operation=="shape fill"){
                if(StringValue(n["kind"])!="shape")throw Bad("Expected a shape.");
                var rgba=ArrayValue(d["value"]);if(rgba.Length!=4)throw Bad("Expected solid RGBA.");foreach(var v in rgba)Integer(v,255);
            }else if(req.operation=="layer visibility")Boolean(d["value"]);
            else if(req.operation=="layer rename"){if(StringValue(d["value"]).Length>512)throw Bad("Layer name too long.");}
            else if(req.operation=="text replace"){if(StringValue(n["kind"])!="artText"||StringValue(d["value"]).Length>4096)throw Bad("Only bounded art text is supported.");Style(Obj(d["textStyle"]));}
        }
        return d;
    }
    static void Style(Dictionary<string,object>d){
        Exact(d,"font","family","glyphStyle","paragraphStyle","height","spacing","scaleX","scaleY","align","left","right","spaceBefore","spaceAfter","brush");
        foreach(var k in new[]{"font","family","glyphStyle","paragraphStyle"})if(StringValue(d[k]).Length>256)throw Bad("Text style string exceeds bound.");
        foreach(var k in new[]{"height","spacing","scaleX","scaleY","align","left","right","spaceBefore","spaceAfter"})Number(d[k]);
        var rgb=ArrayValue(d["brush"]);if(rgb.Length!=4)throw Bad("Text solid fill fingerprint invalid.");foreach(var x in rgb)Integer(x,255);
    }    static object Desired(NativeRequest r){
        if(r.operation=="layer rename")return r.parameters["name"];
        if(r.operation=="layer visibility")return r.parameters["visible"];
        if(r.operation=="shape fill")return ((int[])r.parameters["rgb"]).Concat(new[]{255}).ToArray();
        if(r.operation=="text replace")return r.parameters["text"];
        return null;
    }
    internal static object Run(NativeRequest req,string contract,Func<string,bool,Dictionary<string,object>> call,Func<string,int,Dictionary<string,object>> renderer=null){
        if(!Supports(req.operation)||req.parameters==null)throw App.Fail("unsupported","Unknown fixed workflow operation.");
        bool readOnly=ReadOnly(req.operation),render=Renders(req.operation),output=WritesFile(req.operation)||render;
        string before=readOnly?null:HashSource(req.path);
        if(output)OutputSafety.CheckNew((string)req.parameters["output"]);
        string nonce=Guid.NewGuid().ToString("N");
        var reply=NativeOps.ScriptReply(call(Source(req,nonce,null),false),nonce);
        Exact(reply,"ok","snapshotJson");
        string raw=StringValue(reply["snapshotJson"]);var state=Validate(raw,req);
        if(readOnly)return new {snapshot=state,hostConfirmed=true,mutationsSubmitted=0,toolContractHash=contract};
        if(before!=HashSource(req.path))throw App.Fail("native_source_changed","Source file changed during preflight.");
        object desired=Desired(req);
        bool noChange=!output&&Same(state["value"],desired);
        var shown=new Dictionary<string,object>(state);
        if(req.operation=="text replace"){var t=StringValue(shown["value"]);shown["value"]=new {length=t.Length,sha256=SafeIO.Digest(SafeIO.Utf.GetBytes(t))};}
        if(output&&!render){shown["layerCount"]=ArrayValue(shown["layers"]).Length;shown.Remove("layers");if(shown.ContainsKey("observed")){shown["observableNodeCount"]=ArrayValue(shown["observed"]).Length;shown.Remove("observed");shown["stateEvidence"]="Bound observable geometry, solid fills, art text and hierarchy; not a full pixel/content snapshot.";}}
        string recipeHash=SafeIO.Digest(SafeIO.Utf.GetBytes(Source(req,"binding",raw)));
        string plan=SafeIO.Plan(Revision,req.operation,req.path,req.endpoint,before,contract,recipeHash,Json.Serialize(req.parameters),raw);
        if(!req.apply)return new {snapshot=shown,planHash=plan,sourceSha256=before,recipeHash=recipeHash,toolContractHash=contract,
            proposed=req.parameters,noChange=noChange,hostConfirmed=true,mutationsSubmitted=0};
        if(req.approval==null||!Regex.IsMatch(req.approval,@"\A[0-9A-Fa-f]{12,64}\z")||!plan.StartsWith(req.approval,StringComparison.OrdinalIgnoreCase))
            throw App.Fail("plan_not_approved","Target state, source bytes, parameters, output or actual tool schema changed. No modifying script submitted.");
        if(noChange)return new {planHash=plan,hostConfirmed=true,mutationsSubmitted=0,noChange=true,completion=new {stage="completed",meaning="Already requested value; no native mutation."}};
        if(before!=HashSource(req.path))throw App.Fail("native_source_changed","Source changed before dispatch.");
        string dest=output?(string)req.parameters["output"]:null;
        if(render){
            // Nothing is written until the picture is complete, checked and still belongs to the approved state.
            int width,height;byte[] picture=RenderReply.Image(renderer(StringValue(state["sessionUuid"]),(int)req.parameters["spread"]),out width,out height);
            string again=Guid.NewGuid().ToString("N");
            var recheck=NativeOps.ScriptReply(call(Source(req,again,null),false),again);Exact(recheck,"ok","snapshotJson");
            if(!String.Equals(StringValue(recheck["snapshotJson"]),raw,StringComparison.Ordinal)||before!=HashSource(req.path))
                throw App.Fail("native_state_changed","The document changed while it was rendered. No file was written; request a new preview.");
            string digest=SafeIO.Digest(picture);
            OutputSafety.Reserve(dest);SafeIO.Publish(dest,picture,digest,false);
            if(SafeIO.HashFile(dest)!=digest)throw App.Fail("output_uncertain","Written image differs from the rendered bytes; inspect the new folder.");
            return new {snapshot=shown,planHash=plan,outputs=new[]{dest},originalSha256=before,hostConfirmed=true,mutationsSubmitted=0,
                outputVerification=new {path=dest,bytes=picture.Length,sha256=digest,format="image/jpeg",width=width,height=height,structureVerified=true,visualVerified=false},
                completion=new {stage="verified",meaning="Affinity rendered this spread and the CLI wrote it. Lossy JPEG preview at the size the host chose, not a preset export; document untouched."}};
        }
        if(output)OutputSafety.Reserve(dest);
        string next=Guid.NewGuid().ToString("N");
        var after=NativeOps.ScriptReply(call(Source(req,next,raw),true),next);
        if(output){
            Exact(after,"ok","operation","output","clean");
            if(!Same(after["operation"],req.operation)||!Same(after["output"],dest)||!Boolean(after["clean"]))throw App.Fail("native_output_uncertain","Host did not confirm expected output; inspect the reserved directory.");
            if(before!=HashSource(req.path))throw App.Fail("native_output_uncertain","Original source bytes changed; stop and inspect both files.");
            var verification=OutputSafety.Verify(dest,req.operation=="doc export-png");
            return new {planHash=plan,outputs=new[]{dest},originalSha256=before,hostConfirmed=true,mutationsSubmitted=1,outputVerification=verification,
                completion=new {stage="verified",meaning=req.operation=="doc save-copy"?"Host confirmed Save As to new path; original digest unchanged; native archive bytes/digest verified, reopen not yet proven.":"Host confirmed one PNG record; original digest unchanged; PNG structural integrity and digest verified, not visual fidelity."}};
        }
        if(req.operation=="text replace"){Exact(after,"ok","operation","value","dirty","textStyle");Style(Obj(after["textStyle"]));if(!Same(after["textStyle"],state["textStyle"]))throw App.Fail("native_mutation_uncertain","Limited text style fingerprint changed. Inspect the document and do not retry.");}else Exact(after,"ok","operation","value","dirty");
        if(!Same(after["operation"],req.operation)||!Same(after["value"],desired)||!Boolean(after["dirty"]))
            throw App.Fail("native_mutation_uncertain","Host reply did not confirm requested edit. Inspect the target; no retry.");
        return new {planHash=plan,hostConfirmed=true,mutationsSubmitted=1,resultValue=desired,saved=false,completion=new {stage="completed",meaning="Host reported fixed in-memory edit; no save."}};
    }
}
internal static class RenderReply {
    static Fault Bad(string message){return App.Fail("render_reply_invalid",message);}
    internal static byte[] Image(Dictionary<string,object> reply,out int width,out int height){
        object error;if(reply.TryGetValue("isError",out error)&&!(error is bool&&!(bool)error))throw App.Fail("render_refused","Affinity refused to render this spread. No file was written.");
        object content;var items=reply.TryGetValue("content",out content)?content as object[]:null;
        var item=items!=null&&items.Length==1?items[0] as Dictionary<string,object>:null;
        if(item==null||!Object.Equals(NativeOps.Field(item,"type"),"image")||!Object.Equals(NativeOps.Field(item,"mimeType"),"image/jpeg"))throw Bad("Expected exactly one JPEG image from render_spread.");
        var text=NativeOps.Field(item,"data") as string;
        if(String.IsNullOrEmpty(text)||text.Length%4!=0||text.Any(Char.IsWhiteSpace))throw Bad("Rendered image data is not plain base64.");
        byte[] data;try{data=Convert.FromBase64String(text);}catch(FormatException){throw Bad("Rendered image data is not valid base64.");}
        Probe(data,out width,out height);return data;
    }
    // Walks every JPEG segment up to the end marker, so truncated or padded data is refused. It does not judge the picture.
    static void Probe(byte[] b,out int width,out int height){
        width=height=0;bool scan=false;int i=2;
        if(b.Length<4||b[0]!=0xFF||b[1]!=0xD8)throw Bad("Rendered data is not a JPEG.");
        while(true){
            if(i+1>=b.Length||b[i]!=0xFF)throw Bad("Rendered JPEG is truncated or malformed.");
            while(i+1<b.Length&&b[i+1]==0xFF)i++;
            if(i+1>=b.Length)throw Bad("Rendered JPEG is truncated.");
            int marker=b[i+1];i+=2;
            if(marker==0xD9){if(i!=b.Length||!scan||width==0)throw Bad("Rendered JPEG has no image or trailing data.");return;}
            if(marker<0xC0||marker>=0xD0&&marker<=0xD8||i+2>b.Length)throw Bad("Unexpected JPEG marker.");
            int length=(b[i]<<8)|b[i+1];if(length<2||i+length>b.Length)throw Bad("Invalid JPEG segment length.");
            if(marker>=0xC0&&marker<=0xCF&&marker!=0xC4&&marker!=0xC8&&marker!=0xCC){
                if(width!=0||length<8)throw Bad("Invalid JPEG frame header.");
                height=(b[i+3]<<8)|b[i+4];width=(b[i+5]<<8)|b[i+6];if(width==0||height==0)throw Bad("Invalid JPEG dimensions.");
            }
            i+=length;
            if(marker!=0xDA)continue;
            if(width==0)throw Bad("JPEG scan precedes its frame header.");
            scan=true;
            while(i+1<b.Length&&!(b[i]==0xFF&&b[i+1]!=0&&b[i+1]!=0xFF&&(b[i+1]<0xD0||b[i+1]>0xD7)))i++;
        }
    }
}
internal static class OutputSafety {
#if AFFINITY_MAC
    static bool CreateNew(string name){return Mac.CreateNewDirectory(name);}
    internal static string[] Entries(string folder){return Mac.Entries(folder);}
#else
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool CreateDirectoryW(string name,IntPtr security);
    static bool CreateNew(string name){return CreateDirectoryW(name,IntPtr.Zero);}
    internal static string[] Entries(string folder){return Directory.GetFileSystemEntries(folder);}
#endif
    internal static string NewDestination(string workspace,string relative,string ext){
        string root=SafeIO.Local(workspace);
        if(!Directory.Exists(root)||Path.IsPathRooted(relative))throw App.Fail("invalid_output","Choose an existing workspace and relative NEW-FOLDER/file output.");
        var parts=relative.Replace('\\','/').Split('/');
        if(parts.Length!=2||parts.Any(x=>String.IsNullOrWhiteSpace(x)||x=="."||x==".."))
            throw App.Fail("invalid_output","Output must be exactly NEW-FOLDER/file inside the selected workspace.");
        string dest=SafeIO.Local(Path.Combine(root,relative));
        if(!dest.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!String.Equals(Path.GetExtension(dest),ext,StringComparison.OrdinalIgnoreCase))
            throw App.Fail("invalid_output","Output must be a "+ext+" file inside the selected workspace.");
        CheckNew(dest);return dest;
    }
    internal static void CheckNew(string path){
        string target=SafeIO.Local(path),parent=Path.GetDirectoryName(target),baseDir=Path.GetDirectoryName(parent);
        if(!Directory.Exists(baseDir)||Directory.Exists(parent)||File.Exists(parent)||File.Exists(target))
            throw App.Fail("output_exists","Output folder must be new; refuse to overwrite or reuse an existing directory.");
    }
    internal static void Reserve(string path){
        CheckNew(path);var parent=Path.GetDirectoryName(path);
        if(!CreateNew(parent))throw App.Fail("output_reservation_failed","Could not exclusively create the approved new output directory.");
        SafeIO.Local(path);if(Directory.EnumerateFileSystemEntries(parent).Any())throw App.Fail("output_reservation_failed","New output directory is not empty. No host write dispatched.");
    }
    internal static object Verify(string path,bool png){
        path=SafeIO.Local(path);
        string dir=Path.GetDirectoryName(path);var files=Entries(dir);
#if AFFINITY_MAC
        // Affinity keeps a small lock file beside a document it has open, and a saved copy is open. Only that exact name is expected.
        if(!png)files=files.Where(x=>x!=path+"~lock~"||new FileInfo(x).Length>4096).ToArray();
#endif
        if(files.Length!=1||!String.Equals(files[0],path,StringComparison.OrdinalIgnoreCase)||!File.Exists(path))
            throw App.Fail("native_output_uncertain","Expected exactly one output file; preserve folder and inspect.");
        var f=new FileInfo(path);if(f.Length<=0||f.Length>256L*1024*1024)throw App.Fail("native_output_uncertain","Output byte length invalid.");
        object image=null;if(png)image=PngCheck.Probe(path,4096);
        return new {path=path,bytes=f.Length,sha256=SafeIO.HashFile(path),png=image,nativeArchiveReopenVerified=false};
    }
}
internal static class PngCheck {
    static readonly uint[] Table=MakeTable();
    static uint[] MakeTable(){var t=new uint[256];for(uint v=0;v<256;v++){uint c=v;for(int i=0;i<8;i++)c=(c&1)!=0?(c>>1)^0xedb88320u:c>>1;t[v]=c;}return t;}
    static Fault Bad(string message){return App.Fail("invalid_png",message);}
    static uint ReadUInt(Stream f){byte[] b=Read(f,4);return ((uint)b[0]<<24)|((uint)b[1]<<16)|((uint)b[2]<<8)|b[3];}
    static uint Update(uint crc,byte b){return Table[(crc^b)&255]^(crc>>8);}
    static byte[] Read(Stream f,int count){var b=new byte[count];int pos=0;while(pos<count){int n=f.Read(b,pos,count-pos);if(n<=0)throw Bad("Truncated PNG data.");pos+=n;}return b;}
    static bool ValidDepth(int color,int depth){
        return color==0&&new[]{1,2,4,8,16}.Contains(depth)||color==2&&new[]{8,16}.Contains(depth)||
               color==3&&new[]{1,2,4,8}.Contains(depth)||(color==4||color==6)&&new[]{8,16}.Contains(depth);
    }
    static void CheckDeflate(byte[] z,uint width,uint height,int depth,int color,int interlace){
        if(z.Length<7||(z[0]&15)!=8||(z[0]>>4)>7||((z[0]<<8)+z[1])%31!=0||(z[1]&32)!=0)throw Bad("Invalid PNG zlib header.");
        uint expected=((uint)z[z.Length-4]<<24)|((uint)z[z.Length-3]<<16)|((uint)z[z.Length-2]<<8)|z[z.Length-1];
        int channels=color==2?3:color==4?2:color==6?4:1;
        int[,] passes=interlace==0?new[,]{{0,0,1,1}}:new[,]{{0,0,8,8},{4,0,8,8},{0,4,4,8},{2,0,4,4},{0,2,2,4},{1,0,2,2},{0,1,1,2}};
        uint a=1,b=0;var buf=new byte[32768];long total=0;
        try{
            using(var raw=new MemoryStream(z,2,z.Length-6,false))using(var data=new System.IO.Compression.DeflateStream(raw,System.IO.Compression.CompressionMode.Decompress)){
                for(int p=0;p<passes.GetLength(0);p++){
                    long w=width<=passes[p,0]?0:((long)width-passes[p,0]+passes[p,2]-1)/passes[p,2],h=height<=passes[p,1]?0:((long)height-passes[p,1]+passes[p,3]-1)/passes[p,3];
                    if(w==0||h==0)continue;
                    long rowBytes=(w*channels*depth+7)/8;
                    if(total+(rowBytes+1)*h>1024L*1024*1024)throw Bad("PNG decoded data exceeds safe 1 GiB bound.");
                    for(long y=0;y<h;y++){
                        int filter=data.ReadByte();if(filter<0||filter>4)throw Bad("PNG scanline filter or length invalid.");
                        a=(a+(uint)filter)%65521;b=(b+a)%65521;
                        long remaining=rowBytes;
                        while(remaining>0){
                            int n=data.Read(buf,0,(int)Math.Min(buf.Length,remaining));if(n<=0)throw Bad("Truncated PNG compressed scanlines.");
                            for(int i=0;i<n;i++){a+=buf[i];if(a>=65521)a-=65521;b+=a;if(b>=65521)b-=65521;}
                            remaining-=n;
                        }total+=rowBytes+1;
                    }
                }
                if(data.ReadByte()!=-1)throw Bad("Extra decoded PNG image data.");
            }
        }catch(InvalidDataException){throw Bad("PNG deflate stream invalid.");}
        if(((b<<16)|a)!=expected)throw Bad("PNG Adler-32 mismatch.");
    }
    internal static object Probe(string file,int limit){
        using(var f=File.OpenRead(file))using(var compressed=new MemoryStream()){
            if(f.Length>256L*1024*1024||!Read(f,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw Bad("PNG signature or file length invalid.");
            int chunks=0,depth=0,color=0,interlace=0;uint width=0,height=0;bool idat=false,end=false,closedIdat=false,plte=false;
            while(!end){
                uint length=ReadUInt(f);if(length>64u*1024*1024||chunks++>100000||f.Position+8L+length>f.Length)throw Bad("Invalid PNG chunk bounds.");
                var type=Read(f,4);string name=Encoding.ASCII.GetString(type);if(!Regex.IsMatch(name,@"\A[A-Za-z]{4}\z"))throw Bad("Invalid PNG chunk type.");
                uint crc=0xffffffffu;foreach(byte x in type)crc=Update(crc,x);
                if(chunks==1&&(name!="IHDR"||length!=13)||chunks>1&&name=="IHDR")throw Bad("Unexpected IHDR.");
                if(name=="IHDR"){
                    var h=Read(f,13);foreach(byte x in h)crc=Update(crc,x);
                    width=((uint)h[0]<<24)|((uint)h[1]<<16)|((uint)h[2]<<8)|h[3];height=((uint)h[4]<<24)|((uint)h[5]<<16)|((uint)h[6]<<8)|h[7];depth=h[8];color=h[9];interlace=h[12];
                    if(width==0||height==0||width>limit||height>limit||!ValidDepth(color,depth)||h[10]!=0||h[11]!=0||interlace>1)throw Bad("Unsupported PNG dimensions or format.");
                }else{
                    if(idat&&name!="IDAT")closedIdat=true;
                    if(name=="PLTE"){if(plte||idat||length==0||length>768||length%3!=0)throw Bad("Invalid PLTE.");plte=true;}
                    if(name=="IDAT"){if(closedIdat||color==3&&!plte)throw Bad("Invalid IDAT ordering.");idat=true;}
                    if(name=="IEND"){if(length!=0||!idat)throw Bad("Missing image data or invalid end.");end=true;}
                    uint left=length;while(left>0){var b=Read(f,(int)Math.Min(left,65536u));foreach(byte x in b)crc=Update(crc,x);if(name=="IDAT")compressed.Write(b,0,b.Length);left-=(uint)b.Length;}
                }
                if(ReadUInt(f)!=(crc^0xffffffffu))throw Bad("PNG chunk CRC mismatch.");
            }
            if(f.Position!=f.Length)throw Bad("Trailing data after PNG end.");
            CheckDeflate(compressed.ToArray(),width,height,depth,color,interlace);
            return new {width=width,height=height,crcVerified=true,deflateVerified=true,visualVerified=false};
        }
    }
}
