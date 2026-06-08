using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using SCL.Core.Models;

namespace SCL.UI.Models;

/// <summary>
/// UI-layer wrapper for MinecraftVersion. Adds ICommand properties for binding
/// without leaking WPF/Avalonia dependencies into SCL.Core.
/// </summary>
public partial class MinecraftVersionViewModel : ObservableObject
{
    public MinecraftVersion Model { get; }

    public string Id => Model.Id;
    public string Type => Model.Type;
    public DateTime ReleaseTime => Model.ReleaseTime;
    public string VersionUrl => Model.VersionUrl;
    public string Category => Model.Category;
    public string DisplayText => Model.DisplayText;
    public string InstallStatus => Model.InstallStatus;

    [ObservableProperty]
    private bool _isInstalled;

    public ICommand? InstallCommand { get; set; }
    public ICommand? LaunchCommand { get; set; }

    public MinecraftVersionViewModel(MinecraftVersion model)
    {
        Model = model;
        _isInstalled = model.IsInstalled;
    }

    /// <summary>
    /// Syncs IsInstalled state from the underlying model.
    /// Call after install completes.
    /// </summary>
    public void MarkInstalled()
    {
        Model.IsInstalled = true;
        IsInstalled = true;
    }
}
