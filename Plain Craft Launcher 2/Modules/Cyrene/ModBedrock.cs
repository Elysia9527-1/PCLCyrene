using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PCL.Cyrene;

/// <summary>
/// 基岩版（Minecraft for Windows）客户端检测/启动与服务端下载工具。
/// 客户端通过 Microsoft Store 分发，不提供官方独立安装包；这里负责状态检测、启动与安装引导。
/// </summary>
public static class ModBedrock
{
    public const string ReleasePackageName = "Microsoft.MinecraftUWP";
    public const string ReleaseFamily = "Microsoft.MinecraftUWP_8wekyb3d8bbwe";
    public const string ReleaseAumid = "Microsoft.MinecraftUWP_8wekyb3d8bbwe!Game";
    public const string PreviewPackageName = "Microsoft.MinecraftWindowsBeta";
    public const string PreviewFamily = "Microsoft.MinecraftWindowsBeta_8wekyb3d8bbwe";
    public const string PreviewAumid = "Microsoft.MinecraftWindowsBeta_8wekyb3d8bbwe!Game";

    public const string StoreProductId = "9NXP44L49SHJ";
    public const string StoreUri = "ms-windows-store://pdp/?productid=" + StoreProductId;
    public const string StoreWebUrl = "https://www.xbox.com/zh-cn/games/store/minecraft-java-bedrock-edition-for-pc/9nxp44l49shj";
    public const string DownloadPageUrl = "https://www.minecraft.net/zh-hans/download";
    public const string ServerLinksApi = "https://net-secondary.web.minecraft-services.net/api/v1.0/download/links";

