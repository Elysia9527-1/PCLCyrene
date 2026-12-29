using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCL.Cyrene;

/// <summary>
/// 启动前自检：路径、Java 版本与位数、实例核心、模组重名与依赖、备份情况。
/// 只报「真会让游戏起不来或丢东西」的项目。
/// </summary>
public class WindowPreflight : Window
{
    private readonly ComboBox _instances = new();
    private readonly TextBox _report = new();
    private readonly TextBlock _status = new();

    private static string McRoot => Path.Combine(AppContext.BaseDirectory, ".minecraft");
    private static string JavaRoot => Path.Combine(AppContext.BaseDirectory, "PCL", "Java");

    public WindowPreflight()
    {
        Title = "启动前自检 · 昔涟";
        Width = 720;
        Height = 600;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new LinearGradientBrush(Color.FromRgb(255, 250, 252), Color.FromRgb(253, 236, 244), 90);
        FontFamily = new FontFamily("Microsoft YaHei UI");

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };

        panel.Children.Add(new TextBlock
        {
            Text = "点启动之前，先看一眼",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(180, 70, 130))
        });

        panel.Children.Add(new TextBlock
        {
            Text = "只查那些「真会让游戏起不来」或「会丢东西」的事：路径、Java、同名模组、存档备份。",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 12),
            Foreground = new SolidColorBrush(Color.FromRgb(120, 90, 110))
        });

        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        top.Children.Add(new TextBlock { Text = "实例：", VerticalAlignment = VerticalAlignment.Center });
        _instances.Width = 300;
        _instances.Height = 28;
        _instances.Margin = new Thickness(0, 0, 10, 0);
        top.Children.Add(_instances);
        var run = new Button { Content = "开始自检", Width = 100, Height = 28 };
        run.Click += (_, _) => Run();
        top.Children.Add(run);
        var fix = new Button { Content = "禁用重复模组", Width = 110, Height = 28, Margin = new Thickness(8, 0, 0, 0) };
        fix.Click += (_, _) => DisableDuplicates();
        top.Children.Add(fix);
        var backup = new Button { Content = "补一份存档备份", Width = 120, Height = 28, Margin = new Thickness(8, 0, 0, 0) };
        backup.Click += (_, _) => BackupSaves();
        top.Children.Add(backup);
        panel.Children.Add(top);
        panel.Children.Add(new TextBlock
        {
            Text = "自动修复只会把重复项移到 mods-disabled，或把 saves 复制到 saves-backup，不会删除任何文件。",
            FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(150, 110, 135)), Margin = new Thickness(0, 0, 0, 10)
        });

        _report.IsReadOnly = true;
        _report.AcceptsReturn = true;
        _report.TextWrapping = TextWrapping.Wrap;
        _report.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _report.Height = 380;
        _report.FontSize = 13;
        _report.Padding = new Thickness(10);
        _report.Background = new SolidColorBrush(Color.FromRgb(252, 244, 249));
        _report.BorderThickness = new Thickness(1);
        _report.BorderBrush = new SolidColorBrush(Color.FromRgb(235, 210, 225));
        panel.Children.Add(_report);

        _status.Text = "选一个实例，然后点「开始自检」。";
        _status.TextWrapping = TextWrapping.Wrap;
        _status.Margin = new Thickness(0, 10, 0, 0);
        _status.Foreground = new SolidColorBrush(Color.FromRgb(110, 85, 105));
        panel.Children.Add(_status);

        Content = panel;

        Loaded += (_, _) =>
        {
            var vdir = Path.Combine(McRoot, "versions");
            if (!Directory.Exists(vdir)) return;
            foreach (var d in Directory.GetDirectories(vdir).OrderBy(Path.GetFileName))
                _instances.Items.Add(Path.GetFileName(d));
            if (_instances.Items.Count > 0) _instances.SelectedIndex = 0;
        };
    }

    private void Run()
    {
        var inst = _instances.SelectedItem?.ToString();
        _report.Clear();
        if (string.IsNullOrEmpty(inst)) { _status.Text = "没有实例。"; return; }

        var dir = Path.Combine(McRoot, "versions", inst);
        var lines = new List<string>();
        var problems = 0;

        void Ok(string s) => lines.Add("✅ " + s);
        void Warn(string s) { lines.Add("⚠️ " + s); problems++; }
        void Bad(string s) { lines.Add("❌ " + s); problems++; }

        // 1. 路径
        if (inst.Any(c => c > 127))
            Warn($"实例名含非 ASCII 字符（{inst}）。少数模组/Java 原生库在中文路径下会出问题，能改名更稳。");
        else
            Ok("路径是全 ASCII 字符。");

        // 2. Java
        var hasLocal = Directory.Exists(JavaRoot) &&
                       Directory.GetFiles(JavaRoot, "java.exe", SearchOption.AllDirectories).Length > 0;
        if (hasLocal) Ok("PCL\\Java 下有可用的 JDK。");
        else Warn("PCL\\Java 下没找到 JDK。如果游戏起不来，先去「Java 体检」下一个。");

        // 2.5 实例核心文件
        var instJson = Path.Combine(dir, inst + ".json");
        var instJar = Path.Combine(dir, inst + ".jar");
        bool hasJson = File.Exists(instJson);
        bool inherits = false;
        if (hasJson)
        {
            try { inherits = File.ReadAllText(instJson).Contains("\"inheritsFrom\""); } catch { }
        }
        if (!hasJson) Bad("找不到实例的版本 JSON：" + inst + ".json，启动器无法拼出启动参数。");
        else if (!inherits && !File.Exists(instJar)) Warn("找不到客户端核心 jar（继承版可忽略）；如果启动报错，重新安装一次这个版本。");
        else Ok("实例核心文件齐全" + (inherits ? "（继承版本）。" : "。"));

        // 2.6 Java 运行时：版本与位数
        var javaExe = Directory.Exists(JavaRoot)
            ? Directory.GetFiles(JavaRoot, "java.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTime).FirstOrDefault()
            : null;
        if (javaExe is null) Warn("没找到 java.exe，无法确认 Java 版本和位数。");
        else
        {
            var (version, bits, ok) = ProbeJava(javaExe);
            if (!ok) Warn("java.exe 探测失败：" + javaExe + "（路径或权限异常）。");
            else
            {
                lines.Add("   Java：" + version + " · " + (bits > 0 ? bits + " 位" : "位数未知") + " · " + javaExe);
                if (bits == 32) Warn("Java 是 32 位版本，大内存或较新的 MC 可能起不来，建议换成 64 位 JDK。");
                else if (version.Length > 0 && version.StartsWith("1.8") && !inst.StartsWith("1.1") && !inst.StartsWith("1.0"))
                    Warn("Java 8 适合 1.16 及更早版本；当前实例 " + inst + " 可能需要 Java 17 或 21。");
                else Ok("Java 位数正常。");
            }
        }

        // 3. 模组同名 / 同 id 多版本
        var mods = Path.Combine(dir, "mods");
        if (Directory.Exists(mods))
        {
            var byId = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var modMetas = new List<(string id, string file, List<string> depends)>();
            foreach (var jar in Directory.GetFiles(mods, "*.jar"))
            {
                var meta = ReadModMeta(jar);
                var id = meta.id;
                if (!byId.TryGetValue(id, out var list)) byId[id] = list = new List<string>();
                list.Add(Path.GetFileName(jar));
                modMetas.Add((id, Path.GetFileName(jar), meta.depends));
            }

            var dups = byId.Where(p => p.Value.Count > 1).ToList();
            if (dups.Count == 0) Ok($"{Directory.GetFiles(mods, "*.jar").Length} 个模组，没有同 id 多版本。");
            else
            {
                Warn($"发现 {dups.Count} 组「同一个模组装了多个版本」，这是最常见的崩溃原因：");
                foreach (var d in dups.Take(6))
                    lines.Add("    " + d.Key + " → " + string.Join(" / ", d.Value.Take(3)));
                lines.Add("    → 可点上方「禁用重复模组」，会保留最新修改的那一份。");
            }

            var known = new HashSet<string>(byId.Keys, StringComparer.OrdinalIgnoreCase);
            var disabledIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var disDir = Path.Combine(dir, "mods-disabled");
            if (Directory.Exists(disDir))
                foreach (var jar in Directory.GetFiles(disDir, "*.jar"))
                    disabledIds.Add(ReadModMeta(jar).id);
            var missing = new List<string>();
            foreach (var (id, file, depends) in modMetas)
                foreach (var dep in depends.Distinct())
                    if (!known.Contains(dep))
                        missing.Add($"{file} 需要 {dep}" + (disabledIds.Contains(dep) ? "（在 mods-disabled 里，重新启用即可）" : ""));
            if (missing.Count == 0) Ok("已启用模组的依赖都能对上。");
            else
            {
                Warn($"发现 {missing.Count} 条疑似缺少前置：");
                foreach (var m in missing.Take(8)) lines.Add("    " + m);
            }
        }

        // 4. 存档备份
        var saves = Path.Combine(dir, "saves");
        var backup = Path.Combine(dir, "saves-backup");
        var saveCount = Directory.Exists(saves) ? Directory.GetDirectories(saves).Length : 0;
        var backupCount = Directory.Exists(backup) ? Directory.GetDirectories(backup).Length : 0;
        if (saveCount == 0) Ok("没有存档，不用备份。");
        else if (backupCount == 0) Warn($"有 {saveCount} 个存档但从没备份过。建议先去「存档备份」点一下。");
        else Ok($"有 {saveCount} 个存档，已备份 {backupCount} 份。");

        // 5. 崩溃报告
        var crashes = Path.Combine(dir, "crash-reports");
        if (Directory.Exists(crashes))
        {
            var latest = Directory.GetFiles(crashes, "*.txt")
                .Select(p => new FileInfo(p)).OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
            if (latest is not null && (DateTime.Now - latest.LastWriteTime).TotalDays < 3)
                Warn($"最近三天崩过（{latest.Name}）。启动一次前，建议先看崩溃诊断。");
        }

        _report.Text = string.Join(Environment.NewLine, lines) +
                       Environment.NewLine + Environment.NewLine +
                       (problems == 0 ? "—— 没发现问题，放心启动。" : $"—— 有 {problems} 条需要注意（⚠️ 不会阻止启动）。");
        _status.Text = problems == 0 ? "一切正常。" : $"发现 {problems} 条，仅供参考。";
    }

    private static (string id, List<string> depends) ReadModMeta(string jar)
    {
        var depends = new List<string>();
        try
        {
            using var zip = ZipFile.OpenRead(jar);
            var toml = zip.GetEntry("META-INF/mods.toml") ?? zip.GetEntry("META-INF/neoforge.mods.toml");
            if (toml is not null)
            {
                using var r = new StreamReader(toml.Open());
                var text = r.ReadToEnd();
                var all = Regex.Matches(text, @"modId\s*=\s*""([^""]+)""").Select(m => m.Groups[1].Value).ToList();
                string id = all.Count > 0 ? all[0] : Path.GetFileNameWithoutExtension(jar);
                foreach (var d in all.Skip(1).Select(x => x.ToLowerInvariant()))
                {
                    if (d is "minecraft" or "forge" or "neoforge" or "fabricloader" or "fabric" or "java") continue;
                    depends.Add(d);
                }
                return (id.ToLowerInvariant(), depends.Distinct().ToList());
            }

            var fabric = zip.GetEntry("fabric.mod.json");
            if (fabric is not null)
            {
                using var r = new StreamReader(fabric.Open());
                var text = r.ReadToEnd();
                var idm = Regex.Match(text, @"""id""\s*:\s*""([^""]+)""");
                string id = idm.Success ? idm.Groups[1].Value : Path.GetFileNameWithoutExtension(jar);
                var dm = Regex.Match(text, @"""depends""\s*:\s*\{(?<body>.*?)\}", RegexOptions.Singleline);
                if (dm.Success)
                {
                    foreach (Match m in Regex.Matches(dm.Groups["body"].Value, @"""([^""]+)""\s*:"))
                    {
                        var d = m.Groups[1].Value.ToLowerInvariant();
                        if (d is "minecraft" or "forge" or "neoforge" or "fabricloader" or "fabric" or "java") continue;
                        depends.Add(d);
                    }
                }
                return (id.ToLowerInvariant(), depends.Distinct().ToList());
            }
        }
        catch { }

        return (Path.GetFileNameWithoutExtension(jar).ToLowerInvariant(), depends);
    }

    private static (string version, int bits, bool ok) ProbeJava(string exe)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, "-version")
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return ("", 0, false);
            string output = proc.StandardError.ReadToEnd() + proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(4000)) { try { proc.Kill(); } catch { } }
            var m = Regex.Match(output, @"version ""([^""]+)""");
            var b = Regex.Match(output, @"(64-[Bb]it|32-[Bb]it)");
            int bits = b.Success ? (b.Value.StartsWith("64") ? 64 : 32) : 0;
            return (m.Success ? m.Groups[1].Value : "", bits, true);
        }
        catch { return ("", 0, false); }
    }

    private void DisableDuplicates()
    {
        var inst = _instances.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(inst)) return;
        var mods = Path.Combine(McRoot, "versions", inst, "mods");
        if (!Directory.Exists(mods)) { _status.Text = "没有 mods 目录。"; return; }
        int moved = 0;
        var dis = Path.Combine(McRoot, "versions", inst, "mods-disabled");
        Directory.CreateDirectory(dis);
        foreach (var g in Directory.GetFiles(mods, "*.jar").GroupBy(ReadModMetaId, StringComparer.OrdinalIgnoreCase))
        {
            if (g.Count() < 2) continue;
            foreach (var old in g.OrderByDescending(File.GetLastWriteTimeUtc).Skip(1))
            {
                try
                {
                    string target = Path.Combine(dis, Path.GetFileName(old));
                    if (File.Exists(target)) target = Path.Combine(dis, Path.GetFileNameWithoutExtension(old) + "-" + DateTime.Now.ToString("HHmmss") + ".jar");
                    File.Move(old, target);
                    moved++;
                }
                catch { }
            }
        }
        _status.Text = "已禁用 " + moved + " 个重复模组，重新自检看看。";
        Run();
    }

    private static string ReadModMetaId(string jar) => ReadModMeta(jar).id;

    private void BackupSaves()
    {
        var inst = _instances.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(inst)) return;
        var saves = Path.Combine(McRoot, "versions", inst, "saves");
        if (!Directory.Exists(saves)) { _status.Text = "没有 saves 目录。"; return; }
        var dest = Path.Combine(McRoot, "versions", inst, "saves-backup", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        try
        {
            Directory.CreateDirectory(dest);
            foreach (var d in Directory.GetDirectories(saves))
            {
                string to = Path.Combine(dest, Path.GetFileName(d));
                foreach (var f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(d, f);
                    string full = Path.Combine(to, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    File.Copy(f, full, true);
                }
            }
            _status.Text = "已备份到 " + dest;
            Run();
        }
        catch (Exception ex) { _status.Text = "备份失败：" + ex.Message; }
    }
}
