using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using PCL.Core.UI.Theme;
using PCL.Network;

namespace PCL;

public partial class FormMain
{
    private const double DlConsoleBarWidth = 286d;

    private readonly Queue<double> _dlSpeedHistory = new();
    private DispatcherTimer? _dlConsoleTimer;
    private DispatcherTimer? _labFollowTimer;
    private int _labFollowHue;
    private bool _dlConsoleCollapsed;
    private bool _dlConsoleInited;

    /// <summary>应用窗口圆角（配色实验室里的圆角滑块在用）。</summary>
    public void ApplyWindowRadius(int radius)
    {
        try
        {
            radius = Math.Clamp(radius, 0, 24);
            RectForm.RadiusX = radius;
            RectForm.RadiusY = radius;
            var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(this);
            if (chrome is not null)
                chrome.CornerRadius = new CornerRadius(radius);
        }
        catch
        {
            // 忽略：运行时改圆角失败不影响启动器
        }
    }

    private void InitColorLabFollowTime()
    {
        _labFollowHue = ThemeLab.ResolveHue(DateTime.Now);
        _labFollowTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _labFollowTimer.Tick += (_, _) => CheckColorLabFollowTime();
        _labFollowTimer.Start();
    }

    private void CheckColorLabFollowTime()
    {
        try
        {
            var lab = ThemeLab.Current;
            if (!lab.Enabled || !lab.FollowTime) return;
            var hue = ThemeLab.ResolveHue(DateTime.Now);
            if (hue == _labFollowHue) return;
            _labFollowHue = hue;
            ThemeService.ApplyColorResources();
            ThemeManager.ThemeRefresh();
        }
        catch
        {
            // 配色刷新失败不影响使用
        }
    }

    private void InitDownloadConsole()
    {
        if (_dlConsoleInited) return;
        _dlConsoleInited = true;
        try
        {
            var flag = System.IO.Path.Combine(AppContext.BaseDirectory, "PCL", "download-console-collapsed.flag");
            _dlConsoleCollapsed = File.Exists(flag);
        }
        catch
        {
            _dlConsoleCollapsed = false;
        }

        _dlConsoleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _dlConsoleTimer.Tick += (_, _) => RefreshDownloadConsole();
        _dlConsoleTimer.Start();
        UpdateDownloadConsoleVisibility();
    }

    private void UpdateDownloadConsoleVisibility()
    {
        var onDownload = pageCurrent == PageType.Download;
        PanDlConsole.Visibility = onDownload && !_dlConsoleCollapsed ? Visibility.Visible : Visibility.Collapsed;
        BtnDlConsoleExpand.Visibility = onDownload && _dlConsoleCollapsed ? Visibility.Visible : Visibility.Collapsed;
        if (onDownload) RefreshDownloadConsole();
    }

    private void SetDownloadConsoleCollapsed(bool collapsed)
    {
        _dlConsoleCollapsed = collapsed;
        try
        {
            var folder = System.IO.Path.Combine(AppContext.BaseDirectory, "PCL");
            var flag = System.IO.Path.Combine(folder, "download-console-collapsed.flag");
            if (collapsed)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(flag, "1");
            }
            else if (File.Exists(flag))
            {
                File.Delete(flag);
            }
        }
        catch
        {
            // 忽略折叠状态写入失败
        }

