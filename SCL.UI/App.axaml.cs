using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using SCL.Core.Helpers;
using SCL.Core.Services;
using SCL.UI.Services;
using SCL.UI.ViewModels;
using SCL.UI.Views;

namespace SCL.UI;

public partial class App : Application
{
    public IServiceProvider Services { get; private set; } = null!;
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Services = ConfigureServices();

        // Initialize theme from saved config
        SettingsPageViewModel.InitTheme(Services.GetRequiredService<ConfigService>());

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _mainWindow = new MainWindow(Services.GetRequiredService<ConfigService>())
            {
                DataContext = Services.GetRequiredService<MainWindowViewModel>()
            };
            desktop.MainWindow = _mainWindow;
        }

        // System tray icon
        CreateTrayIcon();

        base.OnFrameworkInitializationCompleted();
    }

    private void CreateTrayIcon()
    {
        var iconStream = new MemoryStream(BuildPngIcon(32, 0x8B, 0x45, 0x13)); // Dirt-block brown

        _trayIcon = new TrayIcon
        {
            Icon = new WindowIcon(iconStream),
            ToolTipText = "SCL Launcher",
        };

        var trayMenu = new NativeMenu();
        trayMenu.Items.Add(new NativeMenuItem("显示主窗口")
        {
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(ShowMainWindow)
        });
        trayMenu.Items.Add(new NativeMenuItemSeparator());
        trayMenu.Items.Add(new NativeMenuItem("退出")
        {
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(ExitApplication)
        });
        _trayIcon.Menu = trayMenu;
    }

    private void ShowMainWindow()
    {
        if (_mainWindow != null)
            _mainWindow.ShowWindow();
    }

    private void ExitApplication()
    {
        _trayIcon?.Dispose();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    // ── Minimal PNG encoder (no external dependencies) ──

    /// <summary>Builds a solid-color square PNG in memory.</summary>
    private static byte[] BuildPngIcon(int size, byte r, byte g, byte b)
    {
        using var ms = new MemoryStream();

        // PNG signature
        ms.WriteByte(0x89); ms.WriteByte(0x50); ms.WriteByte(0x4E); ms.WriteByte(0x47);
        ms.WriteByte(0x0D); ms.WriteByte(0x0A); ms.WriteByte(0x1A); ms.WriteByte(0x0A);

        // IHDR
        using (var data = new MemoryStream())
        {
            WriteBigEndian(data, size);
            WriteBigEndian(data, size);
            data.WriteByte(8);  // bit depth
            data.WriteByte(2);  // color type = RGB
            data.WriteByte(0);  // compression
            data.WriteByte(0);  // filter
            data.WriteByte(0);  // interlace
            WriteChunk(ms, "IHDR"u8, data.ToArray());
        }

        // IDAT — raw data (filter-byte + RGB per row), deflate-compressed
        var raw = new byte[size * (1 + 3 * size)];
        for (var y = 0; y < size; y++)
        {
            raw[y * (1 + 3 * size)] = 0; // filter=none
            for (var x = 0; x < size; x++)
            {
                var i = y * (1 + 3 * size) + 1 + x * 3;
                raw[i] = r;
                raw[i + 1] = g;
                raw[i + 2] = b;
            }
        }

        using (var compressed = new MemoryStream())
        {
            using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
                deflate.Write(raw);
            WriteChunk(ms, "IDAT"u8, compressed.ToArray());
        }

        // IEND
        WriteChunk(ms, "IEND"u8, []);

        return ms.ToArray();
    }

    private static void WriteChunk(Stream dest, ReadOnlySpan<byte> type, byte[] data)
    {
        WriteBigEndian(dest, data.Length);
        dest.Write(type);
        dest.Write(data);

        // CRC32 of type + data
        var crcInput = new byte[type.Length + data.Length];
        type.CopyTo(crcInput);
        Array.Copy(data, 0, crcInput, type.Length, data.Length);
        var crc = Crc32.Hash(crcInput);
        WriteBigEndian(dest, (int)crc);
    }

    private static void WriteBigEndian(Stream dest, int value)
    {
        dest.WriteByte((byte)(value >> 24));
        dest.WriteByte((byte)(value >> 16));
        dest.WriteByte((byte)(value >> 8));
        dest.WriteByte((byte)value);
    }

    // ── CRC-32 implementation ──

    private static class Crc32
    {
        private static readonly uint[] Table = BuildTable();

        private static uint[] BuildTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                var crc = i;
                for (var j = 0; j < 8; j++)
                    crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
                table[i] = crc;
            }
            return table;
        }

        public static uint Hash(byte[] data)
        {
            var crc = 0xFFFFFFFFu;
            foreach (var b in data)
                crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFF;
        }
    }

    // ── DI ──

    private static IServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        services.AddSingleton<LogService>();
        services.AddSingleton<ToastService>();
        services.AddSingleton(HttpClientProvider.GetClient());
        services.AddSingleton<ConfigService>();
        services.AddSingleton<VersionService>();
        services.AddSingleton<DownloadService>();
        services.AddSingleton<JavaService>();
        services.AddSingleton<LaunchService>();
        services.AddSingleton<AuthService>();
        services.AddSingleton<FabricService>();
        services.AddSingleton<ModrinthService>();
        services.AddSingleton<NeoForgeService>();
        services.AddSingleton<ForgeService>();
        services.AddSingleton<CurseForgeService>();
        services.AddSingleton<ModpackService>();
        services.AddSingleton<UpdateService>();

        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<HomePageViewModel>();
        services.AddTransient<DownloadPageViewModel>();
        services.AddTransient<InstancesPageViewModel>();
        services.AddTransient<LogsPageViewModel>();
        services.AddTransient<SettingsPageViewModel>();

        return services.BuildServiceProvider();
    }
}
