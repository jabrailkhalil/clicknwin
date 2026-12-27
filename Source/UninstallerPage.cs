using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Clicknwin {
    internal partial class Shell {
        internal static string RemovalTitle {get{return L.S("Удаление программ","Uninstaller","卸载程序");}}
        UninstallCatalog installed;
        string removalSearch="";
        int removalOrder,removalType;
        InstalledApp pendingRemoval;
        internal void OpenUninstaller(){
            standaloneTool=true;Icon=SpaceArt.UninstallerIcon;Title=Brand.DisplayName+" Uninstaller";
            Go("uninstall");
        }
        void ToolShortcut(bool pin){
            try{
                var dir=Environment.GetFolderPath(pin?Environment.SpecialFolder.Programs:Environment.SpecialFolder.DesktopDirectory);
                if(String.IsNullOrEmpty(dir))throw new DirectoryNotFoundException();
                string path=FindLink.CreateTool(dir,Platform.Exe,Platform.UserStore,true);
                SetStatus(pin?L.S("Правой кнопкой на ярлыке → Закрепить на панели задач.","Right-click the shortcut to pin it to the taskbar.","右键单击快捷方式并固定到任务栏。"):
                    L.S("Ярлык удаления программ на рабочем столе.","Uninstaller shortcut on desktop.","已创建卸载程序桌面快捷方式。"));
                if(pin)Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(path));
            }catch(Exception e){Error(RemovalTitle,e);}
        }
        void RemovalMenu(Button b){
            var menu=SpaceView.Menu(b);
            SpaceView.Command(menu,"uninstall-desktop",L.S("Ярлык на рабочий стол","Desktop shortcut","桌面快捷方式"),()=>ToolShortcut(false));
            SpaceView.Command(menu,"uninstall-pin",L.S("В «Пуск» и закрепить…","Add to Start and pin…","添加至开始菜单并固定…"),()=>ToolShortcut(true));
            SpaceView.Command(menu,"uninstall-backups",L.S("Копии ключей реестра","Registry backups","注册表备份"),()=>{
                try{Platform.EnsureNormal(RemovalTraces.BackupRoot);Directory.CreateDirectory(RemovalTraces.BackupRoot);Platform.Open(RemovalTraces.BackupRoot);}
                catch(Exception e){Error(RemovalTitle,e);}
            });
            SpaceView.Command(menu,"uninstall-settings",L.S("Установленные приложения Windows","Windows installed apps","Windows 已安装的应用"),()=>Platform.Open("ms-settings:appsfeatures"));
            menu.IsOpen=true;
        }
        void DrawUninstaller(){
            Heading(RemovalTitle,null);
            if(installed==null){Loading(L.S("Читаем список программ…","Reading installed apps…","正在读取已安装的应用…"),UninstallCatalog.ReadAll,r=>installed=r);return;}
            var dataset=installed;
            var bar=V.Grid(-1,0,38,38);bar.Margin=V.M(0,11);
            string prompt=L.S("Название или издатель","Name or publisher","名称或发布者");
            var field=new TextBox{Text=removalSearch,ToolTip=prompt,Padding=new Thickness(10,6,9,6)};
            V.Name(field,"uninstall-query",prompt);
            var input=new Grid();input.Children.Add(field);var placeholder=OneLine(prompt,13,"Muted");placeholder.Margin=new Thickness(11,0,4,0);placeholder.IsHitTestVisible=false;input.Children.Add(placeholder);
            V.At(bar,input);
            string[] sort={L.S("По имени","Name","按名称"),L.S("По размеру","Size","按大小"),L.S("По дате","Date","按日期")};
            Button order=null;
            order=V.Btn(sort[removalOrder]+"  \u2304",()=>{
                var menu=SpaceView.Menu(order);
                for(int i=0;i<sort.Length;i++){
                    int n=i;SpaceView.Command(menu,"uninstall-sort-"+n,sort[n],()=>{removalOrder=n;Render();});
                }
                menu.IsOpen=true;
            });
            order.Margin=new Thickness(9,0,5,0);V.Name(order,"uninstall-sort",sort[removalOrder]);V.At(bar,order,1);
            Button more=null;string tip=L.S("Ярлык, закрепление и копии реестра","Shortcuts, pinning and backups","快捷方式、固定和备份");
            more=V.IconButton("\uE712",tip,()=>RemovalMenu(more));V.Name(more,"uninstall-more",tip);V.At(bar,more,3);
            var shortcutTip=L.S("Создать ярлык на рабочем столе","Create desktop shortcut","创建桌面快捷方式");
            var shortcut=V.IconButton("\uE8A7",shortcutTip,()=>ToolShortcut(false));
            V.Name(shortcut,"uninstall-add-shortcut",shortcutTip);V.At(bar,shortcut,2);
            shelf.Children.Add(bar);
            var line=V.Grid(-1,0,0);line.Margin=V.M(0,11);
            int limit=40;
            Action draw=null;
            string[] filters={L.S("Все","All","全部"),L.S("Классические","Desktop","桌面应用"),"Store / MSIX"};
            V.At(line,FilterStrip("uninstall-filter",filters,removalType,n=>{removalType=n;limit=40;draw();scroll.ScrollToTop();}));
            var count=OneLine("",13,"Muted");count.HorizontalAlignment=HorizontalAlignment.Right;V.At(line,count,1);
            var reviewBtn=V.Btn(RemovalReports,PastRemovals);V.Name(reviewBtn,"removal-history",RemovalReports);
            reviewBtn.Margin=new Thickness(9,0,0,0);reviewBtn.Padding=new Thickness(10,4,10,4);
            count.Margin=new Thickness(2,0,0,0);line.SizeChanged+=(s,e)=>count.Visibility=e.NewSize.Width<660?Visibility.Collapsed:Visibility.Visible;
            V.At(line,reviewBtn,2);shelf.Children.Add(line);
            if(removalSummary!=null){
                var statusRow=V.Grid(28,-1,0);V.At(statusRow,V.Icon("\uE73E",16,"Good"));
                var msg=V.Text(removalSummary,13,"Ink",true);msg.Margin=new Thickness(0,0,10,0);V.At(statusRow,msg,1);
                V.At(statusRow,V.Btn(L.S("Отчёт","Report","报告"),()=>Sheet.Report(this,RemovalTitle,removalDetails)),2);
                var tile=V.Box(statusRow,"Card",9,10);tile.Margin=V.M(0,8);body.Children.Add(tile);
            }
            if(dataset.Partial||dataset.StorePartial)body.Children.Add(V.Text(L.S("Часть записей недоступна для чтения.","Some entries could not be read.","部分条目无法读取。"),13,"Muted"));
            if(pendingRemoval!=null){
                var current=pendingRemoval;
                var review=V.Btn(L.S("Проверить после удаления","Check after uninstall","卸载后检查")+" · "+current.Name,()=>CheckAfterWizard(current));
                review.Margin=V.M(0,10);V.Name(review,"uninstall-review",current.Name);body.Children.Add(review);
            }
            var host=new StackPanel();body.Children.Add(host);
            draw=()=>{
                host.Children.Clear();placeholder.Visibility=field.Text==""?Visibility.Visible:Visibility.Collapsed;
                removalSearch=field.Text;
                var words=removalSearch.Trim().Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                var filtered=dataset.Apps.Where(a=>(removalType==0||a.Store==(removalType==2))&&
                    words.All(w=>(a.Name+" "+a.Vendor+" "+a.Version+" "+a.Id).IndexOf(w,StringComparison.CurrentCultureIgnoreCase)>=0));
                var visible=filtered.OrderByDescending(a=>removalOrder==1?a.Size:0).ThenByDescending(a=>removalOrder==2?a.Date:"")
                    .ThenBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
                count.Text=L.S("Найдено · ","Found · ","找到 · ")+visible.Length;
                if(visible.Length==0){host.Children.Add(V.Text(L.S("Нет совпадений. Измените запрос или фильтр.","No matches. Change your search or filter.","无匹配项，请调整搜索或筛选条件。"),14,"Muted"));return;}
                var stack=new StackPanel();host.Children.Add(V.Box(stack,"Card",10,0));
                int number=0;
                foreach(var item in visible.Take(limit)){
                    if(number>0)stack.Children.Add(V.Rule());
                    var row=V.Grid(43,-1,76,0);row.Margin=new Thickness(14,9,11,9);
                    V.At(row,RemovalIcon(item));
                    var title=OneLine(item.Name,14,"Ink",true);
                    string date=removalOrder==2&&item.Date.Length==8?item.Date.Substring(0,4)+"-"+item.Date.Substring(4,2)+"-"+item.Date.Substring(6):"";
                    var info=OneLine(String.Join("  ·  ",new[]{InstallationLedger.Count(item)>=0?"Click’n’Win":"",date,item.Vendor,item.Version,item.Source}.Where(x=>!String.IsNullOrWhiteSpace(x))),12,"Muted");
                    title.ToolTip=item.Name;info.ToolTip=info.Text;
                    var block=V.Stack(title,info);
                    block.Margin=new Thickness(0,0,8,0);
                    V.At(row,block,1);
                    var volume=OneLine(item.Size>0?Platform.Size(item.Size):"—",12,"Muted");volume.VerticalAlignment=VerticalAlignment.Center;
                    volume.ToolTip=L.S("Размер, указанный установщиком","Size reported by the installer","安装程序报告的大小");
                    V.At(row,volume,2);
                    var remove=V.Btn(L.S("Удалить","Uninstall","卸载"),()=>StartRemoval(item));
                    remove.MinWidth=84;remove.ToolTip=remove.Content+" · "+item.Name;
                    V.Name(remove,"uninstall-item-"+number,(string)remove.ToolTip);V.At(row,remove,3);
                    stack.Children.Add(row);number++;
                }
                if(visible.Length>limit){
                    var next=V.Btn(L.S("Показать ещё","Show more","显示更多")+" · "+Math.Min(40,visible.Length-limit),()=>{limit+=40;draw();});
                    next.Margin=V.M(9,12);host.Children.Add(next);
                }
            };
            field.TextChanged+=(s,e)=>{limit=40;scroll.ScrollToTop();draw();};draw();
        }
        static FrameworkElement ContrastingIcon(Image image){
            image.HorizontalAlignment=HorizontalAlignment.Center;
            var bitmap=image.Source as System.Windows.Media.Imaging.BitmapSource;
            if(bitmap!=null){
                var data=new System.Windows.Media.Imaging.FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
                if(data.PixelWidth>0&&data.PixelWidth<=256&&data.PixelHeight>0&&data.PixelHeight<=256){
                    int stride=data.PixelWidth*4;
                    var pixels=new byte[stride*data.PixelHeight];data.CopyPixels(pixels,stride,0);
                    int ink=0,faint=0;
                    for(int i=0;i<pixels.Length;i+=4){
                        if(pixels[i+3]<64)continue;
                        int y=(pixels[i]*7+pixels[i+1]*72+pixels[i+2]*21)/100;
                        ink++;if(Skin.Dark?y<72:y>216)faint++;
                    }
                    if(ink>0&&faint*5>ink*4){
                        image.Width=image.Height=24;
                        return new Border{Child=image,Width=31,Height=31,CornerRadius=new CornerRadius(7),
                            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,
                            Background=Skin.Brush(Skin.Dark?"#E2E9F1":"#465367")};
                    }
                }
            }
            image.HorizontalAlignment=HorizontalAlignment.Left;return image;
        }
        static FrameworkElement InstalledIcon(System.Windows.Media.Imaging.BitmapSource source){
            var image=new Image{Source=source,Width=29,Height=29};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            return ContrastingIcon(image);
        }
        static FrameworkElement RemovalIcon(InstalledApp item){
            if(item.Image!=null)return InstalledIcon(item.Image);
            // Render a distinct monogram when the publisher provides no artwork.
            string[] colors={"#195BA6","#196E68","#6749AB","#9D3A5D","#66502B","#43567D"};
            int hash=0;foreach(char ch in item.Name)hash=(hash*31+ch)%997;
            var text=V.Text(System.Globalization.StringInfo.GetNextTextElement(item.Name).ToUpperInvariant(),15,"Ink",true);
            text.Foreground=Brushes.White;text.HorizontalAlignment=HorizontalAlignment.Center;text.VerticalAlignment=VerticalAlignment.Center;
            return new Border{Child=text,Width=29,Height=29,CornerRadius=new CornerRadius(7),HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Center,Background=Skin.Brush(colors[hash%colors.Length])};
        }
        void StartRemoval(InstalledApp app){
            if(busy)return;
            if(AppRelease.OwnInstall(app)){RemoveSelf(app);return;}
            var plan=UninstallCatalog.Plan(app);
            app.AutoClean=false;
            if(app.WebApp){
                if(plan==null){
                    Sheet.Report(this,app.Name,L.S(
                        "Не удалось проверить браузер или профиль веб-приложения. Удаление не запускалось. Откройте список приложений в браузере.",
                        "The browser or web app profile could not be verified. No uninstall was started. Open the apps list in your browser.",
                        "无法验证浏览器或 Web 应用的个人资料。未开始卸载。请在浏览器中打开应用列表。"));
                    return;
                }
                if(UninstallWebApp.Confirm(this,app,plan).ShowDialog()==true)RunRemoval(app,plan);
                return;
            }
            bool fallback=plan==null&&!app.Store;
            string detail=app.Store?L.S("Windows удалит приложение и его данные из текущей учётной записи.","Windows will remove this app and its data for your account.","Windows 将为当前用户删除应用及其数据。"):
                fallback?L.S("Удалите приложение в параметрах Windows и вернитесь для проверки реестра.","Uninstall in Windows Settings and return to check the registry.","请在 Windows 设置中卸载，然后返回检查注册表。"):
                L.S("Откроется штатный мастер. После удаления можно отдельно проверить и очистить найденные записи реестра.","The app’s own uninstaller will open. Review leftover registry entries separately afterwards.","将打开应用自带的卸载程序。卸载后可单独检查并清理残留注册表项。");
            if(!fallback&&app.Msi)detail=L.S("После подтверждения Windows Installer удалит программу без повторного запроса и перезагрузки. Сохраните работу и закройте приложение.",
                "Once confirmed, Windows Installer will uninstall the app without a second prompt or a restart. Save your work and close the app first.",
                "确认后 Windows Installer 将卸载应用，不再二次询问或重启。请先保存工作并关闭应用。");
            string title=L.S("Удалить ","Uninstall ","卸载 ")+app.Name+"?";
            detail+="\r\n\r\n"+app.Source+"   "+app.Version+"\r\n"+app.Vendor+"\r\n"+(app.Store?app.Package:fallback?app.Name:plan.FileName+" "+plan.Arguments);
            string proceed=fallback?L.S("Параметры Windows","Windows Settings","Windows 设置"):L.S("Удалить","Uninstall","卸载");
            int recorded=InstallationLedger.Count(app);
            if(recorded>0){
                var ask=new Sheet(this,title,detail,true);
                var auto=Choice(L.S("Автоматически убрать подтверждённые остатки из реестра","Automatically clean verified registry leftovers","自动清理已验证的注册表残留"),true);
                V.Name(auto,"cleanup-tracked",(auto.Content as TextBlock).Text);
                ask.Body.Children.Add(auto);
                ask.Body.Children.Add(V.Text(L.S("Новых записей при установке · ","Entries recorded at install · ","安装时记录的项 · ")+recorded+"\n"+
                    L.S("Сначала проверим, что программа удалена, и сохраним копии REG. Очистим только те записи, которые не менялись с момента установки. Остальные можно проверить вручную.",
                    "Only unchanged entries qualify after a verified uninstall. We save REG backups first. Review other items manually.",
                    "仅在验证卸载后清理未改变的记录。先保存 REG 备份，其余项目可手动检查。"),13,"Muted"));
                ask.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
                ask.ActionButton(proceed,true,true);
                if(ask.ShowDialog()!=true)return;
                app.AutoClean=Marked(auto);
            }else if(!Sheet.Confirm(this,title,detail,proceed))return;
            if(fallback){RemovalTraces.Capture(app);pendingRemoval=app;Render(true);try{Platform.Open("ms-settings:appsfeatures");}catch(Exception e){Error(RemovalTitle,e);}return;}
            RunRemoval(app,plan);
        }
        void RunRemoval(InstalledApp app,ProcessStartInfo plan){
            RunAction(RemovalTitle+" · "+app.Name,async()=>{
                bool gone=await Task.Run(()=>UninstallCatalog.Remove(app,plan));
                installed=null;
                if(!gone){
                    if(!app.Store)pendingRemoval=app;
                    if(app.WebApp)return new Outcome(L.S(
                        "Веб-приложение ещё зарегистрировано. Проверьте запрос в браузере. Если вы отменили удаление, ничего делать не нужно.",
                        "The web app is still registered. Check the browser prompt. If you canceled, no action is needed.",
                        "此 Web 应用仍已注册。请查看浏览器提示。如果已取消卸载，无需操作。"),null,true){Partial=true};
                    return new Outcome(L.S("Удаление не подтверждено. Завершите мастер и проверьте снова. Реестр не менялся.","Removal not confirmed. Finish the wizard and check again. Registry unchanged.","未确认卸载。请完成卸载向导后重试。未更改注册表。"),null,true){Partial=true};
                }
                return await AfterRemoval(app);
            });
        }
        void CheckAfterWizard(InstalledApp app){
            RunAction(RemovalTitle+" · "+app.Name,async()=>{
                installed=null;
                if(await Task.Run(()=>UninstallCatalog.Present(app)))
                    return new Outcome(L.S("Программа всё ещё зарегистрирована. Реестр не менялся.","The app is still registered. Registry unchanged.","该应用仍然已注册，未更改注册表。")){Partial=true};
                return await AfterRemoval(app);
            });
        }
        async Task<Outcome> AfterRemoval(InstalledApp app){
            pendingRemoval=null;
            string done=L.S("Удалено · ","Uninstalled · ","已卸载 · ")+app.Name;
            // A web app may share a name with an installed desktop program.
            // Neither that program nor the browser profile belongs to this PWA.
            if(app.WebApp)return Receipt(done,
                L.S("Запись удалена из реестра","Registration removed","已删除注册信息"),
                L.S("Запись удаления веб-приложения больше не найдена. Click’n’Win не менял папки и общие настройки браузера.",
                    "The web app’s uninstall entry is gone. Click’n’Win did not change browser folders or shared settings.",
                    "此 Web 应用的卸载记录已消失。Click’n’Win 未更改浏览器文件夹或共享设置。")+
                "\r\nHKCU\\"+UninstallCatalog.Branch+"\\"+app.Id);
            SetStatus(L.S("Проверяем реестр и папки приложения…","Checking registry and app folders…","正在检查注册表和应用文件夹…"),"Accent");
            string autoResult="";int removed=0;
            if(app.AutoClean){
                app.AutoClean=false;
                pendingRemoval=app;
                var verified=await Task.Run(()=>InstallationLedger.Candidates(app));
                if(verified.Length>0){
                    string backup=await Task.Run(()=>RemovalTraces.Clean(app,verified));
                    removed=verified.Length;
                    if(verified.Any(v=>v.Startup!=null))startups=null;
                    autoResult=L.S("Очищено по журналу установки · ","Cleaned using the install record · ","根据安装记录清理 · ")+removed+"\r\n"+
                        String.Join("\r\n",verified.Select(t=>t.ShortPath))+"\r\nREG · "+backup+"\r\n\r\n";
                }
                pendingRemoval=null;
            }
            var fileResult=autoResult+(app.Footprint==null?"":await Task.Run(()=>app.Footprint.Report()))+await RemainingData(this,app);
            var traces=await Task.Run(()=>RemovalTraces.Scan(app));
            string details=fileResult+await Task.Run(()=>RemovalReview.Inspect(app.Name,app.Vendor,traces));
            if(app.Store)return Receipt(done,L.S("Пакет удалён через Windows","Package removed by Windows","已由 Windows 卸载软件包"),
                L.S("Регистрацией MSIX управляет Windows. Click’n’Win не удалял ключи вручную.","Windows manages MSIX registration. Click’n’Win did not delete registry keys directly.","MSIX 注册由 Windows 管理，Click’n’Win 未手动删除注册表项。")+"\r\n\r\n"+details);
            if(removed>0)done+=" · "+L.S("Очищено автоматически · ","Auto-cleaned · ","自动清理 · ")+removed;
            if(traces.Count==0)return Receipt(done,removed>0?L.S("Копии REG сохранены","REG backups saved","REG 备份已保存"):L.S("Нет записей для безопасного удаления","No verified entries to remove","没有可安全删除的注册表项"),details);
            pendingRemoval=app;
            var sheet=new Sheet(this,done,L.S("Выберите оставшиеся записи. Перед очисткой сохраним их копии в формате REG. Общие ветки издателя не затрагиваются.",
                "Select leftover entries. REG backups will be saved before cleanup. Shared publisher keys are excluded.","选择残留项，清理前会自动备份为 REG 文件。不会移除发布者的共享项。"),true);
            var choices=new Dictionary<RemovalTrace,CheckBox>();
            bool admin=false;
            foreach(var trace in traces){
                bool can=!trace.Machine||Platform.Admin;
                var c=Choice("",false);c.Content=V.Text(trace.ShortPath,13);c.ToolTip=trace.Location;c.IsEnabled=can;c.Margin=V.M(4,6);
                if(!can)admin=true;
                choices[trace]=c;sheet.Body.Children.Add(c);
            }
            if(admin)sheet.Body.Children.Add(V.Text(L.S("Системные ключи требуют прав администратора.","Machine keys require administrator rights.","系统项需要管理员权限。"),13,"Muted"));
            var skip=sheet.ActionButton(L.S("Оставить","Keep","保留"),false,false);skip.IsCancel=true;skip.IsDefault=true;
            var go=sheet.ActionButton(L.S("Сохранить копию и очистить","Back up and clean","备份并清理"),true,true);go.IsEnabled=false;
            foreach(var c in choices.Values)V.OnCheck(c,()=>go.IsEnabled=choices.Values.Any(v=>v.IsEnabled&&Marked(v)));
            if(sheet.ShowDialog()!=true)return Receipt(done,L.S("Оставлено записей · ","Entries kept · ","已保留 · ")+traces.Count,
                String.Join("\r\n",traces.Select(t=>t.ShortPath))+"\r\n\r\n"+details);
            var selected=choices.Where(x=>x.Value.IsEnabled&&Marked(x.Value)).Select(x=>x.Key).ToArray();
            string folder=await Task.Run(()=>RemovalTraces.Clean(app,selected));
            if(selected.Any(t=>t.Startup!=null))startups=null;
            var left=await Task.Run(()=>RemovalTraces.Scan(app));
            details=fileResult+await Task.Run(()=>RemovalReview.Inspect(app.Name,app.Vendor,left));
            pendingRemoval=left.Count>0?app:null;
            string summary=L.S("Удалено записей · ","Entries removed · ","已清理 · ")+selected.Length+" / "+traces.Count;
            var log=String.Join("\r\n",traces.Select(t=>(selected.Contains(t)?L.S("Удалён","Removed","已删除"):L.S("Оставлен","Kept","已保留"))+"   "+t.ShortPath));
            return Receipt(done,summary,log+"\r\n\r\n"+L.S("Копии REG","REG backups","REG 备份")+"\r\n"+folder+"\r\n\r\n"+details);
        }
    }
}
