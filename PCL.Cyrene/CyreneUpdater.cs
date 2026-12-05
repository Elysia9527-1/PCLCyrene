using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace PCL.Cyrene;

/// <summary>
/// 在线更新：从官网拉 latest.json，比对版本，下载更新包并就地覆盖。
/// 支持「启动时静默检查」与「手动检查」两种模式。
/// </summary>
public static class CyreneUpdater
{
    /// <summary>官网更新信息地址。改官网时只改这里。</summary>
    public const string FeedUrl = "https://xilianlauncher.cn/latest.json";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    /// <summary>自动检查开关的配置文件（内容是 on / off）。</summary>
    public static string ConfigPath =>
        Path.Combine(AppContext.BaseDirectory, "PCL", "auto-update.cfg");

    public static bool AutoUpdateEnabled
    {
        get
        {
            try
            {
                if (!File.Exists(ConfigPath)) return true;           // 默认开
                return File.ReadAllText(ConfigPath).Trim().ToLowerInvariant() != "off";
            }
            catch
            {
                return true;
            }
        }
        set
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
                File.WriteAllText(ConfigPath, value ? "on" : "off");
            }
            catch
            {
                // 写不进去就算了，不影响主流程
            }
        }
    }

    public record Feed(string Version, string Url, string Sha256, string Notes);

    public static async Task<Feed?> FetchAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, FeedUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", "PCL-Cyrene/" + ChangeLog.CurrentVersion);
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;

            var text = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            return new Feed(
                root.GetProperty("version").GetString() ?? "",
                root.GetProperty("url").GetString() ?? "",
                root.TryGetProperty("sha256", out var s) ? s.GetString() ?? "" : "",
                root.TryGetProperty("notes", out var n) ? n.GetString() ?? "" : "");
        }
        catch
        {
            return null;
        }
    }

    private static Version? Parse(string v)
    {
        var core = v.Split('-')[0];
        return Version.TryParse(core, out var ver) ? ver : null;
    }

    /// <summary>启动时静默检查：只有发现新版本才打扰用户。</summary>
    public static async Task CheckSilentlyAsync()
    {
        if (!AutoUpdateEnabled) return;

        var feed = await FetchAsync();
        if (feed is null) return;

        var cur = Parse(ChangeLog.CurrentVersion);
        var remote = Parse(feed.Version);
        if (cur is null || remote is null || remote <= cur) return;

        CyreneHost.ShowToast?.Invoke($"发现新版本 V{feed.Version}，去设置里点「检查更新」就能装");
    }

    /// <summary>点击「检查更新」时调用。</summary>
    public static async Task CheckAsync()
    {
        CyreneHost.ShowToast?.Invoke("正在检查更新……");

        var feed = await FetchAsync();
        if (feed is null)
        {
            CyreneHost.ShowMessage?.Invoke(
                "连不上官网的更新信息。\n\n可能原因：网络不通，或者官网还没放 latest.json。",
                "检查更新 · 昔涟", null);
            return;
        }

        var cur = Parse(ChangeLog.CurrentVersion);
        var remote = Parse(feed.Version);
        if (cur is null || remote is null)
        {
            CyreneHost.ShowMessage?.Invoke($"版本号格式不对：本地 {ChangeLog.CurrentVersion}，官网 {feed.Version}",
                "检查更新 · 昔涟", null);
            return;
        }

        if (remote <= cur)
        {
            CyreneHost.ShowMessage?.Invoke($"已经是最新的了。\n\n本地：V{ChangeLog.CurrentVersion}",
                "检查更新 · 昔涟", null);
            return;
        }

        var go = false;
        CyreneHost.ShowMessage?.Invoke(
            $"发现新版本 V{feed.Version}（当前 V{ChangeLog.CurrentVersion}）。\n\n{feed.Notes}\n\n要现在下载并安装吗？",
            "检查更新 · 昔涟",
            () => go = true);

        for (var i = 0; i < 900 && !go; i++) await Task.Delay(200);
        if (!go) return;

        await DownloadAndApplyAsync(feed);
    }

    private static async Task DownloadAndApplyAsync(Feed feed)
    {
        try
        {
            CyreneHost.ShowToast?.Invoke($"正在下载 V{feed.Version}……");

            var dir = Path.Combine(Path.GetTempPath(), "cyrene-update");
            Directory.CreateDirectory(dir);
            var zip = Path.Combine(dir, $"PCLCyrene-{feed.Version}.zip");

            using (var resp = await Http.GetAsync(feed.Url, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(zip);
                await src.CopyToAsync(dst);
            }

            if (!string.IsNullOrEmpty(feed.Sha256))
            {
                using var sha = SHA256.Create();
                using var fs = File.OpenRead(zip);
                var hash = Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
                if (!hash.StartsWith(feed.Sha256.ToLowerInvariant()))
                {
                    CyreneHost.ShowMessage?.Invoke(
                        "更新包校验失败，已中止。\n\n可能下载不完整，请重试。",
                        "检查更新 · 昔涟", null);
                    return;
                }
            }

            StartApplyAndExit(zip);
        }
        catch (Exception ex)
        {
            CyreneHost.ShowMessage?.Invoke("下载失败：" + ex.Message, "检查更新 · 昔涟", null);
        }
    }

    /// <summary>写一个后台脚本：等启动器退出 → 解压覆盖 → 重新启动。</summary>
    private static void StartApplyAndExit(string zip)
    {
        var appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        var pid = proc.Id;
        var exe = proc.MainModule?.FileName ?? Path.Combine(appDir, "Cyrene Craft Launcher.exe");

        var logPath = Path.Combine(Path.GetTempPath(), "cyrene-update.log");
        var script = Path.Combine(Path.GetTempPath(), "pcl-online-update.ps1");

        var content =
            "$ErrorActionPreference = 'Continue'\r\n" +
            $"\"start $(Get-Date -Format o) wait pid={pid}\" | Out-File -FilePath '{logPath}' -Encoding utf8\r\n" +
            "Start-Sleep -Seconds 2\r\n" +
            $"while (Get-Process -Id {pid} -ErrorAction SilentlyContinue) {{ Start-Sleep -Milliseconds 400 }}\r\n" +
            $"\"closed $(Get-Date -Format o)\" | Out-File -FilePath '{logPath}' -Append -Encoding utf8\r\n" +
            $"Expand-Archive -LiteralPath '{zip}' -DestinationPath '{appDir}' -Force -ErrorAction Continue 2>&1 | Out-File -FilePath '{logPath}' -Append -Encoding utf8\r\n" +
            $"\"extracted $(Get-Date -Format o)\" | Out-File -FilePath '{logPath}' -Append -Encoding utf8\r\n" +
            $"Start-Process '{exe}'\r\n";

        File.WriteAllText(script, content, new System.Text.UTF8Encoding(true));

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });

        CyreneHost.ExitApplication?.Invoke();
    }
}
