using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;
using Oblivious.Core;
using System.Net.Http;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async void TypeSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        await SearchAsync(sender.Text.Trim(), false);
    }

    private async void SubmitSearch(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is City city)
        {
            Choose(city);
            return;
        }
        var q = sender.Text.Trim();
        if (args.ChosenSuggestion != null || q.Length == 0) return;
        if (_suggested == q && sender.ItemsSource is City[] { Length: > 0 } list)
            Choose(list[0]);
        else await SearchAsync(q, true);
    }

    private void Choose(City city)
    {
        _searchRequest?.Cancel();
        Search.IsSuggestionListOpen = false;
        Search.Text = "";
        Search.ItemsSource = null;
        _suggested = "";
        _places.Hide();
        Scroller.Focus(FocusState.Programmatic);
        _ = LoadCityAsync(city);
    }

    private async Task SearchAsync(string query, bool submit)
    {
        _searchRequest?.Cancel();
        _suggested = "";
        Search.ItemsSource = null;
        if(query.Length==0)
        {
            Search.ItemsSource=_vm.Prefs.Stars.Concat(Popular).DistinctBy(c=>c.Key).Take(9).ToArray();
            Search.IsSuggestionListOpen=true;
            return;
        }
        using var request = new CancellationTokenSource();
        _searchRequest = request;
        var ct = request.Token;
        try
        {
            if (!submit) await Task.Delay(320, ct);
            var items = await _vm.Data.SearchAsync(query, ct);
            if (ct.IsCancellationRequested || Search.Text.Trim() != query) return;
            if (submit && items.Length > 0) { Choose(items[0]); return; }
            _suggested = query;
            Search.ItemsSource = items.Length > 0 ? items : new[] { "没有找到城市，请换个名称" };
            Search.IsSuggestionListOpen = true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (HttpRequestException)
        {
            if (!ct.IsCancellationRequested)
            {
                Search.ItemsSource = new[] { "城市查询失败，请检查网络" };
                Search.IsSuggestionListOpen = true;
            }
        }
        finally { if (_searchRequest == request) _searchRequest = null; }
    }

    private static TextBlock Text(string value, double size = 14, bool bold = false,
        HorizontalAlignment align = HorizontalAlignment.Left)
    {
        return new TextBlock { Text = value, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis };
    }

    private static Button ButtonFor(string name, double height = 32)
    {
        var button = new Button { Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6,0,6,0),
            Height = height, CornerRadius = new CornerRadius(6) };
        AutomationProperties.SetName(button, name);
        return button;
    }

    private void BuildPlaces()
    {
        var host = new StackPanel { Spacing = 6, Width = 262, RequestedTheme = Root.RequestedTheme };
        host.Children.Add(Text("我的城市", 18, true));
        if (_vm.Prefs.Stars.Count == 0)
            host.Children.Add(new TextBlock { Text = "点击城市名旁的星标即可收藏。", FontSize = 13, Foreground = Muted,
                Margin = new Thickness(0,6,0,8), TextWrapping = TextWrapping.Wrap });
        else
        {
            var list = new StackPanel { Spacing = 2 };
            foreach (var city in _vm.Prefs.Stars)
            {
                var row = ButtonFor(city.Label, 36);
                row.HorizontalContentAlignment = HorizontalAlignment.Left;
                var name = Text(city.Label);
                if (city.Key == _vm.Prefs.Current.Key) name.Foreground = Accent;
                row.Content = name;
                row.Click += (_, _) => Choose(city);
                list.Children.Add(row);
            }
            host.Children.Add(new ScrollViewer { MaxHeight = Math.Clamp(Root.ActualHeight - 350, 84, 226), Content = list });
        }
        host.Children.Add(new Border { Background = Divider, Height = 1, Margin = new Thickness(0,3,0,4) });
        host.Children.Add(Text("常用城市", 14, true));
        var popular = new Grid { RowSpacing = 4, ColumnSpacing = 4 };
        for (int j=0; j<3; j++) popular.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i=0; i<12; i++)
        {
            if (i % 3 == 0) popular.RowDefinitions.Add(new RowDefinition());
            var city = Popular[i];
            var control = ButtonFor(city.Name);
            control.Content = city.Name;
            control.Background = Subtle;
            control.Click += (_, _) => Choose(city);
            At(popular,control,i%3,i/3);
        }
        host.Children.Add(popular);
        _places.Content = host;
    }

    private void BuildOptions()
    {
        var host = new StackPanel { Width = 280, Spacing = 12, RequestedTheme = Root.RequestedTheme };
        host.Children.Add(Text("设置", 19, true));
        void Row(string label, Control c)
        {
            var g = new Grid { ColumnSpacing = 8 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            At(g,Text(label),0);
            At(g,c,1);
            AutomationProperties.SetName(c,label);
            host.Children.Add(g);
        }
        ComboBox Select(string[] options, int index) => new() { Width = 138, ItemsSource = options, SelectedIndex = index };
        var prefs = _vm.Prefs;
        var theme = Select(["跟随系统", "浅色", "深色"], (int)prefs.Theme);
        theme.SelectionChanged += (_,_) =>
        {
            if (theme.SelectedIndex < 0) return;
            prefs.Theme = (ElementTheme)theme.SelectedIndex;
            host.RequestedTheme = Root.RequestedTheme = prefs.Theme;
            SaveSettings();
        };
        Row("外观", theme);
        var unit = Select(["摄氏度 °C", "华氏度 °F"], prefs.Fahrenheit ? 1 : 0);
        unit.SelectionChanged += (_,_) =>
        {
            prefs.Fahrenheit = unit.SelectedIndex == 1;
            WeatherText(); DrawHours(); DrawWeek(); DrawDetails(); SaveSettings();
        };
        Row("温度单位", unit);
        var update = new ToggleSwitch { IsOn = prefs.AutoRefresh, OnContent = "开", OffContent = "关", MinWidth = 0 };
        update.Toggled += (_,_) => { prefs.AutoRefresh = update.IsOn; SaveSettings(); };
        Row("每 15 分钟刷新",update);
        var motion=Select(["标准","轻量","关闭"],(int)prefs.Quality);
        motion.SelectionChanged+=(_,_) =>
        {
            if (motion.SelectedIndex<0) return;
            prefs.Quality=(MotionQuality)motion.SelectedIndex;
            AnimateScene(); SaveSettings();
        };
        Row("天气动效",motion);
        if (!AnimationAllowed)
            host.Children.Add(Text("Windows 已关闭动画，当前显示静态场景。",12));
        ToggleSwitch Switch(bool value) => new() { IsOn=value,OnContent="开",OffContent="关",MinWidth=0 };
        var person=Switch(prefs.ShowPerson);
        person.Toggled+=(_,_)=>SetPerson(person.IsOn);
        Row("显示旅行者",person);
        var audio=Switch(prefs.Ambient);
        audio.Toggled+=(_,_)=>ToggleSound(audio.IsOn);
        Row("环境音",audio);
        host.Children.Add(new Border { Background=Divider,Height=1 });
        var change=ButtonFor("场景演示",36);
        change.Content=_preview==null?"进入场景演示":"退出场景演示";
        change.Background=Subtle;
        change.Click+=(_,_)=>{ _options.Hide(); SetPreview(_preview==null?"day":null); };
        host.Children.Add(change);
        var keys=Text("Ctrl+F 搜索城市    Ctrl+M 明早风速",12);
        keys.TextTrimming=TextTrimming.None;keys.TextWrapping=TextWrapping.Wrap;
        host.Children.Add(keys);
        var hint=Text("Oblivious 3.0   ·   环境音在后台静音。",12);
        hint.TextTrimming=TextTrimming.None;hint.TextWrapping=TextWrapping.Wrap;
        hint.Opacity=.78;
        host.Children.Add(hint);
        _options.Content = new ScrollViewer { MaxHeight = Math.Max(285, Root.ActualHeight - 124), Content = host };
    }
}
