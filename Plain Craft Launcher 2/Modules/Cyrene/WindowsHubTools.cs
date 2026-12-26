using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PCL.Cyrene;

namespace PCL.Cyrene;

internal static class HubKit
{
    public static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(55, 45, 65));
    public static readonly Brush Sub = new SolidColorBrush(Color.FromRgb(120, 105, 125));
    public static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(196, 74, 138));

    public static TextBlock H(string t, double s = 17) => new() { Text = t, FontSize = s, FontWeight = FontWeights.SemiBold, Foreground = Ink, Margin = new Thickness(0, 0, 0, 8) };
    public static TextBlock Note(string t) => new() { Text = t, FontSize = 12, Foreground = Sub, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    public static Button Btn(string t, Action a, bool primary = false)
    {
        var b = new Button
        {
            Content = t, Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 7, 7), FontSize = 12, Cursor = Cursors.Hand,
            BorderThickness = new Thickness(0),
            Background = primary ? Accent : new SolidColorBrush(Color.FromRgb(247, 237, 245)),
            Foreground = primary ? Brushes.White : new SolidColorBrush(Color.FromRgb(110, 60, 100))
        };
        b.Click += (_, _) =>
        {
            try { a(); }
            catch (Exception ex)
            {
                string diag = "";
                try { diag = HubServices.ExportDiagnostics(); } catch { }
                MessageBox.Show("这个操作出错了：\n" + ex.Message + (diag.Length > 0 ? "\n\n已自动生成诊断包：\n" + diag : ""), "昔涟工坊");
            }
        };
        return b;
    }
    public static WrapPanel Row(params UIElement[] items) { var p = new WrapPanel(); foreach (var i in items) p.Children.Add(i); return p; }
    public static Window Window(string title, double w = 720, double h = 560)
    {
        return new Window
        {
            Title = title, Width = w, Height = h, MinWidth = 520, MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(252, 245, 251)),
            FontFamily = new FontFamily("Microsoft YaHei UI")
        };
    }
    public static ScrollViewer Scroll(UIElement c) => new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = c, Padding = new Thickness(18) };
    public static string Ask(string title, string initial = "", string hint = "")
    {
        var dlg = Window(title, 400, 200); dlg.SizeToContent = SizeToContent.Height; dlg.ResizeMode = ResizeMode.NoResize;
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 8, 0, 10), Padding = new Thickness(5, 3, 5, 3) };
        var res = ""; var ok = new Button { Content = "确定", Width = 74, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) => { res = box.Text.Trim(); dlg.DialogResult = true; };
        var panel = new StackPanel { Margin = new Thickness(18) };
        if (!string.IsNullOrEmpty(hint)) panel.Children.Add(Note(hint));
        panel.Children.Add(box);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, new Button { Content = "取消", Width = 74, IsCancel = true } } });
        dlg.Content = panel; dlg.Loaded += (_, _) => box.Focus();
        return dlg.ShowDialog() == true ? res : "";
    }
}

