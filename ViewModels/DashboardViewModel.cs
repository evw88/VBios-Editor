using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using colats.Services;
using System.Threading.Tasks;
using System.Linq;
using System;

namespace colats.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    private readonly IHardwareSnapshotService? _hardwareService;

    [ObservableProperty]
    private string _computerName = "Scanning...";

    [ObservableProperty]
    private string _osVersion = "Scanning...";

    [ObservableProperty]
    private int _nvidiaCount = 0;

    [ObservableProperty]
    private int _amdCount = 0;

    [ObservableProperty]
    private string _nvFlashStatus = "Mock Backend";

    [ObservableProperty]
    private string _amdFlashStatus = "Mock Backend";

    [ObservableProperty]
    private string _errorMessage = "";

    public DashboardViewModel(IHardwareSnapshotService hardwareService)
    {
        _hardwareService = hardwareService;
        LoadSummaryAsync().SafeFireAndForget(
            onError: ex => ErrorMessage = $"Hardware scan failed: {ex.Message}",
            operationName: "DashboardViewModel.LoadSummary");
    }

    private async Task LoadSummaryAsync()
    {
        if (_hardwareService is null)
        {
            ComputerName = "Unavailable";
            OsVersion = "Hardware service not configured";
            return;
        }

        try
        {
            var result = await _hardwareService.CaptureSnapshotAsync();
            ComputerName = result.Snapshot.System.ComputerName;
            OsVersion = result.Snapshot.System.OsVersion;
            NvidiaCount = result.Snapshot.Gpus.Count(g => g.Vendor == "NVIDIA");
            AmdCount = result.Snapshot.Gpus.Count(g => g.Vendor == "AMD");
        }
        catch (Exception ex)
        {
            ComputerName = "Detection Failed";
            OsVersion = "See error below";
            ErrorMessage = $"Hardware detection error: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[DashboardViewModel] LoadSummary failed: {ex}");
        }
    }

    private MainWindowViewModel? GetMainWindow() => App.Services?.GetService(typeof(MainWindowViewModel)) as MainWindowViewModel;

    [RelayCommand]
    private void ScanPc() => GetMainWindow()?.NavigateToConfigurationCommand.Execute(null);

    [RelayCommand]
    private void GoToServices() => GetMainWindow()?.NavigateToServicesCommand.Execute(null);

    [RelayCommand]
    private void GoToAnalyze() => GetMainWindow()?.NavigateToAnalyzeCommand.Execute(null);

    [RelayCommand]
    private void GoToLogs() => GetMainWindow()?.NavigateToLogsCommand.Execute(null);
}
