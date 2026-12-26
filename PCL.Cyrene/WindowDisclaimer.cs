using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace PCL.Cyrene;

/// <summary>首次安装后的一次性免责声明确认。</summary>
public static class Disclaimer
{
    private static string MarkerPath => Path.Combine(AppContext.BaseDirectory, "PCL", "disclaimer-accepted.flag");

    public static bool NeedsAcceptance()
    {
        try { return !File.Exists(MarkerPath); } catch { return true; }
    }

    public static void MarkAccepted()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
            File.WriteAllText(MarkerPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        }
        catch
        {
            // 写不进去也不能卡住启动
        }
    }
}

/// <summary>首次打开时的免责声明弹窗：必须停留 5 秒后才能继续。</summary>
public class WindowDisclaimer : Window
{
    private readonly Button _agree;
    private readonly TextBlock _agreeText;
    private readonly TextBlock _hint;
    private readonly DispatcherTimer _timer;
    private int _remaining = 5;
    private bool _unlocked;
    private bool _accepted;

    public WindowDisclaimer()
    {
        Title = "免责声明 · 昔涟";
        Width = 600;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        ShowInTaskbar = false;
        Topmost = true;

        var root = new Border
        {
            Margin = new Thickness(18),
            CornerRadius = new CornerRadius(24),
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFC, 0xFE)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF3, 0xDC, 0xE8)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect
            {
                BlurRadius = 30,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = 0.22,
                Color = Color.FromRgb(0x7A, 0x35, 0x58)
            }
        };
        Content = root;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(112) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Child = grid;

        var header = new Border
        {
            CornerRadius = new CornerRadius(24, 24, 0, 0),
            Background = new LinearGradientBrush(
                Color.FromRgb(0xFF, 0xF2, 0xFA), Color.FromRgb(0xFF, 0xDA, 0xEC),
                new Point(0, 0), new Point(1, 1))
        };
        header.MouseLeftButtonDown += (_, _) =>
        {
            try { DragMove(); } catch { }
        };
        grid.Children.Add(header);

        var head = new StackPanel { Margin = new Thickness(28, 22, 28, 0) };
        header.Child = head;
        head.Children.Add(new TextBlock
        {
            Text = "使用前说明",
            FontSize = 26,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x3A, 0x2D, 0x34))
        });
        head.Children.Add(new TextBlock
        {
            Text = "首次启动 · 请先阅读下面的免责声明",
            FontSize = 13,
            Margin = new Thickness(0, 7, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0x57, 0x8A))
        });

        var body = new StackPanel { Margin = new Thickness(28, 22, 28, 0) };
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        body.Children.Add(new TextBlock
        {
            Text = "免责声明",
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0x57, 0x8A))
        });

        var card = new Border
        {
            Margin = new Thickness(0, 12, 0, 0),
            Padding = new Thickness(18, 16, 18, 16),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xF5, 0xFA)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0xD4, 0xE4)),
            BorderThickness = new Thickness(1)
        };
        body.Children.Add(card);

        var terms = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 15,
            LineHeight = 27,
            Foreground = new SolidColorBrush(Color.FromRgb(0x3A, 0x2D, 0x34)),
            Text = "昔涟的形象和语音等的版权均属于米哈游，PCL 的源码属于龙腾猫跃，可以进行二创，但禁止商用！！！\n\n" +
                   "· 本启动器是基于 PCL 的个人非商业二创版本，与米哈游、龙腾猫跃均无隶属关系。\n" +
                   "· 请勿将本启动器或其内含素材用于任何商业用途；喜欢昔涟请支持《崩坏：星穹铁道》官方作品。"
        };
        card.Child = terms;

        var footer = new StackPanel { Margin = new Thickness(28, 18, 28, 24) };
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);

        _hint = new TextBlock
        {
            Text = "请先阅读以上条款，5 秒后可以继续。",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x8A, 0x92)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10)
        };
        footer.Children.Add(_hint);

        _agreeText = new TextBlock
        {
            Text = "我已阅读并同意（5s）",
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White
        };
        _agree = new Button
        {
            IsEnabled = false,
            Content = _agreeText,
            Height = 44,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xB8, 0xD2)),
            Template = BuildAgreeTemplate()
        };
        _agree.Click += (_, _) =>
        {
            if (!_unlocked) return;
            _accepted = true;
            Disclaimer.MarkAccepted();
            _timer.Stop();
            Close();
        };
        footer.Children.Add(_agree);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            _remaining--;
            if (_remaining <= 0)
            {
                _remaining = 0;
                _unlocked = true;
                _timer.Stop();
                _agree.IsEnabled = true;
                _agree.Background = new SolidColorBrush(Color.FromRgb(0xF4, 0x6A, 0xA8));
                _agreeText.Text = "我已阅读并同意";
                _hint.Text = "现在可以关闭本窗口并进入启动器。";
            }
            else
            {
                _agreeText.Text = $"我已阅读并同意（{_remaining}s）";
            }
        };
        _timer.Start();

        Closing += (_, e) =>
        {
            if (!_unlocked)
            {
                e.Cancel = true;
                return;
            }
            if (!_accepted)
            {
                _accepted = true;
                Disclaimer.MarkAccepted();
            }
            _timer.Stop();
        };
        Closed += (_, _) => _timer.Stop();
    }

    private static ControlTemplate BuildAgreeTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(TextElement.ForegroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
        border.AppendChild(presenter);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }
}
