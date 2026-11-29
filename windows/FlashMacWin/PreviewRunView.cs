using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FlashMacWin;

/// <summary>Clean and Optimize: preview with --dry-run, confirm, then run for real.</summary>
public class PreviewRunView : Grid, IDisposable
{
    enum Phase { Idle, Previewing, Previewed, Running, Finished }

    readonly MainWindow window;
    readonly Feature feature;
    readonly string command;
    readonly ContentControl body = new();
    readonly Border bottomBar = new();
    readonly TextBox log = Ui.LogBox();
    readonly TextBlock lastLine = Ui.T("", 13, null, Theme.Sub);

    Phase phase = Phase.Idle;
    Report preview, result;
    string error;
    bool onlyWork = true;
    bool ranAsAdmin;
    CancellationTokenSource cts;

    public PreviewRunView(MainWindow window, Feature feature)
    {
        this.window = window;
        this.feature = feature;
        command = feature == Feature.Clean ? "clean" : "optimize";
        onlyWork = feature == Feature.Clean;
        lastLine.FontFamily = Theme.Mono;

        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(body);
        SetRow(bottomBar, 1);
        bottomBar.Background = Theme.Bar;
        bottomBar.BorderBrush = Theme.Line;
        bottomBar.BorderThickness = new Thickness(0, 1, 0, 0);
        bottomBar.Padding = new Thickness(20, 12, 20, 12);
        Children.Add(bottomBar);
        Render();

        if (TestMode.AutoPreview) Loaded += (_, _) => { if (phase == Phase.Idle) StartPreview(); };
    }

    string HeroTitle => feature == Feature.Clean ? "Free up disk space" : "Refresh caches and services";
    string Intro => feature == Feature.Clean
        ? "FlashMac finds temp files, caches, logs and browser leftovers. Scan first to see everything — nothing is deleted until you confirm."
        : "FlashMac flushes DNS, optimizes the system drive and checks disk health. Preview first to see every step.";
    string PreviewLabel => feature == Feature.Clean ? "Scan" : "Preview Steps";
    string RunLabel => feature == Feature.Clean ? "Clean Now…" : "Run Optimize…";

    string Args(bool dryRun)
    {
        var a = command;
        if (dryRun) a += " --dry-run";
        if (feature == Feature.Clean && Mole.IsElevated) a += " --system";
        return a;
    }

    // ---------------------------------------------------------------- actions

    void StartPreview()
    {
        error = null;
        result = null;
        var prior = phase;
        phase = Phase.Previewing;
        log.Clear();
        Render();
        RunAsync(Args(true), async r =>
        {
            preview = ReportParser.Parse(r.Output);
            if (r.ExitCode != 0 && preview.Sections.Count == 0)
                error = $"mo {command} --dry-run stopped with code {r.ExitCode}.\n{Mole.Tail(r.Output, 600)}";
            phase = preview.Sections.Count > 0 ? Phase.Previewed : (prior == Phase.Previewed ? Phase.Previewed : Phase.Idle);
            if (phase == Phase.Idle && error == null) error = "The preview didn't return any results. See the log for details.\n" + Mole.Tail(r.Output, 600);
            await Task.CompletedTask;
        }, () => phase = preview == null ? Phase.Idle : Phase.Previewed);
    }

