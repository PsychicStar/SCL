# CLAUDE.md — SCL Launcher

## Project Identity

A **Minecraft Launcher** built with **C# (.NET 8.0) + Avalonia UI 12**, inspired by PCL2/HMCL. It provides vanilla Minecraft installation, mod loader support (Fabric/Forge/NeoForge), Modrinth mod browsing, Microsoft OAuth login, and multi-instance management.

**Solution file**: `SCL.sln` — two projects:

| Project | Type | Purpose |
|---------|------|---------|
| `SCL.Core` | Class Library (net8.0) | Models + business logic services. **No UI dependencies.** |
| `SCL.UI` | Avalonia Desktop (net8.0) | MVVM UI with CommunityToolkit.Mvvm. |

---

## Quick Start

### Build & Run

```powershell
# Ensure dotnet is on PATH (fresh terminal after install)
$env:Path = [System.Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [System.Environment]::GetEnvironmentVariable("Path","User")

# Build entire solution
dotnet build SCL.sln

# Kill stale process if SCL.UI.exe is locked
Stop-Process -Name "SCL.UI" -Force -ErrorAction SilentlyContinue

# Run
dotnet run --project SCL.UI
```

Targets **.NET 8.0** — do NOT upgrade to net10.0 (Avalonia template default). The `.csproj` files explicitly pin this.

### Prerequisites

- .NET 8.0 SDK
- Windows 10+ (Avalonia renders via DirectX/OpenGL)
- Java runtime (auto-detected or auto-downloaded via Adoptium API)

---

## Architecture

### Layer Diagram

```
┌──────────────────────────────────────────────┐
│ SCL.UI                                       │
│  App.axaml.cs ──► DI Container (ServiceCollection)
│  MainWindow    ──► Sidebar + ContentControl   │
│  Views/        ──► .axaml UserControls        │
│  ViewModels/   ──► MVVM via CommunityToolkit   │
│  Converters/   ──► IValueConverter impls      │
│  Styles/       ──► Themes.axaml custom styles │
├──────────────────────────────────────────────┤
│ SCL.Core                                     │
│  Services/     ──► 11 singleton services      │
│  Models/       ──► JSON-serializable DTOs     │
│  Helpers/      ──► HttpClientProvider         │
└──────────────────────────────────────────────┘
```

### DI Scopes

| Layer | Scope | Registration |
|-------|-------|-------------|
| Services (Core) | **Singleton** | All 11 services in `App.axaml.cs` → `ConfigureServices()` |
| ViewModels (UI) | **Transient** | `services.AddTransient<T>()` — new instance per navigation click |
| Views (UI) | No DI | DataTemplates in `App.axaml` map VM type → View type |
| `HttpClient` | Singleton | `HttpClientProvider.GetClient()` registered as singleton |

### Navigation Flow

```
MainWindowViewModel
  ├── NavigationItems[] (list of {Title, ViewModelType})
  ├── SelectedItem → triggers OnSelectedItemChanged()
  │     └── CurrentPage = IServiceProvider.GetRequiredService(ViewModelType)
  └── CurrentPage → bound to ContentControl.Content
        └── DataTemplate resolves VM type → View type (from App.axaml)
```

**Adding a new page requires changes in 3 places:**
1. `App.axaml.cs` — DI registration (`services.AddTransient<NewPageViewModel>()`)
2. `App.axaml` — DataTemplate mapping (`vm:NewPageViewModel` → `views:NewPage`)
3. `MainWindowViewModel.cs` — `NavigationItems` list

### Service Dependencies

```
ConfigService (no deps)
LogService (no deps)
HttpClientProvider (static)
VersionService → HttpClient
DownloadService → HttpClient, ConfigService
JavaService → ConfigService, HttpClient, DownloadService, LogService
LaunchService → ConfigService, DownloadService, LogService
AuthService → HttpClient, ConfigService, LogService
FabricService → HttpClient, ConfigService, DownloadService, LogService
ForgeService → HttpClient, ConfigService, JavaService, LogService
NeoForgeService → HttpClient, ConfigService, JavaService, LogService
ModrinthService → HttpClient, ConfigService, DownloadService, LogService
```

