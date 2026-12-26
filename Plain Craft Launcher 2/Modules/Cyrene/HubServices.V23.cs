using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using PCL.Network;

namespace PCL.Cyrene;

public static partial class HubServices
{
    public static string SaveBackupDir
    {
        get
        {
            var dir = Path.Combine(DataDir, "SaveBackups");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>启动前自动备份最近修改的存档，保留 keep 份。</summary>
    public static string? AutoBackupSaves(McInstance? inst = null, int keep = 3)
    {
        try
        {
            inst ??= Selected;
            if (inst is null) return null;
            var saves = Path.Combine(inst.PathIndie, "saves");
            if (!Directory.Exists(saves)) return null;
            var newest = new DirectoryInfo(saves).GetDirectories()
                .OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault();
            if (newest is null) return null;
            string name = SafeName(inst.Name) + "-" + SafeName(newest.Name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip";
            string path = Path.Combine(SaveBackupDir, name);
            if (!File.Exists(path))
                ZipFile.CreateFromDirectory(newest.FullName, path, CompressionLevel.Fastest, true);
            var old = new DirectoryInfo(SaveBackupDir).GetFiles(SafeName(inst.Name) + "-*.zip")
                .OrderByDescending(f => f.LastWriteTimeUtc).Skip(keep).ToList();
            foreach (var f in old) { try { f.Delete(); } catch { } }
            return path;
        }
        catch (Exception ex)
        {
            try { ModBase.Log(ex, "[Hub] 自动备份存档失败", ModBase.LogLevel.Debug); } catch { }
            return null;
        }
    }

    public static List<string> SaveBackups() => Directory.Exists(SaveBackupDir)
        ? Directory.GetFiles(SaveBackupDir, "*.zip").OrderByDescending(File.GetLastWriteTimeUtc).ToList()
        : new List<string>();

    public static List<KeyValuePair<string, double>> DownloadSourceScores()
    {
        try { return DownloadSourceSpeed.Snapshot(); }
        catch { return new List<KeyValuePair<string, double>>(); }
    }

    /// <summary>发现同一个 modId 有多份启用时，只保留最后修改的那一份。</summary>
    public static int DisableDuplicateMods(McInstance inst)
    {
        int disabled = 0;
        var mods = ListMods(inst, false).Where(m => !string.IsNullOrEmpty(m.ModId)).ToList();
        foreach (var g in mods.GroupBy(m => m.ModId + "|" + m.Version, StringComparer.OrdinalIgnoreCase))
        {
            if (g.Count() < 2) continue;
            var files = g.Select(m => Path.Combine(ModsDir(inst), m.FileName)).ToList();
            var keep = files.OrderByDescending(File.GetLastWriteTimeUtc).First();
            foreach (var f in files)
            {
                if (f == keep) continue;
                try { ToggleMod(inst, Path.GetFileName(f)); disabled++; } catch { }
            }
        }
        return disabled;
    }

    public static string TunnelConfigPath => Path.Combine(DataDir, "tunnel.json");
    public static (string LocalPort, string RemotePort, string Server) LoadTunnel()
    {
        try
        {
            if (File.Exists(TunnelConfigPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(TunnelConfigPath));
                var r = doc.RootElement;
                return (r.TryGetProperty("localPort", out var a) ? a.GetString() ?? "" : "",
                        r.TryGetProperty("remotePort", out var b) ? b.GetString() ?? "" : "",
                        r.TryGetProperty("server", out var c) ? c.GetString() ?? "" : "");
            }
        }
        catch { }
        return ("25565", "25565", "");
    }

    public static void SaveTunnel(string local, string remote, string server)
    {
        try
        {
            File.WriteAllText(TunnelConfigPath, JsonSerializer.Serialize(new { localPort = local, remotePort = remote, server },
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
