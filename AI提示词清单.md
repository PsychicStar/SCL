# SCL Launcher — AI Agent 提示词清单

> 目标：把 SCL 做到媲美 PCL2/HMCL 的 Minecraft 启动器。
> 策略：**每次只给 AI 一个小任务**，具体到文件名+行号，最大化 token 利用效率。
> 项目总代码 ~8,655 行，完成度 ~40%。

---

## 使用说明

1. 每次只复制 **一个问题** 发给 AI
2. AI 完成并编译通过后，再发下一个
3. 如果 AI 是新对话，建议先发一句：**"先读 CLAUDE.md 和 AGENTS.md 了解项目"**（约 500 token）
4. 每个问题预期消耗 200-800 token（含回答），远低于泛泛而谈的「完善项目」类提示词

---

# Phase 1 — 紧急 Bug 修复（4 个）

> 这些 Bug 会导致数据丢失、启动崩溃。先修完再干别的。

---

## Bug 1：ConfigService 自定义目录丢失

```
修复 ConfigService.cs 里的 bug：SetMinecraftDir() 方法在修改 _minecraftDir 后，
把 _configDir 和 _configPath 也迁到了新目录，导致重启后 Load() 在默认位置找不到
config.json，用户的自定义 Minecraft 目录丢失。

config.json 应该永远存在默认位置（.sclminecraft/config/），不要随 minecraft 目录迁移。

只改 ConfigService.cs 的 SetMinecraftDir() 方法，删除迁移 _configDir/_configPath 的代码。
改完跑 dotnet build SCL.sln 确认编译通过。
```

---

## Bug 2：新版 MC 启动参数解析失败

```
修复 LaunchService.cs:140-143 的 bug：只处理了 JsonValueKind.String 类型的
arguments.game 元素，但新版 MC 的 arguments.game 中有嵌套数组（如 ["--demo", "value"]），
这些数组元素被直接跳过，导致部分版本启动参数缺失。

改为用 SelectMany 展开嵌套数组：
- 如果是 Array → 展开每个元素
- 如果是 String → 直接返回

只改 LaunchService.cs 这一个地方。改完跑 dotnet build SCL.sln。
```

---

## Bug 3：下载进度百分比错误

```
修复 DownloadService.cs 的 DownloadParallelAsync 方法：当前用 completed文件数/fileList.Count*100 
作为进度百分比，但每个文件大小不同，这导致进度条跳跃不准确。

改为按已下载字节数/总字节数计算百分比。需要事先获取所有文件的总大小。

只改 DownloadService.cs。改完跑 dotnet build SCL.sln。
```

---

## Bug 4：AuthService refresh_token 空引用崩溃

```
修复 AuthService.cs 的 ExchangeCodeForTokenAsync 方法：直接用 GetProperty("refresh_token")
假设微软一定返回 refresh_token，但某些情况下不返回，导致 NullReferenceException。

改为用 TryGetProperty 安全读取，参考同一个文件里 RefreshMicrosoftTokenAsync 的写法。

只改 AuthService.cs 这一处。改完跑 dotnet build SCL.sln。
```

---

# Phase 2 — 体验补齐（8 个）

> 修完这些，日常使用就不难受了。

---

## Phase 2-1：下载取消按钮

```
在 DownloadPage.axaml 的进度条旁边加一个「取消」按钮。
点击时调用 ViewModel 里的取消逻辑（CancellationTokenSource.Cancel()）。

需要改动 2 个文件：
1. DownloadPageViewModel.cs — 添加 CancelCommand，管理 CancellationTokenSource
2. DownloadPage.axaml — 在进度条区域加取消按钮，绑定 CancelCommand

按钮样式参考 Themes.axaml 里已有的 .accent class。
改完跑 dotnet build SCL.sln。
```

---

## Phase 2-2：SHA1 校验下载文件

```
在 DownloadService.cs 里给所有下载添加 SHA1 校验：下载完成后计算文件 SHA1，
与预期的 SHA1 值比较，不匹配则删除文件并报错。

Mojang 的 version JSON 里每个 library 和 asset 都有 sha1 字段。
校验失败时通过 LogService 记录 Error 级别的日志。

只改 DownloadService.cs。改完跑 dotnet build SCL.sln。
```

