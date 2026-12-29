using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PCL.Core.App;
using PCL.Core.Minecraft.Profile;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL.Cyrene;

/// <summary>V1.22 昔涟工坊的本地数据与文件操作。所有数据都留在本机。</summary>
public static partial class HubServices
{
    public sealed class ModEntry
    {
        public string FileName { get; set; } = "";
        public string ModId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Version { get; set; } = "";
        public bool Enabled { get; set; }
        public List<string> Depends { get; set; } = new();
    }

    public sealed class ServerEntry
    {
        public string Name { get; set; } = "";
        public string Host { get; set; } = "";
        public int Port { get; set; } = 25565;
        public bool Favorite { get; set; }
        public int LastPing { get; set; } = -1;
    }

    public sealed class HubState
    {
        public List<string> FavoriteInstances { get; set; } = new();
        public List<string> RecentInstances { get; set; } = new();
        public List<ServerEntry> Servers { get; set; } = new();
        public Dictionary<string, string> InstanceTags { get; set; } = new();
        public Dictionary<string, string> InstanceNotes { get; set; } = new();
        public bool NightDownload { get; set; }
        public bool TrayEnabled { get; set; } = true;
        public bool HotKeyEnabled { get; set; }
        public bool StartWithWindows { get; set; }
        public bool DockTopmost { get; set; } = true;
        public double DockOpacity { get; set; } = 0.94;
        public bool DockSnap { get; set; } = true;
        public bool ReduceMotion { get; set; }
        public bool DockBreath { get; set; } = true;
    }

    public static string DataDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CyreneCraftLauncher");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string StateFile => Path.Combine(DataDir, "hub-state.json");
    private static HubState? _state;
    private static readonly object Gate = new();

    public static HubState State
    {
        get
        {
            lock (Gate)
            {
                if (_state is not null) return _state;
                try
                {
                    if (File.Exists(StateFile))
                        _state = JsonSerializer.Deserialize<HubState>(File.ReadAllText(StateFile)) ?? new HubState();
                    else _state = new HubState();
                }
                catch { _state = new HubState(); }
                return _state;
            }
        }
    }

