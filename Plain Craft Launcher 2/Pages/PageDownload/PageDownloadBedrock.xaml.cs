using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.IO.Compression;
using Microsoft.Win32;
using PCL.Cyrene;

namespace PCL;

public partial class PageDownloadBedrock : MyPageRight
{
    private ModBedrock.ServerLink? _releaseLink;
    private ModBedrock.ServerLink? _previewLink;
    private CancellationTokenSource? _downloadCts;
    private CancellationTokenSource? _wingetCts;
    private CancellationTokenSource? _clientCts;
    private double _downloadPercent;
    private double _clientPercent;
    private bool _refreshing;
    private bool _versionsLoading;
    private bool _clientBusy;
    private List<ModBedrock.BedrockVersion> _allVersions = new();
    private ModBedrock.BedrockVersion? _clientVersion;

    public PageDownloadBedrock()
    {
        InitializeComponent();
        TxtVersionSearch.TextChanged += (_, _) => RebuildVersionList();
        Loaded += async (_, _) => await RefreshAllAsync();
        Unloaded += (_, _) =>
        {
            try { _downloadCts?.Cancel(); } catch { }
            try { _wingetCts?.Cancel(); } catch { }
            try { _clientCts?.Cancel(); } catch { }
        };
    }

    private async Task RefreshAllAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            await RefreshVersionsAsync();
            await RefreshServerLinksAsync();
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 刷新基岩版信息失败", ModBase.LogLevel.Feedback);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task RefreshVersionsAsync(bool force = false)
    {
        if (_versionsLoading) return;
        _versionsLoading = true;
        LabVersionCount.Text = "正在读取基岩版版本列表…";
        try
        {
            _allVersions = await ModBedrock.LoadVersionListAsync(force);
            RebuildVersionList();
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 读取版本列表失败", ModBase.LogLevel.Debug);
            LabVersionCount.Text = "读取版本列表失败：" + ex.Message;
        }
        finally
        {
            _versionsLoading = false;
        }
    }

