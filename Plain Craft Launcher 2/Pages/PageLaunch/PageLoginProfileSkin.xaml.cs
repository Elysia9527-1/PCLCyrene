using System.Windows;
using System.Windows.Input;
using PCL.Core.App.Localization;
using PCL.Core.Minecraft.Profile;
using PCL.Core.Minecraft.Profile.Models;

namespace PCL;

public partial class PageLoginProfileSkin
{
    public PageLoginProfileSkin()
    {
        InitializeComponent();
        Loaded += (_, _) => Reload();
        // Handles
        PanData.MouseEnter += ShowPanel;
        PanData.MouseLeave += HidePanel;
        BtnSkin.Click += BtnSkin_Click;
        BtnEdit.Click += BtnEdit_Click;
        BtnSelect.Click += ChangeProfile;
        // 小人也能点：点一下开皮肤菜单
        Skin.Click += (_, _) => OpenSkinMenu();
        Skin.SkinLoaded += (_, _) => Skin3D.SetSkin(Skin.SkinSource);
        Skin3D.Click += (_, _) => OpenSkinMenu();
        MySkin3D.ActiveCapeChanged += alias =>
            Dispatcher.BeginInvoke(new Action(() => Skin3D.SetCape(alias)));
    }

    private bool _skin3D;

    // 2D / 3D 皮肤展示切换
    private void BtnSkinViewChip_Click(object sender, MouseButtonEventArgs e)
    {
        _skin3D = !_skin3D;
        Skin.Visibility = _skin3D ? Visibility.Collapsed : Visibility.Visible;
        Skin3D.Visibility = _skin3D ? Visibility.Visible : Visibility.Collapsed;
        PanSkin3DBar.Visibility = _skin3D ? Visibility.Visible : Visibility.Collapsed;
        BtnSkinViewChip.Text = _skin3D ? "2D" : "3D";
        if (_skin3D)
            Skin3D.SetSkin(Skin.SkinSource);
    }

    // 3D 展示台：换姿势
    private void BtnSkinPose_Click(object sender, MouseButtonEventArgs e)
    {
        Skin3D.NextPose();
    }

    // 3D 展示台：外套层开关
    private void BtnSkinOuter3D_Click(object sender, MouseButtonEventArgs e)
    {
        Skin3D.ShowOuter = !Skin3D.ShowOuter;
        BtnSkinOuter3D.Text = Skin3D.ShowOuter ? "外层 · 开" : "外层 · 关";
    }

    // 3D 展示台：披风开关
    private void BtnSkinCape3D_Click(object sender, MouseButtonEventArgs e)
    {
        Skin3D.ShowCape = !Skin3D.ShowCape;
        BtnSkinCape3D.Text = Skin3D.ShowCape ? "披风 · 开" : "披风 · 关";
    }

    /// <summary>
    ///     刷新页面显示的所有信息。
    /// </summary>
    public void Reload()
    {
        ModBase.Log("[Profile] 刷新档案界面");
        Skin.FullBody = true;
        Skin.Clear();
        var profile = ProfileService.Current ?? throw new InvalidOperationException("No profile selected.");
        if (profile.ProfileType == ProfileType.Microsoft)
        {
            BtnEdit.Visibility = Visibility.Visible;
            ModBase.Log("[Profile] 使用正版皮肤加载器");
            Skin.loader = PageLaunchLeft.skinMs;
        }
        else if (profile.ProfileType is ProfileType.Authlib or ProfileType.YggdrasilConnect)
        {
            BtnEdit.Visibility = Visibility.Visible;
            ModBase.Log("[Profile] 使用 Authlib 皮肤加载器");
            Skin.loader = PageLaunchLeft.skinAuth;
        }
        else
        {
            BtnEdit.Visibility = Visibility.Collapsed;
            ModBase.Log("[Profile] 使用离线皮肤加载器");
            Skin.loader = PageLaunchLeft.skinLegacy;
        }

        Skin.loader.Start(isForceRestart: true);
        MySkin3D.SyncActiveCape();
        Skin3D.SetCape(MySkin3D.ActiveCapeAlias);
        TextName.Text = profile.UserName;
        TextType.Text = ProfileUi.GetProfileInfo(profile);
    }

    #region 控制与编辑

    // 显示 / 隐藏控制
    private void ShowPanel(object sender, MouseEventArgs e)
    {
        ModAnimation.AniStart(ModAnimation.AaOpacity(PanButtons, 1d - PanButtons.Opacity, 120),
            "PageLoginProfileSkin Button");
    }

    private void HidePanel(object sender, EventArgs e)
    {
        if (BtnEdit.ContextMenu.IsOpen || BtnSkin.ContextMenu.IsOpen || PanData.IsMouseOver)
            return;
        ModAnimation.AniStart(ModAnimation.AaOpacity(PanButtons, -PanButtons.Opacity, 120),
            "PageLoginProfileSkin Button");
    }

