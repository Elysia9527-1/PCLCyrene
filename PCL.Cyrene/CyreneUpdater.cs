using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace PCL.Cyrene;

/// <summary>
/// 在线更新：同时查看国内 Gitee 仓库与 GitHub Releases，挑版本号最高的一个；
/// 下载时 Gitee 优先，失败自动回退 GitHub。
/// 支持「启动时自动检查（发现新版弹窗）」与「手动检查」两种模式。
/// </summary>
public static class CyreneUpdater
{
    public const string Repo = "Elysia9527-1/PCLCyrene";
    public const string GiteeRepo = "ggoidzuuen/pcl-cryene";
    public const string ApiReleaseUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
    public const string GiteeApiReleasesUrl = "https://gitee.com/api/v5/repos/" + GiteeRepo + "/releases?per_page=100";
    public static string ReleasesPageUrl => "https://github.com/" + Repo + "/releases";
    public static string RepoUrl => "https://github.com/" + Repo;
    public static string GiteeRepoUrl => "https://gitee.com/" + GiteeRepo;
    public static string GiteeReleasesPageUrl => GiteeRepoUrl + "/releases";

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

    public record Feed(
        string Version,       // 1.20.8（tag 去掉 v）
        string Tag,           // v1.20.8
        string Notes,         // Release 正文
        string UpdateUrl,     // 首选 Update zip（Gitee 优先）
        string SetupUrl,      // Setup exe
        string PageUrl,       // 首选 Release 页面
        string UpdateSha256,  // 首选更新包 SHA256（源没给就是空）
        string SetupSha256,
        string GitHubUpdateUrl,
        string GitHubUpdateSha256,
        string GitHubPageUrl,
        string GiteeUpdateUrl,
        string GiteeUpdateSha256,
        string GiteePageUrl,
        string Source)       // 版本信息来源："Gitee" / "GitHub"
    {
        public long UpdateSize { get; init; }
        public long GitHubUpdateSize { get; init; }
        public long GiteeUpdateSize { get; init; }
        public DateTimeOffset? PublishedAt { get; init; }
    }

    public static async Task<Feed?> FetchAsync()
    {
        // 测试钩子：CYRENE_UPDATE_FEED 指向一个本地 JSON 时直接读它，不联网
        var overridePath = Environment.GetEnvironmentVariable("CYRENE_UPDATE_FEED");
        if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
        {
            try
            {
                using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(overridePath));
                return ParseRelease(doc.RootElement, "GitHub", ReleasesPageUrl);
            }
            catch
            {
                return null;
            }
        }

