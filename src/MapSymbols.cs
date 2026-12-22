using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Markup;

namespace Oblivious;

internal static class MapSymbols
{
    // All figures share a 20 DIP coordinate system. The button owns the accessible name.
    internal static FrameworkElement Create(int id, bool selected)
    {
        string data = id switch
        {
            // 气温
            0 => "M7.6 11.2 V3.6 C7.6 0.4 12.4 0.4 12.4 3.6 V11.2 " +
                 "C15.1 14.1 12.9 17.3 10 17.3 C7.1 17.3 4.9 14.1 7.6 11.2 Z " +
                 "M10 7 V13.8 M9.35 13.8 H10.65 M3 18.9 H17",
            // 逐时降水
            1 => "M10 1.3 C8.9 4.3 4.2 9.4 4.2 12.8 C4.2 16.1 6.8 18.6 10 18.6 " +
                 "C13.2 18.6 15.8 16.1 15.8 12.8 C15.8 9.4 11.1 4.3 10 1.3 Z",
            // 风速
            2 => "M1 8.2 H11.4 C15.3 8.2 15.3 2.6 11.9 2.6 C10.4 2.6 9.4 3.5 9.3 4.9 " +
                 "M5.4 10.9 H16.8 C19.7 10.9 19.5 6.9 17.1 6.9 C16.4 6.9 16 7.2 15.7 7.6 " +
                 "M1 13.6 H12.6 C15.5 13.6 15.4 17.6 12.8 17.6 C11.9 17.6 11.2 17 11 16.3",
            // 云量
            3 => "M2.8 11.4 C0 10.3 0.8 6.2 3.8 6.1 C4.9 2.4 9.6 2.5 10.9 5 " +
                 "M6 16.2 C1.9 16.2 1.8 10 6.1 9.9 C7.4 5 14.3 4.9 15.6 10 " +
                 "C20 10 20 16.2 15.7 16.2 Z",
            // 相对湿度
            4 => "M1 1.8 H4 V18.2 H1 M2 5.9 H4 M1 10 H4 M2 14.1 H4 " +
                 "M13 1.6 C12 4.3 7.6 9.5 7.6 12.9 C7.6 20.1 18.4 20.1 18.4 12.9 " +
                 "C18.4 9.5 14 4.3 13 1.6 Z",
            // 能见度
            5 => "M1 10 C5.8 3.6 14.2 3.6 19 10 C14.2 16.4 5.8 16.4 1 10 Z " +
                 "M6.6 10 C6.6 5.5 13.4 5.5 13.4 10 C13.4 14.5 6.6 14.5 6.6 10 Z M9.6 10 H10.4",
            // 海平面气压
            6 => "M10 1.2 C21.7 1.2 21.7 18.8 10 18.8 C-1.7 18.8 -1.7 1.2 10 1.2 Z " +
                 "M4.6 12.5 C3.3 9.9 4.1 6.8 6.6 5.1 M13.4 5.1 C15.9 6.8 16.7 9.9 15.4 12.5 " +
                 "M10 3.9 V9.1 M9 10.1 C9 8.8 11 8.8 11 10.1 C11 11.4 9 11.4 9 10.1 Z",
            // 露点
            7 => "M10 1.1 C8.7 3.2 5.3 5.9 5.3 8.6 C5.3 14.9 14.7 14.9 14.7 8.6 " +
                 "C14.7 5.9 11.3 3.2 10 1.1 Z M10 6.6 V18.8",
            8 => "M10 1 V19 M7 3 L10 6 L13 3 M7 17 L10 14 L13 17 M2 5 L18 15 M2 15 L18 5 " +
                 "M2 9 L6 7.5 L5 3.5 M15 16.5 L14 12.5 L18 11 M2 11 L6 12.5 L5 16.5 M15 3.5 L14 7.5 L18 9",
            9 => "M4 11.5 C.4 6 6 1.4 10 1.4 C16 1.4 19.4 6.5 16 11.5 " +
                 "M1 14 H13 M6 17 H19 M7 9 L10 6 L13 9",
            _ => throw new System.ArgumentOutOfRangeException(nameof(id))
        };
        string stroke = selected ? "#24242B" : "#FFFFFF";
        return (FrameworkElement)XamlReader.Load($"""
            <Path xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                  Width="20" Height="20" Stretch="None" IsHitTestVisible="False"
                  Stroke="{stroke}" StrokeThickness="1.25" StrokeLineJoin="Round"
                  StrokeStartLineCap="Round" StrokeEndLineCap="Round" Data="{data}" />
            """);
    }
}
