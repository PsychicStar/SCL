using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCL.Core.Models;
using SCL.Core.Services;
using SCL.UI.Services;

namespace SCL.UI.ViewModels;

public partial class HomePageViewModel : ViewModelBase
{
    private readonly ConfigService _config;
    private readonly AuthService _auth;
    private readonly JavaService _java;
    private readonly LaunchService _launch;
    private readonly ToastService _toast;
    private readonly UpdateService _update;

    [ObservableProperty] private string _username = "Player";
    [ObservableProperty] private bool _isLoggedIn;
    [ObservableProperty] private bool _hasMultipleAccounts;
    [ObservableProperty] private string _statusText = string.Empty;

    [ObservableProperty] private ObservableCollection<PlayerAccount> _accounts = [];
    [ObservableProperty] private PlayerAccount? _selectedAccount;

    [ObservableProperty] private string _currentInstanceName = "Default";
    [ObservableProperty] private string _currentVersion = "Not installed";
    [ObservableProperty] private string _currentJava = "Not detected";
    [ObservableProperty] private bool _canLaunch;

    [ObservableProperty] private GameInstance? _selectedInstance;
    [ObservableProperty] private ObservableCollection<GameInstance> _instances = [];

    // Avatar
    [ObservableProperty] private Bitmap? _avatarBitmap;

    // Update banner
    [ObservableProperty] private bool _hasUpdate;
    [ObservableProperty] private string _updateVersion = string.Empty;
    [ObservableProperty] private string _updateUrl = string.Empty;

    public HomePageViewModel(ConfigService config, AuthService auth, JavaService java,
        LaunchService launch, ToastService toast, UpdateService update)
    {
        _config = config;
        _auth = auth;
        _java = java;
        _launch = launch;
        _toast = toast;
        _update = update;

        var account = _auth.CurrentAccount;
        if (account != null && account.IsLoggedIn)
        {
            Username = account.Username;
            IsLoggedIn = true;
        }
        else
        {
            Username = _config.Config.Username;
        }

        _config.EnsureDefaultInstance();
        Instances = new ObservableCollection<GameInstance>(_config.Config.Instances);
        SelectedInstance = _config.Config.Instances
            .FirstOrDefault(i => i.Id == _config.Config.LastInstanceId)
            ?? _config.Config.Instances.Where(i => !string.IsNullOrEmpty(i.VersionId))
                .OrderByDescending(i => i.CreatedAt).FirstOrDefault()
            ?? _config.Config.Instances.FirstOrDefault();

        // Multi-account
        Accounts = new ObservableCollection<PlayerAccount>(_config.Config.Accounts);
        HasMultipleAccounts = Accounts.Count > 1;
        SelectedAccount = Accounts.FirstOrDefault(a => a.Uuid == _config.Config.LastAccount?.Uuid);

        RefreshInstanceInfo();

        // Load avatar if logged in
        if (IsLoggedIn && SelectedAccount != null)
            _ = LoadAvatarAsync(SelectedAccount.AvatarUrl);

        // Background: check for updates
        _ = CheckUpdateAsync();
    }

    private async Task CheckUpdateAsync()
    {
        var release = await _update.CheckForUpdateAsync();
        if (release != null)
        {
            UpdateVersion = release.Version;
            UpdateUrl = release.Url;
            HasUpdate = true;
        }
    }