---

## Project File Map

```
SCL/
├── SCL.sln
├── SCL.Core/
│   ├── SCL.Core.csproj          # net8.0, ImplicitUsings, Nullable
│   ├── Helpers/
│   │   └── HttpClientProvider.cs # Shared HttpClient singleton (10min timeout)
│   ├── Models/
│   │   ├── AssetIndex.cs         # AssetIndex + AssetObject (Mojang resource files)
│   │   ├── AuthModels.cs         # Microsoft/Xbox/Minecraft auth DTOs + PlayerAccount
│   │   ├── DownloadProgressReport.cs # Progress with %, speed, ETA, formatted text
│   │   ├── GameInstance.cs       # Instance (Id, Name, VersionId, Java, Memory)
│   │   ├── JavaInfo.cs           # Detected Java runtime info
│   │   ├── LogEntry.cs           # Log line with Timestamp + Level enum
│   │   ├── MinecraftVersion.cs   # Version entry in download list
│   │   ├── ModrinthModels.cs     # Modrinth API DTOs (Project, Version, File, etc.)
│   │   ├── SCLConfig.cs          # Root config POCO (serialized to config.json)
│   │   ├── VersionDetails.cs     # Mojang version JSON models (libraries, args, etc.)
│   │   └── VersionManifest.cs    # Mojang version_manifest_v2.json models
│   └── Services/
│       ├── AuthService.cs        # Microsoft OAuth → Xbox Live → XSTS → Minecraft
│       ├── ConfigService.cs      # JSON config load/save + directory paths
│       ├── DownloadService.cs    # File download (resume, parallel, SHA1)
│       ├── FabricService.cs      # Fabric loader install via meta.fabricmc.net
│       ├── ForgeService.cs       # Forge install via MinecraftForge installer JAR
│       ├── JavaService.cs        # Java detection (13 paths + PATH + java -version)
│       ├── LaunchService.cs      # Process launch: JVM args, game args, natives
│       ├── LogService.cs         # ObservableCollection<LogEntry> + OnLogAdded event
│       ├── ModrinthService.cs    # Modrinth API v2 search + download + deps
│       ├── NeoForgeService.cs    # NeoForge install via NeoForged installer JAR
│       └── VersionService.cs     # Mojang version manifest (10-min cache)
├── SCL.UI/
│   ├── SCL.UI.csproj            # net8.0, WinExe, Avalonia 12, CommunityToolkit.Mvvm
│   ├── Program.cs               # Entry point (STAThread)
│   ├── App.axaml                # Styles (FluentTheme + Themes.axaml) + DataTemplates
│   ├── App.axaml.cs             # DI container setup (ServiceCollection)
│   ├── MainWindow.axaml         # Sidebar (ListBox nav) + ContentControl shell
│   ├── MainWindow.axaml.cs      # Window state save/restore
│   ├── app.manifest             # Windows DPI awareness
│   ├── Converters/
│   │   ├── LogColorConverter.cs # LogLevel → SolidColorBrush
│   │   └── TabActiveConverter.cs# bool → Brush (备用)
│   ├── Models/
│   │   └── NavigationItem.cs    # Sidebar nav item (Title, ViewModelType)
│   ├── Styles/
│   │   └── Themes.axaml         # Custom styles: Button.accent, .tab, .play, ListBox
│   ├── ViewModels/
│   │   ├── ViewModelBase.cs     # ObservableObject base
│   │   ├── MainWindowViewModel.cs
│   │   ├── HomePageViewModel.cs
│   │   ├── DownloadPageViewModel.cs
│   │   ├── InstancesPageViewModel.cs
│   │   ├── LogsPageViewModel.cs
│   │   └── SettingsPageViewModel.cs
│   └── Views/
│       ├── HomePage.axaml(.cs)
│       ├── DownloadPage.axaml(.cs)
│       ├── InstancesPage.axaml(.cs)
│       ├── LogsPage.axaml(.cs)
│       └── SettingsPage.axaml(.cs)
├── AGENTS.md                   # Agent workflow guide (dynamic, updated frequently)
├── 优化方案.md                  # Full audit document (reference, may be out of date)
└── 项目开发与优化指南.md         # Project roadmap & dev guide (this file's companion)
```

