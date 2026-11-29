using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FlashMacWin;

public class InstalledApp
{
    public string Name, Id, Source, Version, Publisher, Path, Size;
    public double Bytes;
}

/// <summary>Uninstall: app list from `mo uninstall --list`, preview and run through flashmac-uninstall.ps1.</summary>
public class UninstallView : Grid, IDisposable
{
    readonly MainWindow window;
    readonly TextBox search = new() { Width = 280 };
    readonly TextBlock count = Ui.T("", 13, null, Theme.Sub);
    readonly StackPanel rows = new();
    readonly ContentControl status = new();
    readonly Button uninstallBtn;
    readonly TextBox log = Ui.LogBox();
    readonly HashSet<string> selected = new();
    List<InstalledApp> apps = new();
    CancellationTokenSource cts;
    bool busy;

    static string Helper => System.IO.Path.Combine(AppContext.BaseDirectory, "flashmac-uninstall.ps1");

    public UninstallView(MainWindow window)
    {
        this.window = window;
        Margin = new Thickness(20, 16, 20, 12);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(right, Dock.Right);
        var admin = Ui.AdminSwitch(window, compact: true);
        admin.Margin = new Thickness(0, 0, 10, 0);
        admin.ToolTip = "Needed for apps installed for all users.";
        right.Children.Add(admin);
        right.Children.Add(Ui.Btn("↻  Reload", () => Load(true)));
        uninstallBtn = Ui.Btn("Uninstall…", Plan, Theme.Red, 13, 130);
        uninstallBtn.IsEnabled = false;
        right.Children.Add(uninstallBtn);
        bar.Children.Add(right);

        var placeholder = Ui.T("Search apps", 13, null, Theme.Faint);
        placeholder.Margin = new Thickness(11, 0, 0, 0);
        placeholder.IsHitTestVisible = false;
        search.TextChanged += (_, _) => { placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; RenderRows(); };
        var searchBox = new Grid { Children = { search, placeholder } };
        bar.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { searchBox, new Border { Width = 12 }, count },
        });
        Children.Add(bar);

        SetRow(status, 1);
        Children.Add(status);

        var header = HeaderRow();
        var listGrid = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        listGrid.Children.Add(header);
        listGrid.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var box = Ui.CardBox(listGrid, new Thickness(0));
        SetRow(box, 2);
        Children.Add(box);

        var hint = Ui.T("Tick one or more apps, then choose Uninstall. You'll see what FlashMac will remove before anything happens. Each app's own uninstaller may also open.", 12, null, Theme.Faint, wrap: true);
        hint.Margin = new Thickness(0, 10, 0, 0);
        SetRow(hint, 3);
        Children.Add(hint);

        var started = false;
        Loaded += (_, _) => { if (!started) { started = true; Load(false); } };
    }

    static Grid Columns()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        return g;
    }

    static UIElement HeaderRow()
    {
        var g = Columns();
        string[] titles = { "", "App", "Size", "Publisher", "Source" };
        for (var i = 1; i < titles.Length; i++)
        {
            var t = Ui.T(titles[i], 12, FontWeights.SemiBold, Theme.Faint);
            Grid.SetColumn(t, i);
            g.Children.Add(t);
        }
        return new Border { Child = g, Padding = new Thickness(0, 10, 12, 8), BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
    }

    void SetStatus(UIElement e) => status.Content = e;

    async void Load(bool rescan, bool keepStatus = false)
    {
        if (!keepStatus) SetStatus(Busy("Reading installed apps…"));
        try
        {
            var r = await Mole.RunMole(rescan ? "uninstall --list --rescan" : "uninstall --list", null, null, CancellationToken.None);
            using var doc = Mole.ParseJson(r.Output, '[');
            apps = doc.RootElement.EnumerateArray().Select(e => new InstalledApp
            {
                Name = e.Get("name").Str() ?? "",
                Id = e.Get("id").Str() ?? e.Get("name").Str(),
                Source = e.Get("source").Str(),
                Version = e.Get("version").Str(),
                Publisher = e.Get("publisher").Str(),
                Path = e.Get("path").Str(),
                Size = e.Get("size").Str(),
                Bytes = e.Get("size_bytes").Num(),
            }).OrderByDescending(a => a.Bytes).ToList();
            selected.RemoveWhere(id => apps.All(a => a.Id != id));
            if (!keepStatus) SetStatus(null);
        }
        catch (Exception ex)
        {
            SetStatus(Ui.Banner(ex.Message, Theme.Orange));
        }
        RenderRows();
    }

    void RenderRows()
    {
        rows.Children.Clear();
        var q = search.Text.Trim();
        var shown = apps.Where(a => q.Length == 0 || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                                                  || (a.Publisher ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        var odd = false;
        foreach (var a in shown)
        {
            var g = Columns();
            var cb = new CheckBox { IsChecked = selected.Contains(a.Id), HorizontalAlignment = HorizontalAlignment.Center, ToolTip = "Select " + a.Name };
            cb.Click += (_, _) =>
            {
                if (cb.IsChecked == true) selected.Add(a.Id); else selected.Remove(a.Id);
                UpdateButton();
            };
            g.Children.Add(cb);
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(Ui.T(a.Name, 13));
            if (!string.IsNullOrEmpty(a.Version)) name.Children.Add(Ui.T("Version " + a.Version, 11, null, Theme.Faint));
            Grid.SetColumn(name, 1);
            g.Children.Add(name);
            AddCell(g, 2, a.Size ?? "", Theme.Text);
            AddCell(g, 3, a.Publisher ?? "", Theme.Sub);
            AddCell(g, 4, a.Source ?? "", Theme.Sub);
            var row = new Border
            {
                Child = g,
                Padding = new Thickness(0, 7, 12, 7),
                Background = odd ? Theme.B("#2A2A30") : Brushes.Transparent,
                ToolTip = string.IsNullOrEmpty(a.Path) ? null : a.Path,
            };
            odd = !odd;
            rows.Children.Add(row);
        }
        if (shown.Count == 0 && status.Content == null)
        {
            var t = Ui.T(apps.Count == 0 ? "No apps found." : "No apps match your search.", 13, null, Theme.Sub);
            t.Margin = new Thickness(16);
            rows.Children.Add(t);
        }
        count.Text = $"{apps.Count} apps";
        UpdateButton();
    }

    static void AddCell(Grid g, int col, string text, Brush brush)
    {
        var t = Ui.T(text, 13, null, brush);
        Grid.SetColumn(t, col);
        g.Children.Add(t);
    }

    void UpdateButton()
    {
        uninstallBtn.Content = selected.Count == 0 ? "Uninstall…" : $"Uninstall {selected.Count}…";
        uninstallBtn.IsEnabled = selected.Count > 0 && !busy;
    }

    UIElement Busy(string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        sp.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 120, VerticalAlignment = VerticalAlignment.Center });
        var t = Ui.T(text, 13, null, Theme.Sub);
        t.Margin = new Thickness(12, 0, 0, 0);
        sp.Children.Add(t);
        return sp;
    }

    string WriteIds()
    {
        var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "flashmac-uninstall-ids.txt");
        File.WriteAllLines(file, selected, new System.Text.UTF8Encoding(false));
        return file;
    }

    async void Plan()
    {
        if (selected.Count == 0 || busy) return;
        if (!File.Exists(Helper)) { SetStatus(Ui.Banner("flashmac-uninstall.ps1 is missing from the FlashMac folder. Please download FlashMac again.", Theme.Red)); return; }
        busy = true; UpdateButton();
        SetStatus(Busy("Working out what will be removed (preview, nothing is changed)…"));
        RunResult plan;
        try
        {
            plan = await Mole.RunScript(Helper, new[] { "-MoleDir", Mole.BundledDir, "-Mode", "plan", "-IdsFile", WriteIds() }, null, CancellationToken.None);
        }
        catch (Exception ex) { busy = false; UpdateButton(); SetStatus(Ui.Banner(ex.Message, Theme.Orange)); return; }
        SetStatus(null);

        var names = apps.Where(a => selected.Contains(a.Id)).Select(a => $"{a.Name}  —  {a.Size}").ToList();
        var ok = ConfirmWindow.Ask(window,
            selected.Count == 1 ? "Uninstall this app?" : $"Uninstall these {selected.Count} apps?",
            "FlashMac will run each app's own uninstaller, then remove the leftover folders shown in the preview below. " +
            (Mole.IsElevated ? "Administrator mode is on." : "Apps installed for all users may need Administrator mode.") +
            "\n\n" + string.Join("\n", names),
            null, "Uninstall", Theme.Red, plan.Output.Trim().Length > 0 ? plan.Output.Trim() : "(The preview printed nothing.)");
        if (!ok) { busy = false; UpdateButton(); return; }

        SetStatus(Busy("Uninstalling… an app's own uninstaller window may appear, follow its steps."));
        log.Clear();
        cts = new CancellationTokenSource();
        try
        {
            var r = await Mole.RunScript(Helper, new[] { "-MoleDir", Mole.BundledDir, "-Mode", "run", "-IdsFile", WriteIds() },
                                         line => Dispatcher.InvokeAsync(() => { log.AppendText(line + "\n"); log.ScrollToEnd(); }), cts.Token);
            var panel = new StackPanel();
            panel.Children.Add(Ui.Banner(r.ExitCode == 0 ? "Uninstall finished." : $"Some apps may still be installed (code {r.ExitCode}). See the log.",
                                         r.ExitCode == 0 ? Theme.Green : Theme.Orange));
            log.Height = 160;
            if (log.Parent is Panel old) old.Children.Remove(log);
            panel.Children.Add(log);
            SetStatus(panel);
        }
        catch (OperationCanceledException) { SetStatus(Ui.Banner("Stopped.", Theme.Orange)); }
        catch (Exception ex) { SetStatus(Ui.Banner(ex.Message, Theme.Orange)); }
        selected.Clear();
        busy = false;
        Load(true, keepStatus: true);
    }

    public void Dispose() => cts?.Cancel();
}
