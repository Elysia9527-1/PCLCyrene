using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace PCL.Cyrene;

/// <summary>
/// 种子地图：把 Chunkbase 的种子地图内嵌进来，外面套一层深色外壳（和参考视频里的「种子地图」同款布局）。
/// 独立窗口，带系统的最小化 / 最大化 / 关闭。
/// </summary>
public class WindowSeedQuery : Window
{
    // ——— 配色：深色面板 + 昔涟粉 ———
    private static readonly Brush Bg = Solid("#0F1015");
    private static readonly Brush Glass = new SolidColorBrush(Color.FromArgb(0xE2, 0x17, 0x19, 0x20));
    private static readonly Brush GlassDeep = new SolidColorBrush(Color.FromArgb(0xF0, 0x0F, 0x10, 0x15));
    private static readonly Brush Panel = Solid("#171920");
    private static readonly Brush Panel2 = Solid("#212431");
    private static readonly Brush Rail = Solid("#0B0C11");
    private static readonly Brush Line = Solid("#2B2F3C");
    private static readonly Brush TextBrush = Solid("#E9EAF0");
    private static readonly Brush Dim = Solid("#8B8F9E");
    private static readonly Brush Panel3 = Solid("#2A2E3C");
    private static readonly Brush Pink = Solid("#E85A93");
    private static readonly Brush PinkDeep = Solid("#D8437E");
    private static readonly Brush PinkDim = Solid("#3A2331");

    private readonly TextBox _seed = new();
    private readonly TextBox _coordX = new();
    private readonly TextBox _coordZ = new();
    private readonly WebView2 _web = new();
    private readonly Grid _mapArea = new();
    private readonly Border _placeholder = new();
    private readonly TextBlock _placeholderHint = new();
    private readonly TextBlock _placeholderTime = new();
    private readonly StackPanel _placeholderActions = new();
    private bool _uiLoaded;
    private bool _panelOpenSaved = true;
    private readonly TextBlock _status = new();
    private readonly TextBlock _dimHint = new();
    private readonly TextBlock _meta = new();
    private readonly TextBlock _verText = new();
    private readonly TextBlock _depthText = new();
    private readonly TextBlock _editionText = new();
    private Border _editionBorder = new();
    private readonly System.Collections.Generic.List<(string Name, Action Act)> _editionItems = new();
    private int _editionIndex;
    private Border _verBorder = new();
    private readonly System.Collections.Generic.List<(string Name, Action Act)> _verItems = new();
    private readonly Grid _overlay = new();
    private int _layerMode;
    private bool _panelAutoHidden;
    private StackPanel _barRight;
    private readonly Button[] _modeChips = new Button[3];
    private readonly Canvas _overlayCanvas = new();
    private readonly System.Collections.Generic.List<(string Name, Action Act)> _depthItems = new();
    private Border _depthBorder = new();
    private readonly Border _panelHost = new();
    private readonly StackPanel _markerList = new();
    private readonly TextBox _markerName = new();
    private readonly TextBlock _cursorText = new();
    private readonly TextBlock _centerText = new();
    private readonly TextBlock _areaText = new();
    private readonly TextBlock _panelSeed = new();
    private readonly TextBlock _panelVersion = new();
    private readonly TextBlock _dimText = new();
    private readonly System.Collections.Generic.List<SeedJournalPin> _markers = new();
    private readonly TextBox _journalNote = new();
    private readonly StackPanel _journalTimeline = new();
    private readonly TextBlock _journalStarText = new();
    private SeedJournalEntry? _journalEntry;
    private string _journalKey = "";
    private DispatcherTimer _hoverTimer;
    private readonly TextBlock _mapCoord = new();
    private bool _i18nLogged;
    private bool _hoverIn;
    private double _hoverFx;
    private double _hoverFy;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct CursorPoint
    {
        public int X;
        public int Y;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out CursorPoint p);
    private bool _panelBuilt;
    private readonly Border[] _dimTabs = new Border[3];
    private readonly Button[] _dimButtons = new Button[3];

    private int _versionIndex;
    private int _depthIndex;
    private int _dimIndex;
    private bool _initStarted;
    private bool _webReady;
    private string _loadedUrl = "";
    private DateTime _navStarted = DateTime.Now;
    private long _navTicks = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static Brush LoadCyreneBackground()
    {
        var names = new System.Collections.Generic.List<string>();
        var entry = System.Reflection.Assembly.GetEntryAssembly();
        if (entry != null) names.Add(entry.GetName().Name);
        names.Add("Plain Craft Launcher 2");
        names.Add("PCL.Cyrene");

        var files = new[] { "Images/cyrene-bg.jpg", "Images/cyrene-bg.png" };
        foreach (var name in names)
        {
            foreach (var file in files)
            {
                try
                {
                    var uri = new Uri($"pack://application:,,,/{name};component/{file}", UriKind.Absolute);
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.UriSource = uri;
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.EndInit();
                    if (img.PixelWidth > 0)
                    {
                        Log("bg ok " + name + " / " + file + " " + img.PixelWidth + "x" + img.PixelHeight);
                        return new ImageBrush(img) { Stretch = Stretch.UniformToFill, Opacity = 0.50 };
                    }
                }
                catch { }
            }
        }

        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri("Images/cyrene-bg.jpg", UriKind.Relative);
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.EndInit();
            if (img.PixelWidth > 0)
            {
                Log("bg ok relative");
                return new ImageBrush(img) { Stretch = Stretch.UniformToFill, Opacity = 0.50 };
            }
        }
        catch { }

