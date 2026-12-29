using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PCL.Network;

namespace PCL;

/// <summary>
/// 启动坞迷你模式：细长胶囊，挂在屏幕角落。
/// </summary>
public partial class WindowDock : Window
{
    public event EventHandler? ExpandRequested;
    public event EventHandler? LaunchRequested;
    public event EventHandler? SwitchInstanceRequested;

    private readonly DispatcherTimer _timer;
    private bool _dragging;
    private bool _breathing;
    private Point _dragStart;
    private Point _winStart;

    public WindowDock()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => RefreshState();
        Loaded += (_, _) =>
        {
            RefreshState();
            _timer.Start();
            Topmost = PCL.Cyrene.HubServices.State.DockTopmost;
            DockCard.Opacity = PCL.Cyrene.HubServices.State.DockOpacity;
            PlaySpring();
            Activate();
        };
        Closed += (_, _) => _timer.Stop();
        DockCard.MouseWheel += (_, e) =>
        {
            double v = Math.Clamp((PCL.Cyrene.HubServices.State.DockOpacity) + (e.Delta > 0 ? 0.04 : -0.04), 0.35, 1.0);
            PCL.Cyrene.HubServices.State.DockOpacity = Math.Round(v, 2);
            DockCard.Opacity = PCL.Cyrene.HubServices.State.DockOpacity;
            PCL.Cyrene.HubServices.SaveState();
            e.Handled = true;
        };
        DockCard.MouseRightButtonUp += (_, e) =>
        {
            var menu = new System.Windows.Controls.ContextMenu();
            var top = new System.Windows.Controls.MenuItem { Header = PCL.Cyrene.HubServices.State.DockTopmost ? "取消置顶" : "置顶显示" };
            top.Click += (_, _) => { PCL.Cyrene.HubServices.State.DockTopmost = !PCL.Cyrene.HubServices.State.DockTopmost; Topmost = PCL.Cyrene.HubServices.State.DockTopmost; PCL.Cyrene.HubServices.SaveState(); };
            var expand = new System.Windows.Controls.MenuItem { Header = "展开主窗口" };
            expand.Click += (_, _) => ExpandRequested?.Invoke(this, EventArgs.Empty);
            var hide = new System.Windows.Controls.MenuItem { Header = "收起启动坞" };
            hide.Click += (_, _) => ExpandRequested?.Invoke(this, EventArgs.Empty);
            menu.Items.Add(expand);
            menu.Items.Add(top);
            menu.Items.Add(hide);
            menu.PlacementTarget = DockCard;
            menu.IsOpen = true;
            e.Handled = true;
        };
        PCL.Cyrene.WindowCyreneHub.DockOpacityChanged += v => Dispatcher.BeginInvoke(new Action(() => DockCard.Opacity = v));
    }

    public void RefreshState()
    {
        var loading = ModLaunch.mcLaunchLoader.State == ModBase.LoadState.Loading;
        BtnDockLaunch.IsEnabled = !loading;
        BtnDockLaunch.Text = loading ? "启动中…" : "启动游戏";

        LabDockInstance.Text = ModInstanceList.McMcInstanceSelected?.Name ?? "未选择实例";

        var tasks = ModLoader.loaderTaskbar.Count(l => l.show &&
                                                       (l.State == ModBase.LoadState.Loading ||
                                                        l.State == ModBase.LoadState.Waiting));
        var hasTasks = tasks > 0;
        var paused = ModNet.DownloadPaused;
        long speed = (long)ModNet.NetManager.Speed;

        if (paused)
            LabDockState.Text = "已暂停下载";
        else if (hasTasks)
            LabDockState.Text = $"正在下载 {ModBase.GetString(speed)}/s · {tasks} 个任务";
        else
            LabDockState.Text = "空闲";

        BtnDockPause.IsEnabled = hasTasks || paused;
        BtnDockPause.SvgIcon = paused ? "lucide/play" : "lucide/pause";
        BtnDockPause.ToolTip = paused ? "继续下载" : "暂停下载";
        SetBreathing(hasTasks && !paused);
    }

    private void BtnDockLaunch_Click(object sender, MouseButtonEventArgs e)
    {
        ExpandRequested?.Invoke(this, EventArgs.Empty);
        LaunchRequested?.Invoke(this, EventArgs.Empty);
    }

    private void BtnDockPause_Click(object sender, EventArgs e)
    {
        if (!ModNet.HasDownloadingTask() && !ModNet.DownloadPaused)
            return;
        ModNet.DownloadPaused = !ModNet.DownloadPaused;
        RefreshState();
    }

    private void BtnDockSwitch_Click(object sender, EventArgs e)
    {
        ExpandRequested?.Invoke(this, EventArgs.Empty);
        SwitchInstanceRequested?.Invoke(this, EventArgs.Empty);
    }

    private void BtnDockExpand_Click(object sender, EventArgs e)
    {
        ExpandRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Dock_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ExpandRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is MyButton || source is MyIconButton)
                return true;
            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void DockCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject))
            return;

        if (e.ClickCount >= 2)
        {
            ExpandRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
            return;
        _dragging = true;
        _dragStart = PointToScreen(e.GetPosition(this));
        _winStart = new Point(Left, Top);
        DockCard.CaptureMouse();
        e.Handled = true;
    }

    private void DockCard_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
            return;
        var cur = PointToScreen(e.GetPosition(this));
        Left = _winStart.X + (cur.X - _dragStart.X);
        Top = _winStart.Y + (cur.Y - _dragStart.Y);
    }


    private void SetBreathing(bool on)
    {
        if (on == _breathing) return;
        _breathing = on;
        if (on && PCL.Cyrene.HubServices.State.DockBreath && !PCL.Cyrene.HubServices.State.ReduceMotion)
        {
            LabDockState.BeginAnimation(OpacityProperty, new DoubleAnimation(0.45, 1, TimeSpan.FromSeconds(0.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }
        else LabDockState.BeginAnimation(OpacityProperty, null);
    }

    private void PlaySpring()
    {
        if (PCL.Cyrene.HubServices.State.ReduceMotion) return;
        var scale = new ScaleTransform(0.92, 0.92);
        DockCard.RenderTransformOrigin = new Point(0.5, 0.5);
        DockCard.RenderTransform = scale;
        var ease = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1, TimeSpan.FromMilliseconds(520)) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1, TimeSpan.FromMilliseconds(520)) { EasingFunction = ease });
    }

    private void SnapToEdge()
    {
        var st = PCL.Cyrene.HubServices.State;
        if (!st.DockSnap) return;
        var wa = SystemParameters.WorkArea;
        double left = Left;
        if (Math.Abs(left - wa.Left) < 26) left = wa.Left;
        else if (Math.Abs(left + Width - wa.Right) < 26) left = wa.Right - Width;
        if (Math.Abs(left - Left) > 0.5)
            BeginAnimation(LeftProperty, new DoubleAnimation(Left, left, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void DockCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
            return;
        _dragging = false;
        DockCard.ReleaseMouseCapture();
        SnapToEdge();
        e.Handled = true;
    }
}