public sealed class WindowInstanceSnapshots : Window
{
    private readonly McInstance _inst;
    private readonly ListBox _list = new();
    public WindowInstanceSnapshots(McInstance inst)
    {
        _inst = inst;
        Title = "实例快照 · " + inst.Name; Width = 720; Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(252, 245, 251));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        var root = new StackPanel();
        root.Children.Add(HubKit.H("实例快照与回滚"));
        root.Children.Add(HubKit.Note("快照会跳过日志、崩溃报告和截图；恢复前会自动再留一份 before-restore 备份。"));
        root.Children.Add(HubKit.Row(
            HubKit.Btn("新建快照", () => { string note = HubKit.Ask("快照备注", ""); var f = HubServices.Snapshot(_inst, note); Reload(); }, true),
            HubKit.Btn("恢复选中", () => { if (_list.SelectedItem is string f) { if (MessageBox.Show(this, "恢复到快照 " + Path.GetFileName(f) + "？", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { HubServices.RestoreSnapshot(_inst, GetPath(f)); Reload(); } } }),
            HubKit.Btn("删除选中", () => { if (_list.SelectedItem is string f) { File.Delete(GetPath(f)); Reload(); } }),
            HubKit.Btn("打开快照目录", () => { Directory.CreateDirectory(HubServices.SnapshotsDir); Process.Start(new ProcessStartInfo("explorer.exe", HubServices.SnapshotsDir) { UseShellExecute = true }); })
        ));
        _list.DisplayMemberPath = "Label"; _list.Height = 380;
        root.Children.Add(_list);
        Content = HubKit.Scroll(root);
        Reload();
    }
    private string GetPath(string label) => Path.Combine(HubServices.SnapshotsDir, label.Split(new[] { "  ·  " }, StringSplitOptions.None)[0]);
    private void Reload()
    {
        _list.Items.Clear();
        foreach (var f in HubServices.Snapshots(_inst))
        {
            string note = "";
            var txt = Path.ChangeExtension(f, ".txt");
            if (File.Exists(txt)) note = File.ReadAllText(txt).Trim();
            _list.Items.Add(new { Label = Path.GetFileName(f) + "  ·  " + (new FileInfo(f).Length / 1048576) + " MB  ·  " + File.GetLastWriteTime(f).ToString("MM-dd HH:mm") + (note.Length > 0 ? "  ·  " + note : "") });
        }
        if (_list.Items.Count == 0) _list.Items.Add(new { Label = "还没有快照，点上面的「新建快照」。" });
    }
}

public sealed class WindowModManager : Window
{
    private readonly McInstance _inst;
    private readonly StackPanel _list = new();
    private readonly TextBox _search = new() { Width = 190, Margin = new Thickness(0, 0, 8, 7) };
    private readonly TextBlock _count = new() { FontSize = 12, Foreground = Brushes.Gray };
    public WindowModManager(McInstance inst)
    {
        _inst = inst;
        Title = "模组管理器 · " + inst.Name; Width = 820; Height = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(252, 245, 251));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        var root = new StackPanel();
        root.Children.Add(HubKit.H("模组批量管理"));
        root.Children.Add(HubKit.Note("勾选即启用，取消勾选即移动到 mods-disabled；不会删除文件。"));
        _search.TextChanged += (_, _) => Reload();
        root.Children.Add(HubKit.Row(
            new TextBlock { Text = "搜索 ", VerticalAlignment = VerticalAlignment.Center }, _search,
            HubKit.Btn("全部启用", () => { foreach (var m in HubServices.ListMods(_inst, true).Where(x => !x.Enabled)) HubServices.ToggleMod(_inst, m.FileName); Reload(); }, true),
            HubKit.Btn("全部禁用", () => { foreach (var m in HubServices.ListMods(_inst, true).Where(x => x.Enabled)) HubServices.ToggleMod(_inst, m.FileName); Reload(); }),
            HubKit.Btn("备份模组", () => { string f = HubServices.BackupMods(_inst); MessageBox.Show(this, "已备份到 " + f, "备份完成"); }),
            HubKit.Btn("依赖检查", () => { var issues = HubServices.DependencyIssues(_inst); MessageBox.Show(this, issues.Count == 0 ? "没有发现缺失前置或重复模组。" : string.Join("\n", issues), "依赖检查"); }),
            HubKit.Btn("打开 mods 文件夹", () => OpenDir(HubServices.ModsDir(_inst))),
            HubKit.Btn("打开禁用目录", () => OpenDir(HubServices.DisabledDir(_inst)))
        ));
        root.Children.Add(_count);
        root.Children.Add(_list);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root, Padding = new Thickness(18) };
        Reload();
    }
    private static void OpenDir(string dir) { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true }); }
    private void Reload()
    {
        _list.Children.Clear();
        string q = _search.Text.Trim();
        var mods = HubServices.ListMods(_inst, true)
            .Where(m => q.Length == 0 || (m.Name + " " + m.FileName + " " + m.ModId).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderByDescending(m => m.Enabled).ThenBy(m => m.Name).ToList();
        _count.Text = $"共 {mods.Count(m => m.Enabled)} 启用 / {mods.Count(m => !m.Enabled)} 禁用";
        foreach (var m in mods)
        {
            var cb = new CheckBox { IsChecked = m.Enabled, VerticalAlignment = VerticalAlignment.Center, Width = 22 };
            var entry = m;
            cb.Click += (_, _) => { HubServices.ToggleMod(_inst, entry.FileName); Dispatcher.BeginInvoke(new Action(Reload)); };
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            DockPanel.SetDock(cb, Dock.Left); row.Children.Add(cb);
            var txt = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            txt.Text = m.Name + (m.Version.Length > 0 ? "  " + m.Version : "") + "    " + m.FileName + (m.ModId.Length > 0 ? "    [" + m.ModId + "]" : "");
            txt.Foreground = m.Enabled ? HubKit.Ink : Brushes.Gray;
            row.Children.Add(txt);
            _list.Children.Add(row);
        }
        if (mods.Count == 0) _list.Children.Add(HubKit.Note("这个实例还没有模组。"));
    }
}

