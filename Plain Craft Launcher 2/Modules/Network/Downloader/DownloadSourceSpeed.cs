using System.Collections.Concurrent;

namespace PCL.Network;

/// <summary>下载源探测记录：吞吐、延迟、成功率与综合权重，供排序和界面显示。</summary>
public sealed class DownloadSourceStat
{
    public string Host { get; set; } = "";
    public double SpeedMBps { get; set; }
    public double LatencyMs { get; set; }
    public int Attempts { get; set; }
    public int Successes { get; set; }
    public double SuccessRate => Attempts <= 0 ? 0 : (double)Successes / Attempts;
    public double Weight { get; set; }
}

/// <summary>
///     按主机记录下载源的实测吞吐，用于在多个下载源之间按速度排序。
///     目的：国内直连官方 CDN 时经常是"慢而不断"，旧逻辑只有抛异常才会换源，
///     结果整批文件都被同一个慢源拖住。
/// </summary>
internal static class DownloadSourceSpeed
{
    /// <summary>未知源的初始分数，单位 MB/s。故意取中间值，让已知快的源优先、已知慢的源靠后。</summary>
    private const double UnknownScore = 1d;

    private const double MinScore = 0.05d;

    /// <summary>指数平滑系数，越小越迟钝，避免单次抖动就改顺序。</summary>
    private const double Smoothing = 0.4d;

    private sealed class Stats
    {
        public readonly object Gate = new();
        public double Speed = UnknownScore;
        public double LatencyMs;
        public int Attempts;
        public int Successes;
    }

    private static readonly ConcurrentDictionary<string, Stats> Records =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>按综合权重（吞吐 × 成功率）从快到慢排序；未知源保持中间。</summary>
    public static List<string> Order(List<string> urls)
    {
        if (urls.Count < 2)
            return urls;

        var ordered = urls.OrderByDescending(GetWeight).ToList();
        if (!ordered.SequenceEqual(urls))
            ModBase.Log("[Download] 下载源按实测速度排序：" + string.Join(" > ",
                    ordered.Select(url => GetHost(url) + "(" + GetWeight(url).ToString("F2") + " MB/s)")),
                ModBase.LogLevel.Debug);
        return ordered;
    }

    public static void RecordSuccess(string url, long bytes, TimeSpan elapsed)
    {
        if (bytes <= 0 || elapsed <= TimeSpan.Zero)
            return;

        var mbps = bytes / 1048576d / elapsed.TotalSeconds;
        if (mbps <= 0d)
            return;

        var stat = Records.GetOrAdd(GetHost(url), _ => new Stats());
        lock (stat.Gate)
        {
            stat.Speed = stat.Attempts == 0 ? mbps : stat.Speed * (1d - Smoothing) + mbps * Smoothing;
            stat.LatencyMs = stat.LatencyMs <= 0
                ? elapsed.TotalMilliseconds
                : stat.LatencyMs * 0.7d + elapsed.TotalMilliseconds * 0.3d;
            stat.Attempts++;
            stat.Successes++;
        }
    }

    public static void RecordFailure(string url)
    {
        var stat = Records.GetOrAdd(GetHost(url), _ => new Stats());
        lock (stat.Gate)
        {
            stat.Speed = Math.Max(MinScore, stat.Speed * 0.5d);
            stat.Attempts++;
        }
    }

    public static double GetScore(string url)
    {
        return Records.TryGetValue(GetHost(url), out var stat) ? stat.Speed : UnknownScore;
    }

    /// <summary>综合权重：吞吐受成功率折减；样本太少时略降权，避免偶发高速占住榜首。</summary>
    public static double GetWeight(string url)
    {
        if (!Records.TryGetValue(GetHost(url), out var stat))
            return UnknownScore * 0.5d;
        lock (stat.Gate)
        {
            double rate = stat.Attempts <= 0 ? 0.5d : Math.Max(0.15d, (double)stat.Successes / stat.Attempts);
            double confidence = Math.Min(1d, 0.5d + stat.Attempts * 0.1d);
            return Math.Max(MinScore, stat.Speed * rate * confidence);
        }
    }

    public static List<KeyValuePair<string, double>> Snapshot()
    {
        return Records.OrderByDescending(p => GetWeight(p.Key))
            .Select(p => new KeyValuePair<string, double>(p.Key, p.Value.Speed)).ToList();
    }

    public static List<DownloadSourceStat> SnapshotStats()
    {
        var list = new List<DownloadSourceStat>();
        foreach (var pair in Records)
        {
            lock (pair.Value.Gate)
            {
                list.Add(new DownloadSourceStat
                {
                    Host = pair.Key,
                    SpeedMBps = pair.Value.Speed,
                    LatencyMs = pair.Value.LatencyMs,
                    Attempts = pair.Value.Attempts,
                    Successes = pair.Value.Successes,
                    Weight = GetWeight("https://" + pair.Key + "/")
                });
            }
        }
        return list.OrderByDescending(s => s.Weight).ToList();
    }

    public static void Reset()
    {
        Records.Clear();
    }

    private static string GetHost(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;
    }
}