---

## Phase 2-3：启动前 Token 过期检测

```
在 HomePageViewModel.cs 的启动逻辑里，启动游戏前先检查 Microsoft 登录 Token 是否过期。
如果过期，自动调用 RefreshMicrosoftTokenAsync() 刷新。
刷新失败则提示用户重新登录，不强行启动。

参考 AuthService.cs 里已有的 RefreshMicrosoftTokenAsync 方法。

只改 HomePageViewModel.cs。改完跑 dotnet build SCL.sln。
```

---

## Phase 2-4：Native 库按平台 Rules 提取

```
修复 LaunchService.cs:192-235 的 ExtractNatives 方法：当前不检查 library 的 rules 字段，
把所有平台（Windows/Linux/macOS）的 native 库都解压了，浪费空间且可能冲突。

Mojang version JSON 里每个 library 有 rules 数组，指定该库适用于哪些操作系统。
只提取匹配当前 OS（Windows）的 native 库。

只改 LaunchService.cs。改完跑 dotnet build SCL.sln。
```

---

## Phase 2-5：窗口坐标越界保护

```
修复 MainWindow.axaml.cs 的窗口状态恢复逻辑：当前直接恢复保存的 X/Y 坐标，
不检查这些坐标是否还在当前屏幕范围内。如果用户换了显示器配置（比如拔掉外接显示器），
窗口可能出现在不可见的位置。

恢复前用 Screen.AllScreens 检查坐标是否至少部分落在某个屏幕内。如果不在，回退到默认位置。

只改 MainWindow.axaml.cs。改完跑 dotnet build SCL.sln。
```

---

## Phase 2-6：ForgeService 改为 DI 注入 DownloadService

```
ForgeService.cs:89 里直接 new DownloadService(_http, _config) 绕过了 DI 容器。
改为构造函数注入 DownloadService，与项目其他 Service 保持一致。

需要改 2 个文件：
1. ForgeService.cs — 构造函数加 DownloadService 参数，删除手动 new
2. App.axaml.cs — 确认 DownloadService 在 ForgeService 之前注册（已经是）

改完跑 dotnet build SCL.sln。
```

---

## Phase 2-7：NeoForgeService 改为 DI 注入 DownloadService

```
NeoForgeService.cs:56 里直接 new DownloadService(_http, _config) 绕过了 DI 容器。
改为构造函数注入 DownloadService，与项目其他 Service 保持一致。

需要改 2 个文件：
1. NeoForgeService.cs — 构造函数加 DownloadService 参数，删除手动 new
2. App.axaml.cs — 确认注册顺序正确

改完跑 dotnet build SCL.sln。
```

---

## Phase 2-8：消除所有静默 catch

```
扫描整个项目的所有 catch 块，把 catch { return ...; } 改为至少记录日志。

静默吞异常会导致 bug 极难排查。每个 catch 里至少要写一行 LogService.Error()。

需要改的文件（按优先级）：
1. ModrinthService.cs — 搜索失败静默返回空列表
2. FabricService.cs — API 调用失败静默返回
3. ForgeService.cs — 安装失败静默
4. NeoForgeService.cs — 同上
5. JavaService.cs — Java 检测失败静默

逐个文件改，每改完一个跑 dotnet build SCL.sln。
```

---

# Phase 3 — 功能增补（6 个）

> 开始对齐 PCL2/HMCL 核心功能。

---

## Phase 3-1：Global Toast 通知系统

```
实现全局 Toast 通知系统。右下角弹出提示，3 秒后自动消失。

需要创建/修改以下文件：
1. SCL.Core/Models/ToastMessage.cs — 新建：Message 文本、Level 级别（Info/Warn/Error/Success）
2. SCL.UI/Services/ToastService.cs — 新建：ObservableCollection<ToastMessage> + Show(message, level) 方法
3. SCL.UI/Views/ToastView.axaml — 新建：右下角层叠的通知卡片 UI
4. App.axaml.cs — 注册 ToastService 为 Singleton
5. MainWindow.axaml — 在窗口底部叠加 ToastView

Toast 样式：圆角卡片，背景色跟随级别（Error=红、Warn=橙、Success=绿、Info=灰），
带淡入淡出动画。3 秒后自动移除。

改完跑 dotnet build SCL.sln。
```