public sealed class WindowPackManager : Window
{
    private readonly McInstance _inst;
    private readonly StackPanel _body = new();
    public WindowPackManager(McInstance inst)
    {
        _inst = inst;
        Title = "资源包 · 光影 · 数据包"; Width = 760; Height = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(252, 245, 251));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        var root = new StackPanel();
        root.Children.Add(HubKit.H("资源包 / 光影包 / 数据包"));
        root.Children.Add(HubKit.Note("启用状态通过 .disabled 后缀切换；游戏内排序可在游戏的资源包页面调整。数据包放在存档的 datapacks 文件夹里。"));
        root.Children.Add(HubKit.Row(
            HubKit.Btn("安装资源包 zip", () => Install("resourcepacks"), true),
            HubKit.Btn("安装光影包 zip", () => Install("shaderpacks")),
            HubKit.Btn("打开实例存档目录", () => OpenDir(Path.Combine(_inst.PathIndie, "saves")))
        ));
        root.Children.Add(_body);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root, Padding = new Thickness(18) };
        Reload();
    }
    private void OpenDir(string dir) { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true }); }
    private void Install(string sub)
    {
        var dlg = new OpenFileDialog { Filter = "资源压缩包|*.zip" };
        if (dlg.ShowDialog(this) != true) return;
        string dir = Path.Combine(_inst.PathIndie, sub); Directory.CreateDirectory(dir);
        string target = Path.Combine(dir, Path.GetFileName(dlg.FileName));
        File.Copy(dlg.FileName, target, true);
        Reload();
    }
    private void Reload()
    {
        _body.Children.Clear();
        foreach (string sub in new[] { "resourcepacks", "shaderpacks" })
        {
            _body.Children.Add(HubKit.H(sub == "resourcepacks" ? "资源包" : "光影包", 15));
            string dir = Path.Combine(_inst.PathIndie, sub); Directory.CreateDirectory(dir);
            var files = Directory.GetFiles(dir).OrderBy(f => f).ToList();
            var folders = Directory.GetDirectories(dir).OrderBy(f => f).ToList();
            if (files.Count + folders.Count == 0) _body.Children.Add(HubKit.Note("还没有内容。"));
            foreach (var f in files)
            {
                bool disabled = f.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
                string name = Path.GetFileName(f);
                _body.Children.Add(HubKit.Row(new CheckBox { IsChecked = !disabled, Tag = f, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }));
                var cb = (CheckBox)((WrapPanel)_body.Children[^1]).Children[0];
                cb.Click += (_, _) => { Toggle(f); Reload(); };
            }
            foreach (var d in folders) _body.Children.Add(HubKit.Note("文件夹：" + Path.GetFileName(d) + "（在游戏内管理）"));
        }
    }
    private static void Toggle(string f)
    {
        if (f.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)) File.Move(f, f.Substring(0, f.Length - 9));
        else File.Move(f, f + ".disabled");
    }
}

