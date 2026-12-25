using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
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
            Activate();
        };
        Closed += (_, _) => _timer.Stop();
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

    private void DockCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
            return;
        _dragging = false;
        DockCard.ReleaseMouseCapture();
        e.Handled = true;
    }
}