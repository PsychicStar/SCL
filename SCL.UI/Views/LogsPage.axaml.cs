using Avalonia.Controls;
using Avalonia.Input;
using SCL.Core.Models;
using SCL.UI.ViewModels;

namespace SCL.UI.Views;

public partial class LogsPage : UserControl
{
    public LogsPage()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private async void LogItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Grid grid && grid.DataContext is LogEntry entry)
        {
            await TextCopy.ClipboardService.SetTextAsync(
                $"[{entry.Timestamp:HH:mm:ss}] {entry.Message}");
        }
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is LogsPageViewModel vm)
        {
            vm.LogService.OnLogAdded += entry =>
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    var listBox = this.FindControl<ListBox>("LogListBox");
                    if (listBox != null && listBox.ItemCount > 0)
                        listBox.ScrollIntoView(listBox.ItemCount - 1);
                });
            };
        }
    }
}
