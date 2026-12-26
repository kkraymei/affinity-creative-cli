using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;
internal static class WorkflowFixture {
    static int Main(string[] args){
        bool delivered=false;
        Console.OutputEncoding=SafeIO.Utf;
        try{
            if(args[0]=="template"){
                var dummy=new NativeRequest{operation="layers inspect",path=args[1],parameters=new Dictionary<string,object>()};
                Console.Write(WorkflowOps.Source(dummy,"fixture",null));return 0;
            }
            var d=new Dictionary<string,string>();string approve=null;
            for(int i=3;i<args.Length;i++){
                if(args[i]=="--include-unsaved")d[args[i]]="true";
                else{string k=args[i],v=args[++i];if(k=="--approve")approve=v;else d[k]=v;}
            }
            var req=new NativeRequest{operation=args[2],path=SafeIO.Local(args[1]),endpoint=args[0],
                parameters=WorkflowOps.Parameters(args[2],d),apply=approve!=null,approval=approve};
            var result=McpWire.RunNative(McpOwner.Endpoint(req.endpoint),()=>{},16000,req,()=>delivered=true);
            Console.WriteLine(new JavaScriptSerializer().Serialize(new {result=result,delivered=delivered,verificationOrigin="synthetic_mock"}));return 0;
        }catch(Fault f){Console.Error.WriteLine(new JavaScriptSerializer().Serialize(new {code=f.Code,error=f.Message,delivered=delivered,verificationOrigin="synthetic_mock"}));return 2;}
    }
}
