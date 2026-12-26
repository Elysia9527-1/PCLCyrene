using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PCL.Network;

namespace PCL.Cyrene;

/// <summary>V1.23 真实系统托盘图标与右键菜单（纯 Win32，不引入 WinForms）。</summary>
public static class TrayService
{
    private const int WM_APP = 0x8000;
    public const int CallbackMessage = WM_APP + 0x23;
    private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    private const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;
    private const int WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205;
    private const uint MF_STRING = 0, MF_SEPARATOR = 0x800, TPM_RETURNCMD = 0x0100, TPM_RIGHTBUTTON = 0x0002;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize; public IntPtr hWnd; public uint uID; public uint uFlags;
        public uint uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState; public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X; public int Y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint msg, ref NOTIFYICONDATA data);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string file, int index, out IntPtr large, out IntPtr small, uint count);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(IntPtr hMenu, uint flags, UIntPtr id, string text);
    [DllImport("user32.dll")] private static extern int TrackPopupMenu(IntPtr hMenu, uint flags, int x, int y, int reserved, IntPtr hWnd, IntPtr rect);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr hMenu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static IntPtr _hwnd, _icon;
    private static bool _visible;

    public static bool Visible => _visible;

    public static void Attach(Window window)
    {
        try
        {
            _hwnd = new WindowInteropHelper(window).Handle;
            var exe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "";
            ExtractIconExW(exe, 0, out _, out _icon, 1);
            if (_icon == IntPtr.Zero) _icon = ExtractIconExW("shell32.dll", 0, out _, out var s, 1) != 0 ? s : IntPtr.Zero;
        }
        catch { }
    }

    public static void SetVisible(bool show)
    {
        if (_hwnd == IntPtr.Zero) return;
        try
        {
            if (show == _visible) return;
            var data = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA)), hWnd = _hwnd, uID = 0xCC10,
                uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP, uCallbackMessage = CallbackMessage, hIcon = _icon,
                szTip = "PCL 昔涟版 · 点击显示主窗口"
            };
            if (Shell_NotifyIconW(show ? NIM_ADD : NIM_DELETE, ref data)) _visible = show;
        }
        catch { }
    }

    public static bool HandleMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != CallbackMessage) return false;
        int ev = lParam.ToInt32() & 0xFFFF;
        if (ev == WM_LBUTTONUP || ev == WM_LBUTTONDBLCLK) ShowMain();
        else if (ev == WM_RBUTTONUP) ShowMenu();
        return true;
    }

    private static void ShowMain()
    {
        try
        {
            var main = Application.Current?.MainWindow;
            if (main is null) return;
            main.Show();
            if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
            main.Activate();
        }
        catch { }
    }

    private static void ShowMenu()
    {
        if (_hwnd == IntPtr.Zero) return;
        IntPtr menu = CreatePopupMenu();
        try
        {
            AppendMenuW(menu, MF_STRING, (UIntPtr)1, "启动游戏");
            AppendMenuW(menu, MF_STRING, (UIntPtr)2, "显示主窗口");
            AppendMenuW(menu, MF_STRING, (UIntPtr)3, ModNet.DownloadPaused ? "继续下载" : "暂停下载");
            AppendMenuW(menu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenuW(menu, MF_STRING, (UIntPtr)4, "退出 CCL");
            GetCursorPos(out var p);
            SetForegroundWindow(_hwnd);
            int cmd = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, p.X, p.Y, 0, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, 0, IntPtr.Zero, IntPtr.Zero);
            switch (cmd)
            {
                case 1: HubServices.LaunchSelected(); break;
                case 2: ShowMain(); break;
                case 3: ModNet.DownloadPaused = !ModNet.DownloadPaused; break;
                case 4: Application.Current?.Shutdown(); break;
            }
        }
        catch { }
        finally { DestroyMenu(menu); }
    }
}
