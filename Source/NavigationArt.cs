using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Clicknwin {
    internal static class NavigationArt {
        // Share the contours, but keep the stroke on each individual control
        // so the sidebar can change its foreground on selection and theme changes.
        static Geometry Outline(string data) {
            var geometry=Geometry.Parse(data);
            geometry.Freeze();
            return geometry;
        }

        static readonly Dictionary<string,Geometry> icons=new Dictionary<string,Geometry>(StringComparer.Ordinal) {
            {"home",Outline("M3,10 Q3,9 4,8.2 L10.8,2.9 Q12,2 13.2,2.9 L20,8.2 Q21,9 21,10 L21,19 Q21,21 19,21 H15 V14 H9 V21 H5 Q3,21 3,19 Z")},
            {"tray",Outline("M4,7 H20 L21,19 Q21.2,21.5 18.5,21.5 H5.5 Q2.8,21.5 3,19 Z M8,9 V6 A4,4 0 0 1 16,6 V9")},
            {"uninstall",Outline("M3,6 H21 M9,6 V4 Q9,2.5 10.5,2.5 H13.5 Q15,2.5 15,4 V6 M5.5,6 L6.4,19.5 Q6.5,21.5 8.5,21.5 H15.5 Q17.5,21.5 17.6,19.5 L18.5,6 M10,10 V17 M14,10 V17")},
            {"clean",Outline("M21.5,2.5 L14,10 M10,10 L13,7 17,11 14,14 M10,10 Q8,10 6.5,13 Q5,16 2,17.5 Q6,21 12,21 H16 Q14,18.5 14,14 Z M7.7,20.2 L10,17")},
            {"space",Outline("M10.4,2.6 A9.5,9.5 0 1 0 21.4,13.6 H10.4 Z M14,2.2 A9.5,9.5 0 0 1 21.8,10 H14 Z")},
            {"appearance",Outline("M12,2.5 C6.7,2.5 2.5,6.6 2.5,12 C2.5,17.1 6.5,21.5 12,21.5 C14.5,21.5 15.1,19.7 14,18 C12.8,16.2 13.8,14.4 16.2,14.4 H17.7 C20.3,14.4 21.6,12.9 21.5,10.7 C21.2,6.1 17,2.5 12,2.5 Z M7,11 H7.6 M10,7.3 H10.6 M15,7.3 H15.6 M8,15.5 H8.6")},
            {"menu",Outline("M8.5,19 H5 Q2.5,19 2.5,16.5 V6 Q2.5,3.5 5,3.5 H18 Q20.5,3.5 20.5,6 V10 M6.5,8 H15 M6.5,12 H9 M12,11 L21.5,15 17,16.5 15,21 Z M17,16.5 L21,20.5")},
            {"system",Outline("M3.3,19 A10,10 0 1 1 20.7,19 M5.5,14 H6.7 M7.3,9.2 L8.2,10.1 M12,7.4 V8.6 M17.3,14 H18.5 M13.4,13.4 L17.5,9.3 M10,15 A2,2 0 1 0 14,15 A2,2 0 1 0 10,15")},
            {"drivers",Outline("M7,5 H17 Q19,5 19,7 V17 Q19,19 17,19 H7 Q5,19 5,17 V7 Q5,5 7,5 Z M9,2 V5 M15,2 V5 M9,19 V22 M15,19 V22 M2,9 H5 M2,15 H5 M19,9 H22 M19,15 H22 M9.5,9.5 H14.5 V14.5 H9.5 Z")},
            {"apps",Outline("M2,7 L12,2 22,7 12,12 Z M2,12 L12,17 22,12 M2,17 L12,22 22,17")},
            {"tools",Outline("M15,2.6 A6,6 0 0 0 9.5,10 L3.2,16.3 A3.1,3.1 0 0 0 7.7,20.8 L14,14.5 A6,6 0 0 0 21.4,8.9 L17.3,11 13,6.7 Z")},
            {"startup",Outline("M7,12 C10,6 14.5,2.8 21.5,2.5 C21.2,9.5 18,14 12,17 Z M9.5,8.1 L5.3,8.5 2.5,12.7 7.6,12.6 M15.9,14.5 L15.5,18.7 11.3,21.5 11.4,16.4 M6.9,17.1 L3.5,20.5 M14,8.5 A1.5,1.5 0 1 0 17,8.5 A1.5,1.5 0 1 0 14,8.5")},
            {"journal",Outline("M6,2.5 H18 Q20,2.5 20,4.5 V19.5 Q20,21.5 18,21.5 H6 Q4,21.5 4,19.5 V4.5 Q4,2.5 6,2.5 Z M8,7.5 H16 M8,12 H16 M8,16.5 H13")},
            {"device",Outline("M4,3.5 H20 Q22,3.5 22,5.5 V14.5 Q22,16.5 20,16.5 H4 Q2,16.5 2,14.5 V5.5 Q2,3.5 4,3.5 Z M12,16.5 V20.5 M8,20.5 H16")}
        };

        internal static Path Icon(string id) {
            var path=new Path {
                Data=icons[id],Width=17,Height=17,Stretch=Stretch.Uniform,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                StrokeThickness=1.45,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                StrokeLineJoin=PenLineJoin.Round,SnapsToDevicePixels=false,IsHitTestVisible=false
            };
            path.SetResourceReference(Shape.StrokeProperty,"Muted");
            return path;
        }
    }
}
