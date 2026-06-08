using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCL.Core.Models;
using SCL.Core.Services;

namespace SCL.UI.ViewModels;

public partial class LogsPageViewModel : ViewModelBase
{
    private readonly LogService _log;
    public LogService LogService => _log;

    public ObservableCollection<LogEntry> LogEntries => _log.Logs;

    public LogsPageViewModel(LogService log)
    {
        _log = log;
    }

    [RelayCommand]
    private void ClearLogs()
    {
        _log.Clear();
    }
}
