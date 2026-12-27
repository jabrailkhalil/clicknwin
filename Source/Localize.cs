using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace Clicknwin {
    internal partial class Shell {
        Button LanguageButton(){
            string title=L.S("Язык интерфейса","Language","界面语言");
            Button b=null;
            b=V.IconButton("\uE774",title,()=>OpenLanguageMenu(b));
            V.Name(b,"language",title);
            b.ToolTip=title+"  ·  "+L.S("Русский","English","简体中文");
            return b;
        }
        void OpenLanguageMenu(Button owner){
            if(busy)return;
            var menu=new System.Windows.Controls.ContextMenu{PlacementTarget=owner,Placement=PlacementMode.Bottom,Style=(Style)FindResource("TrayPopup"),
                Language=Language,FlowDirection=FlowDirection,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            owner.ContextMenu=menu;
            string[] modes={"system","ru","en","zh","de","fr","es"};
            string[] labels={L.S("Как в Windows","Use Windows language","跟随 Windows 语言"),"Русский","English","简体中文","Deutsch","Français","Español"};
            for(int i=0;i<modes.Length;i++){
                string mode=modes[i];
                AddTrayItem(menu,labels[i],L.Mode==mode?"\uE73E":"",()=>ChangeLanguage(mode));
                var item=(MenuItem)menu.Items[i];
                V.Name(item,"language-"+mode,labels[i]);
                if(L.Mode==mode)System.Windows.Automation.AutomationProperties.SetItemStatus(item,L.S("Выбрано","Selected","已选择"));
            }
            menu.Closed+=(s,e)=>owner.ContextMenu=null;
            menu.IsOpen=true;
        }
        void ChangeLanguage(string mode){
            if(busy)return;
            try{L.Select(mode);}
            catch(Exception e){Error(L.S("Не удалось сохранить язык","Could not save language","无法保存语言设置"),e);return;}
            RefreshLanguage();
        }
        void RefreshLanguage(){
            string query=search.Text;
            double offset=scroll.VerticalOffset;
            noticeTimer.Stop();
            lastStatus=L.T("Готово");
            // Discard cached display text and in-flight inspections, keeping selections by ID.
            CancelInspection();inspectionError=null;caches=null;startups=null;pc=null;driverEntries=null;packageNames=null;
            InvalidatePrograms();
            if(quickWindow!=null)quickWindow.Close();
            if(fileSearch!=null){fileSearch.Stop();fileSearch=null;}
            navButtons.Clear();
            Build();
            if(searchResident)SetResidentIndex(true);
            sideCol.Width=new GridLength(ActualWidth<850?181:211);
            FitSidebar();
            if(query.Length!=0)search.Text=query;else Render();
            scroll.ScrollToVerticalOffset(offset);
        }
    }
}
