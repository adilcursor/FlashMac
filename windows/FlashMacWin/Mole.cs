using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlashMacWin;

public record RunResult(int ExitCode, string Output);

/// <summary>Runs the Mole for Windows engine that ships next to FlashMac.exe (folder "mole").</summary>
public static class Mole
{
    public static string BundledDir => Path.Combine(AppContext.BaseDirectory, "mole");

    public static string ScriptPath
    {
        get
        {
            var p = Path.Combine(BundledDir, "mole.ps1");
            return File.Exists(p) ? p : null;
        }
    }

    public static bool Available => ScriptPath != null;

    public static string Tool(string name)
    {
        foreach (var candidate in new[] { Path.Combine(BundledDir, "bin", name + ".exe"),
                                          Path.Combine(BundledDir, "bin", name + "-windows-x64.exe") })
            if (File.Exists(candidate)) return candidate;
        return null;
    }

    public static string Version
    {
        get
        {
            try
            {
                var f = Path.Combine(BundledDir, "VERSION");
                if (File.Exists(f)) return File.ReadAllText(f).Trim();
            }
            catch { }
            return null;
        }
    }

    public static bool IsElevated
    {
        get
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }
    }

    static string PowerShellExe
    {
        get
        {
            var p = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            return File.Exists(p) ? p : "powershell.exe";
        }
    }

    static string Quote(string s) => "'" + s.Replace("'", "''") + "'";

    /// <summary>Runs `mo &lt;args&gt;` through Windows PowerShell with UTF-8 output.</summary>
    public static Task<RunResult> RunMole(string args, string input, Action<string> onLine, CancellationToken ct)
    {
        if (!Available) throw new InvalidOperationException("The Mole engine is missing from the FlashMac folder. Please download FlashMac again.");
        var command = "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; $OutputEncoding=[System.Text.Encoding]::UTF8; " +
                      "& " + Quote(ScriptPath) + " " + args + "; exit $LASTEXITCODE";
        return RunProcess(PowerShellExe, new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", command }, input, onLine, ct);
    }

    /// <summary>Runs a PowerShell script file that ships with FlashMac.</summary>
    public static Task<RunResult> RunScript(string scriptPath, IEnumerable<string> scriptArgs, Action<string> onLine, CancellationToken ct)
    {
        var args = new List<string> { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath };
        args.AddRange(scriptArgs);
        return RunProcess(PowerShellExe, args, null, onLine, ct);
    }

    public static async Task<RunResult> RunProcess(string exe, IEnumerable<string> args, string input,
                                                   Action<string> onLine, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["NO_COLOR"] = "1";
        psi.Environment["TERM"] = "dumb";

        var sb = new StringBuilder();
        var gate = new object();
        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        DataReceivedEventHandler handler = (_, e) =>
        {
            if (e.Data == null) return;
            var line = CleanLine(e.Data);
            lock (gate) sb.AppendLine(line);
            onLine?.Invoke(line);
        };
        p.OutputDataReceived += handler;
        p.ErrorDataReceived += handler;
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try
        {
            if (input != null) await p.StandardInput.WriteAsync(input);
            p.StandardInput.Close();
        }
        catch { }

        using (ct.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } }))
        {
            await p.WaitForExitAsync();
        }
        p.WaitForExit(); // flush the async readers
        ct.ThrowIfCancellationRequested();
        lock (gate) return new RunResult(p.ExitCode, sb.ToString());
    }

    static readonly Regex Ansi = new(@"\x1B(\[[0-9;?]*[A-Za-z]|\][^\x07]*\x07|[()][A-Z0-9])", RegexOptions.Compiled);

    public static string CleanLine(string s)
    {
        s = Ansi.Replace(s, "");
        var cr = s.LastIndexOf('\r');
        if (cr >= 0) s = s[(cr + 1)..];
        return s;
    }

    public static JsonDocument ParseJson(string output, char open = '{')
    {
        var i = output.IndexOf(open);
        if (i < 0) throw new InvalidDataException("Mole did not return any data.\n" + Tail(output));
        return JsonDocument.Parse(output[i..], new JsonDocumentOptions { AllowTrailingCommas = true });
    }

    public static string Tail(string s, int n = 800) => s.Length <= n ? s : s[^n..];
}