    private void ComboType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RebuildVersionList();
    }

    private void RebuildVersionList()
    {
        if (PanVersions is null || _allVersions.Count == 0) return;
        var search = (TxtVersionSearch.Text ?? string.Empty).Trim().ToLowerInvariant();
        var typeIndex = ComboType.SelectedIndex;
        var filtered = _allVersions.Where(v =>
        {
            if (typeIndex == 1 && v.Type != 0) return false;
            if (typeIndex == 2 && v.Type != 2) return false;
            if (search.Length == 0) return true;
            return v.Name.ToLowerInvariant().Contains(search) || v.TypeName.Contains(search);
        }).ToList();

        PanVersions.Children.Clear();
        LabVersionCount.Text = $"版本库共 {_allVersions.Count} 个版本 · 当前匹配 {filtered.Count} 个 · 点击版本行开始下载";
        if (filtered.Count == 0)
        {
            PanVersions.Children.Add(new TextBlock
            {
                Text = "没有找到符合条件的版本。",
                Margin = new Thickness(4, 4, 0, 8),
                Opacity = 0.7
            });
            return;
        }

        var latest = new List<ModBedrock.BedrockVersion>();
        var latestRelease = filtered.FirstOrDefault(v => v.Type == 0);
        var latestPreview = filtered.FirstOrDefault(v => v.Type == 2);
        if (latestRelease is not null) latest.Add(latestRelease);
        if (latestPreview is not null) latest.Add(latestPreview);
        if (latest.Count > 0)
            PanVersions.Children.Add(BuildVersionCard("最新版本", latest));

        var releases = filtered.Where(v => v.Type == 0).ToList();
        var previews = filtered.Where(v => v.Type == 2).ToList();
        if (releases.Count > 0)
            PanVersions.Children.Add(BuildVersionCard($"正式版 ({releases.Count})", releases, collapsed: true));
        if (previews.Count > 0)
            PanVersions.Children.Add(BuildVersionCard($"预览版 ({previews.Count})", previews, collapsed: true));
    }

    private MyCard BuildVersionCard(string title, List<ModBedrock.BedrockVersion> items, bool collapsed = false)
    {
        var card = new MyCard { Title = title, Margin = new Thickness(0d, 0d, 0d, 15d) };
        var stack = new StackPanel
        {
            Margin = new Thickness(20d, MyCard.SwapedHeight, 18d, 0d),
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = new TranslateTransform(0d, 0d),
            Tag = items
        };
        void PutMethod(StackPanel panel)
        {
            if (panel.Tag is not IEnumerable<ModBedrock.BedrockVersion> versions) return;
            foreach (var version in versions)
                panel.Children.Add(CreateVersionRow(version));
        }
        if (collapsed)
        {
            card.Children.Add(stack);
            card.SwapControl = stack;
            card.InstallMethod = PutMethod;
            card.IsSwapped = true;
        }
        else
        {
            MyCard.StackInstall(ref stack, PutMethod);
            card.Children.Add(stack);
        }
        return card;
    }

    private MyListItem CreateVersionRow(ModBedrock.BedrockVersion version)
    {
        var item = new MyListItem
        {
            Title = version.Name,
            Info = $"构建 {version.Uuid.Substring(0, Math.Min(8, version.Uuid.Length))}",
            Height = 42d,
            Tag = version,
            Type = MyListItem.CheckType.Clickable,
            Logo = version.IsPreview
                ? "pack://application:,,,/images/Blocks/CommandBlock.png"
                : "pack://application:,,,/images/Blocks/RedstoneBlock.png",
            Tags = new List<string> { "基岩版", version.TypeName }
        };
        item.Click += (s, e) => { DownloadClientAsync(version); };
        item.ContentHandler = (sender, _) =>
        {
            var btnDownload = new MyIconButton { LogoScale = 1.1d, SvgIcon = "lucide/download" };
            btnDownload.ToolTip = "下载此版本";
            ToolTipService.SetPlacement(btnDownload, PlacementMode.Center);
            ToolTipService.SetVerticalOffset(btnDownload, 30d);
            ToolTipService.SetHorizontalOffset(btnDownload, 2d);
            btnDownload.Click += (s, e) => { DownloadClientAsync(version); };
            sender.Buttons = new[] { btnDownload };
        };
        return item;
    }

    private void SetClientDownloading(bool busy)
    {
        _clientBusy = busy;
        BtnCancelClient.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        PanVersions.IsEnabled = !busy;
        TxtVersionSearch.IsEnabled = !busy;
        ComboType.IsEnabled = !busy;
    }

    private async Task DownloadClientAsync(ModBedrock.BedrockVersion version)
    {
        if (_clientBusy)
        {
            ModMain.MyMsgBox("已经有一个基岩版安装包在下载或安装中，请等待完成或先取消。", "Minecraft 基岩版");
            return;
        }
        _clientCts = new CancellationTokenSource();
        var cts = _clientCts;
        _clientVersion = version;
        _clientPercent = 0;
        UpdateClientBar();
        SetClientDownloading(true);
        LabClientStatus.Text = $"正在解析 {version.Name} 的微软更新下载地址…";
        try
        {
            var info = await ModBedrock.ResolvePackageDownloadAsync(version, cts.Token);
            if (info.Size > 0)
                LabClientStatus.Text = $"开始下载 {version.Name}（{info.Size / 1048576d:F1} MB）…";
            var progress = new Progress<ModBedrock.DownloadProgress>(p =>
            {
                _clientPercent = p.Percent;
                UpdateClientBar();
                var receivedMb = p.Received / 1048576d;
                LabClientStatus.Text = p.Total > 0
                    ? $"正在下载 {version.Name}：{receivedMb:F1} / {p.Total / 1048576d:F1} MB（{p.Percent:F1}%）"
                    : $"正在下载 {version.Name}：{receivedMb:F1} MB";
            });
            var path = await ModBedrock.DownloadPackageAsync(version, progress, cts.Token, info);
            _clientPercent = 100;
            UpdateClientBar();
            LabClientStatus.Text = $"下载完成：{version.Name} → {path}";
            ModBase.Log($"[Bedrock] 客户端 {version.Name} 已下载到 {path}", ModBase.LogLevel.Hint);

            var sizeMb = info.Size > 0 ? $"{info.Size / 1048576d:F1} MB" : "安装包";
            var result = ModMain.MyMsgBox(
                $"已下载 {version.Name}（{sizeMb}）。\n\n是否立即安装到当前 Windows 账户？\n安装历史版本需要系统已登录微软账号并拥有 Minecraft for Windows；已安装更新版本时可能被系统拒绝。",
                "安装 Minecraft 基岩版", "立即安装", "稍后");
            if (result == 1)
            {
                LabClientStatus.Text = $"正在安装 {version.Name}，请稍候…";
                var install = await ModBedrock.InstallPackageAsync(path, line =>
                {
                    Dispatcher.BeginInvoke(new Action(() => LabClientStatus.Text = "安装中：" + line));
                }, cts.Token);
                if (install.Success)
                {
                    LabClientStatus.Text = $"已安装 {version.Name}。可到「实例选择 → 基岩版」启动。";
                    ModMain.MyMsgBox("安装命令已执行完成。\n请到「实例选择 → 基岩版」查看版本并启动。", "Minecraft 基岩版");
                }
                else
                {
                    LabClientStatus.Text = "安装失败：" + (install.Output.Length > 180 ? install.Output[..180] : install.Output);
                    ModMain.MyMsgBox("安装没有成功：\n" + (install.Output.Length > 500 ? install.Output[..500] : install.Output), "Minecraft 基岩版");
                }
            }
        }
        catch (OperationCanceledException)
        {
            LabClientStatus.Text = "已取消下载。";
            _clientPercent = 0;
            UpdateClientBar();
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 下载客户端安装包失败", ModBase.LogLevel.Debug);
            LabClientStatus.Text = "下载失败：" + ex.Message;
            ModMain.MyMsgBox("下载或安装失败：\n" + ex.Message, "Minecraft 基岩版");
        }
        finally
        {
            cts.Dispose();
            _clientCts = null;
            _clientVersion = null;
            SetClientDownloading(false);
        }
    }

    private async void BtnLocalClient_Click(object sender, MouseButtonEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Minecraft 安装包|*.appx;*.appxbundle;*.msix;*.msixbundle" };
        if (dlg.ShowDialog() != true) return;
        BtnLocalClient.IsEnabled = false;
        LabClientStatus.Text = "正在安装 " + Path.GetFileName(dlg.FileName) + " …";
        try
        {
            var result = await ModBedrock.InstallPackageAsync(dlg.FileName, line => Dispatcher.Invoke(() => LabClientStatus.Text = line));
            LabClientStatus.Text = result.Success ? "安装完成。" : "安装失败：" + result.Output;
            MessageBox.Show(result.Success ? "已经装上了。下次打开实例选择就能看到新的基岩版。" : "安装失败，输出：\n" + result.Output, "基岩版本地安装");
        }
        catch (Exception ex) { LabClientStatus.Text = "安装失败：" + ex.Message; }
        finally { BtnLocalClient.IsEnabled = true; }
    }

    private void BtnImportPack_Click(object sender, MouseButtonEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "基岩版资源包|*.mcpack;*.mcaddon;*.zip", Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        bool preview = !ModBedrock.IsInstalledQuick(false) && ModBedrock.IsInstalledQuick(true);
        string family = preview ? ModBedrock.PreviewFamily : ModBedrock.ReleaseFamily;
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", family, "LocalState", "games", "com.mojang");
        Directory.CreateDirectory(Path.Combine(data, "resource_packs"));
        Directory.CreateDirectory(Path.Combine(data, "behavior_packs"));
        int n = 0;
        foreach (var file in dlg.FileNames)
        {
            try
            {
                using var zip = ZipFile.OpenRead(file);
                bool hasManifest = zip.Entries.Any(z => z.FullName.Replace('\\', '/').EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase));
                string target = hasManifest && contentHasBehavior(zip) ? "behavior_packs" : "resource_packs";
                string name = Path.GetFileNameWithoutExtension(file).Replace(' ', '_');
                string dir = Path.Combine(data, target, name);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                zip.ExtractToDirectory(dir, true);
                n++;
            }
            catch { }
        }
        LabClientStatus.Text = "已导入 " + n + " 个资源包到 " + data;
        MessageBox.Show(Window.GetWindow(this), "已导入 " + n + " 个包。\n数据目录：" + data, "导入完成");
    }

    private static bool contentHasBehavior(ZipArchive zip)
    {
        try
        {
            foreach (var entry in zip.Entries.Where(z => z.FullName.Replace('\\', '/').EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase)))
            {
                using var r = new StreamReader(entry.Open());
                string text = r.ReadToEnd();
                if (text.IndexOf("data", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    text.IndexOf("behavior", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
        }
        catch { }
        return false;
    }

    private void BtnCancelClient_Click(object sender, MouseButtonEventArgs e)
    {
        try { _clientCts?.Cancel(); } catch { }
        LabClientStatus.Text = "正在取消…";
    }

    private void UpdateClientBar()
    {
        if (BarClientTrack.ActualWidth <= 0) return;
        BarClientFill.Width = Math.Max(0d, Math.Min(BarClientTrack.ActualWidth, BarClientTrack.ActualWidth * _clientPercent / 100d));
    }

    private void BarClientTrack_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateClientBar();

    private async Task RefreshServerLinksAsync()
    {
        LabServerReleaseInfo.Text = "正在读取官方链接…";
        LabServerPreviewInfo.Text = "正在读取官方链接…";
        BtnDownloadRelease.IsEnabled = false;
        BtnDownloadPreview.IsEnabled = false;

        try
        {
            var links = await ModBedrock.GetServerLinksAsync();
            _releaseLink = links.FirstOrDefault(link => link.Edition == "正式版");
            _previewLink = links.FirstOrDefault(link => link.Edition == "预览版");

            LabServerReleaseInfo.Text = _releaseLink is null
                ? "未从官方接口找到 Windows 正式版链接"
                : $"最新 {_releaseLink.Version}";
            LabServerPreviewInfo.Text = _previewLink is null
                ? "未从官方接口找到 Windows 预览版链接"
                : $"最新 {_previewLink.Version}";
            BtnDownloadRelease.IsEnabled = _releaseLink is not null && _downloadCts is null;
            BtnDownloadPreview.IsEnabled = _previewLink is not null && _downloadCts is null;
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 获取服务端链接失败", ModBase.LogLevel.Debug);
            LabServerReleaseInfo.Text = "读取官方链接失败，请检查网络或稍后重试";
            LabServerPreviewInfo.Text = "读取官方链接失败，请检查网络或稍后重试";
        }

        LabServerInstalled.Text = ModBedrock.HasServer
            ? (string.IsNullOrWhiteSpace(ModBedrock.GetInstalledServerVersion())
                ? "已安装服务端"
                : $"已安装 BDS · {ModBedrock.GetInstalledServerVersion()}")
            : "未安装服务端";
    }

    private void BtnStore_Click(object sender, MouseButtonEventArgs e) => ModBedrock.OpenStore();
    private void BtnStoreWeb_Click(object sender, MouseButtonEventArgs e) => ModBedrock.OpenStoreWeb();
    private void BtnDownloadPage_Click(object sender, MouseButtonEventArgs e) => ModBedrock.OpenDownloadPage();

    private async void BtnWinget_Click(object sender, MouseButtonEventArgs e)
    {
        if (_wingetCts is not null)
        {
            _wingetCts.Cancel();
            return;
        }

        _wingetCts = new CancellationTokenSource();
        BtnWinget.IsEnabled = false;
        LabWingetStatus.Text = "正在调用 winget（msstore 源）…";
        try
        {
            var ok = await ModBedrock.InstallClientViaWingetAsync(line =>
            {
                Dispatcher.BeginInvoke(new Action(() => LabWingetStatus.Text = line));
            }, _wingetCts.Token);
            if (ok)
                LabWingetStatus.Text = "winget 安装流程已结束。若商店仍在处理，请等待完成后再到「实例选择 → 基岩版」查看。";
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] winget 安装异常", ModBase.LogLevel.Feedback);
            LabWingetStatus.Text = "安装过程中出现异常：" + ex.Message;
        }
        finally
        {
            _wingetCts.Dispose();
            _wingetCts = null;
            BtnWinget.IsEnabled = true;
        }
    }

    private async void BtnRefreshServer_Click(object sender, MouseButtonEventArgs e)
    {
        BtnRefreshServer.IsEnabled = false;
        try
        {
            await RefreshServerLinksAsync();
        }
        finally
        {
            BtnRefreshServer.IsEnabled = true;
        }
    }

    private void BtnDownloadRelease_Click(object sender, MouseButtonEventArgs e) => _ = DownloadServerAsync(_releaseLink);
    private void BtnDownloadPreview_Click(object sender, MouseButtonEventArgs e) => _ = DownloadServerAsync(_previewLink);

    private async Task DownloadServerAsync(ModBedrock.ServerLink? link)
    {
        if (link is null)
        {
            ModMain.MyMsgBox("还没有拿到这个版本的官方下载链接，请点「刷新链接」再试。", "基岩版服务端");
            return;
        }
        if (_downloadCts is not null) return;

        _downloadCts = new CancellationTokenSource();
        var cts = _downloadCts;
        SetDownloading(true);
        _downloadPercent = 0;
        UpdateBar();
        LabDownloadStatus.Text = $"正在连接官方下载：{link.Edition} {link.Version}…";

        var progress = new Progress<ModBedrock.DownloadProgress>(p =>
        {
            _downloadPercent = p.Percent;
            UpdateBar();
            var receivedMb = p.Received / 1048576d;
            if (p.Total > 0)
            {
                var totalMb = p.Total / 1048576d;
                LabDownloadStatus.Text = $"正在下载 {link.Edition} {link.Version}：{receivedMb:F1} / {totalMb:F1} MB（{p.Percent:F1}%）";
            }
            else
            {
                LabDownloadStatus.Text = $"正在下载 {link.Edition} {link.Version}：{receivedMb:F1} MB";
            }
        });

        try
        {
            var dir = await ModBedrock.DownloadServerAsync(link, progress, cts.Token);
            _downloadPercent = 100;
            UpdateBar();
            LabDownloadStatus.Text = $"下载并解压完成：{link.Edition} {link.Version}，目录 {dir}";
            LabServerInstalled.Text = $"已安装 BDS · {link.Version}";
            ModBase.Log($"[Bedrock] BDS {link.Version} 已下载到 {dir}", ModBase.LogLevel.Hint);
        }
        catch (OperationCanceledException)
        {
            LabDownloadStatus.Text = "已取消下载。";
            _downloadPercent = 0;
            UpdateBar();
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Bedrock] 下载服务端失败", ModBase.LogLevel.Feedback);
            LabDownloadStatus.Text = "下载失败：" + ex.Message;
        }
        finally
        {
            cts.Dispose();
            _downloadCts = null;
            SetDownloading(false);
        }
    }

    private void SetDownloading(bool downloading)
    {
        BtnDownloadRelease.IsEnabled = !downloading && _releaseLink is not null;
        BtnDownloadPreview.IsEnabled = !downloading && _previewLink is not null;
        BtnCancelDownload.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnCancelDownload_Click(object sender, MouseButtonEventArgs e)
    {
        try { _downloadCts?.Cancel(); } catch { }
    }

    private void UpdateBar()
    {
        if (BarTrack.ActualWidth <= 0) return;
        BarFill.Width = Math.Max(0d, Math.Min(BarTrack.ActualWidth, BarTrack.ActualWidth * _downloadPercent / 100d));
    }

    private void BarTrack_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateBar();

    private void BtnOpenServer_Click(object sender, MouseButtonEventArgs e)
    {
        ModBedrock.OpenServerFolder();
        LabDownloadStatus.Text = "已打开服务端目录：" + ModBedrock.ServerDirectory;
    }

    private void BtnStartServer_Click(object sender, MouseButtonEventArgs e)
    {
        if (!ModBedrock.StartServer(out var message))
        {
            ModMain.MyMsgBox(message, "基岩版服务端", "下载正式版", "取消");
            return;
        }
        LabDownloadStatus.Text = message;
        ModBase.Log(message, ModBase.LogLevel.Hint);
    }
}