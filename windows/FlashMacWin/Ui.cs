using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;

namespace FlashMacWin;

public static class Theme
{
    public static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

    public static readonly SolidColorBrush Bg = B("#1C1C21");
    public static readonly SolidColorBrush Bar = B("#232328");
    public static readonly SolidColorBrush Card = B("#26262C");
    public static readonly SolidColorBrush CardHover = B("#2C2C33");
    public static readonly SolidColorBrush Line = B("#34343C");
    public static readonly SolidColorBrush Text = B("#F2F2F5");
    public static readonly SolidColorBrush Sub = B("#A3A3AD");
    public static readonly SolidColorBrush Faint = B("#6E6E78");
    public static readonly SolidColorBrush Red = B("#E5484D");
    public static readonly SolidColorBrush Green = B("#30C462");
    public static readonly SolidColorBrush Orange = B("#FF9A2E");
    public static readonly SolidColorBrush Purple = B("#8C6CF0");

    public static LinearGradientBrush Brand()
    {
        var g = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#6B45DB"),
                                        (Color)ColorConverter.ConvertFromString("#1AADB3"), 45);
        g.Freeze();
        return g;
    }

    public static LinearGradientBrush Tint(Color c)
    {
        var light = Color.FromRgb((byte)Math.Min(255, c.R + 40), (byte)Math.Min(255, c.G + 40), (byte)Math.Min(255, c.B + 40));
        var g = new LinearGradientBrush(light, c, 90);
        g.Freeze();
        return g;
    }

    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");
}

public enum Feature { Clean, Uninstall, Optimize, Analyze, Status }

public static class Features
{
    public static readonly Feature[] All = { Feature.Clean, Feature.Uninstall, Feature.Optimize, Feature.Analyze, Feature.Status };

    public static string Title(this Feature f) => f.ToString();

    public static string Subtitle(this Feature f) => f switch
    {
        Feature.Clean => "Free up disk space",
        Feature.Uninstall => "Remove apps completely",
        Feature.Optimize => "Refresh caches and services",
        Feature.Analyze => "Explore disk usage",
        _ => "Monitor system health",
    };

    public static Color Color(this Feature f) => (Color)ColorConverter.ConvertFromString(f switch
    {
        Feature.Clean => "#14B8C4",
        Feature.Uninstall => "#E5484D",
        Feature.Optimize => "#FF8A26",
        Feature.Analyze => "#6D6BF5",
        _ => "#2ECC5F",
    });

    public static SolidColorBrush Brush(this Feature f) { var b = new SolidColorBrush(f.Color()); b.Freeze(); return b; }

    // 24x24 icon geometries. Stroke icons are drawn as outlines, the rest are filled.
    public static (string data, bool stroke) Icon(this Feature f) => f switch
    {
        Feature.Clean => ("M12 2 C12.7 7.2 14.4 9.6 22 12 C14.4 14.4 12.7 16.8 12 22 C11.3 16.8 9.6 14.4 2 12 C9.6 9.6 11.3 7.2 12 2 Z M19 1 C19.3 3 19.9 3.8 22 4 C19.9 4.2 19.3 5 19 7 C18.7 5 18.1 4.2 16 4 C18.1 3.8 18.7 3 19 1 Z", false),
        Feature.Uninstall => ("M9 2 H15 V4 H21 V6.5 H3 V4 H9 Z M5 8 H19 L18 22 H6 Z", false),
        Feature.Optimize => ("M3.5 18 A9.5 9.5 0 1 1 20.5 18 M12 14 L16.5 7.5 M12 4.5 V6.5 M5.5 8 L7 9.3 M18.5 8 L17 9.3", true),
        Feature.Analyze => ("M11 3 A9 9 0 1 0 21 13 H11 Z M13 1 V11 H23 A10 10 0 0 0 13 1 Z", false),
        _ => ("M2 12 H7 L9.5 5 L14.5 19 L17 12 H22", true),
    };

    public const string Bolt = "M13.5 1 L4 13.5 H11 L10 23 L20 9.5 H13 Z";
    public const string Folder = "M2 5 H9 L11 7 H22 V20 H2 Z";
    public const string File = "M5 2 H14 L19 7 V22 H5 Z";
}

