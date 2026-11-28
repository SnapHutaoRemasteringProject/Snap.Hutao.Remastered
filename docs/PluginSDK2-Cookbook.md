# Plugin SDK 2.0 能力清单与动手教程

先用 [开发者上手](PluginSDK2-GettingStarted.md) 从 Visual Studio 的「创建新项目」生成插件，运行一次原始示例。然后用本页把示例扩展为一个有页面、有设置、能执行宿主指令的插件。迁移已有项目时，可先对照 [1.0 → 2.0 迁移指南](PluginSDK2-Migration.md)。

## 1. 插件可以做什么

插件是宿主进程内的 x64 原生 DLL。无论宿主是普通 .NET 版还是 Native AOT 版，插件都通过同一 WinRT ABI（Windows Runtime 二进制调用约定）进入宿主。C# 用 SDK 封装，C++ 用 WinMD（Windows 元数据）生成的 C++/WinRT 类型；二者取得的是同一套接口。Native AOT 把插件使用的托管代码提前编译成机器代码。业务逻辑可以用普通 C# 或 C++ 编写，只有跨宿主边界的数据和调用需要遵循 WinRT 契约。

| 需求 | manifest 能力 | C# 入口 | C++/WinRT 入口 |
|---|---|---|---|
| 取得插件标识、版本、目录、接口版本 | 无 | `Context.PluginId/PluginName/PluginVersion/PackageDirectory/DataDirectory/ApiMinor` | `IPluginContext` 同名方法及 `AbiMajor()` |
| 写宿主日志 | 无 | `Context.Log` | `context.Log` |
| 显示宿主通知 | `notifications` | `Context.Notify` | `context.Notifications().Show` |
| 弹出消息对话框并等待选择 | `dialogs` | `Context.ShowMessageAsync` | `context.Dialogs().ShowMessageAsync` |
| 注册、读写、重置设置，监听变更 | `settings` | `Context.Settings.Register` → `PluginSetting<T>` | `context.Settings()` → `RegisterInt32/Boolean/String` 等 |
| 在插件管理页提供可执行命令 | `commands` | `Context.RegisterCommand` | `context.Contributions().RegisterCommand` + `IPluginCommand` |
| 在胡桃主菜单加导航和插件页面 | `navigation` | `RegisterView` + `RegisterNavigationItem` | `IPluginContributions` + `IPluginViewFactory` / `IPluginView` |
| 运行时读取或解析松散 XAML | `xaml`，同时使用 `ui.mode: loose` | `Context.LoadXaml / ParseXaml` | `context.Ui().LoadXaml / ParseXaml` |
| 从后台任务调度到 UI | 无 | UI 上 `CaptureDispatcher()`，后台 `dispatcher.InvokeAsync` | UI 上取得 `context.Dispatcher()`，后台 `InvokeAsync(IPluginAction)` |
| 让胡桃定位游戏路径 | `game-path` | `Context.GamePath` → `LocateAsync` | `GetService(guid_of<IHutaoGamePathService>())` → `try_as` → `LocateAsync` |
| 声明旧 Island 启动扩展所使用的游戏附加库 | `game-libraries` 与 `gameLibraries` 字段 | 包声明，由宿主处理 | 同左 |

`capabilities` 是插件声明要使用的胡桃服务，宿主还会检查调用线程和会话状态。原生 DLL 与胡桃处于同一进程，因此只应安装信任的包。插件自己的持久化文件使用 `DataDirectory`，随包部署的素材从 `PackageDirectory` 读取。后者是宿主校验后解压的工作区，可能随进程重建。设置通过 SDK 保存，宿主对每个设置提供独立存储和管理页。

目前公开的胡桃业务服务是游戏路径定位。账号、主窗口、内部依赖注入容器、数据库和任意游戏启动参数没有对应的 SDK 服务。普通网络、文件计算等插件自有逻辑可使用与目标运行时兼容的库；C# 依赖需要能通过 Native AOT 发布，尤其要检查动态代码生成及裁剪警告。[宿主服务与 Authoring](PluginSDK2-Authoring.md)

## 2. C# 实战：计数器、导航、设置、对话框与宿主服务

### 第一步：从模板建立可运行的基线

