using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;

namespace colats.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    [ObservableProperty]
    private ViewModelBase? _currentView;

    public bool IsPaneOpen => true;

    // Status bar properties
    [ObservableProperty]
    private string _backendStatus = "Backends: Ready";

    [ObservableProperty]
    private string _selectedGpuStatus = "No GPU Selected";

    [ObservableProperty]
    private string _lastActionLog = "Awaiting commands...";

    [ObservableProperty]
    private string _logStatus = "0 Logs";

    // Active nav item tracking
    [ObservableProperty] private bool _isDashboardActive;
    [ObservableProperty] private bool _isConfigurationActive;
    [ObservableProperty] private bool _isServicesActive;
    [ObservableProperty] private bool _isAnalyzeActive;
    [ObservableProperty] private bool _isCompareActive;
    [ObservableProperty] private bool _isVbiosEditorActive;
    [ObservableProperty] private bool _isLogsActive;

    public MainWindowViewModel()
    {
        _currentView = (ViewModelBase?)ResolveViewModel<DashboardViewModel>()
                    ?? ResolveViewModel<ConfigurationViewModel>();
        IsDashboardActive = true;
    }

    [RelayCommand]
    private void NavigateToDashboard() => NavigateTo<DashboardViewModel>(() => IsDashboardActive = true);

    [RelayCommand]
    private void NavigateToConfiguration() => NavigateTo<ConfigurationViewModel>(() => IsConfigurationActive = true);

    [RelayCommand]
    private void NavigateToServices() => NavigateTo<ServicesViewModel>(() => IsServicesActive = true);

    [RelayCommand]
    private void NavigateToAnalyze() => NavigateTo<AnalyzeViewModel>(() => IsAnalyzeActive = true);

    [RelayCommand]
    private void NavigateToCompare() => NavigateTo<CompareViewModel>(() => IsCompareActive = true);

    [RelayCommand]
    private void NavigateToLogs() => NavigateTo<LogsViewModel>(() => IsLogsActive = true);

    [RelayCommand]
    private void NavigateToVbiosEditor() => NavigateTo<EditorViewModel>(() => IsVbiosEditorActive = true);

    private void NavigateTo<T>(Action setActive) where T : ViewModelBase
    {
        var vm = ResolveViewModel<T>();
        if (vm is not null)
        {
            ResetActiveStates();
            setActive();
            CurrentView = vm;
        }
        else
        {
            LastActionLog = $"Error: Could not create {typeof(T).Name}";
        }
    }

    private void ResetActiveStates()
    {
        IsDashboardActive = false;
        IsConfigurationActive = false;
        IsServicesActive = false;
        IsAnalyzeActive = false;
        IsCompareActive = false;
        IsVbiosEditorActive = false;
        IsLogsActive = false;
    }

    /// <summary>
    /// Safely resolves a ViewModel from the DI container.
    /// Returns null instead of throwing if the container or service is unavailable.
    /// </summary>
    private static T? ResolveViewModel<T>() where T : ViewModelBase
    {
        try
        {
            return App.Services?.GetService(typeof(T)) as T;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainWindowViewModel] DI resolution failed for {typeof(T).Name}: {ex.Message}");
            return null;
        }
    }
}
