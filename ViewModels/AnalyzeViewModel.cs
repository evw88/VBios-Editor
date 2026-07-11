using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using colats.Services;
using Avalonia.Platform.Storage;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace colats.ViewModels;

public partial class AnalyzeViewModel : ViewModelBase
{
    private readonly IVendorBackendResolver? _backendResolver;

    [ObservableProperty]
    private string _selectedFilePath = "";

    [ObservableProperty]
    private bool _isAnalyzing = false;

    [ObservableProperty]
    private bool _hasResults = false;

    [ObservableProperty]
    private RomFileInfo? _result;

    [ObservableProperty]
    private string _errorMessage = "";

    public AnalyzeViewModel(IVendorBackendResolver backendResolver)
    {
        _backendResolver = backendResolver;
    }

    [RelayCommand]
    private async Task BrowseFileAsync()
    {
        if (_backendResolver is null)
        {
            ErrorMessage = "Backend resolver is not available.";
            return;
        }

        try
        {
            var window = GetMainWindow();
            if (window is null)
            {
                ErrorMessage = "Cannot open file dialog: no main window.";
                return;
            }

            var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select ROM File",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("ROM Files") { Patterns = new[] { "*.rom", "*.bin" } },
                    new FilePickerFileType("All Files") { Patterns = new[] { "*" } }
                }
            });

            if (files is null || files.Count == 0)
                return;

            var path = files[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(path))
                return;

            SelectedFilePath = path;
            IsAnalyzing = true;
            HasResults = false;
            ErrorMessage = "";

            var analysisService = _backendResolver.GetRomAnalysisService(Vendor.Unknown);
            Result = await analysisService.AnalyzeRomAsync(SelectedFilePath);
            HasResults = true;
        }
        catch (NotSupportedException ex)
        {
            ErrorMessage = $"Unsupported vendor: {ex.Message}";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Analysis failed: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[AnalyzeViewModel] BrowseFileAsync failed: {ex}");
        }
        finally
        {
            IsAnalyzing = false;
        }
    }

    [RelayCommand]
    private async Task ExportReportAsync()
    {
        if (Result is null)
        {
            ErrorMessage = "No analysis results to export.";
            return;
        }

        try
        {
            var window = GetMainWindow();
            if (window is null) return;

            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Analysis Report",
                DefaultExtension = "json",
                SuggestedFileName = $"analysis_{Path.GetFileNameWithoutExtension(Result.FilePath)}",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } },
                    new FilePickerFileType("Text") { Patterns = new[] { "*.txt" } }
                }
            });

            if (file is null) return;

            var localPath = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(localPath)) return;

            if (localPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var json = JsonSerializer.Serialize(Result, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(localPath, json);
            }
            else
            {
                var text = $"ROM Analysis Report\n" +
                           $"===================\n" +
                           $"File: {Result.FilePath}\n" +
                           $"Vendor: {Result.Vendor}\n" +
                           $"Architecture: {Result.ArchitectureFamily}\n" +
                           $"Version: {Result.Version}\n" +
                           $"Size: {Result.FileSizeBytes} bytes\n" +
                           $"Checksum: {Result.Checksum}\n" +
                           $"UEFI: {Result.HasUefi}\n" +
                           $"Board ID: {Result.BoardId}\n" +
                           $"Subsystem ID: {Result.SubsystemId}\n" +
                           $"Signature: {Result.SignatureStatus}\n";
                await File.WriteAllTextAsync(localPath, text);
            }

            ErrorMessage = ""; // Clear any previous error
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Export failed: {ex.Message}";
        }
    }

    private static Window? GetMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;
        return null;
    }
}
