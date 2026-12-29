using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PCL.Cyrene;

/// <summary>V1.23 实时日志中心：跟随最新日志、关键字过滤、错误高亮、导出诊断。</summary>
public sealed class WindowLiveLog : Window
{
    private readonly ListBox _list = new();
    private readonly TextBox _filter = new() { Width = 170, Margin = new Thickness(0, 0, 8, 6) };
    private readonly TextBlock _path = new() { FontSize = 11, Foreground = Brushes.Gray, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly CheckBox _follow = new() { Content = "自动跟随", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 6) };
    private readonly ComboBox _level = new() { Width = 96, Margin = new Thickness(0, 0, 8, 6), ItemsSource = new[] { "全部级别", "只看 ERROR", "只看 WARN", "只看 INFO" }, SelectedIndex = 0 };
    private readonly CheckBox _pause = new() { Content = "暂停滚动", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 6) };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string _file = "";
    private DateTime _stamp;

    public WindowLiveLog()
    {
        Title = "实时日志中心 · 昔涟"; Width = 1000; Height = 680;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(252, 245, 251));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        var root = new DockPanel();
        var top = new StackPanel { Margin = new Thickness(18, 16, 18, 4) };
        top.Children.Add(HubKit.H("实时日志中心"));
        top.Children.Add(HubKit.Note("自动跟随最新的启动日志或实例 latest.log；ERROR / Exception 标红，WARN 标橙。"));
        top.Children.Add(HubKit.Row(
            new TextBlock { Text = "过滤 ", VerticalAlignment = VerticalAlignment.Center }, _filter, _level, _follow, _pause,
            HubKit.Btn("选择日志文件", PickFile, true),
            HubKit.Btn("导出当前日志", ExportCurrent),
            HubKit.Btn("刷新", () => { _stamp = DateTime.MinValue; Reload(); }),
            HubKit.Btn("导出诊断包", () => { try { string f = HubServices.ExportDiagnostics(); MessageBox.Show(this, "诊断包已生成：\n" + f, "导出完成"); } catch { } }),
            HubKit.Btn("打开日志目录", () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", Path.GetDirectoryName(_file)) { UseShellExecute = true }); } catch { } })
        ));
        top.Children.Add(_path);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        _list.FontFamily = new FontFamily("Consolas");
        _list.FontSize = 12;
        _list.Background = new SolidColorBrush(Color.FromRgb(30, 26, 34));
        _list.Foreground = new SolidColorBrush(Color.FromRgb(238, 230, 240));
        _list.BorderThickness = new Thickness(0);
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
        _filter.TextChanged += (_, _) => { _stamp = DateTime.MinValue; Reload(); };
        _level.SelectionChanged += (_, _) => { _stamp = DateTime.MinValue; Reload(); };
        _timer.Tick += (_, _) => { if (_follow.IsChecked == true && _pause.IsChecked != true) Reload(); };
        root.Children.Add(_list);
        Content = root;
        Loaded += (_, _) => { _file = FindLatestLog(); _timer.Start(); Reload(); };
        Closed += (_, _) => _timer.Stop();
    }

    private static string FindLatestLog()
    {
        var files = new List<string>();
        try
        {
            string baseDir = AppContext.BaseDirectory;
            string logDir = Path.Combine(baseDir, "PCL", "Log");
            if (Directory.Exists(logDir)) files.AddRange(Directory.GetFiles(logDir, "*.log"));
            foreach (var inst in HubServices.Instances())
            {
                string latest = Path.Combine(inst.PathIndie, "logs", "latest.log");
                if (File.Exists(latest)) files.Add(latest);
                string crash = Path.Combine(inst.PathIndie, "crash-reports");
                if (Directory.Exists(crash)) files.AddRange(Directory.GetFiles(crash, "*.txt"));
            }
        }
        catch { }
        return files.OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() ?? "";
    }

    private void PickFile()
    {
        var dlg = new OpenFileDialog { Filter = "日志 / 崩溃报告|*.log;*.txt;*.log.gz|所有文件|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        _file = dlg.FileName; _stamp = DateTime.MinValue; Reload();
    }

    private void ExportCurrent()
    {
        if (string.IsNullOrEmpty(_file) || !File.Exists(_file)) return;
        var dlg = new SaveFileDialog { Filter = "文本文件|*.txt", FileName = "CCL-log-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var lines = _list.Items.OfType<TextBlock>().Select(tb => tb.Text);
            File.WriteAllLines(dlg.FileName, lines, Encoding.UTF8);
            MessageBox.Show(this, "已导出当前筛选结果到：\n" + dlg.FileName, "导出完成");
        }
        catch (Exception ex) { MessageBox.Show(this, "导出失败：" + ex.Message, "导出失败"); }
    }

    private void Reload()
    {
        if (string.IsNullOrEmpty(_file) || !File.Exists(_file)) { _path.Text = "没有找到日志文件"; return; }
        try
        {
            var info = new FileInfo(_file);
            if (info.LastWriteTimeUtc == _stamp && _list.Items.Count > 0) return;
            _stamp = info.LastWriteTimeUtc;
            _path.Text = _file + "  ·  " + info.Length + " 字节  ·  " + info.LastWriteTime.ToString("MM-dd HH:mm:ss");
            var lines = new List<string>();
            using (var fs = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs, Encoding.UTF8, true))
            {
                while (!sr.EndOfStream) lines.Add(sr.ReadLine() ?? "");
            }
            int start = Math.Max(0, lines.Count - 300);
            string q = _filter.Text.Trim();
            string level = _level.SelectedItem as string ?? "全部级别";
            bool MatchLevel(string l)
            {
                bool isErr = l.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || l.Contains("Exception") || l.Contains("FATAL");
                bool isWarn = !isErr && l.Contains("WARN", StringComparison.OrdinalIgnoreCase);
                bool isInfo = !isErr && !isWarn && l.Contains("INFO", StringComparison.OrdinalIgnoreCase);
                return level switch
                {
                    "只看 ERROR" => isErr,
                    "只看 WARN" => isWarn,
                    "只看 INFO" => isInfo,
                    _ => true
                };
            }
            var show = lines.Skip(start)
                .Where(l => q.Length == 0 || l.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                .Where(MatchLevel)
                .TakeLast(280).ToList();
            _list.Items.Clear();
            foreach (var line in show)
            {
                Color color = Color.FromRgb(232, 226, 236);
                if (line.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || line.Contains("Exception") || line.Contains("FATAL"))
                    color = Color.FromRgb(255, 135, 155);
                else if (line.Contains("WARN", StringComparison.OrdinalIgnoreCase))
                    color = Color.FromRgb(255, 196, 120);
                else if (line.Contains("INFO", StringComparison.OrdinalIgnoreCase))
                    color = Color.FromRgb(160, 225, 200);
                _list.Items.Add(new TextBlock { Text = line, Foreground = new SolidColorBrush(color), TextWrapping = TextWrapping.NoWrap });
            }
            if (_list.Items.Count > 0) _list.ScrollIntoView(_list.Items[_list.Items.Count - 1]);
        }
        catch (Exception ex)
        {
            _path.Text = "读取失败：" + ex.Message;
        }
    }
}