选 **Snap Hutao Plugin (C# Native AOT)**。本例保留模板的 `PluginPage.xaml`、`PluginPage.xaml.cs` 和 `XamlExports.cs`。前两者定义页面和按钮，第三个导出 WinUI 编译生成的元数据提供程序。保留 `ui.mode: compiled` 和模板已经设置好的 `ui.metadataProvider`。后者必须与生成类型全名一致，改命名空间时参照 [XAML 教程](PluginSDK2-Xaml.md)。

打开 `manifest.template.json`，把 `capabilities` 数组改为：

```json
"capabilities": ["navigation", "notifications", "settings", "commands", "dialogs", "game-path"]
```

这是 manifest 中的字段片段。保留模板的其他字段；先使用模板已有的 DLL 文件名和入口路径。确认能发布后，为正式发行设置自己稳定且唯一的 `id`。同一个插件以后升级时保留该 ID。

### 第二步：替换模板中继承 HutaoPlugin 的类

在 `Plugin.cs` 中保留 `using`、命名空间和 `Exports`。只替换继承 `HutaoPlugin` 的类，类名须与 `PluginExport.Create<T>` 的 `T` 一致，当前模板是 `MyPlugin`。若项目禁用了 ImplicitUsings，显式加上 `using System;`。

```csharp
public sealed class MyPlugin : HutaoPlugin
{
    private PluginSetting<int> counter = null!;

    public override void OnLoad(PluginContext context)
    {
        counter = context.Settings.Register("Counter", 0, "按钮点击计数");
        context.Log(NotificationKind.Information, $"Loaded {context.PluginId}");
    }

    public override void OnEnable()
    {
        Context.RegisterView("counter", CreateCounterView);
        Context.RegisterNavigationItem("counter-menu", "计数器", "\uE74C", "counter");
        Context.RegisterCommand("reset-counter", "重置计数", async () =>
        {
            DialogResult result = await Context.ShowMessageAsync("计数器", "要将计数恢复到默认值吗？", "重置", "取消");
            if (result == DialogResult.Primary)
            {
                await counter.ResetAsync();
                Context.Notify(NotificationKind.Success, "计数已重置");
            }
        });
        Context.RegisterCommand("locate-game", "定位游戏路径", async () =>
        {
            var service = Context.GamePath;
            if (service is null)
            {
                Context.Notify(NotificationKind.Warning, "当前宿主未提供游戏路径服务");
                return;
            }

            string path = await service.LocateAsync();
            Context.Notify(NotificationKind.Information, path.Length == 0 ? "未定位到游戏" : path);
        });
    }

    private PluginView CreateCounterView()
    {
        PluginPage page = new();
        void Refresh() => page.ActionButton.Content = $"点击次数：{counter.Value}";
        Refresh();
        IDisposable subscription = counter.Subscribe(Refresh);
        page.ActionButton.Click += Click;
        return new(page, () =>
        {
            page.ActionButton.Click -= Click;
            subscription.Dispose();
        });

        async void Click(object sender, RoutedEventArgs args)
        {
            page.ActionButton.IsEnabled = false;
            try
            {
                await Context.RunOnUiAsync(async () =>
                {
                    await counter.SetValueAsync(checked(counter.Value + 1));
                });
            }
            catch (Exception error)
            {
                // 会话关闭也可能让写入失败。这里避免异步 UI 事件把异常抛给宿主。
                System.Diagnostics.Debug.WriteLine(error);
            }
            finally
            {
                page.ActionButton.IsEnabled = true;
            }
        }
    }
}
```

- `OnLoad` 注册键、类型和默认值。已有同名同类型设置会作为当前值加载。设置管理页会读取这些注册项。修改设置后要 await 写盘，订阅回调在成功持久化并更新缓存后刷新文本。
- `OnEnable` 提交的 `counter-menu` 是菜单 ID，其最后一个参数 `counter` 指向页面工厂。命令同样在这里登记，但执行发生在插件启用之后；对话框和游戏路径查询需要这个时机。
- 每次打开页面都会调用工厂，创建独立控件树。返回 `PluginView` 时提供关闭回调，将页面事件和设置订阅与页面一起释放。宿主禁用插件时会撤销 SDK 跟踪的注册。
- 对话框用结果区分确认与取消，只有 `Primary` 时重置。游戏路径服务可能不可用（`null`)，有服务但查不到路径是空字符串。定位会走胡桃已有逻辑，并可能同步主程序的路径配置。
- 普通 WinUI 事件在 UI 线程上进入，`RunOnUiAsync` 会为插件自己建立同步上下文，保证异步继续时可以使用 UI 服务。它不负责从后台线程切换到 UI。

