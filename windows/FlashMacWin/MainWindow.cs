using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FlashMacWin;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/FlashMac;component/Theme.xaml", UriKind.Relative),
        });
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Error(e.Exception);
            if (TestMode.Enabled) { e.Handled = true; Application.Current.Shutdown(3); return; }
            MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message + "\n\nDetails were saved to " + Log.FilePath,
                            "FlashMac", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Log.Error(ex); };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error(e.Exception); e.SetObserved(); };
        app.Run(new MainWindow());
    }
}

public static class Log
{
    public static string FilePath => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FlashMac-error.log");
    public static void Error(Exception ex)
    {
        try { File.AppendAllText(FilePath, $"[{DateTime.Now:u}] {ex}\n\n"); } catch { }
        try { if (TestMode.Screenshot != null) File.WriteAllText(TestMode.Screenshot + ".error.txt", ex.ToString()); } catch { }
    }
}

/// <summary>
/// Launch arguments used by the automated Windows build to screenshot each screen:
/// --screen &lt;clean|uninstall|optimize|analyze|status&gt; --auto-preview --screenshot file.png --wait seconds.
/// --auto-preview only ever starts a dry run.
/// </summary>
public static class TestMode
{
    static readonly string[] Args = Environment.GetCommandLineArgs();
    static string Value(string name) { var i = Array.IndexOf(Args, name); return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null; }
    public static string Screen => Value("--screen");
    public static string Screenshot => Value("--screenshot");
    public static double Wait => double.TryParse(Value("--wait"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) ? w : 8;
    public static bool AutoPreview => Args.Contains("--auto-preview");
    public static bool Enabled => Screenshot != null;
}

public class MainWindow : Window
{
    readonly ContentControl host = new();
    IDisposable currentScreen;

    public MainWindow()
    {
        Title = Mole.IsElevated ? "FlashMac (Administrator)" : "FlashMac";
        Width = 1120;
        Height = 760;
        MinWidth = 900;
        MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Bg;
        Foreground = Theme.Text;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/FlashMac;component/app.ico")); } catch { }

        Content = host;
        ShowHome();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.System && e.SystemKey == Key.Left && currentScreen != null) { ShowHome(); e.Handled = true; }
        };

        // Open a screen from the command line only once the window is running its message loop.
        if (Enum.TryParse<Feature>(TestMode.Screen, true, out var f)) Loaded += (_, _) => Open(f);
        if (TestMode.Enabled) ContentRendered += async (_, _) => await TakeScreenshotAndExit();
    }

    public void ShowHome()
    {
        currentScreen?.Dispose();
        currentScreen = null;
        host.Content = new HomeView(this);
    }

    public void Open(Feature f)
    {
        currentScreen?.Dispose();
        FrameworkElement body;
        try
        {
            body = f switch
            {
                Feature.Clean => new PreviewRunView(this, Feature.Clean),
                Feature.Optimize => new PreviewRunView(this, Feature.Optimize),
                Feature.Uninstall => new UninstallView(this),
                Feature.Analyze => new AnalyzeView(this),
                _ => new StatusView(this),
            };
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            body = new Border { Margin = new Thickness(20), Child = Ui.Banner("This screen couldn't open: " + ex.Message + "\nDetails: " + Log.FilePath, Theme.Red) };
        }
        currentScreen = body as IDisposable;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var header = Ui.Header(f, ShowHome);
        grid.Children.Add(header);
        Grid.SetRow(body, 1);
        grid.Children.Add(body);
        host.Content = grid;
    }

    async Task TakeScreenshotAndExit()
    {
        await Task.Delay(TimeSpan.FromSeconds(TestMode.Wait));
        try
        {
            var element = (FrameworkElement)Content;
            var dpi = VisualTreeHelper.GetDpi(this);
            var w = (int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX);
            var h = (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY);
            var rtb = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            var bg = new DrawingVisual();
            using (var dc = bg.RenderOpen()) dc.DrawRectangle(Theme.Bg, null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
            rtb.Render(bg);
            rtb.Render(element);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(TestMode.Screenshot);
            enc.Save(fs);
        }
        catch (Exception ex) { Log.Error(ex); }
        currentScreen?.Dispose();
        Application.Current.Shutdown();
    }
}
