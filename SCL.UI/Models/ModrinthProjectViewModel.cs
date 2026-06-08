using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using SCL.Core.Models;

namespace SCL.UI.Models;

/// <summary>
/// UI-layer wrapper for ModrinthProject. Adds ICommand properties for binding
/// without leaking WPF/Avalonia dependencies into SCL.Core.
/// </summary>
public partial class ModrinthProjectViewModel : ObservableObject
{
    public ModrinthProject Model { get; }

    public string ProjectId => Model.ProjectId;
    public string Title => Model.Title;
    public string Description => Model.Description;
    public string IconUrl => Model.IconUrl;
    public int Downloads => Model.Downloads;
    public string ProjectType => Model.ProjectType;
    public string Slug => Model.Slug;
    public List<string> Versions => Model.Versions;
    public string ClientSide => Model.ClientSide;
    public List<string> Categories => Model.Categories;

    public ICommand? DownloadCommand { get; set; }

    public ModrinthProjectViewModel(ModrinthProject model)
    {
        Model = model;
    }
}