### 第三步：发布、打包、验证行为

从 VS 发布配置选择 `NativeAot`，或在模板项目目录执行下列命令，将 `MyPlugin.csproj` 换成自己生成的项目文件名：

```powershell
dotnet publish .\MyPlugin.csproj -c Release -p:Platform=x64 -p:PublishProfile=NativeAot -r win-x64
pwsh -File .\Pack-Plugin.ps1 -SdkDirectory C:\HutaoSdk
```

先确认 `publish/` 里有同名 DLL 和 PRI（包资源索引），再安装 `artifacts/` 下的 `.hutao`。启用后打开计数器导航，点击按钮，在插件设置页检查 `Counter`，再执行「重置计数」分别试取消和确认。关闭并重新打开页面，确认新页面读到持久化值。最后禁用，确认菜单消失，重新启用后重复操作。PrototypeHost 可在选择器测试命令、页面和模拟的游戏路径，正式胡桃才会定位真实游戏。

## 3. C++ 实战：把命令和设置加进两个 C++ 模板

先由 VS 的 **C++/WinRT Headers** 或 **C++/WinRT 3.0 Modules** 项目模板生成项目，保持 `ui.mode: programmatic`、`navigation` 和 `notifications`。将 `HutaoNativeSdkRoot` 指向包含 `include/` 和 `metadata/` 的 SDK 目录，先构建原始按钮。两份模板的入口和以下代码相同，头文件版用 `#include`，模块版用 `import`。两者都可以用 `implements` 将同一个 C++ 对象公开为多个 WinRT 接口。

在 manifest 多加 `settings` 和 `commands`。在模板的 `MyPlugin.cpp` 保留 include/import、`MyView` 和文件底部的 `HutaoPluginCreate`，用下列代码替换 `MyPlugin` 结构：

```cpp
struct MyPlugin : implements<MyPlugin, IHutaoPlugin, IPluginViewFactory, IPluginCommand>
{
    IPluginContext context{ nullptr };
    IPluginRegistration view{ nullptr };
    IPluginRegistration navigation{ nullptr };
    IPluginRegistration command{ nullptr };

    void OnLoad(IPluginContext const& value)
    {
        context = value;
        context.Settings().RegisterInt32(L"Counter", 0, L"Command runs");
        context.Log(NotificationKind::Information, L"Loaded");
    }

    void OnInstall() {}

    void OnEnable()
    {
        auto self = get_strong();
        auto contributions = context.Contributions();
        view = contributions.RegisterView(L"main", self.as<IPluginViewFactory>());
        navigation = contributions.RegisterNavigationItem(L"main", L"My Native Plugin", L"\uE74C", L"main");
        command = contributions.RegisterCommand(L"increment", L"Increment counter", self.as<IPluginCommand>());
    }

    void OnDisable()
    {
        if (command) command.Revoke();
        if (navigation) navigation.Revoke();
        if (view) view.Revoke();
        command = nullptr;
        navigation = nullptr;
        view = nullptr;
    }

    void OnUninstall() {}

    IPluginView CreateView(hstring const& id)
    {
        if (id != L"main") throw hresult_invalid_argument();
        return make<MyView>(context);
    }

    IAsyncAction ExecuteAsync(hstring id)
    {
        if (id != L"increment") throw hresult_invalid_argument();
        auto self = get_strong();
        auto settings = self->context.Settings();
        int32_t count = settings.GetInt32(L"Counter");
        co_await settings.SetInt32Async(L"Counter", count + (count < INT32_MAX ? 1 : 0));
        self->context.Notifications().Show(NotificationKind::Success, L"Counter saved");
    }
};
```

在 `MyPlugin.cpp` 的 Windows/SDK 头文件区域加上 `#include <cstdint>`，确保 `int32_t` 和 `INT32_MAX` 可用，模块版也将该 include 放在第一个 `import` 之前。上面的命令在达到整数最大值后保持原值。 `self` 在协程挂起期间保持插件实例有效；`id` 按值进入协程，使它的有效期独立于调用方。注册令牌由 C++ 作者保存在字段并撤销，`MyView::OnClosing` 解绑按钮事件。执行命令后在管理页检查计数变化。若要加弹窗、后台线程回调或游戏路径服务，参考 [CppCore 的完整实现](../src/Snap.Hutao.Plugin.SDK/samples/CppCore/TestPlugin.cpp) 和 [C++/WinRT 接口参考](PluginSDK2-API.md)。

