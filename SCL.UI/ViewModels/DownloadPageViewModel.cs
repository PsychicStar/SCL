using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCL.Core.Models;
using SCL.Core.Services;
using SCL.UI.Models;

namespace SCL.UI.ViewModels;

public partial class DownloadPageViewModel : ViewModelBase
{
    private readonly VersionService _versionService;
    private readonly ConfigService _config;
    private readonly DownloadService _download;
    private readonly JavaService _java;
    private readonly LaunchService _launch;
    private readonly AuthService _auth;
    private readonly FabricService _fabric;
    private readonly ModrinthService _modrinth;
    private readonly NeoForgeService _neoforge;
    private readonly ForgeService _forge;
    private readonly CurseForgeService _curseforge;
    private readonly LogService _log;

    [ObservableProperty] private ObservableCollection<MinecraftVersionViewModel> _filteredVersions = [];
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private double _downloadProgress;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private string _statusText = "Ready";
    [ObservableProperty] private string _progressStatus = string.Empty;
    [ObservableProperty] private bool _installForge;
    [ObservableProperty] private bool _installFabric;
    [ObservableProperty] private bool _installNeoForge;
    [ObservableProperty] private int _downloadTab;
    [ObservableProperty] private int _versionCategory;
    [ObservableProperty] private ObservableCollection<GameInstance> _instances = [];
    [ObservableProperty] private GameInstance? _selectedTargetInstance;
    [ObservableProperty] private string _subTabTitle = string.Empty;
    [ObservableProperty] private ObservableCollection<ModrinthProjectViewModel> _modrinthProjects = [];
    [ObservableProperty] private ObservableCollection<ModrinthProjectViewModel> _curseforgeProjects = [];
    [ObservableProperty] private bool _isModrinthEmpty;
    [ObservableProperty] private bool _isCurseforgeEmpty;
    [ObservableProperty] private bool _hasModrinthError;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _showInstallDialog;
    [ObservableProperty] private MinecraftVersion? _selectedVersionToInstall;

    // Modrinth category filter & pagination
    [ObservableProperty] private int _modrinthCategory;
    private int _modrinthOffset;
    private int _modrinthTotal;
    [ObservableProperty] private bool _hasMoreModrinth;

    private List<MinecraftVersionViewModel> _cachedVersions = [];
    private CancellationTokenSource? _cts;

    public bool IsVanillaTab => DownloadTab == 0;
    public bool IsOtherTab => DownloadTab >= 1 && DownloadTab <= 5;
    public bool IsTab0Active => DownloadTab == 0;
    public bool IsTab1Active => DownloadTab == 1;
    public bool IsTab2Active => DownloadTab == 2;
    public bool IsTab3Active => DownloadTab == 3;
    public bool IsTab4Active => DownloadTab == 4;
    public bool IsTab5Active => DownloadTab == 5;
    public bool IsCat0Active => VersionCategory == 0;
    public bool IsCat1Active => VersionCategory == 1;
    public bool IsCat2Active => VersionCategory == 2;
    public bool IsCat3Active => VersionCategory == 3;
    public bool IsMrCat0Active => ModrinthCategory == 0;
    public bool IsMrCat1Active => ModrinthCategory == 1;
    public bool IsMrCat2Active => ModrinthCategory == 2;
    public bool IsMrCat3Active => ModrinthCategory == 3;
    public bool IsMrCat4Active => ModrinthCategory == 4;

    public DownloadPageViewModel(
        VersionService vs, ConfigService cs, DownloadService ds,
        JavaService js, LaunchService ls, AuthService auth, FabricService fs, ModrinthService ms,
        NeoForgeService nf, ForgeService forge, CurseForgeService cf, LogService log)
    {
        _versionService = vs; _config = cs; _download = ds;
        _java = js; _launch = ls; _auth = auth; _fabric = fs; _modrinth = ms;
        _neoforge = nf; _forge = forge; _curseforge = cf; _log = log;

        _config.EnsureDefaultInstance();
        Instances = new ObservableCollection<GameInstance>(_config.Config.Instances);
        SelectedTargetInstance = Instances.FirstOrDefault(i => i.Id == _config.Config.LastInstanceId)
                                 ?? Instances.FirstOrDefault();

        _ = LoadVersionsAsync();
    }

