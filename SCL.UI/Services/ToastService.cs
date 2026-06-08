using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCL.Core.Models;

namespace SCL.UI.Services;

/// <summary>
/// Global toast notification service. Provides transient popup messages
/// (info, warning, error) that auto-dismiss after a configurable duration.
/// </summary>
public partial class ToastService : ObservableObject
{
    [ObservableProperty]
    private bool _isVisible;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private ToastType _type = ToastType.Info;

    private CancellationTokenSource? _dismissCts;

    public void Show(string message, ToastType type = ToastType.Info, string title = "", int durationMs = 3000)
    {
        _dismissCts?.Cancel();
        _dismissCts = new CancellationTokenSource();

        Title = string.IsNullOrEmpty(title) ? GetDefaultTitle(type) : title;
        Message = message;
        Type = type;

        // Force Avalonia to bind to the toast type class via string conversion
        OnPropertyChanged(nameof(Type));

        IsVisible = true;

        _ = AutoDismissAsync(durationMs, _dismissCts.Token);
    }

    public void ShowInfo(string message, string title = "") =>
        Show(message, ToastType.Info, title);

    public void ShowWarning(string message, string title = "") =>
        Show(message, ToastType.Warning, title, 5000);

    public void ShowError(string message, string title = "") =>
        Show(message, ToastType.Error, title, 8000);

    public void ShowSuccess(string message, string title = "") =>
        Show(message, ToastType.Success, title);

    [RelayCommand]
    public void Dismiss()
    {
        _dismissCts?.Cancel();
        IsVisible = false;
    }

    partial void OnTypeChanged(ToastType value)
    {
        OnPropertyChanged(nameof(IconGlyph));
        OnPropertyChanged(nameof(IconBackground));
        OnPropertyChanged(nameof(IsInfo));
        OnPropertyChanged(nameof(IsWarning));
        OnPropertyChanged(nameof(IsError));
        OnPropertyChanged(nameof(IsSuccess));
    }

    /// <summary> Icon glyph character for the current toast type. </summary>
    public string IconGlyph => Type switch
    {
        ToastType.Error => "✕",
        ToastType.Warning => "!",
        ToastType.Success => "✓",
        _ => "i"
    };

    /// <summary> Hex background color for the icon circle. </summary>
    public string IconBackground => Type switch
    {
        ToastType.Error => "#FF5252",
        ToastType.Warning => "#FFD740",
        ToastType.Success => "#4CAF50",
        _ => "#0078D4"
    };

    public bool IsInfo => Type == ToastType.Info;
    public bool IsWarning => Type == ToastType.Warning;
    public bool IsError => Type == ToastType.Error;
    public bool IsSuccess => Type == ToastType.Success;

    private async Task AutoDismissAsync(int delayMs, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delayMs, ct);
            if (!ct.IsCancellationRequested)
                IsVisible = false;
        }
        catch (TaskCanceledException)
        {
            // Expected on manual dismiss or new toast
        }
    }

    private static string GetDefaultTitle(ToastType type) => type switch
    {
        ToastType.Error => "错误",
        ToastType.Warning => "警告",
        ToastType.Success => "成功",
        _ => "提示"
    };
}

public enum ToastType
{
    Info,
    Warning,
    Error,
    Success
}
