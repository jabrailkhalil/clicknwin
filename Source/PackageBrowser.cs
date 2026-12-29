using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;

namespace Clicknwin {
    internal partial class Shell {
        int programSection;
        Border purchaseBar;
        static bool KeyboardInteraction{get{return InputManager.Current.MostRecentInputDevice is KeyboardDevice;}}
        void StoreMouseRelease(Button button){
            button.Click+=(sender,args)=>{
                if(button.IsKeyboardFocused&&InputManager.Current.MostRecentInputDevice is System.Windows.Input.MouseDevice){
                    // Window restores its last logical child on Focus unless cleared first.
                    FocusManager.SetFocusedElement(this,null);
                    Keyboard.Focus(this);
                }
            };
        }
        static void StoreSelection(Button item,bool selected){
            AutomationProperties.SetItemStatus(item,selected?L.S("Выбрано","Selected","已选择"):"");
        }
        // A redraw detaches the old button and WPF moves keyboard focus to Shell.
        // Wait for layout, but never override a mouse click or a newer focus request.
        void RestoreStoreFocus(FrameworkElement next){
            if(next==null)return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                var current=Keyboard.FocusedElement as FrameworkElement;
                if(IsActive&&KeyboardInteraction&&next.IsVisible&&next.IsEnabled&&
                   (current==null||current==this||!current.IsLoaded||!current.IsVisible||!current.IsEnabled))next.Focus();
            }));
        }
        void ProgramTabs(string focusedId){
            Heading(StoreTitle,null);
            var tabs=V.Grid(-1,-1,-1);
            var labels=new[]{L.S("Подборка","Featured","精选"),PackageShelf.Title,L.S("Обновления","Updates","应用更新")};
            var ids=new[]{"featured","library","updates"};
            var glyphs=new[]{"\uE734","\uE80A","\uE895"};
            for(int i=0;i<3;i++){
                int pos=i;bool active=pos==programSection;
                var text=OneLine(labels[i],14,active?"Ink":"Muted",active);
                var content=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                var glyph=V.Icon(glyphs[i],15,active?"Accent":"Muted");glyph.Margin=new Thickness(0,0,8,0);
                content.Children.Add(glyph);content.Children.Add(text);
                var tab=V.Flat(content,()=>{
                    if(busy||programSection==pos)return;
                    CancelInspection();inspectionError=null;programSection=pos;Render();
                },labels[i]);
                tab.Height=36;V.Name(tab,"program-"+ids[i],labels[i]);
                StoreMouseRelease(tab);
                StoreSelection(tab,active);
                if(active)tab.SetResourceReference(Control.BackgroundProperty,"Selected");
                V.At(tabs,tab,i);
                if(focusedId=="program-"+ids[i])RestoreStoreFocus(tab);
            }
            var strip=V.Box(tabs,"Card",10,3);strip.Margin=V.M(0,12);shelf.Children.Add(strip);
        }
        string shelfQuery="",shelfGroup;
        readonly HashSet<string> packageChoices=new HashSet<string>();
        // Keep the exact assets the user was shown, per confirmation only.
        // Closing the sheet cancels metadata work and never starts a download.
        static void CheckCatalogReleases(Sheet sheet,Dictionary<string,TextBlock> pending,Button confirm,Action<StoreRelease> portable){
            var chosen=new Dictionary<string,StoreRelease>();sheet.Tag=chosen;
            if(pending.Count==0)return;
            var stop=new CancellationTokenSource();
            var token=stop.Token;
            sheet.Closed+=(sender,e)=>stop.Cancel();
            if(confirm!=null)confirm.IsEnabled=false;
            sheet.Loaded+=async(sender,e)=>{
                await Task.WhenAll(pending.Select(async item=>{
                    try{
                        var release=await Task.Run(()=>StoreRelease.Resolve(item.Key,token),token);
                        if(token.IsCancellationRequested)return;
                        chosen[item.Key]=release;
                        if(portable!=null)portable(release);
                        item.Value.Text=release.Summary;
                    }catch(OperationCanceledException){}
                    catch(Exception ex){
                        if(token.IsCancellationRequested)return;
                        item.Value.Text=ex is IOException?ex.Message:StoreRelease.Unavailable().Message;
                        item.Value.SetResourceReference(TextBlock.ForegroundProperty,"Alert");
                    }
                }));
                if(!token.IsCancellationRequested&&confirm!=null)confirm.IsEnabled=chosen.Count==pending.Count&&chosen.Values.All(r=>r.Setup!=null);
            };
        }
        static Action<StoreRelease> PortableChoice(Sheet owner,PackageShelf item,Action selected){
            var product=PortableRelease.For(item.PortableKey);
            var row=V.Grid(-1,0);row.Margin=V.M(12,5);
            var note=V.Text(product.Hint,13,"Muted");V.At(row,note);
            var button=V.Btn("Portable…",()=>{selected();owner.DialogResult=false;});
            V.Name(button,"catalog-portable",product.Name+" Portable · "+L.T("Выбрать папку"));
            button.Margin=new Thickness(12,0,0,0);button.VerticalAlignment=VerticalAlignment.Center;
            button.ToolTip=product.Hint;
            button.IsEnabled=false;
            V.At(row,button,1);owner.Body.Children.Add(row);
            return release=>{
                if(release.Portable==null){note.Text=StoreRelease.BadData().Message;return;}
                var pinned=product.Bind(release,false);
                note.Text=release.Version+" · "+pinned.Hint;
                button.ToolTip=note.Text;button.IsEnabled=true;
            };
        }
        static string PackageType(string id,CancellationToken cancel){
            if(PortableRelease.For(id)!=null)return "EXE · x64";
            if(id.StartsWith("msstore:"))return "Microsoft Store";
            var result=Packages.ReadWinget(Packages.WinGetPath(),"show --exact --source winget --disable-interactivity --id "+id,cancel);
            return result.Code==0?ParseInstallerType(result.Text):null;
        }
        static string ParseInstallerType(string text){
            var match=System.Text.RegularExpressions.Regex.Match(text,
                @"(?im)^[ \t]*(?:Installer Type|Тип установщика|Тип установки|Тип пакета|Installertyp|Tipo de instalador|Type du programme d['’]installation|安装程序类型|安装器类型|安裝程式類型)[ \t\u00a0\u202f]*[:：][ \t]*([a-z0-9._+-]+(?:[ ]*\([a-z0-9._+-]+\))?)[ \t]*\r?$");
            return match.Success?match.Groups[1].Value:null;
        }
        static string InstallationKind(string type){
            switch((type??"").ToLowerInvariant()){
                case "inno":return L.S("Обычная установка","Standard installation","普通安装")+" · Inno Setup";
                case "nullsoft":return L.S("Обычная установка","Standard installation","普通安装")+" · NSIS";
                case "exe":case "msi":case "wix":case "burn":
                    return L.S("Обычная установка","Standard installation","普通安装")+" · "+type.ToUpperInvariant();
                case "portable":case "zip (portable)":return L.S("Переносимая программа","Portable app","便携应用")+" · "+type;
                case "msix":case "appx":return L.S("Пакет Windows","Windows package","Windows 软件包")+" · "+type.ToUpperInvariant();
                case "":return L.S("Не удалось определить тип установки","Installer type unavailable","无法确定安装类型");
                default:return L.S("Тип установки · ","Installer type · ","安装类型 · ")+type;
            }
        }
        bool PackageDetails(PackageShelf item,bool detailsOnly=false){
            string version=null;
            bool waiting=Packages.PendingRestart(item.Id);
            bool local=storeInventory!=null&&storeInventory.TryGetValue(item.Id,out version);
            bool selected=packageChoices.Contains(item.Id);
            bool canPick=!detailsOnly&&!item.PortableOnly&&!waiting&&!local&&storeRead==null&&!busy;
            var details=new Sheet(this,item.Name,item.Hint);
            var identity=V.Grid(44,-1);
            V.At(identity,CatalogLogo(item));
            string source=item.PortableOnly?"GitHub · jabrailkhalil/"+item.PortableKey:item.IsIde?"GitHub · jabrailkhalil/xynapse":
                item.Source+" · "+(item.Source=="Microsoft Store"?item.Id.Substring(8):item.Id);
            string label=L.S("Источник в каталоге","Catalog source","目录来源");
            var caption=V.Stack(V.Text(label,12,"Muted"),V.Text(source,14,"Ink",true));
            V.At(identity,caption,1);identity.Margin=V.M(4,12);
            details.Body.Children.Add(identity);
            if(local||waiting){
                string status=waiting?Packages.AwaitingRestart:storeFailed.Contains(item.Id)?
                    L.S("Есть в Windows · установка не подтверждена","Found in Windows · setup unconfirmed","Windows 已检测到，安装未确认"):L.T("Установлено");
                if(!waiting&&!String.IsNullOrWhiteSpace(version))status+=" · "+version;
                var state=V.Text(status,13,waiting||storeFailed.Contains(item.Id)?"Alert":"Good",true);
                state.Margin=V.M(0,10);details.Body.Children.Add(state);
            }
            details.Body.Children.Add(V.Rule());
            var kind=V.Text(L.S("Проверяем тип установки…","Checking installer type…","正在检查安装类型…"),14,"Ink",true);
            V.Name(kind,"catalog-installer",label);kind.Margin=V.M(11,7);details.Body.Children.Add(kind);
            details.Body.Children.Add(V.Text(local?
                L.S("Указан установщик из каталога. Эта копия могла быть установлена другим способом.",
                    "This is the installer in the catalog. Your copy may have come from a different source.",
                    "此处为目录中的安装程序。当前副本可能来自其他来源。"):
                StoreRelease.KeyOf(item.Id)!=null?
                PortableRelease.Text("Проверим размер и SHA-256 файла перед установкой.","The file size and SHA-256 are verified before installation.",
                    "安装前将检查文件大小和 SHA-256。","Vor der Installation werden Größe und SHA-256 geprüft.",
                    "La taille et le SHA-256 seront vérifiés avant l’installation.","Se comprobarán el tamaño y el SHA-256 antes de instalar."):
                item.Source=="Microsoft Store"?
                L.S("WinGet установит приложение из Microsoft Store. Для некоторых приложений нужен вход в магазин.",
                    "WinGet installs this app from Microsoft Store. Some apps require you to sign in to the store.",
                    "WinGet 将从 Microsoft Store 安装此应用。部分应用需要登录商店。"):
                L.S("Обычный установщик может менять реестр. Для portable WinGet тоже может создать запись удаления, а само приложение — сохранить настройки.",
                    "An installer can change the registry. Even for a portable app, WinGet may register an uninstall entry and the app may save settings.",
                    "安装程序可能更改注册表。即使是便携版，WinGet 也可能创建卸载项，应用也可能保存设置。"),13,"Muted"));
            bool portable=false;
            Action<StoreRelease> bind=null;
            StoreRelease exact=null;
            if(item.PortableKey!=null&&!busy&&!waiting&&PortableRelease.Find(item.PortableKey)==null){
                details.Body.Children.Add(V.Rule());
                bind=PortableChoice(details,item,()=>portable=true);
            }
            details.ActionButton(L.T("Закрыть"),false,!canPick).IsCancel=true;
            if(canPick){
                string edit=selected?L.S("Убрать из списка","Remove from selection","取消选择"):L.S("Выбрать для установки","Select for installation","选择安装");
                V.Name(details.ActionButton(edit,true,true),"catalog-choose",edit);
            }
            using(var query=new CancellationTokenSource()){
                var token=query.Token;
                if(StoreRelease.KeyOf(item.Id)!=null)
                    CheckCatalogReleases(details,new Dictionary<string,TextBlock>{{item.Id,kind}},null,r=>{exact=r;if(bind!=null)bind(r);});
                else details.Loaded+=async(s,e)=>{
                    string type=null;try{type=await Task.Run(()=>PackageType(item.Id,token));}catch(Exception){}
                    if(details.IsVisible)kind.Text=item.Source=="Microsoft Store"?item.Source:item.PortableKey!=null?"EXE · x64":InstallationKind(type);
                };
                bool accepted;
                try{accepted=details.ShowDialog()==true;}finally{query.Cancel();}
                if(portable){TransferPortable(item.PortableKey,false,exact);return false;}
                if(!accepted||!canPick)return false;
            }
            if(selected)packageChoices.Remove(item.Id);else packageChoices.Add(item.Id);
            return true;
        }
        void InstallSelected(PackageShelf[] items){
            if(items.Length==0||busy)return;
            items=items.Select(p=>PackageShelf.ById(p.Id)).Where(p=>p!=null&&!p.Included&&!Packages.PendingRestart(p.Id)).Distinct().ToArray();
            if(items.Length==0)return;
            string title=L.T("Установить")+" · "+items.Length;
            bool portable=false;
            var preview=PackagePreview(items,title,()=>portable=true);
            var selected=(Dictionary<string,StoreRelease>)preview.Tag;
            if(preview.ShowDialog()!=true){
                if(portable)TransferPortable(items[0].PortableKey,false,selected[items[0].Id]);
                return;
            }
            RunAction(title,()=>RunCatalogInstall(items,selected));
        }
        Sheet PackagePreview(PackageShelf[] items,string title,Action choosePortable){
            bool winget=items.Any(p=>!p.Ours);
            string about=winget?L.S("WinGet установит выбранные пакеты с принятием условий источников и приложений. Уже установленные версии будут пропущены.",
                "WinGet will accept the source and app agreements and skip installed packages.","WinGet 将接受源和应用许可协议并跳过已安装的软件。"):"";
            bool onePortable=items.Length==1&&items[0].PortableKey!=null;
            var preview=new Sheet(this,onePortable?items[0].Name:title,about,!onePortable);
            if(!onePortable&&items.Any(p=>!p.Id.StartsWith("msstore:")&&p.Id!=PackageShelf.Beam)){
                var tip=V.Text(L.S("Для распознанных программ сравним реестр до и после установки. При удалении предложим очистить подтверждённые остатки с резервной копией.",
                    "For recognized apps we compare registry entries before and after setup. During uninstall you can back up and remove verified leftovers.",
                    "将对比受支持应用安装前后的注册表项。卸载时可备份并清理已验证的残留。"),13,"Muted");
                tip.Margin=V.M(0,10);preview.Body.Children.Add(tip);
            }
            var pending=new Dictionary<string,TextBlock>();
            foreach(var item in items){
                bool github=StoreRelease.KeyOf(item.Id)!=null;
                var source=V.Text(github?"GitHub · "+L.T("Проверяем…"):item.Id,12,"Muted");
                if(github)pending.Add(item.Id,source);
                var row=V.Grid(43,-1);row.Margin=V.M(5,5);V.At(row,CatalogLogo(item));
                V.At(row,V.Stack(V.Text(onePortable?L.S("Обычная установка","Standard installation","普通安装"):item.Name,14,"Ink",true),source),1);preview.Body.Children.Add(row);
            }
            Action<StoreRelease> bind=null;
            if(onePortable){
                preview.Body.Children.Add(V.Rule());
                bind=PortableChoice(preview,items[0],choosePortable);
            }
            preview.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            var confirm=preview.ActionButton(L.T("Установить"),true,true);
            V.Name(confirm,"catalog-confirm",title);
            CheckCatalogReleases(preview,pending,confirm,bind);
            return preview;
        }
        async Task<Outcome> RunCatalogInstall(PackageShelf[] items,Dictionary<string,StoreRelease> selected){
            using(var cancel=new CancellationTokenSource()){
                var report=new List<string>();int bad=0,existing=0,waiting=0;
                var show=PackageProgress(cancel,items.Length,false);
                foreach(var item in items){
                    if(cancel.IsCancellationRequested)break;
                    show(report.Count,item.Name,item.Name+" · "+item.Id);
                    try{
                        string status=await Task.Run(()=>{
                            cancel.Token.ThrowIfCancellationRequested();
                            if(item.Included)return L.T("Уже установлено");
                            StoreRelease release;selected.TryGetValue(item.Id,out release);
                            if(item.Direct!=null)return InstallCatalogProduct(item.Direct,cancel.Token,release);
                            if(item.Id==PackageShelf.Light){
                                if(PackageShelf.FindLight()!=null)return L.T("Уже установлено");
                                cancel.Token.ThrowIfCancellationRequested();
                                PackageShelf.InstallEdition(item.Id,cancel.Token,release);return L.T("Готово");
                            }
                            if(item.Id==PackageShelf.Ide){
                                if(PackageShelf.FindIde()!=null)return L.T("Уже установлено");
                                cancel.Token.ThrowIfCancellationRequested();
                                PackageShelf.InstallEdition(item.Id,cancel.Token,release);return L.T("Готово");
                            }
                            string raw=Packages.NamedPackage(item.Id,cancel.Token);
                            if(Packages.PendingRestart(item.Id))return Packages.AwaitingRestart;
                            if(raw.StartsWith(L.T("Уже установлено: "),StringComparison.Ordinal))return L.T("Уже установлено");
                            return L.T("Готово");
                        });
                        if(status==L.T("Уже установлено"))existing++;
                        if(status==Packages.AwaitingRestart)waiting++;
                        else storeConfirmed.Add(item.Id);
                        report.Add(item.Name+"   ·   "+status);packageChoices.Remove(item.Id);
                    }catch(Exception ex){
                        if(ex is OperationCanceledException&&cancel.IsCancellationRequested)break;
                        storeFailed.Add(item.Id);
                        bad++;report.Add(item.Name+"   ·   "+ex.GetBaseException().Message);
                    }
                }
                int done=report.Count;
                string summary=L.T("Установлено")+" · "+(done-bad-existing-waiting)+
                    (existing>0?"   "+L.T("Уже установлено")+" · "+existing:"")+
                    (bad>0?"   "+L.S("Ошибок","Failed","失败")+" · "+bad:"");
                if(done<items.Length){
                    string skipped=L.S("Не запущено","Not started","未启动")+" · "+(items.Length-done);
                    summary+="   "+skipped;
                    report.AddRange(items.Skip(done).Select(x=>x.Name+"   ·   "+L.S("Не запущено","Not started","未启动")));
                }
                if(waiting>0)summary+="   "+Packages.AwaitingRestart+" · "+waiting;
                storeProofAge.Restart();
                show(done,null,summary);
                installed=null;availableUpdates=null;
                return new Outcome(summary+"\r\n"+String.Join("\r\n",report),summary,true,items.Length>8){Partial=bad>0||done<items.Length};
            }
        }
    }
}
