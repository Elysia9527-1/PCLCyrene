using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PCL.Cyrene;

public sealed class VersionSnapshot
{
    public string Id { get; set; } = "";
    public string Version { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string Reason { get; set; } = "更新前自动备份";
    public string ZipPath { get; set; } = "";
    public string ExeName { get; set; } = "";
    public long SizeBytes { get; set; }
    public int FileCount { get; set; }
    public bool IncludesFrp { get; set; }
}

/// <summary>
/// 启动器运行文件的本地保险箱。只收集程序、依赖、运行时与 Frp，不碰 PCL 配置、实例和存档。
/// </summary>
public static class VersionVault
{
    public const int KeepCount = 3;
    public static string VaultDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CyreneCraftLauncher", "version-vault");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static List<VersionSnapshot> List(string? vaultDir = null)
    {
        var root = vaultDir ?? VaultDir;
        var result = new List<VersionSnapshot>();
        if (!Directory.Exists(root)) return result;
        foreach (var metaPath in Directory.EnumerateFiles(root, "*.json"))
        {
            try
            {
                var item = JsonSerializer.Deserialize<VersionSnapshot>(File.ReadAllText(metaPath));
                if (item == null || string.IsNullOrWhiteSpace(item.Id)) continue;
                if (string.IsNullOrWhiteSpace(item.ZipPath))
                    item.ZipPath = Path.Combine(root, item.Id + ".zip");
                // 元数据来自本机，但路径仍限制在保险箱里，避免被改写成任意文件。
                var expected = Path.Combine(root, item.Id + ".zip");
                if (!string.Equals(Path.GetFullPath(item.ZipPath), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase))
                    item.ZipPath = expected;
                if (File.Exists(item.ZipPath)) result.Add(item);
            }
            catch { /* 单个损坏的元数据不影响其他快照。 */ }
        }
        return result.OrderByDescending(x => x.CreatedAt).ToList();
    }