---

## Avalonia 12 Critical Rules

### Compiled Bindings (`AvaloniaUseCompiledBindingsByDefault=true`)

1. **Cross-assembly DataTypes MUST include assembly name:**
   ```xml
   xmlns:models="clr-namespace:SCL.Core.Models;assembly=SCL.Core"
   ```
   Without `;assembly=SCL.Core`, compiled bindings fail at runtime.

2. **Cannot use ancestor DataContext binding in compiled mode** — `{Binding DataContext.Foo, RelativeSource={RelativeSource AncestorType=ItemsControl}}` breaks because compiled bindings see DataContext as `object`. **Solution**: add ICommand properties on the model object and wire them in the ViewModel.

3. **Negating bools** — `{Binding !IsInstalled}` works in compiled bindings.

4. **StringFormat escaping** — `{}{0:yyyy-MM-dd}` prefix escapes curly braces (without it, `{0:yyyy-MM-dd}` is parsed as markup extension).

### XAML Layout Gotchas

- **Grid has NO `Spacing` property** — use child `Margin` instead.
- **`TextBox.Watermark` is obsolete** → use `PlaceholderText`.
- **`ExtendClientAreaToDecorationsHint="True"` on Windows** creates double title bar buttons (system minimize/maximize/close + custom ones). Don't use it unless you remove the custom title bar entirely.

### CommunityToolkit.Mvvm (v8.4.2) Conventions

- `[RelayCommand]` on `async Task FooAsync()` → generates `FooCommand` (strips "Async" suffix)
- `[RelayCommand]` on `async Task FooAsync(T param)` → generates `FooCommand` with `AsyncRelayCommand<T>`
- `[ObservableProperty]` on `_camelCase` → generates `CamelCase` property
- `partial void OnXxxChanged(Y value)` → called when `[ObservableProperty]` changes
- **Do NOT** add `ICommand` to models in `SCL.Core` — adds WPF/Avalonia dependency to a pure library

---

## Common Development Patterns

### Pattern: Adding a new service

```csharp
// 1. Create SCL.Core/Services/NewService.cs
public class NewService
{
    private readonly HttpClient _http;
    private readonly LogService _log;
    public NewService(HttpClient http, LogService log) { ... }
}

// 2. Register in App.axaml.cs → ConfigureServices()
services.AddSingleton<NewService>();

// 3. Inject into ViewModel constructor
public SomePageViewModel(NewService newService) { ... }
```

### Pattern: Adding a new page

```csharp
// 1. Create ViewModels/NewPageViewModel.cs
public partial class NewPageViewModel : ViewModelBase { ... }

// 2. Create Views/NewPage.axaml + .axaml.cs

// 3. Register DI → App.axaml.cs
services.AddTransient<NewPageViewModel>();

// 4. Add DataTemplate → App.axaml
<DataTemplate DataType="{x:Type vm:NewPageViewModel}">
    <views:NewPage />
</DataTemplate>

// 5. Add NavigationItem → MainWindowViewModel.cs
new() { Title = "新页面", ViewModelType = typeof(NewPageViewModel) }
```

### Pattern: Adding a command to items in ItemsControl

```csharp
// In model (SCL.Core/Models):
public ICommand? InstallCommand { get; set; }  // TEMPORARY: move to UI wrapper later

// In ViewModel when creating items:
version.InstallCommand = OpenInstallDialogCommand;  // [RelayCommand] in VM

// In XAML:
<Button Command="{Binding InstallCommand}" CommandParameter="{Binding}" />
```

---

## Known Issues & Gotchas

### Bugs to Fix (Priority Order)

| # | Issue | Location | Impact |
|---|-------|----------|--------|
| 1 | Download resume progress is byte count, not % | `DownloadService.cs:70` | Progress bar jumps wrong |
| 2 | Core models have ICommand → leaks WPF dep into pure lib | `MinecraftVersion.cs`, `ModrinthModels.cs`, `GameInstance.cs` | Breaks layering |

