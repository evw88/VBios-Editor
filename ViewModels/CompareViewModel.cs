using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using colats.Services;
using Avalonia.Platform.Storage;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace colats.ViewModels;

public partial class CompareViewModel : ViewModelBase
{
    private readonly IVendorBackendResolver? _backendResolver;

    [ObservableProperty]
    private string _originalFilePath = "";

    [ObservableProperty]
    private string _modifiedFilePath = "";

    [ObservableProperty]
    private bool _hasResults = false;

    [ObservableProperty]
    private bool _isComparing = false;

    [ObservableProperty]
    private RomFileInfo? _originalResult;

    [ObservableProperty]
    private RomFileInfo? _modifiedResult;

    [ObservableProperty]
    private string _errorMessage = "";

    public CompareViewModel(IVendorBackendResolver backendResolver)
    {
        _backendResolver = backendResolver;
    }

    [RelayCommand]
    private async Task BrowseOriginalAsync()
    {
        var path = await PickRomFileAsync("Select Original ROM");
        if (path is not null)
        {
            OriginalFilePath = path;
            await CompareIfReadyAsync();
        }
    }

    [RelayCommand]
    private async Task BrowseModifiedAsync()
    {
        var path = await PickRomFileAsync("Select Modified ROM");
        if (path is not null)
        {
            ModifiedFilePath = path;
            await CompareIfReadyAsync();
        }
    }

    [RelayCommand]
    private async Task ExportCompareReportAsync()
    {
        if (OriginalResult is null || ModifiedResult is null)
        {
            ErrorMessage = "No comparison results to export.";
            return;
        }

        try
        {
            var window = GetMainWindow();
            if (window is null) return;

            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Comparison Report",
                DefaultExtension = "txt",
                SuggestedFileName = "compare_report",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("Text") { Patterns = new[] { "*.txt" } },
                    new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } }
                }
            });

            if (file is null) return;
            var localPath = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(localPath)) return;

            var sep = new string('-', 70);
            var text = $"ROM Comparison Report\n" +
                       $"=====================\n\n" +
                       $"Original: {OriginalResult.FilePath}\n" +
                       $"Modified: {ModifiedResult.FilePath}\n\n" +
                       $"{"Field",-20} {"Original",-25} {"Modified",-25}\n" +
                       $"{sep}\n" +
                       $"{"Vendor",-20} {OriginalResult.Vendor,-25} {ModifiedResult.Vendor,-25}\n" +
                       $"{"Version",-20} {OriginalResult.Version,-25} {ModifiedResult.Version,-25}\n" +
                       $"{"Size (bytes)",-20} {OriginalResult.FileSizeBytes,-25} {ModifiedResult.FileSizeBytes,-25}\n" +
                       $"{"Checksum",-20} {OriginalResult.Checksum,-25} {ModifiedResult.Checksum,-25}\n" +
                       $"{"Board ID",-20} {OriginalResult.BoardId,-25} {ModifiedResult.BoardId,-25}\n" +
                       $"{"Signature",-20} {OriginalResult.SignatureStatus,-25} {ModifiedResult.SignatureStatus,-25}\n";

            await File.WriteAllTextAsync(localPath, text);
            ErrorMessage = "";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Export failed: {ex.Message}";
        }
    }

    private async Task CompareIfReadyAsync()
    {
        if (string.IsNullOrEmpty(OriginalFilePath) || string.IsNullOrEmpty(ModifiedFilePath))
            return;

        if (_backendResolver is null)
        {
            ErrorMessage = "Backend resolver is not available.";
            return;
        }

        IsComparing = true;
        HasResults = false;
        ErrorMessage = "";

        try
        {
            var analysisService = _backendResolver.GetRomAnalysisService(Vendor.Unknown);

            OriginalResult = await analysisService.AnalyzeRomAsync(OriginalFilePath);

            var mod = await analysisService.AnalyzeRomAsync(ModifiedFilePath);
            ModifiedResult = mod;

            HasResults = true;
        }
        catch (NotSupportedException ex)
        {
            ErrorMessage = $"Unsupported vendor: {ex.Message}";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Comparison failed: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[CompareViewModel] CompareAsync failed: {ex}");
        }
        finally
        {
            IsComparing = false;
        }
    }

    private static async Task<string?> PickRomFileAsync(string title)
    {
        try
        {
            var window = GetMainWindow();
            if (window is null) return null;

            var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("ROM Files") { Patterns = new[] { "*.rom", "*.bin" } },
                    new FilePickerFileType("All Files") { Patterns = new[] { "*" } }
                }
            });

            if (files is null || files.Count == 0)
                return null;

            return files[0].TryGetLocalPath();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CompareViewModel] File dialog failed: {ex.Message}");
            return null;
        }
    }

    private static Window? GetMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;
        return null;
    }
}