        var feeds = await Task.WhenAll(FetchGitHubAsync(), FetchGiteeAsync());
        return Merge(feeds[0], feeds[1]);
    }

    private static async Task<Feed?> FetchGitHubAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, ApiReleaseUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", "PCL-Cyrene/" + ChangeLog.CurrentVersion);
            req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            return ParseRelease(doc.RootElement, "GitHub", ReleasesPageUrl);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<Feed?> FetchGiteeAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, GiteeApiReleasesUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", "PCL-Cyrene/" + ChangeLog.CurrentVersion);
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;

            Feed? best = null;
            Version? bestVer = null;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var feed = ParseRelease(item, "Gitee", GiteeReleasesPageUrl);
                if (feed is null) continue;
                var v = ParseVersion(feed.Version);
                if (v is null) continue;
                if (bestVer is null || v > bestVer)
                {
                    bestVer = v;
                    best = feed;
                }
            }
            return best;
        }
        catch
        {
            return null;
        }
    }

    private static Feed? ParseRelease(JsonElement root, string source, string defaultPage)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        try
        {
            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            var version = tag.TrimStart('v', 'V');
            if (version.Length == 0) return null;

            var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(page)) page = defaultPage;

            var updUrl = "";
            var setupUrl = "";
            var updSha = "";
            var setupSha = "";
            long updSize = 0;
            DateTimeOffset? publishedAt = null;
            if (root.TryGetProperty("published_at", out var pub) && pub.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(pub.GetString(), out var pubTime)) publishedAt = pubTime;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                    var digest = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
                    var sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..] : "";

                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                        && name.Contains("Update", StringComparison.OrdinalIgnoreCase))
                    {
                        updUrl = url;
                        updSha = sha;
                        updSize = a.TryGetProperty("size", out var asz) && asz.TryGetInt64(out var alen) ? alen : 0;
                    }
                    else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                             && name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                    {
                        setupUrl = url;
                        setupSha = sha;
                    }
                }
            }

            var realTag = tag.Length == 0 ? "v" + version : tag;
            var isGh = source == "GitHub";
            var isGitee = source == "Gitee";
            return new Feed(version, realTag, notes, updUrl, setupUrl, page, updSha, setupSha,
                isGh ? updUrl : "",
                isGh ? updSha : "",
                isGh ? page : "",
                isGitee ? updUrl : "",
                isGitee ? updSha : "",
                isGitee ? page : "",
                source)
            {
                UpdateSize = updSize,
                GitHubUpdateSize = isGh ? updSize : 0,
                GiteeUpdateSize = isGitee ? updSize : 0,
                PublishedAt = publishedAt
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>两个源各有一份结果：版本取高的；同版本时正文与页面用 Gitee，下载也 Gitee 优先。</summary>
    private static Feed? Merge(Feed? github, Feed? gitee)
    {
        if (github is null && gitee is null) return null;

        var ghVer = github is null ? null : ParseVersion(github.Version);
        var gVer = gitee is null ? null : ParseVersion(gitee.Version);
        var sameVersion = ghVer is not null && gVer is not null && ghVer == gVer;
        var pickGitee = gitee is not null && gVer is not null && (ghVer is null || gVer >= ghVer);

        if (pickGitee)
        {
            var ghUrl = sameVersion && github is not null ? github.UpdateUrl : "";
            var ghSha = sameVersion && github is not null ? github.UpdateSha256 : "";
            var ghPage = sameVersion && github is not null && !string.IsNullOrWhiteSpace(github.PageUrl)
                ? github.PageUrl : ReleasesPageUrl;
            var gUpd = gitee!.UpdateUrl;
            var gPage = string.IsNullOrWhiteSpace(gitee.PageUrl) ? GiteeReleasesPageUrl : gitee.PageUrl;
            var useGitee = !string.IsNullOrWhiteSpace(gUpd);
            return gitee with
            {
                UpdateUrl = useGitee ? gUpd : ghUrl,
                UpdateSha256 = useGitee ? gitee.UpdateSha256 : ghSha,
                PageUrl = gPage,
                GitHubUpdateUrl = ghUrl,
                GitHubUpdateSha256 = ghSha,
                GitHubPageUrl = ghPage,
                GiteeUpdateUrl = gUpd,
                GiteeUpdateSha256 = gitee.UpdateSha256,
                GiteePageUrl = gPage,
                GitHubUpdateSize = sameVersion && github is not null ? github.UpdateSize : 0,
                GiteeUpdateSize = gitee.UpdateSize
            };
        }
        else
        {
            var gh = github!;
            var ghPage = string.IsNullOrWhiteSpace(gh.PageUrl) ? ReleasesPageUrl : gh.PageUrl;
            return gh with
            {
                PageUrl = ghPage,
                GitHubUpdateUrl = gh.UpdateUrl,
                GitHubUpdateSha256 = gh.UpdateSha256,
                GitHubPageUrl = ghPage,
                GiteeUpdateUrl = sameVersion && gitee is not null ? gitee.UpdateUrl : "",
                GiteeUpdateSha256 = sameVersion && gitee is not null ? gitee.UpdateSha256 : "",
                GiteePageUrl = gitee?.PageUrl ?? GiteeReleasesPageUrl,
                GiteeUpdateSize = sameVersion && gitee is not null ? gitee.UpdateSize : 0
            };
        }
    }
    public static Version? ParseVersion(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var core = v.Trim().TrimStart('v', 'V').Split('-')[0];
        return Version.TryParse(core, out var ver) ? ver : null;
    }

    public static bool IsNewer(string? remote, string? local)
    {
        var r = ParseVersion(remote);
        var l = ParseVersion(local);
        if (r is null || l is null) return false;
        return r > l;
    }

    /// <summary>把 Release 正文里的 Markdown 记号去掉，留纯文本给人看。</summary>
    private static string CleanMarkdown(string md)
    {
        if (string.IsNullOrWhiteSpace(md)) return "";
        var lines = md.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        var sb = new StringBuilder();
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("###")) line = trimmed.TrimStart('#').Trim();
            else if (trimmed.StartsWith("##")) line = trimmed.TrimStart('#').Trim();
            else if (trimmed.StartsWith("#")) line = trimmed.TrimStart('#').Trim();
            else if (trimmed.StartsWith("- ") || trimmed.StartsWith("* ")) line = "· " + trimmed[2..];
            line = line.Replace("**", "").Replace("`", "").Replace("__", "");
            sb.AppendLine(line);
        }
        return sb.ToString().Trim();
    }

    /// <summary>更新弹窗里显示的更新日志：本地 ChangeLog 里比当前新的条目 + Release 正文。</summary>
    public static string BuildNotes(Feed feed)
    {
        var sb = new StringBuilder();
        var local = ChangeLog.NotesAfter(ChangeLog.CurrentVersion);
        if (!string.IsNullOrWhiteSpace(local))
        {
            sb.AppendLine(local.TrimEnd());
            sb.AppendLine();
        }

        var remote = CleanMarkdown(feed.Notes);
        if (!string.IsNullOrWhiteSpace(remote))
        {
            sb.AppendLine($"【{(string.IsNullOrWhiteSpace(feed.Source) ? "GitHub" : feed.Source)} Release {feed.Tag}】");
            sb.AppendLine(remote);
        }

        if (sb.Length == 0) sb.Append("新版本已经在 Gitee / GitHub 发布了，去看看有什么变化。");
        return sb.ToString().TrimEnd();
    }

    private static DateTime _lastSilentCheck = DateTime.MinValue;

    /// <summary>启动时自动检查：静默拉一次，发现新版本就把更新弹窗弹出来。</summary>
    public static async Task CheckSilentlyAsync()
    {
        if (!AutoUpdateEnabled) return;
        if ((DateTime.Now - _lastSilentCheck).TotalMinutes < 5) return;
        _lastSilentCheck = DateTime.Now;

        var feed = await FetchAsync();
        if (feed is null) return;
        if (!IsNewer(feed.Version, ChangeLog.CurrentVersion)) return;

        ShowUpdateDialog(feed);
    }

    /// <summary>把更新弹窗丢到 UI 线程打开（Owner 跟随主窗口）。</summary>
    public static void ShowUpdateDialog(Feed feed)
    {
        var app = Application.Current;
        if (app is null) return;
        app.Dispatcher.BeginInvoke(new Action(async () =>
        {
            try
            {
                // 已经开着更新窗就激活它，不重复弹
                foreach (Window opened in app.Windows)
                {
                    if (opened is WindowUpdateDialog) { opened.Activate(); return; }
                }

                // 等其它弹窗（例如更新后的「更新内容」）关掉再弹，免得被盖在下面
                for (var i = 0; i < 40; i++)
                {
                    var otherOpen = false;
                    foreach (Window w in app.Windows)
                    {
                        if (w is WindowUpdateDialog) { w.Activate(); return; }
                        if (ReferenceEquals(w, app.MainWindow) || !w.IsVisible) continue;
                        otherOpen = true;
                        break;
                    }
                    if (!otherOpen) break;
                    await Task.Delay(700);
                }

                var win = new WindowUpdateDialog(feed);
                var owner = app.MainWindow;
                if (owner is not null && owner.IsVisible) win.Owner = owner;
                win.Show();
                win.Activate();
            }
            catch
            {
                // 弹窗失败不影响主流程
            }
        }));
    }

    /// <summary>点击「检查更新」按钮时调用。</summary>
    public static async Task CheckAsync()
    {
        CyreneHost.ShowToast?.Invoke("正在检查更新……");

        var feed = await FetchAsync();
        if (feed is null)
        {
            CyreneHost.ShowMessage?.Invoke(
                "连不上更新服务器（Gitee / GitHub）的更新信息。\n\n可能原因：网络不通，或者 Releases 还没发布新版。",
                "检查更新 · 昔涟", null);
            return;
        }

        if (!IsNewer(feed.Version, ChangeLog.CurrentVersion))
        {
            var sourceName = string.IsNullOrWhiteSpace(feed.Source) ? "GitHub" : feed.Source;
            CyreneHost.ShowMessage?.Invoke(
                $"已经是最新的了。\n\n本地：V{ChangeLog.CurrentVersion}\n{sourceName}：V{feed.Version}",
                "检查更新 · 昔涟", null);
            return;
        }

        ShowUpdateDialog(feed);
    }

    /// <summary>开源渠道下载：Gitee 优先，失败自动回退 GitHub；都失败返回 null。</summary>
    public static async Task<string?> DownloadOpenSourceAsync(
        Feed feed, Action<string>? onChannel, Action<double>? onProgress, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(feed.GiteeUpdateUrl))
        {
            onChannel?.Invoke("Gitee");
            try
            {
                var zip = await DownloadPackageAsync(feed.GiteeUpdateUrl, feed.Version, feed.GiteeUpdateSha256, onProgress, ct);
                if (zip is not null) return zip;
            }
            catch
            {
                // Gitee 失败就换 GitHub
            }
        }

        if (!string.IsNullOrWhiteSpace(feed.GitHubUpdateUrl))
        {
            onChannel?.Invoke("GitHub");
            try
            {
                return await DownloadPackageAsync(feed.GitHubUpdateUrl, feed.Version, feed.GitHubUpdateSha256, onProgress, ct);
            }
            catch
            {
                // 两边都不通
            }
        }

        return null;
    }

    /// <summary>下载更新包到临时目录并校验；校验失败返回 null。</summary>
    public static async Task<string?> DownloadPackageAsync(
        string url, string version, string sha256, Action<double>? onProgress, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;

        var dir = Path.Combine(Path.GetTempPath(), "cyrene-update");
        Directory.CreateDirectory(dir);
        var zip = Path.Combine(dir, $"PCLCyrene-{version}.zip");
        var part = zip + ".part";

        using (var req = new HttpRequestMessage(HttpMethod.Get, url))
        {
            req.Headers.TryAddWithoutValidation("User-Agent", "PCL-Cyrene/" + ChangeLog.CurrentVersion);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? -1;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(part);
            var buf = new byte[81920];
            long done = 0;
            var last = -1;
            int n;
            while ((n = await src.ReadAsync(buf, 0, buf.Length, ct)) > 0)
            {
                await dst.WriteAsync(buf, 0, n, ct);
                done += n;
                if (total > 0)
                {
                    var pct = (int)(done * 100 / total);
                    if (pct != last)
                    {
                        last = pct;
                        onProgress?.Invoke(pct / 100.0);
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(sha256))
        {
            string hash;
            await using (var fs = File.OpenRead(part))
            {
                hash = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            }
            if (!string.Equals(hash, sha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(part); } catch { }
                return null;
            }
        }

        File.Move(part, zip, true);
        onProgress?.Invoke(1.0);
        return zip;
    }

    /// <summary>在线与本地更新共用：校验更新包、留下快照，退出后安装；失败自动恢复。</summary>
    public static void StartApplyAndExit(string zip)
    {
        if (!File.Exists(zip)) throw new FileNotFoundException("更新包不存在。", zip);
        var appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        var pid = proc.Id;
        var exe = proc.MainModule?.FileName ?? Path.Combine(appDir, "Cyrene Craft Launcher.exe");
        var exeName = Path.GetFileName(exe);
        ValidateUpdatePackage(zip, exeName);
        var snapshot = VersionVault.CreateSnapshot(ChangeLog.CurrentVersion, "更新前自动备份");

        var logPath = Path.Combine(Path.GetTempPath(), "cyrene-update.log");
        var script = Path.Combine(Path.GetTempPath(), "pcl-update-" + Guid.NewGuid().ToString("N")[..8] + ".ps1");
        File.WriteAllText(script, BuildUpdateScript(zip, appDir, exeName, pid, snapshot.ZipPath, logPath), new UTF8Encoding(true));
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
        });
        CyreneHost.ExitApplication?.Invoke();
    }

    internal static void ValidateUpdatePackage(string zip, string exeName)
    {
        using var archive = ZipFile.OpenRead(zip);
        var hasExe = false;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.StartsWith('/') || name.Contains("../", StringComparison.Ordinal) ||
                name.Split('/').Any(x => x == "..") || Path.IsPathRooted(name))
                throw new InvalidDataException("更新包含有越界路径，已拒绝安装。");
            if (string.Equals(Path.GetFileName(name), exeName, StringComparison.OrdinalIgnoreCase)) hasExe = true;
        }
        if (!hasExe) throw new InvalidDataException($"更新包里找不到 {exeName}，已取消安装，当前版本没有改动。");
    }

    private static string BuildUpdateScript(string zip, string appDir, string exeName, int pid,
        string fallbackZip, string logPath)
    {
        static string Q(string value) => "'" + value.Replace("'", "''") + "'";
        return $@"$ErrorActionPreference = 'Stop'
$app = {Q(appDir)}
$zip = {Q(zip)}
$exe = {Q(exeName)}
$fallbackZip = {Q(fallbackZip)}
$log = {Q(logPath)}
$stage = Join-Path $env:TEMP ('cyrene-update-' + [guid]::NewGuid().ToString('N'))
function Write-Log([string]$text) {{ Add-Content -LiteralPath $log -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ' + $text) -Encoding UTF8 }}
function Clear-RuntimeFiles {{
    Get-ChildItem -LiteralPath $app -File | Where-Object {{
        $_.Extension -ieq '.exe' -or $_.Extension -ieq '.dll' -or $_.Name -like '*.deps.json' -or $_.Name -like '*.runtimeconfig.json'
    }} | Remove-Item -Force
    foreach ($dir in @('runtimes', 'Frp')) {{
        $path = Join-Path $app $dir
        if (Test-Path -LiteralPath $path) {{ Remove-Item -LiteralPath $path -Recurse -Force }}
    }}
}}
function Install-RuntimeFiles([string]$source) {{
    Clear-RuntimeFiles
    Copy-Item -Path (Join-Path $source '*') -Destination $app -Recurse -Force
}}
$installStarted = $false
try {{
    Write-Log '等待启动器退出'
    Wait-Process -Id {pid} -Timeout 90 -ErrorAction SilentlyContinue
    if (Get-Process -Id {pid} -ErrorAction SilentlyContinue) {{ throw '启动器尚未退出，已取消更新，运行文件没有改动' }}
    Start-Sleep -Milliseconds 800
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Expand-Archive -LiteralPath $zip -DestinationPath $stage -Force
    $sourceExe = Get-ChildItem -LiteralPath $stage -Recurse -File | Where-Object {{ $_.Name -ieq $exe }} | Select-Object -First 1
    if ($null -eq $sourceExe) {{ throw '更新包中缺少启动器 exe' }}
    $sourceRoot = $sourceExe.Directory.FullName
    $installStarted = $true
    Install-RuntimeFiles $sourceRoot
    $targetExe = Join-Path $app $exe
    if (-not (Test-Path -LiteralPath $targetExe -PathType Leaf)) {{ throw '更新后的启动器 exe 不存在' }}
    if ((Get-FileHash -LiteralPath $sourceExe.FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $targetExe -Algorithm SHA256).Hash) {{ throw '更新后的 exe 校验不一致' }}
    Write-Log '更新成功，重新启动'
    Start-Process -FilePath $targetExe -WorkingDirectory $app
}}
catch {{
    Write-Log ('更新失败：' + $_.Exception.Message)
    try {{
        if (-not $installStarted) {{ Write-Log '更新尚未改写运行文件，无需恢复'; return }}
        $recover = Join-Path $env:TEMP ('cyrene-update-recover-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $recover -Force | Out-Null
        Expand-Archive -LiteralPath $fallbackZip -DestinationPath $recover -Force
        Install-RuntimeFiles $recover
        $oldExe = Join-Path $app $exe
        if (Test-Path -LiteralPath $oldExe -PathType Leaf) {{ Start-Process -FilePath $oldExe -WorkingDirectory $app }}
        Remove-Item -LiteralPath $recover -Recurse -Force -ErrorAction SilentlyContinue
        Write-Log '已恢复更新前版本'
        Add-Type -AssemblyName PresentationFramework
        [System.Windows.MessageBox]::Show('这次更新没有完成，已经恢复更新前版本。详细原因写在临时目录的 cyrene-update.log。','昔涟 · 更新恢复') | Out-Null
    }} catch {{ Write-Log ('恢复更新前版本也失败：' + $_.Exception.Message) }}
}}
finally {{ Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }}
";
    }

    // ---------- Mirror酱（可选第二通道） ----------

    /// <summary>Mirror 酱资源 id：默认 PCLCyrene，可在 PCL\mirror-rid.txt 改。</summary>
    public static string MirrorResourceId
    {
        get
        {
            try
            {
                var p = Path.Combine(AppContext.BaseDirectory, "PCL", "mirror-rid.txt");
                if (File.Exists(p))
                {
                    var s = File.ReadAllText(p).Trim();
                    if (s.Length > 0) return s;
                }
            }
            catch { }
            return "PCLCyrene";
        }
    }

    public static string MirrorCdk
    {
        get
        {
            try { return PCL.Core.App.Config.Update.MirrorChyanKey ?? ""; }
            catch { return ""; }
        }
    }

    /// <summary>问 Mirror 酱要新版更新包地址；失败返回 (null, 原因)。</summary>
    public static async Task<(string? Url, string? Sha256, string? Version, string? Error)> FetchMirrorAsync(string cdk)
    {
        try
        {
            var url = $"https://mirrorchyan.com/api/resources/{MirrorResourceId}/latest?cdk={Uri.EscapeDataString(cdk)}&os=win&arch=x64&channel=stable";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", "PCL-Cyrene/" + ChangeLog.CurrentVersion);
            using var resp = await Http.SendAsync(req);
            var text = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            var code = root.TryGetProperty("code", out var c) ? c.GetInt32() : -1;
            if (code != 0)
            {
                var msg = root.TryGetProperty("msg", out var m) ? m.GetString() ?? "" : "";
                return (null, null, null, "Mirror 酱：" + (msg.Length > 0 ? msg : "code " + code));
            }

            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                return (null, null, null, "Mirror 酱返回的数据是空的");

            var ver = data.TryGetProperty("version_name", out var vn) ? vn.GetString() ?? "" : "";
            var dl = data.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
            var sha = data.TryGetProperty("sha256", out var s) ? s.GetString() ?? "" : "";
            if (dl.Length == 0) return (null, null, null, "Mirror 酱说无效的 CDK");
            return (dl, sha, ver, null);
        }
        catch (Exception ex)
        {
            return (null, null, null, "Mirror 酱请求失败：" + ex.Message);
        }
    }
}