        UpdateDownloadConsoleVisibility();
    }

    private void BtnDlConsoleMin_Click(object sender, EventArgs e)
        => SetDownloadConsoleCollapsed(true);

    private void BtnDlConsoleExpand_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => SetDownloadConsoleCollapsed(false);

    private void BtnDlConsoleManage_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => PageChange(PageType.TaskManager);

    private void BtnDlConsoleGo_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => SetDownloadConsoleCollapsed(true);

    private Brush GetConsoleBrush(string key, Brush fallback)
    {
        try
        {
            return TryFindResource(key) as Brush ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private void RefreshDownloadConsole()
    {
        if (!_dlConsoleInited) return;
        if (pageCurrent != PageType.Download) return;

        try
        {
            var speed = Math.Max(0d, ModNet.NetManager.Speed);
            var remain = ModNet.NetManager.FileRemain;
            var connections = ModNet.NetManager.ConnectionCount;

            var active = ModLoader.loaderTaskbar
                .Where(l => l.show && (l.State == ModBase.LoadState.Loading || l.State == ModBase.LoadState.Waiting))
                .ToList();

            LabDlSpeed.Text = ModBase.GetString((long)speed) + "/s";
            LabDlConsoleState.Text = active.Count > 0 ? "下载中" : "空闲";
            LabDlConsoleMeta.Text = $"{connections} / {ModNet.NetTaskConnectionLimit} 线程  ·  剩余 {remain} 个文件";
            BtnDlConsoleExpand.Text = active.Count > 0 || speed > 1d
                ? $"下载 {ModBase.GetString((long)speed)}/s · {active.Count} 个任务"
                : "下载指挥台 · 空闲";

            // 速度波形：最近 40 个采样点，自动按当前峰值归一
            _dlSpeedHistory.Enqueue(speed);
            while (_dlSpeedHistory.Count > 40) _dlSpeedHistory.Dequeue();
            var samples = _dlSpeedHistory.ToArray();
            var max = Math.Max(1d, samples.Max());
            var points = new PointCollection(40);
            for (var i = 0; i < 40; i++)
            {
                var idx = samples.Length - 40 + i;
                var value = idx >= 0 ? samples[idx] : 0d;
                var x = i * (DlConsoleBarWidth / 39d);
                var y = 42d - value / max * 38d;
                points.Add(new Point(x, y));
            }

            PolyDlHistory.Points = points;

            // 任务列表（最多 3 条）
            PanDlTasks.Children.Clear();
            if (active.Count == 0)
            {
                PanDlTasks.Children.Add(new TextBlock
                {
                    Text = "现在很安静。\n去挑一个版本或整合包，下载任务会出现在这里。",
                    FontSize = 12,
                    LineHeight = 19,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = GetConsoleBrush("ColorBrush3", Brushes.Gray)
                });
                return;
            }

            foreach (var task in active.Take(3))
            {
                var progress = Math.Clamp(task.Progress, 0d, 1d);
                var row = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
                var head = new Grid();
                head.ColumnDefinitions.Add(new ColumnDefinition());
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var title = new TextBlock
                {
                    Text = (task.name ?? "下载任务").Replace("\r", " ").Replace("\n", " "),
                    FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = GetConsoleBrush("ColorBrush1", Brushes.Black)
                };
                var percent = new TextBlock
                {
                    Text = task.State == ModBase.LoadState.Waiting ? "等待中" : $"{Math.Round(progress * 100)}%",
                    FontSize = 11,
                    Margin = new Thickness(8, 0, 0, 0),
                    Foreground = GetConsoleBrush("ColorBrush3", Brushes.Gray)
                };
                Grid.SetColumn(percent, 1);
                head.Children.Add(title);
                head.Children.Add(percent);

                var bar = new Grid { Height = 5, Margin = new Thickness(0, 5, 0, 0), ClipToBounds = true };
                bar.Children.Add(new Border
                {
                    Background = GetConsoleBrush("ColorBrushSemiTransparent", Brushes.LightGray),
                    CornerRadius = new CornerRadius(3)
                });
                bar.Children.Add(new Border
                {
                    Background = GetConsoleBrush("ColorBrush1", Brushes.HotPink),
                    CornerRadius = new CornerRadius(3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Width = DlConsoleBarWidth * progress
                });

                row.Children.Add(head);
                row.Children.Add(bar);
                PanDlTasks.Children.Add(row);
            }
        }
        catch
        {
            // 下载队列在切换时可能被清空，忽略本轮刷新
        }
    }
}