public sealed class WindowSkinLibrary : Window
{
    private readonly WrapPanel _grid = new();
    public WindowSkinLibrary()
    {
        Title = "皮肤本地库"; Width = 760; Height = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(252, 245, 251));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        var root = new StackPanel();
        root.Children.Add(HubKit.H("皮肤本地库"));
        root.Children.Add(HubKit.Note("导入 PNG 皮肤后会保存在本机，可重命名、删除或在编辑器里改两笔。"));
        root.Children.Add(HubKit.Row(
            HubKit.Btn("导入皮肤 PNG", Import, true),
            HubKit.Btn("打开皮肤编辑器", () => new WindowSkinEditor { Owner = this }.Show()),
            HubKit.Btn("打开文件夹", () => { Directory.CreateDirectory(HubServices.SkinLibraryDir); Process.Start(new ProcessStartInfo("explorer.exe", HubServices.SkinLibraryDir) { UseShellExecute = true }); })
        ));
        root.Children.Add(_grid);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root, Padding = new Thickness(18) };
        Reload();
    }
    private void Import()
    {
        var dlg = new OpenFileDialog { Filter = "皮肤 PNG|*.png" };
        if (dlg.ShowDialog(this) != true) return;
        HubServices.AddSkinToLibrary(dlg.FileName, HubKit.Ask("皮肤名称", Path.GetFileNameWithoutExtension(dlg.FileName)));
        Reload();
    }
    private void Reload()
    {
        _grid.Children.Clear();
        var files = HubServices.SkinFiles().ToList();
        if (files.Count == 0) { _grid.Children.Add(HubKit.Note("还没有保存的皮肤。")); return; }
        foreach (var f in files)
        {
            var bmp = HubServices.LoadBitmap(f, 128);
            var stack = new StackPanel { Width = 150, Margin = new Thickness(0, 0, 12, 12) };
            stack.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(240, 232, 245)), CornerRadius = new CornerRadius(10), Height = 130, Child = new Image { Source = bmp, Width = 120, Height = 120, Stretch = Stretch.Uniform } });
            stack.Children.Add(new TextBlock { Text = Path.GetFileNameWithoutExtension(f), TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 2), FontSize = 12 });
            stack.Children.Add(HubKit.Row(
                HubKit.Btn("编辑", () => new WindowSkinEditor(f) { Owner = this }.Show()),
                HubKit.Btn("改名", () => { string n = HubKit.Ask("重命名皮肤", Path.GetFileNameWithoutExtension(f)); if (n.Length == 0) return; File.Move(f, Path.Combine(HubServices.SkinLibraryDir, HubServices.SafeName(n) + ".png")); Reload(); }),
                HubKit.Btn("删除", () => { File.Delete(f); Reload(); })
            ));
            stack.Children.Add(HubKit.Btn("复制路径", () => Clipboard.SetText(f)));
            _grid.Children.Add(stack);
        }
    }
}