---

## Phase 3-2：主题切换（深色/浅色）

```
实现深色/浅色主题切换。Config 里已有 Theme 字段。

需要改的文件：
1. SettingsPageViewModel.cs — 确认 ToggleTheme 逻辑完整，切换后立即生效
2. SettingsPage.axaml — 加 ToggleSwitch 或两个 RadioButton 来切换主题
3. App.axaml.cs — 启动时读取 Config.Theme 并应用

Avalonia 的 FluentTheme 支持 Dark/Light 两种模式，
用 Application.Current.RequestedThemeVariant 切换。

改完跑 dotnet build SCL.sln。
```

---

## Phase 3-3：多账户管理

```
实现多账户切换，不需要每次切换都重新走 OAuth 登录流程。

需要改动：
1. SCL.Core/Models/AuthModels.cs — PlayerAccount 加字段（如果还没有）
2. SCL.Core/Models/SCLConfig.cs — 加 List<PlayerAccount> SavedAccounts 字段
3. AuthService.cs — 登录成功后自动保存账号到列表；加 SwitchAccount/RemoveAccount 方法
4. HomePageViewModel.cs — 账号下拉选择器，绑定当前活跃账号
5. HomePage.axaml — ComboBox 选账号，旁边加「添加账号」按钮

不要在 HomePage.axaml 里写业务逻辑，全部走 ViewModel。

改完跑 dotnet build SCL.sln。
```

---

## Phase 3-4：CurseForge API 集成

```
集成 CurseForge API，让用户能搜索和下载 CurseForge 上的 Mod（Mod 数量是 Modrinth 的 3 倍）。

需要改动：
1. SCL.Core/Models/CurseForgeModels.cs — 新建：API 响应 DTO
2. SCL.Core/Services/CurseForgeService.cs — 新建：搜索、获取版本、下载
3. DownloadPageViewModel.cs — 在已有 Modrinth 下载旁边加 CurseForge 数据源
4. DownloadPage.axaml — 加 CurseForge 搜索 Tab 或切换按钮

CurseForge API 需要 API Key（免费注册可得），把 Key 存在 Config 里或硬编码。
参考已有的 ModrinthService.cs 的写法。

改完跑 dotnet build SCL.sln。
```

---

## Phase 3-5：整合包导入（.mrpack / Modrinth Modpack）

```
实现 .mrpack 格式整合包的导入和安装。

.mrpack 是一个 zip 文件，内含 modrinth.index.json（描述包含哪些 Mod、MC 版本、loader）。
需要解析这个 JSON，然后：
1. 创建新的 GameInstance（或让用户选）
2. 安装指定的 MC 版本 + loader
3. 逐个下载 JSON 里列出的 Mod
4. 解压 overrides 文件夹到实例目录

需要改动：
1. SCL.Core/Services/ModpackService.cs — 新建：解析 .mrpack、安装流程
2. InstancesPageViewModel.cs — 加「导入整合包」按钮和逻辑
3. InstancesPage.axaml — 加导入按钮

参考 Modrinth 官方文档了解 .mrpack 格式。
改完跑 dotnet build SCL.sln。
```

---

## Phase 3-6：系统托盘 + 关闭到托盘

```
实现系统托盘图标，关闭窗口时最小化到托盘而不是退出。
类似 PCL2：点 X 最小化到托盘，右键托盘图标可以退出。

需要改动：
1. SCL.UI/MainWindow.axaml.cs — 处理 Closing 事件，Hide() 代替 Close()
2. SCL.UI/App.axaml.cs — 创建 TrayIcon，右键菜单含「显示」和「退出」
3. SCL.UI/Assets/ — 准备一个托盘图标 .ico 文件（可以用简单的方块图标）

Avalonia 12 支持 TrayIcon，参考官方文档。
关窗到托盘的逻辑用 Config 里的 CloseToTray 开关控制。

改完跑 dotnet build SCL.sln。
```

