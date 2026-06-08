using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCL.Core.Models;
using SCL.Core.Services;

namespace SCL.UI.ViewModels;

public partial class SettingsPageViewModel : ViewModelBase
{
    private readonly ConfigService _config;
    private readonly JavaService _java;

    [ObservableProperty]
    private ObservableCollection<JavaInfo> _detectedJavas = [];

    [ObservableProperty]
    private JavaInfo? _selectedJava;

    [ObservableProperty]
    private string _minecraftDir = string.Empty;

    [ObservableProperty]
    private string _username = "Player";

    [ObservableProperty]
    private int _maxMemoryMb = 4096;

    [ObservableProperty]
    private string _themeName = "Dark";

    public bool IsDarkTheme
    {
        get => ThemeName == "Dark";
        set
        {
            var newTheme = value ? "Dark" : "Light";
            if (ThemeName == newTheme) return;

            ThemeName = newTheme;
            _config.Config.Theme = ThemeName;
            _config.Save();
            OnPropertyChanged(nameof(IsDarkTheme));
            ApplyTheme();
        }
    }

    [ObservableProperty]
    private string _statusText = string.Empty;

    public double MemoryGb => MaxMemoryMb / 1024.0;
    public string MemoryDisplay => $"{MemoryGb:F1} GB";

    partial void OnMaxMemoryMbChanged(int value)
    {
        OnPropertyChanged(nameof(MemoryDisplay));
    }

    public SettingsPageViewModel(ConfigService config, JavaService java)
    {
        _config = config;
        _java = java;

        MinecraftDir = config.Config.MinecraftDir;
        Username = config.Config.Username;
        MaxMemoryMb = config.Config.MaxMemoryMb;
        ThemeName = config.Config.Theme;

        _java.RefreshJavas();
        DetectAllJava();
    }

    private void DetectAllJava()
    {
        var all = _java.FindAllJava();

        DetectedJavas = new ObservableCollection<JavaInfo>(all);

        if (!string.IsNullOrEmpty(_config.Config.JavaPath))
        {
            var saved = all.FirstOrDefault(j =>
                string.Equals(j.Path, _config.Config.JavaPath, StringComparison.OrdinalIgnoreCase));
            if (saved != null)
            {
                SelectedJava = saved;
                return;
            }

            // User has a custom Java path not in detected list - add it
            var customInfo = new JavaInfo
            {
                Path = _config.Config.JavaPath,
                Version = "自定义",
                MajorVersion = 0,
                Vendor = "手动指定"
            };
            DetectedJavas.Insert(0, customInfo);
            SelectedJava = customInfo;
            return;
        }

        if (all.Count > 0)
            SelectedJava = all[0];
    }

    [RelayCommand]
    private void Save()
    {
        _config.Config.JavaPath = SelectedJava?.Path ?? string.Empty;
        _config.SetMinecraftDir(MinecraftDir);
        _config.Config.Username = Username;
        _config.Config.MaxMemoryMb = MaxMemoryMb;
        _config.Config.Theme = ThemeName;
        _config.Save();
        ApplyTheme();
        StatusText = "Settings saved";
    }

    [RelayCommand]
    private void ToggleTheme(string mode)
    {
        IsDarkTheme = mode == "Dark";
    }


    private static ConfigService? _themeConfig;
    public static void InitTheme(ConfigService config)
    {
        _themeConfig = config;
        var theme = config.Config.Theme ?? "Dark";
        if (Avalonia.Application.Current != null)
        {
            Avalonia.Application.Current.RequestedThemeVariant = theme == "Dark"
                ? Avalonia.Styling.ThemeVariant.Dark
                : Avalonia.Styling.ThemeVariant.Light;
        }
    }

    private static void ApplyTheme()
    {
        var theme = _themeConfig?.Config?.Theme ?? "Dark";
        if (Avalonia.Application.Current != null)
        {
            Avalonia.Application.Current.RequestedThemeVariant = theme == "Dark"
                ? Avalonia.Styling.ThemeVariant.Dark
                : Avalonia.Styling.ThemeVariant.Light;
        }
    }

    [RelayCommand]
    private async Task BrowseJavaAsync()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = desktop.MainWindow;
            if (mainWindow == null) return;

            var files = await mainWindow.StorageProvider.OpenFilePickerAsync(
                new Avalonia.Platform.Storage.FilePickerOpenOptions
                {
                    Title = "选择 Java 可执行文件",
                    AllowMultiple = false
                });

            if (files.Count > 0)
            {
                var path = files[0].Path.LocalPath;
                var customInfo = new JavaInfo
                {
                    Path = path,
                    Version = "自定义",
                    MajorVersion = 0,
                    Vendor = "手动选择"
                };
                DetectedJavas.Insert(0, customInfo);
                SelectedJava = customInfo;
            }
        }
    }

    [RelayCommand]
    private async Task BrowseDirAsync()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = desktop.MainWindow;
            if (mainWindow == null) return;

            var folders = await mainWindow.StorageProvider.OpenFolderPickerAsync(
                new Avalonia.Platform.Storage.FolderPickerOpenOptions
                {
                    Title = "选择 Minecraft 目录"
                });

            if (folders.Count > 0)
                MinecraftDir = folders[0].Path.LocalPath;
        }
    }

    [RelayCommand]
    private void ReDetectJava()
    {
        _config.Config.JavaPath = string.Empty;
        _java.RefreshJavas();
        DetectAllJava();
        StatusText = $"检测到 {DetectedJavas.Count} 个 Java";
    }
}
