using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Clicknwin {
    internal partial class Shell {
        Action loadMoreStore;
        bool storeDescending;
        int visibleStoreRows,storeBulkCount;
        double? storeRestoreOffset;
        // A refresh replaces the list and may hide its footer. Only follow a
        // keyboard selection in the catalog, never a mouse click or a dialog.
        string CatalogFocusId(){
            var target=Keyboard.FocusedElement as FrameworkElement;
            if(storeSearch==null||!KeyboardInteraction||target==null||
               !(body.IsKeyboardFocusWithin||shelf.IsKeyboardFocusWithin||purchaseBar.IsKeyboardFocusWithin))return null;
            return AutomationProperties.GetAutomationId(target);
        }
        static FrameworkElement CatalogControl(DependencyObject root,string id){
            var item=root as FrameworkElement;
            if(item!=null&&AutomationProperties.GetAutomationId(item)==id)return item;
            foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){
                var match=CatalogControl(child,id);
                if(match!=null)return match;
            }
            return null;
        }
        void RestoreCatalogControl(string id,FrameworkElement fallback=null){
            if(String.IsNullOrEmpty(id)||storeSearch==null)return;
            FrameworkElement next=CatalogControl(shelf,id)??CatalogControl(body,id);
            if(id=="catalog-choose-favorites"&&(next==null||!next.IsEnabled)&&purchaseBar.Visibility==Visibility.Visible)
                next=CatalogControl(purchaseBar,"catalog-review");
            else if(next==null&&purchaseBar.Visibility==Visibility.Visible)
                next=CatalogControl(purchaseBar,id);
            RestoreStoreFocus(next!=null&&next.IsEnabled&&next.Visibility==Visibility.Visible?next:(fallback??storeSearch));
        }
        void PackageBrowser(int restoredRows,double restoredOffset){
            LoadFavorites();
            if(storeAge.Elapsed.TotalSeconds>=30)ForgetStoreInventory();
            Action draw=null,update=null,refineBulk=null;
            int keepRows=restoredRows;
            // Inventory filters are empty until Windows returns its snapshot.
            // Keep the original depth across that transient state, including F5.
            bool deferRestore=restoredRows>0&&storeInventory==null&&
                (storeFilter==StoreFilter.Available||storeFilter==StoreFilter.Installed||storeFilter==StoreFilter.Favorites);
            var priorFilter=storeFilter;
            string priorQuery=shelfQuery,priorGroup=shelfGroup;
            bool priorSort=storeDescending;
            var head=V.Grid(-1,0);head.Margin=V.M(0,7);shelf.Children.Add(head);
            string prompt=L.S("Поиск по каталогу","Search catalog","搜索目录");
            var input=storeSearch=new TextBox{Text=shelfQuery,MaxLength=256,ToolTip=prompt+"  ·  Ctrl+F",Height=36,Padding=new Thickness(34,4,73,4)};
            V.Name(input,"catalog-query",prompt);
            var hint=OneLine(prompt,13,"Muted");hint.Margin=new Thickness(35,0,52,0);hint.IsHitTestVisible=false;
            var field=new Grid();field.Children.Add(input);field.Children.Add(hint);V.At(head,field);
            var count=OneLine("",12,"Muted");count.IsHitTestVisible=false;count.HorizontalAlignment=HorizontalAlignment.Right;field.Children.Add(count);
            input.GotKeyboardFocus+=(s,e)=>hint.Visibility=Visibility.Collapsed;
            input.LostKeyboardFocus+=(s,e)=>hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            input.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&input.Text.Length!=0){input.Clear();e.Handled=true;}};
            var lens=V.Icon("\uE721",15);lens.Margin=new Thickness(11,0,0,0);lens.HorizontalAlignment=HorizontalAlignment.Left;lens.IsHitTestVisible=false;field.Children.Add(lens);
            var reset=V.IconButton("\uE711",L.S("Очистить поиск","Clear search","清除搜索"),()=>{input.Clear();input.Focus();});
            V.Name(reset,"catalog-clear-query",reset.ToolTip.ToString());
            reset.HorizontalAlignment=HorizontalAlignment.Right;reset.Height=30;reset.Width=30;reset.Margin=new Thickness(3,0,3,0);field.Children.Add(reset);
            Button group=null;
            var category=OneLine("",13);category.Margin=new Thickness(6,0,7,0);
            var expand=V.Icon("\uE70D",11);
            var groupContent=V.Grid(-1,19);V.At(groupContent,category);V.At(groupContent,expand,1);
            // Part of the existing scrollable page. No Popup, extra scroll
            // viewer or screen-coordinate positioning at mixed monitor scales.
            bool expanded=false;double savedOffset=0;
            var categories=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
            var inline=V.Box(categories,"Card",10,6);inline.Margin=V.M(0,10);
            V.Name(inline,"catalog-categories",PackageShelf.GroupName(null));
            inline.SizeChanged+=(s,e)=>categories.Columns=e.NewSize.Width<466?2:e.NewSize.Width<646?3:4;
            Action<bool> toggle=show=>{
                if(show==expanded)return;
                expanded=show;expand.Text=show?"\uE70E":"\uE70D";
                inline.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                if(show){savedOffset=scroll.VerticalOffset;scroll.ScrollToTop();}
                else scroll.ScrollToVerticalOffset(savedOffset);
                StoreSelection(group,show||shelfGroup!=null);
            };
            group=V.Flat(groupContent,()=>toggle(!expanded),PackageShelf.GroupName(null));
            StoreMouseRelease(group);
            KeyEventHandler cancelGroups=(sender,e)=>{
                if(e.Key!=Key.Escape||!expanded)return;
                toggle(false);group.Focus();e.Handled=true;
            };
            group.PreviewKeyDown+=cancelGroups;inline.PreviewKeyDown+=cancelGroups;
            group.PreviewKeyDown+=(s,e)=>{
                if(e.Key!=Key.Down)return;
                toggle(true);categories.Children.Cast<Button>().First(b=>(string)b.Tag==shelfGroup).Focus();e.Handled=true;
            };
            input.GotKeyboardFocus+=(s,e)=>toggle(false);
            int groupIndex=0;
            foreach(string key in new string[]{null}.Concat(PackageShelf.All.Select(p=>p.Group).Distinct().OrderBy(g=>g==PackageShelf.Author?0:1).ThenBy(PackageShelf.GroupName))){
                string id=key,title=PackageShelf.GroupName(key);
                var name=OneLine(title,13);name.HorizontalAlignment=HorizontalAlignment.Left;
                var pick=V.Flat(name,()=>{
                    bool changed=shelfGroup!=id;
                    toggle(false);shelfGroup=id;
                    if(changed)draw();
                    if(KeyboardInteraction)group.Focus();
                },title);
                pick.ToolTip=title;pick.Height=32;pick.Tag=id;
                pick.Padding=new Thickness(9,2,9,2);pick.Margin=new Thickness(2);
                pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                V.Name(pick,"catalog-group-"+(groupIndex++),title);
                StoreMouseRelease(pick);categories.Children.Add(pick);
            }
            group.SetResourceReference(Control.BackgroundProperty,"Button");
            group.Width=180;group.Height=36;group.Padding=new Thickness(6,0,7,0);
            group.Margin=new Thickness(10,0,0,0);V.At(head,group,1);

            var facets=V.Grid(0,0,0,0,-1,0,47);facets.Margin=V.M(0,8);shelf.Children.Add(facets);
            var filters=new List<Button>();
            var filterNames=new List<TextBlock>();
            foreach(StoreFilter scope in Enum.GetValues(typeof(StoreFilter))){
                StoreFilter target=scope;
                var text=OneLine(FilterTitle(scope),13);
                var button=V.Flat(text,()=>{if(storeFilter!=target){storeFilter=target;draw();}},text.Text);
                button.Padding=new Thickness(10,3,10,3);button.Margin=new Thickness(0,0,4,0);button.Height=30;
                button.ToolTip=FilterTitle(scope);
                if(scope==StoreFilter.Available||scope==StoreFilter.Installed)
                    button.ToolTip=L.S("По данным Windows. Переносимые программы могут не определиться. Для повторной проверки нажмите F5.",
                        "Based on Windows records. Portable apps may not be detected. Press F5 to refresh.",
                        "根据 Windows 记录判断，可能无法识别便携版应用。按 F5 刷新。");
                V.Name(button,"catalog-view-"+scope.ToString().ToLowerInvariant(),FilterTitle(scope));
                StoreMouseRelease(button);
                filters.Add(button);filterNames.Add(text);V.At(facets,button,(int)scope);
            }
            var ours=OneLine(PackageShelf.Author,12,"Muted",true);
            var author=V.Flat(ours,()=>{shelfGroup=shelfGroup==PackageShelf.Author?null:PackageShelf.Author;draw();},PackageShelf.Author);
            author.Height=30;author.ToolTip=PackageShelf.Author;StoreMouseRelease(author);
            V.Name(author,"catalog-author",PackageShelf.Author);V.At(facets,author,5);
            var order=OneLine("",12,"Muted",true);order.HorizontalAlignment=HorizontalAlignment.Center;
            var sort=V.Flat(order,()=>{storeDescending=!storeDescending;draw();},StoreTitle);
            StoreMouseRelease(sort);
            sort.Height=30;V.At(facets,sort,6);
            // Keep the text labels legible at the minimum window width, even in
            // languages with longer nouns. Only the inter-label padding contracts.
            facets.SizeChanged+=(s,e)=>{
                double pad=e.NewSize.Width<570?5:9;
                foreach(var f in filters)f.Padding=new Thickness(pad,3,pad,3);
                author.Padding=new Thickness(pad,3,pad,3);
                author.Visibility=e.NewSize.Width<filters.Sum(f=>f.DesiredSize.Width)+154?Visibility.Collapsed:Visibility.Visible;
            };
            var issue=V.Text("",12,"Alert");issue.Margin=V.M(0,9);shelf.Children.Add(issue);
            var install=V.Btn("",()=>InstallSelected(PackageShelf.All.Where(p=>packageChoices.Contains(p.Id)).ToArray()),true);
            var bar=V.Grid(-1,0,0);bar.Margin=new Thickness(12,8,9,8);purchaseBar.Child=V.Box(bar);
            V.At(bar,install,2);
            var selection=OneLine("",13,"Ink",true);
            var basket=V.Grid(24,-1);
            V.At(basket,V.Icon("\uE7BF",15,"Accent"));V.At(basket,selection,1);
            var review=V.Flat(basket,()=>{if(EditStoreChoices())refreshStore();},StoreTitle);
            review.Padding=new Thickness(5,0,5,0);V.At(bar,review);
            var clear=V.Flat(V.Text(L.S("Снять выбор","Clear selection","清空选择"),13,"Muted"),()=>{packageChoices.Clear();refreshStore();},L.T("Снять выбор"));
            V.Name(clear,"catalog-reset",L.T("Снять выбор"));
            clear.Padding=new Thickness(9,3,9,3);clear.Margin=new Thickness(4,0,7,0);V.At(bar,clear,1);
            var shown=new HashSet<string>();
            update=()=>{
                var picked=PackageShelf.All.Where(p=>packageChoices.Contains(p.Id)).ToList();
                var outside=picked.Where(p=>!shown.Contains(p.Id)).ToList();
                selection.Text=outside.Count==0?String.Join(", ",picked.Select(p=>p.Name)):
                    L.S("Вне фильтра","Outside this filter","筛选范围外")+" · "+outside.Count;
                string label=L.S("Изменить выбор","Edit selection","编辑所选应用");
                review.ToolTip=label+"\n"+String.Join("\n",(outside.Count>0?outside:picked).Take(9).Select(p=>p.Name));
                V.Name(review,"catalog-review",label);V.Name(selection,"catalog-selection",selection.Text);
                string text=L.T("Установить")+" · "+picked.Count;
                install.Content=text;V.Name(install,"catalog-install",text);install.IsEnabled=picked.Count>0&&storeRead==null;
                purchaseBar.Visibility=picked.Count>0?Visibility.Visible:Visibility.Collapsed;
                if(refineBulk!=null)refineBulk();
            };
            var stars=new List<Button>();
            DispatcherOperation pending=null;
            draw=()=>{
                if(input!=storeSearch)return;
                if(pending!=null){pending.Abort();pending=null;}
                stars.Clear();body.Children.Clear();loadMoreStore=null;refreshLaunchButtons=null;visibleStoreRows=0;
                if(storeFilter!=priorFilter||priorQuery!=shelfQuery||priorGroup!=shelfGroup||priorSort!=storeDescending)deferRestore=false;
                int priorCount=deferRestore?storeBulkCount:0;
                storeBulkCount=0;refineBulk=null;
                int firstPage=Math.Max(32,keepRows);keepRows=0;
                if(deferRestore&&storeRead!=null){
                    storeRestoreOffset=restoredOffset;visibleStoreRows=restoredRows;
                }else storeRestoreOffset=null;
                if(firstPage<=32)scroll.ScrollToTop();
                hint.Visibility=shelfQuery.Length==0&&!input.IsKeyboardFocusWithin?Visibility.Visible:Visibility.Collapsed;
                reset.Visibility=shelfQuery.Length==0?Visibility.Collapsed:Visibility.Visible;
                category.Text=PackageShelf.GroupName(shelfGroup);group.ToolTip=category.Text;V.Name(group,"catalog-group",category.Text);
                StoreSelection(group,expanded||shelfGroup!=null);
                foreach(Button choice in categories.Children){
                    bool current=(string)choice.Tag==shelfGroup;
                    if(current)choice.SetResourceReference(Control.BackgroundProperty,"Selected");
                    else choice.Background=System.Windows.Media.Brushes.Transparent;
                    ((TextBlock)choice.Content).SetResourceReference(TextBlock.ForegroundProperty,current?"Accent":"Ink");
                    StoreSelection(choice,current);
                }
                inline.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
                body.Children.Add(inline);
                bool chosenAuthor=shelfGroup==PackageShelf.Author;
                ours.Text=PackageShelf.Author+(chosenAuthor?"  ×":"");
                StoreSelection(author,chosenAuthor);
                if(chosenAuthor)author.SetResourceReference(Control.BackgroundProperty,"Selected");
                else author.Background=System.Windows.Media.Brushes.Transparent;
                ours.SetResourceReference(TextBlock.ForegroundProperty,chosenAuthor?"Accent":"Muted");
                storeSearch.ToolTip=prompt+"  ·  Ctrl+F";
                for(int i=0;i<filters.Count;i++){
                    bool active=(int)storeFilter==i;
                    StoreSelection(filters[i],active);
                    if(active)filters[i].SetResourceReference(Control.BackgroundProperty,"Selected");
                    else filters[i].Background=System.Windows.Media.Brushes.Transparent;
                    filterNames[i].SetResourceReference(TextBlock.ForegroundProperty,active?"Accent":"Muted");
                    filterNames[i].FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
                }
                order.Text=storeDescending?"Z–A":"A–Z";
                sort.ToolTip=storeDescending?L.S("Сортировать от А до Я","Sort A to Z","按名称升序"):L.S("Сортировать от Я до А","Sort Z to A","按名称降序");
                V.Name(sort,"catalog-sort",sort.ToolTip.ToString());
                issue.Text=String.Join("  ",new[]{
                    storeError==null?null:L.S("Не удалось проверить установленные программы. Нажмите F5.","Could not check installed apps. Press F5 to retry.","无法检查已安装应用。按 F5 重试。"),
                    storeStarsError==null?null:L.S("Не удалось загрузить избранное.","Could not read favorites.","无法读取收藏。")
                }.Where(x=>x!=null));
                issue.Visibility=issue.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
                var filtered=PackageShelf.Filter(shelfQuery,shelfGroup).Where(InStoreView);
                var ordered=filtered.OrderBy(p=>p.Name.TrimStart('.'),StringComparer.CurrentCultureIgnoreCase);
                var matches=(storeDescending?ordered.Reverse():ordered).ToArray();
                shown.Clear();foreach(var item in matches)shown.Add(item.Id);
                count.Text=matches.Length.ToString();count.Margin=new Thickness(0,0,shelfQuery.Length==0?13:37,0);
                V.Name(count,"catalog-count",category.Text+" · "+count.Text);
                update();
                if(matches.Length==0){
                    bool scanning=storeRead!=null&&(storeFilter==StoreFilter.Installed||storeFilter==StoreFilter.Available);
                    if(scanning){body.Children.Add(V.Text(L.T("Проверяем установленные программы…"),14,"Muted"));return;}
                    bool none=storeFilter==StoreFilter.Favorites&&storeStars.Count==0;
                    var empty=V.Stack(V.Icon(none?"\uE734":"\uE721",27,"Accent"));
                    var message=V.Text(none?L.S("Отметьте программы звёздочкой, чтобы собрать свой список.","Star apps to build your own list.","点击星号即可将应用收藏到自己的列表中。"):
                        L.S("Здесь пока нет совпадений.","No matching apps here.","没有匹配的应用。"),14);
                    message.TextAlignment=TextAlignment.Center;message.Margin=V.M(12,13);empty.Children.Add(message);
                    var show=V.Btn(L.S("Показать весь каталог","Show full catalog","显示全部应用"),()=>{
                        storeFilter=StoreFilter.All;shelfGroup=null;shelfQuery="";input.Clear();draw();input.Focus();
                    });
                    V.Name(show,"catalog-show-all",show.Content.ToString());
                    show.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(show);
                    empty.Margin=new Thickness(18,23,18,24);body.Children.Add(V.Box(empty));return;
                }
                if(storeFilter==StoreFilter.Favorites){
                    var choices=matches.Where(p=>!p.PortableOnly&&storeInventory!=null&&!storeInventory.ContainsKey(p.Id)&&!Packages.PendingRestart(p.Id)).ToList();
                    // Keep the action's height while a refresh is pending to prevent a layout jump.
                    storeBulkCount=storeInventory==null&&storeRead!=null?priorCount:choices.Count;
                    if(storeBulkCount>1){
                        var pick=V.Btn(L.S("Выбрать доступные","Select available apps","选择可安装的应用")+" · "+storeBulkCount,()=>{
                            foreach(var option in choices)packageChoices.Add(option.Id);
                            refreshStore();
                        });
                        pick.HorizontalAlignment=HorizontalAlignment.Left;pick.Margin=V.M(0,8);
                        V.Name(pick,"catalog-choose-favorites",pick.Content.ToString());
                        refineBulk=()=>pick.IsEnabled=choices.Any(p=>!packageChoices.Contains(p.Id));
                        refineBulk();body.Children.Add(pick);
                    }
                }
                var stack=new StackPanel();body.Children.Add(V.Box(stack));int limit=0;
                Action more=null;var next=V.Btn(L.S("Показать ещё","Show more","显示更多"),()=>more());
                V.Name(next,"catalog-more",next.Content.ToString());
                next.Margin=V.M(10,0);body.Children.Add(next);
                more=()=>{
                    if(input!=storeSearch||pending!=null)return;
                    foreach(var item in matches.Skip(limit).Take(limit==0?firstPage:32)){
                        if(limit++!=0)stack.Children.Add(V.Rule());
                        stack.Children.Add(StoreRow(item,update,stars));
                    }
                    visibleStoreRows=limit;
                    if(deferRestore&&limit>restoredRows){deferRestore=false;storeRestoreOffset=null;}
                    next.Visibility=matches.Length>limit?Visibility.Visible:Visibility.Collapsed;
                    loadMoreStore=matches.Length>limit?more:null;
                };
                more();
            };
            refreshStore=()=>{
                if(pending!=null)return;
                string target=CatalogFocusId();
                int starIndex=String.IsNullOrEmpty(target)?-1:stars.FindIndex(b=>b.IsKeyboardFocused);
                var offset=deferRestore?restoredOffset:scroll.VerticalOffset;
                // Honor deliberate scrolling during a slow refresh of Favorites.
                if(deferRestore&&storeFilter==StoreFilter.Favorites&&scroll.ScrollableHeight>0&&
                   Math.Abs(Math.Min(restoredOffset,scroll.ScrollableHeight)-scroll.VerticalOffset)>1)
                    offset=scroll.VerticalOffset;
                keepRows=deferRestore?Math.Max(restoredRows,visibleStoreRows):visibleStoreRows;deferRestore=false;
                draw();scroll.ScrollToVerticalOffset(offset);
                RestoreCatalogControl(target,starIndex>=0&&stars.Count!=0?stars[Math.Min(starIndex,stars.Count-1)]:null);
            };
            input.TextChanged+=(s,e)=>{
                toggle(false);shelfQuery=input.Text;
                hint.Visibility=Visibility.Collapsed;
                if(pending==null)pending=Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{pending=null;draw();}));
            };
            ReadStoreInventory();
            draw();
        }
        FrameworkElement StoreRow(PackageShelf item,Action update,List<Button> stars){
            string version=null;
            bool reboot=Packages.PendingRestart(item.Id);
            bool present=storeInventory!=null&&storeInventory.TryGetValue(item.Id,out version)||reboot||item.Included;
            bool conflict=present&&!reboot&&storeFailed.Contains(item.Id);
            string tone=!present?"Muted":reboot||conflict?"Alert":"Good";
            string source=item.IsIde||item.PortableOnly?"GitHub · Windows x64":item.Source;
            string detail=present?L.T("Установлено")+(String.IsNullOrWhiteSpace(version)?"":" · "+version):
                (item.Hint??PackageShelf.GroupName(item.Group))+(item.Ours?"":"   ·   "+source);
            if(reboot)detail=Packages.AwaitingRestart;
            else if(conflict)detail=L.S("Есть в Windows · установка не подтверждена","Found in Windows · setup unconfirmed","Windows 已检测到，安装未确认");
            var text=V.Stack(OneLine(item.Name,14,"Ink",true),OneLine(detail,12,tone));
            var row=V.Grid(43,-1);V.At(row,CatalogLogo(item));V.At(row,text,1);
            var line=V.Grid(-1,0,37,37);line.Margin=new Thickness(14,0,9,0);
            string full=item.Id==PackageShelf.Finder?"Search":item.Name+"\n"+(present?item.Hint+"\n":"")+detail+"\n"+(item.Ours?PackageShelf.Author+" · "+source:item.Id);
            if(present){
                var known=V.Grid(32,-1);known.Margin=new Thickness(0,9,5,9);
                var tick=V.Icon(reboot?"\uE823":conflict?"\uE7BA":"\uE73E",15,tone);tick.HorizontalAlignment=HorizontalAlignment.Left;tick.Margin=new Thickness(3,0,0,0);
                V.At(known,tick);V.At(known,row,1);known.ToolTip=full;
                V.Name(known,"package-installed-"+item.Id,item.Name+" · "+detail);V.At(line,known);
                FindIndex.Hit launch;
                if(!reboot&&!conflict){
                    Action available=()=>{
                        launch=null;
                        if(!item.Ours&&(storeLaunchers==null||!storeLaunchers.TryGetValue(item.Id,out launch)))return;
                        string label=item.Id==PackageShelf.Host?L.S("Обновления","Updates","应用更新"):L.T("Открыть");
                        string name=item.Ours?item.Name:launch.Name;
                        var open=V.Btn(label,()=>{if(item.Ours)OpenCatalogProduct(item);else OpenStoreApp(launch);});
                        open.Padding=new Thickness(10,4,10,4);open.MinWidth=84;open.Height=31;open.Margin=new Thickness(0,0,6,0);
                        open.ToolTip=name;V.Name(open,"store-open-"+item.Id,label+" · "+name);
                        V.At(line,open,1);
                    };
                    if(!item.Ours&&storeLaunchers==null)refreshLaunchButtons+=available;else available();
                }
            }else if(item.PortableOnly){
                // This ZIP needs an explicit destination outside the batch installer.
                row.Margin=new Thickness(32,9,5,9);row.ToolTip=full;V.At(line,row);
                var button=PortableButton(item);
                button.MinWidth=84;button.Height=31;button.Margin=new Thickness(0,0,6,0);
                button.IsEnabled=storeRead==null;V.At(line,button,1);
            }else{
                var box=Choice("",packageChoices.Contains(item.Id));V.Name(box,"package-"+item.Id,item.Name);
                row.Margin=new Thickness(4,0,0,0);
                box.HorizontalContentAlignment=HorizontalAlignment.Stretch;box.Content=row;box.ToolTip=full;
                box.Margin=new Thickness(0,9,5,9);V.At(line,box);
                V.OnCheck(box,()=>{if(Marked(box))packageChoices.Add(item.Id);else packageChoices.Remove(item.Id);update();});
            }
            Button star=null;Action paint=()=>{
                bool on=storeStars.Contains(item.Id);
                var symbol=(TextBlock)star.Content;
                symbol.Text=on?"\uE735":"\uE734";symbol.SetResourceReference(TextBlock.ForegroundProperty,on?"Accent":"Muted");
                string hint=on?L.S("Убрать из избранного","Remove from favorites","取消收藏"):L.S("В избранное","Add to favorites","添加到收藏");
                System.Windows.Automation.AutomationProperties.SetItemStatus(star,on?
                    L.S("В избранном","In favorites","已收藏"):L.S("Не в избранном","Not in favorites","未收藏"));
                star.ToolTip=hint;V.Name(star,"store-star-"+item.Id,hint+" · "+item.Name);
            };
            star=V.IconButton("\uE734",StarTitle,()=>{
                bool refresh;
                if(!ToggleFavorite(item,out refresh))return;
                if(!refresh&&storeFilter!=StoreFilter.Favorites){paint();return;}
                if(refreshStore==null)return;
                refreshStore();
            });
            StoreMouseRelease(star);
            stars.Add(star);paint();V.At(line,star,2);
            bool actions=item.Ours;
            Button info=null;
            info=V.IconButton(actions?"\uE712":"\uE946",actions?item.Name:L.S("Сведения о приложении","App details","应用详情"),()=>ProductMenu(item,info));
            if(actions)line.MouseRightButtonUp+=(s,e)=>{e.Handled=true;ProductMenu(item,info);};
            V.Name(info,"package-info-"+item.Id,item.Name+" · "+info.ToolTip);V.At(line,info,3);
            return line;
        }
        bool EditStoreChoices(){
            if(busy||packageChoices.Count==0)return false;
            var sheet=new Sheet(this,L.S("Изменить выбор","Edit selection","编辑所选应用"),
                L.S("Снимите отметки с программ, которые хотите убрать из списка.","Uncheck any apps you want to remove from the selection.","取消勾选就能把相应应用从列表中移除。"));
            var kept=new HashSet<string>(packageChoices,StringComparer.OrdinalIgnoreCase);
            foreach(var entry in PackageShelf.All.Where(p=>packageChoices.Contains(p.Id)).OrderBy(p=>p.Name)){
                var item=entry;
                var box=Choice(item.Name,true);V.Name(box,"keep-"+item.Id,item.Name);
                box.ToolTip=item.Id;
                V.OnCheck(box,()=>{if(Marked(box))kept.Add(item.Id);else kept.Remove(item.Id);});
                sheet.Body.Children.Add(box);
            }
            sheet.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            var save=sheet.ActionButton(L.T("Готово"),true,true);V.Name(save,"save-selection",L.T("Готово"));
            if(sheet.ShowDialog()!=true)return false;
            packageChoices.IntersectWith(kept);
            return true;
        }
    }
}
