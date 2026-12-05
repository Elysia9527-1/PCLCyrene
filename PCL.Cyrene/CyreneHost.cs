using System;

namespace PCL.Cyrene;

/// <summary>
/// 定制模块与启动器主程序之间的唯一通道。
/// 模块本身不认识 PCL 的窗口，只往这里丢请求，由主程序接住。
/// </summary>
public static class CyreneHost
{
    /// <summary>弹一个提示框：(正文, 标题, 确认后动作)。主程序启动时注入。</summary>
    public static Action<string, string, Action?>? ShowMessage { get; set; }

    /// <summary>弹一条小提示：(正文)。</summary>
    public static Action<string>? ShowToast { get; set; }

    /// <summary>启动时那句问候 + 今日一句，交给首页 Hero 显示，不弹提示框。</summary>
    public static string? Greeting { get; set; }

    /// <summary>安装一个 .mrpack：(文件路径)。</summary>
    public static Action<string>? InstallModpack { get; set; }

    /// <summary>退出启动器（更新完要重启时用）。</summary>
    public static Action? ExitApplication { get; set; }

    /// <summary>打开崩溃诊断窗口。</summary>
    public static Action? ShowCrash { get; set; }
}
