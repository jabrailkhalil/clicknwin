# Optional Windows regression test. Read the local installation and startup
# inventories in overlapping STAs. Never print app names, paths or profiles.
param([Parameter(Mandatory=$true)][string]$Exe,[ValidateRange(1,32)][int]$Rounds=8)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
if(!('ClicknwinChecks.StoreConcurrency' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;
namespace ClicknwinChecks {
    public static class StoreConcurrency {
        public static int Run(Assembly app,int rounds) {
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
            MethodInfo read=app.GetType("Clicknwin.DirectInstall").GetMethod("ReadPrograms",flags);
            MethodInfo inventory=app.GetType("Clicknwin.PackageShelf").GetMethod("Installed",flags);
            var failures=new ConcurrentQueue<string>();
            var workers=new Thread[4];
            int completed=0;
            using(var gate=new ManualResetEvent(false)){
                for(int i=0;i<workers.Length;i++){
                    bool featured=i%2==0;
                    workers[i]=new Thread(delegate(){
                        gate.WaitOne();
                        for(int pass=0;pass<rounds;pass++){
                            try{
                                object snapshot=featured?read.Invoke(null,null):
                                    inventory.Invoke(null,new object[]{CancellationToken.None});
                                if(snapshot==null)throw new InvalidOperationException();
                                Interlocked.Increment(ref completed);
                            }catch(Exception e){
                                Exception cause=e.GetBaseException();
                                failures.Enqueue((featured?"Featured":"Catalog")+" "+cause.GetType().Name);
                            }
                        }
                    });
                    workers[i].IsBackground=true;
                    workers[i].SetApartmentState(ApartmentState.STA);
                    workers[i].Start();
                }
                gate.Set();
                foreach(var worker in workers)if(!worker.Join(90000))throw new TimeoutException("Store inventory");
            }
            if(!failures.IsEmpty)throw new InvalidOperationException(String.Join(", ",failures));
            return completed;
        }
    }
}
'@
}
$total=[ClicknwinChecks.StoreConcurrency]::Run($asm,$Rounds)
if($total -ne 4*$Rounds){throw "Incomplete Store inventory checks ($total)"}
"PASS $total concurrent Store inventory reads across four STA workers"