    public static void SaveState()
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(StateFile, JsonSerializer.Serialize(State, new JsonSerializerOptions { WriteIndented = true }));
            }
        }
        catch { }
    }

    public static string McRoot => !string.IsNullOrWhiteSpace(ModFolder.mcFolderSelected)
        ? ModFolder.mcFolderSelected
        : Path.Combine(AppContext.BaseDirectory, ".minecraft");

    private static List<McInstance>? _instCache;
    private static DateTime _instCacheAt;
    public static List<McInstance> Instances()
    {
        if (_instCache is not null && (DateTime.Now - _instCacheAt).TotalSeconds < 4) return _instCache;
        var list = new List<McInstance>();
        try
        {
            foreach (var pair in ModInstanceList.mcInstanceList)
                list.AddRange(pair.Value.Where(i => i is not null && i.state != McInstanceState.Error));
        }
        catch { }
        if (list.Count == 0)
        {
            try
            {
                var vdir = Path.Combine(McRoot, "versions");
                if (Directory.Exists(vdir))
                    foreach (var d in Directory.GetDirectories(vdir).OrderBy(Path.GetFileName))
                        list.Add(new McInstance(Path.GetFileName(d)));
            }
            catch { }
        }
        _instCache = list.GroupBy(i => i.PathInstance, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        _instCacheAt = DateTime.Now;
        return _instCache;
    }

    public static McInstance? Selected => ModInstanceList.McMcInstanceSelected ?? Instances().FirstOrDefault();

    public static void SelectInstance(McInstance inst)
    {
        try
        {
            ModInstanceList.McMcInstanceSelected = inst;
            States.Game.SelectedInstance = inst.Name;
            ModBase.WriteIni(Path.Combine(McRoot, "PCL.ini"), "Version", inst.Name);
            var st = State;
            st.RecentInstances.Remove(inst.Name);
            st.RecentInstances.Insert(0, inst.Name);
            if (st.RecentInstances.Count > 8) st.RecentInstances.RemoveRange(8, st.RecentInstances.Count - 8);
            SaveState();
            try { ModMain.frmLaunchRight?.RefreshHero(); } catch { }
            try { ModMain.frmLaunchLeft?.RefreshButtonsUI(); } catch { }
        }
        catch (Exception ex) { ModBase.Log(ex, "[Hub] 选择实例失败", ModBase.LogLevel.Debug); }
    }

    public static void LaunchSelected()
    {
        try
        {
            if (Selected is null) return;
            try { AutoBackupSaves(Selected); } catch { }
            try { ModMain.frmMain.PageChange(FormMain.PageType.Launch); } catch { }
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try { ModMain.frmLaunchLeft?.LaunchButtonClick(); } catch { }
            };
            timer.Start();
        }
        catch { }
    }

    public static string ModsDir(McInstance inst) => Path.Combine(inst.PathIndie, "mods");
    public static string DisabledDir(McInstance inst) => Path.Combine(inst.PathIndie, "mods-disabled");

    public static List<ModEntry> ListMods(McInstance inst, bool includeDisabled = true)
    {
        var list = new List<ModEntry>();
        foreach (var (dir, en) in new[] { (ModsDir(inst), true), (DisabledDir(inst), false) })
        {
            if (!Directory.Exists(dir)) continue;
            if (!en && !includeDisabled) continue;
            foreach (var f in Directory.GetFiles(dir, "*.jar*").OrderBy(Path.GetFileName))
            {
                var entry = ReadModMeta(f);
                entry.Enabled = en;
                entry.FileName = Path.GetFileName(f);
                list.Add(entry);
            }
        }
        return list;
    }

    private static ModEntry ReadModMeta(string file)
    {
        var e = new ModEntry { Name = Path.GetFileNameWithoutExtension(file).Replace(".jar", "") };
        try
        {
            using var zip = ZipFile.OpenRead(file);
            JsonNode? json = null;
            var toml = "";
            foreach (var entry in zip.Entries)
            {
                var n = entry.FullName.Replace('\\', '/').ToLowerInvariant();
                if (n == "fabric.mod.json" || n == "quilt.mod.json")
                {
                    using var r = new StreamReader(entry.Open(), Encoding.UTF8);
                    json = JsonNode.Parse(r.ReadToEnd());
                    if (json is not null) break;
                }
                if (n == "meta-inf/mods.toml" || n == "meta-inf/neoforge.mods.toml")
                {
                    using var r = new StreamReader(entry.Open(), Encoding.UTF8);
                    toml = r.ReadToEnd();
                }
            }
            if (json is not null)
            {
                e.ModId = json["id"]?.ToString() ?? "";
                e.Name = json["name"]?.ToString() ?? e.Name;
                e.Version = json["version"]?.ToString() ?? "";
                if (json["depends"] is JsonObject dep)
                    foreach (var kv in dep)
                        if (kv.Key != "minecraft" && kv.Key != "fabricloader" && kv.Key != "java") e.Depends.Add(kv.Key);
            }
            else if (toml.Length > 0)
            {
                var id = Regex.Match(toml, "(?m)^\\s*modId\\s*=\\s*\"([^\"]+)\"");
                var name = Regex.Match(toml, "(?m)^\\s*(?:displayName|name)\\s*=\\s*\"([^\"]+)\"");
                var ver = Regex.Match(toml, "(?m)^\\s*version\\s*=\\s*\"([^\"]+)\"");
                if (id.Success) e.ModId = id.Groups[1].Value;
                if (name.Success) e.Name = name.Groups[1].Value;
                if (ver.Success) e.Version = ver.Groups[1].Value;
                foreach (Match m in Regex.Matches(toml, "modId\\s*=\\s*\"([^\"]+)\""))
                    if (m.Groups[1].Value != e.ModId && m.Groups[1].Value is not "minecraft" and not "neoforge" and not "forge" and not "fabricloader")
                        e.Depends.Add(m.Groups[1].Value);
            }
        }
        catch { }
        return e;
    }

    public static string ToggleMod(McInstance inst, string fileName)
    {
        var enabled = Path.Combine(ModsDir(inst), fileName);
        var disabled = Path.Combine(DisabledDir(inst), fileName);
        if (File.Exists(enabled))
        {
            Directory.CreateDirectory(DisabledDir(inst));
            File.Move(enabled, disabled, true);
            return "已停用：" + fileName;
        }
        if (File.Exists(disabled))
        {
            Directory.CreateDirectory(ModsDir(inst));
            File.Move(disabled, enabled, true);
            return "已启用：" + fileName;
        }
        return "文件不存在";
    }

    public static List<string> DependencyIssues(McInstance inst)
    {
        var result = new List<string>();
        var mods = ListMods(inst, false);
        var ids = new HashSet<string>(mods.Select(m => m.ModId).Where(s => s.Length > 0), StringComparer.OrdinalIgnoreCase);
        foreach (var m in mods)
            foreach (var dep in m.Depends.Distinct(StringComparer.OrdinalIgnoreCase))
                if (!ids.Contains(dep))
                    result.Add($"{m.Name} 缺少前置：{dep}");
        foreach (var g in mods.Where(m => m.ModId.Length > 0).GroupBy(m => m.ModId, StringComparer.OrdinalIgnoreCase))
            if (g.Count() > 1) result.Add("重复模组：" + string.Join(" / ", g.Select(x => x.FileName)));
        return result;
    }

    public static string BackupMods(McInstance inst)
    {
        var dir = Path.Combine(DataDir, "Backups", "mods");
        Directory.CreateDirectory(dir);
        var zipPath = Path.Combine(dir, $"{SafeName(inst.Name)}-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var src = ModsDir(inst);
        if (!Directory.Exists(src)) return "";
        ZipFile.CreateFromDirectory(src, zipPath, CompressionLevel.Fastest, false);
        return zipPath;
    }

    public static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    public static string SnapshotsDir => Path.Combine(DataDir, "Snapshots", "instances");
    public static string Snapshot(McInstance inst, string note = "")
    {
        Directory.CreateDirectory(SnapshotsDir);
        var file = Path.Combine(SnapshotsDir, $"{SafeName(inst.Name)}-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        ZipInstance(inst.PathInstance, file);
        var noteFile = Path.ChangeExtension(file, ".txt");
        if (!string.IsNullOrWhiteSpace(note)) File.WriteAllText(noteFile, note);
        return file;
    }

    private static void ZipInstance(string dir, string zipPath)
    {
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(dir, f);
            if (rel.StartsWith("logs", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith("crash-reports", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith("screenshots", StringComparison.OrdinalIgnoreCase)) continue;
            try { zip.CreateEntryFromFile(f, rel, CompressionLevel.Fastest); } catch { }
        }
    }

    public static List<string> Snapshots(McInstance inst)
    {
        if (!Directory.Exists(SnapshotsDir)) return new List<string>();
        return Directory.GetFiles(SnapshotsDir, SafeName(inst.Name) + "-*.zip").OrderByDescending(File.GetLastWriteTime).ToList();
    }

    public static void RestoreSnapshot(McInstance inst, string zipPath)
    {
        if (!File.Exists(zipPath)) return;
        var before = SnapshotsDir + Path.DirectorySeparatorChar + SafeName(inst.Name) + "-before-restore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip";
        try { if (Directory.Exists(inst.PathInstance)) ZipInstance(inst.PathInstance, before); } catch { }
        ZipFile.ExtractToDirectory(zipPath, inst.PathInstance, true);
    }

    public static string ExportInstance(McInstance inst, string file)
    {
        ZipInstance(inst.PathInstance, file);
        return file;
    }

    public static string ImportInstance(string zipPath, string name)
    {
        var target = Path.Combine(McRoot, "versions", name);
        Directory.CreateDirectory(target);
        ZipFile.ExtractToDirectory(zipPath, target, true);
        return target;
    }

    public static string ExportDiagnostics()
    {
        var dir = Path.Combine(DataDir, "Diagnostics");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"CCL-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        void Add(string path, string entry)
        {
            try { if (File.Exists(path)) zip.CreateEntryFromFile(path, entry, CompressionLevel.Fastest); } catch { }
        }
        var pcl = Path.Combine(McRoot, "PCL");
        if (Directory.Exists(pcl))
            foreach (var f in Directory.EnumerateFiles(pcl, "*", SearchOption.AllDirectories).Where(f => f.Contains("Log", StringComparison.OrdinalIgnoreCase)).Take(30))
                Add(f, "PCL/" + Path.GetRelativePath(pcl, f).Replace('\\', '/'));
        foreach (var inst in Instances().Take(5))
        {
            var logs = Path.Combine(inst.PathIndie, "logs", "latest.log");
            Add(logs, "instances/" + SafeName(inst.Name) + "/latest.log");
            var crashes = Path.Combine(inst.PathIndie, "crash-reports");
            if (Directory.Exists(crashes))
                foreach (var f in Directory.GetFiles(crashes).OrderByDescending(File.GetLastWriteTime).Take(3))
                    Add(f, "instances/" + SafeName(inst.Name) + "/crash-reports/" + Path.GetFileName(f));
        }
        Add(StateFile, "hub-state.json");
        var info = new StringBuilder();
        info.AppendLine("CCL " + ChangeLog.CurrentVersion);
        info.AppendLine("OS: " + Environment.OSVersion);
        info.AppendLine("MC root: " + McRoot);
        info.AppendLine("Instance: " + (Selected?.Name ?? "(none)"));
        info.AppendLine("Mods: " + (Selected is null ? 0 : ListMods(Selected).Count));
        var entry = zip.CreateEntry("summary.txt");
        using var w = new StreamWriter(entry.Open(), Encoding.UTF8);
        w.Write(info.ToString());
        return file;
    }

    public static async Task<int> PingAsync(string host, int port, int timeoutMs = 1800)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            using var client = new TcpClient();
            var task = client.ConnectAsync(host, port);
            var done = await Task.WhenAny(task, Task.Delay(timeoutMs));
            if (done != task || !client.Connected) return -1;
            sw.Stop();
            return (int)sw.ElapsedMilliseconds;
        }
        catch { return -1; }
    }

    public static string SkinLibraryDir
    {
        get { var d = Path.Combine(DataDir, "Skins"); Directory.CreateDirectory(d); return d; }
    }

    public static IEnumerable<string> SkinFiles() => Directory.Exists(SkinLibraryDir) ? Directory.GetFiles(SkinLibraryDir, "*.png").OrderByDescending(File.GetLastWriteTime) : Enumerable.Empty<string>();

    public static BitmapSource? LoadBitmap(string path, int decodeWidth = 0)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    public static void AddSkinToLibrary(string source, string? name = null)
    {
        if (!File.Exists(source)) return;
        name ??= Path.GetFileNameWithoutExtension(source);
        File.Copy(source, Path.Combine(SkinLibraryDir, SafeName(name) + ".png"), true);
    }

    public static void ApplyOfflineProfile(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return;
        try
        {
            ProfileService.Load();
            var current = ProfileService.Current;
            if (current is not null && current.ProfileType == ProfileType.Offline)
            {
                var updated = current.Clone();
                updated.UserName = name;
                updated.Uuid = OfflineUuid(name);
                ProfileService.Update(current, updated);
                ProfileService.Select(updated);
            }
            else
            {
                var p = new McProfile
                {
                    ProfileId = Guid.NewGuid().ToString("N"),
                    UserName = name,
                    Uuid = OfflineUuid(name),
                    ProfileType = ProfileType.Offline,
                    AccessToken = "0",
                    TokenType = "Legacy"
                };
                ProfileService.Add(p, true);
            }
            ProfileService.Save();
            try { ModMain.frmLaunchRight?.RefreshHero(); } catch { }
        }
        catch (Exception ex) { ModBase.Log(ex, "[Hub] 应用离线档案失败", ModBase.LogLevel.Debug); }
    }

    private static string OfflineUuid(string name)
    {
        using var md5 = System.Security.Cryptography.MD5.Create();
        var hash = md5.ComputeHash(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return new Guid(hash).ToString("N");
    }

    public static string LatestCrashReport(McInstance? inst)
    {
        if (inst is null) return "";
        var dir = Path.Combine(inst.PathIndie, "crash-reports");
        if (!Directory.Exists(dir)) return "";
        return Directory.GetFiles(dir, "*.txt").OrderByDescending(File.GetLastWriteTime).FirstOrDefault() ?? "";
    }

    public static void ApplyStartup(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key == null) return;
            if (enable)
                key.SetValue("CyreneCraftLauncher", "\"" + Process.GetCurrentProcess().MainModule?.FileName + "\"");
            else
                key.DeleteValue("CyreneCraftLauncher", false);
        }
        catch (Exception ex) { ModBase.Log(ex, "[Hub] 开机自启设置失败", ModBase.LogLevel.Debug); }
    }

    public static void LaunchInstallZip()
    {
        try { ModMain.frmMain?.PageChange(new FormMain.PageStackData { page = FormMain.PageType.Download }); }
        catch { }
    }
}
