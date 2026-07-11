using System;
using System.Collections.ObjectModel;
using Avalonia.Threading;
using colats.Models;

namespace colats.Services;

public class GlobalLogService : IOperationLogService
{
    /// <summary>
    /// Thread-safe observable log collection. All mutations are dispatched
    /// to the UI thread because ObservableCollection is not thread-safe
    /// and the UI binds directly to this collection.
    /// </summary>
    public ObservableCollection<DetectionLogEntry> Logs { get; } = new();

    public void LogInfo(string message) => AddLog("Info", message);
    public void LogWarning(string message) => AddLog("Warning", message);
    public void LogError(string message) => AddLog("Error", message);

    private void AddLog(string status, string message)
    {
        var entry = new DetectionLogEntry
        {
            Status = status,
            Message = message,
            Step = "Global",
            Timestamp = DateTime.Now
        };

        // Dispatch to UI thread. If we're already on the UI thread, execute
        // synchronously. If we're on a background thread (ProcessRunner,
        // HardwareSnapshotService, etc.), post to the dispatcher.
        if (Dispatcher.UIThread.CheckAccess())
        {
            Logs.Add(entry);
        }
        else
        {
            Dispatcher.UIThread.Post(() => Logs.Add(entry));
        }
    }
}
