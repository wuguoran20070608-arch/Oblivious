using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

internal sealed record PlaceChoice(City City, string Title, string Detail, bool Selected)
{
    public Visibility Mark => Selected ? Visibility.Visible : Visibility.Collapsed;
    public string Description => City.Name + "，" + Detail + (Selected ? "，当前地点" : "");
}

public sealed partial class MainWindow
{
    private City? _samplePlace;
    private bool _browsingArt;
    private Grid? _placeHost;
    private City SceneCity => _preview != null && _samplePlace != null
        ? _samplePlace : _vm.Report?.City ?? _vm.Target;

    private string PlaceLabel(City city)
    {
        if (PlaceIndex.For(city) is not { WholeCity: false } area) return city.Name;
        double width = Root.ActualWidth / TextScale;
        if (width < 900 && area.District.EndsWith("自治县", StringComparison.Ordinal))
            return area.District[..2] + "县";
        return width < 625 ? area.District : city.Name;
    }

    private bool _quickSwitch;

    private void SetupPlaces()
    {
        SetupLocation();
        Cities.Flyout = _places;
        _places.Opening += (_, _) =>
        {
            DismissSearch();
            if (_resumeLocation && _placeHost != null)
            {
                _resumeLocation = false;
                _placeHost.MaxHeight = MenuHeight;
                return;
            }
            BuildPlaces();
            if (_quickSwitch && PlaceIndex.For(SceneCity) is {} current &&
                PlaceIndex.CityEntry(current.Parent) is {} parent)
                ShowDistricts(parent.City);
            _quickSwitch = false;
        };
        _places.Closed += (_, _) => { _browsingArt = false; };
        PlaceCaption.Click += (_, _) =>
        {
            _browsingArt = _preview != null;
            _quickSwitch = true;
            _places.ShowAt(PlaceCaption);
        };
        _places.Content = new StackPanel();
        PlaceCaption.SizeChanged += (_, _) => UpdateSummary();
    }

    private TextBlock PlaceNote(string text) => new() { Text = text, FontSize = 12,
        Style = MenuStyle("MenuCaption"), Margin = new Thickness(5, 1, 6, 4) };

    private void SetPage(StackPanel host)
    {
        if (_placeHost == null) return;
        _placeHost.Children.Clear();
        _placeHost.Children.Add(new ScrollViewer
        {
            IsTabStop = false, HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = host
        });
    }

    private void BuildPlaces()
    {
        _placeHost = new Grid { MaxHeight = MenuHeight, Width = Math.Clamp(Root.ActualWidth - 120, 228, 314),
            RequestedTheme = Root.RequestedTheme };
        _places.Content = _placeHost;
        _placeHost.PreviewKeyDown += PlaceKeyDown;
        if (_locateOnOpen) ShowLocationProgress();
        else ShowCities();
    }

    private static Button MenuButton(string name, double minimum = 32)
    {
        var button = ButtonFor(name, double.NaN);
        button.MinHeight = minimum;
        button.Padding = new Thickness(6, 5, 6, 5);
        return button;
    }