    // ===== Top bar =====
    [RelayCommand]
    private void SelectDownloadTab(string index)
    {
        if (int.TryParse(index, out var i))
        {
            DownloadTab = i;
            OnPropertyChanged(nameof(IsVanillaTab));
            OnPropertyChanged(nameof(IsOtherTab));
            OnPropertyChanged(nameof(IsTab0Active));
            OnPropertyChanged(nameof(IsTab1Active));
            OnPropertyChanged(nameof(IsTab2Active));
            OnPropertyChanged(nameof(IsTab3Active));
            OnPropertyChanged(nameof(IsTab4Active));
            OnPropertyChanged(nameof(IsTab5Active));
            SubTabTitle = i switch { 0 => "Vanilla", 1 => "Modpacks", 2 => "Mods", 3 => "Resource Packs", 4 => "Shaders", 5 => "Maps", _ => "" };
            if (i >= 1 && i <= 5)
            {
                _modrinthOffset = 0;
                _modrinthTotal = 0;
                HasMoreModrinth = false;
                _ = SearchModrinthAsync();
                _ = SearchCurseForgeAsync();
            }
        }
    }

    // ===== Vanilla =====
    [RelayCommand] private void SelectVersionCategory(string idx) { if (int.TryParse(idx, out var i)) { VersionCategory = i; OnPropertyChanged(nameof(IsCat0Active)); OnPropertyChanged(nameof(IsCat1Active)); OnPropertyChanged(nameof(IsCat2Active)); OnPropertyChanged(nameof(IsCat3Active)); ApplyVersionFilter(); } }

    [RelayCommand]
    private void SelectModrinthCategory(string idx)
    {
        if (int.TryParse(idx, out var i))
        {
            ModrinthCategory = i;
            OnPropertyChanged(nameof(IsMrCat0Active)); OnPropertyChanged(nameof(IsMrCat1Active));
            OnPropertyChanged(nameof(IsMrCat2Active)); OnPropertyChanged(nameof(IsMrCat3Active));
            OnPropertyChanged(nameof(IsMrCat4Active));
            _modrinthOffset = 0; _modrinthTotal = 0; HasMoreModrinth = false;
            _ = SearchModrinthAsync();
        }
    }

    [RelayCommand]
    private async Task RefreshVersionsAsync()
    {
        await LoadVersionsAsync(true);
    }

    [RelayCommand]
    private void CancelDownload()
    {
        _cts?.Cancel();
        StatusText = "Cancelling...";
    }

    [RelayCommand]
    private async Task LoadVersionsAsync(bool forceRefresh = false)
    {
        IsLoading = true; StatusText = forceRefresh ? "Refreshing versions..." : "Loading versions...";
        try
        {
            var manifest = await _versionService.GetVersionManifestAsync(forceRefresh);
            _cachedVersions = manifest.Versions.Select(v =>
            {
                var model = new MinecraftVersion
                {
                    Id = v.Id, Type = v.Type, ReleaseTime = v.ReleaseTime,
                    VersionUrl = v.Url, IsInstalled = _config.IsVersionInstalled(v.Id),
                    Category = ClassifyVersion(v.Id, v.Type),
                };
                var vm = new MinecraftVersionViewModel(model)
                {
                    InstallCommand = OpenInstallDialogCommand,
                    LaunchCommand = LaunchCommand
                };
                return vm;
            }).ToList();
            ApplyVersionFilter();
            StatusText = $"Loaded {_cachedVersions.Count} versions";
        }
        catch (Exception ex) { StatusText = $"Load failed: {ex.Message}"; }
        finally { IsLoading = false; }
    }

    private void ApplyVersionFilter()
    {
        var target = VersionCategory switch { 0 => "Release", 1 => "Snapshot", 2 => "Old", 3 => "April Fools", _ => "Release" };
        FilteredVersions = new ObservableCollection<MinecraftVersionViewModel>(
            _cachedVersions.Where(v => v.Category == target));
    }

