using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCL.Cyrene;

/// <summary>所有种子的收藏夹、备注与探险时间线。</summary>
public sealed class WindowSeedJournal : Window
{
    private static readonly Brush Bg = Solid("#121017");
    private static readonly Brush Panel = Solid("#1D1922");
    private static readonly Brush Panel2 = Solid("#29222E");
    private static readonly Brush Line = Solid("#443447");
    private static readonly Brush Ink = Solid("#F5EDF3");
    private static readonly Brush Muted = Solid("#B6A4B3");
    private static readonly Brush Pink = Solid("#F078AC");

    private readonly TextBox _search = new();
    private readonly CheckBox _starOnly = new();
    private readonly ListBox _list = new();
    private readonly TextBlock _title = new();
    private readonly TextBlock _meta = new();
    private readonly TextBox _note = new();
    private readonly Button _star = new();
    private readonly StackPanel _pins = new();
    private readonly StackPanel _timeline = new();
    private readonly TextBlock _status = new();
    private SeedJournalEntry? _selected;
    private bool _loading;

    public WindowSeedJournal()
    {
        Title = "昔涟手账";
        Width = 1060;
        Height = 720;
        MinWidth = 860;
        MinHeight = 570;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Bg;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Foreground = Ink;

        var root = new Grid { Margin = new Thickness(22) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(Header());

        var body = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(330) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);
        root.Children.Add(body);
        body.Children.Add(BuildLibrary());
        var details = BuildDetails();
        Grid.SetColumn(details, 1);
        body.Children.Add(details);

        _status.Foreground = Muted;
        _status.FontSize = 12;
        _status.Margin = new Thickness(2, 12, 2, 0);
        _status.Text = "数据只保存在这台电脑的 seed-journal.json 里。";
        Grid.SetRow(_status, 2);
        root.Children.Add(_status);
        Content = root;

        _search.TextChanged += (_, _) => RefreshList();
        _starOnly.Checked += (_, _) => RefreshList();
        _starOnly.Unchecked += (_, _) => RefreshList();
        _list.SelectionChanged += (_, _) => SelectEntry((_list.SelectedItem as ListBoxItem)?.Tag as SeedJournalEntry);
        SeedJournalStore.Changed += StoreChanged;
        Closed += (_, _) => SeedJournalStore.Changed -= StoreChanged;
        Loaded += (_, _) => RefreshList();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    private UIElement Header()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "昔涟手账  ✧", FontSize = 27, FontWeight = FontWeights.SemiBold });
        titles.Children.Add(new TextBlock
        {
            Text = "收藏种子，记下坐标，也把每一次发现留在时间里。",
            Foreground = Muted, FontSize = 13, Margin = new Thickness(0, 7, 0, 0)
        });
        grid.Children.Add(titles);
        var close = Button("关闭", Close, false);
        Grid.SetColumn(close, 1);
        grid.Children.Add(close);
        return grid;
    }

    private UIElement BuildLibrary()
    {
        var card = Card();
        var layout = new Grid { Margin = new Thickness(14) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _search.Height = 36;
        _search.Padding = new Thickness(10, 0, 10, 0);
        _search.VerticalContentAlignment = VerticalAlignment.Center;
        _search.Background = Panel2;
        _search.Foreground = Ink;
        _search.CaretBrush = Ink;
        _search.BorderBrush = Line;
        _search.ToolTip = "搜索种子或备注";
        _search.Text = "";
        layout.Children.Add(_search);
        _starOnly.Content = "只看标星种子";
        _starOnly.Foreground = Muted;
        _starOnly.Margin = new Thickness(2, 12, 0, 10);
        Grid.SetRow(_starOnly, 1);
        layout.Children.Add(_starOnly);
        _list.Background = Brushes.Transparent;
        _list.BorderThickness = new Thickness(0);
        _list.Foreground = Ink;
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
        _list.ItemContainerStyle = new Style(typeof(ListBoxItem));
        _list.ItemContainerStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        _list.ItemContainerStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        _list.ItemContainerStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        _list.ItemContainerStyle.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0, 0, 0, 8)));
        Grid.SetRow(_list, 2);
        layout.Children.Add(_list);
        card.Child = layout;
        return card;
    }

    private UIElement BuildDetails()
    {
        var card = Card();
        card.Margin = new Thickness(16, 0, 0, 0);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var stack = new StackPanel { Margin = new Thickness(22) };
        _title.FontSize = 24;
        _title.FontWeight = FontWeights.SemiBold;
        _title.TextWrapping = TextWrapping.Wrap;
        stack.Children.Add(_title);
        _meta.Foreground = Muted;
        _meta.FontSize = 12;
        _meta.Margin = new Thickness(0, 7, 0, 16);
        stack.Children.Add(_meta);

        var actions = new WrapPanel();
        ConfigureButton(_star, "☆ 标星", ToggleStar, true);
        actions.Children.Add(_star);
        actions.Children.Add(Button("打开种子地图", OpenMap, false));
        actions.Children.Add(Button("导出竖版分享卡", ExportCard, false));
        actions.Children.Add(Button("生成传送路线", PlanRoute, false));
        stack.Children.Add(actions);

        stack.Children.Add(Section("旅途备注"));
        _note.Height = 105;
        _note.AcceptsReturn = true;
        _note.TextWrapping = TextWrapping.Wrap;
        _note.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _note.Background = Panel2;
        _note.Foreground = Ink;
        _note.CaretBrush = Ink;
        _note.BorderBrush = Line;
        _note.Padding = new Thickness(11);
        _note.MaxLength = 2000;
        stack.Children.Add(_note);
        var save = Button("保存备注", SaveNote, true);
        save.HorizontalAlignment = HorizontalAlignment.Left;
        save.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(save);

        stack.Children.Add(Section("地点标签"));
        stack.Children.Add(_pins);
        stack.Children.Add(Section("探险时间线"));
        stack.Children.Add(_timeline);
        scroll.Content = stack;
        card.Child = scroll;
        return card;
    }

    private void RefreshList()
    {
        if (_loading) return;
        var old = _selected;
        _loading = true;
        _list.Items.Clear();
        var query = _search.Text.Trim();
        var entries = SeedJournalStore.All().Where(e =>
            (!_starOnly.IsChecked == true || e.Starred) &&
            (query.Length == 0 || e.Seed.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             e.Note.Contains(query, StringComparison.OrdinalIgnoreCase))).ToList();
        ListBoxItem? select = null;
        foreach (var entry in entries)
        {
            var text = new StackPanel { Margin = new Thickness(11, 9, 11, 9) };
            text.Children.Add(new TextBlock
            {
                Text = (entry.Starred ? "★  " : "") + "# " + entry.Seed,
                Foreground = entry.Starred ? Pink : Ink,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            text.Children.Add(new TextBlock
            {
                Text = $"{entry.Version}  ·  {entry.Pins.Count} 个地点  ·  {entry.UpdatedAt:MM-dd HH:mm}",
                Foreground = Muted, FontSize = 11, Margin = new Thickness(0, 5, 0, 0)
            });
            var item = new ListBoxItem { Tag = entry, Content = text, ToolTip = entry.Note };
            _list.Items.Add(item);
            if (old != null && Same(old, entry)) select = item;
        }
        select ??= _list.Items.Count > 0 ? _list.Items[0] as ListBoxItem : null;
        _list.SelectedItem = select;
        if (select == null) SelectEntry(null);
        _loading = false;
    }

    private void SelectEntry(SeedJournalEntry? entry)
    {
        _selected = entry;
        _title.Text = entry == null ? "还没有收藏的种子" : (entry.Starred ? "★  " : "") + "# " + entry.Seed;
        _meta.Text = entry == null
            ? "从种子地图右上角打开手账，种子会自动出现在这里。"
            : $"Java 版 · {entry.Version}    收藏于 {entry.CreatedAt:yyyy-MM-dd}    最近写下 {entry.UpdatedAt:MM-dd HH:mm}";
        _note.Text = entry?.Note ?? "";
        _note.IsEnabled = entry != null;
        _star.Content = entry?.Starred == true ? "★ 已标星" : "☆ 标星";
        _star.IsEnabled = entry != null;
        RefreshPins();
        RefreshTimeline();
    }

    private void RefreshPins()
    {
        _pins.Children.Clear();
        if (_selected == null || _selected.Pins.Count == 0)
        {
            _pins.Children.Add(Empty("地点标签会跟着种子与版本保存。"));
            return;
        }
        foreach (var pin in _selected.Pins.OrderByDescending(p => p.UpdatedAt).Take(8))
            _pins.Children.Add(new TextBlock
            {
                Text = $"{(pin.Done ? "✓" : "◇")} {pin.Name}    {pin.Dim} · X {pin.X} · Z {pin.Z}",
                Foreground = pin.Done ? Muted : Ink,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });
    }

    private void RefreshTimeline()
    {
        _timeline.Children.Clear();
        if (_selected == null || _selected.Events.Count == 0)
        {
            _timeline.Children.Add(Empty("保存备注、添加地点、标星与导出都会留在这里。"));
            return;
        }
        foreach (var evt in _selected.Events.AsEnumerable().Reverse().Take(30))
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = evt.Time.ToString("MM-dd HH:mm"), Foreground = Pink, FontSize = 12 });
            var text = new TextBlock { Text = evt.Text, Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            _timeline.Children.Add(row);
        }
    }

    private void SaveNote()
    {
        if (_selected == null) return;
        var next = _note.Text.Trim();
        if (next == _selected.Note) { _status.Text = "备注没有变化。"; return; }
        _selected.Note = next;
        SeedJournalStore.Save(_selected, "更新了旅途备注");
        _status.Text = "备注已经写进手账。";
    }

    private void ToggleStar()
    {
        if (_selected == null) return;
        _selected.Starred = !_selected.Starred;
        SeedJournalStore.Save(_selected, _selected.Starred ? "给这颗种子点亮了星星" : "取消了种子标星");
    }

    private void OpenMap()
    {
        if (_selected == null) return;
        new WindowSeedQuery(_selected.Seed, _selected.Version) { Owner = this }.Show();
    }

    private void PlanRoute()
    {
        if (_selected == null) return;
        var pins = _selected.Pins.Where(p => !p.Done).ToList();
        if (pins.Count == 0)
        {
            _status.Text = "没有未完成的地点标签，先在地点标签里添加或取消完成状态。";
            return;
        }
        var order = new List<string> { "主世界", "下界", "末地" };
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"# 种子 {_selected.Seed} · {_selected.Version} · 传送路线");
        sb.AppendLine("# 每行是一条 /tp 指令；跨维度请先切换维度。");
        foreach (var dim in pins.Select(p => p.Dim).Distinct().OrderBy(d => { int i = order.IndexOf(d); return i < 0 ? 99 : i; }))
        {
            var group = pins.Where(p => p.Dim == dim).ToList();
            int cx = 0, cz = 0;
            sb.AppendLine($"# —— {dim} ——");
            while (group.Count > 0)
            {
                var next = group.OrderBy(p => Math.Pow(p.X - cx, 2) + Math.Pow(p.Z - cz, 2)).First();
                sb.AppendLine($"/tp @s {next.X} 128 {next.Z}  # {next.Name}（距离约 {Math.Round(Math.Sqrt(Math.Pow(next.X - cx, 2) + Math.Pow(next.Z - cz, 2)))} 格）");
                cx = next.X; cz = next.Z;
                group.Remove(next);
            }
        }
        string route = sb.ToString();
        try { Clipboard.SetText(route); } catch { }
        _status.Text = $"已生成 {pins.Count} 个未完成地点的传送路线并复制到剪贴板。";
        MessageBox.Show(this, route, "传送路线", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ExportCard()
    {
        if (_selected == null) return;
        SaveNote();
        try
        {
            var file = SeedJournalShare.SaveWithDialog(_selected, null, this);
            if (file != null) _status.Text = "分享卡已保存：" + file;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "导出分享卡", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StoreChanged()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(StoreChanged); return; }
        if (_selected != null) _selected = SeedJournalStore.All().FirstOrDefault(e => Same(e, _selected));
        RefreshList();
        SelectEntry(_selected);
    }

    private static bool Same(SeedJournalEntry a, SeedJournalEntry b) =>
        string.Equals(a.Seed, b.Seed, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.Version, b.Version, StringComparison.OrdinalIgnoreCase);

    private static Border Card() => new()
    {
        Background = Panel, BorderBrush = Line, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(15)
    };

    private static TextBlock Section(string text) => new()
    {
        Text = text, Foreground = Pink, FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 24, 0, 10)
    };

    private static TextBlock Empty(string text) => new()
    { Text = text, Foreground = Muted, TextWrapping = TextWrapping.Wrap };

    private Button Button(string text, Action action, bool primary)
    {
        var button = new Button();
        ConfigureButton(button, text, action, primary);
        return button;
    }

    private static void ConfigureButton(Button button, string text, Action action, bool primary)
    {
        button.Content = text;
        button.Height = 34;
        button.Padding = new Thickness(14, 0, 14, 0);
        button.Margin = new Thickness(0, 0, 8, 8);
        button.Background = primary ? Pink : Panel2;
        button.Foreground = primary ? Brushes.White : Ink;
        button.BorderBrush = primary ? Pink : Line;
        button.Cursor = Cursors.Hand;
        button.Click -= ButtonClick;
        button.Click += ButtonClick;
        void ButtonClick(object sender, RoutedEventArgs e) => action();
    }

    private static Brush Solid(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
