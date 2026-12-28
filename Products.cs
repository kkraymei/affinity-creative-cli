using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
using System.Xml;

internal sealed class Product {
    public string id {get;set;} public string name {get;set;} public string generation {get;set;}
    public string version {get;set;} public string location {get;set;} public string appId {get;set;}
    public bool registered {get{return version!=null;}}
    Product(string key,string label,string gen,string a){id=key;name=label;generation=gen;appId=a;}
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
    }    public object Capabilities(){
        bool u=generation=="unified";
        return new {product=id,version=version,registered=registered,headless=new[]{"doctor","capabilities","inspect","palette"},
            launch=new {implemented=true,interaction="human",verification="Windows application-activation request only; one unified real responding window observed in acceptance",historicalUnifiedLaunchObserved=u},open=new {methods=new[]{"file-contract","launch-argument"},launchArgumentNeedsManifest=true,defaultSelection="Use manifest-confirmed launch-argument before dispatch, otherwise file-contract; never retry after submission",automaticFallback=false,documentVerified=false,evidence=u?"Prior live file-contract rejection; normal launch-argument submitted and disposable SVG visually observed; per-request load not automatically verified":"Manifest and preview only; native V2 load unverified"},
            sdk=new {prepare=u,templates=u?new[]{"audit","align-x"}:new string[0],cliExecutes=false,fixedNativeAdapter=u?"explicit host connection and approved target/state":null,fixedNativeOperations=u?new[]{"doc inspect","selection inspect","selection align-x","layers inspect","layer rename","layer visibility","shape fill","text replace","doc save-copy","doc export-png","doc render"}:new string[0],requiresOpenHost=u,arbitraryCode=false,realHostVerified=false,run=u?"Script Editor in open Affinity; user reviews and runs source":"not offered on V2"},
            mcp=new {documentedForGeneration=u,cliConnects=u,scope=u?"Experimental catalog and fixed schema-checked doc/selection operations; no arbitrary tools/call":null,historicalCatalogVerified=u,catalogEvidence=u?"Prior live initialize/11-tool catalog and two SDK argument schemas; SDK document actions unverified":null,requires=u?"Compatible, open Affinity with user-enabled local MCP and current-user MSIX identity":null},
            export=new {nativeCli=false,experimentalFixedPng=u,realHostVerified=false,desktop="Export in the application; no headless native backend verified"},
            interchange=new {v2LocalCheck=!u,verifiedNativeOpen=false},batch=new {nativeCli=false,manualPlanAndCheck=id=="photo2",documentedDialog=u||id=="photo2"?"File > New Batch Job":null}};
    }
}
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