        Log("bg failed");
        return Bg;
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private static Brush Solid(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    private static readonly string[] BlockedHosts =
    {
        "googlesyndication.com", "doubleclick.net", "google-analytics.com", "googletagmanager.com",
        "adservice.google.com", "pagead2.googlesyndication.com", "amazon-adsystem.com", "criteo.com",
        "criteo.net", "taboola.com", "outbrain.com", "pubmatic.com", "rubiconproject.com",
        "scorecardresearch.com", "quantserve.com", "hotjar.com", "cloudflareinsights.com",
        "adnxs.com", "casalemedia.com", "yieldmo.com", "moatads.com", "serving-sys.com"
    };

    private static readonly (string Name, string Platform)[] Versions =
    {
        ("1.21.x", "java_1_21"),
        ("1.20.x", "java_1_20"),
        ("1.19.x", "java_1_19"),
        ("1.18.x", "java_1_18"),
        ("1.17.x", "java_1_17"),
        ("1.16.x", "java_1_16"),
        ("1.15.x", "java_1_15"),
        ("1.14.x", "java_1_14"),
        ("1.13.x", "java_1_13"),
        ("1.12 及更早", "java_1_12")
    };

    private static readonly (string Name, string Platform)[] BedrockVersions =
    {
        ("26.70 - 26.71", "bedrock_26_70"),
        ("26.60 - 26.66", "bedrock_26_60"),
        ("26.50 - 26.52", "bedrock_26_50"),
        ("26.30 - 26.45", "bedrock_26_30"),
        ("26.0 - 26.23", "bedrock_26_0"),
        ("1.21.120 - 1.21.132", "bedrock_1_21_120"),
        ("1.21.111 - 1.21.114", "bedrock_1_21_110"),
        ("1.21.90 - 1.21.101", "bedrock_1_21_90"),
        ("1.21.60 - 1.21.84", "bedrock_1_21_60"),
        ("1.21.50", "bedrock_1_21_50"),
        ("1.21 - 1.21.40", "bedrock_1_21"),
        ("1.20.60 - 1.20.81", "bedrock_1_20_60"),
        ("1.20.0 - 1.20.51", "bedrock_1_20"),
        ("1.19", "bedrock_1_19"),
        ("1.18", "bedrock_1_18"),
        ("1.17", "bedrock_1_17"),
        ("1.16", "bedrock_1_16"),
        ("1.14", "bedrock_1_14")
    };

    private static readonly string[] Editions = { "Java 版", "基岩版" };

    private (string Name, string Platform)[] CurrentVersions => _editionIndex == 1 ? BedrockVersions : Versions;

    private string EditionName => Editions[Math.Clamp(_editionIndex, 0, Editions.Length - 1)];

    private string CurrentVersionName => CurrentVersions[Math.Clamp(_versionIndex, 0, CurrentVersions.Length - 1)].Name;

    private string JournalVersionKey => _editionIndex == 1 ? "基岩版 " + CurrentVersionName : CurrentVersionName;

    private static readonly string[] Dimensions = { "主世界", "下界", "末地" };
    private static readonly string[] DimensionParams = { "overworld", "nether", "end" };
    private static readonly string[] Depths = { "地表 · Y=128", "浅层 · Y=64", "洞穴 · Y=16", "深层 · Y=-32" };
    private static readonly int[] DepthY = { 128, 64, 16, -32 };
    private static readonly double[] DepthVeil = { 0, 0.10, 0.22, 0.34 };

    public WindowSeedQuery()
    {
        Title = "种子地图 · 昔涟";
        var work = SystemParameters.WorkArea;
        Width = Math.Min(1720, work.Width * 0.94);
        Height = Math.Min(940, work.Height * 0.94);
        MinWidth = 1000;
        MinHeight = 640;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Bg;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Foreground = TextBrush;

        var shell = new Grid();
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _overlay.Background = Brushes.Transparent;
        _overlay.Visibility = Visibility.Collapsed;
        _overlay.MouseLeftButtonUp += (_, e) =>
        {
            // 只有点在空白背板上才关；点菜单项交给菜单自己处理
            if (ReferenceEquals(e.OriginalSource, _overlay)) CloseOverlay();
        };
        _overlay.Children.Add(_overlayCanvas);
        Grid.SetColumn(_overlay, 0);
        System.Windows.Controls.Panel.SetZIndex(_overlay, 60);

        var main = new Grid { Margin = new Thickness(18, 14, 18, 10) };
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        main.Children.Add(BuildHeader());
        var mapCard = BuildMapCard();
        Grid.SetRow(mapCard, 1);
        main.Children.Add(mapCard);

        _status.Text = "第一次打开要等一两秒，Chunkbase 那边在算地形。";
        _status.Foreground = Dim;
        _status.FontSize = 11;
        _status.Margin = new Thickness(2, 8, 2, 0);
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetRow(_status, 2);
        main.Children.Add(_status);

        _panelHost.Visibility = Visibility.Collapsed;
        _panelHost.Margin = new Thickness(14, 14, 18, 10);
        _panelHost.VerticalAlignment = VerticalAlignment.Stretch;

        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(main, 0);
        shell.Children.Add(main);
        Grid.SetColumn(_panelHost, 1);
        shell.Children.Add(_panelHost);
        shell.Children.Add(_overlay);
        Content = shell;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                ProbePopup();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Escape)
            {
                if (_overlay.Visibility == Visibility.Visible) CloseOverlay();
                else Close();
                e.Handled = true;
                return;
            }
        };
        SourceInitialized += (_, _) =>
        {
            // 让系统标题栏也跟着变深，不然深色窗口顶着一条白边
            try
            {
                var dark = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
            }
            catch
            {
                // 老系统没有这个属性，忽略
            }
        };
        SizeChanged += (_, e) => FitToSize(e.NewSize.Width, e.NewSize.Height);
        LoadWindowState();
        Loaded += (_, _) =>
        {
            StartMap();
            if (_panelOpenSaved) TogglePanel();   // 上次开着就还开着，默认也是开
        };
        Closing += (_, _) =>
        {
            SaveCurrentNote();
            SaveWindowState();
        };
        Closed += (_, _) =>
        {
            _hoverTimer?.Stop();
            try { _web.Dispose(); } catch { /* 关窗时浏览器进程可能已经退了 */ }
        };
    }

    public WindowSeedQuery(string seed, string version) : this()
    {
        _seed.Text = string.IsNullOrWhiteSpace(seed) ? "0" : seed;
        var bedrockIndex = Array.FindIndex(BedrockVersions, v => string.Equals(v.Name, version, StringComparison.OrdinalIgnoreCase));
        if (bedrockIndex >= 0)
        {
            _editionIndex = 1;
            _versionIndex = bedrockIndex;
        }
        else
        {
            var index = Array.FindIndex(Versions, v => string.Equals(v.Name, version, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) _versionIndex = index;
        }
        _editionText.Text = EditionName;
        _verText.Text = CurrentVersionName;
    }

    // ————————————————— 左侧图标栏 —————————————————

    private Border BuildRail()
    {
        var rail = new Border
        {
            Background = Rail,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 1, 0)
        };

        var stack = new StackPanel { Margin = new Thickness(0, 14, 0, 12) };
        stack.Children.Add(new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(9),
            Background = Pink, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 22),
            Child = new TextBlock
            {
                Text = "昔", Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        });

        stack.Children.Add(RailIcon("⌂", "回到启动器"));
        stack.Children.Add(RailIcon("▦", "实例"));
        stack.Children.Add(RailIcon("⚗", "实验室", true));
        stack.Children.Add(RailIcon("◍", "群系"));
        stack.Children.Add(RailIcon("≡", "设置"));

        rail.Child = stack;
        Grid.SetColumn(rail, 0);
        return rail;
    }

    private Button RailIcon(string glyph, string tip, bool active = false)
    {
        var b = new Button
        {
            Content = new TextBlock
            {
                Text = glyph, FontSize = 16,
                Foreground = active ? Brushes.White : Dim,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            },
            Width = 36, Height = 36, Margin = new Thickness(0, 0, 0, 6),
            Background = active ? PinkDim : Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = tip
        };
        return b;
    }

    // ————————————————— 顶部控制区 —————————————————

    private static double PanelWidth(double windowWidth) => Math.Clamp(windowWidth * 0.22, 300, 380);

    private static string StateFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CyreneCraftLauncher", "seed-window.json");

    private void LoadWindowState()
    {
        try
        {
            if (!File.Exists(StateFile)) return;
            var text = File.ReadAllText(StateFile, Encoding.UTF8);
            var doc = System.Text.Json.JsonDocument.Parse(text);
            var root = doc.RootElement;
            var work = SystemParameters.WorkArea;
            if (root.TryGetProperty("w", out var jw) && root.TryGetProperty("h", out var jh))
            {
                var w = Math.Clamp(jw.GetDouble(), MinWidth, work.Width);
                var h = Math.Clamp(jh.GetDouble(), MinHeight, work.Height);
                Width = w;
                Height = h;
            }
            if (root.TryGetProperty("panel", out var jp))
            {
                _panelOpenSaved = jp.GetBoolean();
            }
        }
        catch
        {
            // 状态文件坏了就当没有，继续用默认尺寸
        }
    }

    private void SaveWindowState()
    {
        try
        {
            var dir = Path.GetDirectoryName(StateFile);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var panel = _panelHost.Visibility == Visibility.Visible;
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                w = (int)Math.Round(ActualWidth),
                h = (int)Math.Round(ActualHeight),
                panel
            });
            File.WriteAllText(StateFile, json, Encoding.UTF8);
        }
        catch
        {
            // 存不下来不影响使用
        }
    }

    private void FitToSize(double w, double h)
    {
        _panelHost.Height = Math.Max(240, h - 44);
        var narrow = w < 1180;
        if (narrow && _panelHost.Visibility == Visibility.Visible)
        {
            _panelHost.Visibility = Visibility.Collapsed;
            _panelHost.Width = 0;
            _panelAutoHidden = true;
        }
        else if (!narrow && _panelAutoHidden)
        {
            _panelHost.Visibility = Visibility.Visible;
            _panelHost.Width = PanelWidth(w);
            _panelAutoHidden = false;
        }
        else if (_panelHost.Visibility == Visibility.Visible)
        {
            _panelHost.Width = PanelWidth(w);
        }

        if (_barRight != null)
        {
            _barRight.Visibility = w < 1260 ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private Border BuildHeader()
    {
        var card = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18, 16, 18, 16)
        };

        var stack = new StackPanel();

        // 标题行
        var titleRow = new Grid();
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleLeft.Children.Add(new TextBlock { Text = "种子地图", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center });
        _meta.Foreground = Dim;
        _meta.FontSize = 12;
        _meta.VerticalAlignment = VerticalAlignment.Center;
        _meta.Margin = new Thickness(10, 2, 0, 0);
        _meta.Text = "Java 版 " + Versions[0].Name + " · 主世界";
        titleLeft.Children.Add(_meta);
        Grid.SetColumn(titleLeft, 0);
        titleRow.Children.Add(titleLeft);

        var titleRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        titleRight.Children.Add(new Border
        {
            Background = Panel2, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7), Height = 26, Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, 8, 0),
            Child = new TextBlock { Text = "1 像素 = 1 格", FontSize = 11, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center }
        });
        titleRight.Children.Add(new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13),
            Background = Panel2, BorderBrush = Line, BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, ToolTip = "地图来自 Chunkbase，地形数据由它算",
            Child = new TextBlock { Text = "?", FontSize = 12, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        });
        Grid.SetColumn(titleRight, 2);
        titleRow.Children.Add(titleRight);
        stack.Children.Add(titleRow);

        // 第一排：版本类型 / 游戏版本 / 种子（窄窗自动折行，不再挤没）
        var row1 = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };

        var osGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 8) };
        osGroup.Children.Add(FieldLabel("版本类型"));
        _editionBorder = Dropdown(_editionText, "Java 版", 118);
        _editionBorder.MinWidth = 118;
        osGroup.Children.Add(_editionBorder);
        row1.Children.Add(osGroup);

        var verGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 8) };
        verGroup.Children.Add(FieldLabel("游戏版本"));
        _verBorder = Dropdown(_verText, CurrentVersionName, 128);
        _verBorder.MinWidth = 118;
        verGroup.Children.Add(_verBorder);
        row1.Children.Add(verGroup);

        var seedGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        seedGroup.Children.Add(FieldLabel("种子"));
        var seedWrap = new Border
        {
            Background = Panel2, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Height = 34, Padding = new Thickness(10, 0, 10, 0),
            MinWidth = 190
        };
        var seedGrid = new Grid();
        seedGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        seedGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var hash = new TextBlock { Text = "#", Foreground = Pink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), FontSize = 13 };
        Grid.SetColumn(hash, 0);
        seedGrid.Children.Add(hash);
        _seed.Text = "20261023";
        _seed.Background = Brushes.Transparent;
        _seed.Foreground = TextBrush;
        _seed.BorderThickness = new Thickness(0);
        _seed.CaretBrush = TextBrush;
        _seed.FontSize = 13;
        _seed.MinWidth = 96;
        _seed.VerticalContentAlignment = VerticalAlignment.Center;
        _seed.KeyDown += (_, e) => { if (e.Key == Key.Enter) LoadMap(true); };
        Grid.SetColumn(_seed, 1);
        seedGrid.Children.Add(_seed);
        seedWrap.Child = seedGrid;
        seedGroup.Children.Add(seedWrap);

        var quick = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
        quick.Children.Add(IconBtn("↻", "按这个种子重新加载", () => LoadMap(true)));
        quick.Children.Add(IconBtn("⧉", "复制 /seed 指令", () => CopyText("/seed " + SeedText())));
        quick.Children.Add(IconBtn("✧", "打开昔涟手账", OpenJournal));
        quick.Children.Add(IconBtn("▣", "导出竖版分享卡", () => _ = ExportShareCard()));
        quick.Children.Add(IconBtn("▤", "详情面板开 / 关", TogglePanel));
        quick.Children.Add(IconBtn("✕", "关掉这个窗口", Close));
        seedGroup.Children.Add(quick);
        row1.Children.Add(seedGroup);

        stack.Children.Add(row1);

        // 第二排：维度 / 坐标 / 前往 / 深度 / 复制链接（同样会折行）
        var row2 = new WrapPanel();

        var dims = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 8) };
        for (var i = 0; i < Dimensions.Length; i++)
        {
            var index = i;
            var btn = new Button
            {
                Content = Dimensions[i],
                Height = 30,
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(0, 0, 6, 0),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                FontSize = 12,
                Foreground = i == 0 ? Brushes.White : Dim,
                Background = i == 0 ? Pink : Brushes.Transparent
            };
            btn.Click += (_, _) => SwitchDimension(index);
            _dimButtons[index] = btn;
            dims.Children.Add(btn);
        }
        row2.Children.Add(dims);

        var coords = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 8) };
        coords.Children.Add(new TextBlock { Text = "坐标", Foreground = Dim, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        coords.Children.Add(CoordBox(_coordX, "0"));
        coords.Children.Add(new TextBlock { Text = "Z", Foreground = Dim, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) });
        coords.Children.Add(CoordBox(_coordZ, "0"));
        var go = new Button
        {
            Content = "前往",
            Height = 32, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(10, 0, 0, 0),
            Foreground = Brushes.White, Background = Pink, BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand, FontSize = 12
        };
        go.Click += (_, _) => { LoadMap(true); };
        coords.Children.Add(go);
        row2.Children.Add(coords);

        var right2 = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        _depthBorder = Dropdown(_depthText, Depths[0], 128);
        _depthBorder.Margin = new Thickness(0, 0, 8, 0);
        _depthText.Foreground = TextBrush;
        right2.Children.Add(_depthBorder);
        var copyBtn = ChipBtn("复制地图链接", () => CopyText(CurrentUrl()));
        copyBtn.Foreground = TextBrush;
        right2.Children.Add(copyBtn);
        row2.Children.Add(right2);

        stack.Children.Add(row2);


        card.Child = stack;
        return card;
    }

    private static TextBlock FieldLabel(string text) => new()
    {
        Text = text, Foreground = Dim, FontSize = 12,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 10, 0)
    };

    private Border Chip(string text, bool solid = false) => new()
    {
        Height = 34,
        Background = solid ? PinkDim : Panel2,
        BorderBrush = Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Child = new TextBlock
        {
            Text = text, Foreground = TextBrush, FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        }
    };

    private Button ChipBtn(string text, Action action)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = text, Foreground = TextBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
 Height = 32, Padding = new Thickness(16, 0, 16, 0),
            Foreground = TextBrush, Background = Panel2, BorderBrush = Line,
            BorderThickness = new Thickness(1), Cursor = Cursors.Hand, FontSize = 12
        };
        b.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "种子地图", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        return b;
    }

    private Button IconBtn(string glyph, string tip, Action action)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = glyph, FontSize = 15, Foreground = TextBrush },
            Width = 34, Height = 32, Margin = new Thickness(6, 0, 0, 0),
            Background = Panel2, BorderBrush = Line, BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, ToolTip = tip
        };
        b.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "种子地图", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        return b;
    }

    private TextBox CoordBox(TextBox box, string placeholder)
    {
        box.Text = placeholder;
        box.Width = 76;
        box.Height = 32;
        box.Margin = new Thickness(0, 0, 0, 0);
        box.Padding = new Thickness(8, 0, 8, 0);
        box.VerticalContentAlignment = VerticalAlignment.Center;
        box.Background = Panel2;
        box.Foreground = TextBrush;
        box.BorderBrush = Line;
        box.CaretBrush = TextBrush;
        box.FontSize = 12;
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) LoadMap(true); };
        return box;
    }

    // 深色下拉：Border + 自绘菜单，绕开启动器全局的按钮样式，也免得系统菜单把深色界面点亮
    private Border Dropdown(TextBlock label, string current, double width)
    {
        label.Text = current;
        label.Foreground = TextBrush;
        label.FontSize = 12;
        label.VerticalAlignment = VerticalAlignment.Center;

        var caret = new TextBlock
        {
            Text = "▾", Foreground = Dim, FontSize = 10,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 1, 0, 0)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(label, 0);
        Grid.SetColumn(caret, 1);
        grid.Children.Add(label);
        grid.Children.Add(caret);

        var border = new Border
        {
            Height = 34,
            Width = width,
            Background = Panel2,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 0, 10, 0),
            Child = grid,
            Cursor = Cursors.Hand
        };
        border.MouseLeftButtonUp += (_, _) => OpenMenu(border);
        return border;
    }

    private void OpenMenu(Border host)
    {
        var items = host == _editionBorder ? _editionItems : host == _verBorder ? _verItems : _depthItems;
        if (items.Count == 0) return;

        var list = new StackPanel { Margin = new Thickness(4) };
        foreach (var (name, act) in items)
        {
            var label = new TextBlock
            {
                Text = name, Foreground = TextBrush, FontSize = 12,
                Margin = new Thickness(12, 7, 18, 7)
            };
            var row = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
                Child = label,
                Cursor = Cursors.Hand
            };
            row.MouseEnter += (_, _) => row.Background = Panel3;
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, _) =>
            {
                CloseOverlay();
                act();
            };
            list.Children.Add(row);
        }

        var card = new Border
        {
            Background = Panel2,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = list,
            MinWidth = Math.Max(host.ActualWidth, 120)
        };

        var point = host.TranslatePoint(new Point(0, host.ActualHeight + 4), _overlayCanvas);
        Canvas.SetLeft(card, point.X);
        Canvas.SetTop(card, point.Y);

        _overlayCanvas.Children.Clear();
        _overlayCanvas.Children.Add(card);
        _overlay.Visibility = Visibility.Visible;
    }

    private void SwitchLayer(int index)
    {
        _layerMode = index;
        for (var i = 0; i < _modeChips.Length; i++)
        {
            var on = i == index;
            if (_modeChips[i] == null) continue;
            _modeChips[i].Background = on ? Pink : Panel2;
            _modeChips[i].Foreground = on ? Brushes.White : Dim;
        }
        ApplyLayer();
        _status.Text = index switch
        {
            1 => "矿物图层：地图压暗、颜色收硬一点，矿脉和洞穴边缘更显眼。",
            2 => "地下图层：整张图压成灰蓝，配下面的深度条看层位；换深度会重新压一次。",
            _ => "结构图层：村庄、沉船、要塞这些图标都在，点上面的名字就能去点页面对应那颗。"
        };
    }

    private async void ApplyLayer()
    {
        if (_web.CoreWebView2 == null) return;
        var veil = (_layerMode == 2 ? DepthVeil[Math.Max(_depthIndex, 0)] + 0.10 : _layerMode == 1 ? 0.16 : 0.0)
            .ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var filter = _layerMode == 2 ? "grayscale(0.55) contrast(1.18) brightness(0.92)"
            : _layerMode == 1 ? "saturate(0.45) contrast(1.25)" : "none";
        var grid = _layerMode == 2 ? "on" : "off";
        var js = $@"(function(){{
  var m = document.querySelector('[data-testid=""map-container""]');
  if (!m) return false;
  var host = m.parentElement || m;
  if (getComputedStyle(host).position === 'static') host.style.position = 'relative';
  var v = document.getElementById('ccl-layer-veil');
  if (!v) {{
    v = document.createElement('div');
    v.id = 'ccl-layer-veil';
    v.style.position = 'absolute';
    v.style.inset = '0';
    v.style.pointerEvents = 'none';
    v.style.zIndex = '30';
    v.style.transition = 'background .25s';
    host.appendChild(v);
  }}
  v.style.background = 'rgba(6,10,24,{veil})';
  m.style.filter = '{filter}';
  var g = document.getElementById('ccl-layer-grid');
  if ('{grid}' === 'on') {{
    if (!g) {{
      g = document.createElement('div');
      g.id = 'ccl-layer-grid';
      g.style.position = 'absolute';
      g.style.inset = '0';
      g.style.pointerEvents = 'none';
      g.style.zIndex = '25';
      host.appendChild(g);
    }}
    g.style.backgroundImage = 'linear-gradient(to right, rgba(150,200,255,.16) 1px, transparent 1px),linear-gradient(to bottom, rgba(150,200,255,.16) 1px, transparent 1px)';
    g.style.backgroundSize = '44px 44px';
  }} else if (g) {{
    g.remove();
  }}
  return true;
}})();";
        try { await _web.CoreWebView2.ExecuteScriptAsync(js); }
        catch (Exception ex) { Log("apply layer failed " + ex.Message); }
    }

    private async void ProbePopup()
    {
        if (_web.CoreWebView2 == null) return;
        try
        {
            var click = await _web.CoreWebView2.ExecuteScriptAsync(@"(function(){
  var all=[].slice.call(document.querySelectorAll('img,div,button'));
  var hit=null;
  for(var i=0;i<all.length;i++){
    var t=((all[i].getAttribute('title')||'')+' '+(all[i].getAttribute('alt')||'')+' '+(all[i].getAttribute('aria-label')||'')).toLowerCase();
    if(t.indexOf('shipwreck')>=0||t.indexOf('village')>=0){hit=all[i];break;}
  }
  if(!hit) return 'no marker';
  var r=hit.getBoundingClientRect();
  var ev={bubbles:true,cancelable:true,clientX:r.left+r.width/2,clientY:r.top+r.height/2,view:window};
  ['pointerdown','mousedown','pointerup','mouseup','click'].forEach(function(n){hit.dispatchEvent(new MouseEvent(n,ev));});
  return 'clicked '+(hit.getAttribute('title')||hit.tagName);
})()");
            Log("probe click: " + click);
            await Task.Delay(1500);
            var dump = await _web.CoreWebView2.ExecuteScriptAsync(@"(function(){
  var out=[];
  var nodes=[].slice.call(document.querySelectorAll('div')).filter(function(d){
    var cs=getComputedStyle(d);
    var r=d.getBoundingClientRect();
    return r.width>240 && r.height>200 && (cs.position==='fixed'||cs.position==='absolute') && cs.display!=='none';
  }).slice(0,6);
  nodes.forEach(function(d,i){
    var t=(d.innerText||'').replace(/\s+/g,' ').slice(0,300);
    out.push('#'+i+' class='+(d.className||'').toString().slice(0,70)+' | text='+t);
  });
  return out.join('\n@@\n');
})()");
            Log("probe dump:\n" + dump);
            var globals = await _web.CoreWebView2.ExecuteScriptAsync(@"(function(){
  var keys=Object.keys(window).filter(function(k){
    return /chunk|seed|map|app|store|state|cube|world/i.test(k);
  }).slice(0,40);
  var info=[];
  keys.forEach(function(k){
    var v=window[k];
    info.push(k+' : '+(v===null?'null':typeof v)+(v&&typeof v==='object'?' {'+Object.keys(v).slice(0,8).join(',')+'}':''));
  });
  return info.join(' | ');
})()");
            Log("probe globals: " + globals);
            var st = await _web.CoreWebView2.ExecuteScriptAsync(@"(function(){
  var out=[];
  var ks=Object.keys(window).filter(function(k){return k.indexOf('__cb')===0||k.indexOf('__CB')===0;});
  out.push('cb keys: '+ks.join(','));
  try{
    var s=window.__cbGetAppStateForDiagnostics();
    out.push('state type: '+typeof s);
    out.push('state keys: '+(s&&typeof s==='object'?Object.keys(s).join(','):String(s).slice(0,200)));
    var j=JSON.stringify(s);
    out.push('state json: '+(j?j.slice(0,600):'null'));
  }catch(e){ out.push('state err: '+e.message); }
  return out.join('\n');
})()");
            Log("probe state:\n" + st);
            var core = await _web.CoreWebView2.ExecuteScriptAsync(@"(function(){
  var out=[];
  ['__cbc','__cbcu','__cbcof'].forEach(function(n){
    var v=window[n];
    out.push(n+': '+typeof v);
    if(v && typeof v==='object'){
      var own=Object.keys(v).slice(0,30);
      out.push('  own: '+own.join(','));
      var proto=v.constructor&&v.constructor.prototype?Object.getOwnPropertyNames(v.constructor.prototype).slice(0,40):[];
      out.push('  proto: '+proto.join(','));
    } else if(typeof v==='function'){
      out.push('  arity: '+v.length+' name: '+v.name);
    }
  });
  return out.join('\n');
})()");
            Log("probe core:\n" + core);
        }
        catch (Exception ex) { Log("probe failed " + ex.Message); }
    }

    private void CloseOverlay()
    {
        _overlay.Visibility = Visibility.Collapsed;
        _overlayCanvas.Children.Clear();
    }

    private void FillEditionMenu()
    {
        _editionItems.Clear();
        for (var i = 0; i < Editions.Length; i++)
        {
            var index = i;
            _editionItems.Add((Editions[i], () =>
            {
                if (_editionIndex == index) return;
                _editionIndex = index;
                _editionText.Text = Editions[index];
                _versionIndex = 0;
                _verText.Text = CurrentVersionName;
                FillVersionMenu();
                LoadMap(true);
            }));
        }
    }

    private void FillVersionMenu()
    {
        _verItems.Clear();
        var versions = CurrentVersions;
        for (var i = 0; i < versions.Length; i++)
        {
            var index = i;
            _verItems.Add((versions[i].Name, () =>
            {
                _versionIndex = index;
                _verText.Text = versions[index].Name;
                LoadMap(true);
            }));
        }
    }

    private void FillDepthMenu()
    {
        _depthItems.Clear();
        for (var i = 0; i < Depths.Length; i++)
        {
            var index = i;
            _depthItems.Add((Depths[i], () =>
            {
                _depthIndex = index;
                _depthText.Text = Depths[index];
                // 深度只是我们自己的遮罩层，不用重新去拉一次地图
                ApplyLayer();
                _status.Text = "深度切到 " + Depths[index] + "，遮罩重压了一次。";
            }));
        }
    }

    // ————————————————— 地图 —————————————————

    private Border BuildMapCard()
    {
        var card = new Border
        {
            Background = GlassDeep,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Margin = new Thickness(0, 12, 0, 0),
            ClipToBounds = true
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // ——— 图层条：地图图层 + 结构/矿物/地下 + 一串要素开关 ———
        var bar = new Border
        {
            Background = Glass,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(10, 7, 10, 7)
        };
        var barGrid = new Grid();
        barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        // 要素开关：点一下就去点页面里同名的那颗图标
        foreach (var (label, key) in Features)
        {
            var chip = FeatureChip(label, key);
            left.Children.Add(chip);
        }

        Grid.SetColumn(left, 0);
        barGrid.Children.Add(left);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _barRight = right;
        right.Children.Add(new TextBlock
        {
            Text = "滚轮缩放 · 拖拽平移", Foreground = Dim, FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
        });
        right.Children.Add(ToolIcon("↗", "在浏览器里打开", OpenInBrowser));
        Grid.SetColumn(right, 1);
        barGrid.Children.Add(right);

        bar.Child = barGrid;
        Grid.SetRow(bar, 0);
        grid.Children.Add(bar);

        // ——— 地图本体 ———
        _web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 15, 16, 21);
        _web.Visibility = Visibility.Hidden;

        _placeholder.Background = Bg;
        var hint = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        hint.Children.Add(new TextBlock
        {
            Text = "正在算地形……", FontSize = 15, Foreground = Pink,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        _placeholderHint.Text = "种子 " + _seed.Text + " · " + CurrentVersionName;
        _placeholderHint.FontSize = 12;
        _placeholderHint.Foreground = Dim;
        _placeholderHint.HorizontalAlignment = HorizontalAlignment.Center;
        _placeholderHint.Margin = new Thickness(0, 8, 0, 0);
        hint.Children.Add(_placeholderHint);

        _placeholderTime.Text = "";
        _placeholderTime.FontSize = 11;
        _placeholderTime.Foreground = Dim;
        _placeholderTime.HorizontalAlignment = HorizontalAlignment.Center;
        _placeholderTime.Margin = new Thickness(0, 6, 0, 0);
        hint.Children.Add(_placeholderTime);

        _placeholderActions.Orientation = Orientation.Horizontal;
        _placeholderActions.HorizontalAlignment = HorizontalAlignment.Center;
        _placeholderActions.Margin = new Thickness(0, 14, 0, 0);
        var retry = ChipBtn("重试", () => LoadMap(true));
        retry.Margin = new Thickness(0, 0, 8, 0);
        _placeholderActions.Children.Add(retry);
        _placeholderActions.Children.Add(ChipBtn("在浏览器里打开", OpenInBrowser));
        _placeholderActions.Visibility = Visibility.Collapsed;
        hint.Children.Add(_placeholderActions);

        _placeholder.Child = hint;

        _mapArea.Background = Bg;
        _mapArea.ClipToBounds = true;
        // 负的下边距把 Chunkbase 页面底部那条浅蓝留边推出可视区，剪掉
        _web.Margin = new Thickness(0, 0, 0, -12);
        _web.SizeChanged += (_, _) => ScheduleClamp();
        // WebView2 是子窗口，WPF 收不到它上面的 MouseMove，只能轮询系统光标位置
        _web.MouseMove += (_, e) =>
        {
            if (_web.ActualWidth <= 1 || _web.ActualHeight <= 1) return;
            var p = e.GetPosition(_web);
            _hoverFx = Math.Clamp(p.X / _web.ActualWidth, 0, 1);
            _hoverFy = Math.Clamp(p.Y / _web.ActualHeight, 0, 1);
            _hoverIn = true;
        };
        _web.MouseLeave += (_, _) => _hoverIn = false;
        _mapArea.Children.Add(_web);
        _mapArea.Children.Add(_placeholder);

        Grid.SetRow(_mapArea, 1);
        grid.Children.Add(_mapArea);

        // WebView2 是独立的窗口（HWND），WPF 画在它上面的东西会被盖掉，
        // 所以缩放钉和底部那排小工具放在地图下面的页脚里，而不是浮在地图上。
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var footer = new Border
        {
            Background = Glass,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(10, 7, 10, 7)
        };
        var footerGrid = new Grid();
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var footLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        footLeft.Children.Add(RoundPin("＋", () => Zoom(1)));
        footLeft.Children.Add(RoundPin("－", () => Zoom(-1)));
        footLeft.Children.Add(RoundPin("⊙", () => { _coordX.Text = "0"; _coordZ.Text = "0"; LoadMap(true); }));

        var coordChip = new Border
        {
            Height = 26,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 0, 9, 0),
            Background = Panel2,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _mapCoord.Text = "把鼠标移到地图上";
        _mapCoord.FontSize = 11;
        _mapCoord.Foreground = Dim;
        _mapCoord.VerticalAlignment = VerticalAlignment.Center;
        coordChip.Child = _mapCoord;
        footLeft.Children.Add(coordChip);

        Grid.SetColumn(footLeft, 0);
        footerGrid.Children.Add(footLeft);

        var bottomRow = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        bottomRow.Children.Add(BottomChip("显示网格", "Grid"));
        Grid.SetColumn(bottomRow, 1);
        footerGrid.Children.Add(bottomRow);
        footer.Child = footerGrid;
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);

        card.Child = grid;
        return card;
    }

    private static readonly (string Label, string Key)[] Features =
    {
        ("村庄", "Village"),
        ("要塞", "Stronghold"),
        ("沉船", "Shipwreck"),
        ("远古城市", "Ancient City"),
        ("林地府邸", "Mansion"),
        ("海底神殿", "Monument"),
        ("废弃矿井", "Mineshaft"),
        ("掠夺者前哨", "Outpost")
    };

    private Border FeatureChip(string label, string key)
    {
        var b = new Border
        {
            Height = 26, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 7, 0),
            Background = Panel2, BorderBrush = Line, BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "在地图上叠加/收起「" + label + "」"
        };
        b.Child = new TextBlock
        {
            Text = label, FontSize = 10.5, Foreground = TextBrush,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        b.MouseLeftButtonUp += (_, _) => ClickPageByHint(key);
        return b;
    }

    private Border BottomChip(string label, string hint)
    {
        var b = new Border
        {
            Height = 30, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent,
            Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 4, 0),
            Cursor = Cursors.Hand, ToolTip = hint
        };
        b.Child = new TextBlock
        {
            Text = label, FontSize = 12, Foreground = TextBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        b.MouseEnter += (_, _) => b.Background = Panel3;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, _) => ClickPageByHint(hint);
        return b;
    }

    private Button RoundPin(string glyph, Action action)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = glyph, FontSize = 15, Foreground = TextBrush },
            Width = 30, Height = 30, Margin = new Thickness(0, 0, 6, 0),
            Background = Glass, BorderBrush = Line, BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, ToolTip = glyph == "＋" ? "放大" : glyph == "－" ? "缩小" : "回到 0,0"
        };
        b.Click += (_, _) => { try { action(); } catch { } };
        return b;
    }

    /// <summary>按标题/aria-label 里出现的关键字，去点 Chunkbase 页面里那颗按钮。</summary>
    private async void ClickPageByHint(string hint)
    {
        if (_web.CoreWebView2 == null) return;
        if (_web.Visibility != Visibility.Visible)
        {
            _status.Text = "等地图画出来再点这一项。";
            return;
        }
        var js = "(function(h){h=h.toLowerCase();" +
                 "var els=[].slice.call(document.querySelectorAll('button,[role=button],label,select,a'));" +
                 "for(var i=0;i<els.length;i++){var e=els[i];" +
                 "var t=((e.getAttribute('aria-label')||'')+' '+(e.getAttribute('title')||'')+' '+(e.innerText||'')).toLowerCase();" +
                 "if(t.indexOf(h)>=0){e.click();return true;}}" +
                 "return false;})(" + System.Text.Json.JsonSerializer.Serialize(hint) + ")";
        try
        {
            var ok = await _web.CoreWebView2.ExecuteScriptAsync(js);
            _status.Text = ok == "true" ? "已经在地图上切换「" + hint + "」了。" : "页面上没找到「" + hint + "」这一项。";
        }
        catch (Exception ex)
        {
            _status.Text = "操作地图控件失败：" + ex.Message;
        }
    }

    private Button ToolChip(string text, bool active)
    {
        var b = new Button
        {
            Content = text, Height = 28, Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(0, 0, 6, 0),
            Background = active ? Pink : Panel2,
            Foreground = active ? Brushes.White : Dim,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand, FontSize = 12
        };
        return b;
    }

    private Button ToolIcon(string glyph, string tip, Action action)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = glyph, FontSize = 15, Foreground = TextBrush },
            Width = 32, Height = 28, Margin = new Thickness(2, 0, 2, 0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand, ToolTip = tip
        };
        b.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "种子地图", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        return b;
    }

    private void SwitchDimension(int index)
    {
        _dimIndex = index;
        for (var i = 0; i < _dimButtons.Length; i++)
        {
            var on = i == index;
            _dimButtons[i].Background = on ? Pink : Brushes.Transparent;
            _dimButtons[i].Foreground = on ? Brushes.White : Dim;
        }
        LoadMap(true);
    }

    private async void Zoom(int direction)
    {
        if (!_webReady || _web.CoreWebView2 == null) return;
        var delta = direction > 0 ? -240 : 240;
        try
        {
            await _web.CoreWebView2.ExecuteScriptAsync(
                "(function(d){var m=document.querySelector('[data-testid=\"map-container\"]');if(!m)return false;" +
                "var r=m.getBoundingClientRect();" +
                "m.dispatchEvent(new WheelEvent('wheel',{deltaY:d,clientX:r.left+r.width/2,clientY:r.top+r.height/2,bubbles:true,cancelable:true}));" +
                "return true;})(" + delta + ")");
        }
        catch
        {
            // 缩放失败不影响别的
        }
    }

    private async void StartMap()
    {
        if (_initStarted) return;
        _initStarted = true;
        FillEditionMenu();
        FillVersionMenu();
        FillDepthMenu();

        try
        {
            var dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CyreneCraftLauncher", "WebView2");
            Directory.CreateDirectory(dataDir);

            Log("startmap");
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await _web.EnsureCoreWebView2Async(env);

            // 把这个「收版面」的函数先塞进每一份新文档里，探针和后面的重压都直接调它
            await _web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                "window.__cclClamp = " + MapClampScript + ";");

            // Chunkbase 的页面挂着 Google 系广告和统计，国内这些域名基本连不上，会一直挂到超时，
            // 把首屏拖到十几秒。这里直接把第三方广告/统计掐掉，只留页面自己的资源。
            _web.CoreWebView2.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            var envRef = env;
            _web.CoreWebView2.WebResourceRequested += (_, e) =>
            {
                string host;
                try { host = new Uri(e.Request.Uri).Host; }
                catch { return; }
                foreach (var bad in BlockedHosts)
                {
                    if (host == bad || host.EndsWith("." + bad, StringComparison.OrdinalIgnoreCase))
                    {
                        e.Response = envRef.CreateWebResourceResponse(null, 403, "Blocked", "");
                        return;
                    }
                }
            };

            _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            _web.CoreWebView2.Settings.IsStatusBarEnabled = false;
            _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            _web.CoreWebView2.Settings.IsSwipeNavigationEnabled = false;
            _web.CoreWebView2.NavigationCompleted += (_, e) =>
            {
                Log("nav completed, success=" + e.IsSuccess + " " + e.WebErrorStatus);
            };
            _web.CoreWebView2.ProcessFailed += (_, _) =>
            {
                _webReady = false;
                _status.Text = "地图进程掉线了，重新打开这个窗口就能再起一次。";
            };

            _webReady = true;
            LoadMap(false);
        }
        catch (Exception ex)
        {
            Log("webview2 init failed: " + ex.Message);
            _status.Text = "这台机器上没有 WebView2 运行时，地图没法内嵌（" + ex.Message + "）。装一下 Edge 的 WebView2 Runtime，或者点「浏览器打开」。";
        }
    }

    /// <summary>
    /// 把 Chunkbase 那一页收成「只有地图」。写成函数挂到 window 上，页面里随时能再跑一次——
    /// 面板开关、窗口改大小的时候 React 会把 <c>style</c> 抹掉，必须能重新压一遍，否则蓝边就又冒出来了。
    /// </summary>
    private const string MapClampScript = @"function(){
  var map = document.querySelector('[data-testid=""map-container""]');
  if (!map) return false;

  if (!document.getElementById('ccl-seed-css')) {
    var st = document.createElement('style');
    st.id = 'ccl-seed-css';
    st.textContent =
      'html,body{margin:0!important;padding:0!important;overflow:hidden!important;background:#0f1015!important}' +
      '#pageheader,#navbanner{display:none!important}' +
      // 地图四周那圈刻度条是浅色 canvas，留着就是一条白边，直接收掉
      'canvas.pointer-events-none{display:none!important}' +
      '::-webkit-scrollbar{width:0!important;height:0!important;display:none!important}';
    document.head.appendChild(st);
  }

  // 地图那层用像素尺寸钉满视口，Chunkbase 自己的 50vh 上限、gutter、边框全被盖掉；
  // 但子节点一个都不藏——左右刻度、底部刻度、缩放按钮、鼠标坐标读数都靠它们。
  var box = map.parentElement;
  if (box) {
    var s = box.style;
    s.setProperty('position', 'fixed', 'important');
    s.setProperty('left', '0px', 'important');
    s.setProperty('top', '0px', 'important');
    s.setProperty('width', window.innerWidth + 'px', 'important');
    s.setProperty('height', window.innerHeight + 'px', 'important');
    s.setProperty('margin', '0', 'important');
    s.setProperty('padding', '0', 'important');
    s.setProperty('border', '0', 'important');
    s.setProperty('border-radius', '0', 'important');
    s.setProperty('min-height', '0', 'important');
    s.setProperty('max-height', 'none', 'important');
    s.setProperty('overflow', 'hidden', 'important');
    s.setProperty('background', '#0f1015', 'important');
    s.setProperty('z-index', '2', 'important');
  }
  map.style.setProperty('height', '100%', 'important');
  map.style.setProperty('width', '100%', 'important');

  // React 每次重排都会把上面的内联样式抹掉，让它自己盯着自己再压一遍
  if (!window.__cclClampTimer) {
    window.__cclClampTimer = setInterval(function () {
      try { window.__cclClamp && window.__cclClamp(); } catch (e) { }
    }, 900);
  }

  if (typeof window.__cclFindOL !== 'function') {
    // 刻度条收掉以后坐标读数也没了，改成自己算：从 React fiber 里摸出 OpenLayers 的 map，
    // 用 getCoordinateFromPixel 反算，换维度也不会瞎。
    window.__cclFindOL = function () {
      if (window.__cclOL && window.__cclOL.getCoordinateFromPixel) return window.__cclOL;
      var host = document.querySelector('.has-map-view-slot');
      if (!host) return null;
      var fk = null;
      for (var k in host) { if (k.indexOf('__reactFiber') === 0) { fk = k; break; } }
      if (!fk) return null;
      var seen = [], found = null;
      var scan = function (o, d) {
        if (!o || d > 6 || found || typeof o !== 'object') return;
        for (var i = 0; i < seen.length; i++) { if (seen[i] === o) return; }
        seen.push(o);
        var ks; try { ks = Object.keys(o); } catch (e) { return; }
        for (var j = 0; j < ks.length; j++) {
          if (ks[j].charAt(0) === '_') continue;
          var v; try { v = o[ks[j]]; } catch (e) { continue; }
          if (!v || typeof v !== 'object') continue;
          if (typeof v.getCoordinateFromPixel === 'function') { found = v; return; }
          scan(v, d + 1);
          if (found) return;
        }
      };
      var n = host[fk], hops = 0;
      while (n && hops < 30 && !found) {
        if (n.memoizedProps) scan(n.memoizedProps, 0);
        if (!found && n.memoizedState) scan(n.memoizedState, 0);
        n = n.return; hops++;
      }
      if (found) window.__cclOL = found;
      return found;
    };
  }

  if (typeof window.__cclCoord !== 'function') {
    window.__cclCoord = function (fx, fy) {
      var mm = window.__cclFindOL();
      if (!mm) return 'DBG no-ol';
      var vp = mm.getViewport && mm.getViewport();
      if (!vp) return 'DBG no-vp';
      var r = vp.getBoundingClientRect();
      var px = fx * window.innerWidth - r.left;
      var py = fy * window.innerHeight - r.top;
      if (px < 0 || py < 0 || px > r.width || py > r.height) return 'DBG out ' + Math.round(px) + ',' + Math.round(py) + ' in ' + Math.round(r.width) + 'x' + Math.round(r.height);
      var c = mm.getCoordinateFromPixel([px, py]);
      if (!c) return 'DBG no-c';
      return 'X ' + Math.round(c[0]) + '   Z ' + Math.round(c[1]);
    };
  }

  window.dispatchEvent(new Event('resize'));
  return map.getBoundingClientRect().height > window.innerHeight * 0.8;
};
";

    /// <summary>
    /// 探针：用文档的 timeOrigin 认出「这次导航之后的新文档」，再跑一次收版面，返回是否铺满。
    /// 同步返回布尔，外层 C# 轮询它决定什么时候把浏览器露出来。
    /// </summary>
    private const string MapIntroScript = @"
