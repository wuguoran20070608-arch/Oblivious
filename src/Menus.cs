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
    private long _searchSession;
    private bool SearchFocused()
    {
        if(_closed || Root.XamlRoot==null)return false;
        for(DependencyObject? item=Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(Root.XamlRoot) as DependencyObject;
            item!=null;item=VisualTreeHelper.GetParent(item))
            if(item==Search)return true;
        return false;
    }
    private void BeginSearch()
    {
        if (_closed)return;
        if (_places.IsOpen) { SearchFromPlaces(); return; }
        if (_navOpen) CloseWeatherNav(false);
        if (!SearchFocused()) Search.Focus(FocusState.Keyboard);
        _=SearchAsync(Search.Text.Trim(),false);
    }
    private async void TypeSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        CancelLocation();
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
        {
            if (PlaceIndex.NeedsChoice(q, list)) sender.IsSuggestionListOpen = true;
            else Choose(list[0]);
        }
        else await SearchAsync(q, true);
    }

    private void Choose(City city)
    {
        CancelLocation();
        DismissSearch();
        Search.Text = "";
        Search.ItemsSource = null;
        _suggested = "";
        _places.Hide();
        if (_preview != null) SetPreview(null);
        Scroller.Focus(FocusState.Programmatic);
        _ = LoadCityAsync(city);
    }

    private async Task SearchAsync(string query, bool submit)
    {
        var session=++_searchSession;
        _searchRequest?.Cancel();
        bool Valid()=>!_closed && session==_searchSession && Search.Text.Trim()==query && SearchFocused() && !_navOpen;
        if(!Valid()) return;
        _suggested = "";
        Search.ItemsSource = null;
        if(query.Length==0)
        {
            Search.ItemsSource=_vm.Prefs.Stars.Concat(Popular).DistinctBy(c=>c.Id).Take(9).ToArray();
            Search.IsSuggestionListOpen=true;
            return;
        }
        using var request = new CancellationTokenSource();
        _searchRequest = request;
        var ct = request.Token;
        try
        {
            if (!submit) await Task.Delay(320, ct);
            var items = await
#if VERIFY
                (_testLookup?.Invoke(query,ct) ??
#endif
                 _vm.Data.SearchAsync(query, ct)
#if VERIFY
                )
#endif
                ;
            if (ct.IsCancellationRequested || request!=_searchRequest || !Valid()) return;
            if (submit && items.Length > 0 && !PlaceIndex.NeedsChoice(query,items)) { Choose(items[0]); return; }
            _suggested = query;
            Search.ItemsSource = items.Length > 0 ? items : new[] { "没有找到地点，请换个名称" };
            Search.IsSuggestionListOpen = true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (HttpRequestException error)
        {
            if (!ct.IsCancellationRequested && request==_searchRequest && Valid())
            {
                Search.ItemsSource = new[] { "地点查询失败，" + RetryHint(error) };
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

    private static Style MenuStyle(string key) => (Style)Application.Current.Resources[key];
    private double MenuHeight => Math.Clamp(Root.ActualHeight - TopBar.ActualHeight - 76, 180, 680);

    private void BuildOptions()
    {
        var host = new StackPanel
        {
            Width = Math.Clamp(Root.ActualWidth - 100, 244, 312),
            Spacing = 8, Padding = new Thickness(0, 0, 8, 0),
            RequestedTheme = Root.RequestedTheme
        };
        var heading = new TextBlock { Text = "设置", Style = MenuStyle("PanelTitle"), Margin = new Thickness(0, 0, 0, 4) };
        AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        host.Children.Add(heading);
        double scale = TextScale;
        void Row(string label, Control input)
        {
            var row = new Grid { ColumnSpacing = 12, RowSpacing = 4, MinHeight = 36 };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var caption = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            At(row, caption, 0);
            if (input is ComboBox && host.Width < 240 * scale)
            {
                row.RowDefinitions.Add(new() { Height = GridLength.Auto });
                row.RowDefinitions.Add(new() { Height = GridLength.Auto });
                input.HorizontalAlignment = HorizontalAlignment.Stretch;
                At(row, input, 0, 1);
            }
            else
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                if (input is ComboBox) input.Width = 156 + 70 * (scale - 1);
                At(row, input, 1);
            }
            AutomationProperties.SetName(input, label);
            AutomationProperties.SetLabeledBy(input, caption);
            host.Children.Add(row);
        }
        void Hint(string text) => host.Children.Add(new TextBlock { Text = text, Style = MenuStyle("MenuCaption") });
        void Divide() => host.Children.Add(new Border { Style = MenuStyle("MenuDivider") });
        void Select(string label, string[] values, int initial, Action<int> change)
        {
            var picker = new ComboBox { ItemsSource = values, SelectedIndex = initial };
            picker.SelectionChanged += (_, _) =>
            {
                if (_closed || picker.SelectedIndex < 0) return;
                change(picker.SelectedIndex);
                SaveSettings();
            };
            Row(label, picker);
        }
        void Switch(string label, bool initial, Action<bool> change)
        {
            var toggle = new ToggleSwitch { IsOn = initial, OnContent = "开", OffContent = "关", MinWidth = 0 };
            toggle.Toggled += (_, _) => { if (!_closed) change(toggle.IsOn); };
            Row(label, toggle);
        }

        var prefs = _vm.Prefs;
        Select("外观", ["跟随系统", "浅色", "深色"], (int)prefs.Theme, index =>
        {
            prefs.Theme = (ElementTheme)index;
            host.RequestedTheme = Root.RequestedTheme = prefs.Theme;
        });
        Select("温度单位", ["摄氏度 °C", "华氏度 °F"], prefs.Fahrenheit ? 1 : 0, index =>
        {
            prefs.Fahrenheit = index == 1;
            WeatherText(); DrawHours(); DrawWeek(); DrawDetails(); LayoutExtensions();
        });
        Switch("每 15 分钟刷新", prefs.AutoRefresh, value => { prefs.AutoRefresh = value; SaveSettings(); });
        Divide();
        Select("天气动效", ["标准", "轻量", "关闭"], (int)prefs.Quality, index =>
        {
            prefs.Quality = (MotionQuality)index;
            LayoutAtlas(); AnimateScene(); SyncPrecipitationMotion();
        });
        if (!AnimationAllowed) Hint("Windows 已关闭动画，当前显示静态场景。");
        Select("场景光影", ["标准", "节能", "精细"], (int)prefs.Illumination, index =>
        {
            prefs.Illumination = (LightQuality)index;
            AnimateScene();
        });
        Switch("显示旅行者", prefs.ShowPerson, SetPerson);
        Switch("环境音", prefs.Ambient, ToggleSound);
        var action = _preview == null ? "进入场景演示" : "退出场景演示";
        var change = new Button
        {
            Content = action, HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 36, Margin = new Thickness(0, 4, 0, 0)
        };
        AutomationProperties.SetName(change, action);
        change.Click += (_, _) => { _options.Hide(); SetPreview(_preview == null ? "day" : null); };
        host.Children.Add(change);
        Divide();
        Hint("Ctrl+F 搜索地点　Ctrl+M 明早风速");
        Hint("F6 天气导航　F5 刷新　·　Oblivious 3.4");
        _options.Content = new ScrollViewer
        {
            MaxHeight = MenuHeight, Content = host, IsTabStop = false,
            HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
    }
}
