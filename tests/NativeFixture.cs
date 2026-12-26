using System;
using System.Web.Script.Serialization;
// Separate synthetic test binary, never part of production affinity.exe.
internal static class NativeFixture {
    static int Main(string[] args) {
        bool delivered=false;
        Console.OutputEncoding=SafeIO.Utf;
        try{
            if(args[0]=="hold-lock"){using(NativeOps.AcquireDocument(SafeIO.Local(args[1]))){Console.WriteLine("ready");Console.ReadLine();}return 0;} if(args[0]=="template"){Console.Write(NativeOps.BuildScript(args[1],true,"fixture",null));return 0;}
            var req=new NativeRequest{endpoint=args[0],path=SafeIO.Local(args[1]),operation=args[2],
                apply=args.Length>3,approval=args.Length>3?args[3]:null};
            var native=McpWire.RunNative(McpOwner.Endpoint(req.endpoint),()=>{},12000,req,()=>delivered=true);
            Console.WriteLine(new JavaScriptSerializer().Serialize(new {result=native,delivered=delivered,verificationOrigin="synthetic_mock"}));
            return 0;
        }catch(Fault f){Console.Error.WriteLine(new JavaScriptSerializer().Serialize(new {code=f.Code,error=f.Message,delivered=delivered,verificationOrigin="synthetic_mock"}));return 2;}
    }
}