    public static string ServerDirectory => Path.Combine(ModBase.exePath, "PCL", "BedrockServer");
    public static string ServerExePath => Path.Combine(ServerDirectory, "bedrock_server.exe");
    public static string ServerVersionFile => Path.Combine(ServerDirectory, "version.txt");

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate,
            ConnectTimeout = TimeSpan.FromSeconds(20),
            // 优先 IPv4：部分网络 IPv6 会静默丢包，导致版本列表连接等待 20 秒后超时
            ConnectCallback = async (context, token) =>
            {
                var addrs = await System.Net.Dns.GetHostAddressesAsync(
                    context.DnsEndPoint.Host, System.Net.Sockets.AddressFamily.InterNetwork, token).ConfigureAwait(false);
                if (addrs.Length == 0)
                    throw new HttpRequestException("无法解析主机 " + context.DnsEndPoint.Host + " 的 IPv4 地址。");
                var socket = new System.Net.Sockets.Socket(
                    System.Net.Sockets.AddressFamily.InterNetwork,
                    System.Net.Sockets.SocketType.Stream,
                    System.Net.Sockets.ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new System.Net.IPEndPoint(addrs[0], context.DnsEndPoint.Port), token).ConfigureAwait(false);
                    return new System.Net.Sockets.NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) CyreneCraftLauncher/1.25");
        return client;
    }

    public sealed record EditionInfo(bool Installed, string Version, string PackageName);

    public sealed record ServerLink(string DownloadType, string Edition, string Url, string Version);

    public sealed record DownloadProgress(long Received, long Total)
    {
        public double Percent => Total > 0 ? Math.Clamp(Received * 100d / Total, 0d, 100d) : 0d;
    }

    public sealed record BedrockVersion(string Name, string Uuid, int Type)
    {
        public bool IsPreview => Type == 2;
        public bool IsBeta => Type == 1;
        public string TypeName => Type == 0 ? "正式版" : Type == 2 ? "预览版" : "Beta";
    }

    public sealed record PackageDownload(string Url, long Size, string FileName);

    public sealed record ClientInstallResult(bool Success, string Output);

    // ---------- 客户端检测与启动 ----------

    public static bool IsInstalledQuick(bool preview)
    {
        var family = preview ? PreviewFamily : ReleaseFamily;
        var packagesDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", family);
        return Directory.Exists(packagesDir);
    }

    public static async Task<EditionInfo> QueryAsync(bool preview, CancellationToken ct = default)
    {
        var package = preview ? PreviewPackageName : ReleasePackageName;
        var version = await Task.Run(() => QueryPackageVersion(package), ct).ConfigureAwait(false);
        var installed = !string.IsNullOrWhiteSpace(version) || IsInstalledQuick(preview);
        return new EditionInfo(installed, version, package);
    }

    private static string QueryPackageVersion(string packageName)
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add($"(Get-AppxPackage -Name '{packageName}' | Select-Object -First 1).Version");

            using var process = Process.Start(psi);
            if (process is null) return string.Empty;
            var outputTask = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(5000))
            {
                try { process.Kill(true); } catch { }
                return string.Empty;
            }
            var output = outputTask.GetAwaiter().GetResult();
            return output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .FirstOrDefault(line => !string.IsNullOrWhiteSpace(line)) ?? string.Empty;
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 查询 Appx 版本失败", ModBase.LogLevel.Debug);
            return string.Empty;
        }
    }

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string? arguments,
            int options,
            out uint processId);
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    private class ApplicationActivationManager
    {
    }

    public static bool Launch(bool preview, out string message)
    {
        var aumid = preview ? PreviewAumid : ReleaseAumid;
        var label = preview ? "Minecraft Preview" : "Minecraft 基岩版";
        if (!IsInstalledQuick(preview))
        {
            message = $"没有检测到 {label}。请先通过微软商店获取（商店会识别已拥有的 Java & Bedrock 版）。";
            return false;
        }

        try
        {
            var manager = (IApplicationActivationManager)new ApplicationActivationManager();
            var hr = manager.ActivateApplication(aumid, null, 0, out var pid);
            if (hr >= 0 && pid > 0)
            {
                message = $"已启动 {label}（PID {pid}）。";
                return true;
            }
            ModBase.Log($"[Bedrock] ActivateApplication 返回 0x{hr:X8}", ModBase.LogLevel.Debug);
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] COM 激活失败，尝试 shell:AppsFolder", ModBase.LogLevel.Debug);
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{aumid}")
            {
                UseShellExecute = true
            });
            message = $"已请求启动 {label}。若没有出现窗口，请确认商店中应用已安装完成。";
            return true;
        }
        catch (Exception ex)
        {
            message = "启动失败：" + ex.Message;
            ModBase.Log(ex, "[Bedrock] shell:AppsFolder 启动失败", ModBase.LogLevel.Debug);
            return false;
        }
    }

    public static void OpenStore()
    {
        try
        {
            Process.Start(new ProcessStartInfo(StoreUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 打开微软商店失败，回退网页版", ModBase.LogLevel.Debug);
            ModBase.OpenWebsite(StoreWebUrl);
        }
    }

    public static void OpenStoreWeb() => ModBase.OpenWebsite(StoreWebUrl);
    public static void OpenDownloadPage() => ModBase.OpenWebsite(DownloadPageUrl);

    /// <summary>
    /// 使用 winget 从 msstore 安装 Minecraft for Windows（Java & Bedrock 版）。
    /// </summary>
    public static async Task<bool> InstallClientViaWingetAsync(Action<string> log, CancellationToken ct = default)
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add($"winget install --id {StoreProductId} --source msstore --accept-package-agreements --accept-source-agreements");

            using var process = Process.Start(psi);
            if (process is null)
            {
                log("无法启动 winget。");
                return false;
            }

            var output = new StringBuilder();
            var gate = new object();
            void Handle(string? line)
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                lock (gate) output.AppendLine(line);
                log(line);
            }

            process.OutputDataReceived += (_, e) => Handle(e.Data);
            process.ErrorDataReceived += (_, e) => Handle(e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            await process.WaitForExitAsync(ct).ConfigureAwait(false);

            if (process.ExitCode == 0)
            {
                log("安装命令已结束，正在重新检测…");
                return true;
            }
            log($"winget 退出码 {process.ExitCode}。若提示找不到 winget，可直接使用「打开微软商店」。");
            return false;
        }
        catch (OperationCanceledException)
        {
            log("已取消安装。");
            return false;
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] winget 安装失败", ModBase.LogLevel.Debug);
            log("winget 调用失败：" + ex.Message);
            return false;
        }
    }

    // ---------- 服务端（BDS）链接、下载、启动 ----------

    // ---------- 客户端的版本列表、WU 直链与下载安装 ----------

    public static string PackageDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CyreneCraftLauncher", "Bedrock", "Packages");

    private static readonly string[] VersionDbUrls =
    {
        "https://cdn.jsdelivr.net/gh/ddf8196/mc-w10-versiondb-auto-update@master/versions.json.min",
        "https://github.com/ddf8196/mc-w10-versiondb-auto-update/raw/refs/heads/master/versions.json.min",
        "https://raw.githubusercontent.com/ddf8196/mc-w10-versiondb-auto-update/refs/heads/master/versions.json.min"
    };

    private static List<BedrockVersion>? _versionCache;

    public static async Task<List<BedrockVersion>> LoadVersionListAsync(bool force = false, CancellationToken ct = default)
    {
        if (_versionCache is not null && !force) return _versionCache.ToList();
        Exception? lastError = null;
        foreach (var url in VersionDbUrls)
        {
            try
            {
                var text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;
                var list = new List<BedrockVersion>();
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 3) continue;
                    var name = item[0].GetString();
                    var uuid = item[1].GetString();
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(uuid)) continue;
                    var type = item[2].ValueKind == JsonValueKind.Number ? item[2].GetInt32() : 0;
                    if (type == 1) continue; // Beta 需要 MSA 令牌，列表只提供正式版与预览版
                    list.Add(new BedrockVersion(name, uuid, type));
                }
                if (list.Count == 0) continue;
                _versionCache = list
                    .OrderByDescending(v => Version.TryParse(v.Name, out var parsed) ? parsed : new Version(0, 0))
                    .ToList();
                return _versionCache.ToList();
            }
            catch (Exception ex)
            {
                lastError = ex;
                ModBase.Log(ex, "[Bedrock] 读取版本列表失败：" + url, ModBase.LogLevel.Debug);
            }
        }
        throw new InvalidOperationException("无法读取基岩版版本列表，请检查网络后重试。", lastError);
    }

    private const string WuSecuredUrl = "https://fe3.delivery.mp.microsoft.com/ClientWebService/client.asmx/secured";
    private const string WuDeviceAttributes = "E:BranchReadinessLevel=CBB&DchuNvidiaGrfxExists=1&ProcessorIdentifier=Intel64%20Family%206%20Model%2063%20Stepping%202&CurrentBranch=rs4_release&DataVer_RS5=1942&FlightRing=Retail&AttrDataVer=57&InstallLanguage=en-US&DchuAmdGrfxExists=1&OSUILocale=en-US&InstallationType=Client&FlightingBranchName=&Version_RS5=10&UpgEx_RS5=Green&GStatus_RS5=2&OSSkuId=48&App=WU&InstallDate=1529700913&ProcessorManufacturer=GenuineIntel&AppVer=10.0.17134.471&OSArchitecture=AMD64&UpdateManagementGroup=2&IsDeviceRetailDemo=0&HidOverGattReg=C%3A%5CWINDOWS%5CSystem32%5CDriverStore%5CFileRepository%5Chidbthle.inf_amd64_467f181075371c89%5CMicrosoft.Bluetooth.Profiles.HidOverGatt.dll&IsFlightingEnabled=0&DchuIntelGrfxExists=1&TelemetryLevel=1&DefaultUserRegion=244&DeferFeatureUpdatePeriodInDays=365&Bios=Unknown&WuClientVer=10.0.17134.471&PausedFeatureStatus=1&Steam=URL%3Asteam%20protocol&Free=8to16&OSVersion=10.0.17134.472&DeviceFamily=Windows.Desktop";

    private static string BuildWuRequest(string updateId)
    {
        XNamespace s = "http://www.w3.org/2003/05/soap-envelope";
        XNamespace a = "http://www.w3.org/2005/08/addressing";
        XNamespace sec = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
        XNamespace u = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";
        XNamespace wuws = "http://schemas.microsoft.com/msus/2014/10/WindowsUpdateAuthorization";
        XNamespace wc = "http://www.microsoft.com/SoftwareDistribution/Server/ClientWebService";
        var now = DateTime.UtcNow;
        var doc = new XDocument(
            new XElement(s + "Envelope",
                new XAttribute(XNamespace.Xmlns + "s", s.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "a", a.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "u", u.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "ws", sec.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "wuws", wuws.NamespaceName),
                new XElement(s + "Header",
                    new XElement(a + "Action", new XAttribute(s + "mustUnderstand", "1"),
                        "http://www.microsoft.com/SoftwareDistribution/Server/ClientWebService/GetExtendedUpdateInfo2"),
                    new XElement(a + "MessageID", "urn:uuid:" + Guid.NewGuid()),
                    new XElement(a + "To", new XAttribute(s + "mustUnderstand", "1"), WuSecuredUrl),
                    new XElement(sec + "Security", new XAttribute(s + "mustUnderstand", "1"),
                        new XElement(u + "Timestamp",
                            new XElement(u + "Created", now.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ")),
                            new XElement(u + "Expires", now.AddMinutes(5).ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ"))),
                        new XElement(wuws + "WindowsUpdateTicketsToken", new XAttribute(u + "id", "ClientMSA"),
                            new XElement("TicketType", new XAttribute("Name", "AAD"), new XAttribute("Version", "1.0"), new XAttribute("Policy", "MBI_SSL"))))),
                new XElement(s + "Body",
                    new XElement(wc + "GetExtendedUpdateInfo2",
                        new XElement(wc + "updateIDs",
                            new XElement(wc + "UpdateIdentity",
                                new XElement(wc + "UpdateID", updateId),
                                new XElement(wc + "RevisionNumber", "1"))),
                        new XElement(wc + "infoTypes", new XElement(wc + "XmlUpdateFragmentType", "FileUrl")),
                        new XElement(wc + "deviceAttributes", WuDeviceAttributes)))));
        return doc.ToString(SaveOptions.DisableFormatting);
    }

    public static async Task<PackageDownload> ResolvePackageDownloadAsync(BedrockVersion version, CancellationToken ct = default)
    {
        var xml = BuildWuRequest(version.Uuid);
        using var request = new HttpRequestMessage(HttpMethod.Post, WuSecuredUrl)
        {
            Content = new StringContent(xml, Encoding.UTF8, "application/soap+xml")
        };
        request.Headers.TryAddWithoutValidation("User-Agent", "Windows-Update-Agent/10.0.10011.16384 Client-Protocol/1.40");
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Windows Update 返回 {(int)response.StatusCode}，无法解析版本 {version.Name} 的下载地址。");
        var doc = XDocument.Parse(body);
        var urls = doc.Descendants().Where(e => e.Name.LocalName == "Url")
            .Select(e => e.Value.Trim()).Where(v => v.StartsWith("http", StringComparison.OrdinalIgnoreCase)).ToList();
        var url = urls.FirstOrDefault(v => v.StartsWith("http://tlu.dl.delivery.mp.microsoft.com/", StringComparison.OrdinalIgnoreCase))
                  ?? urls.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(url))
            throw new InvalidOperationException("没有从 Windows Update 响应中找到下载链接。");

        long size = 0;
        string? fileName = null;
        try
        {
            using var head = new HttpRequestMessage(HttpMethod.Head, url);
            head.Headers.TryAddWithoutValidation("User-Agent", "Windows-Update-Agent/10.0.10011.16384 Client-Protocol/1.40");
            using var headResp = await Http.SendAsync(head, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (headResp.IsSuccessStatusCode)
            {
                size = headResp.Content.Headers.ContentLength ?? 0;
                fileName = headResp.Content.Headers.ContentDisposition?.FileNameStar
                           ?? headResp.Content.Headers.ContentDisposition?.FileName;
            }
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 读取安装包信息失败", ModBase.LogLevel.Debug);
        }
        fileName = (fileName ?? string.Empty).Trim('"');
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = $"{(version.IsPreview ? "Microsoft.MinecraftWindowsBeta" : "Microsoft.MinecraftUWP")}_{version.Name}.Appx";
        foreach (var ch in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(ch, '_');
        return new PackageDownload(url, size, fileName);
    }

    public static async Task<string> DownloadPackageAsync(
        BedrockVersion version,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken ct = default,
        PackageDownload? resolved = null)
    {
        var info = resolved ?? await ResolvePackageDownloadAsync(version, ct).ConfigureAwait(false);
        Directory.CreateDirectory(PackageDirectory);
        var finalPath = Path.Combine(PackageDirectory, info.FileName);
        var partPath = finalPath + ".part";
        try
        {
            using (var response = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = info.Size > 0 ? info.Size : response.Content.Headers.ContentLength ?? -1L;
                await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var file = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    progress?.Report(new DownloadProgress(received, total));
                }
            }
            if (File.Exists(finalPath)) File.Delete(finalPath);
            File.Move(partPath, finalPath);
            return finalPath;
        }
        finally
        {
            try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
        }
    }

    public static async Task<ClientInstallResult> InstallPackageAsync(string packagePath, Action<string>? log = null, CancellationToken ct = default)
    {
        var output = new StringBuilder();
        try
        {
            var script = "$ErrorActionPreference='Stop'; Add-AppxPackage -Path '" + packagePath.Replace("'", "''") + "' -ForceUpdateFromAnyVersion -ErrorAction Stop";
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(script);
            using var process = Process.Start(psi)!;
            process.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) { output.AppendLine(e.Data); log?.Invoke(e.Data); } };
            process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) { output.AppendLine(e.Data); log?.Invoke(e.Data); } };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            var ok = process.ExitCode == 0;
            return new ClientInstallResult(ok, output.ToString().Trim());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 安装客户端安装包失败", ModBase.LogLevel.Debug);
            return new ClientInstallResult(false, ex.Message);
        }
    }

    public static async Task<List<ServerLink>> GetServerLinksAsync(CancellationToken ct = default)
    {
        var json = await Http.GetStringAsync(ServerLinksApi, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var list = new List<ServerLink>();
        if (!doc.RootElement.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("links", out var links) ||
            links.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var item in links.EnumerateArray())
        {
            if (!item.TryGetProperty("downloadType", out var typeEl) ||
                !item.TryGetProperty("downloadUrl", out var urlEl))
                continue;

            var type = typeEl.GetString() ?? string.Empty;
            var url = urlEl.GetString() ?? string.Empty;
            if (!type.StartsWith("serverBedrock", StringComparison.OrdinalIgnoreCase)) continue;
            if (!type.Contains("Windows", StringComparison.OrdinalIgnoreCase)) continue;

            var preview = type.Contains("Preview", StringComparison.OrdinalIgnoreCase);
            var match = Regex.Match(url, @"bedrock-server-(.+?)\.zip", RegexOptions.IgnoreCase);
            var version = match.Success ? match.Groups[1].Value : "未知版本";
            list.Add(new ServerLink(type, preview ? "预览版" : "正式版", url, version));
        }

        return list.OrderBy(link => link.DownloadType.Contains("Preview", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToList();
    }

    public static string GetInstalledServerVersion()
    {
        try
        {
            if (!File.Exists(ServerVersionFile)) return string.Empty;
            return File.ReadLines(ServerVersionFile).FirstOrDefault()?.Trim() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static bool HasServer => File.Exists(ServerExePath);

    public static async Task<string> DownloadServerAsync(
        ServerLink link,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(ServerDirectory);
        var tempRoot = Path.Combine(Path.GetTempPath(), "cyrene-bds-" + Guid.NewGuid().ToString("N"));
        var zipPath = tempRoot + ".zip";
        var extractDir = tempRoot + "-extract";
        try
        {
            using (var response = await Http.GetAsync(link.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? -1L;
                await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var file = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    progress?.Report(new DownloadProgress(received, total));
                }
            }

            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
            var sourceRoot = extractDir;
            var entries = Directory.GetFileSystemEntries(extractDir);
            if (entries.Length == 1 && Directory.Exists(entries[0]))
                sourceRoot = entries[0];

            var protectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "server.properties", "permissions.json", "allowlist.json", "whitelist.json"
            };

            foreach (var src in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(sourceRoot, src);
                var dest = Path.Combine(ServerDirectory, relative);
                if (protectedNames.Contains(Path.GetFileName(relative)) && File.Exists(dest)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(src, dest, true);
            }

            File.WriteAllText(ServerVersionFile, link.Version + Environment.NewLine + link.Url);
            return ServerDirectory;
        }
        finally
        {
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            try { if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true); } catch { }
        }
    }

    public static bool StartServer(out string message)
    {
        if (!File.Exists(ServerExePath))
        {
            message = "还没有下载基岩版服务端，请先点击下载。";
            return false;
        }
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe")
            {
                WorkingDirectory = ServerDirectory,
                UseShellExecute = true,
                Arguments = "/k bedrock_server.exe"
            });
            message = "已打开服务端控制台。首次启动会生成 server.properties 与世界目录；关闭窗口即可停止服务。";
            return true;
        }
        catch (Exception ex)
        {
            message = "启动服务端失败：" + ex.Message;
            ModBase.Log(ex, "[Bedrock] 启动服务端失败", ModBase.LogLevel.Debug);
            return false;
        }
    }

    public static void OpenServerFolder()
    {
        Directory.CreateDirectory(ServerDirectory);
        ModBase.OpenExplorer(ServerDirectory);
    }
}
