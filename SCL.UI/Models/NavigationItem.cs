namespace SCL.UI.Models;

public class NavigationItem
{
    public string Icon { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public Type ViewModelType { get; set; } = null!;
}