    private static async Task<Bitmap?> DownloadAvatarAsync(string url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var bytes = await http.GetByteArrayAsync(url);
            using var ms = new MemoryStream(bytes);
            return new Bitmap(ms);
        }
        catch { return null; }
    }

    private async Task LoadAvatarAsync(string url)
    {
        AvatarBitmap = await DownloadAvatarAsync(url);
    }

    [RelayCommand]
    private void OpenUpdateUrl()
    {
        if (!string.IsNullOrEmpty(UpdateUrl))
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(UpdateUrl) { UseShellExecute = true }); }
            catch { }
        }
    }

    partial void OnSelectedAccountChanged(PlayerAccount? value)
    {
        if (value != null)
        {
            _auth.SwitchAccount(value);
            Username = value.Username;
            IsLoggedIn = value.IsLoggedIn;
            _ = LoadAvatarAsync(value.AvatarUrl);
        }
        else
        {
            AvatarBitmap = null;
        }
    }

    partial void OnSelectedInstanceChanged(GameInstance? value)
    {
        if (value != null)
        {
            CurrentInstanceName = value.Name;
            CurrentVersion = string.IsNullOrEmpty(value.VersionId) ? "No version selected" : value.VersionId;
            CanLaunch = !string.IsNullOrEmpty(value.VersionId) && _config.IsVersionInstalled(value.VersionId);
            _config.Config.LastInstanceId = value.Id;
            _config.Save();
        }
    }

    public void RefreshInstanceInfo()
    {
        var allJavas = _java.FindAllJava();
        var best = allJavas.FirstOrDefault();
        CurrentJava = best != null ? $"Java {best.MajorVersion}" : "Not detected";
    }

    [RelayCommand]
    private async Task QuickLaunchAsync()
    {
        var instance = SelectedInstance;

        if (instance == null || string.IsNullOrEmpty(instance.VersionId))
        {
            StatusText = "Please install a version first";
            _toast.ShowInfo("Go to Download Center to install a Minecraft version", "No Version");
            return;
        }

        if (!_config.IsVersionInstalled(instance.VersionId))
        {
            StatusText = $"Version {instance.VersionId} not installed";
            _toast.ShowWarning($"Version {instance.VersionId} is not installed. Go to Download Center to install it.", "Not Installed");
            return;
        }

        StatusText = $"Launching {instance.VersionId}...";

        try
        {
            // Refresh token before launch if expired
            string? onlineUuid = null, onlineAccessToken = null;
            var account = _auth.CurrentAccount;
            if (account != null && account.IsLoggedIn)
            {
                if (account.ExpiresAt <= DateTime.UtcNow)
                {
                    StatusText = "Refreshing login token...";
                    account = await _auth.TryRefreshAsync();
                    if (account == null)
                    {
                        StatusText = "Login expired, please re-login";
                        IsLoggedIn = false;
                        _toast.ShowError("Login expired, please re-login from the account panel");
                        return;
                    }
                }
                onlineUuid = account.Uuid;
                onlineAccessToken = account.AccessToken;
            }

            var jsonPath = _config.GetVersionJsonPath(instance.VersionId);
            var json = await File.ReadAllTextAsync(jsonPath);
            var details = JsonSerializer.Deserialize<VersionDetails>(json);
            if (details == null)
            {
                StatusText = "Failed to parse version info";
                _toast.ShowError("Failed to parse version info. Try reinstalling this version.", "Launch Failed");
                return;
            }

            var allJavas = _java.FindAllJava();
            var bestJava = _java.FindBestJava(allJavas, instance.VersionId);
            var requiredMajor = JavaService.GetRequiredJavaMajor(instance.VersionId);
            if (requiredMajor < 17) requiredMajor = 17;

            if (bestJava != null && !File.Exists(bestJava.Path))
            {
                allJavas = _java.RefreshJavas();
                bestJava = _java.FindBestJava(allJavas, instance.VersionId);
            }

            if (bestJava == null || bestJava.MajorVersion < requiredMajor)
            {
                var bestVer = allJavas.FirstOrDefault()?.MajorVersion ?? 0;
                StatusText = bestJava == null
                    ? "No Java detected"
                    : $"Need Java {requiredMajor}+, found Java {bestVer}";
                _toast.ShowError(StatusText, "Launch Failed");
                return;
            }

            var username = _config.Config.Username;
            if (string.IsNullOrWhiteSpace(username)) username = "Player";

            var gameDirOverride = _config.GetInstanceDir(instance.Id);

            var process = await _launch.LaunchAsync(
                details, instance.VersionId, username, bestJava.Path,
                _config.Config.MaxMemoryMb, gameDirOverride, onlineUuid, onlineAccessToken);

            StatusText = "Minecraft is running...";
            _toast.ShowSuccess($"Minecraft {instance.VersionId} launched successfully!", "Game Running");
        }
        catch (Exception ex)
        {
            StatusText = $"Launch failed: {ex.Message}";
            _toast.ShowError($"Launch failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        StatusText = "Opening login page...";
        var account = await _auth.LoginAsync();
        if (account != null)
        {
            Username = account.Username;
            IsLoggedIn = true;
            StatusText = $"Login success: {account.Username}";
            _toast.ShowSuccess($"Welcome, {account.Username}!", "Login");

            // Refresh accounts list
            Accounts = new ObservableCollection<PlayerAccount>(_config.Config.Accounts);
            HasMultipleAccounts = Accounts.Count > 1;
            SelectedAccount = Accounts.FirstOrDefault(a => a.Uuid == account.Uuid);
        }
        else
        {
            StatusText = "Login failed, please try again";
            _toast.ShowError("Microsoft login failed. Please check your network and try again.", "Login Failed");
        }
    }

    [RelayCommand]
    private void Logout()
    {
        _auth.RemoveAccount(_auth.CurrentAccount!);
        _config.Config.LastAccount = _config.Config.Accounts.FirstOrDefault();
        _config.Save();

        var next = _config.Config.Accounts.FirstOrDefault();
        if (next != null)
        {
            _auth.SwitchAccount(next);
            Username = next.Username;
            IsLoggedIn = next.IsLoggedIn;
            SelectedAccount = next;
        }
        else
        {
            Username = _config.Config.Username;
            IsLoggedIn = false;
            SelectedAccount = null;
        }

        Accounts = new ObservableCollection<PlayerAccount>(_config.Config.Accounts);
        HasMultipleAccounts = Accounts.Count > 1;
        StatusText = "Logged out";
        _toast.ShowInfo("You have been logged out", "Account");
    }

    [RelayCommand]
    private void RemoveAccount(PlayerAccount? account)
    {
        if (account == null) return;
        _auth.RemoveAccount(account);

        var next = _config.Config.Accounts.FirstOrDefault();
        if (next != null)
        {
            _auth.SwitchAccount(next);
            Username = next.Username;
            IsLoggedIn = next.IsLoggedIn;
            SelectedAccount = next;
        }
        else
        {
            Username = _config.Config.Username;
            IsLoggedIn = false;
            SelectedAccount = null;
        }

        Accounts = new ObservableCollection<PlayerAccount>(_config.Config.Accounts);
        HasMultipleAccounts = Accounts.Count > 1;
        _toast.ShowInfo($"Account '{account.Username}' removed", "Account");
    }
}
