using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using colats.Models;
using colats.Services;
using System;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Threading.Tasks;
using System.Linq;
using System.IO;

namespace colats.ViewModels;

public partial class ConfigurationViewModel : ViewModelBase
{
    private readonly IHardwareSnapshotService? _hardwareService;

    [ObservableProperty]
    private PcConfigurationSnapshot _snapshot = new();

    [ObservableProperty]
    private ObservableCollection<DetectionLogEntry> _detectionLogs = new();

    [ObservableProperty]
    private bool _isScanning = false;

    [ObservableProperty]
    private string _errorMessage = "";

    // Badges
    [ObservableProperty]
    private bool _hasNvidia = false;

    [ObservableProperty]
    private bool _hasAmd = false;

    [ObservableProperty]
    private bool _hasIntegratedGpu = false;

    public ConfigurationViewModel(IHardwareSnapshotService hardwareService)
    {
        _hardwareService = hardwareService;
        RefreshAsync().SafeFireAndForget(
            onError: ex => ErrorMessage = $"Initial scan failed: {ex.Message}",
            operationName: "ConfigurationViewModel.InitialRefresh");
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (_hardwareService is null)
        {
            ErrorMessage = "Hardware detection service is not available.";
            return;
        }

        IsScanning = true;
        ErrorMessage = "";

        try
        {
            DetectionLogs.Clear();
            DetectionLogs.Add(new DetectionLogEntry { Step = "Scan Started", Message = "Initializing hardware detection...", Status = "Info" });

            var result = await _hardwareService.CaptureSnapshotAsync();

            Snapshot = result.Snapshot;
            foreach (var log in result.Logs)
            {
                DetectionLogs.Add(log);
            }

            UpdateBadges();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Hardware scan failed: {ex.Message}";
            DetectionLogs.Add(new DetectionLogEntry { Step = "Fatal", Status = "Error", Message = ex.Message });
            System.Diagnostics.Debug.WriteLine($"[ConfigurationViewModel] RefreshAsync failed: {ex}");
        }
        finally
        {
            // Always reset the busy flag so the UI is never stuck.
            IsScanning = false;
        }
    }

    private void UpdateBadges()
    {
        HasNvidia = Snapshot.Gpus.Any(g => g.Vendor == "NVIDIA");
        HasAmd = Snapshot.Gpus.Any(g => g.Vendor == "AMD");
        HasIntegratedGpu = Snapshot.Gpus.Any(g => !g.IsDiscrete);
    }

    [RelayCommand]
    private async Task CopySummaryAsync()
    {
        try
        {
            var window = GetMainWindow();
            if (window is null) return;

            var text = $"Computer: {Snapshot.System.ComputerName}\n" +
                       $"OS: {Snapshot.System.OsName} {Snapshot.System.OsVersion}\n" +
                       $"CPU: {Snapshot.Cpu.Model}\n" +
                       $"GPUs: {Snapshot.Gpus.Count} detected\n" +
                       $"Memory: {Snapshot.MemoryModules.Count} modules\n" +
                       $"Scan: {Snapshot.ScanDuration.TotalSeconds:F1}s";
            var clipboard = window.Clipboard;
            if (clipboard is not null)
            {
                await clipboard.SetTextAsync(text);
                await clipboard.FlushAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ConfigurationViewModel] CopySummary failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ExportJsonAsync()
    {
        try
        {
            var window = GetMainWindow();
            if (window is null) return;

            var file = await window.StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = "Export Configuration as JSON",
                DefaultExtension = "json",
                SuggestedFileName = $"config_{Snapshot.System.ComputerName}_{DateTime.Now:yyyyMMdd}",
                FileTypeChoices = new[]
                {
                    new Avalonia.Platform.Storage.FilePickerFileType("JSON") { Patterns = new[] { "*.json" } }
                }
            });

            if (file is null) return;
            var localPath = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(localPath)) return;

            var json = JsonSerializer.Serialize(Snapshot, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(localPath, json);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Export failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ViewRawInfo()
    {
        // Simple display of raw snapshot data in output
        var raw = JsonSerializer.Serialize(Snapshot, new JsonSerializerOptions { WriteIndented = true });
        System.Diagnostics.Debug.WriteLine($"[ConfigurationViewModel] Raw Snapshot:\n{raw}");
    }

    private static Avalonia.Controls.Window? GetMainWindow()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;
        return null;
    }
}
