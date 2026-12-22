using Microsoft.UI;
using Microsoft.UI.Text;
using Windows.System;
using Windows.UI.ViewManagement;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;
using static Oblivious.WeatherViewModel;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Oblivious;

public sealed partial class MainWindow
{
    private bool Dark => Root.ActualTheme == ElementTheme.Dark;
    private static Color Tint(int rgb, byte alpha = 255) => Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static SolidColorBrush Ink(int rgb, byte alpha = 255) => new(Tint(rgb, alpha));
    private SolidColorBrush NormalInk => Contrast?new SolidColorBrush(_ui.UIElementColor(UIElementType.WindowText)):Ink(Dark?0xF3F6FA:0x162536);
    private SolidColorBrush NormalBackground=>Contrast?new SolidColorBrush(_ui.UIElementColor(UIElementType.Window)):Ink(Dark?0x253342:0xFFFFFF);
    private SolidColorBrush SelectedFill=>Contrast?Ink(0,0):Dark?Ink(0x4497CD,54):Ink(0x1583DD,25);
    private SolidColorBrush Muted => Contrast?NormalInk:Dark ? Ink(0xBFCCD9) : Ink(0x556474);
    private SolidColorBrush Subtle => Dark ? Ink(0xDFEBFA, 20) : Ink(0x183A62, 12);
    private SolidColorBrush Divider => Contrast?NormalInk:Dark ? Ink(0xDAE8FF, 29) : Ink(0x1F4461, 24);
    private SolidColorBrush Accent => Contrast?NormalInk:Dark ? Ink(0x74CEFF) : Ink(0x006DB1);
    private static LinearGradientBrush Gradient(Color from, Color to, bool vertical = false) =>
        new() { StartPoint = new Point(0,0), EndPoint = vertical ? new Point(0,1) : new Point(1,0),
            GradientStops = { new GradientStop { Color=from, Offset=0 }, new GradientStop { Color=to, Offset=1 } } };
    private static void At(Grid host, FrameworkElement control, int column, int row = 0)
    {
        Grid.SetColumn(control,column);
        Grid.SetRow(control,row);
        host.Children.Add(control);
    }
    private static void Plot(Canvas canvas, FrameworkElement item, double left, double top)
    {
        Canvas.SetLeft(item, left);
        Canvas.SetTop(item, top);
        canvas.Children.Add(item);
    }
    private static void Columns(Grid grid, params double[] widths)
    {
        grid.ColumnDefinitions.Clear();
        foreach (double width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width < 0 ?
                new GridLength(-width, GridUnitType.Star) : new GridLength(width) });
    }
    private static Ellipse Circle(double size, Brush fill, Brush? stroke=null, double thickness=0) =>
        new() { Width=size, Height=size, Stroke=stroke, StrokeThickness=thickness, Fill=fill };
    private static void AddLine(Canvas c, double x1,double y1,double x2,double y2,Brush brush,double thickness=1)
    {
        c.Children.Add(new Line { X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=brush,StrokeThickness=thickness,
            StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round });
    }
    private static ShapePath Stroke(PathGeometry geo,Brush color,double width) => new() {
        Data=geo, Stroke=color, StrokeThickness=width, StrokeStartLineCap=PenLineCap.Round,
        StrokeEndLineCap=PenLineCap.Round, StrokeLineJoin=PenLineJoin.Round };
    private static (PathGeometry,PathFigure) BeginPath(Point point)
    {
        var fig=new PathFigure {StartPoint=point};
        return (new PathGeometry {Figures={fig}},fig);
    }

    private readonly Button[] _days=new Button[7];

    private Weather? _weekReport;
    private (bool Across, bool Stacked, bool Compact, bool Dark, bool Contrast, bool Fahrenheit, double Scale) _weekLayout;

    private void DrawWeek()
    {
        if (_vm.Report is not { } w || Week.ActualWidth < 180 || _closed) return;
        double zoom = TextScale, width = Week.ActualWidth;
        bool across = width >= 780 * zoom;
        bool stacked = width < 314 * zoom;
        bool compact = width < 360 * zoom;
        RangeNote.Visibility = Show(width > 345 * zoom);

        // The columns resize themselves. Rebuild only when the content or its presentation changes.
        var layout = (across, stacked, compact, Dark, Contrast, _vm.Prefs.Fahrenheit, zoom);
        if (ReferenceEquals(w, _weekReport) && layout == _weekLayout) return;
        _weekReport = w;
        _weekLayout = layout;
        int rows = across ? 1 : 7;
        if (Week.RowDefinitions.Count != rows)
        {
            Week.RowDefinitions.Clear();
            for (int i = 0; i < rows; i++) Week.RowDefinitions.Add(new RowDefinition());
            Columns(Week, Enumerable.Repeat(-1d, across ? 7 : 1).ToArray());
        }
        WeekCard.MinHeight = across ? 205 + 64 * (zoom - 1) : 384 + 178 * (zoom - 1);
        RangeNote.Text = across ? "高温 / 低温  ·  降水概率" : "降水概率  ·  最低 / 最高";
        double min = w.Days.Min(d => d.Low), max = w.Days.Max(d => d.High);
        double span = Math.Max(max - min, .5);
        for (int i = 0; i < 7; i++)
        {
            var day = w.Days[i];
            int dayId = i;
            string dow = w.IsCached ? Weekday(day.Date) : i switch { 0 => "今天", 1 => "明天", _ => Weekday(day.Date) };
            string details = $"{day.Date:yyyy年M月d日}  {Weekday(day.Date)}   {Describe(day.Code)}\n最高降水概率 {ChanceText(day.RainChance)}    日出 {SunTime(day.Sunrise)}   日落 {SunTime(day.Sunset)}";
            if (_days[i] == null)
            {
                var button = ButtonFor("");
                button.Height = double.NaN;
                button.VerticalAlignment = VerticalAlignment.Stretch;
                button.VerticalContentAlignment = VerticalAlignment.Stretch;
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.Padding = button.BorderThickness = new Thickness(0);
                button.Click += (_, _) => { if (_vm.Report is { } active) OpenDay(button, active.Days[dayId]); };
                At(Week, button, 0, i);
                _days[i] = button;
            }
            var control = _days[i];
            AutomationProperties.SetName(control, $"{details}  最低 {_vm.Degree(day.Low)} 最高 {_vm.Degree(day.High)}");
            Grid.SetRow(control, across ? 0 : i);
            Grid.SetColumn(control, across ? i : 0);
            if (across)
            {
                var column = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                void Line(string s, bool strong = false, Brush? ink = null)
                {
                    var t = Text(s, 14, strong, HorizontalAlignment.Center);
                    t.Foreground = ink ?? NormalInk;
                    column.Children.Add(t);
                }
                Line(dow, i == 0);
                column.Children.Add(LocalWeatherIcon(day.Code, true, 34));
                Line(Describe(day.Code));
                Line(_vm.Degree(day.High) + " / " + _vm.Degree(day.Low), true);
                Line(ChanceText(day.RainChance), false, day.RainChance > 0 ? Accent : Muted);
                control.Content = column;
            }
            else
            {
                var row = new Grid { ColumnSpacing = compact ? 4 : 8, Padding = new Thickness(4, 4, 4, 4) };
                var low = Text(_vm.Degree(day.Low), 14, false, HorizontalAlignment.Right);
                low.Foreground = Muted;
                var high = Text(_vm.Degree(day.High), 14, true);
                var chance = Text(ChanceText(day.RainChance), 12, false, HorizontalAlignment.Center);
                chance.Foreground = day.RainChance > 0 ? Accent : Muted;
                var track = new Grid { VerticalAlignment = VerticalAlignment.Center, Height = 6, CornerRadius = new(3), Background = Divider };
                Columns(track, -Math.Max(.0001, day.Low - min), -Math.Max(.04 * span, day.High - day.Low), -Math.Max(.0001, max - day.High));
                var fill = Gradient(Tint(0x5CBFE8), Tint(0xF9AC54));
                fill.GradientStops.Insert(1, new GradientStop { Color = Tint(0x8DCEB3), Offset = .42 });
                At(track, new Border { CornerRadius = new(3), Background = Contrast ? NormalInk : fill }, 1);
                if (Contrast) track.Background = NormalBackground;
                if (stacked)
                {
                    Columns(row, 40 * zoom, 30, -1, 44 * zoom);
                    row.RowDefinitions.Add(new() { Height = GridLength.Auto });
                    row.RowDefinitions.Add(new() { Height = GridLength.Auto });
                    var range = new Grid { ColumnSpacing = 8 };
                    Columns(range, 46 * zoom, -1, 46 * zoom);
                    At(range, low, 0); At(range, track, 1); At(range, high, 2);
                    Grid.SetColumnSpan(range, 4);
                    At(row, range, 0, 1);
                }
                else
                {
                    Columns(row, 40 * zoom, 30, (compact ? 50 : 60) * zoom, 42 * zoom, 42 * zoom, -1, 42 * zoom);
                    At(row, low, 4); At(row, track, 5); At(row, high, 6);
                }
                At(row, Text(dow, 14, i == 0), 0);
                At(row, LocalWeatherIcon(day.Code, true, 26), 1);
                At(row, Text(Describe(day.Code), 13), 2);
                At(row, chance, 3);
                if (i > 0)
                {
                    var rule = new Border { Height = 1, Background = Divider, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, 0, 0) };
                    Grid.SetColumnSpan(rule, row.ColumnDefinitions.Count);
                    row.Children.Add(rule);
                }
                control.Content = row;
            }
            control.Background = across && i == 0 ? SelectedFill : Ink(0, 0);
            ToolTipService.SetToolTip(control, details);
        }
    }
    private readonly Flyout _dayPopup=new();
    private void OpenDay(Button owner, Oblivious.Core.Day day) => ShowWeatherPopup(owner, DayPanel(day));

    private void ShowWeatherPopup(Button owner, FrameworkElement content)
    {
        _dayPopup.Content = new ScrollViewer
        {
            Content = content,
            MaxHeight = Math.Max(160, Root.ActualHeight - 150),
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        _dayPopup.ShowAt(owner);
    }

    private StackPanel DayPanel(Oblivious.Core.Day day)
    {
        var zoom = TextScale;
        var details = new StackPanel
        {
            Spacing = 9, Width = Math.Min(380, 244 + 115 * (zoom - 1)), RequestedTheme = Root.RequestedTheme
        };
        static TextBlock Line(string value, double size = 14, bool bold = false)
        {
            var text = Text(value, size, bold);
            text.TextWrapping = TextWrapping.Wrap;
            text.TextTrimming = TextTrimming.None;
            return text;
        }
        var heading = Line($"{day.Date:yyyy年M月d日}  {Weekday(day.Date)}", 16, true);
        AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        details.Children.Add(heading);
        var state = new Grid { ColumnSpacing = 10 };
        Columns(state, 32, -1);
        At(state, LocalWeatherIcon(day.Code, true, 32), 0);
        At(state, Line($"{Describe(day.Code)}   {_vm.Degree(day.Low)} – {_vm.Degree(day.High)}{_vm.Unit[^1]}", 15), 1);
        details.Children.Add(state);
        details.Children.Add(Line($"最高降水概率  {ChanceText(day.RainChance)}"));
        string spacing = zoom > 1.55 ? "\n" : "     ";
        details.Children.Add(Line($"日出  {SunTime(day.Sunrise)}{spacing}日落  {SunTime(day.Sunset)}"));
        if(_vm.Report is {} w && w.MorningIndex>=0 && day.Date==w.Hours[w.MorningIndex].Time.Date)
        {
            var morning=w.Hours[w.MorningIndex];
            string time=$"{w.DateTag(morning.Time)} {morning.Time:HH:mm}";
            var jump=ButtonFor("查看"+time+"的风速",double.NaN);
            jump.MinHeight=38;
            jump.Padding=new Thickness(6,6,6,6);
            var caption=Line("查看"+time+"的风速");
            caption.TextAlignment=TextAlignment.Center;
            jump.Content=caption;
            jump.Background=SelectedFill;
            ToolTipService.SetToolTip(jump,"查看风速 (Ctrl+M)，按 Esc 返回");
            jump.Click+=(_,_)=>{
                _dayPopup.Hide();
                DispatcherQueue.TryEnqueue(()=>GoToMorning(_days[1]));
            };
            details.Children.Add(jump);
        }
        return details;
    }

    private static string SunTime(DateTime? time) => time?.ToString("HH:mm") ?? "--:--";
}
