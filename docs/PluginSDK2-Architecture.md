# SDK 2.0 架构与开发模型

## 1. 首先理解插件到底是什么

Snap Hutao 的插件是一个由宿主加载到自身进程的 x64 原生 DLL，不是另一个 WinUI Application，也不是宿主通过反射加载的 C# 类库。C++ 与 C# Native AOT（Ahead-of-Time，提前编译为机器代码）都可以生成这种 DLL。宿主只认识一个公共 WinRT ABI（Application Binary Interface，二进制调用约定和接口布局），不认识插件的 C++ 实现类型或 C# CLR 类型。插件和宿主共享 Windows 原生 WinUI 对象、UI 线程和进程权限，但独立 Native AOT 模块不共享托管运行时状态。

```mermaid
flowchart TD
    IDL["HutaoPlugin.idl：核心生命周期契约"] --> MIDL["MIDL 编译器"]
    MIDL --> WM["Contracts.winmd"]
    AUTH["C# 业务接口：contracts/Services"] --> AW["CsWinRT Authoring → Services.winmd"]
    WM --> CPP["C++/WinRT 投影"]
    AW --> CPP
    AW --> CS
    WM --> CS["CsWinRT C# 投影"]
    CS --> SDK["C# SDK facade"]
    CPP --> CP["C++ 插件 Link"]
    SDK --> AP["C# 插件 Native AOT Publish"]
    CP --> DLL["原生 x64 DLL"]
    AP --> DLL
    DLL --> PACK["PluginPack：DLL + 资源 + manifest"]
    PACK --> ZIP[".hutao"]
    ZIP --> HOST["Snap Hutao / PrototypeHost"]
    HOST --> ABI["HutaoPluginCreate → IHutaoPlugin"]
    CS --> HOST
```

上图中的箭头是构建产物或使用关系，不代表宿主在运行时启动 MIDL、NuGet 或其他构建工具。

新增业务 API 采用 **C# First**：C# 接口经 CsWinRT Authoring 生成 Services.winmd，和核心 Contracts.winmd 一起生成投影；插件通过 GetService 访问宿主真实服务。第一项服务是游戏路径定位。详见 [Authoring 架构、开发与联合验收](PluginSDK2-Authoring.md)。核心 IDL 暂不迁移。

## 2. SDK 分发与 Visual Studio 项目模板

C# 插件代码需要编译器认识 `HutaoPlugin`、`PluginContext` 和 `IPluginContext` 等类型。我们将现成的 C# 投影和开发辅助代码作为 NuGet 包分发，插件作者用 PackageReference 引用即可，不需要编译或引用 Snap Hutao 主程序。Native AOT 发布会将插件所使用的托管代码编译进插件自身的原生 DLL；安装和运行 .hutao 时不需要 NuGet 客户端、SDK nupkg、宿主源码或额外加载一个 SDK 托管 DLL。NuGet 只是分发和依赖解析手段，不是插件运行时，也不提供热重载。

| 组件 | 实际内容 | 谁使用 |
|---|---|---|
| Snap.Hutao.Plugin.Projection.nupkg | 由 CsWinRT 生成的接口投影与 PluginAbi 封送辅助代码 | C# SDK；宿主源码通过同一投影项目获取等价代码 |
| Snap.Hutao.Plugin.SDK.nupkg | C# SDK 和投影依赖、`tools/VisualStudio/` 项目模板、`tools/native/` 原生契约与头文件 | C# 项目引用此包；C# 和 C++ 作者都可从该包获取 Visual Studio 模板 |
| native/include + native/metadata | HutaoPlugin.hpp、C ABI 头文件、WinMD、IDL | C++ 插件作者；C++ 不依赖上述两个 C# 包 |
| PluginPack.exe | ZIP 生成、文件哈希、manifest 和 PE 验证 | 两种语言开发者 |
| PrototypeHost.exe | 运行、显示、调试真实插件 DLL | 两种语言开发者，可选 |
| .hutao | 原生 DLL 和插件资源、manifest | 最终用户 |

SDK facade（外观封装层）不改变 WinRT ABI。例如 C# 的 `Context.Settings.Register("Counter", 0, "Counter")` 会调用公共 `IPluginSettings.RegisterInt32`，后者真正由宿主实现；不是 NuGet 包自己保存宿主设置。`PluginExport.Create<T>` 将作者的普通 C# 类包装成实现 IHutaoPlugin 的 WinRT 对象。C++ 作者可直接实现 IHutaoPlugin，不需要 C# facade。

三种开发方式：仓库内示例使用 ProjectReference；仓库外推荐本地或公开 NuGet feed；也可以手工引用两个投影/SDK 托管 DLL 并管理所有匹配依赖和 AOT 分析器，但不作为推荐路线。保留两个可打包项目是有价值的，公开发布到 NuGet.org 却不是完成 ABI 或安装插件的前置条件。现有 Build-Sdk.ps1 仅生成本地分发，未公开发布、未完成仓库外验收。v1 的同名 NuGet 1.0.0 是 build-only 包，主要通过 MSBuild targets 自动打包，不能混用。