public sealed class WindowSkinEditor : Window
{
    private WriteableBitmap? _bmp;
    private readonly Image _img = new() { Width = 384, Height = 384, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _coord = new() { FontSize = 12, Foreground = Brushes.Gray };
    private readonly TextBox _hex = new() { Text = "#C04482", Width = 90 };
    private readonly ComboBox _brush = new() { Width = 64, ItemsSource = new[] { "1", "2", "4" }, SelectedIndex = 0 };
    private readonly Stack<(int x, int y, int argb)> _undo = new();
    private string _path;
    public WindowSkinEditor(string? path = null)
    {
        _path = path ?? "";
        Title = "皮肤像素编辑器"; Width = 760; Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(252, 245, 251));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        var root = new StackPanel();
        root.Children.Add(HubKit.H("像素编辑器"));
        root.Children.Add(HubKit.Note("选一个颜色，然后直接点图上的像素；左上角标出当前坐标。保存后写回皮肤库。"));
        root.Children.Add(HubKit.Row(
            HubKit.Btn("打开 PNG", Open, true),
            HubKit.Btn("保存", Save),
            HubKit.Btn("另存到皮肤库", () => { string n = HubKit.Ask("保存名称", "my-skin"); if (n.Length == 0 || _bmp == null) return; _path = Path.Combine(HubServices.SkinLibraryDir, HubServices.SafeName(n) + ".png"); Save(); }),
            new TextBlock { Text = "颜色 ", VerticalAlignment = VerticalAlignment.Center }, _hex,
            new TextBlock { Text = "  笔刷 ", VerticalAlignment = VerticalAlignment.Center }, _brush,
            HubKit.Btn("填充", () => { if (_bmp == null || !TryColor(_hex.Text, out var c)) return; Fill(c); }),
            HubKit.Btn("撤销", Undo)
        ));
        _img.Width = 384; _img.Height = 384;
        _img.MouseLeftButtonDown += (_, e) => PaintAt(e.GetPosition(_img), false);
        _img.MouseRightButtonDown += (_, e) => { PaintAt(e.GetPosition(_img), true); e.Handled = true; };
        _img.MouseMove += (_, e) =>
        {
            if (_bmp == null) return;
            var p = e.GetPosition(_img);
            _coord.Text = "像素 (" + (int)(p.X / _img.ActualWidth * _bmp.PixelWidth) + ", " + (int)(p.Y / _img.ActualHeight * _bmp.PixelHeight) + ")";
        };
        var grid = new Grid();
        grid.Children.Add(_img);
        grid.Children.Add(_coord);
        root.Children.Add(HubKit.Row(grid));
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root, Padding = new Thickness(18) };
        if (!string.IsNullOrEmpty(_path) && File.Exists(_path)) LoadImage(_path);
    }
    private static bool TryColor(string s, out Color c)
    {
        try { c = (Color)ColorConverter.ConvertFromString(s); return true; } catch { c = Colors.HotPink; return false; }
    }
    private void Open()
    {
        var dlg = new OpenFileDialog { Filter = "皮肤 PNG|*.png" };
        if (dlg.ShowDialog(this) == true) { _path = dlg.FileName; LoadImage(_path); }
    }
    private void LoadImage(string path)
    {
        var dec = CreateDecoded(path);
        _bmp = new WriteableBitmap(dec);
        _img.Source = _bmp;
        _undo.Clear();
    }

    private void PaintAt(Point p, bool erase)
    {
        if (_bmp == null) return;
        int x = (int)(p.X / _img.ActualWidth * _bmp.PixelWidth);
        int y = (int)(p.Y / _img.ActualHeight * _bmp.PixelHeight);
        if (x < 0 || y < 0 || x >= _bmp.PixelWidth || y >= _bmp.PixelHeight) return;
        Color c;
        if (erase) c = Color.FromArgb(0, 0, 0, 0);
        else if (!TryColor(_hex.Text, out c)) return;
        int size = int.TryParse(_brush.SelectedItem as string, out var s) ? s : 1;
        int argb = (int)((uint)c.A << 24 | (uint)c.R << 16 | (uint)c.G << 8 | c.B);
        for (int dy = 0; dy < size; dy++)
        for (int dx = 0; dx < size; dx++)
        {
            int px = x + dx, py = y + dy;
            if (px >= _bmp.PixelWidth || py >= _bmp.PixelHeight) continue;
            var old = new byte[4];
            _bmp.CopyPixels(new Int32Rect(px, py, 1, 1), old, 4, 0);
            int oldArgb = BitConverter.ToInt32(old, 0);
            if (oldArgb == argb) continue;
            _undo.Push((px, py, oldArgb));
            _bmp.WritePixels(new Int32Rect(px, py, 1, 1), new[] { argb }, 4, 0);
        }
        _coord.Text = "像素 (" + x + ", " + y + ")";
    }

    private void Undo()
    {
        if (_bmp == null || _undo.Count == 0) return;
        var p = _undo.Pop();
        _bmp.WritePixels(new Int32Rect(p.x, p.y, 1, 1), new[] { p.argb }, 4, 0);
    }

    private void Fill(Color c)
    {
        if (_bmp == null) return;
        int w = _bmp.PixelWidth, h = _bmp.PixelHeight;
        var pixels = new int[w * h];
        _bmp.CopyPixels(pixels, w * 4, 0);
        int seed = pixels[0];
        int argb = (int)((uint)c.A << 24 | (uint)c.R << 16 | (uint)c.G << 8 | c.B);
        if (seed == argb) return;
        var stack = new Stack<int>(); stack.Push(0);
        while (stack.Count > 0)
        {
            int idx = stack.Pop();
            if (idx < 0 || idx >= pixels.Length || pixels[idx] != seed) continue;
            _undo.Push((idx % w, idx / w, pixels[idx]));
            pixels[idx] = argb;
            if (idx % w > 0) stack.Push(idx - 1);
            if (idx % w < w - 1) stack.Push(idx + 1);
            if (idx >= w) stack.Push(idx - w);
            if (idx < pixels.Length - w) stack.Push(idx + w);
        }
        _bmp.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
    }
    private static BitmapImage CreateDecoded(string path)
    {
        var b = new BitmapImage();
        b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(path); b.EndInit(); b.Freeze();
        return b;
    }
    private void Save()
    {
        if (_bmp == null) return;
        if (string.IsNullOrEmpty(_path))
        {
            var dlg = new SaveFileDialog { Filter = "皮肤 PNG|*.png", FileName = "my-skin.png" };
            if (dlg.ShowDialog(this) != true) return;
            _path = dlg.FileName;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(_bmp));
        using (var fs = File.Create(_path)) enc.Save(fs);
        Title = "皮肤像素编辑器 · 已保存";
    }
}
