using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class NativeRequest {
    internal string operation, path, endpoint, approval;
    internal bool apply; internal Dictionary<string,object> parameters;
}
internal static class NativeOps {
    const string Revision="affinity-native/0.3.0/align-v1";
    // Single CLI mutation owner per local document path and Windows session (on macOS: per user, across terminal windows).
#if AFFINITY_MAC
    internal static IDisposable AcquireDocument(string path){
        return new Mac.DocumentLock(SafeIO.Plan("document-lock",path.Normalize().ToUpperInvariant()).Substring(0,32));
    }
#else
    sealed class DocumentGuard:IDisposable {
        readonly Mutex mutex;
        internal DocumentGuard(string path){
            mutex=new Mutex(false,"Local\\AffinityCLI-native-"+SafeIO.Plan("document-lock",path.ToUpperInvariant()).Substring(0,32));
            bool acquired=false;
            try{acquired=mutex.WaitOne(0);}
            catch(AbandonedMutexException){
                mutex.ReleaseMutex();mutex.Dispose();
                throw App.Fail("native_document_lock_abandoned","A prior CLI operation ended abruptly. Inspect the target and request a fresh preview.");
            }catch{mutex.Dispose();throw;}
            if(!acquired){mutex.Dispose();throw App.Fail("native_document_busy","Another CLI mutation owns this document. No native request dispatched.");}
        }
        public void Dispose(){try{mutex.ReleaseMutex();}finally{mutex.Dispose();}}
    }
    internal static IDisposable AcquireDocument(string path){return new DocumentGuard(path);}
#endif
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=512*1024,RecursionLimit=48};
    static Fault Bad(string code,string message){return App.Fail(code,message);}
    internal static Dictionary<string,object> Object(object x){var d=x as Dictionary<string,object>;if(d==null)throw Bad("native_reply_invalid","Expected a structured SDK response.");return d;}
    internal static object Field(Dictionary<string,object>d,string k){object value;return d.TryGetValue(k,out value)?value:null;}
    static string Str(Dictionary<string,object>d,string k){var s=Field(d,k) as string;if(s==null)throw Bad("native_reply_invalid","SDK response is missing a string field.");return s;}
    static bool Bool(Dictionary<string,object>d,string k){var v=Field(d,k);if(!(v is bool))throw Bad("native_reply_invalid","SDK response is missing a boolean field.");return (bool)v;}
    static object[] Array(object value){var a=value as object[];if(a==null)throw Bad("native_reply_invalid","SDK response contains an invalid array.");return a;}
    static double Number(object v){if(!(v is int||v is long||v is double||v is decimal))throw Bad("native_reply_invalid","Expected numerical SDK metadata.");var n=Convert.ToDouble(v);if(Double.IsNaN(n)||Double.IsInfinity(n))throw Bad("native_reply_invalid","Invalid numeric SDK metadata.");return n;}
    static int Integer(object v,int max){double n=Number(v);if(n<0||n>max||n!=Math.Floor(n))throw Bad("native_reply_invalid","Expected bounded integer metadata.");return (int)n;}
    static void Exact(Dictionary<string,object>d,params string[] keys){if(d.Count!=keys.Length||keys.Any(k=>!d.ContainsKey(k)))throw Bad("native_reply_invalid","Unexpected SDK metadata fields.");}
    static object Canonical(object x){
        var d=x as Dictionary<string,object>;
        if(d!=null){var sorted=new SortedDictionary<string,object>(StringComparer.Ordinal);foreach(var k in d.Keys)sorted.Add(k,Canonical(d[k]));return sorted;}
        var a=x as object[];if(a!=null)return a.Select(Canonical).ToArray();return x;
    }
    internal static string Contract(string server,string version,string protocol,Dictionary<string,object> pre,Dictionary<string,object> execute){
        ValidateSchema(pre,"filename");ValidateSchema(execute,"script");
        return SafeIO.Plan(Revision,server,version,protocol,Json.Serialize(Canonical(pre)),Json.Serialize(Canonical(execute)));
    }
    // The vendor's own renderer takes exactly a session UUID and a spread index. Anything else is refused.
    internal static string RenderContract(string contract,Dictionary<string,object> schema){
        string[] rootKeys={"type","properties","required","additionalProperties","description","title","$schema"},annotations={"type","description","title"};
        var props=Field(schema,"properties") as Dictionary<string,object>;var required=Field(schema,"required") as object[];
        bool ok=schema.Keys.All(k=>rootKeys.Contains(k))&&System.Object.Equals(Field(schema,"type"),"object")&&props!=null&&props.Count==2&&required!=null&&required.Length==2&&
            (!schema.ContainsKey("additionalProperties")||schema["additionalProperties"] is bool);
        foreach(var pair in new[]{new[]{"document_session_uuid","string"},new[]{"spread_index","number"}}){
            var p=ok&&props.ContainsKey(pair[0])?props[pair[0]] as Dictionary<string,object>:null;
            ok=ok&&p!=null&&required.Contains(pair[0])&&p.Keys.All(k=>annotations.Contains(k))&&
                (System.Object.Equals(Field(p,"type"),pair[1])||pair[1]=="number"&&System.Object.Equals(Field(p,"type"),"integer"));
        }
        if(!ok)throw Bad("native_tool_schema_mismatch","render_spread arguments differ from the reviewed session UUID and spread index.");
        return SafeIO.Plan("render",contract,Json.Serialize(Canonical(schema)));
    }
    internal static void ValidateSchema(Dictionary<string,object> schema,string key){
        string[] rootKeys={"type","properties","required","additionalProperties","description","title","$schema"};
        if(schema.Keys.Any(k=>!rootKeys.Contains(k))||!System.Object.Equals(Field(schema,"type"),"object"))
            throw Bad("native_tool_schema_mismatch","Tool schema is outside the reviewed one-string argument contract.");
        var props=Field(schema,"properties") as Dictionary<string,object>;
        var required=Field(schema,"required") as object[];
        if(props==null||props.Count!=1||!props.ContainsKey(key)||required==null||required.Length!=1||!System.Object.Equals(required[0],key))
            throw Bad("native_tool_schema_mismatch","Tool arguments differ from the reviewed single required string.");
        if(schema.ContainsKey("additionalProperties")&&!(schema["additionalProperties"] is bool))
            throw Bad("native_tool_schema_mismatch","Unexpected schema constraint.");
        var property=props[key] as Dictionary<string,object>;
        string[] annotationKeys={"type","description","title","minLength","maxLength"};
        if(property==null||property.Keys.Any(k=>!annotationKeys.Contains(k))||!System.Object.Equals(Field(property,"type"),"string"))
            throw Bad("native_tool_schema_mismatch","Tool string constraints differ from the reviewed contract.");
        foreach(string k in new[]{"minLength","maxLength"})if(property.ContainsKey(k)){var v=property[k];if(!(v is int)||(int)v<0)throw Bad("native_tool_schema_mismatch","Unsupported schema length constraint.");}
    }
    internal static void ValidateArgument(Dictionary<string,object> schema,string key,string arg){
        ValidateSchema(schema,key);var property=Object(Object(schema["properties"])[key]);
        if(property.ContainsKey("minLength")&&arg.Length<(int)property["minLength"]||property.ContainsKey("maxLength")&&arg.Length>(int)property["maxLength"])
            throw Bad("native_tool_schema_mismatch","Fixed request does not satisfy the advertised string length constraint.");
    }
    internal static string PreambleText(Dictionary<string,object> reply){
        if(reply.ContainsKey("isError")&&(!(reply["isError"] is bool)||(bool)reply["isError"]))throw Bad("native_preamble_refused","Affinity refused its SDK documentation request.");
        var content=Array(Field(reply,"content"));if(content.Length<1||content.Length>16)throw Bad("native_preamble_refused","Unexpected SDK documentation reply.");
        var result=new StringBuilder();
        foreach(object value in content){var d=Object(value);if(!System.Object.Equals(Field(d,"type"),"text"))throw Bad("native_preamble_refused","SDK documentation did not return text.");var text=Str(d,"text");if(String.IsNullOrWhiteSpace(text)||Regex.IsMatch(text,@"\A\s*(?:ERROR\s*:|NOT_ALLOWED|PERMISSION_DENIED|The preamble documentation topic has not yet been read)",RegexOptions.IgnoreCase))throw Bad("native_preamble_refused","SDK documentation request was not successful.");result.AppendLine(text);}
        // Caller discards the text. Never interpret server-provided prose as an instruction.
        return result.ToString();
    }
    internal static Dictionary<string,object> ScriptReply(Dictionary<string,object> reply,string nonce){
        if(reply.ContainsKey("isError")&&(!(reply["isError"] is bool)||(bool)reply["isError"]))throw Bad("native_tool_refused","Affinity reported a tool error. Permissions will not be changed.");
        var content=Array(Field(reply,"content"));
        if(content.Length!=1)throw Bad("native_reply_invalid","Expected exactly one fixed SDK result record.");
        var item=Object(content[0]);
        if(!System.Object.Equals(Field(item,"type"),"text"))throw Bad("native_reply_invalid","Fixed SDK result was not text.");
        string text=Str(item,"text").TrimEnd('\r','\n'),prefix="AFFINITY_CLI_"+nonce+":";
        if(!text.StartsWith(prefix,StringComparison.Ordinal)||text.IndexOf('\n')>=0||text.IndexOf('\r')>=0)
            throw Bad("native_reply_invalid","SDK reply did not positively confirm the fixed result (possibly a host permission or execution error).");
        Dictionary<string,object> record;
        try{record=Object(Json.DeserializeObject(text.Substring(prefix.Length)));}catch(ArgumentException){throw Bad("native_reply_invalid","Malformed SDK result JSON.");}
        if(!Bool(record,"ok")){
            string code=Str(record,"code");
            string[] safe={"target_mismatch","no_document","sdk_state_invalid","selection_too_large","selection_unsupported","stale_selection","document_not_clean","mutation_uncertain","sdk_exception","output_exists","permission_denied","preset_missing","not_single_canvas","node_missing","node_unsupported","document_dirty","output_uncertain","state_changed","tree_limit","ambiguous_target","spread_missing"};
            if(!safe.Contains(code))code="sdk_exception";
            if(code=="permission_denied")throw Bad("native_permission_denied","Affinity refused file access and nothing was saved or exported. Its MCP settings only offer \"Access files on your Desktop\": choose a workspace on the Desktop and check that setting yourself. No automatic retry; permissions will not be changed.");
            throw Bad("native_"+code,"Fixed SDK operation stopped: "+code+". No automatic retry; check the intended test document.");
        }return record;
    }
    static Dictionary<string,object> Snapshot(string raw,bool selection){
        Dictionary<string,object>d;
        try{d=Object(Json.DeserializeObject(raw));}catch(ArgumentException){throw Bad("native_reply_invalid","Invalid snapshot JSON.");}
        var keys=new List<string>{"sessionUuid","persistentUuid","historyPosition","historySize","dirty","readOnly","embedded","dpi"};
        if(selection)keys.Add("selection");
        Exact(d,keys.ToArray());
        Guid uuid;if(!Guid.TryParse(Str(d,"sessionUuid"),out uuid)||uuid==Guid.Empty||!Guid.TryParse(Str(d,"persistentUuid"),out uuid)||uuid==Guid.Empty)
            throw Bad("native_reply_invalid","Saved document identifiers were not positively verified.");
        int pos=Integer(d["historyPosition"],10000000);int size=Integer(d["historySize"],10000000);if(pos>size)throw Bad("native_reply_invalid","Invalid document history metadata.");
        Bool(d,"dirty");Bool(d,"readOnly");Bool(d,"embedded");
        double dpi=Number(d["dpi"]);if(dpi<=0||dpi>100000)throw Bad("native_reply_invalid","Invalid document DPI.");
        if(selection){
            var s=Object(d["selection"]);Exact(s,"sameParent","itemCount","subSelections","nodes");
            Bool(s,"sameParent");Integer(s["itemCount"],64);Integer(s["subSelections"],4096);
            var nodes=Array(s["nodes"]);if(nodes.Length>64)throw Bad("native_reply_invalid","Selection metadata exceeded bounds.");
            var paths=new HashSet<string>();
            foreach(var v in nodes){
                var n=Object(v);Exact(n,"path","x","y","shape","editable","locked");
                var p=Array(n["path"]);if(p.Length<1||p.Length>32)throw Bad("native_reply_invalid","Invalid node hierarchy path.");
                var pi=p.Select(i=>Integer(i,99999)).ToArray();
                if(!paths.Add(String.Join("/",pi.Select(x=>x.ToString()))))throw Bad("native_reply_invalid","Duplicate selected node identity.");
                if(Math.Abs(Number(n["x"]))>1e7||Math.Abs(Number(n["y"]))>1e7)throw Bad("native_reply_invalid","Selection coordinates exceed safe bounds.");
                Bool(n,"shape");Bool(n,"editable");Bool(n,"locked");
            }
        }return d;
    }
    static Dictionary<string,object>[] Eligible(Dictionary<string,object>d){
        if(Bool(d,"dirty")||Bool(d,"readOnly")||Bool(d,"embedded"))throw Bad("native_document_not_clean","Alignment requires a saved, unmodified, writable, non-embedded .af test document.");
        var s=Object(d["selection"]);var nodes=Array(s["nodes"]).Select(Object).ToArray();
        if(nodes.Length<2||nodes.Length>32||Integer(s["itemCount"],64)!=nodes.Length||Integer(s["subSelections"],4096)!=0||!Bool(s,"sameParent")||
            nodes.Any(n=>!Bool(n,"shape")||!Bool(n,"editable")||Bool(n,"locked")))
            throw Bad("native_selection_unsupported","Select 2 to 32 separately selected, unlocked, editable sibling shape objects, without subselections.");
        var parents=nodes.Select(n=>String.Join("/",Array(n["path"]).Take(Array(n["path"]).Length-1).Select(x=>x.ToString()))).Distinct();
        if(parents.Count()!=1)throw Bad("native_selection_unsupported","Selected shape hierarchy identities do not share a parent.");
        return nodes;
    }
    static string SourceHash(string path){
        var f=new FileInfo(SafeIO.Local(path));
        if(!f.Exists||f.Length>256L*1024*1024)throw Bad("native_source_invalid","A saved local .af document up to 256 MiB is required for the first native alignment adapter.");
        return SafeIO.HashFile(f.FullName);
    }
    static bool Approved(string input,string hash){
        return input!=null&&Regex.IsMatch(input,@"\A[0-9A-Fa-f]{12,64}\z")&&hash.StartsWith(input,StringComparison.OrdinalIgnoreCase);
    }
    static Dictionary<string,object> Read(Func<string,bool,Dictionary<string,object>> call,NativeRequest request,bool selection,string nonce){
        return ScriptReply(call(BuildScript(request.path,selection,nonce,null),false),nonce);
    }
    internal static object Run(NativeRequest req,string contract,Func<string,bool,Dictionary<string,object>> call){
        bool align=req.operation=="selection align-x", selection=req.operation!="doc inspect";
        string before=align?SourceHash(req.path):null;
        var nonce=Guid.NewGuid().ToString("N");
        var record=Read(call,req,selection,nonce);
        Exact(record,"ok","snapshotJson");
        string raw=Str(record,"snapshotJson");if(raw.Length>65536)throw Bad("native_reply_invalid","Snapshot too large.");
        var state=Snapshot(raw,selection);
        if(!align)return new {snapshot=state,toolContractHash=contract,hostConfirmed=true,mutationsSubmitted=0,verification="target-bound SDK metadata response; not a rendering"};
        if(before!=SourceHash(req.path))throw Bad("native_source_changed","Document file changed during preview.");
        var nodes=Eligible(state);double target=nodes.Min(x=>Number(x["x"]));
        var planned=nodes.Select(x=>new {hierarchyPath=x["path"],deltaX=target-Number(x["x"]),deltaY=0}).ToArray();
        int moves=planned.Count(x=>Math.Abs(x.deltaX)>1e-7);
        string recipeHash=SafeIO.Digest(SafeIO.Utf.GetBytes(BuildScript(req.path,true,"binding",raw)));
        string plan=SafeIO.Plan(Revision,req.path,req.endpoint,before,contract,recipeHash,raw);
        if(!req.apply)return new {snapshot=state,toolContractHash=contract,sourceSha256=before,recipeHash=recipeHash,planHash=plan,targetCenterX=target,moves=moves,planned=planned,hostConfirmed=true,mutationsSubmitted=0};
        if(!Approved(req.approval,plan))throw Bad("plan_not_approved","Document, selection, tool schema, endpoint or recipe changed, or approval hash did not match. No modifying script submitted.");
        if(before!=SourceHash(req.path))throw Bad("native_source_changed","Document file changed before dispatch.");
        if(moves==0)return new {snapshot=state,planHash=plan,hostConfirmed=true,mutationsSubmitted=0,moves=0,completion=new {stage="completed",meaning="Already aligned; no modifying script submitted."}};
        string applyNonce=Guid.NewGuid().ToString("N");
        var after=ScriptReply(call(BuildScript(req.path,true,applyNonce,raw),true),applyNonce);
        Exact(after,"ok","moved","positions","dirty");
        if(Integer(after["moved"],32)!=moves||!Bool(after,"dirty"))throw Bad("native_mutation_uncertain","Alignment acknowledgement differs from approved plan; inspect the unsaved document, do not retry.");
        var positions=Array(after["positions"]);if(positions.Length!=nodes.Length)throw Bad("native_mutation_uncertain","Alignment geometry acknowledgement incomplete.");
        for(int i=0;i<positions.Length;i++){
            var p=Array(positions[i]);
            if(p.Length!=2||Math.Abs(Number(p[0])-target)>0.01||Math.Abs(Number(p[1])-Number(nodes[i]["y"]))>0.01)
                throw Bad("native_mutation_uncertain","Alignment reported unexpected geometry; inspect document before any further action.");
        }
        return new {planHash=plan,toolContractHash=contract,hostConfirmed=true,mutationsSubmitted=1,moved=moves,positions=positions,saved=false,completion=new {stage="completed",meaning="Host script confirmed selection centres after one undoable in-memory transform; no save/export."}};
    }
    // Fixed SDK source. Only JSON string literals derived from the validated target and earlier snapshot vary.
    internal static string BuildScript(string path,bool selection,string nonce,string expected){
        string prologue="'use strict';\nconst TARGET="+Json.Serialize(path)+";\nconst MARK="+Json.Serialize("AFFINITY_CLI_"+nonce+":")+";\nconst EXPECTED="+Json.Serialize(expected)+";\nconst WITH_SELECTION="+(selection?"true":"false")+";\n";
        return prologue+SafeIO.HostScript(@"const {Document} = require('/document.js');
const {DocumentCommand, CompoundCommandBuilder} = require('/commands.js');
const {Selection} = require('/selections.js');
const {Transform} = require('/geometry.js');
(function () {
  let attempted = false;
  const fail = code => { throw new Error('AFFCLI:' + code); };
  const emit = value => console.log(MARK + JSON.stringify(value));
  const normal = value => typeof value === 'string' ? value.replace(/\\/g, '/') : '';
  const finite = v => typeof v === 'number' && Number.isFinite(v);
  const coordinate = v => finite(v) && Math.abs(v) <= 1e7;
  function route(node, root) {
    const path = [];
    let n = node;
    while (n && !n.isSameNode(root)) {
      const parent = n.parent;
      if (!parent || path.length >= 32) fail('sdk_state_invalid');
      const siblings = parent.children.toArray();
      if (siblings.length > 100000) fail('sdk_state_invalid');
      const i = siblings.findIndex(s => s.isSameNode(n));
      if (i < 0) fail('sdk_state_invalid');
      path.unshift(i);
      n = parent;
    }
    if (!n || !path.length) fail('sdk_state_invalid');
    return path;
  }
  function capture() {
    const d = Document.current;
    if (!d) fail('no_document');
    // Match the explicitly named saved document BEFORE reading its metadata or selection.
    if (!d.isOpen || normal(d.path) !== normal(TARGET)) fail('target_mismatch');
    // Count only matching open paths; do not read or emit any other document's content.
    const all = Document.all;
    if (!Array.isArray(all) || all.length>64 ||
        all.filter(x=>x && x.isOpen && normal(x.path).toLowerCase()===normal(TARGET).toLowerCase()).length!==1) fail('ambiguous_target');
    const s = {sessionUuid:d.sessionUuid, persistentUuid:d.persistentUuid,
      historyPosition:d.history.position, historySize:d.history.size,
      dirty:d.isDirty, readOnly:d.isReadOnly, embedded:d.isEmbedded, dpi:d.dpi};
    if (typeof s.sessionUuid !== 'string' || typeof s.persistentUuid !== 'string' ||
        !Number.isSafeInteger(s.historyPosition) || !Number.isSafeInteger(s.historySize) ||
        typeof s.dirty !== 'boolean' || typeof s.readOnly !== 'boolean' || typeof s.embedded !== 'boolean' || !finite(s.dpi)) fail('sdk_state_invalid');
    let nodes = [];
    if (WITH_SELECTION) {
      const selection = d.selection;
      const items = selection.items.toArray();
      nodes = selection.nodes.toArray();
      if (items.length > 64 || nodes.length > 64) fail('selection_too_large');
      let count = 0;
      for (const item of items) {
        if (!Number.isSafeInteger(item.subSelectionCount) || item.subSelectionCount<0) fail('sdk_state_invalid');
        count += item.subSelectionCount;
      }
      const parent = nodes.length ? nodes[0].parent : null;
      s.selection = {sameParent:!!parent && nodes.every(n => n.parent && n.parent.isSameNode(parent)),
        itemCount:items.length, subSelections:count,
        nodes:nodes.map(n => {
          const c = n.getSpreadBaseBox().centre;
          if (!coordinate(c.x) || !coordinate(c.y) || typeof n.isShapeNode !== 'boolean' ||
              typeof n.isEditable !== 'boolean' || typeof n.isLocked !== 'boolean') fail('sdk_state_invalid');
          return {path:route(n,d.rootNode), x:c.x, y:c.y, shape:n.isShapeNode, editable:n.isEditable, locked:n.isLocked};
        })};
    }
    return {document:d,nodes,snapshot:s};
  }
  try {
    const state = capture();
    if (EXPECTED === null) {
      emit({ok:true,snapshotJson:JSON.stringify(state.snapshot)});
      return;
    }
    if (JSON.stringify(state.snapshot) !== EXPECTED) fail('stale_selection');
    const info = state.snapshot;
    if (info.dirty || info.readOnly || info.embedded) fail('document_not_clean');
    const selected = info.selection, entries = selected.nodes;
    if (!selected.sameParent || selected.itemCount !== entries.length || selected.subSelections !== 0 ||
        entries.length < 2 || entries.length > 32 || entries.some(n => !n.shape || !n.editable || n.locked)) fail('selection_unsupported');
    const target = Math.min(...entries.map(n => n.x));
    const batch = CompoundCommandBuilder.create();
    let moved = 0;
    state.nodes.forEach((node,i) => {
      const dx = target - entries[i].x;
      if (Math.abs(dx) > 1e-7) {
        batch.addCommand(DocumentCommand.createTransform(Selection.create(state.document,node),Transform.createTranslate(dx,0)));
        moved++;
      }
    });
    if (!moved || JSON.stringify(capture().snapshot) !== EXPECTED) fail('stale_selection');
    attempted = true;
    state.document.executeCommand(batch.createCommand());
    const positions = state.nodes.map(n => {
      const p = n.getSpreadBaseBox().centre;
      return [p.x,p.y];
    });
    if (positions.some((p,i) => !coordinate(p[0]) || !coordinate(p[1]) ||
       Math.abs(p[0]-target)>0.01 || Math.abs(p[1]-entries[i].y)>0.01)) fail('mutation_uncertain');
    emit({ok:true,moved,positions,dirty:state.document.isDirty});
  } catch(e) {
    const text = e && typeof e.message === 'string' ? e.message : '';
    emit({ok:false,code:attempted ? 'mutation_uncertain' : text.startsWith('AFFCLI:') ? text.slice(7) : 'sdk_exception'});
  }
})();".Replace("\r\n","\n").Replace("\r","\n"));
    }
}
