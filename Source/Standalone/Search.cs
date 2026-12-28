using System;
using System.IO;
using System.Windows;
using System.Windows.Markup;

[assembly:System.Reflection.AssemblyTitle(Clicknwin.Brand.SearchName)]
[assembly:System.Reflection.AssemblyProduct(Clicknwin.Brand.SearchName)]
[assembly:System.Reflection.AssemblyDescription("Local file search")]
[assembly:System.Reflection.AssemblyVersion("0.22.1.0")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace Clicknwin {
    internal static class Program {
        [STAThread] public static int Main(string[] args){
            if(args.Length>0&&(args.Length!=1||(args[0]!="--find"&&args[0]!="--pin-search")))return 2;
            try{
                L.Initialize();
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                Skin.Apply();
                using(var src=new MemoryStream(Platform.Resource("theme.xaml")))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(src));
                return FindLink.Run(app,args.Length==1&&args[0]=="--pin-search");
            }catch(Exception e){
                MessageBox.Show(e.GetBaseException().Message,Clicknwin.Brand.SearchName,MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
