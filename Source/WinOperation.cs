using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Windows.Foundation;

namespace Clicknwin {
    internal static class WinOperation {
        // Use the OS WinMDs directly, so a separate Windows SDK isn't needed to build.
        internal static async Task<T> Wait<T>(IAsyncOperation<T> op,int timeoutMs){
            var timer=Stopwatch.StartNew();
            try{
                while(op.Status==AsyncStatus.Started){
                    if(timer.ElapsedMilliseconds>timeoutMs){op.Cancel();throw new TimeoutException();}
                    await Task.Delay(25).ConfigureAwait(false);
                }
                return op.GetResults();
            }finally{try{op.Close();}catch{}}
        }
    }
}
