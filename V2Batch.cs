using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;

internal sealed class V2Item {
    public string source {get;set;} public string sourceSha256 {get;set;} public long sourceBytes {get;set;} public string output {get;set;}
}
internal sealed class V2Plan {
    public int schemaVersion {get;set;} public string product {get;set;} public string format {get;set;}
    public string manifest {get;set;} public string manifestSha256 {get;set;} public string workspace {get;set;}
    public string outputDir {get;set;} public string planFile {get;set;} public V2Item[] items {get;set;} public string planHash {get;set;}
}
internal static class V2Batch {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=512*1024,RecursionLimit=24};
    static readonly string[] Inputs={".png",".jpg",".jpeg",".tif",".tiff",".afphoto",".webp"};
    static readonly string[] Exchange={".svg",".pdf",".png",".jpg",".jpeg",".tif",".tiff"};
    const string Revision="affinity-photo2-manual-batch/v1";
    static string Digest(V2Plan p){
        var values=new List<string>{Revision,p.product,p.format,p.manifest,p.manifestSha256,p.workspace,p.outputDir,p.planFile};
        foreach(var i in p.items){values.Add(i.source);values.Add(i.sourceSha256);values.Add(i.sourceBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));values.Add(i.output);}
        return SafeIO.Plan(values.ToArray());
    }
    static string HashInput(string file,out long size){
        string p=SafeIO.Local(file);var f=new FileInfo(p);
        if(!f.Exists||f.Length<1||f.Length>256L*1024*1024||!Inputs.Contains(Path.GetExtension(p).ToLowerInvariant()))
            throw App.Fail("invalid_batch_input","Choose an explicitly listed supported Photo 2 image file, 1–256 MiB. Format eligibility is not native decode proof.");
        size=f.Length;return SafeIO.HashFile(p);
    }
    internal static V2Plan Plan(string manifest,string workspace,string outDir,string planOut){
        manifest=SafeIO.Local(manifest);workspace=SafeIO.Local(workspace);
        var info=new FileInfo(manifest);
        if(!info.Exists||info.Length<2||info.Length>128*1024)throw App.Fail("invalid_batch_manifest","Provide a small local JSON input manifest.");
        string raw=File.ReadAllText(manifest,SafeIO.Utf);var parsed=Json.DeserializeObject(raw) as Dictionary<string,object>;
        object[] arr=parsed!=null&&parsed.Count==1&&parsed.ContainsKey("inputs")?parsed["inputs"] as object[]:null;
        if(arr==null||arr.Length<1||arr.Length>32||arr.Any(x=>!(x is string)))throw App.Fail("invalid_batch_manifest","Use {\"inputs\":[\"file1.png\",\"file2.jpg\"]}, 1–32 explicit paths.");
        if(outDir.IndexOfAny(new[]{'/','\\'})>=0)throw App.Fail("invalid_output","Choose one new output folder name.");
        string dummy=OutputSafety.NewDestination(workspace,outDir+Path.DirectorySeparatorChar+"fixture.png",".png");
        string outputDir=Path.GetDirectoryName(dummy),planFile=SafeIO.Output(planOut,workspace,".json");
        if(String.Equals(manifest,planFile,StringComparison.OrdinalIgnoreCase))throw App.Fail("output_exists","Plan file cannot replace the input manifest.");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var sources=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list=new List<V2Item>();long total=0;
        foreach(string value in arr.Cast<string>()){
            string source=SafeIO.Local(Path.IsPathRooted(value)?value:Path.Combine(Path.GetDirectoryName(manifest),value));
            string output=SafeIO.Local(Path.Combine(outputDir,Path.GetFileNameWithoutExtension(source)+".png"));
            if(!sources.Add(source)||!names.Add(output))throw App.Fail("batch_name_collision","Duplicate input or output basename; resolve collisions before opening Photo 2.");
            long size;string hash=HashInput(source,out size);total+=size;if(total>512L*1024*1024)throw App.Fail("batch_input_limit","Combined source cap is 512 MiB per plan.");
            list.Add(new V2Item{source=source,sourceSha256=hash,sourceBytes=size,output=output});
        }
        var p=new V2Plan{schemaVersion=1,product="photo2",format="png",manifest=manifest,manifestSha256=SafeIO.HashFile(manifest),workspace=workspace,outputDir=outputDir,planFile=planFile,items=list.ToArray()};
        p.planHash=Digest(p);return p;
    }
    internal static object Prepare(V2Plan p,bool apply){
        if(apply){
            if(SafeIO.HashFile(p.manifest)!=p.manifestSha256)throw App.Fail("plan_changed","Input manifest changed.");
            foreach(var i in p.items){long size;if(HashInput(i.source,out size)!=i.sourceSha256||size!=i.sourceBytes)throw App.Fail("plan_changed","Batch source changed before preparation.");}
            if(File.Exists(p.planFile))throw App.Fail("output_exists","Plan already exists.");
            OutputSafety.Reserve(Path.Combine(p.outputDir,"fixture.png"));
            var bytes=SafeIO.Utf.GetBytes(Json.Serialize(p)+"\n");SafeIO.Publish(p.planFile,bytes,SafeIO.Digest(bytes),false);
        }
        return new {command="v2 batch-plan",schemaVersion=1,preview=!apply,hostContacted=false,delivered=false,planHash=p.planHash,plan=p,
            outputs=apply?new[]{p.planFile}:new string[0],expectedOutputs=p.items.Select(i=>i.output).ToArray(),nativeExecuted=false,
            next=new[]{"In Affinity Photo 2 choose File > New Batch Job.","Add exactly the listed source files.","Choose Save into and the new output folder, not original location.","Select Save as PNG alone; leave size unchanged and no macros unless separately planned.","Complete the job manually, then run v2 batch-check against this plan file."},
            verification="Official Photo 2 dialog workflow; CLI prepares and verifies local files only, does not automate the V2 UI or attest native provenance.",
            completion=apply?new {stage="verified",meaning="Prepared approved manual job plan and empty output directory."}:null};
    }
    static V2Plan Load(string file){
        file=SafeIO.Local(file);var info=new FileInfo(file);if(!info.Exists||info.Length<2||info.Length>512*1024)throw App.Fail("invalid_batch_plan","Plan file missing or oversized.");
        V2Plan p;
        try{p=Json.Deserialize<V2Plan>(File.ReadAllText(file,SafeIO.Utf));}catch{throw App.Fail("invalid_batch_plan","Invalid plan JSON.");}
        if(p==null||p.schemaVersion!=1||p.product!="photo2"||p.format!="png"||p.items==null||p.items.Length<1||p.items.Length>32||
           p.manifest==null||p.manifestSha256==null||p.workspace==null||p.outputDir==null||p.planFile==null||p.planHash==null||
           !String.Equals(SafeIO.Local(p.planFile),file,StringComparison.OrdinalIgnoreCase)||!String.Equals(SafeIO.Local(p.workspace),Path.GetDirectoryName(SafeIO.Local(p.outputDir)),StringComparison.OrdinalIgnoreCase))
            throw App.Fail("invalid_batch_plan","Plan structural identity does not match the approved local layout.");
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var i in p.items){
            if(i==null||i.source==null||i.sourceSha256==null||i.output==null||i.sourceBytes<1||
               !String.Equals(SafeIO.Local(i.source),i.source,StringComparison.OrdinalIgnoreCase)||
               !String.Equals(SafeIO.Local(Path.Combine(p.outputDir,Path.GetFileNameWithoutExtension(i.source)+".png")),SafeIO.Local(i.output),StringComparison.OrdinalIgnoreCase)||
               !paths.Add(i.output))throw App.Fail("invalid_batch_plan","Plan item path or identity invalid.");
        }
        if(!String.Equals(Digest(p),p.planHash,StringComparison.OrdinalIgnoreCase))throw App.Fail("invalid_batch_plan","Plan content digest does not match.");
        return p;
    }
    internal static object Check(string file,out int exit){
        var p=Load(file);var ok=new List<string>();var failed=new List<string>();var items=new List<object>();
        if(!Directory.Exists(p.outputDir))throw App.Fail("batch_output_missing","Approved output directory is missing.");
        SafeIO.Local(p.outputDir);
        foreach(var i in p.items){
            try{
                long size;if(HashInput(i.source,out size)!=i.sourceSha256||size!=i.sourceBytes)throw App.Fail("source_changed","Source changed after preparation.");
                string output=SafeIO.Local(i.output);if(!File.Exists(output))throw App.Fail("output_missing","Expected PNG is not present.");
                var png=PngCheck.Probe(output,32768);string hash=SafeIO.HashFile(output);
                ok.Add(output);items.Add(new {input=i.source,output=output,status="verified",sha256=hash,png=png});
            }catch(Exception e){var fault=e as Fault;failed.Add(i.source);items.Add(new {input=i.source,output=i.output,status="failed",code=fault==null?"verification_failed":fault.Code});}
        }
        var expected=new HashSet<string>(p.items.Select(i=>i.output),StringComparer.OrdinalIgnoreCase);
        int extra=Directory.GetFileSystemEntries(p.outputDir).Count(x=>!expected.Contains(x));
        bool complete=failed.Count==0&&extra==0;bool partial=ok.Count>0&&failed.Count>0;
        exit=complete?0:partial?3:1;
        return new {command="v2 batch-check",schemaVersion=1,preview=false,outputs=ok,failed=failed,items=items,partial=partial,
            unexpectedEntries=extra,completed=complete,nativeExecuted=false,hostContacted=false,delivered=false,planHash=p.planHash,
            error=complete?null:"One or more source/output checks failed or unexpected entries exist.",
            completion=complete?new {stage="verified",meaning="All planned local PNG files pass CRC, deflate, scanline and digest checks; original input bytes unchanged. Native provenance and visual correctness are unverified."}:null};
    }
    internal static object Interchange(string product,string file){
        file=SafeIO.Local(file);string ext=Path.GetExtension(file).ToLowerInvariant();var info=new FileInfo(file);
        if(!Exchange.Contains(ext)||!info.Exists||info.Length<1||info.Length>256L*1024*1024)
            throw App.Fail("unsupported_format","Choose a bounded SVG, PDF, PNG, JPEG or TIFF interchange file documented for the V2 apps.");
        object details=null;string evidence;
        if(ext==".svg"){using(var f=File.OpenRead(file))details=Assets.InspectSvg(f);evidence="SVG XML metadata without external resources; not visual render.";}
        else if(ext==".png"){details=PngCheck.Probe(file,32768);evidence="PNG CRC, deflate, scanlines and digest; not native decode or visual proof.";}
        else{
            using(var f=File.OpenRead(file)){
                var head=new byte[5];int n=f.Read(head,0,head.Length);bool ok=false;
                if(ext==".pdf")ok=n>=5&&Encoding.ASCII.GetString(head)=="%PDF-";
                else if(ext==".jpg"||ext==".jpeg"){if(n>=2&&head[0]==255&&head[1]==216&&f.Length>=4){f.Position=f.Length-2;ok=f.ReadByte()==255&&f.ReadByte()==217;}}
                else ok=n>=4&&(head[0]==73&&head[1]==73&&head[2]==42&&head[3]==0||head[0]==77&&head[1]==77&&head[2]==0&&head[3]==42);
                if(!ok)throw App.Fail("invalid_interchange","File header/trailer does not match its interchange extension.");
            }evidence="Conservative header/trailer and digest only; not full format decoding.";
        }
        return new {command="v2 interchange-check",schemaVersion=1,product=product,file=file,sha256=SafeIO.HashFile(file),bytes=info.Length,extension=ext,details=details,
            evidence=evidence,nativeOpened=false,hostContacted=false,delivered=false,preview=false,outputs=new string[0]};
    }
}