### 从 Visual Studio 创建插件项目

用 `Build-Sdk.ps1` 生成分发后，在 `nuget/` 下打开 `Snap.Hutao.Plugin.SDK.<版本>.nupkg`。其 `tools/VisualStudio/` 目录包含三份项目模板 ZIP：

| 模板 ZIP | 建出的项目 |
|---|---|
| `Snap.Hutao.Plugin.CSharp.zip` | C# Native AOT，引用对应版本的 SDK NuGet，使用编译型 XAML 和同名组件 PRI |
| `Snap.Hutao.Plugin.Cpp.zip` | 传统 C++/WinRT，通过 `#include` 使用生成的头文件 |
| `Snap.Hutao.Plugin.CppModules.zip` | C++/WinRT 3.0 命名模块，通过 `import` 使用生成的模块 |

将所需 ZIP 原样复制到 Visual Studio 的用户项目模板目录，重启后在「创建新项目」中搜索 **Snap Hutao Plugin**。此流程无需安装 VSIX（Visual Studio 扩展）。两份 C++ 模板使用同一套 WinMD 接口契约，生成的项目按 `CppWinRTBuildModule` 选择投影方式。完整的构建、导入和打包步骤见 [从 SDK 创建第一个插件](PluginSDK2-GettingStarted.md)。

## 3. 运行时调用链

```mermaid
sequenceDiagram
    participant U as 用户
    participant H as 宿主
    participant D as 原生插件 DLL
    participant A as 宿主 IPluginContext
    U->>H: 安装/启用 .hutao，确认 SHA256
    H->>H: Verify / ExtractApproved
    H->>D: LoadLibraryExW + GetExport
    H->>D: HutaoPluginCreate(1, result)
    D-->>H: IInspectable（一个拥有的引用）
    H->>D: QueryInterface(IHutaoPlugin)
    H->>D: OnLoad(context)
    D->>A: Register setting / Log
    H->>D: OnInstall（首次）
    H->>D: OnEnable
    D->>A: RegisterView / RegisterNavigationItem / RegisterCommand
    H->>H: 校验贡献并提交 Active
    U->>H: 点击插件导航
    H->>D: IPluginViewFactory.CreateView
    D-->>H: IPluginView.Element
    H->>H: PluginHostPage.ContentControl 承载
    U->>H: 禁用或卸载
    H->>D: OnClosing / OnDisable（卸载时 OnUninstall）
    H->>H: 撤销贡献；DLL 保持进程驻留
```

- IInspectable 是 WinRT 对象基础接口；QueryInterface 根据 IID（接口 GUID）取得所需接口，而不是使用运行时反射。HRESULT 是跨 ABI 的结果码；失败由语言投影变成异常。C# 的 CCW（COM Callable Wrapper）和 RCW（Runtime Callable Wrapper）分别负责将托管实现暴露给 COM、将原生对象投影到托管侧。对象引用按 ABI 约定 AddRef/Release；不要直接跨边界传 CLR 对象地址或 C++ 实现指针。
- IPluginContext、Settings、Contributions 等由宿主创建，插件通过接口调用宿主真实服务。宿主使用自身的导航、通知和设置系统，不把内部 IServiceProvider 暴露给第三方。
- UI STA 是 Single-Threaded Apartment（单线程 COM 单元），控件操作与生命周期在宿主 UI 线程完成。后台工作通过捕获的 IPluginDispatcher 回到 UI。两个 .NET 运行时的 SynchronizationContext.Current 不共享，即使它们在同一个 OS 线程。
- 禁用不是卸载 DLL。Native AOT DLL 不能安全 FreeLibrary；统一驻留策略也适用于 C++，避免仍存在的 COM vtable、回调、XAML 类型和对象引用指向已解除映射的代码。重新编译 DLL 必须重启宿主。

## 4. 源码职责与依赖方向

路径相对于 src/：