    [RelayCommand]
    private void OpenInstallDialog(MinecraftVersionViewModel? version)
    {
        if (version == null) return;
        SelectedVersionToInstall = version.Model;
        ShowInstallDialog = true;
    }

    [RelayCommand]
    private void CancelInstallDialog()
    {
        ShowInstallDialog = false;
        SelectedVersionToInstall = null;
    }

    [RelayCommand]
    private async Task ConfirmInstallAsync()
    {
        if (SelectedVersionToInstall == null) return;
        ShowInstallDialog = false;
        await InstallAsync(SelectedVersionToInstall);
    }

    private async Task InstallAsync(MinecraftVersion? version)
    {
        if (version == null) return;
        var ct = new CancellationTokenSource(); _cts = ct; IsDownloading = true; DownloadProgress = 0; ProgressStatus = string.Empty;
        StatusText = $"Installing {version.Id}...";

        try
        {
            var jsonContent = await _download.DownloadStringAsync(version.VersionUrl, ct.Token);
            var details = JsonSerializer.Deserialize<VersionDetails>(jsonContent) ?? throw new Exception("Failed to parse version info");

            var versionDir = Path.Combine(_config.VersionsDir, version.Id); Directory.CreateDirectory(versionDir);
            var jsonPath = _config.GetVersionJsonPath(version.Id);
            await File.WriteAllTextAsync(jsonPath, jsonContent, ct.Token);
            var jarUrl = details.Downloads.Client.Url;
            if (string.IsNullOrEmpty(jarUrl)) throw new Exception("Version missing client download URL");
            await _download.DownloadFileAsync(jarUrl, _config.GetVersionJarPath(version.Id), null, ct.Token);

            StatusText = "Downloading asset index...";
            if (!string.IsNullOrEmpty(details.AssetIndex.Url))
            {
                var indexesDir = Path.Combine(_config.AssetsDir, "indexes"); Directory.CreateDirectory(indexesDir);
                await _download.DownloadFileAsync(details.AssetIndex.Url,
                    Path.Combine(indexesDir, $"{details.AssetIndex.Id}.json"), null, ct.Token);
            }

            StatusText = "Scanning download tasks...";
            var tasks = new List<(string, string, string?)>();
            foreach (var lib in details.Libraries)
            {
                ct.Token.ThrowIfCancellationRequested();
                var ap = lib.Downloads?.Artifact?.Path; var au = lib.Downloads?.Artifact?.Url;
                if (!string.IsNullOrEmpty(ap) && !string.IsNullOrEmpty(au))
                    AddTaskIfMissing(Path.Combine(_config.LibrariesDir, ap), au, tasks, lib.Downloads!.Artifact!.Sha1);

                if (lib.Downloads?.Classifiers != null)
                    foreach (var (_, c) in lib.Downloads.Classifiers)
                        if (!string.IsNullOrEmpty(c.Path) && !string.IsNullOrEmpty(c.Url))
                            AddTaskIfMissing(Path.Combine(_config.LibrariesDir, c.Path), c.Url, tasks, c.Sha1);
            }

            var assetIndexPath = Path.Combine(_config.AssetsDir, "indexes", $"{details.AssetIndex.Id}.json");
            if (File.Exists(assetIndexPath))
            {
                var assetJson = await File.ReadAllTextAsync(assetIndexPath, ct.Token);
                var idx = JsonSerializer.Deserialize<AssetIndex>(assetJson);
                if (idx?.Objects != null)
                    foreach (var (_, obj) in idx.Objects)
                        if (!string.IsNullOrEmpty(obj.Hash))
                            AddTaskIfMissing(
                                Path.Combine(_config.AssetsDir, "objects", obj.Hash[..2], obj.Hash),
                                $"https://resources.download.minecraft.com/{obj.Hash[..2]}/{obj.Hash}", tasks, obj.Hash);
            }

            var startTime = DateTime.UtcNow;
            var progress = new Progress<double>(p =>
            {
                DownloadProgress = p;
                var elapsed = (DateTime.UtcNow - startTime).TotalSeconds;
                if (elapsed > 1 && p > 0 && p < 100)
                {
                    var totalEstimate = elapsed / p * 100;
                    var remaining = TimeSpan.FromSeconds(totalEstimate - elapsed);
                    ProgressStatus = $"{p:F0}% - {(int)remaining.TotalMinutes}m{(int)remaining.Seconds}s remaining";
                }
                else
                {
                    ProgressStatus = $"{p:F0}%";
                }
            });
            await _download.DownloadParallelAsync(tasks, progress, ct.Token);

            version.IsInstalled = true;

            // Update the corresponding ViewModel's IsInstalled
            var vvm = _cachedVersions.FirstOrDefault(v => v.Id == version.Id);
            vvm?.MarkInstalled();

            // Track the effective version ID as mod loaders may change it
            var effectiveVersionId = version.Id;

            if (InstallFabric)
            {
                StatusText = "Installing Fabric...";
                var fv = await _fabric.InstallFabricAsync(version.Id, progress, ct.Token);
                if (fv != null) effectiveVersionId = fv;
            }
            if (InstallNeoForge)
            {
                StatusText = "Installing NeoForge...";
                var nfResult = await _neoforge.InstallAsync(version.Id, progress, ct.Token);
                if (nfResult != null) effectiveVersionId = nfResult;
            }
            if (InstallForge)
            {
                StatusText = "Installing Forge...";
                var fgResult = await _forge.InstallAsync(version.Id, progress, ct.Token);
                if (fgResult != null) effectiveVersionId = fgResult;
            }
            CreateInstanceForVersion(effectiveVersionId);
            _config.Save();
            StatusText = $"{effectiveVersionId} installed!";
        }
        catch (OperationCanceledException) { StatusText = "Download cancelled"; }
        catch (Exception ex) { StatusText = $"Install failed: {ex.Message}"; }
        finally { IsDownloading = false; _cts = null; ApplyVersionFilter(); RefreshInstances(); }
    }

