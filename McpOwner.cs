using System;
using System.Net;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
#if !AFFINITY_MAC
using System.Security.Principal;
#endif
using System.Text;
using System.Text.RegularExpressions;

internal sealed class McpListener {
    public string endpoint {get;set;}
    public string state {get;set;}
    public bool eligible {get{return state=="affinity_listener";}}
    internal uint pid;
}
internal static class McpOwner {
    internal const string Package="Canva.AffinitybyCanva_kt3hwve0nv0qp";
    internal static readonly string[] Defaults={"http://[::1]:6767/sse","http://127.0.0.1:6767/sse"};
    // Only numeric loopback addresses. No DNS, aliases, URL parameters, discovery scans or proxies.
    internal static Uri Endpoint(string value) {
        if(value==null || !Regex.IsMatch(value,@"\Ahttp://(?:127\.0\.0\.1|\[::1\]):[1-9][0-9]{0,4}/sse\z"))
            throw App.Fail("invalid_mcp_endpoint","Use an explicit http://127.0.0.1:PORT/sse or http://[::1]:PORT/sse endpoint.");
        Uri u;if(!Uri.TryCreate(value,UriKind.Absolute,out u)||u.Port<=0||u.Port>65535)
            throw App.Fail("invalid_mcp_endpoint","Invalid local MCP port.");
        return u;
    }
#if AFFINITY_MAC
    static List<Mac.Socket> Listen(bool ipv6,int port){return Mac.Listeners(port,ipv6);}
    // Kernel-backed code identity of the listening process: publisher, identifier and current user.
    static bool AffinityProcess(uint pid){return Mac.SignedProcess(pid,Product.UnifiedRequirement);}
    // The running process proves more than an installation lookup, so none is needed.
    static bool Registered(){return true;}
#else
    static List<Binding> Listen(bool ipv6,int port){return Listen(ipv6?23:2);}
    [DllImport("iphlpapi.dll")]static extern uint GetExtendedTcpTable(IntPtr data,ref uint size,bool sorted,int family,int tableClass,uint reserved);
    [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetPackageFamilyName(IntPtr process,ref uint length,StringBuilder name);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll",SetLastError=true)]static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    private sealed class Binding {internal IPAddress address;internal uint pid;internal int port;}
    static List<Binding> Listen(int family){
        uint size=0,code=GetExtendedTcpTable(IntPtr.Zero,ref size,false,family,3,0);
        var result=new List<Binding>();
        if(code!=122 && code!=0)throw App.Fail("listener_table_unavailable","Cannot inspect Windows listener ownership.");
        for(int attempt=0;attempt<3;attempt++){
            if(size<4 || size>16*1024*1024)throw App.Fail("listener_table_unavailable","Unexpected listener table size.");
            IntPtr mem=Marshal.AllocHGlobal((int)size);
            uint capacity=size;
            try{
                code=GetExtendedTcpTable(mem,ref size,false,family,3,0);
                if(code==122)continue;
                if(code!=0)throw App.Fail("listener_table_unavailable","Cannot inspect Windows listener ownership.");
                int count=Marshal.ReadInt32(mem),stride=family==2?24:56;
                if(count<0 || 4L+stride*(long)count>capacity)throw App.Fail("listener_table_unavailable","Unexpected listener table layout.");
                for(int i=0;i<count;i++){
                    var row=IntPtr.Add(mem,4+i*stride);
                    int offset=family==2?4:0;
                    var addr=new byte[family==2?4:16];
                    Marshal.Copy(IntPtr.Add(row,offset),addr,0,addr.Length);
                    var portOffset=family==2?8:20;
                    int p=Marshal.ReadByte(row,portOffset)*256+Marshal.ReadByte(row,portOffset+1);
                    uint owner=unchecked((uint)Marshal.ReadInt32(row,family==2?20:52));
                    result.Add(new Binding{address=new IPAddress(addr),port=p,pid=owner});
                }return result;
            }finally{Marshal.FreeHGlobal(mem);}
        }throw App.Fail("listener_table_unavailable","Listener table changed repeatedly.");
    }
    static bool AffinityProcess(uint pid){
        IntPtr process=OpenProcess(0x1000,false,pid),token=IntPtr.Zero;
        if(process==IntPtr.Zero)return false;
        try{
            uint n=256;var name=new StringBuilder((int)n);
            if(GetPackageFamilyName(process,ref n,name)!=0 || !String.Equals(name.ToString(),Package,StringComparison.OrdinalIgnoreCase))return false;
            if(!OpenProcessToken(process,8,out token))return false;
            using(var owner=new WindowsIdentity(token))using(var current=WindowsIdentity.GetCurrent()){
                return owner.User!=null&&current.User!=null&&owner.User.Equals(current.User);
            }
        }catch{return false;}
        finally{if(token!=IntPtr.Zero)CloseHandle(token);CloseHandle(process);}
    }
    // Only a positive installed-package lookup is reused within this short-lived process.
    // Listener address, port, PID, live package identity and user token are still read on every check.
    static bool unifiedRegistered;
    static bool Registered(){return unifiedRegistered||(unifiedRegistered=Product.Discover().Any(p=>p.id=="unified"&&p.registered));}
#endif
    internal static McpListener Inspect(Uri u){
        var ipv6=u.HostNameType==UriHostNameType.IPv6;
        var result=new McpListener{endpoint=u.OriginalString,state="not_listening"};
        var candidates=Listen(ipv6,u.Port).Where(r=>r.port==u.Port).ToList();
        var any=ipv6?IPAddress.IPv6Any:IPAddress.Any;
        var loop=ipv6?IPAddress.IPv6Loopback:IPAddress.Loopback;
        if(candidates.Any(r=>r.address.Equals(any))){result.state="wildcard_listener_refused";return result;}
        var local=candidates.Where(r=>r.address.Equals(loop)).ToArray();
        if(local.Length==0)return result;
        if(local.Length!=1){result.state="ambiguous_listener";return result;}
        // The platform's code identity (Windows MSIX or macOS signature) and user must match, independently of an HTTP service name.
        if(!Registered()||!AffinityProcess(local[0].pid)){result.state="not_affinity_listener";return result;}
        result.pid=local[0].pid;result.state="affinity_listener";return result;
    }
    internal static McpListener[] Discover(string explicitUrl){
        return (explicitUrl==null?Defaults:new[]{explicitUrl}).Select(x=>Inspect(Endpoint(x))).ToArray();
    }
    internal static McpListener Choose(McpListener[] candidates){
        var allowed=candidates.Where(x=>x.eligible).ToArray();
        if(allowed.Length==0){
            string code=candidates.Any(x=>x.state=="not_affinity_listener")?"not_affinity_listener":
                candidates.Any(x=>x.state=="wildcard_listener_refused")?"wildcard_listener_refused":"mcp_unavailable";
            throw App.Fail(code,"No verified "+HostText.ListenerOwner+" loopback listener. No HTTP request sent; do not start or enable the app automatically."+(code=="mcp_unavailable"?HostText.ListenerHint:""));
        }
        if(allowed.Select(x=>x.pid).Distinct().Count()!=1)throw App.Fail("ambiguous_listener","Multiple eligible processes. Select an explicit endpoint.");
        return allowed[0];
    }
    internal static void Recheck(McpListener expected){
        var now=Inspect(Endpoint(expected.endpoint));
        if(!now.eligible||now.pid!=expected.pid)throw App.Fail("mcp_listener_changed","Affinity listener identity changed; connection stopped.");
    }
}
