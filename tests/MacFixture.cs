using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Web.Script.Serialization;
// Separate macOS test binary for the platform layer, never part of the production affinity executable.
internal static class MacFixture {
    static int Main(string[] a){
        // Started without arguments only as the synthetic background application of mac-test.ps1.
        if(a.Length==0){System.Threading.Thread.Sleep(5000);return 0;}
        Console.OutputEncoding=SafeIO.Utf;
        try{
            object r;
            switch(a[0]){
                case "listeners":r=Mac.Listeners(Int32.Parse(a[1]),a[2]=="6").Select(s=>new {address=s.address.ToString(),pid=s.pid}).ToArray();break;
                case "inspect":r=McpOwner.Inspect(McpOwner.Endpoint(a[1]));break;
                case "process":r=Mac.SignedProcess(UInt32.Parse(a[1]),a[2]);break;
                case "bundle":r=Mac.SignedBundle(a[1],a[2],true);break;
                case "open":r=Mac.Open(a[1],a.Length>2?a[2]:null,()=>{});break;
                case "move":Mac.MoveNew(a[1],a[2]);r=true;break;
                case "lock":using(NativeOps.AcquireDocument(SafeIO.Local(a[1]))){Console.WriteLine("ready");Console.ReadLine();}return 0;
                case "local":r=SafeIO.Local(a[1]);break;
                case "host":r=SafeIO.HostScript("const norm=v=>typeof v==='string'?v.replace(/\\\\/g,'/'):'';");break;
                case "catalog":r=McpWire.ReadCatalog(McpOwner.Endpoint(a[1]),()=>{},Int32.Parse(a[2]));break;
                case "json":{var j=new JavaScriptSerializer{RecursionLimit=8,MaxJsonLength=4096};r=j.Serialize(j.DeserializeObject(a[1]));break;}
                default:return 9;
            }
            Console.WriteLine(new JavaScriptSerializer().Serialize(new {result=r}));return 0;
        }catch(Fault f){Console.Error.WriteLine(new JavaScriptSerializer().Serialize(new {code=f.Code}));return 2;}
        catch(ArgumentException){Console.Error.WriteLine("{\"code\":\"argument\"}");return 2;}
        catch(IOException){Console.Error.WriteLine("{\"code\":\"io\"}");return 2;}
    }
}
