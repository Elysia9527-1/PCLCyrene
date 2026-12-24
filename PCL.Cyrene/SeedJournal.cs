using System.IO;
using System.Text.Json;

namespace PCL.Cyrene;

/// <summary>一颗种子在一个游戏版本下的手账。地点标签与备注都保存在本机。</summary>
public sealed class SeedJournalEntry
{
    public string Seed { get; set; } = "0";
    public string Version { get; set; } = "1.21.x";
    public string Note { get; set; } = "";
    public bool Starred { get; set; }
    public bool LegacyImported { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public DateTime LastOpenedAt { get; set; } = DateTime.Now;
    public List<SeedJournalPin> Pins { get; set; } = new();
    public List<SeedJournalEvent> Events { get; set; } = new();
}

public sealed class SeedJournalPin
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public int X { get; set; }
    public int Z { get; set; }
    public string Dim { get; set; } = "主世界";
    public bool Done { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public sealed class SeedJournalEvent
{
    public DateTime Time { get; set; } = DateTime.Now;
    public string Text { get; set; } = "";
}

/// <summary>
/// 昔涟手账的本地 JSON 仓库。写入采用临时文件替换，避免中途退出留下半份 JSON。
/// </summary>
public static class SeedJournalStore
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static List<SeedJournalEntry>? _entries;

    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CyreneCraftLauncher");

    public static string JournalFile => Path.Combine(DataDirectory, "seed-journal.json");
    public static string LegacyMarkerFile => Path.Combine(DataDirectory, "seed-markers.json");

    public static event Action? Changed;

    public static SeedJournalEntry Get(string seed, string version)
    {
        var created = false;
        SeedJournalEntry entry;
        lock (Gate)
        {
            EnsureLoaded();
            seed = string.IsNullOrWhiteSpace(seed) ? "0" : seed.Trim();
            version = string.IsNullOrWhiteSpace(version) ? "1.21.x" : version.Trim();
            entry = _entries!.FirstOrDefault(e =>
                string.Equals(e.Seed, seed, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Version, version, StringComparison.OrdinalIgnoreCase))!;
            if (entry == null)
            {
                entry = new SeedJournalEntry { Seed = seed, Version = version };
                entry.Events.Add(new SeedJournalEvent { Text = "把这颗种子收进了昔涟手账" });
                _entries!.Add(entry);
                SaveLocked();
                created = true;
            }
        }
        if (created) Changed?.Invoke();
        return entry;
    }

    public static List<SeedJournalEntry> All()
    {
        lock (Gate)
        {
            EnsureLoaded();
            return _entries!
                .OrderByDescending(e => e.Starred)
                .ThenByDescending(e => e.UpdatedAt)
                .ToList();
        }
    }

    public static void Save(SeedJournalEntry entry, string? timelineText = null)
    {
        lock (Gate)
        {
            EnsureLoaded();
            entry.UpdatedAt = DateTime.Now;
            if (!string.IsNullOrWhiteSpace(timelineText))
            {
                entry.Events.Add(new SeedJournalEvent { Text = timelineText.Trim() });
                if (entry.Events.Count > 200)
                    entry.Events.RemoveRange(0, entry.Events.Count - 200);
            }
            SaveLocked();
        }
        Changed?.Invoke();
    }

    public static void MarkOpened(SeedJournalEntry entry)
    {
        entry.LastOpenedAt = DateTime.Now;
        Save(entry, "查看了种子地图");
    }

    /// <summary>把旧版全局标记迁入当前种子；每颗种子只迁移一次。</summary>
    public static void ImportLegacyMarkers(SeedJournalEntry entry)
    {
        if (entry.LegacyImported) return;
        entry.LegacyImported = true;
        try
        {
            if (!File.Exists(LegacyMarkerFile))
            {
                Save(entry);
                return;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(LegacyMarkerFile));
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                Save(entry);
                return;
            }

            var imported = 0;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var pin = new SeedJournalPin
                {
                    Name = ReadString(item, "Name"),
                    X = ReadInt(item, "X"),
                    Z = ReadInt(item, "Z"),
                    Dim = ReadString(item, "Dim", "主世界"),
                    Done = ReadBool(item, "Done")
                };
                if (string.IsNullOrWhiteSpace(pin.Name))
                    pin.Name = $"位置 {pin.X}, {pin.Z}";
                entry.Pins.Add(pin);
                imported++;
            }
            Save(entry, imported > 0 ? $"从旧版标记迁入 {imported} 个地点" : null);
        }
        catch
        {
            // 旧文件损坏时只跳过迁移，手账主体仍可正常使用。
            Save(entry);
        }
    }

    private static void EnsureLoaded()
    {
        if (_entries != null) return;
        _entries = new List<SeedJournalEntry>();
        try
        {
            if (!File.Exists(JournalFile)) return;
            var loaded = JsonSerializer.Deserialize<List<SeedJournalEntry>>(File.ReadAllText(JournalFile));
            if (loaded != null) _entries = loaded;
            foreach (var entry in _entries)
            {
                entry.Pins ??= new List<SeedJournalPin>();
                entry.Events ??= new List<SeedJournalEvent>();
                entry.Note ??= "";
                entry.Seed = string.IsNullOrWhiteSpace(entry.Seed) ? "0" : entry.Seed;
                entry.Version = string.IsNullOrWhiteSpace(entry.Version) ? "1.21.x" : entry.Version;
            }
        }
        catch
        {
            // 保留损坏文件，不擅自删除；以空手账启动，下一次保存会生成可读的新文件。
            _entries = new List<SeedJournalEntry>();
        }
    }

    private static void SaveLocked()
    {
        Directory.CreateDirectory(DataDirectory);
        var temp = JournalFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_entries, JsonOptions));
        File.Move(temp, JournalFile, true);
    }

    private static string ReadString(JsonElement item, string name, string fallback = "") =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? fallback
            : fallback;

    private static int ReadInt(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;

    private static bool ReadBool(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False &&
        value.GetBoolean();
}