    public static VersionSnapshot CreateSnapshot(string version, string reason = "更新前自动备份",
        string? appDir = null, string? vaultDir = null, bool prune = true)
    {
        var root = Path.GetFullPath(appDir ?? AppDomain.CurrentDomain.BaseDirectory);
        var vault = vaultDir ?? VaultDir;
        Directory.CreateDirectory(vault);
        var files = CollectRuntimeFiles(root);
        if (files.Count == 0) throw new InvalidDataException("当前目录没有可备份的启动器运行文件。");
        var exeName = Path.GetFileName(Environment.ProcessPath ?? "");
        if (string.IsNullOrWhiteSpace(exeName) || !files.Any(x => string.Equals(Path.GetFileName(x), exeName, StringComparison.OrdinalIgnoreCase)))
            exeName = files.Where(x => string.Equals(Path.GetExtension(x), ".exe", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileName).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "";
        if (string.IsNullOrWhiteSpace(exeName)) throw new InvalidDataException("备份里找不到启动器 exe，已取消快照。");

        var id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
        var tempZip = Path.Combine(vault, id + ".tmp");
        var zipPath = Path.Combine(vault, id + ".zip");
        var metaPath = Path.Combine(vault, id + ".json");
        try
        {
            using (var stream = new FileStream(tempZip, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var file in files)
                {
                    var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    zip.CreateEntryFromFile(file, relative, CompressionLevel.Optimal);
                }
            }
            File.Move(tempZip, zipPath);
            var snapshot = new VersionSnapshot
            {
                Id = id, Version = string.IsNullOrWhiteSpace(version) ? "未知版本" : version,
                CreatedAt = DateTime.Now, Reason = reason, ZipPath = zipPath, ExeName = exeName,
                SizeBytes = new FileInfo(zipPath).Length, FileCount = files.Count,
                IncludesFrp = files.Any(x => x.Contains($"{Path.DirectorySeparatorChar}Frp{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            };
            File.WriteAllText(metaPath, JsonSerializer.Serialize(snapshot, JsonOptions), new UTF8Encoding(true));
            if (prune) Prune(vault);
            return snapshot;
        }
        catch
        {
            try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            try { if (File.Exists(metaPath)) File.Delete(metaPath); } catch { }
            throw;
        }
    }

    private static List<string> CollectRuntimeFiles(string root)
    {
        var files = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(file);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase))
                files.Add(file);
        }
        foreach (var dir in Directory.EnumerateDirectories(root, "*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(dir);
            if (!name.Equals("runtimes", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("Frp", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) files.Add(file);
        }
        return files.ToList();
    }

    public static void Prune(string? vaultDir = null, IReadOnlyCollection<string>? preserveIds = null)
    {
        var all = List(vaultDir);
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (preserveIds != null)
            foreach (var item in all.Where(x => preserveIds.Contains(x.Id, StringComparer.OrdinalIgnoreCase)))
                keep.Add(item.Id);
        foreach (var item in all)
        {
            if (keep.Count >= KeepCount) break;
            keep.Add(item.Id);
        }
        foreach (var old in all.Where(x => !keep.Contains(x.Id)))
        {
            try { if (File.Exists(old.ZipPath)) File.Delete(old.ZipPath); } catch { }
            try
            {
                var meta = Path.Combine(Path.GetDirectoryName(old.ZipPath)!, old.Id + ".json");
                if (File.Exists(meta)) File.Delete(meta);
            }
            catch { }
        }
    }

    public static void StartRollback(VersionSnapshot snapshot)
    {
        if (!File.Exists(snapshot.ZipPath)) throw new FileNotFoundException("这份快照的压缩包已经不在了。", snapshot.ZipPath);
        var appDir = AppDomain.CurrentDomain.BaseDirectory;
        // 回滚前再留一份当前版本，目标快照异常时脚本可以原样恢复。
        var safety = CreateSnapshot(ChangeLog.CurrentVersion, "回滚前自动保护", prune: false);
        var script = Path.Combine(VaultDir, "rollback-" + Guid.NewGuid().ToString("N")[..8] + ".ps1");
        File.WriteAllText(script, BuildRestoreScript(snapshot.ZipPath, appDir, snapshot.ExeName,
            Environment.ProcessId, safety.ZipPath, safety.ExeName), new UTF8Encoding(true));
        Prune(VaultDir, new[] { snapshot.Id, safety.Id });
        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
        CyreneHost.ExitApplication?.Invoke();
    }

    internal static string BuildRestoreScript(string zipPath, string appDir, string exeName,
        int waitPid, string? fallbackZip = null, string? fallbackExe = null)
    {
        static string Q(string value) => "'" + value.Replace("'", "''") + "'";
        var log = Path.Combine(VaultDir, "rollback-last.log");
        var fallback = string.IsNullOrWhiteSpace(fallbackZip) ? "$null" : Q(fallbackZip);
        return $@"$ErrorActionPreference = 'Stop'
$app = {Q(appDir)}
$zip = {Q(zipPath)}
$exe = {Q(exeName)}
$fallbackZip = {fallback}
$fallbackExe = {Q(fallbackExe ?? exeName)}
$log = {Q(log)}
$stage = Join-Path $env:TEMP ('cyrene-rollback-' + [guid]::NewGuid().ToString('N'))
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
function Restore-RuntimeFiles([string]$source) {{
    Clear-RuntimeFiles
    Copy-Item -Path (Join-Path $source '*') -Destination $app -Recurse -Force
}}
$installStarted = $false
try {{
    Write-Log '等待启动器退出'
    Wait-Process -Id {waitPid} -Timeout 90 -ErrorAction SilentlyContinue
    if (Get-Process -Id {waitPid} -ErrorAction SilentlyContinue) {{ throw '启动器尚未退出，已取消回滚，运行文件没有改动' }}
    Start-Sleep -Milliseconds 800
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Expand-Archive -LiteralPath $zip -DestinationPath $stage -Force
    $sourceExe = Join-Path $stage $exe
    if (-not (Test-Path -LiteralPath $sourceExe -PathType Leaf)) {{ throw '快照中缺少启动器 exe' }}
    $installStarted = $true
    Restore-RuntimeFiles $stage
    $targetExe = Join-Path $app $exe
    if (-not (Test-Path -LiteralPath $targetExe -PathType Leaf)) {{ throw '回滚后启动器 exe 不存在' }}
    if ((Get-FileHash -LiteralPath $sourceExe -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $targetExe -Algorithm SHA256).Hash) {{ throw '回滚后的 exe 校验不一致' }}
    Write-Log '回滚成功，重新启动'
    Start-Process -FilePath $targetExe -WorkingDirectory $app
}}
catch {{
    Write-Log ('回滚失败：' + $_.Exception.Message)
    try {{
        if ($installStarted -and $fallbackZip -and (Test-Path -LiteralPath $fallbackZip)) {{
            $recover = Join-Path $env:TEMP ('cyrene-recover-' + [guid]::NewGuid().ToString('N'))
            New-Item -ItemType Directory -Path $recover -Force | Out-Null
            Expand-Archive -LiteralPath $fallbackZip -DestinationPath $recover -Force
            Restore-RuntimeFiles $recover
            $oldExe = Join-Path $app $fallbackExe
            if (Test-Path -LiteralPath $oldExe -PathType Leaf) {{ Start-Process -FilePath $oldExe -WorkingDirectory $app }}
            Remove-Item -LiteralPath $recover -Recurse -Force -ErrorAction SilentlyContinue
            Write-Log '已恢复回滚前版本'
            Add-Type -AssemblyName PresentationFramework
            [System.Windows.MessageBox]::Show('这次回滚没有完成，已经恢复回滚前版本。详细原因写在 version-vault\rollback-last.log。','昔涟 · 回滚保险箱') | Out-Null
        }}
    }} catch {{ Write-Log ('恢复原版本也失败：' + $_.Exception.Message) }}
}}
finally {{ Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }}
";
    }

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
