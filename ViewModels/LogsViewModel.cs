using CommunityToolkit.Mvvm.ComponentModel;
using colats.Services;
using colats.Models;
using System.Collections.ObjectModel;

namespace colats.ViewModels;

public partial class LogsViewModel : ViewModelBase
{
    [ObservableProperty]
    private ObservableCollection<DetectionLogEntry> _logs;

    public LogsViewModel(IOperationLogService logService)
    {
        // Now uses the interface-exposed Logs property — no unsafe downcast.
        Logs = logService.Logs;
    }
}