    void AskAndRun()
    {
        if (preview == null) return;
        bool ok;
        if (feature == Feature.Clean)
        {
            var items = preview.Sections.Where(s => s.HasWork)
                .SelectMany(s => s.Actions.Select(a => $"{s.Title}  ·  {a.Text}" + (a.Size != null ? $"  —  {a.Size}" : "")));
            var potential = preview.Summary.FirstOrDefault(l => l.StartsWith("Potential", StringComparison.OrdinalIgnoreCase)
                                                             || l.Contains("space", StringComparison.OrdinalIgnoreCase)) ?? "";
            ok = ConfirmWindow.Ask(window, "Clean these items?",
                "FlashMac will permanently delete the temp files, caches and logs below. " + potential + "\n" +
                (Mole.IsElevated ? "Administrator mode is on, so system files are included. " : "Administrator mode is off, so system files are skipped. ") +
                "Protected paths are never touched. The real run scans again, so totals can differ slightly.",
                items, $"Clean {preview.ActionCount} Items", Theme.Red);
        }
        else
        {
            ok = ConfirmWindow.Ask(window, "Run Optimize now?",
                $"FlashMac will run the {preview.Sections.Count} maintenance steps from the preview." +
                (Mole.IsElevated ? " Administrator mode is on, so system-level steps run too." : " Steps that need administrator rights are skipped."),
                preview.Sections.Select(s => s.Title), "Run Optimize", feature.Brush());
        }
        if (!ok) return;

        error = null;
        phase = Phase.Running;
        log.Clear();
        Render();
        // "n" answers the optional System File Checker question so it never blocks.
        RunAsync(Args(false), async r =>
        {
            result = ReportParser.Parse(r.Output);
            if (r.ExitCode != 0) error = $"mo {command} finished with code {r.ExitCode}. See the log below.";
            phase = Phase.Finished;
            await Task.CompletedTask;
        }, () => { error = "Stopped."; phase = Phase.Finished; }, input: "n\n");
    }

    async void RunAsync(string args, Func<RunResult, Task> done, Action cancelled, string input = null)
    {
        cts?.Cancel();
        cts = new CancellationTokenSource();
        ranAsAdmin = Mole.IsElevated;
        try
        {
            var r = await Mole.RunMole(args, input, line => Dispatcher.InvokeAsync(() => OnLine(line)), cts.Token);
            await done(r);
        }
        catch (OperationCanceledException) { cancelled(); }
        catch (Exception ex) { error = ex.Message; phase = preview == null ? Phase.Idle : (phase == Phase.Running ? Phase.Finished : Phase.Previewed); }
        Render();
    }

    void OnLine(string line)
    {
        log.AppendText(line + "\n");
        log.ScrollToEnd();
        var t = line.Trim();
        if (t.Length > 0) lastLine.Text = t;
    }

    public void Dispose() => cts?.Cancel();

    // ---------------------------------------------------------------- rendering

    void Render()
    {
        bottomBar.Visibility = phase == Phase.Idle ? Visibility.Collapsed : Visibility.Visible;
        body.Content = phase switch
        {
            Phase.Idle => Hero(),
            Phase.Previewing or Phase.Running => Progress(),
            Phase.Previewed => Results(preview, true),
            _ => Finished(),
        };
        bottomBar.Child = ActionBar();
    }

