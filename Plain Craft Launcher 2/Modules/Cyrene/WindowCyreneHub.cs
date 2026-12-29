using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using PCL.Core.App;
using PCL.Core.Minecraft.Profile;
using PCL.Network;
using PCL.Cyrene;

namespace PCL.Cyrene;

public sealed class WindowCyreneHub : Window
{
    private const string Accent = "#C04482";
    private readonly ContentControl _host = new();
    private readonly TextBlock _status = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(130, 110, 130)) };
    private readonly Dictionary<string, Button> _nav = new();
    private string _tab = "overview";

    public WindowCyreneHub()
    {
        Title = "昔涟工坊 · 窗口";
        Width = 1120;
        Height = 760;
        MinWidth = 980;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(252, 245, 251));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Content = BuildShell();
        _host.Content = new TextBlock { Text = "正在读取实例...", FontSize = 14, Foreground = Brushes.Gray, Margin = new Thickness(8) };
        Loaded += (_, _) =>
        {
            Task.Run(() =>
            {
                HubServices.Instances();
                Dispatcher.BeginInvoke(new Action(() => ShowPage("overview")));
            });
        };
    }

    private UIElement BuildShell()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(76) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });

        var header = new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(255, 232, 246), Color.FromRgb(238, 232, 255), 0),
            Child = new Grid
            {
                Margin = new Thickness(22, 0, 18, 0),
                Children =
                {
                    new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new TextBlock { Text = "昔涟工坊", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(150, 52, 104)) },
                            new TextBlock { Text = "实例、下载、模组、皮肤、联机、存档与诊断，都收在这里", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(120, 100, 120)), Margin = new Thickness(0, 3, 0, 0) }
                        }
                    },
                    new Button
                    {
                        Content = "关闭",
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center,
                        Padding = new Thickness(14, 4, 14, 4),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0)
                    }
                }
            }
        };
        ((Button)((Grid)header.Child).Children[1]).Click += (_, _) => Close();
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var body = new Grid { Margin = new Thickness(16, 12, 16, 8) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var navPanel = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 12, 0),
            Effect = Shadow(12, 3)
        };
        var navStack = new StackPanel();
        navPanel.Child = navStack;
        var tabs = new (string Key, string Title)[]
        {
            ("overview", "总览"), ("instances", "实例"), ("download", "下载"), ("mods", "模组与资源"),
            ("account", "账号与皮肤"), ("servers", "服务器与联机"), ("worlds", "种子与存档"),
            ("diagnostics", "诊断与日志"), ("desktop", "桌面与更新")
        };
        foreach (var t in tabs)
        {
            var b = new Button
            {
                Content = t.Title,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 9, 8, 9),
                Margin = new Thickness(0, 2, 0, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 13.5,
                Cursor = Cursors.Hand
            };
            string key = t.Key;
            b.Click += (_, _) => ShowPage(key);
            _nav[key] = b;
            navStack.Children.Add(b);
        }
        Grid.SetColumn(navPanel, 0);
        body.Children.Add(navPanel);

        var hostBorder = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(16),
            Effect = Shadow(16, 4)
        };
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _host,
            Padding = new Thickness(20)
        };
        hostBorder.Child = scroll;
        Grid.SetColumn(hostBorder, 1);
        body.Children.Add(hostBorder);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var footer = new Border
        {
            Background = Brushes.Transparent,
            Child = new Border
            {
                Margin = new Thickness(24, 0, 24, 8),
                Child = _status
            }
        };
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        return root;
    }

    private void ShowPage(string key)
    {
        _tab = key;
        foreach (var pair in _nav)
        {
            bool on = pair.Key == key;
            pair.Value.Background = on ? new SolidColorBrush(Color.FromRgb(253, 225, 238)) : Brushes.Transparent;
            pair.Value.Foreground = on ? new SolidColorBrush(Color.FromRgb(150, 52, 104)) : new SolidColorBrush(Color.FromRgb(60, 55, 70));
            pair.Value.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }
        _host.Content = key switch
        {
            "instances" => BuildInstances(),
            "download" => BuildDownload(),
            "mods" => BuildMods(),
            "account" => BuildAccount(),
            "servers" => BuildServers(),
            "worlds" => BuildWorlds(),
            "diagnostics" => BuildDiagnostics(),
            "desktop" => BuildDesktop(),
            _ => BuildOverview()
        };
        if (!HubServices.State.ReduceMotion && _host.Content is UIElement page)
        {
            try
            {
                page.RenderTransform = new TranslateTransform(0, 8);
                page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
                ((TranslateTransform)page.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            }
            catch { }
        }
        Say(key switch
        {
            "instances" => "实例页 · 当前选中的实例会同步回主界面",
            "download" => "下载页 · 线程与限速即时生效，配置会写入 PCL 设置",
            "mods" => "模组与资源 · 启停只移动文件，可随时还原",
            "account" => "账号与皮肤 · 离线名和皮肤库只在本地保存",
            "servers" => "服务器与联机 · 延迟由本机直接探测",
            "worlds" => "种子与存档 · 分享卡与快照都在本机",
            "diagnostics" => "诊断与日志 · 诊断包不会上传",
            "desktop" => "桌面与更新 · 托盘、热键、启动坞和更新设置",
            _ => "总览 · 选择左侧分类进入对应工作台"
        });
    }

    private void Say(string text) => _status.Text = text;

    // ---------- shared builders ----------
    private static TextBlock H(string text, double size = 18) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = FontWeights.SemiBold,
        Foreground = new SolidColorBrush(Color.FromRgb(55, 45, 65)),
        Margin = new Thickness(0, 0, 0, 8)
    };

    private static TextBlock Note(string text) => new()
    {
        Text = text,
        FontSize = 12.5,
        Foreground = new SolidColorBrush(Color.FromRgb(120, 105, 125)),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 10)
    };

    private static Border Card(UIElement child, double pad = 18, double marginBottom = 12)
    {
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(236, 255, 252, 254)),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(pad),
            Margin = new Thickness(0, 0, 0, marginBottom),
            BorderBrush = new SolidColorBrush(Color.FromRgb(245, 225, 237)),
            BorderThickness = new Thickness(1),
            Child = child
        };
    }

    private static DropShadowEffect Shadow(double blur, double depth) => new()
    {
        BlurRadius = blur,
        ShadowDepth = depth,
        Opacity = 0.16,
        Color = Color.FromRgb(120, 70, 110)
    };

    private static Button Btn(string text, Action click, bool primary = false, double width = 0)
    {
        var b = new Button
        {
            Content = text,
            Padding = new Thickness(13, 6, 13, 6),
            Margin = new Thickness(0, 0, 8, 8),
            FontSize = 12.5,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(0),
            Background = primary
                ? new SolidColorBrush(Color.FromRgb(196, 74, 138))
                : new SolidColorBrush(Color.FromRgb(247, 237, 245)),
            Foreground = primary ? Brushes.White : new SolidColorBrush(Color.FromRgb(110, 60, 100))
        };
        if (width > 0) b.Width = width;
        b.Click += (_, _) => click();
        return b;
    }

    private static WrapPanel Row(params UIElement[] items)
    {
        var p = new WrapPanel();
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    private static T? Find<T>(DependencyObject root, Func<T, bool> pred) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t && pred(t)) return t;
            var r = Find(c, pred);
            if (r != null) return r;
        }
        return null;
    }

    private void Open(Window w)
    {
        w.Owner = this;
        w.Show();
    }

    private static string Ask(string title, string initial = "", string hint = "")
    {
        var dlg = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.NoResize,
            Background = Brushes.White
        };
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 10, 0, 10), Padding = new Thickness(6, 4, 6, 4) };
        var result = "";
        var ok = new Button { Content = "确定", Width = 78, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "取消", Width = 78, IsCancel = true };
        ok.Click += (_, _) => { result = box.Text.Trim(); dlg.DialogResult = true; };
        var panel = new StackPanel { Margin = new Thickness(18) };
        if (!string.IsNullOrEmpty(hint)) panel.Children.Add(new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray });
        panel.Children.Add(box);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } });
        dlg.Content = panel;
        dlg.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return dlg.ShowDialog() == true ? result : "";
    }

    // ---------- pages ----------
    private UIElement BuildOverview()
    {
        var root = new StackPanel();
        root.Children.Add(H("欢迎回来，伙伴"));
        root.Children.Add(Note("这一版把大家提的美化与功能清单合进了一个工作台；主界面也换了柔光背景、Hero 卡片和新的启动反馈。"));

        var stats = new UniformGrid { Columns = 4, Margin = new Thickness(0, 4, 0, 12) };
        int instCount = HubServices.Instances().Count;
        int modCount = HubServices.Instances().Sum(i => { try { return HubServices.ListMods(i, true).Count; } catch { return 0; } });
        int profiles = 0;
        try { ProfileService.Load(); profiles = ProfileService.Profiles.Count; } catch { }
        int servers = HubServices.State.Servers.Count;
        foreach (var (label, value, color) in new[]
                 {
                     ("实例", instCount.ToString(), "#C04A8A"), ("模组", modCount.ToString(), "#4E9E8F"),
                     ("账号", profiles.ToString(), "#6B7BD4"), ("收藏服务器", servers.ToString(), "#D18446")
                 })
        {
            stats.Children.Add(Card(new StackPanel
            {
                Margin = new Thickness(0, 0, 8, 0),
                Children =
                {
                    new TextBlock { Text = value, FontSize = 26, FontWeight = FontWeights.SemiBold, Foreground = (Brush)new BrushConverter().ConvertFromString(color)! },
                    new TextBlock { Text = label, FontSize = 12, Foreground = Brushes.Gray }
                }
            }, 14, 0));
        }
        root.Children.Add(stats);

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("常用工作台", 15),
                Row(
                    Btn("启动前自检", () => Open(new WindowPreflight()), true),
                    Btn("崩溃分析", () => Open(new WindowCrash())),
                    Btn("模组更新", () => Open(new WindowModUpdate())),
                    Btn("资源库", () => Open(new WindowResourceLibrary())),
                    Btn("实例快照", () => ShowPage("instances"), true),
                    Btn("模组管理器", () => ShowPage("mods")),
                    Btn("皮肤库", () => ShowPage("account")),
                    Btn("服务器列表", () => ShowPage("servers")),
                    Btn("种子手账", () => Open(new WindowSeedJournal())),
                    Btn("日志医生", () => Open(new WindowLogDoctor())),
                    Btn("导出诊断包", ExportDiagnostics)
                )
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("最近启动的实例", 15),
                Note(HubServices.State.RecentInstances.Count == 0
                    ? "还没有记录。到实例页挑一个世界开始吧。"
                    : string.Join("    ·    ", HubServices.State.RecentInstances.Take(6))),
                Row(Btn("打开实例工作台", () => ShowPage("instances"), true))
            }
        }));
        return root;
    }

    private UIElement BuildInstances()
    {
        var root = new StackPanel();
        root.Children.Add(H("实例管理"));
        root.Children.Add(Note("切换当前实例、快照回滚、导入导出、自检和模组排查都在这一页。"));

        var insts = HubServices.Instances();
        var searchBox = new TextBox { Width = 200, Margin = new Thickness(0, 0, 10, 8), ToolTip = "按名称、标签或路径搜索实例" };
        var filterBox = new ComboBox { Width = 120, Margin = new Thickness(0, 0, 10, 8), ItemsSource = new[] { "全部", "收藏", "有标签" } };
        filterBox.SelectedIndex = 0;
        var picker = new ComboBox { Width = 280, Margin = new Thickness(0, 0, 10, 8) };
        var info = new TextBlock { FontSize = 12.5, Foreground = Brushes.DimGray, Margin = new Thickness(0, 4, 0, 0) };
        var listPanel = new StackPanel();

        List<PCL.McInstance> FilteredInstances()
        {
            string q = searchBox.Text.Trim();
            string filter = filterBox.SelectedItem as string ?? "全部";
            return insts.Where(i =>
            {
                if (filter == "收藏" && !HubServices.State.FavoriteInstances.Contains(i.Name)) return false;
                if (filter == "有标签" && string.IsNullOrWhiteSpace(HubServices.InstanceTag(i.Name))) return false;
                if (q.Length == 0) return true;
                return i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                       HubServices.InstanceTag(i.Name).Contains(q, StringComparison.OrdinalIgnoreCase) ||
                       i.PathIndie.Contains(q, StringComparison.OrdinalIgnoreCase);
            }).OrderByDescending(i => HubServices.State.RecentInstances.IndexOf(i.Name)).ToList();
        }

        void RefreshPicker()
        {
            var kept = picker.SelectedItem as string;
            var filtered = FilteredInstances();
            picker.ItemsSource = filtered.Select(i => i.Name).ToList();
            string? currentName = HubServices.Selected?.Name;
            if (kept != null && filtered.Any(i => i.Name == kept)) picker.SelectedItem = kept;
            else if (currentName != null && filtered.Any(i => i.Name == currentName)) picker.SelectedItem = currentName;
            else if (filtered.Count > 0) picker.SelectedItem = filtered[0].Name;
            RefreshList();
            RefreshInfo();
        }

        PCL.McInstance? Pick()
        {
            string? name = picker.SelectedItem as string;
            return insts.FirstOrDefault(i => i.Name == name) ?? HubServices.Selected;
        }
        void RefreshList()
        {
            listPanel.Children.Clear();
            var filtered = FilteredInstances();
            if (filtered.Count == 0)
            {
                listPanel.Children.Add(Note("没有匹配的实例。换个关键词，或把筛选切回「全部」。"));
                return;
            }
            foreach (var inst in filtered.Take(40))
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                bool fav = HubServices.State.FavoriteInstances.Contains(inst.Name);
                string tag = HubServices.InstanceTag(inst.Name);
                var btns = new StackPanel { Orientation = Orientation.Horizontal };
                var captured = inst;
                btns.Children.Add(Btn("选中", () => { picker.SelectedItem = captured.Name; }, false));
                btns.Children.Add(Btn("标签", () =>
                {
                    string t = Ask("实例标签", HubServices.InstanceTag(captured.Name), "例如：生存 / 模组 / 测试 / 联机");
                    HubServices.SetInstanceTag(captured.Name, t);
                    RefreshPicker();
                }, false));
                DockPanel.SetDock(btns, Dock.Right);
                row.Children.Add(btns);
                row.Children.Add(new TextBlock
                {
                    Text = (fav ? "★ " : "☆ ") + inst.Name + (tag.Length > 0 ? "  [" + tag + "]" : ""),
                    Width = 280, VerticalAlignment = VerticalAlignment.Center
                });
                row.Children.Add(new TextBlock { Text = inst.PathIndie, Foreground = Brushes.Gray, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
                listPanel.Children.Add(row);
            }
        }
        void RefreshInfo()
        {
            var inst = Pick();
            if (inst == null) { info.Text = "没有找到实例。先在启动器里下载或导入一个版本。"; return; }
            bool fav = HubServices.State.FavoriteInstances.Contains(inst.Name);
            string tag = HubServices.InstanceTag(inst.Name);
            info.Text = ("路径：" + inst.PathIndie + "    " + (fav ? "★ 已收藏" : "未收藏") + (tag.Length > 0 ? "    #" + tag : "")).Replace("\n", " ");
        }
        searchBox.TextChanged += (_, _) => RefreshPicker();
        filterBox.SelectionChanged += (_, _) => RefreshPicker();
        picker.SelectionChanged += (_, _) => RefreshInfo();
        RefreshPicker();

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                Row(new TextBlock { Text = "选择实例  ", VerticalAlignment = VerticalAlignment.Center }, picker, Btn("设为当前并同步", () => { var i = Pick(); if (i == null) return; HubServices.SelectInstance(i); ShowPage("instances"); }, true), Btn("收藏 / 取消收藏", () =>
                {
                    var i = Pick(); if (i == null) return;
                    if (!HubServices.State.FavoriteInstances.Remove(i.Name)) HubServices.State.FavoriteInstances.Add(i.Name);
                    HubServices.SaveState(); RefreshInfo();
                })),
                info
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("启动与备份", 15),
                Row(
                    Btn("启动这个实例", () => { var i = Pick(); if (i == null) return; HubServices.SelectInstance(i); Dispatcher.BeginInvoke(new Action(() => { Close(); HubServices.LaunchSelected(); })); }, true),
                    Btn("新建快照", () => { var i = Pick(); if (i == null) return; string note = Ask("快照备注", DateTime.Now.ToString("MM-dd HH:mm") + " 手动快照"); if (note.Length == 0 && note == null) return; var f = HubServices.Snapshot(i, note); Say("快照已保存：" + Path.GetFileName(f)); ShowPage("instances"); }),
                    Btn("快照列表 / 恢复", () => { var i = Pick(); if (i == null) return; Open(new WindowInstanceSnapshots(i)); }),
                    Btn("导出实例", () => { var i = Pick(); if (i == null) return; var dlg = new SaveFileDialog { Filter = "实例压缩包|*.zip", FileName = HubServices.SafeName(i.Name) + "-instance.zip" }; if (dlg.ShowDialog(this) == true) { HubServices.ExportInstance(i, dlg.FileName); Say("已导出：" + dlg.FileName); } }),
                    Btn("导入实例", () => { var dlg = new OpenFileDialog { Filter = "实例压缩包|*.zip" }; if (dlg.ShowDialog(this) == true) { string name = Ask("导入为新实例", Path.GetFileNameWithoutExtension(dlg.FileName).Replace("-instance", "")); if (string.IsNullOrWhiteSpace(name)) return; HubServices.ImportInstance(dlg.FileName, name); Say("导入完成：" + name); ShowPage("instances"); } })
                )
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("检查与排查", 15),
                Row(
                    Btn("启动前自检", () => Open(new WindowPreflight()), true),
                    Btn("崩溃日志分析", () => Open(new WindowCrash())),
                    Btn("依赖冲突检查", () => { var i = Pick(); if (i == null) return; var issues = HubServices.DependencyIssues(i); MessageBox.Show(this, issues.Count == 0 ? "没有发现缺失前置或重复模组。" : string.Join("\n", issues), "依赖检查"); }),
                    Btn("模组批量管理", () => { var i = Pick(); if (i == null) return; Open(new WindowModManager(i)); }),
                    Btn("资源包 / 光影 / 数据包", () => { var i = Pick(); if (i == null) return; Open(new WindowPackManager(i)); }),
                    Btn("存档备份", () => Open(new WindowSaveBackup())),
                    Btn("整合包导出", () => Open(new WindowPackExport()))
                )
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("实例搜索、标签与收藏", 15),
                Row(searchBox, filterBox, new TextBlock { Text = "名称 / 标签 / 路径", VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.Gray, FontSize = 11 }),
                listPanel,
                Row(Btn("刷新实例列表", () => { HubServices.Instances(); ShowPage("instances"); }, true))
            }
        }));
        var bedrockPanel = new StackPanel();
        foreach (var preview in new[] { false, true })
        {
            var info2 = preview ? ModBedrock.IsInstalledQuick(true) : ModBedrock.IsInstalledQuick(false);
            string label = preview ? "基岩版预览版" : "基岩版正式版";
            bedrockPanel.Children.Add(Row(
                new TextBlock { Text = label + (info2 ? "  ·  已安装" : "  ·  未检测到"), VerticalAlignment = VerticalAlignment.Center, Width = 230 },
                Btn("启动", () =>
                {
                    bool ok = ModBedrock.Launch(preview, out string msg);
                    Say(ok ? "已启动" + label : msg);
                }, true),
                Btn("世界", () => { var worlds = HubServices.BedrockWorlds(preview); MessageBox.Show(this, worlds.Count == 0 ? "没有找到基岩版世界。" : string.Join("\n", worlds.Select(w => w.Name + "  ·  " + (w.Size / 1048576d).ToString("F1") + " MB" + (w.Healthy ? "" : "  ⚠ 可能损坏"))), label + " 世界"); }),
                Btn("数据目录", () =>
                {
                    string dir = HubServices.BedrockDataDir(preview);
                    if (Directory.Exists(dir)) Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
                    else Say("目录尚未创建，先启动一次基岩版。");
                })
            ));
        }
        root.Children.Add(Card(new StackPanel { Children = { H("Minecraft 基岩版", 15), Note("正式版与预览版可分别启动；世界列表直接读取本地数据目录。"), bedrockPanel } }));
        return root;
    }

    private UIElement BuildDownload()
    {
        var root = new StackPanel();
        root.Children.Add(H("下载队列与速度"));
        root.Children.Add(Note("线程、单文件连接和限速会立即应用到当前下载引擎；夜间下载模式会降低界面里显示的速度提醒。"));

        var thread = new TextBox { Width = 80, Text = Config.Download.ThreadLimit.ToString(), Margin = new Thickness(0, 0, 14, 0) };
        var conn = new TextBox { Width = 80, Text = Config.Download.FileConnectionLimit.ToString(), Margin = new Thickness(0, 0, 14, 0) };
        var speed = new TextBox { Width = 80, Text = Config.Download.SpeedLimit.ToString(), Margin = new Thickness(0, 0, 10, 0) };

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("下载引擎参数", 15),
                Row(new TextBlock { Text = "后台任务线程  ", VerticalAlignment = VerticalAlignment.Center }, thread,
                    new TextBlock { Text = "单文件连接  ", VerticalAlignment = VerticalAlignment.Center }, conn,
                    new TextBlock { Text = "限速档位  ", VerticalAlignment = VerticalAlignment.Center }, speed,
                    Btn("应用", () =>
                    {
                        int t = int.TryParse(thread.Text, out var a) ? Math.Clamp(a, 0, 512) : Config.Download.ThreadLimit;
                        int c = int.TryParse(conn.Text, out var b) ? Math.Clamp(b, 0, 64) : Config.Download.FileConnectionLimit;
                        int s = int.TryParse(speed.Text, out var d) ? Math.Clamp(d, 0, 42) : Config.Download.SpeedLimit;
                        Config.Download.ThreadLimit = t;
                        Config.Download.FileConnectionLimit = c;
                        Config.Download.SpeedLimit = s;
                        ModSetup.ToolDownloadThread(t);
                        ModSetup.ToolDownloadFileConnection(c);
                        ModSetup.ToolDownloadSpeed(s);
                        Say("下载参数已应用：线程 " + t + " · 单文件 " + c + " · 限速档 " + s + "（41 以下为限速，42 不限速）");
                    }, true)),
                Note("限速档位：0~14 是 0.1MB/s 一档，15~31 每档 0.5MB/s，32~41 每档 1MB/s，42 表示不限速。")
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("任务与下载源", 15),
                Row(
                    Btn("下载指挥台开关", () => Say("在主界面下载页右下角可以折叠/展开下载指挥台。"), true),
                    Btn("暂停 / 继续全部任务", () => { ModNet.DownloadPaused = !ModNet.DownloadPaused; Say(ModNet.DownloadPaused ? "下载已暂停" : "已经继续下载"); }),
                    Btn("夜间下载模式", () => { HubServices.State.NightDownload = !HubServices.State.NightDownload; HubServices.SaveState(); Say("夜间下载模式：" + (HubServices.State.NightDownload ? "开" : "关")); }),
                    Btn("查看资源库", () => Open(new WindowResourceLibrary()))
                ),
                Note("源测速会记录各 CDN 的实际吞吐，排序日志可在日志中心查看。")
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("整合包与队列", 15),
                Note("下载已自动分文件记录状态，可暂停后恢复；整合包差异更新点右边按钮，按 .mrpack 里的 SHA1 只下变化的文件。"),
                Row(
                    Btn("导入整合包", () => { HubServices.LaunchInstallZip(); Say("已在主窗口打开导入流程"); }),
                    Btn("整合包差异更新", () => Open(new WindowModpackDiff()), true),
                    Btn("资源包 / 光影库", () => Open(new WindowResourceLibrary())),
                    Btn("下载任务管理", () => Say("请到主窗口 下载 → 任务管理 查看队列。"))
                )
            }
        }));
        var srcText = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(90, 75, 95)) };
        Action refreshSrc = () =>
        {
            var stats = HubServices.DownloadSourceStats();
            srcText.Text = stats.Count == 0
                ? "还没有实测数据，下载几个文件后会显示吞吐、延迟、成功率与综合权重。"
                : string.Join("\n", stats.Select((s, i) =>
                    $"{i + 1}. {s.Host}    吞吐 {s.SpeedMBps:F2} MB/s · 延迟 {s.LatencyMs:F0} ms · 成功 {s.SuccessRate * 100:F0}% ({s.Attempts} 次) · 权重 {s.Weight:F2}" +
                    (s.SpeedMBps < 0.4 || s.SuccessRate < 0.5 ? "    ⚠ 慢源/不稳" : "")));
        };
        refreshSrc();
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("下载源权重与慢源提示", 15), srcText,
                Row(Btn("刷新实测速度", refreshSrc, true),
                    Btn("重置源统计", () => { HubServices.ResetSourceStats(); refreshSrc(); Say("下载源统计已重置"); }),
                    Btn("打开日志中心", () => Open(new WindowLiveLog())))
            }
        }));

        var taskBox = new StackPanel();
        Action refreshTaskRows = null!;
        refreshTaskRows = () =>
        {
            taskBox.Children.Clear();
            var keys = DownloadResourceManager.ActiveTaskKeys();
            if (keys.Count == 0)
            {
                taskBox.Children.Add(Note("当前没有进行中的下载任务。开始下载版本或整合包后回到这里刷新，就能按任务暂停或限速。"));
                return;
            }
            foreach (var key in keys)
            {
                var k = key;
                bool paused = DownloadResourceManager.IsTaskPaused(k);
                var limitText = new TextBox { Width = 74, Text = Math.Round(DownloadResourceManager.GetTaskSpeedLimit(k) / 1024d).ToString("F0"), Margin = new Thickness(0, 0, 6, 0) };
                taskBox.Children.Add(Row(
                    new TextBlock { Text = (paused ? "⏸ " : "▶ ") + k, Width = 190, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = "限速 KB/s（0 不限）", VerticalAlignment = VerticalAlignment.Center },
                    limitText,
                    Btn("应用限速", () =>
                    {
                        if (!double.TryParse(limitText.Text, out var kb) || kb < 0) { Say("请输入不小于 0 的数字"); return; }
                        DownloadResourceManager.SetTaskSpeedLimit(k, kb * 1024d);
                        Say(k + " 限速已设为 " + (kb <= 0 ? "不限速" : kb.ToString("F0") + " KB/s"));
                    }),
                    Btn(paused ? "继续" : "暂停", () =>
                    {
                        DownloadResourceManager.SetTaskPaused(k, !DownloadResourceManager.IsTaskPaused(k));
                        refreshTaskRows();
                    }),
                    Btn("优先（暂停其他）", () =>
                    {
                        foreach (var other in DownloadResourceManager.ActiveTaskKeys())
                            if (!string.Equals(other, k, StringComparison.OrdinalIgnoreCase))
                                DownloadResourceManager.SetTaskPaused(other, true);
                        DownloadResourceManager.SetTaskPaused(k, false);
                        refreshTaskRows();
                        Say(k + " 已设为优先下载，其余进行中的任务已暂时让出带宽");
                    }, false)
                ));
            }
        };
        refreshTaskRows();
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("任务级暂停与单任务限速", 15),
                Note("按实例、资源文件、依赖库等下载组分别暂停或限速；全局暂停按钮依然对所有任务生效。"),
                taskBox,
                Row(Btn("刷新任务列表", refreshTaskRows, true),
                    Btn("清空单任务限速", () =>
                    {
                        foreach (var key in DownloadResourceManager.ActiveTaskKeys()) DownloadResourceManager.SetTaskSpeedLimit(key, 0);
                        refreshTaskRows();
                        Say("已清空进行中任务的单独限速");
                    }))
            }
        }));
        return root;
    }

    private UIElement BuildMods()
    {
        var root = new StackPanel();
        root.Children.Add(H("模组与资源"));
        root.Children.Add(Note("批量启停、依赖冲突检查、更新前备份和资源包管理都集中在这里。"));

        var insts = HubServices.Instances();
        var picker = new ComboBox { Width = 260, Margin = new Thickness(0, 0, 10, 8), ItemsSource = insts.Select(i => i.Name).ToList() };
        picker.SelectedItem = HubServices.Selected?.Name ?? (insts.Count > 0 ? insts[0].Name : null);
        PCL.McInstance? Pick() => insts.FirstOrDefault(i => i.Name == (picker.SelectedItem as string)) ?? HubServices.Selected;
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                Row(new TextBlock { Text = "目标实例  ", VerticalAlignment = VerticalAlignment.Center }, picker),
                Row(
                    Btn("打开模组管理器", () => { var i = Pick(); if (i != null) Open(new WindowModManager(i)); }, true),
                    Btn("资源包 / 光影 / 数据包", () => { var i = Pick(); if (i != null) Open(new WindowPackManager(i)); }),
                    Btn("Modrinth 更新与前置", () => { var i = Pick(); if (i != null) Open(new WindowModrinthUpdater(i)); }),
                    Btn("一键禁用重复模组", () => { var i = Pick(); if (i == null) return; int n = HubServices.DisableDuplicateMods(i); Say(n == 0 ? "没有发现重复模组" : $"已禁用 {n} 个重复项，保留最新版本"); }),
                    Btn("备份模组", () => { var i = Pick(); if (i == null) return; string f = HubServices.BackupMods(i); Say("模组已备份：" + f); }),
                    Btn("依赖冲突检查", () => { var i = Pick(); if (i == null) return; var issues = HubServices.DependencyIssues(i); MessageBox.Show(this, issues.Count == 0 ? "没有发现缺失前置或重复模组。" : string.Join("\n", issues), "依赖检查"); })
                )
            }
        }));
        root.Children.Add(Card(new StackPanel
        {
            Children = { H("小提示", 15), Note("禁用模组只是把 jar 改名/移动到 mods-disabled，随时可以再启用；更新前会先出一份 zip 备份。") }
        }));
        return root;
    }

    private UIElement BuildAccount()
    {
        var root = new StackPanel();
        root.Children.Add(H("账号与皮肤"));

        ProfileService.Load();
        var profiles = ProfileService.Profiles.ToList();
        var current = ProfileService.Current;
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("多账号面板", 15),
                Note("当前：" + (current == null ? "未选择" : current.UserName + "（" + current.ProfileType + "）")),
                Note("账号令牌与密码由 Windows CNG / DPAPI（当前用户）加密保存，不落明文；这里只展示账号列表，不会回显任何密钥。已配置令牌的账号：" + profiles.Count(p => !string.IsNullOrWhiteSpace(p.AccessToken)) + " 个。"),
                new TextBlock { Text = string.Join("\n", profiles.Select(p => ((p.ProfileId == current?.ProfileId) ? "● " : "○ ") + p.UserName + "  ·  " + p.ProfileType)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,8) },
                Row(
                    Btn("新建 / 切换离线账号", () =>
                    {
                        string name = Ask("离线账号名", current?.UserName ?? "Steve", "输入一个离线玩家名，最多 16 个字符。");
                        if (string.IsNullOrWhiteSpace(name)) return;
                        HubServices.ApplyOfflineProfile(name);
                        ShowPage("account");
                    }, true),
                    Btn("删除当前离线账号", () =>
                    {
                        if (current == null) { Say("没有选中的账号"); return; }
                        if (MessageBox.Show(this, "删除账号 " + current.UserName + "？", "确认", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                        ProfileService.Remove(current); ProfileService.Save(); ShowPage("account");
                    }),
                    Btn("打开账号设置", () => { Close(); if (ModMain.frmMain != null) ModMain.frmMain.PageChange(new FormMain.PageStackData { page = FormMain.PageType.Setup }); }),
                    Btn("导出账号清单（不含令牌）", () =>
                    {
                        var dlg = new SaveFileDialog { Filter = "账号清单|*.txt", FileName = "ccl-accounts.txt" };
                        if (dlg.ShowDialog(this) != true) return;
                        File.WriteAllLines(dlg.FileName, profiles.Select(p => p.UserName + "|" + p.ProfileType));
                        Say("已导出账号清单（不含任何令牌/密码）：" + dlg.FileName);
                    }),
                    Btn("导入离线账号", () =>
                    {
                        var dlg = new OpenFileDialog { Filter = "账号清单|*.txt" };
                        if (dlg.ShowDialog(this) != true) return;
                        int n = 0;
                        foreach (var line in File.ReadAllLines(dlg.FileName))
                        {
                            var parts = line.Split('|');
                            if (parts.Length == 0 || string.IsNullOrWhiteSpace(parts[0])) continue;
                            if (parts.Length > 1 && !parts[1].Equals("Offline", StringComparison.OrdinalIgnoreCase)) continue;
                            HubServices.ApplyOfflineProfile(parts[0].Trim());
                            n++;
                        }
                        Say("已导入 " + n + " 个离线账号");
                        ShowPage("account");
                    })
                )
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("皮肤本地库", 15),
                Note("可以导入/保存皮肤，打开简单像素编辑器，或把任意皮肤直接带到 3D 展示台。"),
                Row(
                    Btn("打开皮肤库", () => Open(new WindowSkinLibrary()), true),
                    Btn("简单像素编辑器", () => Open(new WindowSkinEditor())),
                    Btn("打开皮肤缓存目录", () =>
                    {
                        Directory.CreateDirectory(HubServices.SkinLibraryDir);
                        Process.Start(new ProcessStartInfo("explorer.exe", HubServices.SkinLibraryDir) { UseShellExecute = true });
                    }),
                    Btn("打开 LittleSkin 登录", () => { Close(); if (ModMain.frmMain != null) ModMain.frmMain.PageChange(new FormMain.PageStackData { page = FormMain.PageType.Setup }); })
                )
            }
        }));
        return root;
    }

    private UIElement BuildServers()
    {
        var root = new StackPanel();
        root.Children.Add(H("服务器与联机"));
        root.Children.Add(Note("收藏服务器、测延迟、一键复制地址，以及樱花穿透配置。"));

        var list = new StackPanel();
        var servers = HubServices.State.Servers;
        var sortBox = new ComboBox { Width = 130, Margin = new Thickness(0, 0, 10, 0), ItemsSource = new[] { "收藏优先", "延迟最低", "名称" } };
        sortBox.SelectedIndex = 0;
        void RenderServers()
        {
            list.Children.Clear();
            if (servers.Count == 0)
            {
                list.Children.Add(Note("还没有收藏服务器。点下面的「添加服务器」开始。"));
                return;
            }
            IEnumerable<HubServices.ServerEntry> ordered = sortBox.SelectedIndex switch
            {
                1 => servers.OrderBy(s => s.LastPing < 0 ? int.MaxValue : s.LastPing),
                2 => servers.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase),
                _ => servers.OrderByDescending(s => s.Favorite).ThenBy(s => s.Name)
            };
            foreach (var s in ordered) AddRow(s);
        }
        void AddRow(HubServices.ServerEntry s)
        {
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var entry = s;
            btns.Children.Add(Btn("测延迟", async () => { entry.LastPing = await HubServices.PingAsync(entry.Host, entry.Port); Say(entry.Name + "：" + (entry.LastPing < 0 ? "无法连接" : entry.LastPing + " ms")); }, false));
            btns.Children.Add(Btn("收藏", () => { entry.Favorite = !entry.Favorite; HubServices.SaveState(); ShowPage("servers"); }));
            btns.Children.Add(Btn("复制地址", () => Clipboard.SetText(entry.Host + ":" + entry.Port)));
            btns.Children.Add(Btn("删除", () => { servers.Remove(entry); HubServices.SaveState(); ShowPage("servers"); }));
            DockPanel.SetDock(btns, Dock.Right);
            row.Children.Add(btns);
            row.Children.Add(new TextBlock { Text = (entry.Favorite ? "★ " : "☆ ") + entry.Name + "    " + entry.Host + ":" + entry.Port + (entry.LastPing >= 0 ? "    " + entry.LastPing + " ms" : ""), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 });
            list.Children.Add(row);
        }
        RenderServers();
        sortBox.SelectionChanged += (_, _) => RenderServers();
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("我的服务器", 15),
                Row(new TextBlock { Text = "排序  ", VerticalAlignment = VerticalAlignment.Center }, sortBox,
                    Btn("全部测延迟", async () =>
                    {
                        foreach (var s in servers.ToList())
                        {
                            s.LastPing = await HubServices.PingAsync(s.Host, s.Port);
                        }
                        HubServices.SaveState();
                        RenderServers();
                        Say("全部服务器延迟已刷新");
                    }, true)),
                list,
                Row(
                    Btn("添加服务器", () =>
                    {
                        string addr = Ask("服务器地址", "127.0.0.1:25565", "格式：域名或 IP，冒号后接端口。");
                        if (string.IsNullOrWhiteSpace(addr)) return;
                        string host = addr; int port = 25565;
                        int idx = addr.LastIndexOf(':');
                        if (idx > 0) { host = addr.Substring(0, idx); int.TryParse(addr.Substring(idx + 1), out port); }
                        string name = Ask("显示名称", host, "可留空，默认使用主机名。");
                        servers.Add(new HubServices.ServerEntry { Name = string.IsNullOrWhiteSpace(name) ? host : name, Host = host, Port = port });
                        HubServices.SaveState(); ShowPage("servers");
                    }, true),
                    Btn("樱花穿透配置", () => Open(new WindowFrp())),
                    Btn("简易开服器", () => Open(new WindowSimpleServer())),
                    Btn("局域网端口工具", () => Open(new WindowLanPort()))
                )
            }
        }));
        root.Children.Add(Card(new StackPanel
        {
            Children = { H("加入游戏", 15), Note("复制服务器地址后，在游戏中的「多人游戏 → 直接连接」粘贴即可；端口为默认 25565 时可以只填主机名。") }
        }));
        return root;
    }

    private UIElement BuildWorlds()
    {
        var root = new StackPanel();
        root.Children.Add(H("种子与存档"));
        root.Children.Add(Note("种子手账、地图工具、世界备份和分享卡。"));
        root.Children.Add(Card(Row(
            Btn("打开种子手账", () => Open(new WindowSeedJournal()), true),
            Btn("种子查询 / 地图", () => Open(new WindowSeedQuery())),
            Btn("存档备份与恢复", () => Open(new WindowSaveBackup())),
            Btn("截图查看器", () => Open(new WindowScreenshots()))
        )));
        var inst = HubServices.Selected;
        var worlds = inst == null ? new List<HubServices.WorldEntry>() : HubServices.Worlds(inst);
        var worldBox = new StackPanel();
        if (worlds.Count == 0) worldBox.Children.Add(Note("当前实例还没有存档。进入游戏创建世界后，这里会自动列出并检测 level.dat。"));
        foreach (var w in worlds)
        {
            var world = w;
            worldBox.Children.Add(Row(
                new TextBlock { Text = (world.Healthy ? "✅ " : "⚠ ") + world.Name, Width = 220, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = (world.Size / 1048576d).ToString("F1") + " MB · " + world.Modified.ToString("yyyy-MM-dd HH:mm"), Width = 190, Foreground = Brushes.Gray, VerticalAlignment = VerticalAlignment.Center },
                Btn("备份", () => { string f = HubServices.BackupWorld(world.Path); Say("存档已备份：" + f); }, false),
                Btn("导出", () =>
                {
                    var dlg = new SaveFileDialog { Filter = "世界压缩包|*.zip", FileName = HubServices.SafeName(world.Name) + ".zip" };
                    if (dlg.ShowDialog(this) == true) { HubServices.ExportWorld(world.Path, dlg.FileName); Say("已导出：" + dlg.FileName); }
                }, false)
            ));
        }
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("世界列表与损坏检测" + (inst == null ? "" : " · " + inst.Name), 15),
                Note("每个世界都会检查 level.dat 是否存在且为 gzip；损坏的世界会标 ⚠，仍可直接备份或导出。"),
                worldBox
            }
        }));
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("世界安全", 15),
                Note("启动前备份会保留最近的几个世界快照；快照目录和实例快照都在本地数据目录。"),
                Row(Btn("立即备份最近存档", () => { string? f = HubServices.AutoBackupSaves(); Say(f == null ? "没有找到可备份的 saves 目录" : "已备份：" + f); }, true),
                    Btn("打开存档备份目录", () => Process.Start(new ProcessStartInfo("explorer.exe", HubServices.SaveBackupDir) { UseShellExecute = true })),
                    Btn("打开数据目录", () => Process.Start(new ProcessStartInfo("explorer.exe", HubServices.DataDir) { UseShellExecute = true })))
            }
        }));
        return root;
    }

    private UIElement BuildDiagnostics()
    {
        var root = new StackPanel();
        root.Children.Add(H("诊断与日志"));
        root.Children.Add(Note("一切诊断都只在本机读取，导出包同样只写到本地。"));
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("检查工具", 15),
                Row(
                    Btn("启动前自检", () => Open(new WindowPreflight()), true),
                    Btn("崩溃分析", () => Open(new WindowCrash())),
                    Btn("日志医生", () => Open(new WindowLogDoctor())),
                    Btn("Java 医生", () => Open(new WindowJavaDoctor())),
                    Btn("更新校验", () => Open(new WindowUpdateVerify())),
                    Btn("版本回滚保险箱", () => Open(new WindowRollback())),
                    Btn("实时日志中心", () => Open(new WindowLiveLog()), true)
                )
            }
        }));
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("导出诊断包", 15),
                Note("会收集主日志、每个实例的 latest.log、最近崩溃报告和工坊状态，打包成 zip 方便排查。"),
                Row(Btn("生成诊断包", ExportDiagnostics, true), Btn("打开数据目录", () => Process.Start(new ProcessStartInfo("explorer.exe", HubServices.DataDir) { UseShellExecute = true })))
            }
        }));
        return root;
    }

    private void ExportDiagnostics()
    {
        try { string f = HubServices.ExportDiagnostics(); Say("诊断包已生成：" + f); }
        catch (Exception ex) { Say("诊断包生成失败：" + ex.Message); }
    }

    private UIElement BuildDesktop()
    {
        var root = new StackPanel();
        root.Children.Add(H("桌面与更新"));
        root.Children.Add(Note("迷你启动坞、托盘、全局热键、开机自启和在线更新的入口。"));

        var st = HubServices.State;
        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("迷你启动坞", 15),
                Row(
                    Btn("打开启动坞", () => ModMain.frmMain?.ShowDock(), true),
                    Btn("置顶：" + (st.DockTopmost ? "开" : "关"), () => { st.DockTopmost = !st.DockTopmost; HubServices.SaveState();  ShowPage("desktop"); }),
                    Btn("边缘吸附：" + (st.DockSnap ? "开" : "关"), () => { st.DockSnap = !st.DockSnap; HubServices.SaveState(); ShowPage("desktop"); })
                ),
                DockRow("启动坞透明度", st.DockOpacity * 100, 50, 100, v => { st.DockOpacity = v / 100d; HubServices.SaveState(); DockOpacityChanged?.Invoke(st.DockOpacity); })
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("桌面整合", 15),
                Row(
                    Btn("系统托盘图标：" + (st.TrayEnabled ? "开" : "关"), () => { st.TrayEnabled = !st.TrayEnabled; HubServices.SaveState(); ShowPage("desktop"); }),
                    Btn("全局热键 Ctrl+Alt+L：" + (st.HotKeyEnabled ? "开" : "关"), () => { st.HotKeyEnabled = !st.HotKeyEnabled; bool ok = ModMain.frmMain?.SetCyreneHotkey(st.HotKeyEnabled) ?? false; HubServices.SaveState(); Say(ok ? "全局热键已更新" : "全局热键注册失败，可能被其他程序占用"); ShowPage("desktop"); }),
                    Btn("开机自启：" + (st.StartWithWindows ? "开" : "关"), () => { st.StartWithWindows = !st.StartWithWindows; HubServices.ApplyStartup(st.StartWithWindows); HubServices.SaveState(); ShowPage("desktop"); })
                ),
                Row(Btn("减少动效：" + (st.ReduceMotion ? "开" : "关"), () => { st.ReduceMotion = !st.ReduceMotion; HubServices.SaveState(); ShowPage("desktop"); }), Btn("启动坞呼吸色：" + (st.DockBreath ? "开" : "关"), () => { st.DockBreath = !st.DockBreath; HubServices.SaveState(); ShowPage("desktop"); })),
                Row(Btn("从壁纸取主色", () =>
                {
                    string bg = Path.Combine(AppContext.BaseDirectory, "PCL", "Images", "cyrene-bg.jpg");
                    if (!File.Exists(bg)) { Say("没有找到壁纸文件：" + bg); return; }
                    int hue = HubServices.WallpaperHue(bg);
                    if (hue < 0) { Say("壁纸中没有可用的彩色区域"); return; }
                    var lab = PCL.Core.UI.Theme.ThemeLab.Current;
                    lab.Enabled = true;
                    lab.FollowTime = false;
                    lab.Hue = hue;
                    PCL.Core.UI.Theme.ThemeLab.Save();
                    try { PCL.Core.UI.Theme.ThemeService.ApplyColorResources(); } catch { }
                    try { ThemeManager.ThemeRefresh(); } catch { }
                    Say("已从壁纸取色，主色相 " + hue + "°");
                }, true),
                Btn("跟随时段取色：" + (PCL.Core.UI.Theme.ThemeLab.Current.FollowTime ? "开" : "关"), () =>
                {
                    var lab = PCL.Core.UI.Theme.ThemeLab.Current;
                    lab.Enabled = true;
                    lab.FollowTime = !lab.FollowTime;
                    PCL.Core.UI.Theme.ThemeLab.Save();
                    try { PCL.Core.UI.Theme.ThemeService.ApplyColorResources(); } catch { }
                    try { ThemeManager.ThemeRefresh(); } catch { }
                    ShowPage("desktop");
                }))
            }
        }));

        root.Children.Add(Card(new StackPanel
        {
            Children =
            {
                H("更新", 15),
                Row(
                    Btn("立即检查更新", () => { _ = CyreneUpdater.CheckAsync(); }, true),
                    Btn("更新设置", () => { Close(); if (ModMain.frmMain != null) ModMain.frmMain.PageChange(new FormMain.PageStackData { page = FormMain.PageType.Setup }); }),
                    Btn("历史更新", () => Open(new WindowHistory())),
                    Btn("本地更新包", () => Say("请在 设置 → 软件更新 中选择更新包。"))
                ),
                Note("更新弹窗会同时给出 GitHub 与 Gitee 通道，安装前自动对当前版本留一份快照。")
            }
        }));
        return root;
    }

    public static event Action<double>? DockOpacityChanged;

    private UIElement DockRow(string label, double value, double min, double max, Action<double> onChanged)
    {
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, Width = 260, Margin = new Thickness(0, 0, 10, 0) };
        var txt = new TextBlock { Text = value.ToString("F0") + "%", VerticalAlignment = VerticalAlignment.Center, Width = 44 };
        slider.ValueChanged += (_, e) => { txt.Text = e.NewValue.ToString("F0") + "%"; onChanged(e.NewValue); };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = label + "  ", VerticalAlignment = VerticalAlignment.Center }, slider, txt } };
    }
}