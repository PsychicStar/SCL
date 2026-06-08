using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using SCL.Core.Models;

namespace SCL.UI.Models;

/// <summary>
/// UI-layer wrapper for GameInstance. Adds ICommand properties for binding
/// without leaking WPF/Avalonia dependencies into SCL.Core.
/// </summary>
public partial class GameInstanceViewModel : ObservableObject
{
    public GameInstance Model { get; }

    public string Id => Model.Id;
    public string Name => Model.Name;
    public string VersionId => Model.VersionId;
    public string JavaPath => Model.JavaPath;
    public int MaxMemoryMb => Model.MaxMemoryMb;
    public DateTime CreatedAt => Model.CreatedAt;
    public string DisplayInfo => Model.DisplayInfo;

    public ICommand? SelectCommand { get; set; }
    public ICommand? DeleteCommand { get; set; }

    public GameInstanceViewModel(GameInstance model)
    {
        Model = model;
    }
}
