using System;
using System.IO;
using System.Text.Json;

namespace PCL.Core.UI.Theme;

/// <summary>
/// 配色实验室的本地设置。启用后覆盖主题色相、彩度、亮度，并可压暗壁纸、调整窗口圆角。
/// </summary>
public sealed class ThemeLabSettings
{
    public bool Enabled { get; set; }
    public int Hue { get; set; } = 335;
    public double Chroma { get; set; } = -0.2;
    public double Light { get; set; }
    public bool FollowTime { get; set; }
    public bool CyreneWallpaper { get; set; }
    public int Dim { get; set; }
    public int WindowRadius { get; set; } = 12;
}

public static class ThemeLab
{
    private static string Folder => Path.Combine(AppContext.BaseDirectory, "PCL");
    private static string FilePath => Path.Combine(Folder, "theme-lab.json");
    private static string PinkFlag => Path.Combine(Folder, "theme-pink.flag");

    public static ThemeLabSettings Current { get; private set; } = Load();

    public static ThemeLabSettings Default => new();

    private static ThemeLabSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<ThemeLabSettings>(File.ReadAllText(FilePath));
                if (loaded is not null)
                {
                    Normalize(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // 配置文件损坏时回到未启用状态，不影响启动
        }

        return new ThemeLabSettings { Enabled = false, Hue = 210, Chroma = 0, Light = 0, WindowRadius = 12 };
    }

    public static void Reload()
    {
        var settings = Load();
        Copy(settings, Current);
    }

    public static void Save()
    {
        Normalize(Current);
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 忽略写入失败
        }

        // 启用实验室时由壁纸开关决定是否使用昔涟背景；未启用时保留原有主题标记
        if (Current.Enabled)
        {
            try
            {
                if (Current.CyreneWallpaper)
                {
                    Directory.CreateDirectory(Folder);
                    File.WriteAllText(PinkFlag, "pink");
                }
                else if (File.Exists(PinkFlag))
                {
                    File.Delete(PinkFlag);
                }
            }
            catch
            {
                // 忽略写入失败
            }
        }
    }

    public static void Copy(ThemeLabSettings source, ThemeLabSettings target)
    {
        target.Enabled = source.Enabled;
        target.Hue = source.Hue;
        target.Chroma = source.Chroma;
        target.Light = source.Light;
        target.FollowTime = source.FollowTime;
        target.CyreneWallpaper = source.CyreneWallpaper;
        target.Dim = source.Dim;
        target.WindowRadius = source.WindowRadius;
    }

    public static void Normalize(ThemeLabSettings s)
    {
        s.Hue = Math.Clamp(s.Hue, 0, 360);
        s.Chroma = Math.Clamp(s.Chroma, -0.5, 0.5);
        s.Light = Math.Clamp(s.Light, -0.3, 0.3);
        s.Dim = Math.Clamp(s.Dim, 0, 60);
        s.WindowRadius = Math.Clamp(s.WindowRadius, 0, 24);
    }

    /// <summary>跟随时间时按时段给出一个主色相。</summary>
    public static int ResolveHue(DateTime now)
    {
        if (!Current.FollowTime) return Current.Hue;
        var hour = now.Hour;
        return hour switch
        {
            >= 5 and < 9 => 28,    // 晨曦暖橙
            >= 9 and < 12 => 200,  // 上午晴蓝
            >= 12 and < 16 => 172, // 午后青
            >= 16 and < 19 => 18,  // 黄昏玫橙
            >= 19 and < 22 => 278, // 夜晚星紫
            _ => 248               // 深夜靛蓝
        };
    }
}
