using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using colats.ViewModels;
using colats.Views;
using colats.Services;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace colats;

public partial class App : Application
{
    public static IServiceProvider? Services { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        try
        {
            var services = new ServiceCollection();

            // Register Services
            services.AddSingleton<IGpuDiscoveryService, WindowsGpuDiscoveryService>();

            // GPU Device Database (updatable)
            services.AddSingleton(sp =>
            {
                var db = GpuDeviceDatabase.LoadBundled();
                return db;
            });

            // Register Vendor Services
            services.AddSingleton<IVbiosBackupService, RealNvidiaBackupService>();
            services.AddSingleton<IVbiosBackupService, RealAmdBackupService>();
            services.AddSingleton<IVbiosFlashService, RealNvidiaFlashService>();
            services.AddSingleton<IVbiosFlashService, RealAmdFlashService>();
            
            services.AddSingleton<IRomAnalysisService>(sp => new BasicRomAnalysisService(sp.GetRequiredService<IHashService>(), sp.GetRequiredService<IProcessRunner>()));
            services.AddSingleton<IRomAnalysisService, AmdMockRomAnalysisService>();

            // Register Resolver
            services.AddSingleton<IVendorBackendResolver, VendorBackendResolver>();

            services.AddSingleton<IHashService, RealHashService>();

            // vBIOS Editor module
            services.AddSingleton<IRomLoaderService, RomLoaderService>();
            services.AddSingleton<IRomProfileDetector>(sp => new RomProfileDetector(sp.GetRequiredService<GpuDeviceDatabase>()));
            services.AddSingleton<IVbiosEditorService>(sp => new VbiosEditorService(
                sp.GetRequiredService<IRomLoaderService>(),
                sp.GetRequiredService<IRomProfileDetector>(),
                sp.GetRequiredService<GpuDeviceDatabase>()));
            services.AddSingleton<IHardwareSnapshotService, WindowsHardwareSnapshotService>();
            services.AddSingleton<IOperationLogService, GlobalLogService>();

            // Register ProcessRunner as a single shared instance for both interfaces.
            // Previously this created two separate instances which was wasteful and inconsistent.
            services.AddSingleton<ProcessRunner>();
            services.AddSingleton<IProcessRunner>(sp => sp.GetRequiredService<ProcessRunner>());
            services.AddSingleton<IBackendAvailabilityService>(sp => sp.GetRequiredService<ProcessRunner>());

            // Register ViewModels
            services.AddSingleton<MainWindowViewModel>();
            services.AddTransient<DashboardViewModel>();
            services.AddTransient<LogsViewModel>();
            services.AddTransient<AnalyzeViewModel>();
            services.AddTransient<EditorViewModel>();
            services.AddTransient<CompareViewModel>();
            services.AddTransient<HexViewModel>();
            services.AddTransient<ExportViewModel>();
            services.AddTransient<ServicesViewModel>();
            services.AddTransient<ConfigurationViewModel>();
            services.AddTransient<VbiosEditorViewModel>();

            Services = services.BuildServiceProvider();

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = new MainWindow
                {
                    DataContext = Services.GetRequiredService<MainWindowViewModel>(),
                };
            }
        }
        catch (Exception ex)
        {
            // If DI setup or window creation fails, log it before the process dies.
            System.Diagnostics.Debug.WriteLine($"[App] FATAL startup failure: {ex}");
            var logPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
            try { System.IO.File.AppendAllText(logPath, $"[{DateTime.UtcNow:O}] Startup crash: {ex}\n"); } catch { }
            throw; // Let the global handler in Program.Main catch this.
        }

        base.OnFrameworkInitializationCompleted();
    }
}