---

# Phase 4 — 高级功能（6 个）

> 这时 SCL 已有 PCL2/HMCL 约 70% 的功能。

---

## Phase 4-1：启动器自更新

```
实现启动器自更新检查。启动时检查 GitHub Release 是否有新版本，提示用户下载。

需要改动：
1. SCL.Core/Services/UpdateService.cs — 新建：调 GitHub API 检查最新 Release
2. HomePageViewModel.cs — 启动时检查更新，有新版本则显示提示栏
3. HomePage.axaml — 顶部更新提示条

GitHub Release API: GET /repos/{owner}/{repo}/releases/latest
对比当前版本号（从 Assembly 读取）和在线版本号。

改完跑 dotnet build SCL.sln。
```

---

## Phase 4-2：国际化（i18n）

```
实现多语言支持，至少中文+英文。

需要改动：
1. SCL.Core/Helpers/I18nHelper.cs — 新建：读取资源文件，按 key 取翻译
2. SCL.UI/Assets/Lang/zh-CN.json — 新建：中文字符串
3. SCL.UI/Assets/Lang/en-US.json — 新建：英文字符串
4. 逐步替换 UI 里的硬编码中文字符串为 I18nHelper.Get("key")

先在 SettingsPage 加语言选择，然后逐步替换所有硬编码字符串。
这是一个大工程，建议分批做：先做主页 → 下载页 → 设置页 → 其他。

每改完一个页面跑 dotnet build SCL.sln。
```

---

## Phase 4-3：皮肤预览（2D 头像）

```
在首页显示当前登录玩家的 Minecraft 头像。

需要改动：
1. AuthService.cs 或新 SkinService.cs — 获取玩家皮肤 URL（Mojang API）
2. HomePageViewModel.cs — 加载头像图片
3. HomePage.axaml — 头像 Image 控件

Mojang API: GET https://api.minecraftservices.com/minecraft/profile
返回的 skins 数组里有 url 字段。

改完跑 dotnet build SCL.sln。
```

---

## Phase 4-4：崩溃报告自动解析

```
Minecraft 崩溃时，自动检测 crash-reports 目录，解析最新崩溃报告，
提取关键信息（崩溃原因、涉及 Mod、堆栈摘要），在启动器里用中文展示。

需要改动：
1. SCL.Core/Services/CrashService.cs — 新建：扫描 crash-reports 目录，解析 crash log
2. HomePageViewModel.cs — 启动进程退出后检查是否崩溃
3. HomePage.axaml — 崩溃提示卡片

MC 崩溃报告是纯文本，关键行：
- "Description:" 开头的是崩溃原因
- "---- Minecraft Crash Report ----" 开头的是报告开始
- 堆栈里带 mod 名称的行能定位肇事 Mod

改完跑 dotnet build SCL.sln。
```

---

## Phase 4-5：启动参数模板（GC 调优）

```
在实例设置里提供预设的 JVM 启动参数模板，用户一键套用。

常用模板：
- "默认" — 不加额外参数
- "低配优化" — 减少 GC 停顿，适合 4GB 以下
- "高配优化" — G1GC + 大堆，适合 8GB+
- "服务器优化" — 针对服务端 JAR 的参数

需要改动：
1. SCL.Core/Models/GameInstance.cs — 加 JvmArgs 字段（如果没有）
2. SCL.Core/Models/LaunchPresets.cs — 新建：预设定义
3. InstancesPageViewModel.cs — 预设选择下拉框
4. InstancesPage.axaml — 下拉框 + 自定义参数输入框
5. LaunchService.cs — 合并预设参数和用户自定义参数

改完跑 dotnet build SCL.sln。
```

---

## Phase 4-6：启动器首次使用向导

