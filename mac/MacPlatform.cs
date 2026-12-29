using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;

// macOS services used by the shared sources: application lookup, code identity, listener ownership,
// exclusive file operations and the document lock. Only public system interfaces; no shell, AppleScript or GUI control.
internal static class Mac {
    const string CF="/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const string Security="/System/Library/Frameworks/Security.framework/Security";
    const string Services="/System/Library/Frameworks/CoreServices.framework/CoreServices";
    const string Sys="/usr/lib/libSystem.B.dylib";
    const uint Utf8=0x08000100;
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);

    [DllImport(CF)]static extern IntPtr CFStringCreateWithBytes(IntPtr alloc,byte[] bytes,IntPtr length,uint encoding,byte external);
    [DllImport(CF)]static extern byte CFStringGetCString(IntPtr value,byte[] buffer,IntPtr size,uint encoding);
    [DllImport(CF)]static extern IntPtr CFGetTypeID(IntPtr value);
    [DllImport(CF)]static extern IntPtr CFStringGetTypeID();
    [DllImport(CF)]static extern void CFRelease(IntPtr value);
    [DllImport(CF)]static extern IntPtr CFArrayGetCount(IntPtr array);
    [DllImport(CF)]static extern IntPtr CFArrayGetValueAtIndex(IntPtr array,IntPtr index);
    [DllImport(CF)]static extern byte CFURLGetFileSystemRepresentation(IntPtr url,byte resolve,byte[] buffer,IntPtr size);
    [DllImport(CF)]static extern IntPtr CFURLCreateFromFileSystemRepresentation(IntPtr alloc,byte[] path,IntPtr length,byte directory);
    [DllImport(CF)]static extern IntPtr CFBundleCreate(IntPtr alloc,IntPtr url);
    [DllImport(CF)]static extern IntPtr CFBundleGetValueForInfoDictionaryKey(IntPtr bundle,IntPtr key);
    [DllImport(CF)]static extern IntPtr CFNumberCreate(IntPtr alloc,IntPtr type,ref int value);
    [DllImport(CF)]static extern IntPtr CFDictionaryCreate(IntPtr alloc,IntPtr[] keys,IntPtr[] values,IntPtr count,IntPtr keyCalls,IntPtr valueCalls);
    [DllImport(Services)]static extern IntPtr LSCopyApplicationURLsForBundleIdentifier(IntPtr id,IntPtr error);
    [DllImport(Security)]static extern int SecRequirementCreateWithString(IntPtr text,uint flags,out IntPtr requirement);
    [DllImport(Security)]static extern int SecStaticCodeCreateWithPath(IntPtr url,uint flags,out IntPtr code);
    [DllImport(Security)]static extern int SecStaticCodeCheckValidity(IntPtr code,uint flags,IntPtr requirement);
    [DllImport(Security)]static extern int SecCodeCopyGuestWithAttributes(IntPtr host,IntPtr attributes,uint flags,out IntPtr code);
    [DllImport(Security)]static extern int SecCodeCheckValidity(IntPtr code,uint flags,IntPtr requirement);
    [DllImport(Sys)]static extern uint getuid();
    [DllImport(Sys)]static extern uint geteuid();
    [DllImport(Sys,SetLastError=true)]static extern int proc_listpids(uint type,uint info,int[] buffer,int size);
    [DllImport(Sys,SetLastError=true)]static extern int proc_pidinfo(int pid,int flavor,ulong arg,byte[] buffer,int size);
    [DllImport(Sys,SetLastError=true)]static extern int proc_pidfdinfo(int pid,int fd,int flavor,byte[] buffer,int size);
    [DllImport(Sys,SetLastError=true)]static extern int proc_pidpath(int pid,byte[] buffer,uint size);
    [DllImport(Sys,SetLastError=true)]static extern int renamex_np(byte[] from,byte[] to,uint flags);
    [DllImport(Sys,SetLastError=true)]static extern int mkdir(byte[] path,ushort mode);
    [DllImport(Sys,SetLastError=true)]static extern int flock(int fd,int operation);
    [DllImport(Sys,SetLastError=true)]static extern IntPtr confstr(int name,byte[] buffer,IntPtr size);

    static byte[] C(string s){return Utf.GetBytes(s+"\0");}
    static string FromC(byte[] b){int n=Array.IndexOf(b,(byte)0);return Utf.GetString(b,0,n<0?b.Length:n);}
    static IntPtr Text(string s){var b=Utf.GetBytes(s);var p=CFStringCreateWithBytes(IntPtr.Zero,b,(IntPtr)b.Length,Utf8,0);if(p==IntPtr.Zero)throw new IOException("Core Foundation string failed.");return p;}
    static IntPtr FileUrl(string path,bool directory){var b=Utf.GetBytes(path);return CFURLCreateFromFileSystemRepresentation(IntPtr.Zero,b,(IntPtr)b.Length,directory?(byte)1:(byte)0);}
    static void Free(IntPtr p){if(p!=IntPtr.Zero)CFRelease(p);}

    // ---- Installed applications -------------------------------------------------------------------------------
    static string BundleText(IntPtr bundle,string key){
        IntPtr k=Text(key);
        try{
            var v=CFBundleGetValueForInfoDictionaryKey(bundle,k);
            if(v==IntPtr.Zero||CFGetTypeID(v)!=CFStringGetTypeID())return null;
            var b=new byte[1024];return CFStringGetCString(v,b,(IntPtr)b.Length,Utf8)!=0?FromC(b):null;
        }finally{Free(k);}
    }
    static bool ReadBundle(string path,string id,out string version){
        version=null;IntPtr url=FileUrl(path,true),bundle=IntPtr.Zero;
        try{
            if(url==IntPtr.Zero||(bundle=CFBundleCreate(IntPtr.Zero,url))==IntPtr.Zero)return false;
            if(!String.Equals(BundleText(bundle,"CFBundleIdentifier"),id,StringComparison.Ordinal))return false;
            version=BundleText(bundle,"CFBundleShortVersionString");return !String.IsNullOrEmpty(version);
        }finally{Free(bundle);Free(url);}
    }
    static int Rank(string path){
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return path.StartsWith("/Applications/",StringComparison.Ordinal)?0:path.StartsWith(home+"/Applications/",StringComparison.Ordinal)?1:2;
    }
    // Launch Services knows applications outside /Applications; the usual paths still work when it is unavailable (SSH, launchd).
    internal static bool FindApplication(string id,string usualName,out string location,out string version){
        var paths=new List<string>{"/Applications/"+usualName,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+"/Applications/"+usualName};
        IntPtr key=Text(id),found=IntPtr.Zero;
        try{
            found=LSCopyApplicationURLsForBundleIdentifier(key,IntPtr.Zero);
            if(found!=IntPtr.Zero)for(long i=0,n=Math.Min(64,(long)CFArrayGetCount(found));i<n;i++){
                var b=new byte[4096];if(CFURLGetFileSystemRepresentation(CFArrayGetValueAtIndex(found,(IntPtr)i),1,b,(IntPtr)b.Length)!=0)paths.Add(FromC(b).TrimEnd('/'));
            }
        }catch(EntryPointNotFoundException){}finally{Free(found);Free(key);}
        location=version=null;
        // Skip copies in the Trash and on mounted disk images; prefer the normal application folders.
        foreach(var path in paths.Distinct().Where(p=>p.IndexOf("/.Trash/",StringComparison.Ordinal)<0&&!p.StartsWith("/Volumes/",StringComparison.Ordinal)).OrderBy(Rank)){
            string v;if(Directory.Exists(path)&&ReadBundle(path,id,out v)){location=path;version=v;return true;}
        }return false;
    }

    // ---- Code identity (the counterpart of the Windows package identity) ----------------------------------------
    const uint SkipExecutable=2,SkipResources=4;
    static bool Satisfies(string requirement,Func<IntPtr,bool> check){
        IntPtr text=Text(requirement),compiled=IntPtr.Zero;
        try{return SecRequirementCreateWithString(text,0,out compiled)==0&&check(compiled);}
        finally{Free(compiled);Free(text);}
    }
    // Signature and publisher of an installed bundle. Resources are left to Gatekeeper: hashing several GB per call helps nobody.
    internal static bool SignedBundle(string path,string requirement,bool includeExecutable){
        IntPtr url=FileUrl(path,true),code=IntPtr.Zero;
        try{return url!=IntPtr.Zero&&SecStaticCodeCreateWithPath(url,0,out code)==0&&
            Satisfies(requirement,r=>SecStaticCodeCheckValidity(code,SkipResources|(includeExecutable?0:SkipExecutable),r)==0);}
        finally{Free(code);Free(url);}
    }
    // The running process itself, as known to the kernel, not a name or path it reports.
    internal static bool SignedProcess(uint pid,string requirement){
        if(!OwnProcess(pid))return false;
        IntPtr lib=NativeLibrary.Load(Security),cf=NativeLibrary.Load(CF),number=IntPtr.Zero,attributes=IntPtr.Zero,code=IntPtr.Zero;
        try{
            int value=(int)pid;number=CFNumberCreate(IntPtr.Zero,(IntPtr)3,ref value);
            attributes=CFDictionaryCreate(IntPtr.Zero,new[]{Marshal.ReadIntPtr(NativeLibrary.GetExport(lib,"kSecGuestAttributePid"))},new[]{number},(IntPtr)1,
                NativeLibrary.GetExport(cf,"kCFTypeDictionaryKeyCallBacks"),NativeLibrary.GetExport(cf,"kCFTypeDictionaryValueCallBacks"));
            return attributes!=IntPtr.Zero&&SecCodeCopyGuestWithAttributes(IntPtr.Zero,attributes,0,out code)==0&&
                Satisfies(requirement,r=>SecCodeCheckValidity(code,0,r)==0);
        }finally{Free(code);Free(attributes);Free(number);}
    }
    static bool OwnProcess(uint pid){
        var b=new byte[136];uint me=getuid();   // struct proc_bsdinfo: pbi_uid at 20, pbi_ruid at 28
        return me==geteuid()&&proc_pidinfo((int)pid,3,0,b,b.Length)==b.Length&&BitConverter.ToUInt32(b,20)==me&&BitConverter.ToUInt32(b,28)==me;
    }

    // ---- Listening TCP sockets ----------------------------------------------------------------------------------
    internal sealed class Socket {internal IPAddress address;internal uint pid;internal int port;}
    static int[] Pids(){
        for(int count=1024;count<=262144;count*=2){
            var b=new int[count];int bytes=proc_listpids(4,geteuid(),b,count*4);
            if(bytes<=0)throw App.Fail("listener_table_unavailable","Cannot inspect macOS listener ownership.");
            if(bytes<count*4)return b.Take(bytes/4).Where(p=>p>0).ToArray();
        }throw App.Fail("listener_table_unavailable","Unexpected process table size.");
    }
    // Offsets come from <sys/proc_info.h> (identical on arm64 and x86_64) and are guarded by the exact structure sizes.
    // macOS only shows sockets of the current user's processes, so another user's listener reads as not_listening.
    internal static List<Socket> Listeners(int port,bool ipv6){
        const int FdInfo=8,SocketInfo=792;
        var result=new List<Socket>();var info=new byte[SocketInfo];var fds=new byte[FdInfo*256];
        foreach(int pid in Pids()){
            int used;
            while(true){
                used=proc_pidinfo(pid,1,0,fds,fds.Length);
                if(used<fds.Length||fds.Length>=FdInfo*1048576)break;
                fds=new byte[fds.Length*4];
            }
            for(int at=0;at+FdInfo<=used;at+=FdInfo){
                if(BitConverter.ToUInt32(fds,at+4)!=2)continue;
                if(proc_pidfdinfo(pid,BitConverter.ToInt32(fds,at),3,info,SocketInfo)!=SocketInfo)continue;
                if(BitConverter.ToInt32(info,256)!=2||BitConverter.ToInt32(info,344)!=1||info[268]*256+info[269]!=port)continue;
                // A dual-stack socket carries both flags and therefore also answers on 127.0.0.1.
                if((info[288]&(ipv6?2:1))==0)continue;
                var address=new byte[ipv6?16:4];Buffer.BlockCopy(info,ipv6?312:324,address,0,address.Length);
                var ip=new IPAddress(address);
                if(!result.Any(r=>r.pid==(uint)pid&&r.address.Equals(ip)))result.Add(new Socket{address=ip,port=port,pid=(uint)pid});
            }
        }return result;
    }

    // ---- Opening through Launch Services ------------------------------------------------------------------------
    // /usr/bin/open receives separate arguments: the verified bundle and at most one absolute document path.
    internal static uint Open(string bundle,string file,Action submitted){
        var start=new ProcessStartInfo("/usr/bin/open"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
        start.ArgumentList.Add("-a");start.ArgumentList.Add(bundle);if(file!=null)start.ArgumentList.Add(file);
        submitted();
        using(var p=Process.Start(start)){
            p.OutputDataReceived+=(s,e)=>{};p.BeginOutputReadLine();
            string error=p.StandardError.ReadToEnd();p.WaitForExit();
            if(p.ExitCode!=0)throw new IOException("Launch Services did not accept the request: "+error.Trim());
        }
        // The process ID is informative only: 0 when the application has not appeared yet.
        for(int i=0;i<20;i++){uint pid=Running(bundle);if(pid!=0)return pid;System.Threading.Thread.Sleep(100);}
        return 0;
    }
    static uint Running(string bundle){
        var b=new byte[4096];string prefix=bundle+"/Contents/MacOS/";
        foreach(int pid in Pids()){int n=proc_pidpath(pid,b,(uint)b.Length);if(n>0&&Encoding.UTF8.GetString(b,0,n).StartsWith(prefix,StringComparison.Ordinal))return (uint)pid;}
        return 0;
    }

    // Modern .NET does not interrupt a response that is already being read when its request is aborted, as Windows does.
    // Each read therefore gets the remaining session budget; cancelling also drops the connection without draining it.
    internal sealed class DeadlineStream:Stream {
        readonly Stream inner;readonly Func<long> remaining;
        internal DeadlineStream(Stream s,Func<long> left){inner=s;remaining=left;}
        public override int Read(byte[] buffer,int offset,int count){
            using(var limit=new System.Threading.CancellationTokenSource((int)Math.Max(1,remaining())))
                try{return inner.ReadAsync(buffer,offset,count,limit.Token).GetAwaiter().GetResult();}
                catch(OperationCanceledException){throw new IOException("Read exceeded the session time budget.");}
        }
        protected override void Dispose(bool disposing){if(disposing)inner.Dispose();base.Dispose(disposing);}
        public override bool CanRead{get{return true;}} public override bool CanSeek{get{return false;}} public override bool CanWrite{get{return false;}}
        public override long Length{get{throw new NotSupportedException();}}
        public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
        public override void Flush(){}
        public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}
        public override void SetLength(long value){throw new NotSupportedException();}
        public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
    }

    // ---- Files --------------------------------------------------------------------------------------------------
    const int EEXIST=17,ENOTSUP=45,EINVAL=22,EWOULDBLOCK=35;
    // Atomic publish that never replaces an existing name. rename(2) alone would overwrite silently.
    internal static void MoveNew(string from,string to){
        if(renamex_np(C(from),C(to),4)==0)return;
        int code=Marshal.GetLastWin32Error();
        if(code==ENOTSUP||code==EINVAL){File.Move(from,to);return;}   // volumes without exclusive rename, such as some FAT drives
        throw new IOException(code==EEXIST?"Refusing to overwrite: "+to:"Could not publish file: "+new Win32Exception(code).Message);
    }
    internal static bool CreateNewDirectory(string path){return mkdir(C(path),0x1FF)==0;}
    // /tmp, /var and /etc are fixed system links into /private; every other symbolic link is still refused.
    internal static string SystemAlias(string path){
        return new[]{"/tmp","/var","/etc"}.Any(a=>path==a||path.StartsWith(a+"/",StringComparison.Ordinal))?"/private"+path:path;
    }
    internal static bool NetworkVolume(string path){
        while(!Directory.Exists(path)){var up=Path.GetDirectoryName(path);if(String.IsNullOrEmpty(up))return false;path=up;}
        return new DriveInfo(path).DriveType==DriveType.Network;
    }
    // Finder writes these when a folder is merely viewed or lives on a non-Apple volume; they are never results.
    internal static string[] Entries(string folder){
        return Directory.GetFileSystemEntries(folder).Where(p=>{
            string name=Path.GetFileName(p);
            return name!=".DS_Store"&&!(name.StartsWith("._",StringComparison.Ordinal)&&name.Length>2&&File.Exists(Path.Combine(folder,name.Substring(2))));
        }).ToArray();
    }

    // ---- One CLI mutation per document --------------------------------------------------------------------------
    // flock(2) covers all terminal windows of this user and is released by the kernel if the process dies.
    // The marker inside the file tells an abrupt end apart from a normal release.
    internal sealed class DocumentLock:IDisposable {
        readonly FileStream file;
        internal DocumentLock(string key){
            var b=new byte[1024];if((long)confstr(65537,b,(IntPtr)b.Length)<=1)throw new IOException("No per-user temporary directory.");
            file=new FileStream(Path.Combine(FromC(b),"AffinityCLI-native-"+key+".lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.ReadWrite);
            try{
                if(flock((int)file.SafeFileHandle.DangerousGetHandle(),2|4)!=0){
                    if(Marshal.GetLastWin32Error()!=EWOULDBLOCK)throw new IOException("Document lock failed.");
                    throw App.Fail("native_document_busy","Another CLI mutation owns this document. No native request dispatched.");
                }
                if(file.Length!=0){
                    file.SetLength(0);file.Flush();
                    throw App.Fail("native_document_lock_abandoned","A prior CLI operation ended abruptly. Inspect the target and request a fresh preview.");
                }
                file.WriteByte(1);file.Flush();
            }catch{file.Dispose();throw;}
        }
        public void Dispose(){try{file.SetLength(0);file.Flush();}finally{file.Dispose();}}
    }
}