    private void MenuAccountOptions_Closed(object sender, RoutedEventArgs e)
    {
        HidePanel(sender, e);
    }

    // 胶囊按钮：修改皮肤
    private void BtnSkinChip_Click(object sender, MouseButtonEventArgs e)
    {
        OpenSkinMenu();
    }

    // 皮肤菜单挂在隐藏的小图标上，这里把它挪到胶囊下面弹出来
    private void OpenSkinMenu()
    {
        var menu = BtnSkin.ContextMenu;
        if (menu is null) return;
        menu.PlacementTarget = BtnSkinChip;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        menu.VerticalOffset = -6;
        menu.HorizontalOffset = 0;
        menu.IsOpen = true;
        // 卡片贴在右下角，等菜单量出宽度后再整体挪向左侧，免得被窗口边裁掉
        Dispatcher.BeginInvoke(() =>
        {
            if (menu.ActualWidth <= 0) return;
            menu.HorizontalOffset = BtnSkinChip.ActualWidth - menu.ActualWidth;
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    // 胶囊按钮：选择档案
    private void BtnAccountChip_Click(object sender, MouseButtonEventArgs e)
    {
        ChangeProfile(sender, e);
    }

    // 皮肤与披风子菜单
    private void BtnSkin_Click(object sender, EventArgs e)
    {
        BtnSkin.ContextMenu.IsOpen = true;
    }

    // 账号信息子菜单
    private void BtnEdit_Click(object sender, EventArgs e)
    {
        BtnEdit.ContextMenu.IsOpen = true;
    }

    // 修改密码
    private void BtnEditPassword_Click(object sender, RoutedEventArgs e)
    {
        var profile = ProfileService.Current;
        if (profile?.ProfileType == ProfileType.Microsoft)
        {
            ModBase.OpenWebsite("https://account.live.com/password/Change");
        }
        else if ((profile?.ProfileType is ProfileType.Authlib or ProfileType.YggdrasilConnect) &&
                 !string.IsNullOrWhiteSpace(profile.Server))
        {
            var server = profile.Server;
            ModBase.OpenWebsite(server.Replace("/api/yggdrasil/authserver" + (server.EndsWithF("/") ? "/" : ""),
                "/user/profile"));
        }
        else
        {
            HintService.Hint(Lang.Text("Launch.Account.ProfileSkin.PasswordUnsupported"));
        }
    }

    // 修改 ID
    private void BtnEditName_Click(object sender, RoutedEventArgs e)
    {
        ProfileUi.EditProfileId();
    }

    // 选择档案
    private void ChangeProfile(object sender, EventArgs e)
    {
        ProfileService.Select(null);
        ModBase.RunInUi(() =>
        {
            ModMain.frmLaunchLeft.RefreshPage(true);
            ModMain.frmLaunchLeft.BtnLaunch.IsEnabled = false;
        });
    }

    // 修改皮肤
    private void Skin_Click(object sender, RoutedEventArgs e)
    {
        var profile = ProfileService.Current;
        if (profile?.ProfileType == ProfileType.Microsoft)
            ProfileUi.ChangeSkinMs();
        else if ((profile?.ProfileType is ProfileType.Authlib or ProfileType.YggdrasilConnect) &&
                 !string.IsNullOrWhiteSpace(profile.Server))
            ModBase.OpenWebsite(profile.Server.BeforeFirst("api/yggdrasil/authserver") +
                                "user/closet");
        else
                HintService.Hint(Lang.Text("Launch.Account.ProfileSkin.SkinUnsupported"));
    }

    // 保存皮肤
    private void BtnSkinSave_Click(object sender, RoutedEventArgs e)
    {
        Skin.BtnSkinSave_Click(sender, e);
    }

    // 刷新皮肤
    private void BtnSkinRefresh_Click(object sender, RoutedEventArgs e)
    {
        Skin.RefreshClick(sender, e);
    }

    // 修改披风
    private void BtnSkinCape_Click(object sender, RoutedEventArgs e)
    {
        var profile = ProfileService.Current;
        if (profile?.ProfileType == ProfileType.Microsoft)
            Skin.BtnSkinCape_Click(sender, e);
        else if ((profile?.ProfileType is ProfileType.Authlib or ProfileType.YggdrasilConnect) &&
                 !string.IsNullOrWhiteSpace(profile.Server))
            ModBase.OpenWebsite(profile.Server.BeforeFirst("api/yggdrasil/authserver") +
                                "user/closet");
        else
            HintService.Hint(Lang.Text("Launch.Account.ProfileSkin.CapeUnsupported"));
    }

    #endregion
}