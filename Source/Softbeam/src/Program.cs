using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

[assembly: AssemblyTitle("Softbeam")]
[assembly: AssemblyCompany("Jabrail Khalilov")]
[assembly: AssemblyCopyright("© Jabrail Khalilov")]
[assembly: AssemblyDescription("Monitor lighting for video calls")]
[assembly: AssemblyProduct("Softbeam")]
[assembly: AssemblyVersion("1.2.4.0")]
[assembly: AssemblyFileVersion("1.2.4.0")]
[assembly: AssemblyInformationalVersion("1.2.4")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace Softbeam
{
    internal static class Program
    {
        const string Prefix=@"Local\Softbeam.1.";
        static readonly string[] Verbs={"show","tray","on","off","toggle","brighter","dimmer","quit","icon"};

        internal static bool StartHidden(string verb,bool manualTray)
        {
            return verb=="login-tray" || verb=="tray" || (verb=="" && manualTray);
        }

        internal static bool RestartAfterUpdate;

        internal static Application Init()
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
            var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Softbeam.Theme"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            return app;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                AppDomain.CurrentDomain.UnhandledException+=delegate(object sender,UnhandledExceptionEventArgs error){
                    StartupReport.Failed(error.ExceptionObject as Exception);
                };
                if (args.Length==1 && String.Equals(args[0],"--diagnose",StringComparison.OrdinalIgnoreCase))
                    return StartupReport.Diagnose();
                int result=Run(args);
                // Only restart on explicit confirmation, after the old instance and its mutex are gone.
                if (result==0 && RestartAfterUpdate)
                {
                    StartupReport.Stage="restart";
                    Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--show") { UseShellExecute=true });
                }
                return result;
            }
            catch(Exception ex)
            {
                StartupReport.Failed(ex);
                // ClickNWin and automatic sign-in must never wait for an invisible modal dialog.
                if (args.Length==0 || RestartAfterUpdate) StartupReport.Notify(ex);
                return 1;
            }
        }

        static int Run(string[] args)
        {
            string verb="";
            if (args.Length>0)
            {
                if (args.Length!=1 || !args[0].StartsWith("--",StringComparison.Ordinal)) return 2;
                verb=args[0].Substring(2).ToLowerInvariant();
                if (Array.IndexOf(Verbs,verb)<0 && verb!="login-window" && verb!="login-tray" && verb!="software") return 2;
            }
            bool first;
            using (var instance=new Mutex(true,Prefix+"main",out first))
            {
                if (!first)
                {
                    // A late login shortcut must not disturb a session the user already opened.
                    if (verb=="login-window" || verb=="login-tray") return 0;
                    if (verb=="" || verb=="software") verb="show";
                    for (int i=0;i<70;i++)
                    {
                        EventWaitHandle existing;
                        if (EventWaitHandle.TryOpenExisting(Prefix+verb,out existing))
                        {
                            using (existing) existing.Set();
                            return 0;
                        }
                        Thread.Sleep(50);
                    }
                    return 3;
                }
                if (verb=="quit" || verb=="off" || verb=="icon") return 0;
                var signals=new List<EventWaitHandle>();
                var listeners=new List<RegisteredWaitHandle>();
                EventWaitHandle ready=null;
                try
                {
                    StartupReport.RenderMode(verb=="software");
                    if (verb=="software") verb="show";
                    StartupReport.Stage="theme";
                    var app=Init();
                    StartupReport.Stage="settings";
                    var prefs=Settings.Read(Settings.FileName);
                    StartupReport.Stage="panel";
                    var desk=new Desk(prefs);
                    app.MainWindow=desk;
                    StartupReport.Stage="commands";
                    foreach (string command in Verbs)
                    {
                        var signal=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+command);
                        signals.Add(signal);
                        listeners.Add(ThreadPool.RegisterWaitForSingleObject(signal,delegate(object state,bool timeout) {
                            if (!app.Dispatcher.HasShutdownStarted)
                                app.Dispatcher.BeginInvoke(new Action(delegate { desk.Command((string)state); }));
                        },command,Timeout.Infinite,false));
                    }
                    Action<string> started=delegate(string mode){
                        if (ready!=null) return;
                        ready=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"ready");
                        signals.Add(ready);
                        ready.Set();
                        StartupReport.Ready(mode);
                    };
                    StartupReport.Stage="window";
                    if (StartHidden(verb,prefs.LaunchInTray))
                    {
                        desk.StartInTray();
                        started("tray");
                        return app.Run();
                    }
                    desk.Loaded += delegate { desk.StartUpdates(); started("window"); };
                    if (verb!="" && verb!="show" && verb!="login-window")
                        desk.ContentRendered += delegate { if (verb!="show") { string initial=verb; verb="show"; desk.Command(initial); } };
                    return app.Run(desk);
                }
                finally
                {
                    if (ready!=null) ready.Reset();
                    foreach (var listener in listeners) listener.Unregister(null);
                    foreach (var signal in signals) signal.Dispose();
                    instance.ReleaseMutex();
                }
            }
        }
    }
}
