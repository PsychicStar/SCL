using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using SCL.UI.Services;

namespace SCL.UI.Views;

public partial class ToastView : UserControl
{
    public ToastView()
    {
        InitializeComponent();

        // Subscribe to IsVisible changes on the bound ToastService to fade in/out
        PropertyChanged += OnToastViewPropertyChanged;

        // Trigger initial fade-in if already visible
        ToastBorder.PropertyChanged += (s, e) =>
        {
            if (e.Property == Border.IsVisibleProperty && (bool)(e.NewValue ?? false))
                FadeIn();
        };
    }

    private void OnToastViewPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == DataContextProperty)
        {
            if (e.NewValue is ToastService ts)
            {
                ts.PropertyChanged += (s, args) =>
                {
                    if (args.PropertyName == nameof(ToastService.IsVisible))
                    {
                        if (ts.IsVisible) FadeIn();
                        else FadeOut();
                    }
                };

                // Handle initial state
                if (ts.IsVisible) FadeIn();
            }
        }
    }

    private void FadeIn()
    {
        ToastBorder.Opacity = 1;
    }

    private void FadeOut()
    {
        ToastBorder.Opacity = 0;
    }
}
