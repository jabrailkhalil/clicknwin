using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        int programSection;
        Border purchaseBar;
        void ProgramTabs(){
            Heading(L.T("Программы"),null);
            var tabs=V.Grid(-1,-1,-1);
            var labels=new[]{L.S("Подборка","Featured","精选"),PackageShelf.Title,L.S("Обновления","Updates","应用更新")};
            var ids=new[]{"featured","library","updates"};
            var glyphs=new[]{"\uE734","\uE719","\uE895"};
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
                if(active)tab.SetResourceReference(Control.BackgroundProperty,"Selected");
                V.At(tabs,tab,i);
            }
            var strip=V.Box(tabs,"Card",10,3);strip.Margin=V.M(0,12);shelf.Children.Add(strip);
        }
        string shelfQuery="",shelfGroup;
        readonly HashSet<string> packageChoices=new HashSet<string>();
        FrameworkElement XynapseRow(double inset,bool compact){
            string exe=PackageShelf.FindIde();
            var row=V.Grid(compact?36:43,-1,108,36);row.Margin=new Thickness(inset,9,7,9);
            var art=PackageArt.Logo(PackageShelf.Ide,PackageShelf.Ide);art.HorizontalAlignment=HorizontalAlignment.Left;V.At(row,art);
            string desc=L.S("Среда разработки с ИИ · открытый код","Open-source IDE with AI assistance","开源 AI 开发环境");
            var label=V.Stack(OneLine("Xynapse",14,"Ink",true),OneLine(desc,12,"Muted"));label.ToolTip=desc;V.At(row,label,1);
            var action=V.Btn(exe==null?L.T("Установить"):L.T("Открыть"),()=>{
                if(exe==null)InstallSelected(new[]{PackageShelf.All[0]});
                else try{Platform.EnsureNormal(exe);Platform.Open(exe);}catch(Exception ex){Error("Xynapse",ex);}
            });
            action.Padding=new Thickness(5,4,5,4);action.Height=32;
            V.Name(action,"tray-xynapse","Xynapse · "+action.Content);V.At(row,action,2);
            V.At(row,V.IconButton("\uE946",L.S("О проекте Xynapse","About Xynapse","关于 Xynapse"),()=>Platform.Open("https://github.com/jabrailkhalil/xynapse")),3);
            return row;
        }
        void PackageBrowser(){
            var head=V.Grid(-1,0);head.Margin=V.M(0,10);shelf.Children.Add(head);
            string prompt=L.S("Поиск по каталогу","Search catalog","搜索目录");
            var input=new TextBox{Text=shelfQuery,ToolTip=prompt,Height=36,Padding=new Thickness(34,4,36,4)};
            V.Name(input,"catalog-query",prompt);
            var hint=OneLine(prompt,13,"Muted");hint.Margin=new Thickness(35,0,5,0);hint.IsHitTestVisible=false;
            var field=new Grid();field.Children.Add(input);field.Children.Add(hint);V.At(head,field);
            var lens=V.Icon("\uE721",15);lens.Margin=new Thickness(11,0,0,0);lens.HorizontalAlignment=HorizontalAlignment.Left;lens.IsHitTestVisible=false;field.Children.Add(lens);
            var reset=V.IconButton("\uE711",L.S("Очистить поиск","Clear search","清除搜索"),()=>{input.Clear();input.Focus();});
            reset.HorizontalAlignment=HorizontalAlignment.Right;reset.Height=30;reset.Width=30;reset.Margin=new Thickness(3,0,3,0);field.Children.Add(reset);
            Button group=null;
            Action draw=null;
            var category=OneLine("",13);category.Margin=new Thickness(6,0,7,0);
            var groupContent=V.Grid(-1,19);V.At(groupContent,category);V.At(groupContent,V.Icon("\uE70D",11),1);
            group=V.Flat(groupContent,()=>{
                var menu=SpaceView.Menu(group);int i=0;
                foreach(string key in new string[]{null}.Concat(PackageShelf.All.Select(p=>p.Group).Distinct().OrderBy(PackageShelf.GroupName))){
                    string id=key;
                    SpaceView.Command(menu,"catalog-group-"+(i++),PackageShelf.GroupName(id),()=>{shelfGroup=id;draw();});
                }
                menu.IsOpen=true;
            },PackageShelf.GroupName(null));
            group.SetResourceReference(Control.BackgroundProperty,"Button");
            group.Width=182;group.Height=36;group.Padding=new Thickness(6,0,7,0);
            group.Margin=new Thickness(10,0,0,0);V.At(head,group,1);
            var install=V.Btn("",()=>InstallSelected(PackageShelf.All.Where(p=>packageChoices.Contains(p.Id)).ToArray()),true);
            V.Name(install,"catalog-install",L.T("Установить"));
            var bar=V.Grid(-1,0,0);bar.Margin=new Thickness(14,8,9,8);purchaseBar.Child=V.Box(bar);
            V.At(bar,install,2);
            var selection=OneLine("",13,"Ink",true);V.At(bar,selection);
            var clear=V.Flat(V.Text(L.S("Снять выбор","Clear selection","清空选择"),13,"Muted"),()=>{packageChoices.Clear();draw();},L.T("Снять выбор"));
            clear.Padding=new Thickness(9,3,9,3);clear.Margin=new Thickness(4,0,7,0);V.At(bar,clear,1);
            Action update=()=>{
                selection.Text=L.T("Выбрано · ")+packageChoices.Count;
                install.Content=L.T("Установить");install.IsEnabled=packageChoices.Count>0;
                purchaseBar.Visibility=packageChoices.Count>0?Visibility.Visible:Visibility.Collapsed;
            };
            draw=()=>{
                body.Children.Clear();scroll.ScrollToTop();shelfQuery=input.Text;
                hint.Visibility=shelfQuery.Length==0?Visibility.Visible:Visibility.Collapsed;
                reset.Visibility=shelfQuery.Length==0?Visibility.Collapsed:Visibility.Visible;
                category.Text=PackageShelf.GroupName(shelfGroup);group.ToolTip=category.Text;V.Name(group,"catalog-group",category.Text);
                var matches=PackageShelf.Filter(shelfQuery,shelfGroup)
                    .OrderBy(p=>p.Name.TrimStart('.'),StringComparer.CurrentCultureIgnoreCase).ToArray();
                hint.Text=prompt+"  ·  "+matches.Length;
                update();
                if(matches.Length==0){body.Children.Add(V.Text(L.S("Измените запрос или категорию.","Change the query or category.","请更改查询或类别。"),14,"Muted"));return;}
                var stack=new StackPanel();body.Children.Add(V.Box(stack));int limit=0;
                Action more=null;var next=V.Btn(L.S("Показать ещё","Show more","显示更多"),()=>more());
                next.Margin=V.M(10,0);body.Children.Add(next);
                more=()=>{
                    foreach(var item in matches.Skip(limit).Take(32)){
                        if(limit++!=0)stack.Children.Add(V.Rule());
                        var box=Choice("",packageChoices.Contains(item.Id));V.Name(box,"package-"+item.Id,item.Name);
                        string src=item.Id==PackageShelf.Ide?"GitHub · Windows x64":item.Id.StartsWith("msstore:")?"Microsoft Store":"WinGet";
                        var note=OneLine(PackageShelf.GroupName(item.Group)+"   ·   "+src,12,"Muted");
                        var text=V.Stack(OneLine(item.Name,14,"Ink",true),note);
                        if(item.Hint!=null)text.Children.Insert(1,V.Text(item.Hint,12,"Muted"));
                        var row=V.Grid(43,-1);row.Margin=new Thickness(4,0,0,0);
                        V.At(row,PackageArt.Logo(item.Id,item.Name));V.At(row,text,1);
                        box.HorizontalContentAlignment=HorizontalAlignment.Stretch;box.Content=row;box.ToolTip=item.Name+"\n"+item.Id;
                        var line=V.Grid(-1,38);line.Margin=new Thickness(14,0,9,0);
                        box.Margin=new Thickness(0,9,5,9);V.At(line,box);
                        var info=V.IconButton("\uE946",L.S("Источник и тип установки","Source and installer type","来源和安装类型"),()=>PackageDetails(item));
                        V.Name(info,"package-info-"+item.Id,item.Name+" · "+info.ToolTip);V.At(line,info,1);stack.Children.Add(line);
                        V.OnCheck(box,()=>{if(Marked(box))packageChoices.Add(item.Id);else packageChoices.Remove(item.Id);update();});
                    }
                    next.Visibility=matches.Length>limit?Visibility.Visible:Visibility.Collapsed;
                };more();
            };
            input.TextChanged+=(s,e)=>draw();draw();
        }
        static string PackageType(string id){
            if(id==PackageShelf.Ide)return "EXE · x64";
            if(id.StartsWith("msstore:"))return "Microsoft Store";
            var result=Packages.RunWinget(Packages.WinGetPath(),"show --exact --source winget --disable-interactivity --id "+id);
            if(result.Code!=0)return null;
            var match=System.Text.RegularExpressions.Regex.Match(result.Text,
                @"(?im)^[ \t]*(?:Installer Type|Тип установщика|Тип установки|Тип пакета|安装程序类型|安装器类型|安裝程式類型)[ \t]*[:：][ \t]*([a-z0-9._+-]+(?:[ ]*\([a-z0-9._+-]+\))?)[ \t]*\r?$");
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
        void PackageDetails(PackageShelf item){
            string source=item.Id==PackageShelf.Ide?"GitHub · jabrailkhalil/xynapse":item.Id.StartsWith("msstore:")?item.Id:"WinGet · "+item.Id;
            var details=new Sheet(this,item.Name,source);
            var kind=V.Text(L.S("Проверяем тип установки…","Checking installer type…","正在检查安装类型…"),14,"Ink",true);
            kind.Margin=V.M(4,8);details.Body.Children.Add(kind);
            details.Body.Children.Add(V.Text(L.S("Обычный установщик может менять реестр. Для portable WinGet тоже может создать запись удаления, а само приложение — сохранить настройки.",
                "An installer can change the registry. Even for a portable app, WinGet may register an uninstall entry and the app may save settings.",
                "安装程序可能更改注册表。即使是便携版，WinGet 也可能创建卸载项，应用也可能保存设置。"),13,"Muted"));
            details.ActionButton(L.T("Закрыть"),false,false).IsCancel=true;
            details.Loaded+=async(s,e)=>{
                string type=null;try{type=await Task.Run(()=>PackageType(item.Id));}catch(Exception){}
                if(!details.IsVisible)return;
                kind.Text=InstallationKind(type);
            };
            details.ShowDialog();
        }
        void InstallSelected(PackageShelf[] items){
            if(items.Length==0||busy)return;
            string title=L.T("Установить")+" · "+items.Length;
            bool winget=items.Any(p=>p.Id!=PackageShelf.Ide);
            string about=winget?L.S("WinGet установит выбранные пакеты с принятием условий источников и приложений. Уже установленные версии будут пропущены.",
                "WinGet will accept the source and app agreements and skip installed packages.","WinGet 将接受源和应用许可协议并跳过已安装的软件。"):"";
            var preview=new Sheet(this,title,about,true);
            if(items.Any(p=>!p.Id.StartsWith("msstore:"))){
                var tip=V.Text(L.S("Для распознанных программ сравним реестр до и после установки. При удалении предложим очистить подтверждённые остатки с резервной копией.",
                    "For recognized apps we compare registry entries before and after setup. During uninstall you can back up and remove verified leftovers.",
                    "将对比受支持应用安装前后的注册表项。卸载时可备份并清理已验证的残留。"),13,"Muted");
                tip.Margin=V.M(0,10);preview.Body.Children.Add(tip);
            }
            foreach(var item in items){
                string source=item.Id==PackageShelf.Ide?"GitHub · jabrailkhalil/xynapse · 1.108.1 · x64 · 209 MB":item.Id;
                var row=V.Grid(43,-1);row.Margin=V.M(5,5);V.At(row,PackageArt.Logo(item.Id,item.Name));
                V.At(row,V.Stack(V.Text(item.Name,14,"Ink",true),V.Text(source,12,"Muted")),1);preview.Body.Children.Add(row);
            }
            preview.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            preview.ActionButton(L.T("Установить"),true,true);
            if(preview.ShowDialog()!=true)return;
            RunAction(title,async()=>{
                var report=new List<string>();int bad=0;
                foreach(var item in items){
                    SetStatus((report.Count+1)+" / "+items.Length+"   ·   "+item.Name);
                    try{
                        string status=await Task.Run(()=>{
                            if(item.Id==PackageShelf.Ide){
                                if(PackageShelf.FindIde()!=null)return L.T("Уже установлено");
                                PackageShelf.InstallIde();return L.T("Готово");
                            }
                            string raw=Packages.NamedPackage(item.Id);
                            if(raw.StartsWith(L.T("Уже установлено: "),StringComparison.Ordinal))return L.T("Уже установлено");
                            return raw.Contains(L.T("Требуется перезагрузка."))?L.T("Требуется перезагрузка."):L.T("Готово");
                        });
                        report.Add(item.Name+"   ·   "+status);packageChoices.Remove(item.Id);
                    }catch(Exception ex){bad++;report.Add(item.Name+"   ·   "+ex.GetBaseException().Message);}
                }
                installed=null;return new Outcome(String.Join("\r\n",report),(items.Length-bad)+" / "+items.Length,true,true){Partial=bad>0};
            });
        }
    }
}
