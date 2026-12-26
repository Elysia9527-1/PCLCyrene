using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace PCL.Cyrene;

/// <summary>
/// 发现新版本的更新弹窗：昔涟插画头部 + 版本对比 + 更新日志 + 两个独立下载通道（GitHub / Gitee）。
/// </summary>
public class WindowUpdateDialog : Window
{
    private readonly CyreneUpdater.Feed _feed;
    private readonly TextBlock _status;
    private readonly ProgressBar _bar;
    private readonly Button _btnGitHub;
    private readonly Button _btnGitee;

    private static readonly Brush Pink = new SolidColorBrush(Color.FromRgb(0xF4, 0x6A, 0xA8));
    private static readonly Brush PinkDeep = new SolidColorBrush(Color.FromRgb(0xB4, 0x57, 0x8A));
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0x3A, 0x2D, 0x34));
    private static readonly Brush Sub = new SolidColorBrush(Color.FromRgb(0x9A, 0x8A, 0x92));
    private static readonly Brush CardBorder = new SolidColorBrush(Color.FromRgb(0xF0, 0xDE, 0xE8));
    private static readonly Brush CardBorderHot = new SolidColorBrush(Color.FromRgb(0xF4, 0xA6, 0xCC));

    public WindowUpdateDialog(CyreneUpdater.Feed feed)
    {
        _feed = feed;
        Title = "发现新版本 · 昔涟";
        var work = SystemParameters.WorkArea;
        Width = 640;
        Height = Math.Min(720, work.Height - 32);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        ShowInTaskbar = false;

        var root = new Border
        {
            CornerRadius = new CornerRadius(24),
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFC, 0xFE)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF3, 0xDC, 0xE8)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect
            {
                BlurRadius = 30, ShadowDepth = 6, Direction = 270, Opacity = 0.22,
                Color = Color.FromRgb(0x7A, 0x35, 0x58)
            }
        };
        Content = root;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(206) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Child = grid;

        // ---------- 头部：昔涟插画 + 头像 ----------
        var header = new Border
        {
            CornerRadius = new CornerRadius(24, 24, 0, 0),
            Background = new LinearGradientBrush(
                Color.FromRgb(0xFF, 0xF2, 0xFA), Color.FromRgb(0xFF, 0xE0, 0xEF), new Point(0, 0), new Point(1, 1))
        };
        grid.Children.Add(header);

        var hgrid = new Grid();
        header.Child = hgrid;
        hgrid.SizeChanged += (_, _) =>
        {
            if (hgrid.ActualWidth > 0 && hgrid.ActualHeight > 0)
                hgrid.Clip = TopRoundedRect(hgrid.ActualWidth, hgrid.ActualHeight, 24);
        };

        var art = LoadPackedImage("Images/cyrene-bg.jpg", "Images/cyrene-bg.png");
        if (art is not null)
        {
            // 取插画右侧偏上的一块（人物所在区域），UniformToFill 铺满头部
            var artBrush = new ImageBrush(art)
            {
                Stretch = Stretch.UniformToFill,
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = new Rect(0.28, 0.06, 0.72, 0.48),
                Opacity = 0.92
            };
            hgrid.Children.Add(new Rectangle { Fill = artBrush, IsHitTestVisible = false });
        }

        // 左浅右透的粉白渐变，保证左侧文字清晰、右侧插画透出
        hgrid.Children.Add(new Rectangle
        {
            IsHitTestVisible = false,
            Fill = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xF9, 0xFC), 0.0),
                    new GradientStop(Color.FromArgb(0xE6, 0xFF, 0xF4, 0xFA), 0.36),
                    new GradientStop(Color.FromArgb(0x66, 0xFF, 0xEE, 0xF7), 0.68),
                    new GradientStop(Color.FromArgb(0x1A, 0xFF, 0xE2, 0xF1), 1.0)
                }
            }
        });

        // 底部渐隐到正文底色
        hgrid.Children.Add(new Rectangle
        {
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Bottom,
            Height = 74,
            Fill = new LinearGradientBrush(
                Color.FromArgb(0x00, 0xFF, 0xFC, 0xFE), Color.FromArgb(0xFF, 0xFF, 0xFC, 0xFE),
                new Point(0, 0), new Point(0, 1))
        });

        // 装饰层：星屑 + 头像外的涟漪圈
        var deco = new Canvas { IsHitTestVisible = false };
        hgrid.Children.Add(deco);

        var ring = new Ellipse
        {
            Width = 136, Height = 136,
            Stroke = new SolidColorBrush(Color.FromArgb(0x77, 0xF2, 0x9B, 0xC8)),
            StrokeThickness = 1.3,
            StrokeDashArray = new DoubleCollection { 4, 4 }
        };
        Canvas.SetLeft(ring, 483);
        Canvas.SetTop(ring, -7);
        deco.Children.Add(ring);

        foreach (var (ch, x, y, sz, color) in new (string, double, double, double, Color)[]
                 {
                     ("✦", 470, 96, 17, Color.FromRgb(0xF4, 0x6A, 0xA8)),
                     ("✧", 482, 16, 12, Color.FromRgb(0xF2, 0x9B, 0xC8)),
                     ("❅", 474, 150, 15, Color.FromRgb(0xE2, 0x8A, 0xBD)),
                     ("✦", 610, 148, 12, Color.FromRgb(0xF2, 0x9B, 0xC8)),
                     ("·", 448, 54, 22, Color.FromArgb(0xAA, 0xF4, 0x6A, 0xA8))
                 })
        {
            var sp = new TextBlock { Text = ch, FontSize = sz, Foreground = new SolidColorBrush(color) };
            Canvas.SetLeft(sp, x);
            Canvas.SetTop(sp, y);
            deco.Children.Add(sp);
        }

        // 昔涟头像（取启动器图标里的昔涟头像）
        var avatarImg = LoadPackedImage("Images/icon.png");
        var avatar = new Border
        {
            Width = 74,
            Height = 74,
            CornerRadius = new CornerRadius(37),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 24, 52, 0),
            Effect = new DropShadowEffect
            {
                BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = 0.28,
                Color = Color.FromRgb(0xC0, 0x5C, 0x90)
            }
        };
        if (avatarImg is not null)
        {
            avatar.Background = new ImageBrush(avatarImg) { Stretch = Stretch.UniformToFill };
        }
        else
        {
            avatar.Background = Pink;
            avatar.Child = new TextBlock
            {
                Text = "昔", FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
        }
        hgrid.Children.Add(avatar);

        // 头像下的小签名
        hgrid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF)),
            Padding = new Thickness(8, 2, 8, 3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 106, 58, 0),
            Child = new TextBlock
            {
                Text = "昔涟 ♪", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = PinkDeep
            }
        });

        // 左侧标题区
        var hero = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(30, 20, 0, 0)
        };
        hero.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xF2, 0xB6, 0xD4)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 3, 9, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = "PCL 昔涟版 · 新版本通知", FontSize = 10.5, FontWeight = FontWeights.SemiBold,
                Foreground = PinkDeep
            }
        });

        var title = new TextBlock
        {
            FontSize = 29, FontWeight = FontWeights.Bold, Foreground = Ink, Margin = new Thickness(0, 8, 0, 0)
        };
        title.Inlines.Add(new Run("发现新版本"));
        title.Inlines.Add(new Run("♪") { Foreground = Pink, FontSize = 21, FontWeight = FontWeights.Bold });
        hero.Children.Add(title);

        // 版本胶囊
        var verRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        verRow.Children.Add(Pill("v" + ChangeLog.CurrentVersion, false));
        verRow.Children.Add(new TextBlock
        {
            Text = "→", Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
            Foreground = PinkDeep, FontSize = 13
        });
        verRow.Children.Add(Pill("v" + _feed.Version, true));
        hero.Children.Add(verRow);
        string updSha = !string.IsNullOrWhiteSpace(_feed.UpdateSha256) ? _feed.UpdateSha256 : (!string.IsNullOrWhiteSpace(_feed.GitHubUpdateSha256) ? _feed.GitHubUpdateSha256 : _feed.GiteeUpdateSha256);
        if (!string.IsNullOrWhiteSpace(updSha))
        {
            hero.Children.Add(new TextBlock
            {
                Text = "更新包 SHA256  " + updSha.Substring(0, Math.Min(16, updSha.Length)) + "…",
                FontSize = 10, Foreground = PinkDeep, Margin = new Thickness(0, 6, 0, 0), Opacity = 0.85
            });
        }

        hero.Children.Add(new TextBlock
        {
            Text = "昔涟把新的版本收好啦，选一条顺手的通道带它回家吧♪",
            FontSize = 11.5, Foreground = PinkDeep,
            Margin = new Thickness(0, 9, 0, 0), MaxWidth = 400, TextWrapping = TextWrapping.Wrap
        });
        hgrid.Children.Add(hero);

        var close = ChannelButton("✕", new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
            PinkDeep, Brushes.Transparent, FontWeights.Normal, 14);
        close.Width = 28;
        close.Height = 28;
        close.FontSize = 11.5;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Margin = new Thickness(0, 12, 12, 0);
        close.Click += (_, _) => Close();
        hgrid.Children.Add(close);

        // ---------- 正文 ----------
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(26, 10, 20, 0)
        };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);

        var body = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
        scroll.Content = body;

        var logCount = CountLogSections();
        var logHead = new Grid();
        logHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        logHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var logLeft = new StackPanel { Orientation = Orientation.Horizontal };
        logLeft.Children.Add(new Border
        {
            Width = 4, Height = 16, CornerRadius = new CornerRadius(2), Background = Pink,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
        });
        logLeft.Children.Add(new TextBlock
        {
            Text = "更新日志", FontWeight = FontWeights.SemiBold, FontSize = 15, Foreground = Ink,
            VerticalAlignment = VerticalAlignment.Center
        });
        logLeft.Children.Add(new TextBlock
        {
            Text = " ·ω·)", FontSize = 12, Foreground = PinkDeep,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(2, 0, 0, 1)
        });
        Grid.SetColumn(logLeft, 0);
        logHead.Children.Add(logLeft);

        var metaParts = new List<string> { $"已加载 {logCount} 份更新记录" };
        if (_feed.UpdateSize > 0) metaParts.Add($"更新包 {_feed.UpdateSize / 1048576.0:0.0} MB");
        if (_feed.PublishedAt.HasValue) metaParts.Add(_feed.PublishedAt.Value.LocalDateTime.ToString("MM-dd HH:mm") + " 发布");
        var logRight = new TextBlock
        {
            Text = string.Join(" · ", metaParts), FontSize = 10.5, Foreground = Sub,
            VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 0, 2)
        };
        Grid.SetColumn(logRight, 1);
        logHead.Children.Add(logRight);
        body.Children.Add(logHead);

        var notesBox = new Border
        {
            Margin = new Thickness(0, 8, 0, 0),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xF8, 0xFC)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xE3, 0xEC)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 12, 10),
            Height = 186
        };
        var notesText = new TextBlock
        {
            Text = CyreneUpdater.BuildNotes(_feed),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.2,
            LineHeight = 19,
            Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0x3C, 0x43))
        };
        var notesScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            CanContentScroll = false
        };
        notesScroll.Content = notesText;
        notesBox.Child = notesScroll;
        body.Children.Add(notesBox);

        body.Children.Add(new TextBlock
        {
            Text = "「慢慢来，更新好了，人家就在新版本里等你♪」",
            FontSize = 10.8, Foreground = PinkDeep, Opacity = 0.78,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 6, 2, 0)
        });

        // 通道一：GitHub Releases
        var ghReady = !string.IsNullOrWhiteSpace(_feed.GitHubUpdateUrl);
        _btnGitHub = ChannelButton("立即更新", Pink, Brushes.White, Brushes.Transparent);
        _btnGitHub.Click += OnGitHubUpdate;
        _btnGitHub.IsEnabled = ghReady;
        body.Children.Add(ChannelCard("GH",
            new LinearGradientBrush(Color.FromRgb(0x46, 0x4E, 0x5C), Color.FromRgb(0x24, 0x29, 0x2F),
                new Point(0, 0), new Point(0, 1)),
            "GitHub Releases", "海外",
            ghReady
                ? "从 GitHub 官方 Release 下载更新包" + (_feed.GitHubUpdateSize > 0 ? $" · {_feed.GitHubUpdateSize / 1048576.0:0.0} MB" : "") + " · 海外线路，国内可能慢一点"
                : "这个版本还没有上传 GitHub 更新包，可以试试右边的 Gitee",
            _btnGitHub));

        // 通道二：Gitee 仓库
        var giteeReady = !string.IsNullOrWhiteSpace(_feed.GiteeUpdateUrl);
        _btnGitee = ChannelButton("立即更新", Pink, Brushes.White, Brushes.Transparent);
        _btnGitee.Click += OnGiteeUpdate;
        _btnGitee.IsEnabled = giteeReady;
        body.Children.Add(ChannelCard("G",
            new LinearGradientBrush(Color.FromRgb(0xE2, 0x47, 0x4B), Color.FromRgb(0xC7, 0x1D, 0x23),
                new Point(0, 0), new Point(0, 1)),
            "Gitee 仓库", "国内",
            giteeReady
                ? "从 Gitee 仓库下载更新包" + (_feed.GiteeUpdateSize > 0 ? $" · {_feed.GiteeUpdateSize / 1048576.0:0.0} MB" : "") + " · 国内线路，下载更快"
                : "这个版本还没有上传 Gitee 更新包，可以试试左边的 GitHub",
            _btnGitee));

        // 进度
        _bar = new ProgressBar
        {
            Height = 6,
            Margin = new Thickness(0, 14, 0, 0),
            Foreground = Pink,
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xE6, 0xEE)),
            BorderThickness = new Thickness(0),
            Visibility = Visibility.Collapsed
        };
        body.Children.Add(_bar);

        _status = new TextBlock
        {
            Margin = new Thickness(0, 8, 0, 6),
            FontSize = 11.5,
            Foreground = PinkDeep,
            TextWrapping = TextWrapping.Wrap,
            Text = ""
        };
        body.Children.Add(_status);

        // ---------- 底部 ----------
        var footer = new Grid { Margin = new Thickness(26, 8, 30, 20) };
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);

        var btnOk = ChannelButton("好的", new SolidColorBrush(Color.FromRgb(0xF8, 0xF1, 0xF5)),
            Ink, new SolidColorBrush(Color.FromRgb(0xEF, 0xDF, 0xE7)), FontWeights.Normal);
        btnOk.Height = 42;
        btnOk.Click += (_, _) => Close();
        Grid.SetColumn(btnOk, 0);
        footer.Children.Add(btnOk);

        var btnManual = ChannelButton("手动下载", Brushes.White,
            PinkDeep, new SolidColorBrush(Color.FromRgb(0xF0, 0xC9, 0xDD)), FontWeights.Normal);
        btnManual.Height = 42;
        btnManual.Click += (_, _) =>
        {
            try
            {
                var url = !string.IsNullOrWhiteSpace(_feed.PageUrl)
                    ? _feed.PageUrl
                    : (_feed.Source == "Gitee" ? CyreneUpdater.GiteeReleasesPageUrl : CyreneUpdater.ReleasesPageUrl);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url, UseShellExecute = true
                });
            }
            catch { }
        };
        Grid.SetColumn(btnManual, 2);
        footer.Children.Add(btnManual);
    }

    private int CountLogSections()
    {
        var n = 0;
        var local = ChangeLog.NotesAfter(ChangeLog.CurrentVersion);
        foreach (var part in local.Split(new[] { "【CCL V" }, StringSplitOptions.RemoveEmptyEntries)) n++;
        if (!string.IsNullOrWhiteSpace(_feed.Notes)) n++;
        if (n == 0) n = 1;
        return n;
    }

    private static Geometry TopRoundedRect(double w, double h, double r)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, r), true, true);
            ctx.ArcTo(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            ctx.LineTo(new Point(w - r, 0), true, false);
            ctx.ArcTo(new Point(w, r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            ctx.LineTo(new Point(w, h), true, false);
            ctx.LineTo(new Point(0, h), true, false);
        }
        geo.Freeze();
        return geo;
    }

    /// <summary>从主程序资源里取昔涟插画 / 头像，取不到返回 null（界面有兜底色）。</summary>
    private static BitmapImage? LoadPackedImage(params string[] files)
    {
        var names = new List<string>();
        var entry = Assembly.GetEntryAssembly();
        if (entry?.GetName().Name is { Length: > 0 } entryName) names.Add(entryName);
        names.Add("Cyrene Craft Launcher");
        names.Add("Plain Craft Launcher 2");

        foreach (var name in names)
        {
            foreach (var file in files)
            {
                try
                {
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.UriSource = new Uri($"pack://application:,,,/{name};component/{file}", UriKind.Absolute);
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.EndInit();
                    if (img.PixelWidth > 0) return img;
                }
                catch { }
            }
        }

        foreach (var file in files)
        {
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = new Uri(file, UriKind.Relative);
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                if (img.PixelWidth > 0) return img;
            }
            catch { }
        }

        return null;
    }

    private static Border Pill(string text, bool hot)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(11, 4, 11, 5),
            Background = hot ? Pink : Brushes.White,
            BorderBrush = hot ? Brushes.Transparent : new SolidColorBrush(Color.FromRgb(0xF0, 0xD2, 0xE3)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = text, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
                Foreground = hot ? Brushes.White : PinkDeep
            }
        };
    }

    private static Border ChannelCard(string badge, Brush badgeBg, string title, string tag, string sub,
        Button action)
    {
        var card = new Border
        {
            Margin = new Thickness(0, 12, 0, 0),
            Padding = new Thickness(12, 11, 12, 11),
            CornerRadius = new CornerRadius(16),
            Background = Brushes.White,
            BorderBrush = CardBorder,
            BorderThickness = new Thickness(1)
        };
        card.MouseEnter += (_, _) => card.BorderBrush = CardBorderHot;
        card.MouseLeave += (_, _) => card.BorderBrush = CardBorder;

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        card.Child = g;

        var icon = new Border
        {
            Width = 42, Height = 42, CornerRadius = new CornerRadius(21),
            Background = badgeBg,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = badge, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(icon, 0);
        g.Children.Add(icon);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new TextBlock
        {
            Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ink
        });
        titleRow.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xF0, 0xF7)),
            Padding = new Thickness(6, 1, 6, 2),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = tag, FontSize = 10, Foreground = PinkDeep, FontWeight = FontWeights.SemiBold
            }
        });
        texts.Children.Add(titleRow);
        texts.Children.Add(new TextBlock
        {
            Text = sub, FontSize = 11.5, Foreground = Sub, Margin = new Thickness(0, 3, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(texts, 2);
        g.Children.Add(texts);

        action.Width = 96;
        action.Height = 34;
        action.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(action, 3);
        g.Children.Add(action);

        return card;
    }

    private static Button ChannelButton(string text, Brush bg, Brush fg, Brush border,
        FontWeight? weight = null, double radius = 10)
    {
        var btn = new Button
        {
            Content = text,
            Background = bg,
            Foreground = fg,
            BorderBrush = border,
            BorderThickness = new Thickness(border == Brushes.Transparent ? 0 : 1),
            FontSize = 13,
            FontWeight = weight ?? FontWeights.SemiBold,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            Cursor = Cursors.Hand,
            Padding = new Thickness(0)
        };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.Name = "Bd";
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        bd.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
        bd.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
        bd.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        cp.SetBinding(ContentPresenter.ContentProperty, new Binding("Content") { RelativeSource = RelativeSource.TemplatedParent });
        bd.AppendChild(cp);
        tpl.VisualTree = bd;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.86));
        tpl.Triggers.Add(hover);

        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
        tpl.Triggers.Add(disabled);

        btn.Template = tpl;
        return btn;
    }

    private void SetStatus(string text) => _status.Text = text;

    private void MarkRetry(string label)
    {
        if (label == "GitHub") _btnGitHub.Content = "重试";
        else if (label == "Gitee") _btnGitee.Content = "重试";
    }

    private void SetBusy(bool busy)
    {
        _btnGitHub.IsEnabled = !busy && !string.IsNullOrWhiteSpace(_feed.GitHubUpdateUrl);
        _btnGitee.IsEnabled = !busy && !string.IsNullOrWhiteSpace(_feed.GiteeUpdateUrl);
    }

    private async void OnGitHubUpdate(object sender, RoutedEventArgs e)
    {
        var url = _feed.GitHubUpdateUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            SetStatus("这个版本还没有 GitHub 更新包，可以点「手动下载」或者用 Gitee 通道。");
            return;
        }
        await RunChannelDownloadAsync("GitHub", url, _feed.GitHubUpdateSha256 ?? "");
    }

    private async void OnGiteeUpdate(object sender, RoutedEventArgs e)
    {
        var url = _feed.GiteeUpdateUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            SetStatus("这个版本还没有 Gitee 更新包，可以点「手动下载」或者用 GitHub 通道。");
            return;
        }
        await RunChannelDownloadAsync("Gitee", url, _feed.GiteeUpdateSha256 ?? "");
    }

    private async Task RunChannelDownloadAsync(string label, string url, string sha)
    {
        SetBusy(true);
        _bar.Visibility = Visibility.Visible;
        _bar.Value = 0;
        SetStatus($"{label}：正在下载 V{_feed.Version}……");
        try
        {
            var zip = await CyreneUpdater.DownloadPackageAsync(url, _feed.Version, sha, p =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _bar.Value = p * 100;
                    SetStatus($"{label}：正在下载 V{_feed.Version} · {p * 100:0}%");
                }));
            });
            if (zip is null)
            {
                SetStatus($"{label}：下载完了但 SHA256 校验没过，更新包已经删掉。可以换另一个通道，或者手动下载。");
                _bar.Visibility = Visibility.Collapsed;
                MarkRetry(label);
                SetBusy(false);
                return;
            }
            _bar.Value = 100;
            SetStatus($"{label} 更新包校验通过，正在关闭启动器并覆盖安装……");
            CyreneUpdater.StartApplyAndExit(zip);
        }
        catch (Exception ex)
        {
            SetStatus($"{label} 下载失败：{ex.Message}");
            _bar.Visibility = Visibility.Collapsed;
            MarkRetry(label);
            SetBusy(false);
        }
    }
}
