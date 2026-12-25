using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Softbeam
{
    internal sealed partial class Desk
    {
        Image IconSample(string tone,int width)
        {
            var image=new Image {
                Source=TrayGlyph.Render(mark,tone,width*2),
                Width=width,Height=width,Stretch=Stretch.Uniform,
                VerticalAlignment=VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            return image;
        }

        void IconPreferences()
        {
            string label=T("Значок в трее","Tray icon");
            var edit=UI.At(root,UI.Action(label,T("Выбрать значок Softbeam для трея и окна",
                "Choose the icon for the tray and the Softbeam window"),delegate { section=5; Build(); }),
                258,75,179,38);
            AutomationProperties.SetAutomationId(edit,"tray-icon");
            bool activeTab=section==5;
            edit.Background=UI.B(activeTab ? "#3B3027":"#292931");
            var content=new StackPanel { Orientation=Orientation.Horizontal };
            iconPreview=new Image { Source=Icon, Width=21,Height=21,Stretch=Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(iconPreview,BitmapScalingMode.HighQuality);
            content.Children.Add(iconPreview);
            var text=UI.Label(label,13,activeTab ? UI.Amber:UI.Text,true);
            text.Margin=new Thickness(9,0,9,0);
            content.Children.Add(text);
            content.Children.Add(UI.Icon("M9,5 L16,12 L9,19",15,activeTab ? UI.Amber:UI.Sub));
            edit.Content=content;
        }

        void BuildIcons()
        {
            UI.At(root,UI.Label(T("Значок Softbeam","Softbeam icon"),18,UI.Text,true),24,182,412,30);
            var hint=UI.At(root,UI.Label(T("Выбери цвет. Значок сразу изменится в трее и в окне. Ярлыки на рабочем столе сохранят свой вид.",
                "Choose a colour to update the tray and window immediately. Desktop shortcuts keep their own icons."),13,UI.Sub,false),
                24,214,412,40);
            hint.TextWrapping=TextWrapping.Wrap;
            string[] labels={
                T("Исходный","Original"),T("Синий","Blue"),T("Мята","Mint"),T("Сирень","Violet"),
                T("Роза","Rose"),T("Янтарь","Amber"),T("Серый","Grey"),T("Контур","Outline")
            };
            string[] tones=TrayGlyph.Names;
            var buttons=new Button[tones.Length];
            var markers=new FrameworkElement[tones.Length];
            UI.At(root,UI.Label(T("Предпросмотр в трее","Tray preview"),14,UI.Text,true),24,483,412,28);
            var samples=new Image[2];
            for (int i=0;i<2;++i)
            {
                int x=24+i*211;
                UI.At(root,UI.Box(i==0 ? "#0F1014":"#E9EDF4",12),x,517,201,60);
                samples[i]=UI.At(root,IconSample(s.IconTone,22),x+17,536,22,22);
                string name=i==0 ? T("Тёмная панель","Dark taskbar"):T("Светлая панель","Light taskbar");
                UI.At(root,UI.Label(name,13,i==0 ? UI.Text:"#292A34",true),x+51,535,143,24);
            }
            Action update=delegate {
                for (int j=0;j<buttons.Length;j++)
                {
                    bool selected=s.IconTone==tones[j];
                    buttons[j].BorderBrush=UI.B(selected ? UI.Amber:"#3E3E48");
                    buttons[j].Background=UI.B(selected ? "#372E25":"#24242B");
                    markers[j].Visibility=selected ? Visibility.Visible:Visibility.Hidden;
                    AutomationProperties.SetItemStatus(buttons[j],selected ? T("Выбрано","Selected"):"");
                }
                var sample=TrayGlyph.Render(mark,s.IconTone,48);
                foreach (var image in samples) image.Source=sample;
            };
            for (int i=0;i<tones.Length;i++)
            {
                string tone=tones[i],label=labels[i];
                string description=tone=="white" ? T("Белый контур","White outline"):label;
                var button=UI.At(root,UI.Action(description,
                    T("Выбрать значок «","Use icon “")+description+T("»","”"),delegate {
                        if (s.IconTone==tone) return;
                        s.IconTone=tone;
                        RefreshTrayIcon();
                        update();
                        QueueSave();
                    }),24+(i%4)*105,266+(i/4)*104,97,96);
                AutomationProperties.SetAutomationId(button,"tray-icon-"+tone);
                buttons[i]=button;
                var body=new Grid { Width=94,Height=92 };
                UI.At(body,IconSample(tone,42),26,14,42,42);
                UI.At(body,UI.Label(label,13,UI.Text,true),1,63,92,23).TextAlignment=TextAlignment.Center;
                markers[i]=UI.At(body,UI.Icon("M4,12 L10,18 L21,6",16,UI.Amber),73,5,16,16);
                button.Content=body;
            }
            update();
        }
    }
}
