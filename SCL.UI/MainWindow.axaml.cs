using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using SCL.Core.Services;

namespace SCL.UI;

public partial class MainWindow : Window
{
    private readonly ConfigService _config;

    public MainWindow()
    {
        _config = null!;
        InitializeComponent();
    }

    public MainWindow(ConfigService config)
    {
        _config = config;
        InitializeComponent();

        RestoreWindowState();

        // Close → minimize to tray (if enabled)
        Closing += (s, e) =>
        {
            SaveWindowState();
            if (_config.Config.CloseToTray)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    public void ShowWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void RestoreWindowState()
    {
        var cfg = _config.Config;

        // Validate saved position is within current screen bounds
        if (cfg.WindowX >= 0 && cfg.WindowY >= 0)
        {
            var savedPoint = new PixelPoint(cfg.WindowX, cfg.WindowY);
            var screen = Screens.ScreenFromPoint(savedPoint);

            if (screen != null)
            {
                Position = savedPoint;
            }
            else
            {
                // Saved position is off-screen (e.g. monitor disconnected), use primary screen
                if (Screens.Primary != null)
                {
                    var bounds = Screens.Primary.Bounds;
                    Position = new PixelPoint(bounds.X + 100, bounds.Y + 100);
                }
            }
        }

        if (cfg.WindowWidth > 0 && cfg.WindowHeight > 0)
        {
            // Clamp to reasonable minimums and maximums
            Width = Math.Clamp(cfg.WindowWidth, 700, 3840);
            Height = Math.Clamp(cfg.WindowHeight, 450, 2160);
        }

        if (cfg.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void SaveWindowState()
    {
        var cfg = _config.Config;
        cfg.WindowMaximized = WindowState == WindowState.Maximized;

        if (WindowState == WindowState.Normal)
        {
            cfg.WindowX = Position.X;
            cfg.WindowY = Position.Y;
            cfg.WindowWidth = (int)Width;
            cfg.WindowHeight = (int)Height;
        }

        _config.Save();
    }
}
