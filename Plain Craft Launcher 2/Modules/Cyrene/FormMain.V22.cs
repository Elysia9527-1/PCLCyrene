using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PCL;

public partial class FormMain
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0xCC01;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private HwndSource? _v22Source;
    private bool _v22Hotkey;
    private DispatcherTimer? _v22TrayTimer;
    private DispatcherTimer? _v22Prewarm;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public void InitV22Desktop()
    {
        try
        {
            var helper = new WindowInteropHelper(this);
            _v22Source = HwndSource.FromHwnd(helper.Handle);
            _v22Source?.AddHook(V22WndProc);
            SetCyreneHotkey(PCL.Cyrene.HubServices.State.HotKeyEnabled);
            PCL.Cyrene.TrayService.Attach(this);
            PCL.Cyrene.TrayService.SetVisible(PCL.Cyrene.HubServices.State.TrayEnabled);
            _v22TrayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _v22TrayTimer.Tick += (_, _) => PCL.Cyrene.TrayService.SetVisible(PCL.Cyrene.HubServices.State.TrayEnabled);
            _v22TrayTimer.Start();
            _v22Prewarm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2200) };
            _v22Prewarm.Tick += (_, _) => { _v22Prewarm?.Stop(); System.Threading.Tasks.Task.Run(() => { try { PCL.Cyrene.HubServices.Instances(); } catch { } }); };
            _v22Prewarm.Start();
            StartHeroBreathing();
            Closed += (_, _) =>
            {
                if (_v22Hotkey) UnregisterHotKey(helper.Handle, HotkeyId);
                _v22TrayTimer?.Stop();
                PCL.Cyrene.TrayService.SetVisible(false);
                _v22Source?.RemoveHook(V22WndProc);
            };
        }
        catch { }
    }

    public bool SetCyreneHotkey(bool enable)
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return false;
            if (_v22Hotkey)
            {
                UnregisterHotKey(handle, HotkeyId);
                _v22Hotkey = false;
            }
            if (!enable) return true;
            _v22Hotkey = RegisterHotKey(handle, HotkeyId, MOD_CONTROL | MOD_ALT, 0x4C);
            return _v22Hotkey;
        }
        catch { return false; }
    }

    private IntPtr V22WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (PCL.Cyrene.TrayService.HandleMessage(msg, wParam, lParam)) { handled = true; return IntPtr.Zero; }
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            if (IsVisible && IsActive)
            {
                WindowState = WindowState.Minimized;
            }
            else
            {
                Show();
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Activate();
                Topmost = true;
                Topmost = false;
            }
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void StartHeroBreathing()
    {
        if (PCL.Cyrene.HubServices.State.ReduceMotion) return;
        try
        {
            if (ModMain.frmLaunchRight?.PanHero is null) return;
            var anim = new DoubleAnimation(0.9, 1.0, TimeSpan.FromSeconds(4.2))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever
            };
            ModMain.frmLaunchRight.PanHero.BeginAnimation(UIElement.OpacityProperty, anim);
        }
        catch { }
    }
}
