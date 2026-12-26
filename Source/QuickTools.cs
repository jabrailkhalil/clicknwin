using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        // Four shortcuts occupy two rows at normal window sizes. Search still shows full details.
        void QuickTools(Feature[] tools){
            Subhead(L.T(tools[0].Group));
            var grid=V.Grid(-1,-1);V.Rows(grid,0,0,0,0);
            grid.Margin=new Thickness(-4,0,-4,12);
            foreach(var feature in tools){
                var row=V.Grid(34,-1,18);row.Margin=new Thickness(10,9,10,9);
                V.At(row,V.Icon(RowGlyph(feature),18,"Accent"));
                var name=V.Text(feature.Title,14,"Ink",true);
                string shortHint=feature.Id=="awake"?(awakeTimer!=null?AwakeStatus():L.T("По таймеру или до выхода")):
                    feature.Id=="batch-rename"?L.T("Замена с предпросмотром"):
                    feature.Id=="clipboard-text"?L.T("Объединить строки или сохранить TXT"):
                    L.T("Указатель и ускорение");
                var hint=V.Text(shortHint,12,feature.Id=="awake" && awakeTimer!=null?"Good":"Muted");hint.Margin=V.M(3,0);
                var content=V.Stack(name,hint);content.VerticalAlignment=VerticalAlignment.Center;
                V.At(row,content,1);V.At(row,V.Icon("\uE76C",12),2);
                var button=V.Flat(row,()=>Operate(feature,null),feature.Title);
                button.Padding=new Thickness(0);button.ToolTip=feature.Detail;
                V.Name(button,"act-"+feature.Id,feature.Title);
                var card=V.Box(button,"Card",9);card.Margin=new Thickness(4);
                grid.Children.Add(card);
            }
            Action<double> size=width=>{
                int columns=width>=635?2:1;
                for(int i=0;i<grid.Children.Count;i++){
                    var child=grid.Children[i];
                    Grid.SetRow(child,i/columns);Grid.SetColumn(child,i%columns);
                    Grid.SetColumnSpan(child,columns==2?1:2);
                }
            };
            size(main.ActualWidth-56);
            grid.SizeChanged+=(s,e)=>{if(e.WidthChanged)size(e.NewSize.Width);};
            body.Children.Add(grid);
        }
        void PointerDialog(){
            var w=new Sheet(this,Item("mouse").Title,L.T("Переключатели действуют сразу и сохраняются в Windows."));
            string[] labels={L.T("Найти указатель по Ctrl"),L.T("Скрывать указатель при вводе"),L.T("Повышенная точность указателя")};
            string[] hints={L.T("Нажмите и отпустите Ctrl. Вокруг указателя появятся круги."),
                L.T("Во время набора текста указатель исчезает до следующего движения мыши."),
                L.T("Скорость указателя зависит от того, как быстро вы двигаете мышь.")};
            var settings=new PointerSettings();
            for(int i=0;i<labels.Length;i++){
                int index=i;
                var row=V.Grid(-1,52);row.Margin=V.M(10,10);
                var hint=V.Text(hints[i],13,"Muted");hint.Margin=new Thickness(0,4,12,0);
                V.At(row,V.Stack(V.Text(labels[i],14,"Ink",true),hint));
                bool active=false,changing=false;
                string error=null;
                try{active=settings.Read(index);}catch(Exception e){error=e.Message;}
                CheckBox toggle=null;
                toggle=Toggle("mouse-option-"+i,labels[i],hints[i],active,on=>{
                    if(changing)return;
                    changing=true;
                    try{
                        settings.Set(index,on);
                        active=on;
                        hint.Text=hints[index];hint.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
                        Record(labels[index],L.T("Готово"),on?L.T("Включено"):L.T("Выключено"));
                    }catch(Exception e){
                        try{active=settings.Read(index);}catch{toggle.IsEnabled=false;}
                        toggle.IsChecked=active;
                        hint.Text=e.Message;hint.SetResourceReference(TextBlock.ForegroundProperty,"Alert");
                    }finally{changing=false;}
                });
                if(error!=null){toggle.IsEnabled=false;hint.Text=error;hint.SetResourceReference(TextBlock.ForegroundProperty,"Alert");}
                V.At(row,toggle,1);if(i>0)w.Body.Children.Add(V.Rule());w.Body.Children.Add(row);
            }
            var options=V.Btn(L.T("Другие параметры мыши")+"  ↗",()=>{
                try{Platform.Open(Platform.SystemExe("control.exe"),"main.cpl");}
                catch(Exception e){Sheet.Report(w,Item("mouse").Title,e.Message);}
            });
            options.HorizontalAlignment=HorizontalAlignment.Left;options.Margin=V.M(9,0);
            V.Name(options,"mouse-native",L.T("Другие параметры мыши"));
            w.Body.Children.Add(options);w.ActionButton(L.T("Закрыть"),false,false).IsCancel=true;
            w.ShowDialog();
        }
    }

    internal sealed class PointerSettings {
        // SystemParametersInfo uses a BOOL pointer for reads, a BOOL value for writes,
        // and a three-integer buffer in both directions for SPI_GET/SETMOUSE.
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",SetLastError=true)]
        static extern bool ReadWrite(uint action,uint param,[In,Out] int[] values,uint flags);
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",SetLastError=true)]
        static extern bool SetBool(uint action,uint param,IntPtr value,uint flags);
        const uint PersistAndNotify=3;
        static readonly uint[] Get={0x101c,0x1020,3};
        static readonly uint[] Put={0x101d,0x1021,4};
        static int[] Query(int option){
            var data=new int[option==2?3:1];
            if(!ReadWrite(Get[option],0,data,0))throw new Win32Exception(Marshal.GetLastWin32Error());
            return data;
        }
        static void Write(int option,int[] data){
            if(!(option==2?ReadWrite(Put[option],0,data,PersistAndNotify):
                SetBool(Put[option],0,new IntPtr(data[0]),PersistAndNotify)))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        readonly Func<int,int[]> query;
        readonly Action<int,int[]> write;
        int[] previous,lastWritten;
        internal PointerSettings():this(Query,Write){}
        internal PointerSettings(Func<int,int[]> read,Action<int,int[]> apply){query=read;write=apply;}
        internal bool Read(int option){return query(option).Last()!=0;}
        internal void Set(int option,bool on){
            var before=query(option);
            if((before.Last()!=0)==on)return;
            int[] next=new[]{on?1:0};
            if(option==2){
                if(lastWritten!=null && lastWritten.SequenceEqual(before))next=(int[])previous.Clone();
                else if(!on)next=new[]{before[0],before[1],0};
                else next=before[0]==0&&before[1]==0?new[]{6,10,1}:new[]{before[0],before[1],1};
            }
            write(option,next);
            try{
                var actual=query(option);
                if((actual.Last()!=0)!=on)throw new InvalidOperationException(L.T("Windows не подтвердила состояние."));
                if(option==2){previous=before;lastWritten=actual;}
            }catch{write(option,before);throw;}
        }
    }
}
