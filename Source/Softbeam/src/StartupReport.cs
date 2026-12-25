using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Softbeam
{
    internal static class StartupReport
    {
        internal static string Stage="startup";
        static string renderer="default";
        static bool saved;
        internal static string LogFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Softbeam","startup.log"); }
        }

        internal static void RenderMode(bool software)
        {
            Stage="graphics";
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
            if (!software)
            {
                try { software=System.Windows.Forms.SystemInformation.TerminalServerSession || RenderCapability.Tier==0; }
                catch (System.Runtime.InteropServices.COMException) { software=true; }
            }
            if (software)
            {
                RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
                renderer="software";
            }
            else renderer="automatic";
        }

        static string FrameworkVersion()
        {
            try
            {
                return Convert.ToString(Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full","Release","unknown"),
                    CultureInfo.InvariantCulture);
            }
            catch(Exception) { return "unknown"; }
        }

        internal static bool Write(string path,string status,Exception error)
        {
            try
            {
                var file=new StringBuilder();
                file.AppendLine("Softbeam "+Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
                file.AppendLine("UTC="+DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture));
                file.AppendLine("Windows="+Environment.OSVersion.Version+" · "+(IntPtr.Size*8)+" bit");
                file.AppendLine("FrameworkRelease="+FrameworkVersion());
                file.AppendLine("Renderer="+renderer);
                file.AppendLine("Stage="+Stage);
                file.AppendLine("Result="+status);
                if (error!=null)
                {
                    var cause=error.GetBaseException();
                    file.AppendLine("Exception="+cause.GetType().FullName+" 0x"+cause.HResult.ToString("X8"));
                    var message=cause.Message.Replace('\r',' ').Replace('\n',' ');
                    string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    if (home.Length!=0) message=message.Replace(home,"%USERPROFILE%");
                    file.AppendLine("Message="+message.Substring(0,Math.Min(800,message.Length)));
                    if (cause is FileNotFoundException || cause is TypeLoadException || cause is DllNotFoundException || cause is FileLoadException)
                        file.AppendLine("Check the Windows .NET Framework 4.8 installation and system components.");
                }
                string dir=Path.GetDirectoryName(path);
                if (String.IsNullOrEmpty(dir)) return false;
                Directory.CreateDirectory(dir);
                if ((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) return false;
                string temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
                try
                {
                    File.WriteAllText(temp,file.ToString(),new UTF8Encoding(true));
                    if (File.Exists(path)) File.Replace(temp,path,null);
                    else File.Move(temp,path);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                return true;
            }
            catch (Exception) { return false; } // A locked profile must not prevent startup.
        }

        internal static void Ready(string mode)
        {
            Write(LogFile,"ready ("+mode+")",null);
            Stage="running";
        }
        internal static void Failed(Exception error) { saved=Write(LogFile,"error",error); }

        internal static void Notify(Exception error)
        {
            try
            {
                bool ru=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru";
                var text=error.GetBaseException().Message;
                if (saved) text+="\r\n\r\n"+(ru?"Журнал запуска":"Startup log")+"\r\n"+LogFile;
                System.Windows.Forms.MessageBox.Show(text,"Softbeam",System.Windows.Forms.MessageBoxButtons.OK,
                    System.Windows.Forms.MessageBoxIcon.Error);
            }
            catch(Exception) { }
        }

        // Test the actual resources, installed framework and panel layout off-screen.
        // No HWND, tray entry, hotkey, update check or monitor brightness operations.
        internal static int Diagnose()
        {
            Stage="dependencies";
            var assembly=Assembly.GetExecutingAssembly();
            foreach (var name in assembly.GetReferencedAssemblies()) Assembly.Load(name);
            RenderMode(false);
            Stage="theme";
            var app=Program.Init();
            Stage="settings";
            var prefs=Settings.Read(Settings.FileName);
            prefs.Keys=false;
            prefs.Reminders=false;
            Stage="panel";
            var panel=new Desk(prefs);
            Stage="layout";
            panel.CheckLayout();
            app.Shutdown();
            Stage="diagnostics";
            return Write(LogFile,"ok",null)?0:1;
        }
    }

    internal sealed partial class Desk
    {
        internal void CheckLayout()
        {
            frame.Measure(new Size(W,H));
            frame.Arrange(new Rect(0,0,W,H));
            frame.UpdateLayout();
            var buffer=new RenderTargetBitmap((int)W,(int)H,96,96,PixelFormats.Pbgra32);
            buffer.Render(frame);
            var pixel=new byte[4];
            buffer.CopyPixels(new Int32Rect((int)W/2,(int)H/2,1,1),pixel,4,0);
            if (pixel[3]==0) throw new InvalidDataException(T("Панель не отрисована.","The panel did not render."));
        }
    }
}