    [RelayCommand]
    private async Task LaunchAsync(MinecraftVersionViewModel version)
    {
        if (version == null) return;
        StatusText = $"Launching {version.Id}...";
        try
        {
            var allJavas = _java.FindAllJava();
            var bestJava = _java.FindBestJava(allJavas, version.Id);
            var requiredMajor = JavaService.GetRequiredJavaMajor(version.Id);
            if (requiredMajor < 17) requiredMajor = 17;

            if (bestJava != null && !File.Exists(bestJava.Path))
            {
                allJavas = _java.RefreshJavas();
                bestJava = _java.FindBestJava(allJavas, version.Id);
            }

            if (bestJava == null || bestJava.MajorVersion < requiredMajor)
            {
                var bestVer = allJavas.FirstOrDefault()?.MajorVersion ?? 0;
                StatusText = bestJava == null
                    ? "No Java detected, please install a JDK"
                    : $"Need Java {requiredMajor}+, found Java {bestVer}";
                return;
            }

            if (!File.Exists(bestJava!.Path))
            {
                StatusText = $"Java path invalid: {bestJava.Path}";
                return;
            }

            var jsonPath = _config.GetVersionJsonPath(version.Id);
            if (!File.Exists(jsonPath)) { StatusText = "Version file missing"; return; }
            var details = JsonSerializer.Deserialize<VersionDetails>(await File.ReadAllTextAsync(jsonPath));
            if (details == null) { StatusText = "Failed to parse version info"; return; }

            var username = _config.Config.Username;
            if (string.IsNullOrWhiteSpace(username)) username = "Player";
            var gameDirOverride = GetCurrentInstanceDir();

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
                        return;
                    }
                }
                onlineUuid = account.Uuid; onlineAccessToken = account.AccessToken;
                StatusText = $"Launching {version.Id} as {account.Username}...";
            }

            var process = await _launch.LaunchAsync(
                details, version.Id, username, bestJava.Path, _config.Config.MaxMemoryMb,
                gameDirOverride, onlineUuid, onlineAccessToken);

            StatusText = $"Minecraft {version.Id} is running...";
            _ = Task.Run(async () => { await process.WaitForExitAsync(); StatusText = "Minecraft exited"; });
        }
        catch (Exception ex) { StatusText = $"Launch failed: {ex.Message}"; }
    }
    // ===== CurseForge =====
    [RelayCommand]
    private async Task SearchCurseForgeAsync()
    {
        if (DownloadTab < 1 || DownloadTab > 5) return;
        var pt = DownloadTab switch { 1 => "modpack", 2 => "mod", 3 => "resourcepack", 4 => "shader", 5 => "map", _ => "mod" };
        IsCurseforgeEmpty = false;
        try
        {
            var projects = await _curseforge.SearchProjectsAsync(pt, SearchQuery, 30);
            CurseforgeProjects = new ObservableCollection<ModrinthProjectViewModel>(
                projects.Select(p => new ModrinthProjectViewModel(new SCL.Core.Models.ModrinthProject
                {
                    ProjectId = p.Id.ToString(),
                    Title = p.Name,
                    Description = p.Summary,
                    IconUrl = p.IconUrl,
                    Downloads = (int)Math.Min(int.MaxValue, p.DownloadCount),
                    ProjectType = pt,
                    ClientSide = "all",
                })
                {
                    DownloadCommand = DownloadModrinthCommand
                }));

            // Also search Modrinth (first page only, independent of pagination state)
            var modrinthResult = await _modrinth.SearchProjectsAsync(
                DownloadTab switch { 1 => "modpack", 2 => "mod", 3 => "resourcepack", 4 => "shader", 5 => "mod", _ => "mod" },
                SearchQuery, 30, 0);
            var mrProjects = (modrinthResult?.Hits ?? []).Select(p => new ModrinthProjectViewModel(p)
            {
                DownloadCommand = DownloadModrinthCommand
            }).ToList();

            // Merge: CurseForge first, then Modrinth
            ModrinthProjects = new ObservableCollection<ModrinthProjectViewModel>(
                mrProjects);
            IsModrinthEmpty = ModrinthProjects.Count == 0;
            IsCurseforgeEmpty = CurseforgeProjects.Count == 0;
            IsLoading = false;
            StatusText = $"Found {ModrinthProjects.Count} (Modrinth) + {CurseforgeProjects.Count} (CurseForge) projects";
        }
        catch (Exception ex)
        {
            IsCurseforgeEmpty = true;
            CurseforgeProjects = new ObservableCollection<ModrinthProjectViewModel>();
            _log.Error($"CurseForge search failed: {ex.Message}");
        }
    }
    [RelayCommand]
    private async Task SearchModrinthAsync()
    {
        if (DownloadTab < 1 || DownloadTab > 5) return;
        var pt = GetModrinthProjectType();
        IsLoading = true; StatusText = "Searching..."; HasModrinthError = false;
        try
        {
            var result = await _modrinth.SearchProjectsAsync(pt, SearchQuery, 30, _modrinthOffset);
            if (result == null)
            {
                HasModrinthError = true; IsModrinthEmpty = true;
                ModrinthProjects = [];
                StatusText = "Search failed";
                return;
            }

            var vms = result.Hits.Select(p => new ModrinthProjectViewModel(p)
            {
                DownloadCommand = DownloadModrinthCommand
            }).ToList();

            if (_modrinthOffset == 0)
            {
                ModrinthProjects = new ObservableCollection<ModrinthProjectViewModel>(vms);
            }
            else
            {
                foreach (var vm in vms) ModrinthProjects.Add(vm);
            }

            _modrinthTotal = result.TotalHits;
            HasMoreModrinth = ModrinthProjects.Count < result.TotalHits;
            IsModrinthEmpty = ModrinthProjects.Count == 0;
            IsLoading = false;
            StatusText = IsModrinthEmpty
                ? "No results found. Try a different search term."
                : $"Found {ModrinthProjects.Count} of {result.TotalHits} projects";
        }
        catch (Exception ex)
        {
            IsLoading = false;
            HasModrinthError = true;
            if (_modrinthOffset == 0)
                ModrinthProjects = new ObservableCollection<ModrinthProjectViewModel>();
            IsModrinthEmpty = ModrinthProjects.Count == 0;
            StatusText = $"Search failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task LoadMoreModrinthAsync()
    {
        if (!HasMoreModrinth || IsLoading) return;
        _modrinthOffset = ModrinthProjects.Count;
        IsLoading = true;
        await SearchModrinthAsync();
        IsLoading = false;
    }

    [RelayCommand]
    private async Task DownloadModrinthAsync(ModrinthProjectViewModel? project)
    {
        if (project == null || SelectedTargetInstance == null) return;
        IsDownloading = true; StatusText = $"Downloading {project.Title}...";
        try
        {
            var instanceDir = _config.GetInstanceDir(SelectedTargetInstance.Id);
            var targetDir = DownloadTab switch
            {
                1 or 2 => Path.Combine(instanceDir, "mods"),
                3 => Path.Combine(instanceDir, "resourcepacks"),
                4 => Path.Combine(instanceDir, "shaderpacks"),
                5 => Path.Combine(instanceDir, "saves"),
                _ => instanceDir
            };
            var versions = await _modrinth.GetProjectVersionsAsync(project.ProjectId);
            var latest = versions.FirstOrDefault();
            if (latest == null) { StatusText = "No available version found"; return; }
            await _modrinth.DownloadProjectFileAsync(latest, targetDir, new Progress<double>(p => DownloadProgress = p));
            StatusText = $"{project.Title} download complete!";
        }
        catch (Exception ex) { StatusText = $"Download failed: {ex.Message}"; }
        finally { IsDownloading = false; }
    }

    // ===== Helpers =====
    /// <summary>Returns the Modrinth project_type facet value based on current tab + category filter.</summary>
    private string GetModrinthProjectType()
    {
        // If a specific category is selected (non-zero), use it
        if (ModrinthCategory > 0)
            return ModrinthCategory switch { 1 => "mod", 2 => "modpack", 3 => "resourcepack", 4 => "shader", _ => "mod" };

        // Otherwise use the current tab
        return DownloadTab switch { 1 => "modpack", 2 => "mod", 3 => "resourcepack", 4 => "shader", 5 => "mod", _ => "mod" };
    }
    private static void AddTaskIfMissing(string path, string url, List<(string, string, string?)> tasks, string? sha1 = null)
    {
        if (!File.Exists(path)) { var d = Path.GetDirectoryName(path); if (!string.IsNullOrEmpty(d)) Directory.CreateDirectory(d); tasks.Add((url, path, sha1)); }
    }

    private void CreateInstanceForVersion(string versionId)
    {
        var existing = _config.Config.Instances.FirstOrDefault(i => i.VersionId == versionId);
        if (existing != null) { _config.Config.LastInstanceId = existing.Id; SelectedTargetInstance = existing; return; }
        var inst = new GameInstance { Name = $"{versionId} Vanilla", VersionId = versionId };
        _config.Config.Instances.Add(inst); _config.Config.LastInstanceId = inst.Id;
        Instances.Add(inst); SelectedTargetInstance = inst;
    }

    private void RefreshInstances() { Instances = new ObservableCollection<GameInstance>(_config.Config.Instances); SelectedTargetInstance = Instances.FirstOrDefault(i => i.Id == _config.Config.LastInstanceId) ?? Instances.FirstOrDefault(); }

    private string? GetCurrentInstanceDir() => _config.GetInstanceDir(SelectedTargetInstance?.Id ?? _config.Config.LastInstanceId);

    private static string ClassifyVersion(string id, string type)
    {
        if (IsAprilFools(id)) return "April Fools";
        return type switch { "release" => "Release", "snapshot" => "Snapshot", "old_alpha" or "old_beta" => "Old", _ => "Snapshot" };
    }

    private static bool IsAprilFools(string id) => id is "15w14a" or "1.RV-Pre1" or "3D Shareware v1.34" or "20w14infinite" or "22w13oneBlockAtATime" or "23w13a_or_b" or "24w14potato" or "1.1.af" or "1.af";
}
