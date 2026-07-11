using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Threading.Tasks;

namespace colats.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
}

/// <summary>
/// Extension methods for safe async patterns in ViewModels.
/// Prevents unobserved task exceptions from crashing the process.
/// </summary>
public static class TaskExtensions
{
    /// <summary>
    /// Safely observes a fire-and-forget task. Logs exceptions instead of
    /// letting them become unobserved (which can crash the process).
    /// Use this ONLY for constructor-initiated loads where you cannot await.
    /// </summary>
    public static async void SafeFireAndForget(this Task task, Action<Exception>? onError = null, string? operationName = null)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Cancellation is not an error.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[SafeFireAndForget] {operationName ?? "Unknown"}: {ex.GetType().Name}: {ex.Message}");
            onError?.Invoke(ex);
        }
    }
}
