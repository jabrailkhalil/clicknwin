using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Threading.Tasks;

namespace Clicknwin {
    // All UIA and audio COM operations run on a worker. No device-volume fallback
    // when the hovered application is ambiguous, closed or has no audio session.
    internal static class TaskbarAudio {
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Devices{void EnumEndpoints();void GetDefaultAudioEndpoint(int flow,int role,out Device device);}
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Device{void Activate(ref Guid iid,int flags,IntPtr data,[MarshalAs(UnmanagedType.IUnknown)]out object manager);}
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Manager{void Control();void Volume();void GetSessionEnumerator(out Sessions list);}
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Sessions{void Count(out int n);void Get(int i,[MarshalAs(UnmanagedType.IUnknown)]out object item);}
        [ComImport,Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Session{
            void GetState(out int state);void Name();void Rename();void Icon();void SetIcon();void Group();void SetGroup();
            void Listen();void Stop();void Id();void InstanceId();void GetProcessId(out int pid);
        }
        [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Level{void SetMasterVolume(float volume,ref Guid context);void GetMasterVolume(out float volume);}
        static void Free(object o){if(o!=null)Marshal.ReleaseComObject(o);}
        internal static float Adjust(float v,int steps){return Math.Max(0,Math.Min(1,v+.02f*steps));}
        internal static bool Matches(string name,string id,string process){
            if(String.IsNullOrEmpty(process)||process.Length<3||!id.StartsWith("Appid: ",StringComparison.Ordinal))return false;
            string app=id.Substring(7);
            if(app.IndexOf("._crx_",StringComparison.OrdinalIgnoreCase)>=0)return false;
            if(app.EndsWith("\\"+process+".exe",StringComparison.OrdinalIgnoreCase))return true;
            if(app.Split('.','!','_').Contains(process,StringComparer.OrdinalIgnoreCase))return true;
            if(process.Equals("chrome",StringComparison.OrdinalIgnoreCase))return app=="Chrome"||app=="Google.Chrome";
            if(process.Equals("msedge",StringComparison.OrdinalIgnoreCase))return app=="MSEdge";
            if(app.IndexOf('!')>=0||app.IndexOf('\\')>=0)return false;
            return name.Split(' ','\u00a0','—','-','(',')',',').Contains(process,StringComparer.OrdinalIgnoreCase);
        }
        internal static int Visit(string title,string id,int steps){
            string ignored;return Change(title,id,steps,out ignored);
        }
        static int Change(string title,string id,int steps,out string display){
            display=null;
            Devices devices=null;Device device=null;object raw=null;Sessions sessions=null;
            var held=new List<object>();var matches=new List<Level>();
            try{
                devices=(Devices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
                devices.GetDefaultAudioEndpoint(0,1,out device);
                Guid iid=typeof(Manager).GUID;device.Activate(ref iid,23,IntPtr.Zero,out raw);
                ((Manager)raw).GetSessionEnumerator(out sessions);
                int count;sessions.Count(out count);
                string target=null;
                for(int i=0;i<count;i++){
                    object item;sessions.Get(i,out item);held.Add(item);
                    var info=(Session)item;int state,pid;info.GetState(out state);if(state==2)continue;
                    info.GetProcessId(out pid);if(pid<=0)continue;
                    string process;
                    try{using(var p=Process.GetProcessById(pid))process=p.ProcessName;}
                    catch(ArgumentException){continue;}catch(InvalidOperationException){continue;}
                    if(!Matches(title,id,process))continue;
                    if(target!=null&&!String.Equals(process,target,StringComparison.OrdinalIgnoreCase))return 0;
                    target=process;matches.Add((Level)item);
                }
                Guid origin=Guid.Empty;
                foreach(var session in matches){
                    float old;session.GetMasterVolume(out old);
                    if(steps!=0){
                        session.SetMasterVolume(Adjust(old,steps),ref origin);
                        float actual;session.GetMasterVolume(out actual);
                        string text=target+"   "+Math.Round(actual*100)+"%";
                        display=display==null||display==text?text:target;
                    }
                }
                return matches.Count;
            }finally{
                foreach(var obj in held)Free(obj);
                Free(sessions);Free(raw);Free(device);Free(devices);
            }
        }
        static readonly object gate=new object();
        static int left,top,pending;
        static IntPtr taskbar;
        static bool running;
        internal static void Queue(IntPtr bar,int x,int y,int steps){
            lock(gate){
                if(taskbar!=bar||Math.Abs(left-x)+Math.Abs(top-y)>5)pending=0;
                taskbar=bar;left=x;top=y;pending=Math.Max(-20,Math.Min(20,pending+steps));
                if(running)return;
                running=true;Task.Run((Action)Drain);
            }
        }
        // XAML islands can return Shell_TrayWnd itself from ElementFromPoint.
        // Query just this monitor's taskbar, in physical screen coordinates.
        // Fetch geometry and identity together. Never cache rectangles across
        // wheel events: taskbar icons move as windows are opened and closed.
        internal static int ApplyAt(IntPtr bar,int x,int y,int steps){
            if(bar==IntPtr.Zero)return 0;
            var root=AutomationElement.FromHandle(bar);
            if(root==null||!root.Current.BoundingRectangle.Contains(x,y))return 0;
            var request=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
            request.Add(AutomationElement.BoundingRectangleProperty);
            request.Add(AutomationElement.AutomationIdProperty);
            request.Add(AutomationElement.IsOffscreenProperty);
            request.Add(AutomationElement.NameProperty);
            string name=null,id=null;
            using(request.Activate()){
                var filter=new PropertyCondition(AutomationElement.ClassNameProperty,"Taskbar.TaskListButtonAutomationPeer");
                foreach(AutomationElement button in root.FindAll(TreeScope.Descendants,filter)){
                    var info=button.Cached;
                    if(info.IsOffscreen||!info.BoundingRectangle.Contains(x,y))continue;
                    if(id!=null||String.IsNullOrEmpty(info.AutomationId))return 0;
                    name=info.Name;id=info.AutomationId;
                }
            }
            if(id==null)return 0;
            string display;
            int count=Change(name,id,steps,out display);
            var host=Shell.Resident;
            if(steps!=0&&host!=null&&!host.Dispatcher.HasShutdownStarted)
                host.Dispatcher.BeginInvoke(new Action(()=>host.VolumeFeedback(x,y,display)));
            return count;
        }
        static void Drain(){
            for(;;){
                int x,y,steps;IntPtr bar;
                lock(gate){
                    if(pending==0){running=false;return;}
                    bar=taskbar;x=left;y=top;steps=pending;pending=0;
                }
                try{
                    ApplyAt(bar,x,y,steps);
                }catch(COMException){}catch(ElementNotAvailableException){}catch(InvalidOperationException){}
                catch(Exception e){Shell.HostError("Audio",e);}
            }
        }
    }
}