(function(){
  if (performance.timeOrigin < __CCL_TS__ - 150) return false;
  var map = document.querySelector('[data-testid=""map-container""]');
  if (!map) return false;
  if (document.readyState === 'loading') return false;
  return window.__cclClamp ? window.__cclClamp() : false;
})();
";

    private DispatcherTimer? _clampTimer;

    /// <summary>面板开关、窗口缩过之后，等版面稳下来再压一次。</summary>
    private void ScheduleClamp()
    {
        if (_clampTimer == null)
        {
            _clampTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _clampTimer.Tick += (_, _) =>
            {
                _clampTimer.Stop();
                ApplyClampSoon();
            };
        }
        _clampTimer.Stop();
        _clampTimer.Start();
    }

    /// <summary>面板开关、窗口缩过之后，把版面重新压一遍（React 会重建节点，样式会掉）。</summary>
    private async void ApplyClampSoon()
    {
        if (!_webReady || _web.CoreWebView2 == null) return;
        if (_web.Visibility != Visibility.Visible) return;
        try
        {
            await _web.CoreWebView2.ExecuteScriptAsync("window.__cclClamp ? window.__cclClamp() : false");
        }
        catch
        {
            // 版面压不回来也不影响看地图
        }
    }

    private void ShowMap()
    {
        _web.Visibility = Visibility.Visible;
        _placeholder.Visibility = Visibility.Collapsed;
        ApplyLayer();
        RefreshPanelInfo();
        StartHoverPoll();
        ApplyTranslation();
    }

    private void HideMap()
    {
        _web.Visibility = Visibility.Hidden;
        _placeholder.Visibility = Visibility.Visible;
        _placeholderHint.Text = "种子 " + SeedText() + " · " + EditionName + " " + CurrentVersionName;
        _placeholderActions.Visibility = Visibility.Collapsed;
    }

    // ————————————————— 右侧详情面板 —————————————————

    private void TogglePanel()
    {
        if (!_panelBuilt)
        {
            _panelHost.Child = BuildPanel();
            _panelBuilt = true;
        }
        var open = _panelHost.Visibility != Visibility.Visible;
        _panelAutoHidden = false;
        _panelHost.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _panelHost.Width = open ? PanelWidth(ActualWidth) : 0;
        ScheduleClamp();
        if (open)
        {
            LoadMarkers();
            RefreshPanelInfo();
        }
    }

    private Border BuildPanel()
    {
        var box = new Border
        {
            Background = Panel,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12, 10, 12)
        };

        var outer = new Grid();
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new TextBlock { Text = "详情", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = TextBrush };
        Grid.SetColumn(title, 0);
        head.Children.Add(title);
        var close = IconBtn("✕", "收起面板", TogglePanel);
        Grid.SetColumn(close, 1);
        head.Children.Add(close);
        Grid.SetRow(head, 0);
        outer.Children.Add(head);

        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };

        stack.Children.Add(SectionLabel("概览"));
        stack.Children.Add(Line2("种子", "# " + SeedText()));
        stack.Children.Add(Line2("版本", EditionName + " · " + CurrentVersionName, _panelVersion));
        stack.Children.Add(Line2("维度", "主世界", _dimText));
        stack.Children.Add(Line2("地图中心", "—", _centerText));
        stack.Children.Add(Line2("光标位置", "把鼠标移到地图上", _cursorText));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        actions.Children.Add(MiniBtn("复制 /tp", () =>
        {
            var (x, z) = CenterCoords();
            CopyText("/tp @s " + x + " ~ " + z);
        }));
        var seedBtn = MiniBtn("复制 /seed", () => CopyText("/seed " + SeedText()));
        seedBtn.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(seedBtn);
        stack.Children.Add(actions);

        stack.Children.Add(SectionLabel("昔涟手账"));
        var journalActions = new WrapPanel();
        journalActions.Children.Add(MiniBtn("☆ 收藏种子", ToggleJournalStar, _journalStarText));
        var saveNote = MiniBtn("保存备注", () => SaveCurrentNote(true));
        saveNote.Margin = new Thickness(8, 0, 0, 0);
        journalActions.Children.Add(saveNote);
        var openJournal = MiniBtn("全部收藏", OpenJournal);
        openJournal.Margin = new Thickness(8, 0, 0, 0);
        journalActions.Children.Add(openJournal);
        stack.Children.Add(journalActions);
        var noteWrap = new Border
        {
            Background = Panel2, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(9, 7, 9, 7)
        };
        _journalNote.Background = Brushes.Transparent;
        _journalNote.Foreground = TextBrush;
        _journalNote.CaretBrush = TextBrush;
        _journalNote.BorderThickness = new Thickness(0);
        _journalNote.FontSize = 12;
        _journalNote.Height = 70;
        _journalNote.MaxLength = 2000;
        _journalNote.AcceptsReturn = true;
        _journalNote.TextWrapping = TextWrapping.Wrap;
        _journalNote.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _journalNote.ToolTip = "写点地形、出生点或下次要做的事；关闭窗口时也会自动保存。";
        noteWrap.Child = _journalNote;
        stack.Children.Add(noteWrap);

        stack.Children.Add(SectionLabel("标记"));
        var addRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var nameWrap = new Border
        {
            Background = Panel2, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7), Height = 30, Padding = new Thickness(9, 0, 9, 0)
        };
        _markerName.Background = Brushes.Transparent;
        _markerName.Foreground = TextBrush;
        _markerName.BorderThickness = new Thickness(0);
        _markerName.CaretBrush = TextBrush;
        _markerName.FontSize = 12;
        _markerName.VerticalContentAlignment = VerticalAlignment.Center;
        _markerName.KeyDown += (_, e) => { if (e.Key == Key.Enter) AddMarker(); };
        nameWrap.Child = _markerName;
        Grid.SetColumn(nameWrap, 0);
        addRow.Children.Add(nameWrap);
        var addBtn = MiniBtn("添加", AddMarker);
        addBtn.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(addBtn, 1);
        addRow.Children.Add(addBtn);
        stack.Children.Add(addRow);

        _markerList.Children.Clear();
        stack.Children.Add(_markerList);

        stack.Children.Add(SectionLabel("区域统计"));
        _areaText.Text = "还没有标记，区域统计是空的。";
        _areaText.Foreground = Dim;
        _areaText.FontSize = 12;
        _areaText.TextWrapping = TextWrapping.Wrap;
        stack.Children.Add(_areaText);

        stack.Children.Add(SectionLabel("探险时间线"));
        stack.Children.Add(_journalTimeline);

        stack.Children.Add(new TextBlock
        {
            Text = "结构 3D 预览和战利品表要用游戏自己的生成算法算，Chunkbase 只把结果画在画布上，读不到；这里只做到坐标、标记这一层。",
            Foreground = Dim,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 14, 0, 0)
        });

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = stack
        };
        Grid.SetRow(scroll, 1);
        outer.Children.Add(scroll);

        box.Child = outer;
        return box;
    }

    private static Grid Line2(string label, string value, TextBlock? target = null)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = new TextBlock
        {
            Text = label, Foreground = Dim, FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(l, 0);
        row.Children.Add(l);
        var v = target ?? new TextBlock();
        v.Text = value;
        v.Foreground = TextBrush;
        v.FontSize = 12;
        v.TextTrimming = TextTrimming.CharacterEllipsis;
        v.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(v, 1);
        row.Children.Add(v);
        return row;
    }

    private static TextBlock SectionLabel(string text) => new()
    {
        Text = text,
        Foreground = Pink,
        FontSize = 11,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 16, 0, 6)
    };

    private static Grid InfoRow(string label, TextBlock value)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = new TextBlock { Text = label, Foreground = Dim, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(l, 0);
        row.Children.Add(l);
        value.Foreground = value.Foreground ?? TextBrush;
        value.FontSize = 12;
        value.TextTrimming = TextTrimming.CharacterEllipsis;
        value.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(value, 1);
        row.Children.Add(value);
        return row;
    }

    private static ControlTemplate FlatButtonTemplate(Brush background, Brush hover)
    {
        var border = new FrameworkElementFactory(typeof(Border), "Bd");
        border.SetValue(Border.BackgroundProperty, background);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        var tpl = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        trig.Setters.Add(new Setter(Border.BackgroundProperty, hover, "Bd"));
        tpl.Triggers.Add(trig);
        return tpl;
    }

    private Border MiniBtn(string text, Action action, TextBlock? labelTarget = null)
    {
        var label = labelTarget ?? new TextBlock();
        label.Text = text;
        label.Foreground = TextBrush;
        label.FontSize = 12;
        label.VerticalAlignment = VerticalAlignment.Center;
        var b = new Border
        {
            Background = Panel3,
            CornerRadius = new CornerRadius(7),
            Height = 30,
            Padding = new Thickness(12, 0, 12, 0),
            Cursor = Cursors.Hand,
            Child = label,
            VerticalAlignment = VerticalAlignment.Center
        };
        b.MouseLeftButtonUp += (_, _) => action();
        b.MouseEnter += (_, _) => b.Background = PinkDeep;
        b.MouseLeave += (_, _) => b.Background = Panel3;
        return b;
    }

    /// <summary>Chunkbase 自己那几块弹层的中文覆盖：词条在 SeedQuery\page-i18n.json，改翻译不用碰代码。</summary>
    private static string TranslateScript => PageI18n.BuildScript();

    private async void ApplyTranslation()
    {
        if (!_webReady || _web.CoreWebView2 == null) return;
        try
        {
            await _web.CoreWebView2.ExecuteScriptAsync(TranslateScript);
            if (!_i18nLogged)
            {
                _i18nLogged = true;
                Log("i18n " + PageI18n.Source + " " + PageI18n.Count + " " + PageI18n.Diag + " " + PageI18n.ExternalFile);
            }
        }
        catch
        {
            // 页面还没准备好就等下一次
        }
    }

    /// <summary>鼠标在地图上晃的时候，用 OpenLayers 反算出光标下面的方块坐标（换维度也一样）。</summary>
    /// <summary>页脚那颗小 chip 和右侧面板的「光标位置」用同一份读数。</summary>
    private void SetCoordText(string text)
    {
        if (_mapCoord.Text != text) _mapCoord.Text = text;
        if (_panelBuilt && _cursorText.Text != text) _cursorText.Text = text;
    }

    private void StartHoverPoll()
    {
        _hoverTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _hoverTimer.Tick -= HoverTick;
        _hoverTimer.Tick += HoverTick;
        _hoverTimer.Start();
    }

    private async void HoverTick(object sender, EventArgs e)
    {
        if (!_webReady || _web.CoreWebView2 == null) return;
        if (_web.Visibility != Visibility.Visible) return;
        if (_web.ActualWidth <= 1 || _web.ActualHeight <= 1) return;

        // 光标进没进地图区域，用系统光标坐标判断（子窗口不吃 WPF 的鼠标事件）
        if (!GetCursorPos(out var cur)) return;
        Point origin;
        try
        {
            origin = _web.PointToScreen(new Point(0, 0));
        }
        catch
        {
            return;
        }
        var lx = cur.X - origin.X;
        var ly = cur.Y - origin.Y;
        if (lx < 0 || ly < 0 || lx > _web.ActualWidth || ly > _web.ActualHeight)
        {
            SetCoordText("把鼠标移到地图上");
            return;
        }
        _hoverFx = Math.Clamp(lx / _web.ActualWidth, 0, 1);
        _hoverFy = Math.Clamp(ly / _web.ActualHeight, 0, 1);

        var fx = _hoverFx.ToString("0.####", CultureInfo.InvariantCulture);
        var fy = _hoverFy.ToString("0.####", CultureInfo.InvariantCulture);
        try
        {
            var raw = await _web.CoreWebView2.ExecuteScriptAsync(
                "window.__cclCoord ? window.__cclCoord(" + fx + "," + fy + ") : ''");
            var text = raw == null ? "" : raw.Trim('"');
            if (text.StartsWith("DBG", StringComparison.Ordinal))
            {
                Log("coord-dbg " + text);
                text = "";
            }
            SetCoordText(string.IsNullOrWhiteSpace(text) ? "坐标没读出来" : text);
        }
        catch
        {
            // 探不到就先留着上一次的值
        }
    }

    private void RefreshPanelInfo()
    {
        if (!_panelBuilt) return;
        var (x, z) = CenterCoords();
        _centerText.Text = $"X {x}　Z {z}";
        _panelSeed.Text = "# " + SeedText();
        _panelVersion.Text = EditionName + " · " + CurrentVersionName;
        _dimText.Text = Dimensions[Math.Max(_dimIndex, 0)];
        if (_cursorText.Text != _mapCoord.Text) _cursorText.Text = _mapCoord.Text;
        RefreshMarkers();
        RefreshArea();
    }

    private (int X, int Z) CenterCoords()
    {
        var x = 0;
        var z = 0;
        var mi = Regex.Match(_loadedUrl ?? "", @"[?&#]x=(-?\d+)");
        if (mi.Success) int.TryParse(mi.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out x);
        var mz = Regex.Match(_loadedUrl ?? "", @"[?&#]z=(-?\d+)");
        if (mz.Success) int.TryParse(mz.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out z);
        if (_coordX.Text.Trim().Length > 0 && int.TryParse(_coordX.Text.Trim(), out var bx)) x = bx;
        if (_coordZ.Text.Trim().Length > 0 && int.TryParse(_coordZ.Text.Trim(), out var bz)) z = bz;
        return (x, z);
    }

    private void AddMarker()
    {
        var (x, z) = CenterCoords();
        var name = _markerName.Text.Trim();
        if (name.Length == 0) name = $"位置 {x}, {z}";
        _markers.Add(new SeedJournalPin { Name = name, X = x, Z = z, Dim = Dimensions[_dimIndex] });
        _markerName.Text = "";
        SaveMarkers($"添加地点「{name}」· X {x} Z {z}");
        RefreshMarkers();
        RefreshArea();
        _status.Text = $"已添加标记「{name}」X {x} Z {z}";
    }

    private void RefreshMarkers()
    {
        _markerList.Children.Clear();
        if (_markers.Count == 0)
        {
            _markerList.Children.Add(new TextBlock
            {
                Text = "还没有标记。把坐标填好或者把地图拖到位置，写个名字点「添加」。",
                Foreground = Dim, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4)
            });
            return;
        }
        foreach (var m in _markers.ToArray())
        {
            var row = new Border
            {
                Background = Panel2,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 6, 6, 6),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var col = new StackPanel();
            col.Children.Add(new TextBlock
            {
                Text = (m.Done ? "✓ " : "") + m.Name,
                Foreground = m.Done ? Dim : TextBrush, FontSize = 12, FontWeight = FontWeights.SemiBold
            });
            col.Children.Add(new TextBlock
            {
                Text = $"{m.Dim} · X {m.X} · Z {m.Z}", Foreground = Dim, FontSize = 11
            });
            Grid.SetColumn(col, 0);
            g.Children.Add(col);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var mark = m;
            var go = IconBtn("➤", "跳到这个坐标", () =>
            {
                _coordX.Text = mark.X.ToString(CultureInfo.InvariantCulture);
                _coordZ.Text = mark.Z.ToString(CultureInfo.InvariantCulture);
                LoadMap(true);
            });
            var tick = IconBtn("✓", "标为已完成", () =>
            {
                mark.Done = !mark.Done;
                mark.UpdatedAt = DateTime.Now;
                SaveMarkers($"{(mark.Done ? "完成" : "重新打开")}地点「{mark.Name}」");
                RefreshMarkers();
                RefreshArea();
            });
            var del = IconBtn("✕", "删掉这个标记", () =>
            {
                _markers.Remove(mark);
                SaveMarkers($"移除地点「{mark.Name}」");
                RefreshMarkers();
                RefreshArea();
            });
            btns.Children.Add(go);
            btns.Children.Add(tick);
            btns.Children.Add(del);
            Grid.SetColumn(btns, 1);
            g.Children.Add(btns);
            row.Child = g;
            _markerList.Children.Add(row);
        }
    }

    private void RefreshArea()
    {
        if (_markers.Count == 0)
        {
            _areaText.Text = "还没有标记，区域统计是空的。";
            return;
        }
        var done = 0;
        foreach (var m in _markers) if (m.Done) done++;
        var dims = "";
        foreach (var d in Dimensions)
        {
            var n = 0;
            foreach (var m in _markers) if (m.Dim == d) n++;
            if (n > 0) dims += $"{(dims.Length > 0 ? " · " : "")}{d} {n}";
        }
        _areaText.Text = $"共 {_markers.Count} 个标记，已完成 {done} 个。\n按维度：{dims}";
    }

    private void LoadMarkers()
    {
        LoadJournal();
        _markers.Clear();
        if (_journalEntry != null) _markers.AddRange(_journalEntry.Pins);
    }

    private void LoadJournal()
    {
        var key = SeedText() + "|" + JournalVersionKey;
        if (key == _journalKey && _journalEntry != null)
        {
            RefreshJournalUi();
            return;
        }

        SaveCurrentNote();
        _journalKey = key;
        _journalEntry = SeedJournalStore.Get(SeedText(), JournalVersionKey);
        SeedJournalStore.ImportLegacyMarkers(_journalEntry);
        SeedJournalStore.MarkOpened(_journalEntry);
        _journalNote.Text = _journalEntry.Note;
        _markers.Clear();
        _markers.AddRange(_journalEntry.Pins);
        RefreshJournalUi();
    }

    private void SaveCurrentNote(bool announce = false)
    {
        if (_journalEntry == null) return;
        var note = _journalNote.Text.Trim();
        if (note == _journalEntry.Note)
        {
            if (announce) _status.Text = "备注没有变化。";
            return;
        }
        _journalEntry.Note = note;
        SeedJournalStore.Save(_journalEntry, "更新了旅途备注");
        RefreshJournalUi();
        if (announce) _status.Text = "备注已经写进昔涟手账。";
    }

    private void ToggleJournalStar()
    {
        LoadJournal();
        if (_journalEntry == null) return;
        SaveCurrentNote();
        _journalEntry.Starred = !_journalEntry.Starred;
        SeedJournalStore.Save(_journalEntry, _journalEntry.Starred ? "给这颗种子点亮了星星" : "取消了种子标星");
        RefreshJournalUi();
        _status.Text = _journalEntry.Starred ? "这颗种子已经标星收藏。" : "已经取消标星，手账记录仍然保留。";
    }

    private void RefreshJournalUi()
    {
        if (_journalEntry == null) return;
        _journalStarText.Text = _journalEntry.Starred ? "★ 已收藏" : "☆ 收藏种子";
        _journalTimeline.Children.Clear();
        foreach (var evt in _journalEntry.Events.AsEnumerable().Reverse().Take(5))
            _journalTimeline.Children.Add(new TextBlock
            {
                Text = $"{evt.Time:MM-dd HH:mm}  {evt.Text}",
                Foreground = Dim, FontSize = 11, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            });
    }

    private void OpenJournal()
    {
        LoadJournal();
        SaveCurrentNote();
        new WindowSeedJournal { Owner = this }.Show();
    }

    private async Task ExportShareCard()
    {
        try
        {
            LoadJournal();
            SaveCurrentNote();
            if (_journalEntry == null) return;
            BitmapImage? map = null;
            if (_webReady && _web.CoreWebView2 != null && _web.Visibility == Visibility.Visible)
            {
                try
                {
                    using var stream = new MemoryStream();
                    await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
                    stream.Position = 0;
                    map = new BitmapImage();
                    map.BeginInit();
                    map.CacheOption = BitmapCacheOption.OnLoad;
                    map.StreamSource = stream;
                    map.EndInit();
                    map.Freeze();
                }
                catch (Exception ex)
                {
                    Log("share map capture failed: " + ex.Message);
                }
            }
            var file = SeedJournalShare.SaveWithDialog(_journalEntry, map, this);
            _status.Text = file == null ? "已取消导出。" : "竖版分享卡已保存：" + file;
            RefreshJournalUi();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "导出分享卡", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveMarkers(string? timelineText = null)
    {
        try
        {
            LoadJournal();
            SaveCurrentNote();
            if (_journalEntry == null) return;
            _journalEntry.Pins = _markers.ToList();
            SeedJournalStore.Save(_journalEntry, timelineText);
            RefreshJournalUi();
        }
        catch (Exception ex)
        {
            Log("save journal markers failed: " + ex.Message);
            _status.Text = "标记保存失败：" + ex.Message;
        }
    }

    // ————————————————— 从存档读种子 —————————————————

    private void ImportSeedFromSaves()
    {
        try
        {
            var root = Path.Combine(AppContext.BaseDirectory, ".minecraft", "saves");
            if (!Directory.Exists(root))
            {
                _status.Text = "没找到存档目录：" + root;
                return;
            }
            string best = null;
            var bestTime = DateTime.MinValue;
            foreach (var dir in Directory.GetDirectories(root))
            {
                var lv = Path.Combine(dir, "level.dat");
                if (!File.Exists(lv)) continue;
                var t = File.GetLastWriteTime(lv);
                if (t <= bestTime) continue;
                bestTime = t;
                best = lv;
            }
            if (best == null)
            {
                _status.Text = "这个实例还没有存档。";
                return;
            }
            var seed = ReadLevelSeed(best);
            if (seed == null)
            {
                _status.Text = "读不出种子：" + Path.GetFileName(Path.GetDirectoryName(best));
                return;
            }
            _seed.Text = seed.Value.ToString(CultureInfo.InvariantCulture);
            _status.Text = "已从存档「" + Path.GetFileName(Path.GetDirectoryName(best)) + "」导入种子 " + _seed.Text;
            RefreshPanelInfo();
            LoadMap(true);
        }
        catch (Exception ex)
        {
            _status.Text = "导入失败：" + ex.Message;
        }
    }

    private static long? ReadLevelSeed(string file)
    {
        try
        {
            using var fs = File.OpenRead(file);
            using var gz = new GZipStream(fs, CompressionMode.Decompress);
            using var ms = new MemoryStream();
            gz.CopyTo(ms);
            var bytes = ms.ToArray();
            var tag = Encoding.ASCII.GetBytes("RandomSeed");
            for (var i = 0; i + tag.Length + 8 <= bytes.Length; i++)
            {
                var hit = true;
                for (var j = 0; j < tag.Length; j++)
                {
                    if (bytes[i + j] == tag[j]) continue;
                    hit = false;
                    break;
                }
                if (!hit) continue;
                var p = i + tag.Length;
                long v = 0;
                for (var k = 0; k < 8; k++) v = (v << 8) | bytes[p + k];
                return v;
            }
        }
        catch
        {
            // 存档被占用或者不是 gzip 的 level.dat，直接当作读不到
        }
        return null;
    }

    private static void Log(string message)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "ccl-seed.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
        }
        catch
        {
            // 记日志失败不影响功能
        }
    }

    private string CurrentUrl(bool bust = false)
    {
        var platform = CurrentVersions[Math.Clamp(_versionIndex, 0, CurrentVersions.Length - 1)].Platform;
        // 只改 # 后面的部分浏览器不会重新加载页面，换种子时补一个查询参数逼它重来一次
        var query = bust ? "?r=" + DateTime.Now.Ticks : "";
        var x = string.IsNullOrWhiteSpace(_coordX.Text) ? "0" : _coordX.Text.Trim();
        var z = string.IsNullOrWhiteSpace(_coordZ.Text) ? "0" : _coordZ.Text.Trim();
        return "https://www.chunkbase.com/apps/seed-map" + query
               + "#seed=" + Uri.EscapeDataString(SeedText())
               + "&platform=" + platform
               + "&x=" + Uri.EscapeDataString(x)
               + "&z=" + Uri.EscapeDataString(z)
               + "&dimension=" + DimensionParams[Math.Max(_dimIndex, 0)]
;
    }

    private async void LoadMap(bool force)
    {
        if (!_webReady)
        {
            _status.Text = "地图还在准备，等一两秒再点。";
            return;
        }

        _meta.Text = EditionName + " " + CurrentVersionName + " · " + Dimensions[Math.Max(_dimIndex, 0)];
        var url = CurrentUrl(force);
        if (!force && url == _loadedUrl) return;

        LoadJournal();
        RefreshPanelInfo();
        _loadedUrl = url;
        _navStarted = DateTime.Now;
        HideMap();
        _status.Text = "正在把种子 " + SeedText() + " 的地图拉过来……";
        Log("navigate " + url);
        _navTicks = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        try
        {
            _web.CoreWebView2.Navigate(url);
        }
        catch (Exception ex)
        {
            _status.Text = "导航失败：" + ex.Message;
            ShowMap();
            return;
        }

        _ = WaitForMapAsync(_navStarted);
    }

    /// <summary>
    /// 地图是页面脚本异步画出来的，WebView2 的 NavigationCompleted 也不总在需要的时候到，
    /// 干脆自己轮询：连接上脚本、把页面收成只有地图，铺满整窗了才把浏览器露出来。
    /// </summary>
    private async Task WaitForMapAsync(DateTime token)
    {
        var ready = false;
        var probe = MapIntroScript.Replace("__CCL_TS__", (_navTicks - 150).ToString());
        _placeholderActions.Visibility = Visibility.Collapsed;
        _placeholderTime.Text = "已等 0.0 秒";
        for (var i = 0; i < 120; i++)
        {
            if (token != _navStarted || _web.CoreWebView2 == null) return;
            try
            {
                ready = await _web.CoreWebView2.ExecuteScriptAsync(probe) == "true";
            }
            catch (Exception ex)
            {
                Log("probe failed at " + i + ": " + ex.Message);
            }

            if (ready) break;
            _placeholderTime.Text = "已等 " + (DateTime.Now - _navStarted).TotalSeconds.ToString("0.0") + " 秒";
            await Task.Delay(200);
        }

        if (token != _navStarted) return;

        var secs = (DateTime.Now - _navStarted).TotalSeconds;
        Log("ready " + ready + " in " + secs.ToString("0.00") + "s");
        if (!ready)
        {
            // 没铺开就绝不把浏览器露出来，否则会看到 Chunkbase 的官网首页
            _status.Text = "地图没画出来（等了 " + secs.ToString("0.0") + " 秒）。可以点重试，或者用浏览器打开。";
            _placeholderTime.Text = "网络慢、或者 Chunkbase 那边正忙";
            _placeholderActions.Visibility = Visibility.Visible;
            return;
        }

        _status.Text = "地图已经放进来了（" + secs.ToString("0.0") + " 秒）。滚轮缩放，拖拽平移。";
        // 画布重画要一点时间，多等一会儿再露出来，免得先看到一块空白
        await Task.Delay(800);
        if (token != _navStarted) return;
        ShowMap();
    }

    private void OpenInBrowser()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(CurrentUrl()) { UseShellExecute = true });
            _status.Text = "已经在浏览器里打开了。";
        }
        catch (Exception ex)
        {
            _status.Text = "打不开浏览器：" + ex.Message;
        }
    }

    // ————————————————— 种子 —————————————————

    private string SeedText() => string.IsNullOrWhiteSpace(_seed.Text) ? "0" : _seed.Text.Trim();

    private void CopyText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            _status.Text = "已经复制到剪贴板了：" + text;
        }
        catch
        {
            _status.Text = "剪贴板被别的程序占着，过一会儿再试。";
        }
    }
}