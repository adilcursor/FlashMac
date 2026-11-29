using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FlashMacWin;

/// <summary>Analyze: `analyze.exe --json [path]`, drill into folders, Up to go back.</summary>
public class AnalyzeView : Grid, IDisposable
{
    record Entry(string Name, string Path, double Size, bool IsDir, bool Insight);
    record Result(string Path, List<Entry> Entries, double Total);

    readonly MainWindow window;
    readonly List<string> stack = new() { null };   // null = disk overview
    readonly Dictionary<string, Result> cache = new();
    readonly ContentControl body = new();
    readonly TextBlock title = Ui.T("", 15, FontWeights.SemiBold);
    readonly TextBlock subtitle = Ui.T("", 12, null, Theme.Sub);
    readonly TextBlock total = Ui.T("", 13, null, Theme.Sub);
    readonly Button upBtn, rescanBtn;
    CancellationTokenSource cts;

    string Current => stack[^1];

    public AnalyzeView(MainWindow window)
    {
        this.window = window;
        Margin = new Thickness(20, 16, 20, 16);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        upBtn = Ui.Btn("↑  Up", Up);
        upBtn.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(upBtn, Dock.Left);
        bar.Children.Add(upBtn);
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(right, Dock.Right);
        total.Margin = new Thickness(0, 0, 10, 0);
        right.Children.Add(total);
        right.Children.Add(Ui.Btn("Choose Folder…", Choose));
        rescanBtn = Ui.Btn("↻  Rescan", () => Load(true));
        right.Children.Add(rescanBtn);
        bar.Children.Add(right);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(title);
        titles.Children.Add(subtitle);
        bar.Children.Add(titles);
        Children.Add(bar);

        SetRow(body, 1);
        Children.Add(body);
        var started = false;
        Loaded += (_, _) => { if (!started) { started = true; Load(false); } };
    }

    void Up() { if (stack.Count > 1) { stack.RemoveAt(stack.Count - 1); Load(false); } }
    void OpenFolder(string path) { stack.Add(path); Load(false); }

    void Choose()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder to analyze" };
        if (dlg.ShowDialog(window) == true) OpenFolder(dlg.FolderName);
    }

    async void Load(bool force)
    {
        var key = Current ?? "<overview>";
        title.Text = Current == null ? "Disk overview" : (System.IO.Path.GetFileName(Current.TrimEnd('\\')) is { Length: > 0 } n ? n : Current);
        subtitle.Text = Current ?? "Biggest areas of this PC";
        upBtn.IsEnabled = stack.Count > 1;
        if (!force && cache.TryGetValue(key, out var cached)) { Show(cached); return; }

        cts?.Cancel();
        cts = new CancellationTokenSource();
        var token = cts.Token;
        total.Text = "";
        rescanBtn.IsEnabled = false;
        body.Content = Busy();
        try
        {
            var exe = Mole.Tool("analyze") ?? throw new InvalidOperationException("The analyze tool is missing from the FlashMac folder. Please download FlashMac again.");
            var args = new List<string> { "--json" };
            if (Current != null) args.Add(Current);
            var r = await Mole.RunProcess(exe, args, null, null, token);
            using var doc = Mole.ParseJson(r.Output);
            var root = doc.RootElement;
            var entries = root.Get("entries").Arr().Select(e => new Entry(
                e.Get("name").Str() ?? "", e.Get("path").Str() ?? "", e.Get("size").Num(), e.Get("is_dir").Bool(), e.Get("insight").Bool())).ToList();
            var result = new Result(root.Get("path").Str(), entries, root.Get("total_size").Num());
            cache[key] = result;
            if (!token.IsCancellationRequested) Show(result);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { body.Content = Ui.Banner(ex.Message, Theme.Orange); }
        rescanBtn.IsEnabled = true;
    }

    UIElement Busy()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 240 });
        var t = Ui.T($"Measuring {Current ?? "your disk"}…", 14, null, Theme.Sub);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 12, 0, 4);
        sp.Children.Add(t);
        var t2 = Ui.T("Large folders can take a minute the first time.", 12, null, Theme.Faint);
        t2.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(t2);
        var stop = Ui.Btn("Stop", () => { cts?.Cancel(); body.Content = null; rescanBtn.IsEnabled = true; });
        stop.HorizontalAlignment = HorizontalAlignment.Center;
        stop.Margin = new Thickness(0, 12, 0, 0);
        sp.Children.Add(stop);
        return sp;
    }

    void Show(Result r)
    {
        total.Text = r.Total > 0 ? "Total " + Fmt.Bytes(r.Total) : "";
        var max = Math.Max(1, r.Entries.Count == 0 ? 1 : r.Entries.Max(e => e.Size));
        var list = new StackPanel();
        var odd = false;
        foreach (var e in r.Entries)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });

            g.Children.Add(Ui.IconPath(e.IsDir ? Features.Folder : Features.File, false, e.IsDir ? Theme.B("#5AA9F5") : Theme.Sub, 18));

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
            nameRow.Children.Add(Ui.T(e.Name, 13));
            if (e.Insight) { var p = Ui.Pill("Insight", Theme.Orange); p.Margin = new Thickness(8, 0, 0, 0); nameRow.Children.Add(p); }
            mid.Children.Add(nameRow);
            var track = new Grid { Height = 5, Margin = new Thickness(0, 5, 0, 0) };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.004, e.Size / max), GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - e.Size / max), GridUnitType.Star) });
            track.Children.Add(new Border { Background = Theme.B("#33335A"), CornerRadius = new CornerRadius(3) });
            Grid.SetColumnSpan(track.Children[0], 2);
            track.Children.Add(new Border { Background = Feature.Analyze.Brush(), CornerRadius = new CornerRadius(3) });
            mid.Children.Add(track);
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);

            var size = Ui.T(Fmt.Bytes(e.Size), 13);
            size.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(size, 2);
            g.Children.Add(size);

            if (e.IsDir)
            {
                var open = Ui.Btn("›", () => OpenFolder(e.Path));
                open.Padding = new Thickness(10, 2, 10, 4);
                open.ToolTip = "Open this folder";
                open.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(open, 3);
                g.Children.Add(open);
            }

            var row = new Border
            {
                Child = g,
                Padding = new Thickness(10, 7, 12, 7),
                Background = odd ? Theme.B("#2A2A30") : Brushes.Transparent,
                ToolTip = e.Path,
                ContextMenu = Menu(e),
            };
            row.MouseLeftButtonDown += (_, args) => { if (args.ClickCount == 2 && e.IsDir) OpenFolder(e.Path); };
            odd = !odd;
            list.Children.Add(row);
        }
        if (r.Entries.Count == 0)
        {
            var t = Ui.T("This folder is empty.", 13, null, Theme.Sub);
            t.Margin = new Thickness(16);
            list.Children.Add(t);
        }
        body.Content = Ui.CardBox(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, new Thickness(0, 6, 0, 6));
    }

    ContextMenu Menu(Entry e)
    {
        var m = new ContextMenu();
        if (e.IsDir) { var o = new MenuItem { Header = "Open in Analyze" }; o.Click += (_, _) => OpenFolder(e.Path); m.Items.Add(o); }
        var reveal = new MenuItem { Header = "Show in File Explorer" };
        reveal.Click += (_, _) => Ui.Reveal(e.Path);
        m.Items.Add(reveal);
        var copy = new MenuItem { Header = "Copy Path" };
        copy.Click += (_, _) => { try { Clipboard.SetText(e.Path); } catch { } };
        m.Items.Add(copy);
        return m;
    }

    public void Dispose() => cts?.Cancel();
}
