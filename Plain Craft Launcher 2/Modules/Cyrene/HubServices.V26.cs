using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PCL.Cyrene;

public static partial class HubServices
{
    public sealed class SourceHealth
    {
        public string Host { get; set; } = "";
        public double SpeedMBps { get; set; }
        public double LatencyMs { get; set; }
        public int Attempts { get; set; }
        public bool Success { get; set; }
        public double SuccessRate { get; set; }
        public double Weight { get; set; }
    }

    public static List<SourceHealth> DownloadSourceStats()
    {
        var result = new List<SourceHealth>();
        try
        {
            foreach (var s in PCL.Network.DownloadSourceSpeed.SnapshotStats())
                result.Add(new SourceHealth
                {
                    Host = s.Host, SpeedMBps = s.SpeedMBps, LatencyMs = s.LatencyMs,
                    Attempts = s.Attempts, Success = s.SuccessRate >= 0.5, SuccessRate = s.SuccessRate, Weight = s.Weight
                });
        }
        catch { }
        return result;
    }

    public static void ResetSourceStats()
    {
        try { PCL.Network.DownloadSourceSpeed.Reset(); } catch { }
    }

    /// <summary>把彩色壁纸平均色映射到 HSL 色相；失败返回 -1。</summary>
    public static int WallpaperHue(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.DecodePixelWidth = 48;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            var px = new byte[w * h * 4];
            conv.CopyPixels(px, w * 4, 0);
            double sx = 0, sy = 0, total = 0;
            for (int i = 0; i < px.Length; i += 4 * 7)
            {
                byte b = px[i], g = px[i + 1], r = px[i + 2];
                double hue = ColorHue(Color.FromRgb(r, g, b));
                if (hue < 0) continue;
                double weight = 0.25 + Math.Max(r, Math.Max(g, b)) / 255d;
                double rad = hue * Math.PI / 180d;
                sx += Math.Cos(rad) * weight;
                sy += Math.Sin(rad) * weight;
                total += weight;
            }
            if (total <= 0) return -1;
            double avg = Math.Atan2(sy, sx) * 180d / Math.PI;
            if (avg < 0) avg += 360;
            return (int)Math.Round(avg) % 360;
        }
        catch { return -1; }
    }

    private static double ColorHue(Color c)
    {
        double r = c.R / 255d, g = c.G / 255d, b = c.B / 255d;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        if (max - min < 0.08 || max < 0.15) return -1;
        double d = max - min, hue;
        if (max == r) hue = ((g - b) / d) % 6;
        else if (max == g) hue = (b - r) / d + 2;
        else hue = (r - g) / d + 4;
        hue *= 60;
        if (hue < 0) hue += 360;
        return hue;
    }

    public sealed class WorldEntry
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public long Size { get; set; }
        public DateTime Modified { get; set; }
        public bool Healthy { get; set; }
    }

    public static List<WorldEntry> Worlds(McInstance inst)
    {
        var list = new List<WorldEntry>();
        var dir = Path.Combine(inst.PathIndie, "saves");
        if (!Directory.Exists(dir)) return list;
        foreach (var d in Directory.GetDirectories(dir))
        {
            long size = 0;
            try { size = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); } catch { }
            list.Add(new WorldEntry { Name = Path.GetFileName(d), Path = d, Size = size, Modified = Directory.GetLastWriteTime(d), Healthy = IsWorldHealthy(d) });
        }
        return list.OrderByDescending(w => w.Modified).ToList();
    }

    public static bool IsWorldHealthy(string dir)
    {
        try
        {
            var level = Path.Combine(dir, "level.dat");
            if (!File.Exists(level) || new FileInfo(level).Length < 8) return false;
            using var fs = File.OpenRead(level);
            int b1 = fs.ReadByte(), b2 = fs.ReadByte();
            return b1 == 0x1f && b2 == 0x8b; // level.dat 是 gzip
        }
        catch { return false; }
    }

    public static string ExportWorld(string worldDir, string zipPath)
    {
        if (File.Exists(zipPath)) File.Delete(zipPath);
        ZipFile.CreateFromDirectory(worldDir, zipPath, CompressionLevel.Fastest, true);
        return zipPath;
    }

    public static string BackupWorld(string worldDir)
    {
        var dir = Path.Combine(SaveBackupDir, SafeName(Path.GetFileName(worldDir)) + "-manual");
        Directory.CreateDirectory(dir);
        var zip = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
        ZipFile.CreateFromDirectory(worldDir, zip, CompressionLevel.Fastest, true);
        return zip;
    }

    public static string BedrockDataDir(bool preview = false)
    {
        var family = preview ? ModBedrock.PreviewFamily : ModBedrock.ReleaseFamily;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", family, "LocalState", "games", "com.mojang");
    }

    public static List<WorldEntry> BedrockWorlds(bool preview = false)
    {
        var list = new List<WorldEntry>();
        try
        {
            var dir = Path.Combine(BedrockDataDir(preview), "minecraftWorlds");
            if (!Directory.Exists(dir)) return list;
            foreach (var d in Directory.GetDirectories(dir))
            {
                string name = Path.GetFileName(d);
                try
                {
                    var level = Path.Combine(d, "levelname.txt");
                    if (File.Exists(level)) name = File.ReadAllText(level).Trim();
                }
                catch { }
                long size = 0;
                try { size = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); } catch { }
                list.Add(new WorldEntry
                {
                    Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(d) : name,
                    Path = d, Size = size, Modified = Directory.GetLastWriteTime(d), Healthy = Directory.Exists(Path.Combine(d, "db"))
                });
            }
        }
        catch { }
        return list.OrderByDescending(w => w.Modified).ToList();
    }

    /// <summary>导入基岩版资源包/行为包(.mcpack/.mcaddon/.zip)。返回导入的目录数。</summary>
    public static int ImportBedrockPack(string source, bool preview = false)
    {
        int count = 0;
        foreach (var targetKind in new[] { "resource_packs", "behavior_packs" })
        {
            var root = Path.Combine(BedrockDataDir(preview), targetKind);
            Directory.CreateDirectory(root);
            var ext = Path.GetExtension(source).ToLowerInvariant();
            if (ext == ".mcaddon" || ext == ".zip")
            {
                var temp = Path.Combine(Path.GetTempPath(), "ccl-pack-" + Guid.NewGuid().ToString("N"));
                ZipFile.ExtractToDirectory(source, temp, true);
                try
                {
                    foreach (var manifest in Directory.GetFiles(temp, "manifest.json", SearchOption.AllDirectories))
                    {
                        var folder = Path.GetDirectoryName(manifest)!;
                        var name = SafeName(Path.GetFileName(folder));
                        if (targetKind.Contains("behavior") && !manifest.Contains("behavior", StringComparison.OrdinalIgnoreCase)) { }
                        var dest = Path.Combine(root, name + "-" + count);
                        CopyDirectory(folder, dest);
                        count++;
                    }
                }
                finally { try { Directory.Delete(temp, true); } catch { } }
            }
            else
            {
                var name = SafeName(Path.GetFileNameWithoutExtension(source));
                var dest = Path.Combine(root, name + "-" + Guid.NewGuid().ToString("N").Substring(0, 4));
                CopyDirectory(source, dest);
                count++;
            }
        }
        return count;
    }

    public static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from))
            File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(from))
            CopyDirectory(d, Path.Combine(to, Path.GetFileName(d)));
    }

    public static string InstanceTag(string name) => State.InstanceTags.TryGetValue(name, out var t) ? t : "";
    public static void SetInstanceTag(string name, string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) State.InstanceTags.Remove(name);
        else State.InstanceTags[name] = tag.Trim();
        SaveState();
    }

    public static List<string> ServersSorted(string sort)
    {
        IEnumerable<ServerEntry> q = State.Servers;
        q = sort switch
        {
            "ping" => q.OrderBy(s => s.LastPing < 0 ? int.MaxValue : s.LastPing),
            "name" => q.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase),
            _ => q.OrderByDescending(s => s.Favorite).ThenBy(s => s.Name)
        };
        return q.Select(s => s.Name + "|" + s.Host + "|" + s.Port).ToList();
    }
}
