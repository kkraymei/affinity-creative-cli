using System;
using System.Net;
using System.IO;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
internal static class McpWire {
    // Restricted MCP transport: catalog plus fixed, schema-checked native SDK operations. No generic public RPC.
    const string Protocol="2025-11-25";
    static readonly string[] Versions={Protocol,"2025-06-18","2025-03-26","2024-11-05"};
    const int MaxEvent=512*1024,MaxTotal=4*1024*1024,MaxRenderEvent=24*1024*1024;
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=MaxEvent,RecursionLimit=32};
    static Dictionary<string,object> Obj(object v){var d=v as Dictionary<string,object>;if(d==null)throw App.Fail("mcp_protocol_error","Expected JSON object in MCP response.");return d;}
    static object Field(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)?v:null;}
    static string Str(Dictionary<string,object> d,string k){return Field(d,k) as string;}
    static object[] Arr(object value){var a=value as object[];if(a==null)throw App.Fail("mcp_protocol_error","Expected MCP array.");return a;}
    static Fault Bad(string msg){return App.Fail("mcp_protocol_error",msg);}
    internal static Uri SessionEndpoint(Uri sse,string data){
        Uri post;
        if(String.IsNullOrEmpty(data)||data.Length>2048||data.IndexOfAny(new[]{'\r','\n','\\','#'})>=0||
           !Uri.TryCreate(sse,data, out post)||post.Scheme!="http"||post.UserInfo!=""||post.Host!=sse.Host||post.Port!=sse.Port||
           post.Fragment!=""||post.AbsolutePath==sse.AbsolutePath)
            throw App.Fail("mcp_session_endpoint_refused","MCP advertised a non-local or invalid session POST endpoint.");
        return post;
    }
    // Test seam used only by the separately built fixture, never exposed in the CLI.
    internal static object ReadCatalog(Uri address,Action verifyOwner,int milliseconds,string requestedSchema=null){
        return WithSession(address,verifyOwner,milliseconds,s=>s.ReadCatalog(requestedSchema));
    }
    internal static object RunNative(Uri address,Action verifyOwner,int milliseconds,NativeRequest request,Action markMutationSubmitted){
        return WithSession(address,verifyOwner,milliseconds,s=>s.Native(request,markMutationSubmitted));
    }
    static object WithSession(Uri address,Action verifyOwner,int milliseconds,Func<Session,object> action){
        var watch=Stopwatch.StartNew();
        HttpWebRequest get=null;
        HttpWebResponse response=null;StreamReader reader=null;
        Timer timer=null;
        try{
            verifyOwner();
            get=Request(address,"GET",milliseconds);get.Accept="text/event-stream";
            timer=new Timer(_=>{try{get.Abort();}catch{}},null,milliseconds,Timeout.Infinite);
            response=(HttpWebResponse)get.GetResponse();
            verifyOwner();
            if(response.StatusCode!=HttpStatusCode.OK||
               !IsSseContentType(response.ContentType))
                throw Bad("Server did not return a successful SSE response.");
            var body=response.GetResponseStream();
#if AFFINITY_MAC
            body=new Mac.DeadlineStream(body,()=>milliseconds-watch.ElapsedMilliseconds);
#endif
            reader=new StreamReader(body,new UTF8Encoding(false,true),false,4096);
            var s=new Session(address,reader,verifyOwner,watch,milliseconds);
            return action(s);
        }catch(WebException ex){
            if(ex.Response!=null)ex.Response.Close();
            if(watch.ElapsedMilliseconds>=milliseconds||ex.Status==WebExceptionStatus.Timeout||ex.Status==WebExceptionStatus.RequestCanceled)
                throw App.Fail("mcp_timeout","MCP connection exceeded its time budget; check delivered before considering any retry.");
            throw App.Fail("mcp_http_failed","MCP HTTP request failed; redirects, auth challenges and non-success responses are not followed.");
        }catch(IOException){
            if(watch.ElapsedMilliseconds>=milliseconds)throw App.Fail("mcp_timeout","MCP SSE read exceeded its time budget.");
            throw App.Fail("mcp_disconnected","MCP session ended unexpectedly; check delivered before considering any retry.");
        }catch(ArgumentException){throw Bad("Invalid bounded MCP JSON or UTF-8 response.");}
        finally{if(timer!=null)timer.Dispose();if(reader!=null)reader.Dispose();if(response!=null)response.Dispose();if(get!=null)get.Abort();}
    }
    // Real Windows Affinity emits two identical Content-Type headers. .NET combines
    // them with a comma. Accept only the bounded repetition of the same SSE media
    // type (optional UTF-8 charset); never accept a conflicting media type.
    internal static bool IsSseContentType(string contentType){
        if(String.IsNullOrEmpty(contentType)||contentType.Length>512)return false;
        var values=contentType.Split(',');
        return values.Length<=4&&values.All(v=>Regex.IsMatch(v,@"\A\s*text/event-stream\s*(?:;\s*charset\s*=\s*(?:utf-8|""utf-8"")\s*)?\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant));
    }
    static HttpWebRequest Request(Uri u,string method,int ms){
        var q=(HttpWebRequest)WebRequest.Create(u);
        q.Method=method;q.AllowAutoRedirect=false;q.Proxy=null;q.UseDefaultCredentials=false;q.Credentials=null;q.PreAuthenticate=false;
        q.Timeout=Math.Max(1,ms);q.ReadWriteTimeout=Math.Max(1,ms);q.AutomaticDecompression=DecompressionMethods.None;
        q.MaximumResponseHeadersLength=16;q.UserAgent="AffinityCreativeCLI-Local/1.1.0";
        // Fixed small local POSTs: do not wait for an interim 100 Continue (up to 350 ms per process if the host omits it).
        q.ServicePoint.Expect100Continue=false;
        return q;
    }
    sealed class Session {
        readonly Uri sse;readonly StreamReader input;readonly Action verify;readonly Stopwatch watch;readonly int budget;
        int readCount,id,eventLimit=MaxEvent,totalLimit=MaxTotal;Uri post; Dictionary<string,object> preambleSchema,executeSchema,renderSchema; string serverName,serverBuild,negotiatedVersion;
        internal Session(Uri u,StreamReader r,Action v,Stopwatch w,int limit){sse=u;input=r;verify=v;watch=w;budget=limit;}
        int Remaining(){long left=budget-watch.ElapsedMilliseconds;if(left<=0)throw App.Fail("mcp_timeout","MCP session exceeded its time budget.");return (int)left;}
        string Line(){
            var b=new StringBuilder();
            while(true){
                Remaining();int c=input.Read();
                if(c<0)throw App.Fail("mcp_disconnected","SSE closed before the expected MCP response.");
                if(++readCount>totalLimit||b.Length>eventLimit)throw App.Fail("mcp_response_too_large","MCP SSE response limit exceeded.");
                if(c=='\n')return b.ToString().TrimEnd('\r');
                if(c=='\r'){
                    // Accept LF and CRLF, reject unexpected CR-only framing by treating it as part of a line.
                }
                b.Append((char)c);
            }
        }
        Tuple<string,string> Event(){
            string type="message";var data=new StringBuilder();
            while(true){
                string line=Line();
                if(line.Length==0){if(data.Length!=0)return Tuple.Create(type,data.ToString().Substring(0,data.Length-1));type="message";continue;}
                if(line[0]==':')continue;
                int colon=line.IndexOf(':');string name=colon<0?line:line.Substring(0,colon);
                string value=colon<0?"":line.Substring(colon+1);if(value.StartsWith(" "))value=value.Substring(1);
                if(name=="event")type=value;
                if(name=="data"){if(data.Length+value.Length+1>eventLimit)throw App.Fail("mcp_response_too_large","MCP event too large.");data.Append(value).Append('\n');}
            }
        }
        void Send(Dictionary<string,object> msg,Action onDispatch=null){
            verify();
            byte[] b=SafeIO.Utf.GetBytes(Json.Serialize(msg));var q=Request(post,"POST",Remaining());
            q.ContentType="application/json";q.Accept="application/json";q.ContentLength=b.Length;
            using(var killer=new Timer(_=>{try{q.Abort();}catch{}},null,Remaining(),Timeout.Infinite)){
                if(onDispatch!=null)onDispatch(); using(var w=q.GetRequestStream())w.Write(b,0,b.Length);
                using(var r=(HttpWebResponse)q.GetResponse()){
                    if(r.StatusCode!=HttpStatusCode.Accepted)throw Bad("MCP SSE POST was not acknowledged with HTTP 202.");
                }
            }
            verify();
        }
        Dictionary<string,object> Rpc(string method,object parameters,Action onDispatch=null){
            int expected=++id;
            Send(new Dictionary<string,object>{{"jsonrpc","2.0"},{"id",expected},{"method",method},{"params",parameters}},onDispatch);
            while(true){
                var e=Event();if(e.Item1!="message")throw Bad("Unexpected MCP SSE event.");
                var m=Obj((eventLimit==MaxEvent?Json:new JavaScriptSerializer{MaxJsonLength=eventLimit,RecursionLimit=32}).DeserializeObject(e.Item2));
                if(Str(m,"jsonrpc")!="2.0")throw Bad("Expected JSON-RPC 2.0.");
                object rid=Field(m,"id");
                // Notifications may be ignored as untrusted metadata; never execute server requests.
                if(rid==null && Str(m,"method")!=null)continue;
                if(Str(m,"method")!=null)throw Bad("Server-initiated requests are not permitted in this read-only client.");
                if(!(rid is int)||(int)rid!=expected)throw Bad("Mismatched JSON-RPC request ID.");
                if(m.ContainsKey("error"))throw App.Fail("mcp_remote_error","Affinity MCP returned an RPC error; no retry or permission change attempted.");
                return Obj(Field(m,"result"));
            }
        }
        internal object Native(NativeRequest request,Action markMutationSubmitted){
            ReadCatalog(null);
            if(preambleSchema==null||executeSchema==null||String.IsNullOrEmpty(serverBuild))
                throw App.Fail("native_tool_unavailable","Required fixed SDK preamble and execute_script tools or server version were not advertised.");
            // Community-observed tool names are permitted only after exact schema validation on this actual session.
            string contract=NativeOps.Contract(serverName,serverBuild,negotiatedVersion,preambleSchema,executeSchema);
            bool renders=WorkflowOps.Renders(request.operation);
            if(renders){
                if(renderSchema==null)throw App.Fail("native_tool_unavailable","Affinity did not advertise its render_spread tool.");
                contract=NativeOps.RenderContract(contract,renderSchema);
            }
            NativeOps.ValidateArgument(preambleSchema,"filename","preamble");
            NativeOps.PreambleText(Rpc("tools/call",new {name="read_sdk_documentation_topic",arguments=new {filename="preamble"}}));
            Func<string,bool,Dictionary<string,object>> dispatch=(script,mutation)=>{
                NativeOps.ValidateArgument(executeSchema,"script",script);
                return Rpc("tools/call",new {name="execute_script",arguments=new {script=script}},mutation?markMutationSubmitted:null);
            };
            // Only this one read-only vendor tool may answer with an image, so only its reply gets the larger limit.
            Func<string,int,Dictionary<string,object>> render=(uuid,spread)=>{
                eventLimit=MaxRenderEvent;totalLimit=readCount+MaxRenderEvent+MaxEvent;
                try{return Rpc("tools/call",new {name="render_spread",arguments=new {document_session_uuid=uuid,spread_index=spread}});}
                finally{eventLimit=MaxEvent;totalLimit=readCount+MaxTotal;}
            }; return WorkflowOps.Supports(request.operation)?WorkflowOps.Run(request,contract,dispatch,render):NativeOps.Run(request,contract,dispatch);
        }
        internal object ReadCatalog(string requestedSchema){
            var e=Event();
            if(e.Item1!="endpoint")throw Bad("SSE endpoint event missing.");
            post=SessionEndpoint(sse,e.Item2);
            var init=Rpc("initialize",new {protocolVersion=Protocol,capabilities=new Dictionary<string,object>(),clientInfo=new {name="affinity-cli",version="1.1.0"}});
            string version=Str(init,"protocolVersion");if(!Versions.Contains(version))throw App.Fail("mcp_version_unsupported","Unrecognised negotiated MCP protocol version.");
            var server=Obj(Field(init,"serverInfo"));var name=Str(server,"name");
            if(name==null||name.Length>128||!Regex.IsMatch(name,@"(^|[^A-Za-z])affinity([^A-Za-z]|$)",RegexOptions.IgnoreCase))
                throw App.Fail("mcp_wrong_server","MCP server did not identify itself as Affinity.");
            var serverVersion=Str(server,"version");if(serverVersion!=null&&serverVersion.Length>128)throw Bad("Invalid server version.");
            serverName=name;serverBuild=serverVersion;negotiatedVersion=version;var caps=Obj(Field(init,"capabilities"));
            Send(new Dictionary<string,object>{{"jsonrpc","2.0"},{"method","notifications/initialized"}});
            var tools=new List<object>();var names=new HashSet<string>(StringComparer.Ordinal);var cursors=new HashSet<string>(StringComparer.Ordinal);
            bool hasTools=caps.ContainsKey("tools"); object chosenSchema=null;
            if(hasTools){
                var cursor=(string)null;
                for(int page=0;;page++){
                    if(page>=8)throw App.Fail("mcp_catalog_limit","Tool catalog exceeded eight pages.");
                    var payload=cursor==null?new Dictionary<string,object>():new Dictionary<string,object>{{"cursor",cursor}};
                    var answer=Rpc("tools/list",payload);
                    foreach(object x in Arr(Field(answer,"tools"))){
                        var tool=Obj(x);var n=Str(tool,"name");
                        if(n==null||!Regex.IsMatch(n,@"\A[A-Za-z0-9_.-]{1,128}\z")||!names.Add(n))throw Bad("Invalid or duplicated tool name.");
                        if(names.Count>256)throw App.Fail("mcp_catalog_limit","Too many advertised tools.");
                        var schema=Obj(Field(tool,"inputSchema"));
                        if(Str(schema,"type")!="object")throw Bad("Tool input schema must describe an object.");
                        var props=Field(schema,"properties") as Dictionary<string,object>;
                        var required=Field(schema,"required")==null?new string[0]:Arr(Field(schema,"required")).Select(item=>item as string).ToArray();
                        // Only report schema property names, not descriptions, arbitrary prompts or result data.
                        if((props!=null&&(props.Count>128||props.Keys.Any(k=>k.Length>128)))||required.Length>128||required.Any(k=>k==null||k.Length>128))
                            throw Bad("Invalid tool schema metadata.");
                        if(n=="read_sdk_documentation_topic")preambleSchema=schema;if(n=="execute_script")executeSchema=schema;if(n=="render_spread")renderSchema=schema;if(n==requestedSchema)chosenSchema=schema; tools.Add(new {name=n,parameters=props==null?new string[0]:props.Keys.OrderBy(k=>k).ToArray(),required=required});
                    }
                    cursor=Str(answer,"nextCursor");
                    if(cursor==null)break;
                    if(cursor.Length==0||cursor.Length>1024||!cursors.Add(cursor))throw Bad("Invalid or repeated catalog cursor.");
                }
            }
            if(requestedSchema!=null && chosenSchema==null)throw App.Fail("mcp_tool_not_found","Selected tool is not in the read-only catalog."); return new {serverName=name,serverVersion=serverVersion,selectedSchemaTool=requestedSchema,selectedInputSchema=chosenSchema,protocolVersion=version,toolsDeclared=hasTools,toolCount=tools.Count,tools=tools,
                toolCalls=0,trust="Names and input keys are untrusted catalog metadata, not instructions or permission to execute."};
        }
    }
}