    private void ShowCities()
    {
        var host = new StackPanel { Spacing = 6, Padding = new Thickness(0,0,8,0) };
        host.Children.Add(new TextBlock { Text = _browsingArt ? "选择演示风景" : "我的地点", Style = MenuStyle("PanelTitle") });
        if (!_browsingArt)
        {
            var locate = MenuButton("使用当前位置", 40);
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new());
            At(row, new FontIcon { Glyph = "\uE81D", FontSize = 16, Foreground = Accent, IsTextScaleFactorEnabled = false }, 0);
            At(row, new TextBlock { Text = "使用当前位置", Style = MenuStyle("BodyStrongTextBlockStyle"),
                TextWrapping = TextWrapping.Wrap }, 1);
            locate.Content = row;
            locate.Background = Subtle;
            locate.Click += async (_, _) => await FindDistrict();
            host.Children.Add(locate);
            host.Children.Add(PlaceNote("只定位一次，在本机判断。天气查询仅使用选定城市或区县的代表坐标。"));
            foreach (var city in _vm.Prefs.Stars.Take(4))
                host.Children.Add(PlaceRow(city, city.Name, PlaceIndex.For(city)?.Landmark ?? city.Region));
            if (_vm.Prefs.Stars.Count > 4)
            {
                var more = MenuButton("查看全部收藏");
                more.Content = $"全部收藏（{_vm.Prefs.Stars.Count}）";
                more.Click += (_, _) => ShowList("全部收藏", _vm.Prefs.Stars);
                host.Children.Add(more);
            }
        }
        else
            host.Children.Add(PlaceNote("仅切换演示背景，不改变实况地点和收藏。"));
        host.Children.Add(new Border { Style = MenuStyle("MenuDivider") });
        host.Children.Add(Text("热门城市与区县", 14, true));
        var popular = new Grid { RowSpacing = 4, ColumnSpacing = 4 };
        int columns=TextScale>1.8?2:3;
        for (int j = 0; j < columns; j++) popular.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < Popular.Count; i++)
        {
            if (i % columns == 0) popular.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            var city = Popular[i];
            var button = MenuButton(city.Name + "，选择区县", 36);
            var label = Text(city.Name);
            label.TextWrapping=TextWrapping.Wrap;
            label.TextAlignment=TextAlignment.Center;
            if (city.Id == SceneCity.Id || PlaceIndex.For(SceneCity)?.Parent == city.Name) label.Foreground = Accent;
            button.Content = label;
            button.Background = Subtle;
            button.Click += (_, _) => ShowDistricts(city);
            At(popular, button, i % columns, i / columns);
        }
        host.Children.Add(popular);
        if (_browsingArt)
        {
            var lake = MenuButton("经典山湖");
            lake.Content = "经典山湖";
            lake.Click += (_, _) => SelectPlace(new City("经典山湖", "", "", 0, 0));
            host.Children.Add(lake);
        }
        host.Children.Add(new HyperlinkButton { Content = "区界 © OpenStreetMap 贡献者",
            NavigateUri = new Uri("https://www.openstreetmap.org/copyright"), FontSize = 12, Padding = new Thickness(4) });
        SetPage(host);
    }

    private void ShowDistricts(City city, City[]? nearby = null, Action? back = null)
    {
        var areas = PlaceIndex.Children(city.Name).Select(e => e.City).ToArray();
        if (areas.Length == 0) { SelectPlace(city); return; }
        var matches = nearby?.Where(c => PlaceIndex.For(c)?.Parent == city.Name).ToArray() ?? [];
        string? hint = matches.Length > 0 && matches.Length < areas.Length
            ? $"已将定位范围内的 {matches.Length} 个区县排在前面。" : null;
        ShowList(city.Name, new[] { city }.Concat(matches).Concat(areas).DistinctBy(c => c.Id), hint, back);
    }

    private Button PlaceRow(City city, string title, string subtitle)
    {
        var button = MenuButton(city.Name + "，" + subtitle, 38);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var label = Text(title);
        if (city.Id == SceneCity.Id) { label.Foreground = Accent; button.Background = Subtle; }
        double room = ((_placeHost?.Width ?? 314) - 34) / TextScale;
        bool stack = title.Length * 14 > room * .54 || subtitle.Length * 12 > room * .46;
        var symbol = Text(subtitle, 12, false, stack ? HorizontalAlignment.Left : HorizontalAlignment.Right);
        symbol.Foreground = Muted;
        if (stack)
        {
            label.TextWrapping = symbol.TextWrapping = TextWrapping.Wrap;
            label.MaxLines = symbol.MaxLines = 2;
            button.Content = new StackPanel { Spacing = 1, Children = { label, symbol } };
        }
        else
        {
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            At(grid, label, 0);
            At(grid, symbol, 1);
            button.Content = grid;
        }
        ToolTipService.SetToolTip(button, city.Name + "  ·  " + subtitle);
        button.Click += (_, _) => SelectPlace(city);
        return button;
    }

    private void ShowList(string title, IEnumerable<City> cities, string? hint = null, Action? onBack = null)
    {
        if (_placeHost == null) return;
        var back = MenuButton(onBack == null ? "返回城市列表" : "返回，" + title, 38);
        back.HorizontalContentAlignment = HorizontalAlignment.Left;
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        nav.Children.Add(new FontIcon { Glyph = "\uE72B", FontSize = 14 });
        var caption = Text(title, 17, true);
        caption.MaxWidth = _placeHost.Width-54;
        caption.TextWrapping = TextWrapping.Wrap;
        nav.Children.Add(caption);
        back.Content = nav;
        back.Click += (_, _) => { if (onBack == null) ShowManualPlaces(); else onBack(); };

        // ListView receives a finite viewport and owns all vertical scrolling on this page.
        var page = new Grid { RowSpacing = 4 };
        page.RowDefinitions.Add(new() { Height = GridLength.Auto });
        page.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        page.Children.Add(back);
        var selected = SceneCity.Id;
        var list = new ListView
        {
            IsItemClickEnabled = true, SelectionMode = ListViewSelectionMode.None,
            ItemTemplate = (DataTemplate)Root.Resources["PlaceChoiceTemplate"],
            Header = hint == null ? null : PlaceNote(hint),
            ItemsSource = cities.Select(city =>
            {
                var area = PlaceIndex.For(city);
                string name = area != null && area.Parent == title ? area.WholeCity ? "全市" : area.District : city.Name;
                if (onBack != null && area is { WholeCity: true } && area.Parent != title)
                    name = city.Name + " · 全市";
                return new PlaceChoice(city, name, area?.Landmark ?? city.Region, city.Id == selected);
            }).ToArray()
        };
        AutomationProperties.SetName(list, title);
        list.ItemClick += (_, e) => { if (e.ClickedItem is PlaceChoice row) SelectPlace(row.City); };
        list.ContainerContentChanging += (_, e) =>
        {
            if (!e.InRecycleQueue && e.Item is PlaceChoice row)
                AutomationProperties.SetName(e.ItemContainer, row.Description);
        };
        At(page, list, 0, 1);
        _placeHost.Children.Clear();
        _placeHost.Children.Add(page);
        back.Focus(FocusState.Programmatic);
    }

    private void SelectPlace(City city)
    {
        if (!_browsingArt || _preview == null) { Choose(city); return; }
        _samplePlace = city;
        _places.Hide();
        AnimateScene();
    }

}
