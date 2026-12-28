using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;
internal class Fault:Exception{internal string Code;internal Fault(string c,string m):base(m){Code=c;}}
internal static class App{
    static bool delivered,hostContacted;
    static readonly string[] Empty=new string[0];
    static readonly string[] Formats={".svg",".png",".jpg",".jpeg",".tif",".tiff",".pdf",".psd",".afdesign",".afpub",".afphoto"};
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    public static Fault Fail(string c,string m){return new Fault(c,m);}
    static Dictionary<string,object> Result(string cmd,bool preview=false,params string[] outputs){
        return new Dictionary<string,object>{{"command",cmd},{"schemaVersion",1},{"preview",preview},{"outputs",outputs},{"items",Empty},{"failed",Empty},{"partial",false},{"delivered",false}};
    }
    static int Print(object r){Console.WriteLine(Json.Serialize(r));return 0;}
    static int Error(int n,string c,string msg){Console.Error.WriteLine(Json.Serialize(new {code=c,error=msg,retryable=false,delivered=delivered,hostContacted=hostContacted,outputs=Empty,failed=Empty,items=Empty}));return n;}
    static Dictionary<string,string> Parse(string[] args,string flags){
        var opts=new Dictionary<string,string>();var valid=(flags+" --json").Split(' ');
        for(int i=1;i<args.Length;i++){var k=args[i];if(!valid.Contains(k)||opts.ContainsKey(k))throw Fail("invalid_args","Unknown or repeated: "+k);
            if(k=="--json"||k=="--apply"||k=="--headless"||k=="--desktop"||k=="--connect"||k=="--include-unsaved"){opts[k]="true";continue;}
            if(++i>=args.Length||args[i].StartsWith("--"))throw Fail("missing_value","Missing value for "+k);opts[k]=args[i];
        }return opts;
    }
    static string Get(Dictionary<string,string>d,string k,string fallback=null){return d.ContainsKey(k)?d[k]:fallback;}
    static string Need(Dictionary<string,string>d,string k){return Get(d,k)??Missing(k);}
    static string Missing(string k){throw Fail("missing_argument","Required: "+k);}
    static bool Approve(Dictionary<string,string>d,string h){var a=Get(d,"--approve");bool apply=d.ContainsKey("--apply");
        if(!apply&&a!=null)throw Fail("invalid_args","--approve requires --apply.");
        if(apply&&(a==null||!Regex.IsMatch(a,@"\A[0-9A-Fa-f]{12,64}\z")||!h.StartsWith(a,StringComparison.OrdinalIgnoreCase)))throw Fail("plan_not_approved","Review preview; --apply requires a matching --approve prefix of 12-64 hex digits.");
        return apply;
    }
    static Product Pick(string id){var p=Product.Discover().Find(x=>x.id==id);if(p==null)throw Fail("unknown_product","Use unified, photo2, designer2 or publisher2.");return p;}
    static bool CanOpen(string ext,Product p){return Formats.Contains(ext)||ext==".af"&&p.id=="unified";}
    static int Run(string[] args){
        var c=args.Length==0?"help":args[0].ToLowerInvariant();
        if(c=="--help"||c=="-h"||c=="help"){Parse(args,"");return Print(new {name="Affinity Creative CLI",version="1.1.0",defaultProduct="unified",usage=new[]{"doctor","capabilities [--product ID]","mcp-status [--endpoint URL]","mcp-tools [--endpoint URL] [--connect] [--schema TOOL]","sdk-reference","doc inspect --document FILE [--connect]","selection inspect --document FILE [--connect]","selection align-x --document FILE --connect [--apply --approve HASH]","layers inspect --document FILE --connect","layer rename --document FILE --node INDEX --name TEXT --connect","layer visibility --document FILE --node INDEX --visible true|false --connect","shape fill --document FILE --node INDEX --color RRGGBB --connect","text replace --document FILE --node INDEX --text TEXT --connect","doc save-copy --document FILE --workspace DIR --out NEW-DIR/copy.af --connect [--include-unsaved]","doc export-png --document FILE --workspace DIR --out NEW-DIR/image.png --connect [--preset PNG]","doc render --document FILE --out NEW-DIR/image.jpg --connect [--workspace DIR] [--spread 0]","describe --command COMMAND [--product ID]","v2 batch-plan --product photo2 --manifest JSON --workspace DIR --out-dir NEW --plan-out PLAN.json","v2 batch-check --product photo2 --plan PLAN.json","v2 interchange-check --product ID --file PATH","inspect --file PATH","script --recipe audit|align-x --out script.js [--workspace DIR]","palette --colors HEX,HEX --out sheet.svg [--workspace DIR]","launch [--product ID]","open --file PATH [--product ID] [--method file-contract|launch-argument]","batch | export | run-script : native execution capability gates"},common="Writes preview by default; --apply --approve <planHash 12+ digits>. Desktop dispatch also needs --desktop. Use --headless to prohibit dispatch. JSON is default."});}
        if(c=="describe"){
            string op=null;Dictionary<string,string> options;
            if(args.Length>1&&!args[1].StartsWith("--")){
                int i=1;while(i<args.Length&&!args[i].StartsWith("--"))i++;
                op=String.Join(" ",args.Skip(1).Take(i-1));
                options=Parse(new[]{"describe"}.Concat(args.Skip(i)).ToArray(),"--product");
            }else{options=Parse(args,"--command --product");op=Need(options,"--command");}
            return Print(CommandInfo.Describe(op,Pick(Get(options,"--product","unified")).id));
        }
        if(c=="v2"){
            if(args.Length<2)throw Fail("missing_argument","Use v2 batch-plan, batch-check or interchange-check.");
            var action=args[1].ToLowerInvariant();var rest=args.Skip(1).ToArray();
            if(action=="batch-plan"){
                var d=Parse(rest,"--product --manifest --workspace --out-dir --plan-out --apply --approve --headless");
                if(Pick(Get(d,"--product","photo2")).id!="photo2")throw Fail("unsupported","Official batch-job planning here targets Photo 2.");
                var plan=V2Batch.Plan(Need(d,"--manifest"),Need(d,"--workspace"),Need(d,"--out-dir"),Need(d,"--plan-out"));
                return Print(V2Batch.Prepare(plan,Approve(d,plan.planHash)));
            }
            if(action=="batch-check"){
                var d=Parse(rest,"--product --plan --headless");if(Pick(Get(d,"--product","photo2")).id!="photo2")throw Fail("unsupported","Batch check targets Photo 2 plans.");
                int exit;var result=V2Batch.Check(Need(d,"--plan"),out exit);Print(result);return exit;
            }
            if(action=="interchange-check"){
                var d=Parse(rest,"--product --file --headless");var p=Pick(Get(d,"--product","photo2"));if(p.generation!="v2")throw Fail("unsupported","Select a V2 product.");
                return Print(V2Batch.Interchange(p.id,Need(d,"--file")));
            }throw Fail("unsupported","Unknown V2 workflow.");
        }
        if(c=="doctor"||c=="capabilities"){var o=Parse(args,c=="doctor"?"--headless":"--product --headless");var r=Result(c);
            if(c=="doctor"){r["platform"]="windows";r["products"]=Product.Discover();r["discovery"]="Current-user MSIX package registry, not MSI/EXE installs.";r["hostContacted"]=false;}
            else{var id=Get(o,"--product");r["products"]=id==null?Product.Discover().Select(x=>x.Capabilities()).ToArray():new[]{Pick(id).Capabilities()};}return Print(r);}
        if(new[]{"doc","selection","layers","layer","shape","text"}.Contains(c)){
            if(args.Length<2)throw Fail("missing_argument","Use help or describe for available fixed semantic commands.");
            string operation=c+" "+args[1].ToLowerInvariant();bool workflow=WorkflowOps.Supports(operation);
            if(!workflow&&!new[]{"doc inspect","selection inspect","selection align-x"}.Contains(operation))
                throw Fail("unsupported","No reviewed adapter for that operation.");
            bool modifying=operation=="selection align-x"||workflow&&!WorkflowOps.ReadOnly(operation);
            var d=Parse(args.Skip(1).ToArray(),"--document --endpoint --product --headless --connect --timeout"+(modifying?" --apply --approve":"")+(workflow?WorkflowOps.Flags(operation):""));
            if(Pick(Get(d,"--product","unified")).id!="unified")throw Fail("unsupported","Fixed native SDK adapter requires unified Affinity, not V2.");
            string file=SafeIO.Local(Need(d,"--document"));
            if(!String.Equals(Path.GetExtension(file),".af",StringComparison.OrdinalIgnoreCase)||!File.Exists(file))
                throw Fail("native_target_required","Choose an explicitly saved, existing local .af document; no opening, creating or current-document default.");
            bool connect=d.ContainsKey("--connect"),apply=d.ContainsKey("--apply");string approve=Get(d,"--approve");
            if(approve!=null&&!apply)throw Fail("invalid_args","--approve requires --apply.");
            if(apply&&(!connect||approve==null||!Regex.IsMatch(approve,@"\A[0-9a-fA-F]{12,64}\z")))
                throw Fail("plan_not_approved","Native modification requires --connect --apply and at least 12 hex digits from the exact host-bound preview plan.");
            int seconds;if(!Int32.TryParse(Get(d,"--timeout","20"),out seconds)||seconds<1||seconds>30)throw Fail("invalid_timeout","Choose 1 to 30 seconds.");
            if(d.ContainsKey("--endpoint"))McpOwner.Endpoint(Get(d,"--endpoint"));
            var parameters=workflow?WorkflowOps.Parameters(operation,d):null;var r=Result(operation,!connect||modifying&&!apply);r["document"]=file;r["hostContacted"]=false;r["hostConfirmed"]=false;
            r["requiredInteraction"]="host";r["backend"]="Fixed native SDK over owner-verified Affinity MCP (experimental)";
            r["nativeAdapter"]="schema-bound; real Affinity handshake/operation acceptance still required";if(parameters!=null){r["parameters"]=parameters;if(parameters.ContainsKey("output"))r["outputs"]=new[]{(string)parameters["output"]};}
            if(!connect){r["next"]="Add --connect only while user-enabled Affinity MCP is running with this saved document current; no host contacted.";return Print(r);}
            var limit=Environment.GetEnvironmentVariable("ADOBE_MAX_INTERACTION");
            if(d.ContainsKey("--headless")||(!String.IsNullOrEmpty(limit)&&!new[]{"host","launch","human"}.Contains(limit.ToLowerInvariant())))
                throw Fail("interaction_blocked","Native SDK requires an already running host; interaction ceiling forbids contact.");
            using(var ownership=apply?NativeOps.AcquireDocument(file):null){
            var target=McpOwner.Choose(McpOwner.Discover(Get(d,"--endpoint")));
            var req=new NativeRequest{operation=operation,path=file,endpoint=target.endpoint,approval=approve,apply=apply,parameters=parameters};
            hostContacted=true;
            var native=McpWire.RunNative(McpOwner.Endpoint(target.endpoint),()=>McpOwner.Recheck(target),seconds*1000,req,()=>delivered=true);
            foreach(var field in (Dictionary<string,object>)Json.DeserializeObject(Json.Serialize(native)))r[field.Key]=field.Value;
            r["delivered"]=delivered;r["hostContacted"]=true;r["verificationOrigin"]="owner-verified real local Affinity host response";return Print(r);}
        }
        if(c=="sdk-reference"){var d=Parse(args,"--product --headless");if(Pick(Get(d,"--product","unified")).id!="unified")throw Fail("unsupported","SDK reference is for unified Affinity only.");
            var r=Result(c);r["hostContacted"]=false;r["networkAccessed"]=false;r["sources"]=new[]{
                new {topic="API modules and declarations",url="https://sdk.affinity.studio/"},
                new {topic="Script Editor",url="https://www.affinity.studio/help/running-scripts/"},
                new {topic="Document and selection transforms",url="https://www.affinity.studio/help/scripting-tutorial-swap-objects/"},
                new {topic="Official local MCP setup and permissions",url="https://www.affinity.studio/help/ai-connector-setup/"}};
            r["note"]="Offline links only; no MCP tools/call and no SDK script execution.";return Print(r);}
        if(c=="mcp-status"||c=="mcp-tools"){var d=Parse(args,"--endpoint --product --headless"+(c=="mcp-tools"?" --connect --timeout --schema":""));
            if(Pick(Get(d,"--product","unified")).id!="unified")throw Fail("unsupported","No native Affinity 2 MCP adapter.");
            bool connect=c=="mcp-tools"&&d.ContainsKey("--connect"); string requestedSchema=Get(d,"--schema"); if(requestedSchema!=null&&!Regex.IsMatch(requestedSchema,@"\A[A-Za-z0-9_.-]{1,128}\z"))throw Fail("invalid_tool_name","Choose one exact catalog tool name.");
            int seconds;if(!Int32.TryParse(Get(d,"--timeout","10"),out seconds)||seconds<1||seconds>30)throw Fail("invalid_timeout","Choose 1 to 30 seconds.");
            if(connect){
                var limit=Environment.GetEnvironmentVariable("ADOBE_MAX_INTERACTION");
                if(d.ContainsKey("--headless")||(!String.IsNullOrEmpty(limit)&&!new[]{"host","launch","human"}.Contains(limit.ToLowerInvariant())))
                    throw Fail("interaction_blocked","MCP connection requires a running host; --headless or your interaction ceiling forbids it.");
            }
            var listeners=McpOwner.Discover(Get(d,"--endpoint"));var r=Result(c,c=="mcp-tools"&&!connect);
            r["listeners"]=listeners;r["hostContacted"]=false;r["interaction"]=connect?"host":"headless";
            r["mcpBackend"]="Experimental legacy HTTP+SSE on explicit current-user MSIX-owned loopback; not a vendor-supported Windows CLI.";
            if(c=="mcp-tools"){
                r["allowedMethods"]=new[]{"initialize","notifications/initialized","tools/list"};
                r["toolCallsAllowed"]=false;r["requestedSchema"]=requestedSchema;
                if(connect){var target=McpOwner.Choose(listeners);hostContacted=true;r["catalog"]=McpWire.ReadCatalog(McpOwner.Endpoint(target.endpoint),()=>McpOwner.Recheck(target),seconds*1000,requestedSchema);r["hostContacted"]=true;}
            }return Print(r);
        }
        if(c=="mcp-call"){Parse(args,"--tool --headless --product");throw Fail("unsupported","Arbitrary MCP tools/call is disabled; catalog names do not authorise tool execution.");}
        if(c=="batch"||c=="export"||c=="run-script"){var o=Parse(args,"--headless --product");var p=Pick(Get(o,"--product","unified"));
            if(c=="run-script"&&p.id!="unified")throw Fail("unsupported","No V2 scripting adapter.");
            throw Fail("requires_desktop",c=="run-script"?"Prepare source with script, then run it in the unified app Script Editor.":"No verified native CLI backend. Use the application's desktop tools.");}
        if(c=="inspect"){var d=Parse(args,"--file --headless");var file=SafeIO.Local(Need(d,"--file"));var ext=Path.GetExtension(file).ToLowerInvariant();
            if(!File.Exists(file))throw Fail("file_missing","Input does not exist.");if(ext!=".af"&&!Formats.Contains(ext))throw Fail("unsupported_format","Extension not on the adapter allowlist.");
            var r=Result(c);r["file"]=file;r["extension"]=ext;r["candidateProductsByExtension"]=Product.Discover().Where(x=>CanOpen(ext,x)).Select(x=>x.id).ToArray();
            using(var f=File.OpenRead(file)){r["bytes"]=f.Length;r["sha256"]=SafeIO.Digest(f);f.Position=0;if(ext==".svg"){r["svg"]=Assets.InspectSvg(f);r["inspection"]="XML metadata; not rendered.";}else r["inspection"]="Opaque file: size, hash and extension only, not proof of readability.";}return Print(r);}
        if(c=="script"||c=="palette"){var d=Parse(args,"--workspace --out --apply --approve --headless "+(c=="script"?"--product --recipe":"--colors"));
            if(c=="script"&&Get(d,"--product","unified")!="unified")throw Fail("unsupported","SDK recipes target unified Affinity only.");
            var v=Need(d,c=="script"?"--recipe":"--colors");var path=SafeIO.Output(Need(d,"--out"),Get(d,"--workspace"),c=="script"?".js":".svg");
            var bytes=SafeIO.Utf.GetBytes(c=="script"?Assets.Source(v):Assets.Palette(v));var expected=SafeIO.Digest(bytes);
            var h=SafeIO.Plan("affinity-cli/1",c,v,path,expected);bool apply=Approve(d,h);
            if(apply)SafeIO.Publish(path,bytes,expected,c=="palette");
            var r=Result(c,!apply,c=="palette"?new[]{path}:Empty);r["artifactPath"]=path;r["artifactSha256"]=expected;r["planHash"]=h;r["interaction"]="headless";
            r["backend"]=c=="palette"?"standard SVG, not native export":"unified Affinity SDK source, not executed";
            r["items"]=new[]{new {input=v,output=path,status=apply?"verified":"planned",error=(string)null}};
            if(c=="script")r["hostStep"]="Review and paste the source into Affinity's Script Editor. Run on a disposable document; not an .afscripts bundle.";
            if(apply)r["completion"]=new {stage="verified",meaning="Staged artifact hash matched before atomic no-overwrite publish."};return Print(r);}
        if(c=="launch"||c=="open"){var d=Parse(args,"--product --apply --approve --desktop --headless"+(c=="open"?" --file --method":""));var p=Pick(Get(d,"--product","unified"));if(!p.registered)throw Fail("host_not_registered","Current-user MSIX registration not found.");
            string file=c=="open"?SafeIO.Local(Need(d,"--file")):null;string source=null;
            string method=c=="open"?Get(d,"--method"):"launch";
            if(c=="open"&&method!=null&&method!="file-contract"&&method!="launch-argument")throw Fail("invalid_open_method","Choose file-contract or launch-argument.");
            if(file!=null){if(!File.Exists(file))throw Fail("file_missing","Input does not exist.");if(!CanOpen(Path.GetExtension(file).ToLowerInvariant(),p))throw Fail("unsupported_format","Extension not allowed on this generation.");bool manifestArgs=p.SupportsLaunchArgument(Path.GetExtension(file));if(method==null)method=manifestArgs?"launch-argument":"file-contract";if(method=="launch-argument"&&!manifestArgs)throw Fail("open_method_unsupported","Matching full-trust application, alias and extension not confirmed in installed package manifest.");source=SafeIO.HashFile(file);}
            var h=SafeIO.Plan("affinity-cli/desktop/2",c,p.appId,p.version,file,source,method);bool apply=Approve(d,h);var r=Result(c,!apply);
            r["requiredInteraction"]="human";r["product"]=p.id;r["file"]=file;r["sha256"]=source;r["planHash"]=h;r["activationMethod"]=method;r["backend"]="Windows app activation; no automatic fallback; document load/render not verified.";r["fileOpenedVerified"]=false;
            if(apply){
                var limit=Environment.GetEnvironmentVariable("ADOBE_MAX_INTERACTION");if(d.ContainsKey("--headless")||!d.ContainsKey("--desktop")||!String.IsNullOrEmpty(limit)&&!String.Equals(limit,"human",StringComparison.OrdinalIgnoreCase))
                    throw Fail("interaction_blocked","Desktop apply needs --desktop and permission for human interaction. No host contacted.");
                if(file==null)r["processId"]=Desktop.Dispatch(p,null,()=>{delivered=true;hostContacted=true;});
                else using(var guard=File.OpenRead(file)){if(SafeIO.Digest(guard)!=source)throw Fail("plan_changed","Source changed.");r["processId"]=Desktop.Dispatch(p,file,()=>{delivered=true;hostContacted=true;},method);}
                r["delivered"]=true;r["hostContacted"]=true;r["completion"]=new {stage="submitted"};}return Print(r);}
        throw Fail("unknown_command","Run affinity help.");
    }
    [STAThread]static int Main(string[] args){Console.OutputEncoding=SafeIO.Utf;try{return Run(args);}
        catch(Fault ex){return Error(delivered||hostContacted&&ex.Code!="plan_not_approved"?1:2,ex.Code,ex.Message);}catch(XmlException ex){return Error(2,"invalid_svg",ex.Message);}
        catch(ArgumentException ex){return Error(2,"invalid_argument",ex.Message);}catch(UnauthorizedAccessException ex){return Error(delivered?1:2,delivered?"submission_uncertain":"access_denied",ex.Message);}
        catch(Exception ex){return Error(1,delivered?"submission_uncertain":"operation_failed",ex.Message);}}
}