public static class Ui
{
    public static TextBlock T(string text, double size = 13, FontWeight? weight = null, Brush brush = null, bool wrap = false)
    {
        return new TextBlock
        {
            Text = text ?? "",
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            Foreground = brush ?? Theme.Text,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static ShapePath IconPath(string data, bool stroke, Brush brush, double size)
    {
        var p = new ShapePath
        {
            Data = Geometry.Parse(data),
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (stroke) { p.Stroke = brush; p.StrokeThickness = 2.2; p.StrokeLineJoin = PenLineJoin.Round; p.StrokeStartLineCap = PenLineCap.Round; p.StrokeEndLineCap = PenLineCap.Round; }
        else p.Fill = brush;
        return p;
    }

    /// <summary>Rounded coloured square with a white icon, like the Mac app's feature tiles.</summary>
    public static Border Tile(Feature f, double size)
    {
        var (data, stroke) = f.Icon();
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.27),
            Background = Theme.Tint(f.Color()),
            Child = IconPath(data, stroke, Brushes.White, size * 0.5),
        };
    }

    public static Border BrandTile(double size)
    {
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.26),
            Background = Theme.Brand(),
            Child = IconPath(Features.Bolt, false, Brushes.White, size * 0.5),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = (Color)ColorConverter.ConvertFromString("#8C6CF0"), BlurRadius = 30, ShadowDepth = 6, Opacity = 0.45 },
        };
    }

    public static Button Btn(string text, Action onClick, Brush background = null, double fontSize = 13, double minWidth = 0)
    {
        var b = new Button { Content = text, FontSize = fontSize, MinWidth = minWidth, Margin = new Thickness(6, 0, 0, 0) };
        if (background != null) { b.Background = background; b.BorderBrush = background; b.Foreground = Brushes.White; b.FontWeight = FontWeights.SemiBold; }
        b.Click += (_, _) => onClick();
        return b;
    }

    public static Border CardBox(UIElement child, Thickness? padding = null)
    {
        return new Border
        {
            Background = Theme.Card,
            BorderBrush = Theme.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = padding ?? new Thickness(16),
            Child = child,
        };
    }

    public static Border Pill(string text, Brush tint)
    {
        var c = ((SolidColorBrush)tint).Color;
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(40, c.R, c.G, c.B)),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 2, 8, 2),
            Child = T(text, 12, FontWeights.SemiBold),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static TextBox LogBox()
    {
        return new TextBox
        {
            IsReadOnly = true,
            FontFamily = Theme.Mono,
            FontSize = 12,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Theme.B("#18181C"),
            BorderBrush = Theme.Line,
            Padding = new Thickness(10),
        };
    }

    public static Border Banner(string text, Brush tint, string title = null)
    {
        var c = ((SolidColorBrush)tint).Color;
        var sp = new StackPanel();
        if (title != null) sp.Children.Add(T(title, 14, FontWeights.SemiBold));
        sp.Children.Add(T(text, 13, null, Theme.Text, wrap: true));
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(38, c.R, c.G, c.B)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 12),
            Child = sp,
        };
    }

    public static void Reveal(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); } catch { }
    }

    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    /// <summary>Feature screen header with a clear Back button.</summary>
    public static Border Header(Feature f, Action back)
    {
        var dock = new DockPanel { LastChildFill = true };
        var backBtn = new Button { Content = "‹  Back", FontSize = 14, Padding = new Thickness(14, 7, 16, 7), Margin = new Thickness(0, 0, 16, 0), ToolTip = "Back to home (Alt+Left)" };
        backBtn.Click += (_, _) => back();
        DockPanel.SetDock(backBtn, Dock.Left);
        dock.Children.Add(backBtn);

        var (data, stroke) = f.Icon();
        var icon = IconPath(data, stroke, f.Brush(), 24);
        icon.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(icon, Dock.Left);
        dock.Children.Add(icon);

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(T(f.Title(), 20, FontWeights.Bold));
        titles.Children.Add(T(f.Subtitle(), 13, null, Theme.Sub));
        dock.Children.Add(titles);

        return new Border
        {
            Background = Theme.Bar,
            BorderBrush = Theme.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(20, 12, 20, 12),
            Child = dock,
        };
    }

    /// <summary>Administrator mode switch. On Windows this restarts FlashMac with a UAC prompt.</summary>
    public static CheckBox AdminSwitch(Window owner, bool compact = false)
    {
        var cb = new CheckBox
        {
            Content = compact ? "Admin" : "Administrator mode",
            Style = (Style)Application.Current.Resources["Switch"],
            IsChecked = Mole.IsElevated,
            ToolTip = "Run FlashMac as administrator so it can also clean system files.",
            VerticalAlignment = VerticalAlignment.Center,
        };
        cb.Click += (_, _) =>
        {
            if (Mole.IsElevated)
            {
                cb.IsChecked = true;
                ConfirmWindow.Info(owner, "Administrator mode is on",
                    "FlashMac is running as administrator. To go back to normal mode, close FlashMac and open it again.");
                return;
            }
            cb.IsChecked = false;
            var ok = ConfirmWindow.Ask(owner, "Restart as administrator?",
                "FlashMac will restart with administrator rights so it can also clean system caches, logs and temporary files. Windows will ask for permission.",
                new string[0], "Restart as Administrator", Theme.Red);
            if (!ok) return;
            try
            {
                Process.Start(new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true, Verb = "runas" });
                Application.Current.Shutdown();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // The user declined the UAC prompt.
            }
        };
        return cb;
    }
}

