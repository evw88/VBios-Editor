using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using colats.Services;
using System;
using System.Threading.Tasks;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia;
using Avalonia.Platform.Storage;
namespace colats.ViewModels;

public partial class ServicesViewModel : ViewModelBase
{
    private readonly IGpuDiscoveryService? _gpuDiscoveryService;
    private readonly IVendorBackendResolver? _backendResolver;
    private readonly IHashService? _hashService;

    [ObservableProperty]
    private ObservableCollection<GpuAdapterInfo> _detectedGpus = new();

    [ObservableProperty]
    private GpuAdapterInfo? _selectedGpu;

    [ObservableProperty]
    private string _backupPath = "";

    [ObservableProperty]
    private string _backupStatus = "Ready";

    [ObservableProperty]
    private string _flashRomPath = "";

    [ObservableProperty]
    private string _flashStatus = "Ready";

    [ObservableProperty]
    private string _flashConfirmationText = "";

    [ObservableProperty]
    private bool _isBusy = false;

    [ObservableProperty]
    private string _backupResultHash = "";

    [ObservableProperty]
    private string _errorMessage = "";

    // Vendor Dashboard Stats
    [ObservableProperty]
    private int _nvidiaAdapterCount = 0;

    [ObservableProperty]
    private int _amdAdapterCount = 0;

    [ObservableProperty]
    private string _nvFlashStatus = "Ready";

    [ObservableProperty]
    private string _amdVbFlashStatus = "Ready";

    [ObservableProperty]
    private string _driverStatus = "OK";

    [ObservableProperty]
    private string _consoleOutput = "";

    [ObservableProperty]
    private string _consoleInput = "";

    public ServicesViewModel(
        IGpuDiscoveryService gpuDiscoveryService,
        IVendorBackendResolver backendResolver,
        IHashService hashService)
    {
        _gpuDiscoveryService = gpuDiscoveryService;
        _backendResolver = backendResolver;
        _hashService = hashService;

        LoadGpusAsync().SafeFireAndForget(
            onError: ex => ErrorMessage = $"GPU discovery failed: {ex.Message}",
            operationName: "ServicesViewModel.LoadGpus");
    }

    private async Task LoadGpusAsync()
    {
        if (_gpuDiscoveryService is null)
        {
            ErrorMessage = "GPU discovery service is not available.";
            return;
        }

        IsBusy = true;
        ErrorMessage = "";

        try
        {
            var gpus = await _gpuDiscoveryService.DiscoverGpusAsync();
            foreach (var g in gpus) DetectedGpus.Add(g);

            NvidiaAdapterCount = DetectedGpus.Count(g => g.Vendor == Vendor.Nvidia);
            AmdAdapterCount = DetectedGpus.Count(g => g.Vendor == Vendor.Amd);

            SelectedGpu = DetectedGpus.FirstOrDefault();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to discover GPUs: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[ServicesViewModel] LoadGpusAsync failed: {ex}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task BrowseBackupPathAsync()
    {
        var window = GetMainWindow();
        if (window is null) return;

        var defaultName = $"backup_{DateTime.Now:yyyyMMdd_HHmmss}.rom";
        var file = await window.StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "Select Backup Location",
            DefaultExtension = "rom",
            SuggestedFileName = defaultName,
            FileTypeChoices = new[]
            {
                new Avalonia.Platform.Storage.FilePickerFileType("ROM Files") { Patterns = new[] { "*.rom", "*.bin" } }
            }
        });

        if (file is not null)
        {
            var path = file.TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                BackupPath = path;
            }
        }
    }

    [RelayCommand]
    private async Task BrowseFlashRomPathAsync()
    {
        var window = GetMainWindow();
        if (window is null) return;

        var files = await window.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Select ROM to Flash",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new Avalonia.Platform.Storage.FilePickerFileType("ROM Files") { Patterns = new[] { "*.rom", "*.bin" } },
                new Avalonia.Platform.Storage.FilePickerFileType("All Files") { Patterns = new[] { "*" } }
            }
        });

        if (files is not null && files.Count > 0)
        {
            var path = files[0].TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                FlashRomPath = path;
            }
        }
    }

    private static Avalonia.Controls.Window? GetMainWindow()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;
        return null;
    }

    [RelayCommand]
    private async Task StartBackupAsync()
    {
        if (SelectedGpu is null)
        {
            BackupStatus = "Error: No GPU selected.";
            return;
        }

        if (_backendResolver is null)
        {
            BackupStatus = "Error: Backend resolver not available.";
            return;
        }

        IsBusy = true;
        BackupStatus = "Starting...";
        BackupResultHash = "";
        ConsoleOutput = "";

        if (string.IsNullOrEmpty(BackupPath))
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            BackupPath = System.IO.Path.Combine(desktop, $"backup_{DateTime.Now:yyyyMMdd_HHmmss}.rom");
        }

        try
        {
            var backupService = _backendResolver.GetBackupService(SelectedGpu.Vendor);
            var result = await backupService.BackupRomAsync(SelectedGpu, BackupPath, status => 
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => 
                {
                    BackupStatus = status;
                    ConsoleOutput += status + "\n";
                });
            });

            if (result.Success)
            {
                if (_hashService is not null)
                    BackupResultHash = await _hashService.ComputeSha256Async(result.FilePath);
                Avalonia.Threading.Dispatcher.UIThread.Post(() => BackupStatus = "Completed Successfully");
            }
            else
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => BackupStatus = $"Failed: {result.ErrorMessage ?? "Unknown error"}");
            }
        }
        catch (NotSupportedException ex)
        {
            BackupStatus = $"Unsupported: {ex.Message}";
        }
        catch (Exception ex)
        {
            BackupStatus = $"Error: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[ServicesViewModel] StartBackupAsync failed: {ex}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanFlash))]
    private async Task StartFlashAsync()
    {
        if (SelectedGpu is null)
        {
            FlashStatus = "Error: No GPU selected.";
            return;
        }

        if (string.IsNullOrEmpty(FlashRomPath))
        {
            FlashStatus = "Error: No ROM file selected.";
            return;
        }

        if (_backendResolver is null)
        {
            FlashStatus = "Error: Backend resolver not available.";
            return;
        }

        IsBusy = true;
        FlashStatus = "Starting...";
        ConsoleOutput = "";

        try
        {
            var flashService = _backendResolver.GetFlashService(SelectedGpu.Vendor);
            var result = await flashService.FlashRomAsync(SelectedGpu, FlashRomPath, status => 
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => 
                {
                    FlashStatus = status;
                    ConsoleOutput += status + "\n";
                });
            });

            if (result.Success)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => FlashStatus = "Flash Completed Successfully. Please Reboot.");
            }
            else
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => FlashStatus = $"Flash Failed: {result.ErrorMessage ?? "Unknown error"}");
            }
        }
        catch (NotSupportedException ex)
        {
            FlashStatus = $"Unsupported: {ex.Message}";
        }
        catch (Exception ex)
        {
            FlashStatus = $"Error: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[ServicesViewModel] StartFlashAsync failed: {ex}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanFlash() => FlashConfirmationText == "FLASH VBIOS";

    partial void OnFlashConfirmationTextChanged(string value)
    {
        StartFlashCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void SendConsoleInput()
    {
        if (string.IsNullOrEmpty(ConsoleInput)) return;
        ConsoleOutput += $"> {ConsoleInput}\n";
        ConsoleInput = "";
    }

    [RelayCommand]
    private void ClearConsole()
    {
        ConsoleOutput = "";
    }
}