### Design Decisions

- **Singleton services are intentional** — shared state (config, logs, auth) needs to be consistent across pages. Each is designed to be thread-safe.
- **Transient ViewModels** — each page navigation creates a fresh VM instance. This means ViewModels don't persist state between navigations. Use `ConfigService` for persistent state.
- **No service interfaces yet** — the 11 services are concrete classes without interfaces. Extracting interfaces (`IVersionService`, `IAuthService`, etc.) would enable unit testing but is deferred to Phase 3.
- **.NET 8.0 target** — kept intentionally (not 10.0) for maximum compatibility. Minecraft launchers need to run on old machines.

---

## Build & Test Commands

```powershell
# Build
dotnet build SCL.sln

# Build Release
dotnet build SCL.sln -c Release

# Publish (single-file executable)
dotnet publish SCL.UI -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true

# Clean (removes bin/obj)
dotnet clean SCL.sln
```

---

## External APIs Used

| API | URL | Purpose |
|-----|-----|---------|
| Mojang Version Manifest | `https://piston-meta.mojang.com/mc/game/version_manifest_v2.json` | List all MC versions |
| Mojang Resources | `https://resources.download.minecraft.com/` | Assets (sounds, textures, etc.) |
| Microsoft OAuth | `https://login.microsoftonline.com/consumers/oauth2/v2.0/` | MS account login |
| Xbox Live Auth | `https://user.auth.xboxlive.com/user/authenticate` | XBL token |
| XSTS Auth | `https://xsts.auth.xboxlive.com/xsts/authorize` | XSTS token |
| Minecraft Auth | `https://api.minecraftservices.com/authentication/login_with_xbox` | MC token |
| Minecraft Profile | `https://api.minecraftservices.com/minecraft/profile` | Player profile/skin |
| Fabric Meta | `https://meta.fabricmc.net/v2/` | Fabric loader versions |
| Forge Promotions | `https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json` | Forge versions |
| Forge Maven | `https://maven.minecraftforge.net/` | Forge installer downloads |
| NeoForge Maven | `https://maven.neoforged.net/` | NeoForge installer downloads |
| Modrinth API v2 | `https://api.modrinth.com/v2/` | Mod/resource pack search |
| Adoptium API | `https://api.adoptium.net/v3/` | Java runtime downloads |

---

## Key Design Patterns to Follow

1. **All network calls go through `HttpClientProvider.GetClient()`** — never `new HttpClient()`.
2. **Use `LogService` for all user-visible messages** — Info/Warn/Error/Game/GameError levels.
3. **Preferences persist via `ConfigService.Save()` and `ConfigService.Config`** — never write to disk directly.
4. **ViewModels use `[ObservableProperty]` + `[RelayCommand]`** — don't manually implement INotifyPropertyChanged.
5. **Async operations use `async Task` + `CancellationToken`** — no `async void` except for Avalonia event handlers.
6. **Progress reporting uses `IProgress<double>`** (0-100 percentage) — consistent across all services.

---

## Refactoring Targets (Future)

1. **Extract service interfaces** — `IServiceCollection` registrations make this easy later.
2. **Remove ICommand from Core models** — create UI-layer wrappers (`VersionItemViewModel`, `ModrinthProjectViewModel`).
3. **~~Inject `DownloadService` into ForgeService/NeoForgeService~~** ✅ Done — both services now constructor-inject `DownloadService`.
4. **~~Add global toast/notification system~~** ✅ Done — `ToastService` with `ShowInfo/ShowWarning/ShowError/ShowSuccess`, auto-dismiss, type-colored icon, fade animation, bottom-right overlay.
5. **Add proper logging file sink** — currently logs are in-memory only (ObservableCollection, max 1000 lines).
6. **~~Add Windows screen validation on window restore~~** ✅ Done — `RestoreWindowState()` uses `Screens.ScreenFromPoint()` with primary-screen fallback.
