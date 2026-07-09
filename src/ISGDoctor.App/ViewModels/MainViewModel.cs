using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ISGDoctor.App.Services;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Diagnostics;
using ISGDoctor.Core.Models;
using ISGDoctor.Diagnostics.Infrastructure;

namespace ISGDoctor.App.ViewModels;

public enum AppTab { Diagnostics, Repair, About }

/// <summary>
/// The application brain. Runs a scan (streaming results + log lines), aggregates a
/// health score, auto-detects which repairs the findings call for, and drives the
/// gated repair flow. The read path (scan) and write path (repairs) are mutually
/// exclusive — <see cref="IsBusy"/> gates both — so they can never run at once.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly DiagnosticRunner _runner;
    private readonly ReportExporter _exporter;
    private readonly IProcessRunner _proc;
    private readonly Dictionary<string, RepairToolViewModel> _repairById = new();
    private readonly Dictionary<string, CategoryNavViewModel> _categoryByName = new();
    private readonly List<CheckResult> _lastResults = new();

    private CancellationTokenSource? _cts;        // scan
    private CancellationTokenSource? _repairCts;  // active repair
    private CancellationTokenSource? _reportCts;  // battery report

    /// <summary>Set by the window: shows a confirm dialog, returns true to proceed.</summary>
    public Func<string, string, bool>? ConfirmHandler { get; set; }

    public MainViewModel(DiagnosticRunner runner, IEnumerable<IRepairAction> repairs,
        ReportExporter exporter, IProcessRunner proc)
    {
        _runner = runner;
        _exporter = exporter;
        _proc = proc;

        RunScanCommand = new AsyncRelayCommand(RunScanAsync, () => !IsBusy);
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
        AutoFixCommand = new AsyncRelayCommand(AutoFixAsync, () => !IsBusy && HasRecommendations);
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => _lastResults.Count > 0 && !IsBusy);
        BatteryReportCommand = new AsyncRelayCommand(BatteryReportAsync, () => !IsBusy);
        ShowDiagnosticsCommand = new RelayCommand(() => ActiveTab = AppTab.Diagnostics);
        ShowRepairCommand = new RelayCommand(() => ActiveTab = AppTab.Repair);
        ShowAboutCommand = new RelayCommand(() => ActiveTab = AppTab.About);

        foreach (var c in _runner.Checks)
        {
            var cat = new CategoryNavViewModel(c.Category);
            Categories.Add(cat);
            _categoryByName[c.Category] = cat;
        }

        foreach (var r in repairs.OrderBy(r => r.Title))
        {
            var vm = new RepairToolViewModel(r, RunRepairAsync, () => !IsBusy);
            Repairs.Add(vm);
            _repairById[r.Id] = vm;
        }

        PrintBanner();
    }

    // ----- collections -----
    public ObservableCollection<CategoryNavViewModel> Categories { get; } = new();
    public ObservableCollection<CheckCardViewModel> Results { get; } = new();
    public ObservableCollection<RepairToolViewModel> Repairs { get; } = new();
    public ObservableCollection<string> Log { get; } = new();

    // ----- commands -----
    public AsyncRelayCommand RunScanCommand { get; }
    public RelayCommand CancelCommand { get; }
    public AsyncRelayCommand AutoFixCommand { get; }
    public AsyncRelayCommand ExportCommand { get; }
    public AsyncRelayCommand BatteryReportCommand { get; }
    public RelayCommand ShowDiagnosticsCommand { get; }
    public RelayCommand ShowRepairCommand { get; }
    public RelayCommand ShowAboutCommand { get; }

    // ----- tab state -----
    private AppTab _activeTab = AppTab.Diagnostics;
    public AppTab ActiveTab
    {
        get => _activeTab;
        set
        {
            if (SetProperty(ref _activeTab, value))
            {
                OnPropertyChanged(nameof(IsDiagnosticsTab));
                OnPropertyChanged(nameof(IsRepairTab));
                OnPropertyChanged(nameof(IsAboutTab));
            }
        }
    }
    public bool IsDiagnosticsTab => ActiveTab == AppTab.Diagnostics;
    public bool IsRepairTab => ActiveTab == AppTab.Repair;
    public bool IsAboutTab => ActiveTab == AppTab.About;

    // ----- busy state -----
    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        private set { if (SetProperty(ref _isRunning, value)) BusyChanged(); }
    }

    private bool _isRepairBusy;
    public bool IsRepairBusy
    {
        get => _isRepairBusy;
        private set { if (SetProperty(ref _isRepairBusy, value)) BusyChanged(); }
    }

    private bool _isReporting;
    public bool IsReporting
    {
        get => _isReporting;
        private set { if (SetProperty(ref _isReporting, value)) BusyChanged(); }
    }

    public bool IsBusy => IsRunning || IsRepairBusy || IsReporting;

    private void BusyChanged()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(StatusText));
        RunScanCommand.RaiseCanExecuteChanged();
        AutoFixCommand.RaiseCanExecuteChanged();
        ExportCommand.RaiseCanExecuteChanged();
        BatteryReportCommand.RaiseCanExecuteChanged();
        foreach (var r in Repairs) r.RunCommand.RaiseCanExecuteChanged();
        CommandManager.InvalidateRequerySuggested();
    }

    private double _progress;
    public double Progress { get => _progress; private set => SetProperty(ref _progress, value); }

    public string StatusText => IsRunning ? "SCANNING..."
        : IsRepairBusy ? "REPAIRING..."
        : IsReporting ? "GENERATING REPORT..."
        : "IDLE";

    public string AppVersion => GetType().Assembly.GetName().Version?.ToString(3) ?? "unknown";
    public string AboutVersionText => $"system diagnostics & repair console  ·  v{AppVersion}";

    // ----- health gauge -----
    private bool _hasScore;
    public bool HasScore
    {
        get => _hasScore;
        private set
        {
            if (SetProperty(ref _hasScore, value))
            {
                OnPropertyChanged(nameof(HealthScoreText));
                OnPropertyChanged(nameof(HealthVerdict));
                OnPropertyChanged(nameof(HealthArc));
                OnPropertyChanged(nameof(RecommendationText));
            }
        }
    }

    public string HealthScoreText => HasScore ? HealthScore.ToString() : "--";

    private int _healthScore;
    public int HealthScore
    {
        get => _healthScore;
        private set
        {
            if (SetProperty(ref _healthScore, value))
            {
                OnPropertyChanged(nameof(HealthScoreText));
                OnPropertyChanged(nameof(HealthVerdict));
                OnPropertyChanged(nameof(HealthBrush));
                OnPropertyChanged(nameof(HealthArc));
            }
        }
    }

    public string HealthVerdict => HasScore ? Core.Diagnostics.HealthScore.Verdict(HealthScore) : "NO DATA";

    public Brush HealthBrush => new SolidColorBrush(
        HealthScore >= 75 ? Color.FromRgb(0x2E, 0xE6, 0xA6) :
        HealthScore >= 50 ? Color.FromRgb(0xF5, 0xB5, 0x44) :
                            Color.FromRgb(0xFF, 0x5C, 0x5C));

    /// <summary>Arc geometry for the circular gauge (0–100 → 0–360°, from the top).</summary>
    public Geometry HealthArc => BuildArc(HasScore ? HealthScore : 0);

    private static Geometry BuildArc(int score)
    {
        const double r = 52, cx = 64, cy = 64;
        double sweep = Math.Min(359.999, 360.0 * Math.Clamp(score, 0, 100) / 100.0);
        if (sweep <= 0) return Geometry.Empty;
        var start = PointOnCircle(cx, cy, r, -90);
        var end = PointOnCircle(cx, cy, r, -90 + sweep);
        var fig = new PathFigure { StartPoint = start, IsClosed = false };
        fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true));
        var g = new PathGeometry();
        g.Figures.Add(fig);
        g.Freeze();
        return g;
    }

    private static Point PointOnCircle(double cx, double cy, double r, double angleDeg)
    {
        double a = angleDeg * Math.PI / 180.0;
        return new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
    }

    // ----- recommendations -----
    private bool _hasRecommendations;
    public bool HasRecommendations
    {
        get => _hasRecommendations;
        private set
        {
            if (SetProperty(ref _hasRecommendations, value))
            {
                OnPropertyChanged(nameof(RecommendationText));
                AutoFixCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string RecommendationText
    {
        get
        {
            if (!HasScore) return "Run a scan to detect problems.";
            if (HasRecommendations)
                return $"{Repairs.Count(r => r.IsRecommended)} recommended fix(es) — review below.";

            // Score can be below 100 from warnings that have no one-click repair
            // (pending reboot, log activity, load). Say so instead of "looks clean".
            var warnings = _lastResults.Count(r => r.Status >= CheckStatus.Warning);
            if (warnings == 0) return "No repairs needed. System looks clean.";
            return warnings == 1
                ? "1 advisory warning — no auto-fix; a restart may be pending. See Diagnostics."
                : $"{warnings} advisory warnings — no auto-fix; a restart may be pending. See Diagnostics.";
        }
    }

    // ============================ SCAN ============================
    private async Task RunScanAsync()
    {
        Results.Clear();
        Log.Clear();
        _lastResults.Clear();
        Progress = 0;
        foreach (var c in Categories) c.Status = null;
        foreach (var r in Repairs) r.IsRecommended = false;
        HasScore = false;
        HealthScore = 0;
        IsRunning = true;
        ActiveTab = AppTab.Diagnostics;

        _cts = new CancellationTokenSource();
        var onResult = new Progress<CheckResult>(r =>
        {
            _lastResults.Add(r);
            Results.Add(new CheckCardViewModel(r));
            if (_categoryByName.TryGetValue(r.Category, out var cat)) cat.Status = r.Status;
        });
        var onLog = new Progress<string>(line => AppendLog(line));
        var onProgress = new Progress<double>(p => Progress = p * 100);

        try
        {
            await _runner.RunAllAsync(onResult, onLog, onProgress, _cts.Token);
            FinishScan();
        }
        catch (OperationCanceledException) { AppendLog("=== Scan cancelled ==="); }
        catch (Exception ex) { AppendLog($"=== Scan failed: {ex.Message} ==="); }
        finally
        {
            IsRunning = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void FinishScan()
    {
        HealthScore = Core.Diagnostics.HealthScore.Compute(_lastResults);
        HasScore = true;

        var recommended = _lastResults
            .SelectMany(r => r.RecommendedRepairs)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var rep in Repairs)
            rep.IsRecommended = recommended.Contains(rep.Id);

        HasRecommendations = recommended.Count > 0;
        OnPropertyChanged(nameof(RecommendationText));
        ExportCommand.RaiseCanExecuteChanged();

        AppendLog($"=== Health score: {HealthScore}/100 ({HealthVerdict}) ===");
        if (HasRecommendations)
            AppendLog($"=== {recommended.Count} fix(es) recommended — open REPAIR or click AUTO-FIX ===");
    }

    // ============================ REPAIRS ============================
    private async Task RunRepairAsync(RepairToolViewModel vm)
    {
        if (IsBusy) return;
        if (ConfirmHandler is { } confirm)
        {
            var msg = vm.Description + "\n\nThis MODIFIES your system. Continue?";
            if (!confirm($"Run repair — {vm.Title}", msg)) return;
        }
        await ExecuteRepairAsync(vm);
    }

    private async Task AutoFixAsync()
    {
        var todo = Repairs.Where(r => r.IsRecommended && r.Status != RepairStatus.Done).ToList();
        if (todo.Count == 0)
        {
            AppendLog("=== Nothing to auto-fix. Run a scan first. ===");
            return;
        }

        ActiveTab = AppTab.Repair;
        if (ConfirmHandler is { } confirm)
        {
            var list = string.Join("\n   • ", todo.Select(t => t.Title));
            if (!confirm("Auto-Fix recommended repairs",
                    $"These will run in order:\n\n   • {list}\n\nEach MODIFIES your system. Continue?"))
                return;
        }

        AppendLog("=== AUTO-FIX started ===");
        // Hold the busy flag across the WHOLE loop: if each repair toggled it,
        // there would be a window between two repairs where the scan / other
        // repair buttons re-enable and the user could start concurrent work.
        IsRepairBusy = true;
        try
        {
            foreach (var vm in todo)
            {
                var completed = await ExecuteRepairAsync(vm, manageBusy: false);
                if (!completed)
                {
                    AppendLog("=== AUTO-FIX stopped (cancelled) ===");
                    return;
                }
            }
        }
        finally
        {
            IsRepairBusy = false;
        }
        AppendLog("=== AUTO-FIX complete — re-run a scan to verify ===");
    }

    /// <summary>Runs one repair. Returns false when the user cancelled it, so a
    /// surrounding Auto-Fix loop stops instead of marching on to the next fix.</summary>
    private async Task<bool> ExecuteRepairAsync(RepairToolViewModel vm, bool manageBusy = true)
    {
        if (manageBusy) IsRepairBusy = true;
        vm.Status = RepairStatus.Running;
        vm.ResultSummary = string.Empty;
        AppendLog($"=== REPAIR: {vm.Title} ===");

        var onLog = new Progress<string>(l => AppendLog(l));
        _repairCts = new CancellationTokenSource();
        try
        {
            var result = await vm.Action.RunAsync(onLog, _repairCts.Token);
            vm.Status = result.Succeeded ? RepairStatus.Done : RepairStatus.Failed;
            vm.ResultSummary = result.Summary;
            AppendLog($"[{(result.Succeeded ? "OK" : "!!")}] {vm.Title}: {result.Summary}");
            return true;
        }
        catch (OperationCanceledException)
        {
            vm.Status = RepairStatus.Idle;
            vm.ResultSummary = "Cancelled.";
            AppendLog("[!] Repair cancelled.");
            return false;
        }
        catch (Exception ex)
        {
            vm.Status = RepairStatus.Failed;
            vm.ResultSummary = ex.Message;
            AppendLog($"[!!] {vm.Title} failed: {ex.Message}");
            return true;
        }
        finally
        {
            _repairCts?.Dispose();
            _repairCts = null;
            if (manageBusy) IsRepairBusy = false;
        }
    }

    // ============================ EXPORT ============================
    private Task ExportAsync()
    {
        try
        {
            var path = _exporter.Export(_lastResults, HealthScore);
            AppendLog($"=== Report exported: {path} ===");
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppendLog($"=== Export failed: {ex.Message} ===");
        }
        return Task.CompletedTask;
    }

    // ============================ BATTERY REPORT ============================
    private async Task BatteryReportAsync()
    {
        IsReporting = true;
        _reportCts = new CancellationTokenSource();
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ISG-Doctor", "reports");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"battery-{DateTime.Now:yyyyMMdd-HHmmss}.html");

            AppendLog("=== Generating battery report (powercfg /batteryreport) ===");
            var onLog = new Progress<string>(l => AppendLog(l));
            var result = await _proc.RunAsync(
                "powercfg.exe", $"/batteryreport /output \"{path}\"", onLog, _reportCts.Token,
                null, timeoutMs: 30000).ConfigureAwait(false);

            if (result.ExitCode == -2)
            {
                AppendLog("=== Battery report timed out ===");
                return;
            }

            if (File.Exists(path))
            {
                AppendLog($"=== Battery report saved: {path} ===");
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            else
            {
                AppendLog("=== No battery report produced (desktop system, or no battery) ===");
            }
        }
        catch (OperationCanceledException)
        {
            AppendLog("=== Battery report cancelled ===");
        }
        catch (Exception ex)
        {
            AppendLog($"=== Battery report failed: {ex.Message} ===");
        }
        finally
        {
            _reportCts?.Dispose();
            _reportCts = null;
            IsReporting = false;
        }
    }

    // ============================ MISC ============================

    /// <summary>All console lines go through here so the collection stays bounded.
    /// A long SFC/DISM run streams hundreds of lines; each one is a live TextBlock
    /// in a non-virtualizing ItemsControl, so an uncapped log is a memory leak.</summary>
    private const int MaxLogLines = 600;
    private void AppendLog(string line)
    {
        Log.Add(line);
        while (Log.Count > MaxLogLines) Log.RemoveAt(0);
    }

    private void Cancel()
    {
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _repairCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _reportCts?.Cancel(); } catch (ObjectDisposedException) { }
    }

    private void PrintBanner()
    {
        AppendLog($"ISG//DOCTOR  ::  system diagnostics & repair console   v{AppVersion}");
        AppendLog("------------------------------------------------------------");
        AppendLog("> booting diagnostic subsystems ............ ok");
        AppendLog("> loading WMI / CIM providers .............. ok");
        AppendLog("> elevation token ......................... ADMIN");
        AppendLog("> repair engine armed (gated) ............. ok");
        AppendLog("[ ready ]  RUN SCAN to probe the machine.  >_");
    }
}
