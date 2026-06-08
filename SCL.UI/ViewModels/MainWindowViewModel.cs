using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using SCL.UI.Models;
using SCL.UI.Services;

namespace SCL.UI.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    [ObservableProperty]
    private ObservableCollection<NavigationItem> _navigationItems = [];

    [ObservableProperty]
    private NavigationItem? _selectedItem;

    [ObservableProperty]
    private ViewModelBase? _currentPage;

    public ToastService ToastService { get; }

    private readonly IServiceProvider _serviceProvider;

    public MainWindowViewModel(IServiceProvider serviceProvider, ToastService toastService)
    {
        _serviceProvider = serviceProvider;
        ToastService = toastService;

        NavigationItems =
        [
            new() { Title = "首页", ViewModelType = typeof(HomePageViewModel) },
            new() { Title = "下载中心", ViewModelType = typeof(DownloadPageViewModel) },
            new() { Title = "实例管理", ViewModelType = typeof(InstancesPageViewModel) },
            new() { Title = "运行日志", ViewModelType = typeof(LogsPageViewModel) },
            new() { Title = "设置", ViewModelType = typeof(SettingsPageViewModel) }
        ];

        SelectedItem = NavigationItems[0];
    }

    partial void OnSelectedItemChanged(NavigationItem? value)
    {
        if (value != null)
        {
            CurrentPage = (ViewModelBase)_serviceProvider.GetRequiredService(value.ViewModelType);
        }
    }
}