/// <summary>Dark modal dialog. Return and Esc both cancel; the action needs a click.</summary>
public class ConfirmWindow : Window
{
    bool confirmed;

    ConfirmWindow(Window owner, string title, string message, IEnumerable<string> items, string action, Brush actionBrush, string log)
    {
        Owner = owner;
        WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        Title = title;
        Width = 620;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 640;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = Theme.Bg;
        Foreground = Theme.Text;

        var root = new DockPanel { Margin = new Thickness(22) };
        var titleText = Ui.T(title, 20, FontWeights.Bold, actionBrush ?? Theme.Text);
        DockPanel.SetDock(titleText, Dock.Top);
        root.Children.Add(titleText);

        var msg = Ui.T(message, 13, null, Theme.Text, wrap: true);
        msg.Margin = new Thickness(0, 10, 0, 12);
        DockPanel.SetDock(msg, Dock.Top);
        root.Children.Add(msg);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = new Button { Content = action == null ? "OK" : "Cancel", IsDefault = true, IsCancel = true, MinWidth = 96 };
        cancel.Click += (_, _) => Close();
        buttons.Children.Add(cancel);
        if (action != null)
        {
            var go = Ui.Btn(action, () => { confirmed = true; Close(); }, actionBrush ?? Theme.Purple, 13, 140);
            go.Margin = new Thickness(10, 0, 0, 0);
            buttons.Children.Add(go);
        }
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);

        var list = items?.ToList() ?? new List<string>();
        if (log != null)
        {
            var box = Ui.LogBox();
            box.Text = log;
            box.Height = 300;
            root.Children.Add(box);
        }
        else if (list.Count > 0)
        {
            var sp = new StackPanel();
            foreach (var i in list)
            {
                var t = Ui.T(i, 13);
                t.Margin = new Thickness(0, 3, 0, 3);
                sp.Children.Add(t);
            }
            root.Children.Add(new Border
            {
                Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12), MaxHeight = 320,
                Child = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            });
        }
        else root.Children.Add(new Border());

        Content = root;
        Loaded += (_, _) => cancel.Focus();
    }

    public static bool Ask(Window owner, string title, string message, IEnumerable<string> items, string action, Brush actionBrush, string log = null)
    {
        var w = new ConfirmWindow(owner, title, message, items, action, actionBrush, log);
        w.ShowDialog();
        return w.confirmed;
    }

    public static void Info(Window owner, string title, string message) =>
        new ConfirmWindow(owner, title, message, null, null, null, null).ShowDialog();
}
