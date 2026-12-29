using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal partial class Shell {
        static Image StoreIcon(string name,int size=30){
            var image=new Image{Source=Platform.AssetIcon(name,96),Width=size,Height=size,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            return image;
        }
        static FrameworkElement CatalogLogo(PackageShelf item){
            FrameworkElement glyph;
            switch(item.Id){
                case PackageShelf.Shifrus:glyph=StoreIcon("shifrus");break;
                case PackageShelf.Ide:glyph=StoreIcon("xynapse");break;
                case PackageShelf.Light:
                    var school=new Grid{Width=32,Height=32};
                    var icon=StoreIcon("xynapselight",28);icon.HorizontalAlignment=HorizontalAlignment.Left;icon.VerticalAlignment=VerticalAlignment.Top;
                    school.Children.Add(icon);
                    var marker=V.Icon("\uE7BE",11);marker.Foreground=Brushes.White;
                    var badge=V.Box(marker,"Selected",7,1,false);
                    badge.Width=16;badge.Height=16;badge.Background=Skin.Brush("#176CC9");
                    badge.HorizontalAlignment=HorizontalAlignment.Right;badge.VerticalAlignment=VerticalAlignment.Bottom;
                    school.Children.Add(badge);
                    glyph=school;break;
                case PackageShelf.Host:glyph=Brand.Mark(30);break;
                case PackageShelf.Finder:glyph=SpaceArt.Icon("search",30);break;
                case PackageShelf.Translate:glyph=StoreIcon("translate");break;
                case PackageShelf.Beam:glyph=StoreIcon("softbeam");break;
                default:return PackageArt.Logo(item.Id,item.Name);
            }
            glyph.HorizontalAlignment=HorizontalAlignment.Left;
            return glyph;
        }
        static string InstallCatalogProduct(TrayApp app,CancellationToken cancel,StoreRelease release=null){
            var item=PackageShelf.ById("app:"+app.Id);
            if(item==null||item.Direct!=app)throw new InvalidOperationException();
            cancel.ThrowIfCancellationRequested();
            if(item.ReadDirect().Installed)return L.T("Уже установлено");
            cancel.ThrowIfCancellationRequested();
            new InstallPlan(app,false){Release=release}.InstallSelectedSource(cancel);
            for(int i=0;i<6;i++){
                if(item.ReadDirect().Installed)return L.T("Готово");
                if(i<5)Thread.Sleep(400);
            }
            throw new IOException(L.T("Windows не подтвердила установку. Укажите путь к EXE, если использовали другую папку."));
        }
        async void OpenCatalogProduct(PackageShelf item){
            if(busy)return;
            try{
                if(item.Id==PackageShelf.Host){OpenUpdates();return;}
                if(item.Id==PackageShelf.Finder){OpenSearch();return;}
                if(item.IsIde||item.PortableOnly){
                    string path=await Sta(()=>ProductPath(item));
                    if(String.IsNullOrEmpty(path))throw new FileNotFoundException(item.Name);
                    Platform.EnsureNormal(path);Platform.Open(path);
                    return;
                }
                var info=await Sta(item.ReadDirect);
                if(!info.Installed)throw new FileNotFoundException(item.Name);
                OpenProgram(info);
            }catch(Exception e){InvalidatePrograms();Render(true);Error(item.Name,e);}
        }
        bool AddPortableAction(System.Windows.Controls.ContextMenu menu,string key,string automationId){
            string path=PortableRelease.Find(key);
            if(path==null){
                FindView.MenuItem(menu,automationId,"\uE896","Portable…",()=>InstallPortable(key));
                return false;
            }
            FindView.MenuItem(menu,automationId+"-update","\uE72C",L.T("Обновить"),()=>UpdatePortable(key));
            FindView.MenuItem(menu,automationId,"\uE8B7","Portable · "+L.T("Показать в папке"),()=>RevealProgram(path));
            return true;
        }
        static string ProductPath(PackageShelf item){
            if(item.PortableOnly)return PortableRelease.Find(item.PortableKey);
            return item.Id==PackageShelf.Light?PackageShelf.FindLight():PackageShelf.FindIde();
        }
        Button PortableButton(PackageShelf item){
            var install=V.Btn("Portable…",()=>PackageDetails(item,true));
            install.ToolTip=PortableRelease.For(item.PortableKey).Hint;
            V.Name(install,"program-install-"+item.PortableKey,item.Name+" Portable · "+L.T("Выбрать папку"));
            return install;
        }
        System.Windows.Controls.ContextMenu BuildPortableActions(PackageShelf item,Button target,string exe){
            string key=item.PortableKey;
            var menu=SpaceView.Menu(target);
            bool portable=AddPortableAction(menu,key,key+"-portable");
            if(exe!=null&&!portable)FindView.MenuItem(menu,key+"-folder","\uE8B7",L.T("Показать в папке"),()=>RevealProgram(exe));
            if(storeSearch!=null||item.PortableOnly)FindView.MenuItem(menu,key+"-details","\uE946",L.S("Сведения о приложении","App details","应用详情"),()=>{
                if(PackageDetails(item)&&refreshStore!=null)refreshStore();
            });
            FindView.MenuItem(menu,key+"-about","\uE8A7","GitHub · "+item.Name,
                ()=>Platform.Open("https://github.com/jabrailkhalil/"+(item.PortableOnly?key:"xynapse")+"/releases"));
            return menu;
        }
        async void ProductMenu(PackageShelf item,Button target){
            if(item.IsIde||item.PortableOnly){
                try{
                    string exe=await Sta(()=>ProductPath(item));
                    if(!target.IsLoaded||busy)return;
                    var menu=BuildPortableActions(item,target,exe);
                    target.ContextMenu=menu;menu.IsOpen=true;
                }catch(Exception error){Error(item.Name,error);}
                return;
            }
            if(item.Direct!=null){
                try{
                    var state=await Sta(item.ReadDirect);
                    if(target.IsLoaded&&!busy)ProgramActions(state,target);
                }catch(Exception error){Error(item.Name,error);}
                return;
            }
            if(item.Included){
                var menu=SpaceView.Menu(target);
                if(item.Id==PackageShelf.Finder){
                    FindView.ShortcutMenu(menu,()=>{
                        try{FindView.DesktopShortcut();SetStatus(FindView.Created,"Good");}
                        catch(Exception ex){Error(FindView.DesktopLabel,ex);}
                    },()=>ShowSearch(true));
                }else{
                    FindView.MenuItem(menu,"store-host-home","\uE80F",L.T("Главная"),()=>Go("home"));
                    FindView.MenuItem(menu,"store-host-folder","\uE8B7",L.T("Показать в папке"),()=>RevealProgram(Platform.Exe));
                }
                target.ContextMenu=menu;menu.IsOpen=true;
                return;
            }
            if(PackageDetails(item)&&refreshStore!=null)refreshStore();
        }
    }
}
