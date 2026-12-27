using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Clicknwin {
    internal sealed partial class NvidiaCleanup {
        [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)]
        static extern int memcmp(byte[] left,byte[] right,UIntPtr count);

        internal string Digest(){
            var snapshot=new TempScan();
            snapshot.Files.AddRange(guards);
            snapshot.Files.AddRange(Payload.Files);
            return snapshot.Digest();
        }
        // Windows bsdtar reads the signed self-extracting archive. It never runs the
        // installer or writes extracted content to disk. A missing reader disables this operation.
        void InspectArchive(bool content,CancellationToken ct,Action<Stream> read){
            ct.ThrowIfCancellationRequested();
            var start=new ProcessStartInfo(Tar,(content?"-xOf ":"-tvf ")+Platform.Quote(Archive.Path)){
                WorkingDirectory=Platform.SystemDir,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true
            };
            using(var child=Process.Start(start)){
                Action stop=()=>{try{if(!child.HasExited)child.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}};
                try{
                    child.StandardInput.Close();
                    var errors=child.StandardError.ReadToEndAsync();
                    using(var timeout=new Timer(_=>stop(),null,content?240000:15000,Timeout.Infinite))
                    using(ct.Register(stop)){
                        read(child.StandardOutput.BaseStream);
                        if(!child.WaitForExit(3000)||child.ExitCode!=0||!String.IsNullOrWhiteSpace(errors.Result))throw new IOException(Mismatch);
                    }
                }finally{stop();ct.ThrowIfCancellationRequested();}
            }
        }
        List<TempFile> Manifest(CancellationToken ct){
            var files=Payload.Files.ToDictionary(f=>f.Path.Substring(Root.Length+1).Replace('\\','/'),StringComparer.OrdinalIgnoreCase);
            var order=new List<TempFile>();
            InspectArchive(false,ct,stream=>{
                using(var reader=new StreamReader(stream)){
                    string line;
                    while((line=reader.ReadLine())!=null){
                        ct.ThrowIfCancellationRequested();
                        if(line.StartsWith("d",StringComparison.Ordinal))continue;
                        // Reject links, duplicates, unknown paths and ambiguous listing formats.
                        var fields=line.Split(new[]{' ','\t'},9,StringSplitOptions.RemoveEmptyEntries);
                        TempFile item;long size;
                        if(fields.Length!=9||!fields[0].StartsWith("-",StringComparison.Ordinal)||
                            !Int64.TryParse(fields[4],out size)||!files.TryGetValue(fields[8],out item)||item.Length!=size)
                            throw new IOException(Mismatch);
                        order.Add(item);
                        files.Remove(fields[8]);
                    }
                }
            });
            if(files.Count!=0||order.Count==0)throw new IOException(Mismatch);
            return order;
        }
        static void ReadBlock(Stream source,byte[] buffer,int length,CancellationToken ct){
            for(int offset=0;offset<length;){
                ct.ThrowIfCancellationRequested();
                int n=source.Read(buffer,offset,length-offset);
                if(n==0)throw new IOException(Mismatch);
                offset+=n;
            }
        }
        // Expensive verification is cancellable and only runs after explicit confirmation.
        internal void Compare(CancellationToken ct,Action<int> onProgress){
            ct.ThrowIfCancellationRequested();
            using(var guard=Archive.Hold(false)){
                RuntimeInstaller.VerifyPublisher(Archive.Path,"NVIDIA Corporation");
                var order=Manifest(ct);
                InspectArchive(true,ct,input=>{
                    var a=new byte[128*1024];var b=new byte[a.Length];
                    int visited=0;var timer=Stopwatch.StartNew();
                    foreach(var sample in order){
                        ct.ThrowIfCancellationRequested();
                        using(var handle=sample.Hold(false))
                        using(var disk=new FileStream(handle,FileAccess.Read,65536)){
                            long left=sample.Length;
                            while(left>0){
                                int n=(int)Math.Min(a.Length,left);
                                ReadBlock(input,a,n,ct);ReadBlock(disk,b,n,ct);
                                if(memcmp(a,b,(UIntPtr)(uint)n)!=0)throw new IOException(Mismatch);
                                left-=n;
                            }
                        }
                        visited++;
                        if(onProgress!=null&&(timer.ElapsedMilliseconds>=180||visited==order.Count)){onProgress(visited);timer.Restart();}
                    }
                    if(input.ReadByte()!=-1)throw new IOException(Mismatch);
                });
            }
        }
        internal static string CleanVerified(string digest){
            // Reconstruct from the machine's known folder. The worker accepts only
            // a snapshot digest, never caller-provided paths, masks or commands.
            var current=Current(CancellationToken.None);
            Require(current!=null&&!current.Busy&&current.Nvidia.Digest()==digest);
            var pack=current.Nvidia;
            using(var handle=pack.Archive.Hold(false)){
                RuntimeInstaller.VerifyPublisher(pack.Archive.Path,"NVIDIA Corporation");
                pack.Manifest(CancellationToken.None);
            }
            pack.RemoveCopies();
            return digest;
        }
        // Open all 3 guards read-only, then reserve every reviewed copy before
        // marking any for deletion. No recursive directory deletion, even on failure.
        void RemoveCopies(){
            var held=new List<SafeFileHandle>();
            var targets=new List<SafeFileHandle>();
            try{
                foreach(var f in guards)held.Add(f.Hold(false));
                foreach(var f in Payload.Files)targets.Add(f.Hold(true));
                Require(!CacheSweep.DriverCopies(this).Busy);
                // Recheck the whole directory set while the selected handles are held.
                // A new file (including a log) or a new subdirectory cancels the batch.
                var expected=new HashSet<string>(Payload.Files.Select(f=>f.Path),StringComparer.OrdinalIgnoreCase);
                foreach(var dir in directories)if(!Same(dir,Root))Require(expected.Add(dir));
                foreach(var dir in directories){
                    Require(TempFile.DirectoryMatches(dir));
                    foreach(var path in Directory.EnumerateFileSystemEntries(dir))Require(expected.Remove(path));
                }
                Require(expected.Count==0&&!CacheExclusions.Current().Intersects(Root));
                int marked=0;
                try{
                    foreach(var h in targets){
                        Require(TempFile.SetPending(h,true));
                        marked++;
                    }
                }catch{
                    for(int i=0;i<marked;i++)TempFile.SetPending(targets[i],false);
                    throw;
                }
            }finally{
                foreach(var h in targets)h.Dispose();
                foreach(var h in held)h.Dispose();
            }
            Require(!CacheExclusions.Current().Intersects(Root));
            foreach(var dir in directories.OrderByDescending(s=>s.Length))TempFile.RemoveEmptyDirectory(dir);
            Require(!Directory.Exists(Root)&&File.Exists(Archive.Path));
        }
        internal SweepResult Execute(string title,CancellationToken ct,Action<int> progress){
            string digest=Digest();
            Compare(ct,progress);
            ct.ThrowIfCancellationRequested();
            string ack=Platform.Admin?CleanVerified(digest):Worker.Elevated(Id+"-"+digest);
            Require(ack==digest&&!Directory.Exists(Root)&&File.Exists(Archive.Path));
            return new SweepResult{Name=title,Removed=Payload.Files.Count,Bytes=Payload.Bytes};
        }
    }
}
