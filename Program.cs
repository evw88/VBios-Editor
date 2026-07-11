using Avalonia;
using System;
using System.IO;
using System.Threading.Tasks;

using System.Runtime.InteropServices;

namespace colats;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Global safety net: catch anything that escapes all other handlers.
        AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
        {
            var ex = e.ExceptionObject as Exception;
            LogFatal("AppDomain.UnhandledException", ex);
        };

        TaskScheduler.UnobservedTaskException += (sender, e) =>
        {
            // Prevent process termination from fire-and-forget tasks.
            // The exception is logged but the process continues.
            LogFatal("TaskScheduler.UnobservedTaskException", e.Exception);
            e.SetObserved();
        };

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            LogFatal("Program.Main", ex);
            throw; // Re-throw so the OS sees the exit code.
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();

    /// <summary>
    /// Last-resort crash logger. Writes to a file next to the executable
    /// because at this point the UI, DI container, and logging service may
    /// all be dead.
    /// </summary>
    private static void LogFatal(string source, Exception? ex)
    {
        try
        {
            var timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var message = $"[{timestamp}] FATAL ({source}): {ex?.GetType().Name}: {ex?.Message}\n{ex?.StackTrace}\n\n";
            var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
            File.AppendAllText(logPath, message);

            System.Diagnostics.Debug.WriteLine(message);
        }
        catch
        {
            // If we can't even write a log file, there's nothing left to do.
        }
    }
}