| 路径 | 职责 |
|---|---|
| Snap.Hutao.Plugin.SDK/contracts | 核心 HutaoPlugin.idl、HutaoPluginAbi.h |
| Snap.Hutao.Plugin.SDK/contracts/Services | C# Authoring 业务契约，生成 Services.winmd |
| Snap.Hutao.Plugin.SDK/libraries/Snap.Hutao.Plugin.Projection | GenerateHutaoContracts → CsWinRTGenerateProjection；PluginAbi |
| Snap.Hutao.Plugin.SDK/libraries/Snap.Hutao.Plugin.SDK | C# facade 与 adapter；不引用宿主 |
| Snap.Hutao.Plugin.SDK/libraries/Snap.Hutao.Plugin.SDK.Native | C++ 入口辅助头文件 |
| Snap.Hutao.Plugin.SDK/libraries/Snap.Hutao.Plugin.Packaging | 独立包校验库；不加载 DLL |
| Snap.Hutao.Plugin.SDK/tools/PluginPack | 使用 Packaging 的命令行程序 |
| Snap.Hutao.Plugin.SDK/tests/PrototypeHost | 标准 WinUI App.xaml、MainWindow、MainPage；链接正式核心宿主源码 |
| Snap.Hutao.Remastered/Snap.Hutao.Remastered/Service/Plugin | 正式宿主：NativePluginLoader、PluginResidency、PluginSession、PluginHostContext、PluginPriResources、SettingStore、PluginService、PluginPackageStore |
| Snap.Hutao.Remastered/Snap.Hutao.Remastered/UI/Xaml/View/Page | PluginPage、PluginSettingPage、PluginHostPage；管理、编辑设置、承载视图 |

PrototypeHost 复用加载器、驻留、会话、context 和设置存储的源码，但并不运行正式 PluginService 的安装/更新事务或主程序导航逻辑。它是独立调试和 ABI 回归工具，不是生产宿主的替代品。项目模板在 templates/CSharpPlugin 与 templates/CppPlugin；samples/CSharpAot、samples/CppCore、samples/CppCompiled 是独立回归示例而不是第三方插件的必需依赖。

## 5. 我应该怎样开发？

[能力清单与动手教程](PluginSDK2-Cookbook.md) 按需求列出 SDK 能力和清单配置，并提供从现有 C# / C++ 模板开始的代码。内部主程序调用的边界和新增服务流程见 [宿主服务与 Authoring](PluginSDK2-Authoring.md)。

日常在 VS Build / Publish（C# NativeAot profile），然后运行 Pack-Samples.ps1（仓库样例）或 Pack-Plugin.ps1（外部模板）生成 .hutao。MIDL 生成由项目自动执行。Build-Sdk.ps1 仅供 SDK 发行者，Test-Packaging.ps1 仅供维护者回归，不要求插件开发者运行。

SDK 源码根目录按职责分为 contracts（IDL/ABI）、libraries（可复用库）、samples（独立可运行示例）、templates（外部项目起点）、tools（命令行工具）、tests（测试宿主）和 build（构建脚本）。CppCore 与 CppCompiled 是不同 DLL；不再由 ID 选择是否加载 XBF。

原有游戏附加库通过已批准包的 gameLibraries 声明进入主程序已有 Island 启动服务，而不是通过插件 ABI 暴露进程操作。完整旧版代码对照见 [迁移](PluginSDK2-Migration.md)，XAML 资源边界及完整例子见 [XAML](PluginSDK2-Xaml.md)。

| 我需要做什么 | 实际操作 |
|---|---|
| 写 C# 插件 | 使用 C# Native AOT 项目模板，配置 SDK NuGet 源，发布 x64 原生 DLL |
| 写 C++ 插件 | 使用头文件或模块项目模板，指向 SDK 的 WinMD 和原生头文件，构建 x64 DLL |
| 创建 UI | 用代码创建控件，或将编译型 XAML 的 XBF 嵌入同名组件 PRI。C# 从模板自带的页面开始 |
| 测试插件 | 准备 staging → PluginPack pack → PrototypeHost Inspect and load → 选择视图/命令 |
| 修改插件代码 | 关闭测试宿主，重新构建、打包、启动；Disable and re-enable 只测试生命周期 |
| 发布给用户 | 分发 .hutao；用户在正式插件管理页检查来源和哈希，确认后启用 |
| 扩展宿主 API | 先设计并审核 ABI/IID、capability、线程、所有权、版本和测试，不直接引用内部业务类型 |

C++ 编译期 Page 使用组件 DLL + 内嵌 PRI；PrototypeHost 的初始化、Click 与异步 ABI 已有用户实测成功报告。主程序已接入相同 PluginPriResources，启用/启动/更新不再拒绝 compiled；主程序 Native AOT 打包已通过 Windows CI，普通版和 AOT 版中插件运行仍需验收。主程序保留 XAML 编译器自动发现控件库 provider，App 显式实现 IXamlMetadataProvider，在生成的 provider 后查询插件 provider。C# 模板和样例使用编译型 XAML，通过同名组件 PRI 和元数据提供程序加载。现有 V2 loose 包继续沿用既有 ABI。完整开发命令见 [开发者上手](PluginSDK2-GettingStarted.md)，接口见 [API](PluginSDK2-API.md)，包规范见 [Packages](PluginSDK2-Packages.md)，历史技术问题见 [Engineering Notes](PluginSDK2-EngineeringNotes.md)，验证证据见 [Testing](PluginSDK2-Testing.md)。