    UIElement Hero()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 560, Margin = new Thickness(24) };
        var tile = Ui.Tile(feature, 96);
        tile.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(tile);
        var title = Ui.T(HeroTitle, 26, FontWeights.Bold);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.Margin = new Thickness(0, 18, 0, 8);
        sp.Children.Add(title);
        var intro = Ui.T(Intro, 14, null, Theme.Sub, wrap: true);
        intro.TextAlignment = TextAlignment.Center;
        sp.Children.Add(intro);
        if (error != null) { var b = Ui.Banner(error, Theme.Orange); b.Margin = new Thickness(0, 14, 0, 0); sp.Children.Add(b); }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) };
        var scan = Ui.Btn(PreviewLabel, StartPreview, feature.Brush(), 15, 170);
        scan.Padding = new Thickness(18, 11, 18, 11);
        scan.IsDefault = true;
        buttons.Children.Add(scan);
        var run = Ui.Btn("▶  " + RunLabel, AskAndRun, null, 15, 170);
        run.Padding = new Thickness(18, 11, 18, 11);
        run.Margin = new Thickness(14, 0, 0, 0);
        run.IsEnabled = false;
        buttons.Children.Add(run);
        sp.Children.Add(buttons);

        var hint = Ui.T($"Scan first — the {RunLabel.TrimEnd('…')} button unlocks after you've seen the preview.", 12, null, Theme.Faint, wrap: true);
        hint.TextAlignment = TextAlignment.Center;
        hint.Margin = new Thickness(0, 10, 0, 18);
        sp.Children.Add(hint);

        var admin = Ui.AdminSwitch(window);
        admin.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(admin);
        var note = Ui.T(Mole.IsElevated
            ? "On: FlashMac runs as administrator and also cleans system caches, logs and temporary files."
            : "Off: only your own user files are touched. Turn on to include system files.", 12, null, Mole.IsElevated ? Theme.Red : Theme.Sub, wrap: true);
        note.TextAlignment = TextAlignment.Center;
        note.Margin = new Thickness(0, 6, 0, 0);
        sp.Children.Add(note);
        return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    UIElement Progress()
    {
        var grid = new Grid { Margin = new Thickness(20) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var top = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 14) };
        top.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 260 });
        var t = Ui.T(phase == Phase.Running ? $"Running {command}…" : "Scanning — preview only, nothing is changed", 18, FontWeights.SemiBold);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 14, 0, 4);
        top.Children.Add(t);
        lastLine.HorizontalAlignment = HorizontalAlignment.Center;
        lastLine.MaxWidth = 700;
        if (lastLine.Parent is Panel old) old.Children.Remove(lastLine);
        top.Children.Add(lastLine);
        grid.Children.Add(top);
        if (log.Parent is Panel oldLog) oldLog.Children.Remove(log);
        if (log.Parent is ContentControl cc) cc.Content = null;
        if (log.Parent is Border bd) bd.Child = null;
        SetRow(log, 1);
        grid.Children.Add(log);
        return grid;
    }

    UIElement Results(Report report, bool isPreview)
    {
        var grid = new Grid { Margin = new Thickness(20, 16, 20, 10) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var top = new StackPanel();
        if (error != null) top.Children.Add(Ui.Banner(error, Theme.Orange));
        if (report.Summary.Count > 0)
            top.Children.Add(Ui.Banner(string.Join("\n", report.Summary.Where(l => !l.Contains("whitelist", StringComparison.OrdinalIgnoreCase))),
                                       Theme.Orange, isPreview ? "Preview — nothing was changed" : "Result"));
        grid.Children.Add(top);

        var meta = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var filter = new CheckBox { Content = "Only show items with work to do", IsChecked = onlyWork };
        filter.Click += (_, _) => { onlyWork = filter.IsChecked == true; Render(); };
        DockPanel.SetDock(filter, Dock.Right);
        meta.Children.Add(filter);
        meta.Children.Add(Ui.T($"{report.Sections.Count} categories checked · {report.ActionCount} items to act on", 13, null, Theme.Sub));
        Grid.SetRow(meta, 1);
        grid.Children.Add(meta);

        var list = new StackPanel();
        var notes = report.Header.Where(h => !h.Text.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase) && !h.Text.StartsWith("%")).ToList();
        if (notes.Count > 0)
        {
            list.Children.Add(SectionHeaderLabel("Notes"));
            foreach (var n in notes) list.Children.Add(LineRow(n));
        }
        foreach (var s in report.Sections.Where(s => !onlyWork || s.HasWork)) list.Children.Add(SectionView(s));
        var box = Ui.CardBox(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, new Thickness(12, 8, 12, 8));
        Grid.SetRow(box, 2);
        grid.Children.Add(box);
        return grid;
    }

    UIElement Finished()
    {
        var grid = new Grid { Margin = new Thickness(20, 16, 20, 10) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var top = new StackPanel();
        if (error != null) top.Children.Add(Ui.Banner(error, Theme.Orange));
        if (result != null && result.Summary.Count > 0) top.Children.Add(Ui.Banner(string.Join("\n", result.Summary), Theme.Green, "Done"));
        var h = Ui.T("Full log", 14, FontWeights.SemiBold);
        h.Margin = new Thickness(0, 0, 0, 6);
        top.Children.Add(h);
        grid.Children.Add(top);
        if (log.Parent is Panel old) old.Children.Remove(log);
        SetRow(log, 1);
        grid.Children.Add(log);
        return grid;
    }

    static TextBlock SectionHeaderLabel(string text)
    {
        var t = Ui.T(text, 12, FontWeights.SemiBold, Theme.Faint);
        t.Margin = new Thickness(4, 8, 0, 4);
        return t;
    }

    UIElement SectionView(ReportSection s)
    {
        var items = new StackPanel { Margin = new Thickness(26, 2, 0, 6), Visibility = s.HasWork ? Visibility.Visible : Visibility.Collapsed };
        foreach (var l in s.Lines) items.Children.Add(LineRow(l));

        var head = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 4, 0, 2) };
        var chevron = Ui.T(s.HasWork ? "▾" : "▸", 13, null, Theme.Sub);
        chevron.Width = 16;
        DockPanel.SetDock(chevron, Dock.Left);
        head.Children.Add(chevron);
        var dot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = s.HasWork ? Theme.Orange : Theme.Green, Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(dot, Dock.Left);
        head.Children.Add(dot);
        if (s.TotalBytes > 0)
        {
            var total = Ui.T(Fmt.Bytes(s.TotalBytes), 13, null, Theme.Sub);
            DockPanel.SetDock(total, Dock.Right);
            head.Children.Add(total);
        }
        head.Children.Add(Ui.T(s.Title, 14, FontWeights.SemiBold));
        head.MouseLeftButtonUp += (_, _) =>
        {
            var open = items.Visibility != Visibility.Visible;
            items.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevron.Text = open ? "▾" : "▸";
        };

        var sp = new StackPanel();
        sp.Children.Add(head);
        sp.Children.Add(items);
        sp.Children.Add(new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(0, 4, 0, 0) });
        return sp;
    }

    static UIElement LineRow(ReportLine l)
    {
        var (glyph, brush) = l.Kind switch
        {
            LineKind.Action => ("→", Theme.Orange),
            LineKind.Ok => ("✓", Theme.Green),
            LineKind.Warning => ("!", Theme.Red),
            _ => ("i", Theme.Faint),
        };
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var g = Ui.T(glyph, 13, FontWeights.Bold, brush);
        g.Width = 18;
        DockPanel.SetDock(g, Dock.Left);
        row.Children.Add(g);
        if (l.Size != null)
        {
            var pill = Ui.Pill(l.Size, brush);
            DockPanel.SetDock(pill, Dock.Right);
            row.Children.Add(pill);
        }
        var t = Ui.T(l.Text, 13, null, l.Kind == LineKind.Info ? Theme.Sub : Theme.Text, wrap: true);
        row.Children.Add(t);
        return row;
    }

    UIElement ActionBar()
    {
        var dock = new DockPanel { LastChildFill = true };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(right, Dock.Right);

        var admin = Ui.AdminSwitch(window, compact: true);
        admin.Margin = new Thickness(0, 0, 14, 0);
        admin.IsEnabled = phase != Phase.Previewing && phase != Phase.Running;
        right.Children.Add(admin);

        if (phase == Phase.Previewing || phase == Phase.Running)
        {
            var stop = Ui.Btn("■  Stop", () => cts?.Cancel(), null, 14, 110);
            stop.IsCancel = true;
            right.Children.Add(stop);
        }
        else
        {
            right.Children.Add(Ui.Btn(phase == Phase.Finished ? "↻  Scan Again" : "↻  Rescan", StartPreview, null, 14, 120));
            // No Return shortcut: running a clean must always be a deliberate click.
            var run = Ui.Btn("▶  " + RunLabel, AskAndRun, feature == Feature.Clean ? Theme.Red : feature.Brush(), 14, 150);
            run.IsEnabled = phase == Phase.Previewed;
            run.Margin = new Thickness(10, 0, 0, 0);
            right.Children.Add(run);
        }
        dock.Children.Add(right);

        var status = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        status.Children.Add(Ui.T(StatusText(), 14, FontWeights.SemiBold));
        status.Children.Add(ranAsAdmin
            ? Ui.T("Administrator mode — system files included", 12, null, Theme.Red)
            : Ui.T("Your files only — turn on Administrator mode to include system files", 12, null, Theme.Sub));
        dock.Children.Add(status);
        return dock;
    }

    string StatusText()
    {
        switch (phase)
        {
            case Phase.Previewing: return "Scanning…";
            case Phase.Running: return "Working… please keep FlashMac open";
            case Phase.Finished: return error == null ? "Finished" : "Finished with problems";
            case Phase.Previewed:
                var s = preview?.Summary ?? new List<string>();
                var pot = s.FirstOrDefault(l => l.StartsWith("Potential", StringComparison.OrdinalIgnoreCase));
                if (pot != null) return pot.Split('|')[0].Replace("Potential space:", "Can free").Trim();
                return s.FirstOrDefault(l => l.StartsWith("Would", StringComparison.OrdinalIgnoreCase)) ?? "Preview ready";
            default: return "";
        }
    }
}
