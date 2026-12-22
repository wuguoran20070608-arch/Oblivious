using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Oblivious;

internal static class MonthRing
{
    private const double Diameter = 180;
    private const double Radius = Diameter / 2;
    private const double Thickness = 23;

    public static FrameworkElement Create(int year, int month, int dry, int wet, int missing, double size, bool light, HighContrastPalette? palette)
    {
        var dial = new Grid { Width = Diameter, Height = Diameter };
        var view = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform, Child = dial };
        var total = dry + wet + missing;
        AutomationProperties.SetName(view, total == 0
            ? $"{year}年{month}月，暂无天气数据"
            : $"{year}年{month}月，无降水 {dry} 天，雨雪 {wet} 天，缺测 {missing} 天");

        Brush orange = (Brush?)palette?.Text ?? Ramp(0xFF5210, 0xFFDF48);
        Brush blue = (Brush?)palette?.Link ?? Ramp(0x0BA9FF, 0x0062FF);
        var gray = palette?.Disabled ?? new SolidColorBrush(Rgb(light ? 0xB3BCCA : 0x65728C));

        // Paint the largest sector as a full backing circle to avoid gaps at the radial joins.
        Brush backing = total == 0 || (missing >= dry && missing >= wet) ? gray : dry >= wet ? orange : blue;
        dial.Children.Add(new Ellipse
        {
            Width = Diameter, Height = Diameter, StrokeThickness = Thickness, Stroke = backing
        });
        if (total > 0)
        {
            Sector(0, dry, orange);
            Sector(dry, missing, gray);
            Sector(dry + missing, wet, blue);
        }

        var ink = palette?.Text ?? new SolidColorBrush(Rgb(light ? 0x192339 : 0xFFFFFF));
        var label = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        label.Children.Add(new TextBlock
        {
            Text = year.ToString(), Foreground = ink, FontSize = 14, TextAlignment = TextAlignment.Center
        });
        label.Children.Add(new TextBlock
        {
            Text = $"{month}月", Foreground = ink, FontSize = 26,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold, TextAlignment = TextAlignment.Center
        });
        // Keep the entire label rectangle inside the 134-DIP inner circle at large text sizes.
        dial.Children.Add(new Viewbox
        {
            Width = 102, Height = 84, Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly, Child = label
        });
        return view;

        void Sector(int offset, int count, Brush fill)
        {
            if (count == 0 || ReferenceEquals(backing, fill)) return;
            // Clockwise from the top. The two arcs share the same angular endpoints.
            Point At(int index, double radius)
            {
                var angle = index * Math.Tau / total;
                return new Point(Radius + radius * Math.Sin(angle), Radius - radius * Math.Cos(angle));
            }
            ArcSegment Arc(int index, double radius, SweepDirection direction) => new()
            {
                Point = At(index, radius), Size = new Size(radius, radius),
                IsLargeArc = count * 2 > total, SweepDirection = direction
            };
            var figure = new PathFigure { StartPoint = At(offset, Radius), IsClosed = true };
            figure.Segments.Add(Arc(offset + count, Radius, SweepDirection.Clockwise));
            figure.Segments.Add(new LineSegment { Point = At(offset + count, Radius - Thickness) });
            figure.Segments.Add(Arc(offset, Radius - Thickness, SweepDirection.Counterclockwise));
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            dial.Children.Add(new ShapePath
            {
                Data = geometry, Fill = fill, Stretch = Stretch.None, Width = Diameter, Height = Diameter
            });
        }
    }

    private static Color Rgb(int rgb) =>
        Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static LinearGradientBrush Ramp(int top, int bottom)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(.5, 0), EndPoint = new Point(.5, 1) };
        brush.GradientStops.Add(new GradientStop { Color = Rgb(top), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = Rgb(bottom), Offset = 1 });
        return brush;
    }
}
