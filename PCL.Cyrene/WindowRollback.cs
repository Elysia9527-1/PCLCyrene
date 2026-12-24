using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCL.Cyrene;

/// <summary>版本回滚保险箱：三份本地快照，选择后关闭启动器并原子化恢复运行文件。</summary>
public class WindowRollback : Window
{
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(66, 48, 62));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(135, 111, 128));
    private static readonly Brush Pink = new SolidColorBrush(Color.FromRgb(205, 102, 157));
    private static readonly Brush Border = new SolidColorBrush(Color.FromRgb(239, 215, 228));
    private readonly StackPanel _list = new();
    private readonly TextBlock _status = new() { FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _busy = new() { Height = 3, IsIndeterminate = true, Visibility = Visibility.Collapsed, Foreground = Pink };
    private bool _working;

    public WindowRollback()
    {
        Title = "版本回滚保险箱 · 昔涟";
        Width = 900; Height = 650; MinWidth = 720; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(255, 248, 252));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Foreground = Ink;

        var root = new Grid { Margin = new Thickness(28, 24, 28, 24) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "版本回滚保险箱", FontSize = 25, FontWeight = FontWeights.SemiBold, Foreground = Pink });
        titles.Children.Add(new TextBlock
        {
            Text = $"当前 {ChangeLog.CurrentVersion} · 自动保留最近 {VersionVault.KeepCount} 份 · 存档与实例数据不参与回滚",
            FontSize = 12, Foreground = Muted, Margin = new Thickness(0, 6, 0, 0)
        });
        DockPanel.SetDock(titles, Dock.Left); heading.Children.Add(titles);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var open = MakeButton("打开保险箱", false);
        open.Click += (_, _) =>
        {
            Directory.CreateDirectory(VersionVault.VaultDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{VersionVault.VaultDir}\"") { UseShellExecute = true });
        };
        var backup = MakeButton("备份当前版本", true);
        backup.Click += async (_, _) => await BackupNow();
        actions.Children.Add(open); actions.Children.Add(backup);
        DockPanel.SetDock(actions, Dock.Right); heading.Children.Add(actions);
        root.Children.Add(heading);

        var notice = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(252, 236, 245)), BorderBrush = Border,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 12)
        };
        notice.Child = new TextBlock
        {
            Text = "在线更新和本地更新前都会自动留下快照。回滚会关闭启动器，恢复程序、依赖、运行时与 Frp；失败时尝试恢复操作前版本。",
            FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap
        };
        Grid.SetRow(notice, 1); root.Children.Add(notice);
        Grid.SetRow(_busy, 2); root.Children.Add(_busy);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 8) };
        scroll.Content = _list;
        Grid.SetRow(scroll, 3); root.Children.Add(scroll);
        Grid.SetRow(_status, 4); root.Children.Add(_status);
        Content = root;
        Loaded += (_, _) => RefreshList();
    }

    private static Button MakeButton(string text, bool primary) => new()
    {
        Content = text, Height = 34, Padding = new Thickness(15, 0, 15, 0), Margin = new Thickness(8, 0, 0, 0),
        Background = primary ? Pink : Brushes.White, Foreground = primary ? Brushes.White : Pink,
        BorderBrush = primary ? Pink : Border, BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand
    };

    private async Task BackupNow()
    {
        if (_working) return;
        SetBusy(true, "正在把当前版本收进保险箱……");
        try
        {
            var created = await Task.Run(() => VersionVault.CreateSnapshot(ChangeLog.CurrentVersion, "手动备份"));
            RefreshList();
            _status.Text = $"已保存 {created.Version} · {created.FileCount} 个文件 · {FormatSize(created.SizeBytes)}";
        }
        catch (Exception ex) { _status.Text = "备份失败：" + ex.Message; }
        finally { SetBusy(false, _status.Text); }
    }

    private void RefreshList()
    {
        _list.Children.Clear();
        var snapshots = VersionVault.List();
        if (snapshots.Count == 0)
        {
            _list.Children.Add(new Border
            {
                Padding = new Thickness(24), Background = Brushes.White, BorderBrush = Border,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
                Child = new TextBlock
                {
                    Text = "保险箱里还空着。点右上角「备份当前版本」，或者等下一次更新自动留下一份。",
                    FontSize = 14, Foreground = Muted, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
                }
            });
            _status.Text = "尚无快照";
            return;
        }
        foreach (var item in snapshots) _list.Children.Add(SnapshotCard(item));
        _status.Text = $"共 {snapshots.Count} 份，合计 {FormatSize(snapshots.Sum(x => x.SizeBytes))} · 保存在 %LocalAppData%\\CyreneCraftLauncher\\version-vault";
    }

    private Border SnapshotCard(VersionSnapshot item)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = $"v{item.Version}", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Ink });
        text.Children.Add(new TextBlock { Text = item.Reason, FontSize = 12, Foreground = Pink, Margin = new Thickness(0, 5, 0, 0) });
        text.Children.Add(new TextBlock
        {
            Text = $"{item.CreatedAt:yyyy-MM-dd HH:mm:ss}  ·  {item.FileCount} 个文件  ·  {FormatSize(item.SizeBytes)}  ·  Frp {(item.IncludesFrp ? "已包含" : "未安装")}",
            FontSize = 12, Foreground = Muted, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap
        });
        grid.Children.Add(text);
        var restore = MakeButton("回到这个版本", true);
        restore.VerticalAlignment = VerticalAlignment.Center;
        restore.Click += (_, _) => ConfirmRollback(item);
        Grid.SetColumn(restore, 1); grid.Children.Add(restore);
        return new Border
        {
            Child = grid, Background = Brushes.White, BorderBrush = Border, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 12)
        };
    }

    private async void ConfirmRollback(VersionSnapshot item)
    {
        if (_working) return;
        var answer = MessageBox.Show(this,
            $"要回到 v{item.Version} 吗？\n\n启动器会关闭并恢复这份快照。当前版本会先另存为保护快照，实例、存档、手账与设置保持不变。",
            "昔涟 · 确认回滚", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        SetBusy(true, $"正在准备回到 v{item.Version}……");
        try
        {
            await Task.Run(() => VersionVault.StartRollback(item));
        }
        catch (Exception ex)
        {
            SetBusy(false, "回滚未能开始：" + ex.Message);
            MessageBox.Show(this, "回滚未能开始：" + ex.Message, "昔涟 · 回滚保险箱", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SetBusy(bool busy, string text)
    {
        _working = busy;
        _busy.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        _status.Text = text;
        IsEnabled = !busy;
    }

    private static string FormatSize(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / 1024d / 1024d:F1} MB" : $"{bytes / 1024d:F1} KB";
}
