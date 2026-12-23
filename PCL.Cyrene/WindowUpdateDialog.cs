using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace PCL.Cyrene;

/// <summary>
/// 发现新版本的更新弹窗：版本对比 + 更新日志 + 双下载通道（开源渠道 / Mirror酱）。
/// </summary>
public class WindowUpdateDialog : Window
{
    private readonly CyreneUpdater.Feed _feed;
    private readonly TextBlock _status;
    private readonly ProgressBar _bar;
    private readonly Button _btnGitHub;
    private readonly Button _btnMirror;

    private static readonly Brush Pink = new SolidColorBrush(Color.FromRgb(0xF4, 0x6A, 0xA8));
    private static readonly Brush PinkDeep = new SolidColorBrush(Color.FromRgb(0xB4, 0x57, 0x8A));
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0x3A, 0x2D, 0x34));
    private static readonly Brush Sub = new SolidColorBrush(Color.FromRgb(0x9A, 0x8A, 0x92));

    public WindowUpdateDialog(CyreneUpdater.Feed feed)
    {
        _feed = feed;
        Title = "发现新版本 · 昔涟";
        Width = 620;
        Height = 672;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        ShowInTaskbar = false;

        var root = new Border
        {
            CornerRadius = new CornerRadius(22),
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
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(148) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Child = grid;

        // ---------- 头部 ----------
        var header = new Border
        {
            CornerRadius = new CornerRadius(22, 22, 0, 0),
            ClipToBounds = true,
            Background = new LinearGradientBrush(
                Color.FromRgb(0xFF, 0xF3, 0xFA), Color.FromRgb(0xFF, 0xE3, 0xF1), new Point(0, 0), new Point(0, 1))
        };
        grid.Children.Add(header);
        var hgrid = new Grid();
        header.Child = hgrid;

        // 右上角装饰
        var deco = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
        hgrid.Children.Add(deco);
        deco.Children.Add(new Ellipse
        {
            Width = 170, Height = 170, Fill = new SolidColorBrush(Color.FromArgb(0x55, 0xF7, 0xA8, 0xCF)),
            Stroke = new SolidColorBrush(Color.FromArgb(0x66, 0xE8, 0x7C, 0xB4)), StrokeThickness = 1.4,
            StrokeDashArray = new DoubleCollection { 6, 5 }
        });
        Canvas.SetLeft(deco.Children[^1], 480);
        Canvas.SetTop(deco.Children[^1], -66);
        deco.Children.Add(new Ellipse
        {
            Width = 90, Height = 90, Fill = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            Stroke = new SolidColorBrush(Color.FromArgb(0x55, 0xF2, 0x9B, 0xC8)), StrokeThickness = 1.2
        });
        Canvas.SetLeft(deco.Children[^1], 512);
        Canvas.SetTop(deco.Children[^1], 18);
        foreach (var (ch, x, y, sz, br) in new (string, double, double, double, Brush)[]
                 {
                     ("✦", 470, 26, 18, Pink),
                     ("❄", 556, 60, 20, new SolidColorBrush(Color.FromRgb(0xE2, 0x8A, 0xBD))),
                     ("✧", 528, 96, 14, new SolidColorBrush(Color.FromRgb(0xF2, 0x9B, 0xC8))),
                     ("❅", 590, 20, 16, new SolidColorBrush(Color.FromRgb(0xF2, 0x9B, 0xC8))),
                 })
        {
            var sp = new TextBlock { Text = ch, FontSize = sz, Foreground = br };
            Canvas.SetLeft(sp, x);
            Canvas.SetTop(sp, y);
            deco.Children.Add(sp);
        }

        var title = new TextBlock
        {
            Text = "发现新版本",
            FontSize = 30,
            FontWeight = FontWeights.Bold,
            Foreground = Ink,
            Margin = new Thickness(30, 24, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        hgrid.Children.Add(title);

        // 版本胶囊
        var verRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(30, 82, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        verRow.Children.Add(Pill("v" + ChangeLog.CurrentVersion, false));
        verRow.Children.Add(new TextBlock
        {
            Text = "→", Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
            Foreground = PinkDeep, FontSize = 13
        });
        verRow.Children.Add(Pill("v" + _feed.Version, true));
        hgrid.Children.Add(verRow);

        var close = new Button
        {
            Content = "✕", Width = 30, Height = 30, FontSize = 12, Foreground = Sub,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 14, 14, 0), Cursor = Cursors.Hand
        };
        close.Click += (_, _) => Close();
        hgrid.Children.Add(close);

        // ---------- 正文 ----------
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(26, 14, 26, 0)
        };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);

        var body = new StackPanel();
        scroll.Content = body;

        var logCount = CountLogSections();
        var logHead = new StackPanel { Orientation = Orientation.Horizontal };
        logHead.Children.Add(new TextBlock
        {
            Text = "更新日志 |·ω·)", FontWeight = FontWeights.SemiBold, FontSize = 15, Foreground = Ink
        });
        logHead.Children.Add(new TextBlock
        {
            Text = $"已加载 {logCount} 份版本更新记录", FontSize = 11, Foreground = Sub,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 2)
        });
        body.Children.Add(logHead);

        var notesBox = new Border
        {
            Margin = new Thickness(0, 10, 0, 0),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xF9, 0xFC)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xE3, 0xEC)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 10),
            Height = 190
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

        // 开源渠道：国内 Gitee 优先，失败自动回退 GitHub
        _btnGitHub = ChannelButton("立即更新", Pink, Brushes.White, Brushes.Transparent);
        _btnGitHub.Click += OnGitHubUpdate;
        var openSub = !string.IsNullOrWhiteSpace(_feed.GiteeUpdateUrl)
            ? "国内 Gitee 优先，失败自动回退 GitHub"
            : "直接从 GitHub 下载并更新";
        body.Children.Add(ChannelCard("源", new SolidColorBrush(Color.FromRgb(0xF7, 0xF1, 0xF4)),
            "开源渠道", openSub, _btnGitHub, out var _unused1));

        // Mirror酱
        var hasCdk = !string.IsNullOrWhiteSpace(CyreneUpdater.MirrorCdk);
        _btnMirror = ChannelButton("立即更新", Pink, Brushes.White, Brushes.Transparent);
        _btnMirror.Click += OnMirrorUpdate;
        body.Children.Add(ChannelCard("⚡", new SolidColorBrush(Color.FromRgb(0xFF, 0xEC, 0xF5)),
            "Mirror酱 服务 ⚡",
            hasCdk
                ? "Mirror酱 用户可以通过 CDK 高速更新（支持任意版本间增量更新）"
                : "还没填 Mirror酱 CDK，去「设置 → 软件更新」填一下（支持任意版本间增量更新）",
            _btnMirror, out var _unused2));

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
        var footer = new Grid { Margin = new Thickness(26, 4, 26, 22) };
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

    private static Border ChannelCard(string glyph, Brush glyphBg, string title, string sub,
        Button action, out object unused)
    {
        unused = null!;
        var card = new Border
        {
            Margin = new Thickness(0, 14, 0, 0),
            Padding = new Thickness(14, 12, 14, 12),
            CornerRadius = new CornerRadius(14),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0xDF, 0xE7)),
            BorderThickness = new Thickness(1)
        };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        card.Child = g;

        var icon = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20),
            Background = glyphBg,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = glyph, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = PinkDeep,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(icon, 0);
        g.Children.Add(icon);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ink });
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

    private void SetBusy(bool busy)
    {
        _btnGitHub.IsEnabled = !busy;
        _btnMirror.IsEnabled = !busy;
    }

    private async void OnGitHubUpdate(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_feed.GiteeUpdateUrl) && string.IsNullOrWhiteSpace(_feed.GitHubUpdateUrl))
        {
            SetStatus("这个 Release 里没有找到更新包（Update.zip），请点「手动下载」。");
            return;
        }
        await RunOpenSourceDownloadAsync();
    }

    private async System.Threading.Tasks.Task RunOpenSourceDownloadAsync()
    {
        SetBusy(true);
        _bar.Visibility = Visibility.Visible;
        _bar.Value = 0;
        SetStatus($"正在下载 V{_feed.Version}……");
        var label = "开源";
        try
        {
            var zip = await CyreneUpdater.DownloadOpenSourceAsync(_feed,
                ch => label = ch,
                p =>
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _bar.Value = p * 100;
                        SetStatus($"{label}：正在下载 V{_feed.Version} · {p * 100:0}%");
                    }));
                });
            if (zip is null)
            {
                SetStatus("下载失败：Gitee 和 GitHub 都没拿到校验通过的更新包，可以再点一次，或者手动下载。");
                _bar.Visibility = Visibility.Collapsed;
                SetBusy(false);
                return;
            }
            _bar.Value = 100;
            SetStatus("更新包校验通过，正在关闭启动器并覆盖安装……");
            CyreneUpdater.StartApplyAndExit(zip);
        }
        catch (Exception ex)
        {
            SetStatus("下载失败：" + ex.Message);
            _bar.Visibility = Visibility.Collapsed;
            SetBusy(false);
        }
    }

    private async void OnMirrorUpdate(object sender, RoutedEventArgs e)
    {
        var cdk = CyreneUpdater.MirrorCdk;
        if (string.IsNullOrWhiteSpace(cdk))
        {
            SetStatus("还没填 Mirror酱 CDK：去「设置 → 软件更新」里填一下再来。");
            return;
        }
        SetBusy(true);
        SetStatus("正在问 Mirror酱……");
        var (url, sha, ver, err) = await CyreneUpdater.FetchMirrorAsync(cdk);
        if (!string.IsNullOrWhiteSpace(err) || string.IsNullOrWhiteSpace(url))
        {
            SetStatus(err ?? "Mirror酱没有返回下载地址。");
            SetBusy(false);
            return;
        }
        if (!string.IsNullOrWhiteSpace(ver) && !CyreneUpdater.IsNewer(ver, ChangeLog.CurrentVersion))
        {
            SetStatus($"Mirror酱那边最新是 V{ver}，不比当前版本新。");
            SetBusy(false);
            return;
        }
        await RunDownloadAsync(url!, sha ?? "", "Mirror酱");
    }

    private async System.Threading.Tasks.Task RunDownloadAsync(string url, string sha, string label)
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
                SetStatus("下载完了但 SHA256 校验没过，更新包已经删掉。可以再点一次，或者手动下载。");
                _bar.Visibility = Visibility.Collapsed;
                SetBusy(false);
                return;
            }
            _bar.Value = 100;
            SetStatus("更新包校验通过，正在关闭启动器并覆盖安装……");
            CyreneUpdater.StartApplyAndExit(zip);
        }
        catch (Exception ex)
        {
            SetStatus("下载失败：" + ex.Message);
            _bar.Visibility = Visibility.Collapsed;
            SetBusy(false);
        }
    }
}
