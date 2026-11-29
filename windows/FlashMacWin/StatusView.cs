using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace FlashMacWin;

/// <summary>Status: live dashboard from `status.exe --json`, refreshed every 3 seconds.</summary>
public class StatusView : Grid, IDisposable
{
    readonly ContentControl body = new();
    readonly TextBlock updated = Ui.T("", 12, null, Theme.Sub);
    readonly CheckBox live = new() { Content = "Live (every 3 s)", IsChecked = true };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    bool loading, disposed;
    string lastError;

    public StatusView(MainWindow window)
    {
        Margin = new Thickness(20, 14, 20, 16);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(right, Dock.Right);
        live.Margin = new Thickness(0, 0, 10, 0);
        live.Click += (_, _) => { if (live.IsChecked == true) timer.Start(); else timer.Stop(); };
        right.Children.Add(live);
        right.Children.Add(Ui.Btn("↻  Refresh", Refresh));
        bar.Children.Add(right);
        bar.Children.Add(updated);
        Children.Add(bar);

        SetRow(body, 1);
        body.Content = Placeholder();
        Children.Add(body);

        timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { Refresh(); if (live.IsChecked == true) timer.Start(); };
    }

    static UIElement Placeholder()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 220 });
        var t = Ui.T("Reading system status…", 14, null, Theme.Sub);
        t.Margin = new Thickness(0, 12, 0, 0);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(t);
        return sp;
    }

    async void Refresh()
    {
        if (loading || disposed) return;
        loading = true;
        try
        {
            var exe = Mole.Tool("status") ?? throw new InvalidOperationException("The status tool is missing from the FlashMac folder. Please download FlashMac again.");
            var r = await Mole.RunProcess(exe, new[] { "--json" }, null, null, CancellationToken.None);
            if (disposed) return;
            using var doc = Mole.ParseJson(r.Output);
            var scroll = body.Content as ScrollViewer;
            var offset = scroll?.VerticalOffset ?? 0;
            var view = new ScrollViewer { Content = Build(doc.RootElement), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            body.Content = view;
            view.ScrollToVerticalOffset(offset);
            updated.Text = "Updated " + DateTime.Now.ToString("T");
            lastError = null;
        }
        catch (Exception ex)
        {
            if (lastError != ex.Message) body.Content = Ui.Banner(ex.Message, Theme.Orange);
            lastError = ex.Message;
        }
        loading = false;
    }

    static UIElement Build(JsonElement s)
    {
        var root = new StackPanel();

        var row1 = TwoCol(0.32);
        row1.Children.Add(Health((int)s.Get("health_score").Num(), s.Get("health_score_msg").Str() ?? ""));
        var hw = s.Get("hardware");
        var pc = Section("This PC",
            Info("Model", hw.Get("model").Str()),
            Info("Processor", hw.Get("cpu_model").Str()),
            Info("Memory", hw.Get("total_ram").Str()),
            Info("Disk", hw.Get("disk_size").Str()),
            Info("System", hw.Get("os_version").Str()),
            Info("Uptime", s.Get("uptime").Str()),
            Info("Processes", s.Get("procs") is { } p ? p.ToString() : null));
        Grid.SetColumn(pc, 1);
        row1.Children.Add(pc);
        root.Children.Add(row1);

        var row2 = TwoCol(0.5);
        var cpu = s.Get("cpu");
        var cpuItems = new List<UIElement> { Meter("Usage", cpu.Get("usage").Num() / 100, $"{cpu.Get("usage").Num():0}%", Theme.B("#3B82F6")) };
        var cores = cpu.Get("per_core").Arr().Select(c => c.GetDouble()).ToList();
        if (cores.Count > 0) cpuItems.Add(CoreBars(cores));
        cpuItems.Add(Info("Cores", cpu.Get("logical_cpu").Num() > 0 ? $"{cpu.Get("core_count").Num():0} cores · {cpu.Get("logical_cpu").Num():0} threads" : null));
        row2.Children.Add(Section("CPU", cpuItems.ToArray()));
        var mem = s.Get("memory");
        var memCard = Section("Memory",
            Meter("Used", mem.Get("used_percent").Num() / 100, $"{Fmt.Bytes(mem.Get("used").Num())} of {Fmt.Bytes(mem.Get("total").Num())}", Theme.B("#C04CE0")),
            Info("Available", mem.Get("available") is { } a ? Fmt.Bytes(a.GetDouble()) : null),
            Info("Cached", mem.Get("cached") is { } c && c.GetDouble() > 0 ? Fmt.Bytes(c.GetDouble()) : null),
            Info("Page file used", mem.Get("swap_used") is { } sw ? Fmt.Bytes(sw.GetDouble()) : null));
        Grid.SetColumn(memCard, 1);
        row2.Children.Add(memCard);
        root.Children.Add(row2);

        var row3 = TwoCol(0.5);
        var disks = new List<UIElement>();
        foreach (var d in s.Get("disks").Arr())
        {
            var used = d.Get("used").Num(); var tot = d.Get("total").Num(); var pct = d.Get("used_percent").Num();
            var mount = d.Get("mount").Str() ?? d.Get("device").Str();
            disks.Add(Meter(mount + (d.Get("external").Bool() ? "  (external)" : ""), pct / 100,
                            $"{Fmt.Bytes(tot - used)} free of {Fmt.Bytes(tot)}", pct > 85 ? Theme.Red : Theme.B("#14B8C4")));
        }
        var io = s.Get("disk_io");
        if (io != null) disks.Add(Info("Disk activity", $"read {io.Get("read_rate").Num():0.0} MB/s · write {io.Get("write_rate").Num():0.0} MB/s"));
        row3.Children.Add(Section("Disks", disks.ToArray()));

        var net = new List<UIElement>();
        foreach (var n in s.Get("network").Arr())
        {
            var ip = n.Get("ip").Str();
            if (string.IsNullOrEmpty(ip)) continue;
            net.Add(Info(n.Get("name").Str(), $"{ip}   ↓ {n.Get("rx_rate_mbs").Num():0.00}  ↑ {n.Get("tx_rate_mbs").Num():0.00} MB/s"));
        }
        foreach (var b in s.Get("batteries").Arr())
            net.Add(Info("Battery", $"{b.Get("percent").Num():0}% {b.Get("status").Str()}".Trim()));
        if (net.Count == 0) net.Add(Ui.T("No active network connections.", 13, null, Theme.Sub));
        var netCard = Section("Network & power", net.ToArray());
        Grid.SetColumn(netCard, 1);
        row3.Children.Add(netCard);
        root.Children.Add(row3);

        var procs = s.Get("top_processes").Arr().Take(10).ToList();
        if (procs.Count > 0)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            void Cell(int r, int c, string t, Brush b, FontWeight? w = null) { var tb = Ui.T(t, 13, w, b); tb.Margin = new Thickness(0, 3, 0, 3); Grid.SetRow(tb, r); Grid.SetColumn(tb, c); g.Children.Add(tb); }
            g.RowDefinitions.Add(new RowDefinition());
            Cell(0, 0, "Process", Theme.Faint, FontWeights.SemiBold); Cell(0, 1, "PID", Theme.Faint, FontWeights.SemiBold);
            Cell(0, 2, "CPU", Theme.Faint, FontWeights.SemiBold); Cell(0, 3, "Memory", Theme.Faint, FontWeights.SemiBold);
            var i = 1;
            foreach (var pr in procs)
            {
                g.RowDefinitions.Add(new RowDefinition());
                Cell(i, 0, pr.Get("name").Str(), Theme.Text);
                Cell(i, 1, pr.Get("pid").Num().ToString("0"), Theme.Sub);
                Cell(i, 2, $"{pr.Get("cpu").Num():0.0}%", Theme.Text);
                Cell(i, 3, pr.Get("memory_bytes") is { } mb ? Fmt.Bytes(mb.GetDouble()) : $"{pr.Get("memory").Num():0.0}%", Theme.Text);
                i++;
            }
            var card = Section("Top processes", g);
            card.Margin = new Thickness(0, 0, 0, 0);
            root.Children.Add(card);
        }
        return root;
    }

    static Grid TwoCol(double left)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(left, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - left, GridUnitType.Star) });
        return g;
    }

    static Border Section(string title, params UIElement[] items)
    {
        var sp = new StackPanel();
        var t = Ui.T(title, 15, FontWeights.SemiBold);
        t.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(t);
        foreach (var i in items) if (i != null) sp.Children.Add(i);
        var card = Ui.CardBox(sp);
        card.Margin = new Thickness(0, 0, 7, 0);
        card.VerticalAlignment = VerticalAlignment.Stretch;
        return card;
    }

    static UIElement Info(string label, string value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var v = Ui.T(value, 13);
        v.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(v, Dock.Right);
        d.Children.Add(v);
        d.Children.Add(Ui.T(label, 13, null, Theme.Sub));
        return d;
    }

    static UIElement Meter(string label, double value, string detail, Brush tint)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
        var d = new DockPanel();
        var v = Ui.T(detail, 13, null, Theme.Sub);
        DockPanel.SetDock(v, Dock.Right);
        d.Children.Add(v);
        d.Children.Add(Ui.T(label, 13));
        sp.Children.Add(d);
        sp.Children.Add(new ProgressBar { Minimum = 0, Maximum = 1, Value = Math.Clamp(value, 0, 1), Foreground = tint, Margin = new Thickness(0, 6, 0, 0) });
        return sp;
    }

    static UIElement CoreBars(List<double> cores)
    {
        var g = new Grid { Height = 50, Margin = new Thickness(0, 4, 0, 8) };
        for (var i = 0; i < cores.Count; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var v = Math.Clamp(cores[i], 0, 100) / 100;
            var bar = new Border
            {
                Height = Math.Max(3, 50 * v),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(1.5, 0, 1.5, 0),
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromArgb((byte)(90 + 165 * v), 59, 130, 246)),
                ToolTip = $"Core {i + 1}: {cores[i]:0}%",
            };
            Grid.SetColumn(bar, i);
            g.Children.Add(bar);
        }
        return g;
    }

    static Border Health(int score, string msg)
    {
        var color = score >= 80 ? Theme.Green : score >= 60 ? Theme.Orange : Theme.Red;
        var size = 120.0;
        var g = new Grid { Width = size, Height = size, Margin = new Thickness(0, 6, 0, 0) };
        g.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(40, color.Color.R, color.Color.G, color.Color.B)), StrokeThickness = 12 });
        var angle = Math.Clamp(score, 0, 100) / 100.0 * 359.9;
        var r = (size - 12) / 2;
        var c = new Point(size / 2, size / 2);
        Point P(double deg) => new(c.X + r * Math.Sin(deg * Math.PI / 180), c.Y - r * Math.Cos(deg * Math.PI / 180));
        var fig = new PathFigure { StartPoint = P(0) };
        fig.Segments.Add(new ArcSegment(P(angle), new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true));
        g.Children.Add(new System.Windows.Shapes.Path
        {
            Data = new PathGeometry(new[] { fig }),
            Stroke = color,
            StrokeThickness = 12,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        });
        var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var n = Ui.T(score.ToString(), 34, FontWeights.Bold);
        n.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(n);
        var m = Ui.T(msg, 12, null, Theme.Sub);
        m.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(m);
        g.Children.Add(center);

        var sp = new StackPanel();
        sp.Children.Add(Ui.T("Health", 15, FontWeights.SemiBold));
        g.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(g);
        var card = Ui.CardBox(sp);
        card.Margin = new Thickness(0, 0, 7, 0);
        return card;
    }

    public void Dispose() { disposed = true; timer.Stop(); }
}
