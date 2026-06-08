using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCL.Core.Models;
using SCL.Core.Services;
using SCL.UI.Models;
using SCL.UI.Services;

namespace SCL.UI.ViewModels;

public partial class InstancesPageViewModel : ViewModelBase
{
    private readonly ConfigService _config;
    private readonly ModpackService _modpack;
    private readonly ToastService _toast;

    [ObservableProperty] private ObservableCollection<GameInstanceViewModel> _instances = [];
    [ObservableProperty] private GameInstanceViewModel? _selectedInstance;
    [ObservableProperty] private string _statusText = string.Empty;

    public InstancesPageViewModel(ConfigService config, ModpackService modpack, ToastService toast)
    {
        _config = config;
        _modpack = modpack;
        _toast = toast;
        LoadInstances();
    }

    private void LoadInstances()
    {
        _config.EnsureDefaultInstance();

        // Auto-discover installed versions as instances
        ScanVersionsDirectory();

        Instances = new ObservableCollection<GameInstanceViewModel>(
            _config.Config.Instances.Select(i => new GameInstanceViewModel(i)
            {
                SelectCommand = SelectInstanceCommand,
                DeleteCommand = DeleteInstanceCommand
            }));

        var lastId = _config.Config.LastInstanceId;
        SelectedInstance = Instances.FirstOrDefault(i => i.Id == lastId)
            ?? Instances.Where(i => !string.IsNullOrEmpty(i.VersionId))
                .OrderByDescending(i => i.CreatedAt).FirstOrDefault()
            ?? Instances.FirstOrDefault();

        if (SelectedInstance != null)
            StatusText = $"Current instance: {SelectedInstance.Name}";
    }

    private void ScanVersionsDirectory()
    {
        var versionsDir = _config.VersionsDir;
        if (!Directory.Exists(versionsDir)) return;

        var latestVersionId = "";
        var latestDate = DateTime.MinValue;

        foreach (var versionDir in Directory.GetDirectories(versionsDir))
        {
            var versionId = Path.GetFileName(versionDir);
            var jarPath = Path.Combine(versionDir, $"{versionId}.jar");
            var jsonPath = Path.Combine(versionDir, $"{versionId}.json");

            if (!File.Exists(jarPath) || !File.Exists(jsonPath)) continue;

            var created = File.GetCreationTime(jarPath);
            if (created > latestDate) { latestDate = created; latestVersionId = versionId; }

            if (_config.Config.Instances.Any(i => i.VersionId == versionId)) continue;

            _config.Config.Instances.Add(new GameInstance
            {
                Name = $"{versionId} Vanilla",
                VersionId = versionId,
            });
        }

        // Update default instance to latest installed version
        if (!string.IsNullOrEmpty(latestVersionId))
        {
            var defaultInst = _config.Config.Instances.FirstOrDefault(i => i.Id == "default");
            if (defaultInst != null && string.IsNullOrEmpty(defaultInst.VersionId))
            {
                defaultInst.VersionId = latestVersionId;
                defaultInst.Name = $"{latestVersionId} Vanilla";
            }
        }

        _config.Save();
    }

    [RelayCommand]
    private void AddInstance()
    {
        var instance = new GameInstance
        {
            Name = $"New Instance {_config.Config.Instances.Count + 1}",
        };
        _config.Config.Instances.Add(instance);
        var vm = new GameInstanceViewModel(instance)
        {
            SelectCommand = SelectInstanceCommand,
            DeleteCommand = DeleteInstanceCommand
        };
        Instances.Add(vm);
        SelectedInstance = vm;
        Save();
    }

    [RelayCommand]
    private void DeleteInstance(GameInstanceViewModel? instance)
    {
        if (instance == null || instance.Id == "default") return;

        _config.Config.Instances.Remove(instance.Model);
        Instances.Remove(instance);
        SelectedInstance = Instances.FirstOrDefault();
        Save();
    }

    [RelayCommand]
    private void SelectInstance(GameInstanceViewModel? instance)
    {
        if (instance == null) return;
        _config.Config.LastInstanceId = instance.Id;
        Save();
        StatusText = $"Switched to [{instance.Name}]";
    }

    partial void OnSelectedInstanceChanged(GameInstanceViewModel? value)
    {
        if (value != null)
            _config.Config.LastInstanceId = value.Id;
    }

    private void Save()
    {
        _config.Save();
    }

    [RelayCommand]
    private async Task ImportModpackAsync()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop ||
            desktop.MainWindow == null)
            return;

        var files = await desktop.MainWindow.StorageProvider.OpenFilePickerAsync(
            new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = "选择 .mrpack 整合包文件",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new Avalonia.Platform.Storage.FilePickerFileType("Modpack")
                    {
                        Patterns = ["*.mrpack"]
                    }
                ]
            });

        if (files.Count == 0) return;

        var mrpackPath = files[0].Path.LocalPath;
        StatusText = $"Importing modpack...";
        _toast.ShowInfo($"Importing {System.IO.Path.GetFileName(mrpackPath)}...", "Modpack");

        try
        {
            var cts = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            var progress = new Progress<double>(p => StatusText = $"Importing... {p:F0}%");
            var name = await _modpack.ImportMrpackAsync(mrpackPath, progress, cts.Token);

            if (name != null)
            {
                StatusText = $"Modpack '{name}' imported!";
                _toast.ShowSuccess($"Modpack '{name}' imported successfully!", "Import Complete");
                LoadInstances();
            }
            else
            {
                StatusText = "Import failed";
                _toast.ShowError("Modpack import failed. Check the logs for details.", "Import Failed");
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = "Import cancelled";
            _toast.ShowWarning("Modpack import was cancelled", "Cancelled");
        }
        catch (Exception ex)
        {
            StatusText = $"Import failed: {ex.Message}";
            _toast.ShowError($"Import failed: {ex.Message}", "Import Error");
        }
    }
}
