using System;
using System.Web.Script.Serialization;
// Separate executable compiled only into ignored scratch. Never shipped as affinity.exe.
internal static class McpFixture {
    static int Main(string[] args) {
        Console.OutputEncoding=SafeIO.Utf;
        try{
            var catalog=McpWire.ReadCatalog(McpOwner.Endpoint(args[0]),()=>{},Int32.Parse(args[1]),args.Length>2?args[2]:null);
            Console.WriteLine(new JavaScriptSerializer().Serialize(catalog));return 0;
        }catch(Fault f){Console.Error.WriteLine(new JavaScriptSerializer().Serialize(new {code=f.Code,error=f.Message}));return 2;}
    }
}
