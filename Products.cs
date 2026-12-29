#if !AFFINITY_MAC
using Microsoft.Win32;
#endif
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
using System.Xml;

// Wording that depends on the operating system. Evidence stays separate: a Windows observation says nothing about macOS.
internal static class HostText {
#if AFFINITY_MAC
    internal const string Platform="macos",Discovery="Launch Services and the usual application folders; bundle identifier and Apple code signature checked.",
        NotRegistered="No installed application with the expected bundle identifier and valid signature was found for the current user.",
        ListenerOwner="current-user, signature-verified Affinity process",
        McpBackend="Experimental legacy HTTP+SSE on explicit loopback owned by the signature-verified Affinity application; not a vendor-supported CLI.",
        NoLaunchArgument="macOS opens documents through Launch Services only; use file-contract.",
        Activation="macOS Launch Services request; no automatic fallback; document load/render not verified.",
        Pictures="Pictures",NoPictures="macOS reports no Pictures folder; choose one with --workspace.",
        ActivationPreview="Launch Services preview or explicit local MCP catalog",
        LaunchEvidence="One live macOS launch of unified Affinity 3.3.4 observed",
        OpenEvidence="One live macOS open of a disposable SVG in unified Affinity 3.3.4 visually observed; per-request load not automatically verified",
        CatalogEvidence="Live macOS Affinity 3.3.4: MCP initialize and 11-tool catalog verified",
        NativeEvidence="official SDK signatures + synthetic native SDK tests; accepted once on live macOS Affinity 3.3.4 with a disposable synthetic document";
    internal const string CatalogSummary=CatalogEvidence,ListenerHint=" If the MCP server was just enabled in Affinity's settings, restart Affinity: it only starts listening at launch.";
#else
    internal const string Platform="windows",Discovery="Current-user MSIX package registry, not MSI/EXE installs.",
        NotRegistered="Current-user MSIX registration not found.",
        ListenerOwner="current-user unified Affinity MSIX",
        McpBackend="Experimental legacy HTTP+SSE on explicit current-user MSIX-owned loopback; not a vendor-supported Windows CLI.",
        NoLaunchArgument="Matching full-trust application, alias and extension not confirmed in installed package manifest.",
        Activation="Windows app activation; no automatic fallback; document load/render not verified.",
        Pictures="Windows Pictures",NoPictures="Windows reports no Pictures folder; choose one with --workspace.",
        ActivationPreview="Windows activation preview or explicit local MCP catalog",
        LaunchEvidence="Normal public activation and responding unified window observed; native document operations not proven",
        OpenEvidence="Prior live unified host: file-contract rejected; normal launch-argument request submitted and disposable SVG visually observed; per-request load not automatically verified",
        CatalogEvidence="Prior live unified Affinity MCP initialize + 11-tool catalog verified; no SDK document operation tested",
        NativeEvidence="official SDK signatures + synthetic native SDK tests; prior live MCP catalog confirmed; native task validation pending";
    internal const string CatalogSummary="Prior live initialize/11-tool catalog and two SDK argument schemas; SDK document actions unverified",ListenerHint="";
#endif
}
internal sealed class Product {
    public string id {get;set;} public string name {get;set;} public string generation {get;set;}
    public string version {get;set;} public string location {get;set;} public string appId {get;set;}
    public bool registered {get{return version!=null;}}
    Product(string key,string label,string gen,string a){id=key;name=label;generation=gen;appId=a;}
#if AFFINITY_MAC
    // Publisher (Apple team) of the unified application, taken from its own signature. The V2 publisher has not been
    // confirmed on a real installation, so V2 only requires a valid Apple-issued signature for the exact identifier.
    internal const string UnifiedRequirement="anchor apple generic and identifier \"com.canva.affinity\" and certificate leaf[subject.OU] = \"5HD2ARTBFS\"";
    internal string Requirement{get{return id=="unified"?UnifiedRequirement:"anchor apple generic and identifier \""+appId+"\"";}}
    public static List<Product> Discover(){
        var result=new List<Product>{new Product("unified","Affinity","unified","com.canva.affinity")};
        foreach(var name in new[]{"Photo","Designer","Publisher"})
            result.Add(new Product(name.ToLowerInvariant()+"2","Affinity "+name+" 2","v2","com.seriflabs.affinity"+name.ToLowerInvariant()+"2"));
        foreach(var p in result){
            string path,found;
            if(Mac.FindApplication(p.appId,p.name+".app",out path,out found)&&Mac.SignedBundle(path,p.Requirement,false)){p.location=path;p.version=found;}
        }return result;
    }
    // Launch arguments are a Windows activation route.
    internal bool SupportsLaunchArgument(string extension){return false;}
#else
    public static List<Product> Discover(){
        var result=new List<Product>{new Product("unified","Affinity","unified","Canva.AffinitybyCanva_kt3hwve0nv0qp!Canva.Affinity")};
        foreach(var name in new[]{"Photo","Designer","Publisher"}){
            var key="SerifEuropeLtd.Affinity"+name+"2";
            result.Add(new Product(name.ToLowerInvariant()+"2","Affinity "+name+" 2","v2",key+"_3cqzy0nppv2rt!"+key));
        }
        using(var repo=Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")){
            if(repo==null)return result;
            foreach(string k in repo.GetSubKeyNames()){
                var fields=k.Split('_'); Version v;
                if(fields.Length!=5||fields[3]!=""||!Version.TryParse(fields[1],out v))continue;
                foreach(var p in result){
                    if(!String.Equals(fields[0]+"_"+fields[4],p.appId.Split('!')[0],StringComparison.OrdinalIgnoreCase))continue;
                    if(p.registered&&new Version(p.version)>=v)continue;
                    using(var sub=repo.OpenSubKey(k)){if(sub==null)continue;p.version=v.ToString();p.location=sub.GetValue("PackageRootFolder") as string;}
                }
            }
        }return result;
    }
    // Public installed MSIX manifest: only validate the known FullTrust application and its declared alias/file type.
    internal bool SupportsLaunchArgument(string extension){
        if(!registered||String.IsNullOrEmpty(location))return false;
        string expectedAlias=id=="unified"?"Affinity.exe":id=="photo2"?"AffinityPhoto2.exe":id=="designer2"?"AffinityDesigner2.exe":"AffinityPublisher2.exe";
        try{
            var doc=new XmlDocument{XmlResolver=null};
            using(var reader=XmlReader.Create(Path.Combine(location,"AppxManifest.xml"),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024}))doc.Load(reader);
            foreach(XmlElement app in doc.GetElementsByTagName("Application","*")){
                if(app.GetAttribute("Id")!=appId.Split('!')[1]||app.GetAttribute("EntryPoint")!="Windows.FullTrustApplication")continue;
                bool alias=false,fileType=false;
                foreach(XmlElement e in app.GetElementsByTagName("ExecutionAlias","*"))if(String.Equals(e.GetAttribute("Alias"),expectedAlias,StringComparison.OrdinalIgnoreCase))alias=true;
                foreach(XmlElement e in app.GetElementsByTagName("FileType","*"))if(String.Equals(e.InnerText,extension,StringComparison.OrdinalIgnoreCase))fileType=true;
                return alias&&fileType;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(XmlException){}
        return false;
    }
#endif
    public object Capabilities(){
        bool u=generation=="unified";
        return new {product=id,version=version,registered=registered,headless=new[]{"doctor","capabilities","inspect","palette"},
            #if AFFINITY_MAC
            launch=new {implemented=true,interaction="human",verification="Launch Services request to the signature-verified application; one unified macOS launch observed in acceptance",historicalUnifiedLaunchObserved=u},open=new {methods=new[]{"file-contract"},launchArgumentNeedsManifest=false,defaultSelection="Launch Services document open; never retry after submission",automaticFallback=false,documentVerified=false,evidence=u?HostText.OpenEvidence:"Identity checks and preview only; native V2 load unverified"},
#else
            launch=new {implemented=true,interaction="human",verification="Windows application-activation request only; one unified real responding window observed in acceptance",historicalUnifiedLaunchObserved=u},open=new {methods=new[]{"file-contract","launch-argument"},launchArgumentNeedsManifest=true,defaultSelection="Use manifest-confirmed launch-argument before dispatch, otherwise file-contract; never retry after submission",automaticFallback=false,documentVerified=false,evidence=u?"Prior live file-contract rejection; normal launch-argument submitted and disposable SVG visually observed; per-request load not automatically verified":"Manifest and preview only; native V2 load unverified"},
#endif
            sdk=new {prepare=u,templates=u?new[]{"audit","align-x"}:new string[0],cliExecutes=false,fixedNativeAdapter=u?"explicit host connection and approved target/state":null,fixedNativeOperations=u?new[]{"doc inspect","selection inspect","selection align-x","layers inspect","layer rename","layer visibility","shape fill","text replace","doc save-copy","doc export-png","doc render"}:new string[0],requiresOpenHost=u,arbitraryCode=false,realHostVerified=false,run=u?"Script Editor in open Affinity; user reviews and runs source":"not offered on V2"},
            mcp=new {documentedForGeneration=u,cliConnects=u,scope=u?"Experimental catalog and fixed schema-checked doc/selection operations; no arbitrary tools/call":null,historicalCatalogVerified=u,catalogEvidence=u?HostText.CatalogSummary:null,requires=u?"Compatible, open Affinity with user-enabled local MCP and "+HostText.ListenerOwner+" identity":null},
            export=new {nativeCli=false,experimentalFixedPng=u,realHostVerified=false,desktop="Export in the application; no headless native backend verified"},
            interchange=new {v2LocalCheck=!u,verifiedNativeOpen=false},batch=new {nativeCli=false,manualPlanAndCheck=id=="photo2",documentedDialog=u||id=="photo2"?"File > New Batch Job":null}};
    }
}
#if AFFINITY_MAC
internal static class Desktop {
    public static uint Dispatch(Product p,string file,Action submitted,string method="file-contract"){
        if(method=="launch-argument")throw App.Fail("open_method_unsupported",HostText.NoLaunchArgument);
        // Before anything is submitted, check the executable as well as the publisher.
        if(!Mac.SignedBundle(p.location,p.Requirement,true))throw App.Fail("host_identity_refused","The installed application does not carry the expected valid code signature. Nothing was opened.");
        return Mac.Open(p.location,file,submitted);
    }
}
#else
[ComImport,Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] internal class WinAppManager{}
[ComImport,Guid("2e941141-7f97-4756-ba1d-9decde894a3d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWinAppManager{
    [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)]string id,[MarshalAs(UnmanagedType.LPWStr)]string args,uint flags,out uint pid);
    [PreserveSig] int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)]string id,IntPtr items,[MarshalAs(UnmanagedType.LPWStr)]string verb,out uint pid);
}
internal static class Desktop {
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid iid,out IntPtr item);
    [DllImport("shell32.dll")]static extern int SHCreateShellItemArrayFromShellItem(IntPtr item,ref Guid iid,out IntPtr items);
    public static uint Dispatch(Product p,string file,Action submitted,string method="file-contract"){
        var m=(IWinAppManager)new WinAppManager();IntPtr item=IntPtr.Zero,items=IntPtr.Zero;uint pid;
        try{
            if(file==null){submitted();Marshal.ThrowExceptionForHR(m.ActivateApplication(p.appId,null,0,out pid));}
            else if(method=="launch-argument"){
                if(!p.SupportsLaunchArgument(Path.GetExtension(file))||file.IndexOf('"')>=0)
                    throw App.Fail("open_method_unsupported","Installed public manifest does not confirm a matching full-trust launch/file declaration.");
                // AUMID-targeted normal Windows launch argument. No arbitrary arguments, shell, or private code.
                submitted();Marshal.ThrowExceptionForHR(m.ActivateApplication(p.appId,"\""+file+"\"",0,out pid));
            }
            else{var si=new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");var sa=new Guid("b63ea76d-1f85-456f-a19c-48159efa858b");
                Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(file,IntPtr.Zero,ref si,out item));
                Marshal.ThrowExceptionForHR(SHCreateShellItemArrayFromShellItem(item,ref sa,out items));
                submitted();Marshal.ThrowExceptionForHR(m.ActivateForFile(p.appId,items,"open",out pid));
            }return pid;
        }finally{if(items!=IntPtr.Zero)Marshal.Release(items);if(item!=IntPtr.Zero)Marshal.Release(item);Marshal.ReleaseComObject(m);}
    }
}
#endif