```
用户首次打开 SCL（检测到没有安装任何版本）时，显示一个向导引导用户完成初始化：
1. 检测/下载 Java
2. 选择 Minecraft 版本
3. 一键安装并启动

需要改动：
1. SCL.UI/Views/SetupWizard.axaml — 新建：向导 UI
2. SCL.UI/ViewModels/SetupWizardViewModel.cs — 新建：向导逻辑
3. MainWindowViewModel.cs — 检测 Config 中是否有已安装版本，决定显示向导还是主页
4. App.axaml — 注册新 ViewModel 和 DataTemplate

向导风格参考 Windows OOBE：单页式，每步一个卡片，简单清晰。

改完跑 dotnet build SCL.sln。
```

---

# Phase 5 — 打磨与发布（可选）

> 做好这些，SCL 就真正能「媲美 PCL2/HMCL」了。

---

## Phase 5-1：Modrinth 搜索结果分页 + 筛选

```
Modrinth 搜索结果加分类筛选（Mod/Resource Pack/Shader/Modpack/Plugin）和分页。

只改 2 个文件：
1. ModrinthService.cs — 已支持 facets 参数，确认分页 offset/limit 逻辑
2. DownloadPage.axaml — 加分类下拉框 + 加载更多按钮
```

---

## Phase 5-2：mcmod.cn 中文社区集成

```
在 Mod 详情里显示 mcmod.cn 的链接（如果该 Mod 有对应页面）。
在搜索时可选从 mcmod.cn 搜索（需要爬虫或 API）。

Modrinth Mod 的 ID 和 mcmod.cn 的 Mod ID 不是同一个，需要做映射表或按名称搜索。
这是一个开放性问题，需要调研 mcmod.cn 是否有 API。
```

---

## Phase 5-3：下载加速（镜像源）

```
添加 BMCLAPI 镜像源支持，国内用户下载 Minecraft 文件更快。

BMCLAPI 是 bangbang93 维护的 Mojang 资源镜像，把下载 URL 里的
launchermeta.mojang.com 和 resources.download.minecraft.com 换成 BMCLAPI 的域名即可。

只改 DownloadService.cs，加一个 UseMirror 开关。
```

---

## Phase 5-4：启动统计

```
记录每次启动的信息：版本、加载器、Mod 数量、启动耗时、是否崩溃。
在首页显示启动次数统计。

需要新建 SCL.Core/Models/LaunchRecord.cs，在 LaunchService 启动成功后写入。
```

---

## Phase 5-5：PCL2 风格的下载进度面板

```
把下载面板做得像 PCL2 那样好看：多文件并行下载时显示每个文件的独立进度条、
当前下载文件名、实时速度、已完成/总数。

重写 DownloadPage.axaml 的下载进度区域。
参考 PCL2 的下载面板布局。
```

---

## Phase 5-6：Exe 打包 + 安装包

```
用 dotnet publish 打包成单文件 exe，加上 Inno Setup 制作 Windows 安装包。
安装包包含：自动检测 .NET 8 运行时（如缺失则提示安装）、桌面快捷方式、卸载程序。

CI/CD 可以用 GitHub Actions 自动发布到 Release。
```

---

# 总结：使用建议

| 阶段 | 任务数 | 预计总 Token | 累计完成度 |
|------|--------|-------------|-----------|
| Phase 1 | 4 bug | ~2,000 | ~45% |
| Phase 2 | 8 优化 | ~6,000 | ~55% |
| Phase 3 | 6 功能 | ~8,000 | ~70% |
| Phase 4 | 6 高级 | ~10,000 | ~85% |
| Phase 5 | 6 打磨 | ~8,000 | ~95% |

**总计约 30 个提示词，预估 ~34,000 token**。

对比：如果一口气说「帮我完善整个项目到 PCL2 级别」，AI 被迫读全部文件 + 输出不精确的长回答，单次可能就消耗 30,000+ token，而且质量很差。

### 小贴士

1. **每个新对话开头说**：「先读 CLAUDE.md 了解项目」— 这约 500 token
2. **提具体文件名**：比如「改 LaunchService.cs:140」而非「修一下启动参数」
3. **要求编译验证**：每个 bug 修完都跑 `dotnet build SCL.sln`
4. **失败就缩小范围**：如果 AI 改错了，把范围缩到「只改第 140-143 行」
5. **不要闲聊**：AI 的「明白了」「好的」也是 token
