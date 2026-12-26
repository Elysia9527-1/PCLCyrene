using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using PCL.Cyrene;

namespace PCL.Cyrene;

/// <summary>整合包差异更新：只下载 .mrpack 里哈希发生变化的文件，保留配置与存档。</summary>
public sealed class WindowModpackDiff : Window
{
    private readonly ComboBox _instance = new() { Width = 300 };
    private readonly TextBox _pack = new() { Width = 430 };
    private readonly Button _browse = new() { Content = "选择…", Height = 28, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Button _start = new() { Content = "开始差异更新", Height = 34, Width = 150, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 8) };
    private readonly ProgressBar _bar = new() { Height = 8, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _status = new() { Text = "选择实例和新的 .mrpack 整合包。", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray };
    private readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 190, FontFamily = new FontFamily("Consolas"), FontSize = 11, Margin = new Thickness(0, 10, 0, 0) };
    private bool _running;

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (ctx, ct) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, System.Net.Sockets.AddressFamily.InterNetwork, ct);
                if (addresses.Length == 0) throw new IOException("没有 IPv4 地址：" + ctx.DnsEndPoint.Host);
                var socket = new System.Net.Sockets.Socket(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp) { NoDelay = true };
                try { await socket.ConnectAsync(addresses[0], ctx.DnsEndPoint.Port, ct); return new System.Net.Sockets.NetworkStream(socket, true); }
                catch { socket.Dispose(); throw; }
            }
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(90) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "CCL-PackDiff/1.0");
        return client;
    }

    public WindowModpackDiff()
    {
        Title = "整合包差异更新 · 昔涟";
        Width = 760;
        Height = 560;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new LinearGradientBrush(Color.FromRgb(255, 250, 252), Color.FromRgb(253, 236, 244), 90);
        FontFamily = new FontFamily("Microsoft YaHei UI");

        var insts = HubServices.Instances();
        _instance.ItemsSource = insts.Select(i => i.Name).ToList();
        _instance.SelectedItem = HubServices.Selected?.Name ?? (insts.Count > 0 ? insts[0].Name : null);
        _instance.Margin = new Thickness(0, 0, 8, 0);

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(new TextBlock { Text = "整合包差异更新", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(180, 70, 130)) });
        panel.Children.Add(new TextBlock
        {
            Text = "按 .mrpack 里的 SHA1 清单比对本地实例：只下载新增或发生变化的文件，配置、存档和截图保持不动。",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 14), Foreground = new SolidColorBrush(Color.FromRgb(120, 90, 110))
        });

        var instRow = new StackPanel { Orientation = Orientation.Horizontal };
        instRow.Children.Add(new TextBlock { Text = "目标实例  ", VerticalAlignment = VerticalAlignment.Center });
        instRow.Children.Add(_instance);
        panel.Children.Add(instRow);

        var packRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        packRow.ColumnDefinitions.Add(new ColumnDefinition());
        packRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        _pack.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(_pack, 0);
        Grid.SetColumn(_browse, 1);
        packRow.Children.Add(_pack);
        packRow.Children.Add(_browse);
        panel.Children.Add(packRow);

        _browse.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog { Title = "选择新的整合包", Filter = "Modrinth 整合包 (*.mrpack)|*.mrpack|所有文件 (*.*)|*.*" };
            if (dlg.ShowDialog(this) == true) _pack.Text = dlg.FileName;
        };
        _start.Click += (_, _) => _ = StartAsync();
        panel.Children.Add(_start);
        panel.Children.Add(_bar);
        panel.Children.Add(_status);
        panel.Children.Add(_log);
        Content = panel;
    }

    private void Log(string message)
    {
        _log.AppendText(message + Environment.NewLine);
        _log.ScrollToEnd();
    }

    private static string Sha1(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
    }

    private static string Sha1(byte[] bytes) => Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();

    private static string MirrorUrl(string url) => url
        .Replace("https://cdn.modrinth.com", "https://mod.mcimirror.top", StringComparison.OrdinalIgnoreCase)
        .Replace("https://edge.forgecdn.net", "https://mod.mcimirror.top", StringComparison.OrdinalIgnoreCase);

    private async Task StartAsync()
    {
        if (_running) return;
        var name = _instance.SelectedItem as string;
        var inst = HubServices.Instances().FirstOrDefault(i => i.Name == name);
        if (inst == null) { _status.Text = "先选择一个目标实例。"; return; }
        var packPath = _pack.Text.Trim();
        if (!File.Exists(packPath)) { _status.Text = "先选择一个存在的 .mrpack 文件。"; return; }

        _running = true;
        _start.IsEnabled = false;
        _bar.Value = 0;
        _log.Clear();
        var work = Path.Combine(Path.GetTempPath(), "ccl-packdiff-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(work);
            await Task.Run(() => ZipFile.ExtractToDirectory(packPath, work, true));
            var idxPath = Path.Combine(work, "modrinth.index.json");
            if (!File.Exists(idxPath)) { _status.Text = "包里没有 modrinth.index.json，可能不是 Modrinth 格式。"; return; }
            var root = JsonNode.Parse(await File.ReadAllTextAsync(idxPath))!;
            var files = root["files"]?.AsArray();
            if (files == null || files.Count == 0) { _status.Text = "清单里没有可更新的文件。"; return; }

            int total = files.Count, done = 0, unchanged = 0, changed = 0, failed = 0;
            var client = CreateClient();
            foreach (var node in files)
            {
                if (node is not JsonObject file) { done++; continue; }
                var rel = file["path"]?.GetValue<string>() ?? "";
                var sha1 = file["hashes"]?["sha1"]?.GetValue<string>()?.ToLowerInvariant() ?? "";
                if (rel.Length == 0 || sha1.Length == 0) { done++; continue; }
                var relOs = rel.Replace('/', Path.DirectorySeparatorChar);
                var dest = Path.Combine(inst.PathInstance, relOs);
                if (File.Exists(dest) && Sha1(dest) == sha1)
                {
                    unchanged++;
                    done++;
                    _bar.Value = done * 100.0 / total;
                    continue;
                }

                var urls = new List<string>();
                foreach (var u in file["downloads"]?.AsArray() ?? new JsonArray())
                {
                    var raw = u?.GetValue<string>();
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    if (!urls.Contains(raw)) urls.Add(raw);
                    var mirror = MirrorUrl(raw);
                    if (mirror != raw && !urls.Contains(mirror)) urls.Add(mirror);
                }
                byte[]? bytes = null;
                foreach (var url in urls)
                {
                    try
                    {
                        using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(45));
                        var got = await client.GetByteArrayAsync(url, cts.Token);
                        if (Sha1(got) == sha1) { bytes = got; break; }
                    }
                    catch { }
                }
                if (bytes == null)
                {
                    failed++;
                    Log("[失败] " + rel);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    var temp = dest + ".download";
                    await File.WriteAllBytesAsync(temp, bytes);
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(temp, dest);
                    changed++;
                    Log("[更新] " + rel);
                }
                done++;
                _bar.Value = done * 100.0 / total;
                _status.Text = $"比对中… {done}/{total}　更新 {changed}　未变 {unchanged}　失败 {failed}";
            }
            _status.Text = $"差异更新完成：更新 {changed} 个文件，未变化 {unchanged} 个，失败 {failed} 个。配置、存档与截图保持原样。";
        }
        catch (Exception ex)
        {
            _status.Text = "差异更新失败：" + ex.Message;
            Log(ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
            _running = false;
            _start.IsEnabled = true;
        }
    }
}