public static class Fmt
{
    public static string Bytes(double n)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        var i = 0;
        while (n >= 1000 && i < u.Length - 1) { n /= 1000; i++; }
        return i == 0 ? $"{n:0} {u[i]}" : $"{n:0.##} {u[i]}";
    }

    public static long? ParseSize(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim().ToUpperInvariant().Replace(" ", "");
        (string, double)[] units = { ("TB", 1e12), ("GB", 1e9), ("MB", 1e6), ("KB", 1e3), ("B", 1) };
        foreach (var (unit, mult) in units)
            if (t.EndsWith(unit) && double.TryParse(t[..^unit.Length], NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                return (long)(v * mult);
        return null;
    }
}

/// <summary>Null-safe helpers for reading Mole's JSON.</summary>
public static class Js
{
    public static JsonElement? Get(this JsonElement e, string name)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null) return v;
        return null;
    }
    public static JsonElement? Get(this JsonElement? e, string name) => e is { } v ? v.Get(name) : null;
    public static double Num(this JsonElement? e, double fallback = 0) =>
        e is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : fallback;
    public static string Str(this JsonElement? e) =>
        e is { } v ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()) : null;
    public static bool Bool(this JsonElement? e) => e is { ValueKind: JsonValueKind.True };
    public static IEnumerable<JsonElement> Arr(this JsonElement? e) =>
        e is { ValueKind: JsonValueKind.Array } v ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();
}

// ---------------------------------------------------------------------------
// Text reports (clean / optimize)
// ---------------------------------------------------------------------------

public enum LineKind { Action, Ok, Info, Warning }

public class ReportLine
{
    public LineKind Kind;
    public string Text;
    public string Size;
    public long Bytes => Fmt.ParseSize(Size) ?? 0;
}

public class ReportSection
{
    public string Title;
    public List<ReportLine> Lines = new();
    public IEnumerable<ReportLine> Actions => Lines.Where(l => l.Kind == LineKind.Action);
    public bool HasWork => Actions.Any();
    public long TotalBytes => Actions.Sum(a => a.Bytes);
}

public class Report
{
    public List<ReportLine> Header = new();
    public List<ReportSection> Sections = new();
    public List<string> Summary = new();
    public int ActionCount => Sections.Sum(s => s.Actions.Count());
}

public static class ReportParser
{
    static readonly Regex SizeRx = new(@"(\d+(?:[.,]\d+)?\s?(?:TB|GB|MB|KB|B))\b", RegexOptions.Compiled);

    static readonly Dictionary<char, LineKind> Symbols = new()
    {
        ['→'] = LineKind.Action, ['○'] = LineKind.Action,
        ['✓'] = LineKind.Ok,
        ['✗'] = LineKind.Warning, ['☻'] = LineKind.Warning, ['⚠'] = LineKind.Warning, ['●'] = LineKind.Warning, ['✘'] = LineKind.Warning,
        ['◎'] = LineKind.Info, ['•'] = LineKind.Info, ['↳'] = LineKind.Info, ['☞'] = LineKind.Info, ['⚙'] = LineKind.Info,
        ['◆'] = LineKind.Info, ['ℹ'] = LineKind.Info, ['■'] = LineKind.Info, ['□'] = LineKind.Info,
    };

    public static Report Parse(string text)
    {
        var report = new Report();
        ReportSection current = null;
        var inSummary = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("=====")) {
                inSummary = !inSummary;
                if (inSummary && current != null) { report.Sections.Add(current); current = null; }
                continue;
            }
            if (inSummary) { report.Summary.Add(line); continue; }
            if (line[0] == '➤')
            {
                if (current != null) report.Sections.Add(current);
                current = new ReportSection { Title = line[1..].Trim() };
                continue;
            }
            var item = ParseLine(line);
            if (current != null) current.Lines.Add(item); else report.Header.Add(item);
        }
        if (current != null) report.Sections.Add(current);
        return report;
    }

    public static ReportLine ParseLine(string line)
    {
        var kind = LineKind.Info;
        var body = line;
        if (Symbols.TryGetValue(line[0], out var k)) { kind = k; body = line[1..].Trim(); }
        if (body.EndsWith(" dry")) body = body[..^4];
        body = body.Replace(" dry)", ")");
        string size = null;
        var matches = SizeRx.Matches(body);
        if (matches.Count > 0)
        {
            var m = matches[^1];
            size = m.Groups[1].Value.Replace(" ", "");
            var prefix = body[..m.Index].TrimEnd();
            var suffix = body[(m.Index + m.Length)..].Trim();
            if (suffix.Length == 0 && prefix.EndsWith(",")) body = prefix[..^1];
            else if (suffix == ")" && prefix.EndsWith(",")) body = prefix[..^1].TrimEnd() + ")";   // "(2 items, 48B)"
            else if (suffix == ")" && prefix.EndsWith("(")) body = prefix[..^1].TrimEnd();         // "(48B)"
        }
        body = body.Replace(" · ", " — ");
        return new ReportLine { Kind = kind, Text = body, Size = size };
    }
}
