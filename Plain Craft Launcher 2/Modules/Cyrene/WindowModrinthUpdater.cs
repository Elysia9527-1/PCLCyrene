using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCL.Cyrene;

/// <summary>V1.24 按实例筛选的 Modrinth 更新与缺失前置安装。更新前统一备份 mods。</summary>
public sealed class WindowModrinthUpdater : Window
{
    private sealed class VersionFile { public string Url = "", FileName = "", Sha1 = ""; public long Size; }
    private sealed class ModVersion { public string Id = "", Number = "", Name = ""; public VersionFile File = new(); }
    private sealed class UpdateItem { public HubServices.ModEntry Local = new(); public ModVersion Latest = new(); public string ProjectId = "", LocalVersion = ""; public Border? Row; }

    private static readonly HttpClient Http = CreateHttp();
    private static HttpClient CreateHttp()
    {
        // 只走 IPv4：部分网络下 IPv6 到 cdn.modrinth.com 会长时间无响应，强制 IPv4 可以稳定拿到文件。
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (ctx, token) =>
            {
                var addrs = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, AddressFamily.InterNetwork, token);
                Exception? last = null;
                foreach (var addr in addrs)
                {
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(addr, ctx.DnsEndPoint.Port), token);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) { socket.Dispose(); last = ex; }
                }
                throw last ?? new Exception("域名没有可用的 IPv4 地址：" + ctx.DnsEndPoint.Host);
            }
        };
        var c = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Cyrene-Craft-Launcher/1.24.0 (personal mod manager)");
        return c;
    }

    private readonly McInstance _inst;
    private readonly string _game;
    private readonly string _loader;
    private readonly StackPanel _list = new();
    private readonly TextBlock _status = HubKit.Note("点「扫描更新」会把本地模组按当前实例的游戏版本与加载器去 Modrinth 查一遍。");
    private readonly List<UpdateItem> _pending = new();
    private Button _scan = null!, _apply = null!, _deps = null!;
    private bool _busy;

    public WindowModrinthUpdater(McInstance inst)
    {
        _inst = inst;
        try { inst.Load(); } catch { }
        _game = (inst.Info.VanillaName ?? "").Trim();
        _loader = DetectLoader(inst);
        Title = "模组更新 · " + inst.Name;
        Width = 780; Height = 600; MinWidth = 620; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(252, 245, 251));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Content = HubKit.Scroll(BuildRoot());
    }

    private static string DetectLoader(McInstance inst)
    {
        if (inst.Info.HasNeoForge) return "neoforge";
        if (inst.Info.HasQuilt) return "quilt";
        if (inst.Info.HasFabric || inst.Info.HasLegacyFabric) return "fabric";
        if (inst.Info.HasForge) return "forge";
        // 有些整合包的 version.json 先于 PCL 的 Info 标记读取，直接按版本 JSON 内容兜底识别。
        try
        {
            foreach (var json in Directory.EnumerateFiles(inst.PathInstance, "*.json"))
            {
                string text = File.ReadAllText(json);
                if (text.Contains("net.neoforge") || text.Contains("neoForgeVersion")) return "neoforge";
                if (text.Contains("quilt-loader")) return "quilt";
                if (text.Contains("fabric-loader") || text.Contains("legacyfabric")) return "fabric";
                if (text.Contains("minecraftforge")) return "forge";
            }
        }
        catch { }
        return "";
    }

    private UIElement BuildRoot()
    {
        var root = new StackPanel();
        root.Children.Add(HubKit.H("模组更新 · " + _inst.Name, 18));
        root.Children.Add(HubKit.Note("实例版本 " + (_game.Length == 0 ? "未知" : _game) + " · 加载器 " + (_loader.Length == 0 ? "未知/原版" : _loader) + "。只列出与这个实例兼容的版本，替换前先备份 mods。"));
        _scan = MakeBtn("扫描更新", () => ScanAsync(), true);
        _apply = MakeBtn("全部更新", () => ApplyAllAsync(), true); _apply.IsEnabled = false;
        _deps = MakeBtn("补齐缺失前置", () => FixDependenciesAsync());
        root.Children.Add(HubKit.Row(_scan, _apply, _deps));
        root.Children.Add(_status);
        root.Children.Add(new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Child = _list });
        return root;
    }

    private Button MakeBtn(string text, Func<Task> action, bool primary = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 8), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, Foreground = primary ? Brushes.White : HubKit.Ink, Background = primary ? HubKit.Accent : new SolidColorBrush(Color.FromRgb(247, 237, 245)) };
        b.Click += async (_, _) =>
        {
            if (_busy) return;
            try { await action(); }
            catch (Exception ex) { _status.Text = "操作失败：" + ex.Message; }
        };
        return b;
    }

    private void Busy(bool busy)
    {
        _busy = busy;
        _scan.IsEnabled = _apply.IsEnabled = _deps.IsEnabled = !busy;
        if (!busy && _pending.Count > 0) _apply.IsEnabled = true;
    }

    private static string Sha1File(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA1.HashData(fs)).ToLowerInvariant();
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static string MirrorUrl(string url) => url
        .Replace("https://cdn.modrinth.com", "https://mod.mcimirror.top")
        .Replace("https://api.modrinth.com", "https://mod.mcimirror.top/modrinth");

    private async Task<string> GetJsonWithFallbackAsync(string url)
    {
        var urls = new List<string> { url };
        string mirror = MirrorUrl(url);
        if (!string.Equals(mirror, url, StringComparison.OrdinalIgnoreCase)) urls.Add(mirror);
        Exception? last = null;
        foreach (var u in urls)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                return await Http.GetStringAsync(u, cts.Token);
            }
            catch (Exception ex) { last = ex; }
        }
        throw new Exception(last?.Message ?? "请求失败", last);
    }

    // 模组作者常用 13.0.12 / 13.0.12+neoforge 这种后缀差异表示同一版本，
    // 只看 '+' 前的版本主体，避免把平台构建后缀当成新版本。
    private static string NormalizeVersion(string? v)
    {
        string s = (v ?? "").Trim();
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s.Substring(0, plus);
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
        return s.Trim();
    }

    private static ModVersion? ReadVersion(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        var m = new ModVersion { Id = Str(e, "id"), Number = Str(e, "version_number") };
        m.Name = e.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String ? nm.GetString() ?? "" : "";
        if (!e.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array) return null;
        JsonElement pick = default; bool found = false;
        foreach (var f in files.EnumerateArray())
        {
            if (f.TryGetProperty("primary", out var pr) && pr.ValueKind == JsonValueKind.True) { pick = f; found = true; break; }
            if (!found) { pick = f; found = true; }
        }
        if (!found) return null;
        m.File.Url = Str(pick, "url"); m.File.FileName = Str(pick, "filename");
        if (pick.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var size)) m.File.Size = size;
        if (pick.TryGetProperty("hashes", out var hs)) m.File.Sha1 = Str(hs, "sha1").ToLowerInvariant();
        return m.File.Url.Length == 0 ? null : m;
    }

    private async Task<List<ModVersion>> GetVersionsAsync(string projectId)
    {
        string url = "https://api.modrinth.com/v2/project/" + Uri.EscapeDataString(projectId) + "/version";
        var q = new List<string>();
        if (_game.Length > 0) q.Add("game_versions=" + Uri.EscapeDataString("[\"" + _game + "\"]"));
        if (_loader.Length > 0) q.Add("loaders=" + Uri.EscapeDataString("[\"" + _loader + "\"]"));
        if (q.Count > 0) url += "?" + string.Join("&", q);
        using var doc = JsonDocument.Parse(await GetJsonWithFallbackAsync(url));
        var list = new List<ModVersion>();
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
            foreach (var e in doc.RootElement.EnumerateArray()) { var v = ReadVersion(e); if (v != null) list.Add(v); }
        return list;
    }

    private async Task<string> ProjectIdByModIdAsync(string modId)
    {
        using var doc = JsonDocument.Parse(await GetJsonWithFallbackAsync("https://api.modrinth.com/v2/project/" + Uri.EscapeDataString(modId)));
        return Str(doc.RootElement, "id");
    }

    private async Task ScanAsync()
    {
        Busy(true);
        _pending.Clear(); _list.Children.Clear(); _status.Text = "正在列出实例模组...";
        var mods = HubServices.ListMods(_inst);
        var enabled = mods.Where(m => m.Enabled && m.FileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)).ToList();
        if (enabled.Count == 0)
        {
            _status.Text = "这个实例的 mods 文件夹里没有启用的模组。";
            Busy(false); _apply.IsEnabled = false; return;
        }

        var byHash = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var hashToMod = new Dictionary<string, HubServices.ModEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in enabled)
        {
            try { string path = Path.Combine(HubServices.ModsDir(_inst), m.FileName); if (File.Exists(path)) { string h = Sha1File(path); hashToMod[h] = m; } } catch { }
        }
        if (hashToMod.Count > 0)
        {
            try
            {
                string body = JsonSerializer.Serialize(new { hashes = hashToMod.Keys.ToArray(), algorithm = "sha1" });
                var req = new HttpRequestMessage(HttpMethod.Post, "https://api.modrinth.com/v2/version_files") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                using var resp = await Http.SendAsync(req);
                if (resp.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        foreach (var p in doc.RootElement.EnumerateObject()) byHash[p.Name] = p.Value.Clone();
                }
            }
            catch { }
        }

        int checkedCount = 0;
        foreach (var m in enabled)
        {
            _status.Text = "正在检查 " + (checkedCount + 1) + " / " + enabled.Count + "：" + m.Name;
            await Task.Yield();
            try
            {
                string hash = ""; try { hash = Sha1File(Path.Combine(HubServices.ModsDir(_inst), m.FileName)); } catch { }
                string projectId = "", currentId = "", localVersion = m.Version;
                if (hash.Length > 0 && byHash.TryGetValue(hash, out var hit))
                {
                    projectId = Str(hit, "project_id");
                    currentId = Str(hit, "id");
                    string apiVersion = Str(hit, "version_number");
                    if (apiVersion.Length > 0) localVersion = apiVersion;
                }
                if (projectId.Length == 0 && m.ModId.Length > 0)
                {
                    try { projectId = await ProjectIdByModIdAsync(m.ModId); } catch { }
                }
                if (projectId.Length == 0) continue;
                var versions = await GetVersionsAsync(projectId);
                if (versions.Count == 0) continue;
                var latest = versions[0];
                checkedCount++;
                if (currentId.Length > 0 && string.Equals(latest.Id, currentId, StringComparison.OrdinalIgnoreCase)) continue;
                string localNorm = NormalizeVersion(localVersion);
                string latestNorm = NormalizeVersion(latest.Number);
                if (localNorm.Length > 0 && string.Equals(localNorm, latestNorm, StringComparison.OrdinalIgnoreCase)) continue;
                // 本地版本是未展开的占位符（如 \${file.jarVersion}）时无法判断新旧，保留在列表里让用户自行决定。
                bool placeholder = localVersion.StartsWith("${", StringComparison.Ordinal);
                if (string.IsNullOrWhiteSpace(localVersion) || placeholder || !string.Equals(localNorm, latestNorm, StringComparison.OrdinalIgnoreCase))
                {
                    var item = new UpdateItem { Local = m, Latest = latest, ProjectId = projectId, LocalVersion = localVersion };
                    item.Row = BuildRow(item);
                    _pending.Add(item);
                    _list.Children.Add(item.Row);
                }
            }
            catch (Exception ex)
            {
                _list.Children.Add(HubKit.Note("跳过 " + m.FileName + "：" + ex.Message));
            }
        }
        _status.Text = "检查完成：" + enabled.Count + " 个启用模组，发现 " + _pending.Count + " 个可更新。";
        if (_pending.Count == 0) _list.Children.Add(HubKit.Note("没有可更新的模组，或当前实例的加载器/版本过滤后没有新版本。"));
        Busy(false); _apply.IsEnabled = _pending.Count > 0;
    }

    private Border BuildRow(UpdateItem it)
    {
        var m = it.Local; var v = it.Latest; string localVersion = it.LocalVersion;
        string size = v.File.Size > 0 ? " · " + Math.Round(v.File.Size / 1048576.0, 2) + " MB" : "";
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = {
            new TextBlock { Text = m.Name + (localVersion.Length > 0 ? "  " + localVersion : "") + "  →  " + v.Number, FontWeight = FontWeights.SemiBold, Foreground = HubKit.Ink },
            HubKit.Note(v.Name + size + " · " + m.FileName)
        } };
        var one = new Button { Content = "更新这个", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, Foreground = Brushes.White, Background = HubKit.Accent, VerticalAlignment = VerticalAlignment.Center };
        one.Click += async (_, _) => { if (_busy) return; await UpdateOneAsync(it); };
        DockPanel.SetDock(one, Dock.Right);
        var row = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(243, 231, 239)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 8, 2, 8),
            Child = new DockPanel { Children = { one, text } }
        };
        return row;
    }

    private async Task UpdateOneAsync(UpdateItem it)
    {
        if (_busy) return;
        Busy(true);
        _status.Text = "正在备份 mods...";
        string backup = HubServices.BackupMods(_inst);
        try
        {
            _status.Text = "正在更新 " + it.Local.Name + " → " + it.Latest.Number + "...";
            string dir = it.Local.Enabled ? HubServices.ModsDir(_inst) : HubServices.DisabledDir(_inst);
            Directory.CreateDirectory(dir);
            string temp = Path.Combine(dir, "__" + Guid.NewGuid().ToString("N") + ".downloading");
            await DownloadFileAsync(it.Latest.File, temp);
            string old = Path.Combine(dir, it.Local.FileName);
            if (File.Exists(old)) File.Delete(old);
            string newName = string.IsNullOrWhiteSpace(it.Latest.File.FileName) ? it.Local.FileName : Path.GetFileName(it.Latest.File.FileName);
            File.Move(temp, Path.Combine(dir, newName), true);
            _pending.Remove(it);
            if (it.Row != null) _list.Children.Remove(it.Row);
            _status.Text = "已更新 " + it.Local.Name + " → " + it.Latest.Number + "，备份在：" + backup;
        }
        catch (Exception ex)
        {
            _status.Text = "更新失败：" + ex.Message;
            _list.Children.Add(HubKit.Note("更新失败 " + it.Local.Name + "：" + ex.Message));
        }
        finally { Busy(false); }
    }

    private async Task DownloadFileAsync(VersionFile file, string destination)
    {
        if (file.Size > 0 && file.Size > 400L * 1024 * 1024) throw new Exception("文件超过 400 MB，已跳过");
        var urls = new List<string> { file.Url };
        string mirror = MirrorUrl(file.Url);
        if (!string.Equals(mirror, file.Url, StringComparison.OrdinalIgnoreCase)) urls.Add(mirror);
        Exception? last = null;
        string tmp = destination + ".download";
        foreach (var url in urls)
        {
            try
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(url == file.Url ? 15 : 40));
                using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                resp.EnsureSuccessStatusCode();
                await using (var fs = File.Create(tmp))
                    await resp.Content.CopyToAsync(fs, cts.Token);
                if (file.Sha1.Length > 0)
                {
                    string got = Sha1File(tmp);
                    if (!string.Equals(got, file.Sha1, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("SHA1 校验不通过，已丢弃下载的文件");
                }
                File.Move(tmp, destination, true);
                return;
            }
            catch (Exception ex) { last = ex; try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
        throw new Exception("下载失败：" + (last?.Message ?? "未知错误"), last);
    }

    private async Task ApplyAllAsync()
    {
        if (_pending.Count == 0) return;
        Busy(true);
        _status.Text = "正在备份 mods...";
        string backup = HubServices.BackupMods(_inst);
        int ok = 0, fail = 0;
        foreach (var it in _pending.ToList())
        {
            try
            {
                _status.Text = "正在更新 " + it.Local.Name + " → " + it.Latest.Number + "...";
                string dir = it.Local.Enabled ? HubServices.ModsDir(_inst) : HubServices.DisabledDir(_inst);
                Directory.CreateDirectory(dir);
                string temp = Path.Combine(dir, "__" + Guid.NewGuid().ToString("N") + ".downloading");
                await DownloadFileAsync(it.Latest.File, temp);
                string old = Path.Combine(dir, it.Local.FileName);
                if (File.Exists(old)) File.Delete(old);
                string newName = string.IsNullOrWhiteSpace(it.Latest.File.FileName) ? it.Local.FileName : Path.GetFileName(it.Latest.File.FileName);
                File.Move(temp, Path.Combine(dir, newName), true);
                ok++;
            }
            catch (Exception ex)
            {
                fail++;
                _list.Children.Add(HubKit.Note("更新失败 " + it.Local.Name + "：" + ex.Message));
            }
        }
        _pending.Clear(); _apply.IsEnabled = false;
        _status.Text = "更新完成：" + ok + " 个成功" + (fail > 0 ? "，" + fail + " 个失败" : "") + "。更新前备份在：" + backup;
        Busy(false);
    }

    private async Task FixDependenciesAsync()
    {
        Busy(true);
        _status.Text = "正在分析缺失前置...";
        var enabled = HubServices.ListMods(_inst, false);
        var enabledIds = new HashSet<string>(enabled.Select(m => m.ModId).Where(s => s.Length > 0), StringComparer.OrdinalIgnoreCase);
        var all = HubServices.ListMods(_inst, true);
        var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in enabled)
            foreach (var dep in m.Depends)
                if (!enabledIds.Contains(dep)) missing.Add(dep);

        int fixedEnabled = 0, installed = 0, failed = 0;
        string backup = "";
        foreach (var dep in missing)
        {
            if (dep.Length == 0) continue;
            try
            {
                // 前置已经在该实例里但被停用了：直接启用，不重新下载。
                var disabled = all.FirstOrDefault(x => !x.Enabled && string.Equals(x.ModId, dep, StringComparison.OrdinalIgnoreCase));
                if (disabled != null)
                {
                    HubServices.ToggleMod(_inst, disabled.FileName);
                    fixedEnabled++; enabledIds.Add(dep); continue;
                }
                _status.Text = "正在安装前置 " + dep + "...";
                string pid = await ProjectIdByModIdAsync(dep);
                if (pid.Length == 0) { failed++; continue; }
                var versions = await GetVersionsAsync(pid);
                if (versions.Count == 0) { failed++; continue; }
                if (backup.Length == 0) backup = HubServices.BackupMods(_inst);
                string dir = HubServices.ModsDir(_inst); Directory.CreateDirectory(dir);
                string target = Path.Combine(dir, Path.GetFileName(versions[0].File.FileName));
                await DownloadFileAsync(versions[0].File, target);
                installed++; enabledIds.Add(dep);
            }
            catch (Exception ex)
            {
                failed++;
                _list.Children.Add(HubKit.Note("前置 " + dep + " 安装失败：" + ex.Message));
            }
        }
        _status.Text = missing.Count == 0 ? "没有发现缺失前置。" : "前置处理完成：启用 " + fixedEnabled + " 个，下载安装 " + installed + " 个" + (failed > 0 ? "，失败 " + failed + " 个" : "") + "。建议重新扫描一次。";
        Busy(false);
    }
}
