# SCL Launcher — Agent Instructions

## Project Overview

Minecraft launcher in C# + Avalonia UI 12. Two projects in `SCL.sln`:
- `SCL.Core` — Models + Services (pure C#, no UI dependencies)
- `SCL.UI` — Avalonia desktop app (WPF-style XAML, MVVM via CommunityToolkit.Mvvm v8.4.2)

Targets **.NET 8.0** — do NOT upgrade to net10.0 (Avalonia template default).

---

## Quick Reference

### Build & Run

```powershell
# PATH fix in PowerShell (needed once per session)
$env:Path = [System.Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [System.Environment]::GetEnvironmentVariable("Path","User")

# Build
dotnet build SCL.sln

# Kill stale process (if SCL.UI.exe is locked)
Stop-Process -Name "SCL.UI" -Force -ErrorAction SilentlyContinue

# Run
dotnet run --project SCL.UI

# Publish (single-file exe)
dotnet publish SCL.UI -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true

# Clean
dotnet clean SCL.sln
```

### Key NuGet Packages

| Package | Version | Purpose |
|---------|---------|---------|
| Avalonia / Avalonia.Desktop | 12.0.4 | UI framework |
| Avalonia.Themes.Fluent | 12.0.4 | Fluent design theme |
| CommunityToolkit.Mvvm | 8.4.2 | MVVM source generators |
| TextCopy | 6.2.1 | Clipboard access |
| Microsoft.Extensions.DependencyInjection | 10.0.8 | DI container |

---

## Architecture

### Layer Diagram

```
SCL.UI (Avalonia MVVM)
  ├── Views/           ← .axaml UserControls (no DI, resolved via DataTemplates)
  ├── ViewModels/      ← Transient DI, holds [ObservableProperty] + [RelayCommand]
  ├── Converters/      ← IValueConverter: LogColorConverter, TabActiveConverter
  ├── Styles/Themes.axaml ← Custom styles: Button.accent, .tab, .play, .active, ListBox
  └── Models/          ← NavigationItem (UI-only model)
       │
       │ depends on
       ▼
SCL.Core (Pure C#, net8.0)
  ├── Services/        ← 11 Singleton services (business logic, network, auth)
  ├── Models/          ← JSON-serializable DTOs / POCOs
  └── Helpers/         ← HttpClientProvider (shared HttpClient singleton)
```

### DI Scopes

| Layer | Scope | Where Registered | Why |
|-------|-------|-----------------|-----|
| Services (Core) | **Singleton** | `App.axaml.cs` → `ConfigureServices()` | Shared state (config, auth, logs) must be consistent |
| ViewModels (UI) | **Transient** | Same file | Fresh state per navigation click |
| Views (UI) | No DI | `App.axaml` DataTemplates | Avalonia resolves VM→View by type |
| `HttpClient` | Singleton | `ConfigureServices()` | Connection pooling, one User-Agent header |

### Navigation Flow

```
MainWindowViewModel
  ├── NavigationItems[] = [
  │     { Title="首页", ViewModelType=typeof(HomePageViewModel) },
  │     { Title="下载中心", ViewModelType=typeof(DownloadPageViewModel) },
  │     { Title="实例管理", ViewModelType=typeof(InstancesPageViewModel) },
  │     { Title="运行日志", ViewModelType=typeof(LogsPageViewModel) },
  │     { Title="设置", ViewModelType=typeof(SettingsPageViewModel) }
  │   ]
  ├── SelectedItem → OnSelectedItemChanged()
  │     └── CurrentPage = _serviceProvider.GetRequiredService(value.ViewModelType)
  └── CurrentPage → ContentControl.Content
        └── DataTemplate in App.axaml maps VM type → View type
```

### Service Dependency Graph

```
ConfigService ──── (no deps)
LogService ─────── (no deps)
HttpClientProvider  (static helper)
    │
    ├── VersionService ── Http
    ├── DownloadService ── Http, Config
    ├── JavaService ────── Http, Config, Download, Log
    ├── LaunchService ──── Config, Download, Log
    ├── AuthService ────── Http, Config, Log
    ├── FabricService ──── Http, Config, Download, Log
    ├── ForgeService ───── Http, Config, Java, Log  ← also needs Download (currently hard-newed!)
    ├── NeoForgeService ── Http, Config, Java, Log  ← also needs Download (currently hard-newed!)
    └── ModrinthService ── Http, Config, Download, Log
```

### Critical DI Note

`MainWindow` constructor takes `ConfigService` **directly injected in `App.axaml.cs`**, NOT resolved from DI container:

```csharp
// App.axaml.cs:27
desktop.MainWindow = new MainWindow(Services.GetRequiredService<ConfigService>())
{
    DataContext = Services.GetRequiredService<MainWindowViewModel>()
};
```

Every other dependency flows through constructor injection.

---

## Avalonia 12 Gotchas

### Compiled Bindings (`AvaloniaUseCompiledBindingsByDefault=true`)

1. **Cross-assembly DataTypes MUST include assembly name:**
   ```xml
   xmlns:models="clr-namespace:SCL.Core.Models;assembly=SCL.Core"
   ```
   Without `;assembly=SCL.Core`, compiled bindings fail at runtime with "Unable to resolve type".

2. **Cannot use ancestor DataContext binding in compiled mode:**
   ```xml
   <!-- ❌ BROKEN — compiled bindings see DataContext as `object` -->
   Command="{Binding DataContext.FooCommand, RelativeSource={RelativeSource AncestorType=ItemsControl}}"

   <!-- ✅ FIX: add ICommand property on the model object, wire it in the ViewModel -->
   Command="{Binding FooCommand}"   <!-- model.FooCommand = viewModel.FooCommand -->
   ```

3. **Negating bools:**
   ```xml
   <Button IsVisible="{Binding !IsInstalled}" />
   ```

4. **StringFormat escaping** — use `{}{0:format}` to escape curly braces:
   ```xml
   <TextBlock Text="{Binding ReleaseTime, StringFormat={}{0:yyyy-MM-dd}}" />
   ```

### XAML Layout

- **Grid has NO `Spacing` property** — use child `Margin` instead.
- **`TextBox.Watermark` is obsolete** → use `PlaceholderText`.
- **`ExtendClientAreaToDecorationsHint="True"` on Windows** creates double title bar buttons (system minimize/maximize/close + custom). Don't use it with custom title bar.

### CommunityToolkit.Mvvm Conventions

| Annotation | Behavior | Example |
|-----------|----------|---------|
| `[ObservableProperty]` | Generates property from `_camelCase` field | `_statusText` → `StatusText` |
| `[RelayCommand]` on `async Task FooAsync()` | Generates `FooCommand` (strips "Async") | `LaunchAsync()` → `LaunchCommand` |
| `[RelayCommand]` on `async Task FooAsync(T)` | Generates `FooCommand` with `AsyncRelayCommand<T>` | Accepts command parameter |
| `partial void OnXxxChanged(Y)` | Called when `[ObservableProperty]` changes | `OnSelectedItemChanged(NavigationItem?)` |

---

## Common Fix Patterns

### Pattern 1: Add a new page (3 places to touch)

```
1. App.axaml.cs  → services.AddTransient<NewPageViewModel>();
2. App.axaml     → <DataTemplate DataType="{x:Type vm:NewPageViewModel}"><views:NewPage /></DataTemplate>
3. MainWindowViewModel.cs → new() { Title = "页面名", ViewModelType = typeof(NewPageViewModel) }
```

### Pattern 2: Add a new service

```
1. Create SCL.Core/Services/NewService.cs with constructor DI
2. App.axaml.cs → services.AddSingleton<NewService>();
3. Inject into ViewModels that need it
```

### Pattern 3: Wire commands to ItemsControl items

```csharp
// In ViewModel
[RelayCommand] private void InstallItem(MinecraftVersion version) { ... }

// When creating items
foreach (var v in versions)
    v.InstallCommand = InstallItemCommand;  // RelayCommand auto-generated

// In XAML
<Button Command="{Binding InstallCommand}" CommandParameter="{Binding}" />
```

**⚠️ Caveat**: This puts `ICommand` on Core models, leaking WPF/Avalonia dependency. The proper fix (deferred to Phase 3) is to create UI-layer wrapper ViewModels. If you can avoid adding more ICommand properties to Core models, do so.

### Pattern 4: Report progress

```csharp
var progress = new Progress<double>(p =>
{
    DownloadProgress = p;  // 0-100, bound to ProgressBar
    ProgressStatus = $"{p:F0}% · 剩余 {estimate}";
});
await _download.DownloadParallelAsync(tasks, progress, ct);
```

---

## Coding Standards (Enforced)

### Async
- ✅ `async Task` with `CancellationToken` for all IO
- ✅ `IProgress<T>` for progress reporting (0-100 scale)
- ❌ No `async void` (except Avalonia event handlers)
- ❌ No `.Result` or `.Wait()` — deadlock risk

### Error Handling
```csharp
// ❌ NEVER silently swallow exceptions
catch { return []; }

// ✅ ALWAYS log at minimum
catch (Exception ex) { _log.Error($"Context: {ex.Message}"); return []; }
```

### Dependency Injection
```csharp
// ❌ NEVER `new` up a service that has its own dependencies
var download = new DownloadService(_http, _config);  // BAD

// ✅ ALWAYS inject via constructor
public ForgeService(..., DownloadService download) { _download = download; }
```

### File Organization
- Models → `SCL.Core/Models/` (PascalCaseNoun.cs)
- Services → `SCL.Core/Services/` (PascalCaseVerbService.cs)
- ViewModels → `SCL.UI/ViewModels/` (PascalCasePageViewModel.cs)
- Views → `SCL.UI/Views/` (PascalCasePage.axaml + .axaml.cs)

---

## Known Bugs (From Full Code Audit)

### High (Feature Broken / UX Poor)

| # | Bug | File:Line | Impact |
|---|-----|-----------|--------|
| 5 | Core models have `ICommand?` properties — leaks WPF dep into pure library | `MinecraftVersion.cs`, `ModrinthModels.cs`, `GameInstance.cs` | Architecture |

### Already Fixed ✅

| Issue | Fix |
|-------|-----|
| ConfigService `_configDir` migrated to custom MinecraftDir | `Load()` no longer moves `_configDir`/`_configPath`; config.json stays in `.sclminecraft/config/` |
| LaunchService nested `arguments.game` arrays | `SelectMany` flattens arrays + strings into flat arg list |
| `DownloadParallelAsync` file-count % → byte-count % | HEAD pre-scan for `Content-Length` + `downloadedBytes/totalBytes*100` |
| Tab 高亮（下载中心） | `Classes.active` binding to `IsTabXActive` / `IsCatXActive` |
| 首页实例选择器 | `ComboBox` with `SelectedItem="{Binding SelectedInstance}"` |
| 内存滑块 | `Slider` 512-32768 with `MemoryDisplay` |
| 日志颜色分级 | `LogColorConverter` — Error=Red, Warn=Yellow, Game=Blue, Info=Gray |
| 日志自动滚动 | `LogService.OnLogAdded` → `ListBox.ScrollIntoView(ItemCount - 1)` |
| 点击日志行复制 | `Tapped` event → `ClipboardService.SetTextAsync()` |
| AuthService `ExchangeCodeForTokenAsync` NRE on missing `refresh_token` | `TryGetProperty` safe read, same pattern as `RefreshMicrosoftTokenAsync` |
| 下载安装确认对话框 | `ShowInstallDialog` overlay with Forge/Fabric/NeoForge checkboxes |
| 下载进度条取消按钮 | `CancelDownloadCommand` + `_cts.Cancel()`, Vanilla/Other tabs both have cancel button |
| SHA1 校验所有下载文件 | `DownloadFileAsync` + `DownloadFileAndGetSizeAsync` both verify SHA1; `LogService.Error` on mismatch; callers pass sha1 from library artifacts & assets |
| ExtractNatives 按 rules 过滤平台 | `IsLibraryAllowedOnCurrentOs()` checks lib.Rules before extracting native DLLs |
| 窗口位置屏幕校验 | `Screens.ScreenFromPoint()` validates saved position; falls back to primary screen (+100 offset) if monitor disconnected |
| ForgeService/NeoForgeService DI bypass | Both now constructor-inject `DownloadService`; no `new DownloadService(...)` anywhere |
| 静默吞异常 → LogService.Error | All non-static catch blocks log via `_log.Error`; 9 catches fixed across ModrinthService, DownloadService, ForgeService, NeoForgeService, LaunchService |
| 系统托盘图标 | 关闭窗口→最小化到托盘；右键菜单含「显示主窗口」+「退出」；`SCLConfig.CloseToTray` 开关；32×32 方块棕色简易图标 |
| Modrinth 分类筛选 + 分页 | `SearchProjectsAsync` 支持 offset/limit 参数 + 返回 `total_hits`；类型筛选按钮（All/Mod/Modpack/Resource Pack/Shader）；Load More 按钮 |

---

## File Layout (Complete)

```
SCL/
├── SCL.sln
├── CLAUDE.md                      ← Project architecture doc for AI
├── AGENTS.md                      ← This file — agent workflow guide
├── 项目开发与优化指南.md            ← Dev roadmap + UX guide + coding standards
├── 优化方案.md                     ← Original audit (reference, may be outdated)
├── SCL.Core/
│   ├── SCL.Core.csproj
│   ├── Helpers/
│   │   └── HttpClientProvider.cs  ← Shared HttpClient (10min timeout, User-Agent: SCL-Launcher/1.0)
│   ├── Models/
│   │   ├── AssetIndex.cs          ← Mojang assets JSON model
│   │   ├── AuthModels.cs          ← Microsoft/Xbox/Minecraft auth DTOs + PlayerAccount
│   │   ├── DownloadProgressReport.cs ← %, speed, ETA, formatted status text
│   │   ├── GameInstance.cs        ← Instance entity (Id, Name, VersionId, Java, Memory)
│   │   ├── JavaInfo.cs            ← Detected Java (Path, Version, MajorVersion, Vendor)
│   │   ├── LogEntry.cs            ← Log row (Timestamp, Message, LogLevel enum)
│   │   ├── MinecraftVersion.cs    ← Version entry in download list
│   │   ├── ModrinthModels.cs      ← Modrinth API v2 DTOs
│   │   ├── SCLConfig.cs           ← Root config POCO → serialized to config.json
│   │   ├── VersionDetails.cs      ← Mojang version JSON (libraries, args, logging, downloads)
│   │   └── VersionManifest.cs     ← version_manifest_v2.json model
│   └── Services/
│       ├── AuthService.cs         ← MS OAuth2 → XBL → XSTS → MC token chain + PKCE
│       ├── ConfigService.cs       ← JSON config load/save + directory path helpers
│       ├── DownloadService.cs     ← Single + parallel file download (resume support)
│       ├── FabricService.cs       ← meta.fabricmc.net API + loader install
│       ├── ForgeService.cs        ← MinecraftForge installer runner
│       ├── JavaService.cs         ← Java detection (13 dirs + PATH + java -version)
│       ├── LaunchService.cs       ← Process spawn: JVM args + game args + natives
│       ├── LogService.cs          ← ObservableCollection<LogEntry> + OnLogAdded event
│       ├── ModrinthService.cs     ← Modrinth API v2 search + download + dependency resolution
│       ├── NeoForgeService.cs     ← NeoForged installer runner
│       └── VersionService.cs      ← Mojang version manifest (10-min cache)
└── SCL.UI/
    ├── SCL.UI.csproj
    ├── Program.cs                 ← Entry point [STAThread]
    ├── App.axaml                  ← FluentTheme + Themes.axaml + DataTemplates (VM→View)
    ├── App.axaml.cs               ← IServiceProvider / DI container setup
    ├── MainWindow.axaml           ← Sidebar (ListBox) + ContentControl shell
    ├── MainWindow.axaml.cs        ← Window state save/restore + screen validation
    ├── app.manifest               ← Windows DPI awareness
    ├── Converters/
    │   ├── LogColorConverter.cs   ← LogLevel → SolidColorBrush (Red/Yellow/Blue/Gray)
    │   └── TabActiveConverter.cs  ← bool → Brush (backup, unused since CSS class approach)
    ├── Models/
    │   └── NavigationItem.cs      ← Sidebar nav entry (Title, ViewModelType)
    ├── Styles/
    │   └── Themes.axaml           ← Button.accent, .tab, .play, .active classes + ListBox
    ├── ViewModels/
    │   ├── ViewModelBase.cs       ← ObservableObject base
    │   ├── MainWindowViewModel.cs ← Navigation list + CurrentPage switching
    │   ├── HomePageViewModel.cs   ← Quick launch + login/logout + instance selector
    │   ├── DownloadPageViewModel.cs ← Version list + Modrinth search + install dialog
    │   ├── InstancesPageViewModel.cs ← CRUD instances + version auto-discovery
    │   ├── LogsPageViewModel.cs   ← Log collection passthrough
    │   └── SettingsPageViewModel.cs ← Java detection + memory slider + dir browser
    └── Views/
        ├── HomePage.axaml(.cs)    ← Play button + instance selector + account panel
        ├── DownloadPage.axaml(.cs)← 6 tab categories + version list + Modrinth results
        ├── InstancesPage.axaml(.cs)← Instance list with select/delete
        ├── LogsPage.axaml(.cs)    ← Colored log list + auto-scroll + click-to-copy
        └── SettingsPage.axaml(.cs)← Memory slider + Java selector + dir browser
```

---

## Development Workflow (For AI Agents)

### When Asked to "Fix a Bug"

1. Identify the file from the known bugs table above
2. Read the file to understand current code
3. Apply the fix (see fix descriptions in `项目开发与优化指南.md`)
4. Run `dotnet build SCL.sln` to verify
5. Do NOT run the app unless asked

### When Asked to "Add a Feature"

1. Determine which layer it belongs to:
   - New API integration → `SCL.Core/Services/`
   - New UI page → `SCL.UI/Views/` + `SCL.UI/ViewModels/`
   - New model → `SCL.Core/Models/`
2. Follow the 3-place registration for new pages
3. Follow DI patterns for new services
4. Add error handling with `LogService`
5. Run `dotnet build SCL.sln` to verify

### When Asked to "Refactor"

1. Check `项目开发与优化指南.md` Section 8 for the refactoring roadmap
2. **Phase 2 first** — light refactoring that doesn't change external behavior
3. **Don't jump to Phase 3** (interface extraction) unless explicitly asked
4. Always verify `dotnet build SCL.sln` after each change

### When Unsure

1. Read `CLAUDE.md` for architecture reference
2. Read `项目开发与优化指南.md` for detailed guidance
3. Read `优化方案.md` for the original audit context
4. Check if similar code already exists in the project
5. Match existing code style (naming, comment density, patterns)

---

## External APIs Reference

| API | Base URL | Usage |
|-----|----------|-------|
| Mojang Version Manifest | `https://piston-meta.mojang.com/mc/game/version_manifest_v2.json` | List all MC versions |
| Mojang Resources | `https://resources.download.minecraft.com/` | Download assets |
| Microsoft OAuth | `https://login.microsoftonline.com/consumers/oauth2/v2.0/` | MS account login |
| Xbox Live Auth | `https://user.auth.xboxlive.com/user/authenticate` | XBL token |
| XSTS Auth | `https://xsts.auth.xboxlive.com/xsts/authorize` | XSTS token |
| Minecraft Auth | `https://api.minecraftservices.com/authentication/login_with_xbox` | MC token |
| Minecraft Profile | `https://api.minecraftservices.com/minecraft/profile` | Player profile/skin |
| Fabric Meta | `https://meta.fabricmc.net/v2/` | Fabric loader versions |
| Forge Promotions | `https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json` | Forge versions |
| Forge Maven | `https://maven.minecraftforge.net/` | Forge installer JARs |
| NeoForge Maven | `https://maven.neoforged.net/` | NeoForge installer JARs |
| Modrinth API v2 | `https://api.modrinth.com/v2/` | Mod/resource pack search |
| Adoptium API | `https://api.adoptium.net/v3/` | Java runtime downloads |
