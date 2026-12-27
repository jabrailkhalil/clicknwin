using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Clicknwin {
    internal sealed partial class SpaceView {
        internal static string FindTitle {get{return Brand.SearchName;}}
        internal static System.Windows.Controls.ContextMenu Menu(Button target){
            return new System.Windows.Controls.ContextMenu{PlacementTarget=target,Placement=PlacementMode.Bottom,Style=(Style)Application.Current.FindResource("TrayPopup"),
                Language=target.Language,FlowDirection=target.FlowDirection,FontFamily=target.FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
        }
        internal static void Command(System.Windows.Controls.ContextMenu menu,string id,string label,Action handler,bool enable=true,bool path=false){
            var header=V.Text(label,14,"Ink");
            if(path){
                header.FlowDirection=FlowDirection.LeftToRight;
                if(menu.FlowDirection==FlowDirection.RightToLeft)header.TextAlignment=TextAlignment.Right;
            }
            var action=new MenuItem{Header=header,Style=(Style)Application.Current.FindResource("TrayCommand"),IsEnabled=enable};
            V.Name(action,id,label);action.Click+=(s,e)=>{menu.IsOpen=false;handler();};menu.Items.Add(action);
        }
        internal static Style RowStyle(){
            var style=new Style(typeof(ListBoxItem));
            // Constrain recycled containers to the actual viewport when a wide window is resized.
            var width=new System.Windows.Data.Binding("ActualWidth"){
                RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(ScrollContentPresenter),1)};
            style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty,width));
            style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty,(Style)Application.Current.FindResource("ControlFocus")));
            var template=new ControlTemplate(typeof(ListBoxItem));
            var border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            template.VisualTree=border;
            var selected=new Trigger{Property=ListBoxItem.IsSelectedProperty,Value=true};
            selected.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("Selected")));
            template.Triggers.Add(selected);
            style.Setters.Add(new Setter(Control.TemplateProperty,template));return style;
        }
    }
}