```powershell
pwsh -File .\Pack-Plugin.ps1 -SdkDirectory C:\HutaoSdk -Configuration Release
```

先执行 **Release | x64** 生成 DLL，再运行打包脚本。在需要 XAML 页面时，两个 C++ VS 模板都从程序式控件开始；编译型 XAML 的工程配置、IDL 和 PRI 参考 [CppCompiled 样例](../src/Snap.Hutao.Plugin.SDK/samples/CppCompiled) 与 [XAML 指南](PluginSDK2-Xaml.md)。

## 4. 按需添加其他能力

| 想实现 | 做法与验证 |
|---|---|
| 只运行命令或记录日志 | 使用 `ui.mode: none`，移除页面和导航的声明与注册。C# 可沿用编译型模板的构建配置，打包时仍提供模板脚本要求的同名 PRI；若要做精简版，单独按 [包格式](PluginSDK2-Packages.md) staging。|
| 监听设置和保存表单 | 用注册好的设置，通过 `Subscribe` 刷新 UI。布尔开关和文本可注册为 `bool` / `string`。复杂对象保存到自己的数据目录，草稿编辑与持久化分开。参见 [C# 样例](../src/Snap.Hutao.Plugin.SDK/samples/CSharpAot/TestPlugin.cs)。|
| 加更多页面或使用数据绑定 | 一个页面 ID 对应一个工厂，按需注册多个导航项。新项目优先考虑编译型页面或程序式 UI。需要 `{Binding}` 时为 C# 模型生成绑定属性元数据，并在页面关闭时释放订阅。参见 [XAML 指南](PluginSDK2-Xaml.md)。|
| 读取文件、联网或后台计算 | 在 UI 线程获取目录和 dispatcher，把普通数据交给 worker，结果通过已捕获的 dispatcher 回 UI。在页面关闭或插件禁用时取消自己启动的长期工作。参见 [后台工作代码](PluginSDK2-API.md#后台工作和-ui-线程)。|
| 在安装时迁移私有文件 | 在 `OnInstall` 检查旧数据并只执行尚未完成的步骤，允许多次运行仍得到同样结果。用 `DataDirectory` 保存，启用后才修改 SDK 设置值。|
| 迁移旧游戏附加库 | 查阅 [包格式中的游戏附加库](PluginSDK2-Packages.md#21-游戏附加库的声明v1-inject-迁移)。宿主只在已有 Island 新游戏启动流程处理该声明；PrototypeHost 用于插件 API 测试。|

## 5. 调试时先定位哪一层出错

| 现象 | 优先核对 |
|---|---|
| 包无法安装或提示旧版 SDK | 检查 `schemaVersion`、`runtime.entry` 和 DLL 类型。C# 用 Native AOT Publish 输出；`PluginPack verify` 检查当前包内容。 |
| 启用时报能力未授予 | 清单必须包含实际调用对应的 capability。重新打包并安装后再测试，修改模板 JSON 不会更新已安装包。 |
| 有菜单但页面加载失败 | 核对 `viewId`、UI 模式、编译模式的元数据类型名及同名 PRI。页面工厂会在打开页面时才执行。 |
| 找不到 `HutaoPluginCreate` 或 `DllGetActivationFactory` | 用 `dumpbin /exports` 检查实际装入的 DLL。后者用于编译型页面；C# 项目以模板的 publish 目录为准。 |
| `0x8001010E` 或 “Expected UI STA” | 检查哪一段把宿主对象跨到了 worker。使用事先捕获的 dispatcher，UI 事件中用 `RunOnUiAsync` 保持后续 await 的线程上下文。 |
| 重打包后宿主仍在用旧代码 | 关闭整个宿主进程再测试。逻辑禁用会撤销界面贡献，DLL 在进程结束前保持驻留。 |

把「编译通过」「包验证通过」「实际宿主中能安装、打开、调用和清理」分开记录。检查普通版和 AOT 版宿主的结果，尤其是 XAML 绑定、跨线程回调与关闭流程。[开发验收和故障排查](PluginSDK2-Testing.md)
