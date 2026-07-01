using System.IO;
using System.Windows;
using System.Windows.Threading;
using ISGDoctor.Core.Abstractions;
using ISGDoctor.Core.Diagnostics;
using ISGDoctor.App.Services;
using ISGDoctor.App.ViewModels;
using ISGDoctor.Diagnostics.Checks;
using ISGDoctor.Diagnostics.Infrastructure;
using ISGDoctor.Diagnostics.Repairs;
using Microsoft.Extensions.DependencyInjection;

namespace ISGDoctor.App;

public partial class App : Application
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        WireGlobalExceptionHandlers();

        var sc = new ServiceCollection();
        ConfigureServices(sc);
        _services = sc.BuildServiceProvider();

        var window = _services.GetRequiredService<MainWindow>();
        window.Show();
    }

    private static void ConfigureServices(IServiceCollection s)
    {
        // Infrastructure
        s.AddSingleton<IProcessRunner, ProcessRunner>();

        // Diagnostic checks (read-only). Order is set by each check's Order property.
        s.AddSingleton<IDiagnosticCheck, SystemInfoCheck>();
        s.AddSingleton<IDiagnosticCheck, WindowsHealthCheck>();
        s.AddSingleton<IDiagnosticCheck, DiskCheck>();
        s.AddSingleton<IDiagnosticCheck, PerformanceCheck>();
        s.AddSingleton<IDiagnosticCheck, SecurityCheck>();
        s.AddSingleton<IDiagnosticCheck, NetworkCheck>();
        s.AddSingleton<IDiagnosticCheck, DriversCheck>();
        s.AddSingleton<IDiagnosticCheck, BatteryCheck>();
        s.AddSingleton<IDiagnosticCheck, EventLogCheck>();
        s.AddSingleton<IDiagnosticCheck, CleanupCheck>();

        // Repair actions (write — each gated + confirmed in the UI).
        s.AddSingleton<IRepairAction, DismRestoreHealthRepair>();
        s.AddSingleton<IRepairAction, SfcScanNowRepair>();
        s.AddSingleton<IRepairAction, ComponentCleanupRepair>();
        s.AddSingleton<IRepairAction, ClearTempRepair>();
        s.AddSingleton<IRepairAction, FlushDnsRepair>();
        s.AddSingleton<IRepairAction, ResetWinsockRepair>();
        s.AddSingleton<IRepairAction, ResetUpdateCacheRepair>();

        // Orchestration + UI
        s.AddSingleton<DiagnosticRunner>();
        s.AddSingleton<ReportExporter>();
        s.AddSingleton<MainViewModel>();
        s.AddSingleton<MainWindow>();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    private void WireGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log("AppDomain", args.ExceptionObject as Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log("UnobservedTask", args.Exception);
            args.SetObserved();
        };
    }

    private void OnDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log("Dispatcher", e.Exception);
        MessageBox.Show(
            "An unexpected error occurred. The app will keep running.\n\n" + e.Exception.Message,
            "ISG-Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true; // keep the app alive
    }

    private static void Log(string source, Exception? ex)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ISG-Doctor", "logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "errors.log"),
                $"{DateTimeOffset.Now:O} [{source}] {ex}\n");
        }
        catch { /* logging must never throw */ }
    }
}
