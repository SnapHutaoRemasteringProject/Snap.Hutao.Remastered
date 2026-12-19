# CLAUDE.md — Snap Hutao Remastered

> **This file is a contract, not a wish list.** Every statement below was checked against the
> file named beside it. Where reality does not yet match what we want, the gap is recorded in
> [Known drift & TODO](#8-known-drift--todo) with the relevant `CODE_REVIEW.md` ID — it is
> **not** written up here as if it were already true.
>
> **Rule zero:** when this document and the code disagree, the code is the fact and this
> document is the bug. Fix this file in the same PR that changes the fact (`CODE_REVIEW.md#ENG-10`).
>
> Last audited: 2026-10-11 against `dev` @ `ca60671c4` (see [`CODE_REVIEW.md`](CODE_REVIEW.md) §14).

## 1. Project Overview

- **What it is** — Snap Hutao (胡桃工具箱): a C# WinUI 3 desktop application that enhances the
  Genshin Impact experience on Windows without modifying the game client. This repository is the
  **remastered** fork of DGP Studio's upstream (`SnapHutaoRemasteringProject/Snap.Hutao.Remastered`).
- **Runtime** — **.NET 11**. There is deliberately **no `global.json`**: the build uses whatever
  .NET 11 SDK is installed (any `11.x` feature band and patch), so a contributor is never forced
  onto one particular SDK build. CI follows the same policy and installs only the major version
  (`actions/setup-dotnet@v6`, `dotnet-version: 11` in all four workflows that build). **Do not
  reintroduce `global.json` to pin the SDK** — a pin fails the build on machines that carry a
  different feature band, while the `net11.0*` target frameworks already express the only hard
  requirement (an 11.x SDK).
- **Target frameworks** — main app
  [`net11.0-windows10.0.26100.0`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Snap.Hutao.Remastered.csproj)
  (`x64` only, WinUI 3, `SelfContained`), test project
  [`net11.0`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered.Test/Snap.Hutao.Remastered.Test.csproj).
- **Declared OS floor** — both manifests declare
  `<TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.22621.0" />`
  ([`Package.appxmanifest`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Package.appxmanifest),
  [`Package.development.appxmanifest`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Package.development.appxmanifest)).
  The public *support statement* (Windows 11 22H2+, Windows 10 22H2 with the Jan-2025 update) is
  policy, not enforced by the manifest — see TODO #5.
- **Packaging** — MSIX (`Package.appxmanifest` for Release, `Package.development.appxmanifest` for
  Debug; single-project MSIX tooling). The app also runs **unpackaged**, detected at runtime
  (`App.xaml.cs`: `TryRegisterUnpackagedNotification`, `TryDetectUnpackagedActivation`). Any
  packaging-dependent code must handle both modes.
- **Language** — C#, `LangVersion=preview`, `Nullable=enable`, `AllowUnsafeBlocks=true`,
  `ImplicitUsings=disable` (all shared imports live in
  [`GlobalUsing.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/GlobalUsing.cs)).
- **Architecture** — MVVM (CommunityToolkit.Mvvm 8.4.2 + this repo's own source generator).
- **License** — MIT (`LICENSE`; every upstream file keeps the DGP Studio header).

## 2. Build & Run

```bash
# Restore (solution: WinUI app, unit tests and two AOT generation projects)
dotnet restore src/Snap.Hutao.Remastered/Snap.Hutao.Remastered.slnx

# Build Debug (x64 is the only declared platform)
dotnet build src/Snap.Hutao.Remastered/Snap.Hutao.Remastered.slnx -c Debug

# Test (see the caveat below — the test project does NOT reference the app)
dotnet test src/Snap.Hutao.Remastered/Snap.Hutao.Remastered.slnx

# Single test
dotnet test src/Snap.Hutao.Remastered/Snap.Hutao.Remastered.slnx --filter "FullyQualifiedName~YourTest"
```

- **Run / debug** — open
  [`Snap.Hutao.Remastered.slnx`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered.slnx) in Visual
  Studio (with the **Single-project MSIX Packaging Tools** extension listed in
  [`src/Snap.Hutao.Remastered/.vsconfig`](src/Snap.Hutao.Remastered/.vsconfig)), set the app project
  as startup, select `x64`, `F5`. The Debug build deploys
  `Package.development.appxmanifest`; the built exe is also directly runnable (unpackaged) at
  `src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/bin/x64/Debug/net11.0-windows10.0.26100.0/win-x64/Snap.Hutao.Remastered.exe`.
- **AOT branch scope** — Plugin SDK 2.0 supports in-process native DLLs authored in C++/WinRT
  or C# Native AOT. The [developer SDK](src/Snap.Hutao.Plugin.SDK) includes the WinRT contracts,
  samples, and Visual Studio templates. The runtime C# scripting window and developer test
  command were removed at the user's request.
- **Packaging runtime** — Cake publishes Native AOT by default for Alpha, Canary, Publish
  and SignPath. Public filenames and update paths use the channel name. Use
  `--publishAot=false` for an explicit local R2R build. Native AOT packages retain
  `App.xbf` and are verified by `scripts/Test-PackageRuntime.ps1`. **Inner-loop builds are
  IL-only**: `PublishReadyToRun` defaults to `false` in the csproj, so `dotnet build`,
  F5/MSIX deploy and the MSIX packaging optimization path do not run crossgen. Every Cake
  publish path passes `/p:PublishReadyToRun=true` explicitly (or `false` for Native AOT);
  pass the same property to a local build when `bin` must contain R2R images.
- **Release distribution** — Publish keeps the established Windows package Name and a
  matching signing Publisher. Publish and Alpha publish one App Installer feed per channel
  to R2. Canary builds CI artifacts. Publish also produces the signed legacy Setup EXE,
  optional image-cache Setup and standalone MSIX. See [release distribution](https://snaphutaorp.org/en/development/maintainers/appinstaller-release)
  for update and retention rules.
  Private runtime packages explicitly set `Publish=true`: the SDK excludes `PrivateAssets=all`
  references from publish by default. Publishing also validates the Native, HPatch, Yae and
  deployment payloads before either Cake packager can consume the output.
  See [deployment details and debugger limits](https://snaphutaorp.org/en/development/maintainers/aot-readiness). Do not add AnyCPU mappings,
  force Debug optimization, or mistake a stale `obj/R2R` file for the actual deployed image.
- **Build quirks (do not "clean up" blindly)**
  - The app project carries a `UsePatchedXamlCompiler` target (in
    [`Build/PatchedXamlCompiler.targets`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Build/PatchedXamlCompiler.targets),
    imported by the csproj) that byte-patches `XamlCompiler.exe` on `dotnet build` (MSBuild Core) to
    work around [`microsoft/microsoft-ui-xaml#11157`](https://github.com/microsoft/microsoft-ui-xaml/issues/11157)
    — without it, CLI builds die with `WMC9999: Could not find any resources...` while Visual
    Studio builds succeed. Keep the explanation comment in that file if you touch it.
  - AOT-only MSBuild patches live in
    [`Build/AotPublish.targets`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Build/AotPublish.targets)
    (`MarkupCompilePass1DependsOn` ordering fix and the `Deployment.exe` publish payload), gated on
    `PublishAot`; explicit managed R2R builds use the regular build path.
  - Unpackaged validation can set the child process environment variable `SNAP_HUTAO_PROFILE_ROOT`
    to an absolute directory. Settings, diagnostics, data/cache and the private instance/IPC namespace
    use that profile, and it does not replace the normal URI handler. Use
    `scripts/Test-NativePublish.ps1` to verify the native payload and launch it with a fresh profile.
  - A `DeleteLibsAfterBuild` target removes stray `*.lib` from the output; a
    `CopyContentForUnpackaged` target copies `Resource/` and `Assets/` next to the exe for the
    unpackaged mode.
- **Test caveat (important)** — the test project has **no `ProjectReference` to the app**
  (`CODE_REVIEW.md#BUG-02`). It compiles an explicit set of production files through
  `<Compile Include="..\Snap.Hutao.Remastered\...">` links and holds regression tests across
  `BaseClassLibrary/`, `RuntimeBehavior/`, `IncomingFeature/` and `PlatformExtensions/`.
  Consequence: **a new test can only touch code that is already source-linked**; anything else
  needs another `<Compile Include>` link. Windows dependencies must either be absent or supplied
  by explicit test doubles, as in `UserInitializationThreadingTest` (real initialization service,
  delayed HTTP responses and a dedicated UI-consumer thread; no real XAML controls).
- **Prerequisites** — a **.NET 11 SDK** on the machine (no `global.json`, so any `11.x` feature band
  works; CI installs major `11`); the workloads and the Single-project MSIX
  packaging extension in `.vsconfig` (`ManagedDesktop`, `NativeDesktop`, `Universal`) for
  packaging/interop work; the WebView2 Runtime on the target machine (the app hosts WebView2 windows
  and `Microsoft.Web.WebView2` is a direct dependency).

## 3. Repository Layout

Optional image snapshots are prepared by `scripts/Prepare-BundledImages.ps1` and
included through `Build/BundledImages.targets` using `BundledImagesSource`.
Any build with a valid snapshot skips resource preloading; a build without one
(MSIX, Setup or development output) retains the existing ZIP guide. See
[bundled image distribution](https://snaphutaorp.org/en/development/maintainers/bundled-images)
for the immutable installation/writable cache rules and CI variables.

```
.github/                       Issue templates, 8 workflows (alpha/canary/publish/signpath/…), dependabot.yml,
                               copilot-instructions.md
res/                           Assets and misc resources
Installer/                     Inno Setup installer (installer.iss, ChineseSimplified.isl)
publish/                       Last published Setup exe
tools/                         Vendored cake/NuGet tooling used by the cake scripts
*.cake                         build / build-installer / publish / publish_signpath scripts
src/
  Snap.Hutao.Remastered/
    Snap.Hutao.Remastered.slnx        Solution (app + test), x64 only
    .editorconfig  .vsconfig  settings.xamlstyler  ResXManager.config.xml
    Snap.Hutao.Remastered/            Main app project (WinUI 3)
      Assets/              MSIX tile/splash images, Logo.ico
      Core/                Infrastructure: DI, lifecycle, IO/Http, threading, settings, logging
      Extension/           Extension methods and helpers
      Factory/             Factory types (process, QR code, …)
      Migrations/          EF Core migrations
      Model/               Domain models, DTOs, EF entities (Model/Entity/Database)
      Properties/          AssemblyInfo.cs, launchSettings.json, FolderProfile.pubxml
      Resource/            Icons, fonts, images, Localization/*.resx
      Service/             Business logic: metadata, git, network, background, backpack, …
      UI/                  Xaml/ (View, Control, Behavior, Data, Markup, Media), Shell/, Windowing/, Input/
      ViewModel/           MVVM ViewModels (+ ViewModel/Abstraction)
      Web/                 HTTP clients, endpoints, request builders, response validation
      Win32/               P/Invoke, interop
      App.xaml(.cs)  Bootstrap.cs  GlobalUsing.cs  XamlApplicationLifetime.cs
      Package.appxmanifest  Package.development.appxmanifest  app.manifest
      BannedSymbols.txt  CodeMetricsConfig.txt  ApiEndpoints.csv  IdentityStructs.json
    Snap.Hutao.Remastered.Test/       Test project (net11.0, source-linked production files)
```

## 4. Key Files

- [`GlobalUsing.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/GlobalUsing.cs) — the only place
  shared imports may be declared (`ImplicitUsings` is disabled).
- [`src/Snap.Hutao.Remastered/.editorconfig`](src/Snap.Hutao.Remastered/.editorconfig) — one level
  **above** the app project, so it also applies to the test project. 200 lines, all severities
  `suggestion`/`none` (no `error`, no `warning` for StyleCop) — see TODO #3.
- [`settings.xamlstyler`](src/Snap.Hutao.Remastered/settings.xamlstyler) — XAML formatting rules.
- [`BannedSymbols.txt`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/BannedSymbols.txt) — banned
  APIs (`List<T>.ForEach`, `ContentDialog.ShowAsync`, `UIElement.RasterizationScale`).
- [`CodeMetricsConfig.txt`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/CodeMetricsConfig.txt),
  `ApiEndpoints.csv`, `IdentityStructs.json` — additional analyzer inputs wired in the csproj.
- [`Bootstrap.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Bootstrap.cs) — app entry point
  (`<StartupObject>`).
- [`App.xaml.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/App.xaml.cs) — `Application`, DI
  bootstrap, activation, exception handling.
- [`XamlApplicationLifetime.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/XamlApplicationLifetime.cs)
  — process-wide XAML lifecycle flags + `ShutdownToken`. Use its token for work that must stop on exit.
- [`Core/DependencyInjection/DependencyInjection.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Core/DependencyInjection/DependencyInjection.cs)
  — container construction (`ValidateOnBuild = true`, `ValidateScopes = true`), culture and
  notification bootstrap.

## 5. Architecture & Patterns

### 5.1 Dependency injection

Everything is registered by the `Snap.Hutao.Remastered.SourceGeneration` source generator
(package `1.3.19`, pinned in `Directory.Packages.props`, `PrivateAssets=all`).
**Do not hand-wire registrations.** Attribute forms that actually exist in the repo (counts as of the audit):

| Attribute | Forms in use | Count |
|---|---|---|
| `[Service(ServiceLifetime.X)]` | concrete self-registration: `Singleton` (40) / `Scoped` (40) / `Transient` (21) | 101 |
| `[Service(ServiceLifetime.X, typeof(IFoo))]` | interface registration, e.g. `[Service(ServiceLifetime.Singleton, typeof(IMetadataService))]` | 145 (of which 29 are keyed) |
| `[Service(..., Key = <enum/typeof>)]` + `[FromKeyed(...)]` | keyed registrations: `IHutaoEndpoints`×3, `IUIGFExportService`/`IUIGFImportService` per UIGF version, `IGamePackageOperation`, `IGameLocator`, `IGachaLogQueryProvider`, `IApiEndpoints`, `ICurrentXamlWindowReference`; consumed via `[FromKeyed(...)]` | 29 registered / 19 consumed |
| `[HttpClient(HttpClientConfiguration.Default)]` | typed `HttpClient` (31) | 44 total |
| `[HttpClient(HttpClientConfiguration.XRpc)]` / `XRpc2` / `XRpc3` / `XRpc5` / `XRpc6` | game-record endpoints | 13 |
| `[GeneratedConstructor]` | plain (205) | 273 total |
| `[GeneratedConstructor(CallBaseConstructor = true)]` | derived class forwards `IServiceProvider` to base (38) | — |
| `[GeneratedConstructor(InitializeComponent = true)]` | XAML root types, e.g. `App` (30) | — |

**`[GeneratedConstructor]` contract:** annotate a **partial constructor whose signature declares
`IServiceProvider serviceProvider`** (e.g.
`[GeneratedConstructor] public partial Foo(IServiceProvider serviceProvider);`). The generator emits
the body and resolves each declared field with `serviceProvider.GetRequiredService<T>()`. A partial
ctor with only non-provider parameters does **not** work (the generator emits an `Error-*.g.cs` and
the build fails with `CS9275`); write a normal constructor in that case.

- `[FromKeyed(...)]` (aliased in `GlobalUsing.cs` from `FromKeyedServicesAttribute`) injects a keyed
  registration; the consumer declares it as a field like any other dependency.
- The container is validated at build time (`ValidateOnBuild = true`), so an unresolvable
  registration fails at startup, not at first use.
- `Ioc.Default` is configured (`DependencyInjection.Initialize(isDefault: true)`) and is used in a
  handful of places that cannot be injected. **Do not add new `Ioc.Default` usages** — inject the
  service (`CODE_REVIEW.md#ARCH-01`).
- Prefer constructor parameters over injecting `IServiceProvider` into new types; the existing
  `*ScopeContext` types are legacy (`ARCH-01`), not a pattern to copy.

### 5.2 Commands and observable properties (MVVM)

- **Use `[Command("XxxCommand")]` for commands supported by the repository generator.**
  The migrated AI commands may retain `[RelayCommand]` when they need `CanExecute` notification
  or cancellation tokens: the current repository generator has no can-execute option and treats
  the first parameter, including `CancellationToken`, as a command argument. Do not replace these
  attributes without preserving command gating and cancellation. The attribute is
  `Snap.Hutao.Remastered.Core.Annotation.CommandAttribute` and the string argument is the
  authoritative generated property name:

  ```csharp
  [Command("LoadCommand")]
  protected virtual Task LoadAsync() { … }          // ⇒ public IAsyncRelayCommand LoadCommand
  ```

  - Async methods generate an `IAsyncRelayCommand`, sync methods an `IRelayCommand`; both are
    `public` and are bound from XAML as `Command="{x:Bind …LoadCommand, Mode=OneWay}"`.
  - The name in the string and the name in XAML must match exactly — convention is
    `<Verb>Command`. 224 uses today (e.g. `LoadCommand`, `RefreshCommand`, `FilterCommand`).
  - The generated command property is not observable state, and nothing in this repo wires a
    can-execute member (`NotifyCanExecuteChanged*` = 0 uses). Gate the UI with an
    `[ObservableProperty]` bound to `IsEnabled` (`[NotifyPropertyChangedFor]`, 65 uses) or validate
    inside the command body and return early.
- **Observable properties use the partial-property form** — all 312 uses follow it:

  ```csharp
  [ObservableProperty]
  public partial bool IsInitialized { get; protected set; }
  ```

  Field-style `[ObservableProperty] private bool x;` is **not** used anywhere; new code must use the
  partial-property form (it also lets the setter be `protected`).
- **Native-backed hotkey settings publish last** — `HotKeyCombination.IsEnabled` applies the native
  change and saves it before raising `PropertyChanged`. Binding handlers run synchronously and can
  re-enter the setter; publishing first lets the older invocation overwrite the newer choice in
  the native action and persisted setting after the handler returns.
- **Collection views expose both notification contracts** — `IAdvancedCollectionView<T>` carries
  `INotifyCollectionChanged` as well as WinRT vector events. Publish filtered/sorted view indices
  and the actual removed item; an ItemsRepeater consuming a bindable adapter must observe removals.
- **Two ViewModel base classes exist** (see TODO #2):
  - [`ViewModel/Abstraction/ViewModel.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/ViewModel/Abstraction/ViewModel.cs)
    — full lifecycle: `Initialization` TCS, `Resurrect()`, `Uninitialize()`, `CriticalSection`,
    `CancellationToken`, `IsViewUnloaded`, `DeferContentLoader`, `[Command("LoadCommand")] LoadAsync`
    → `LoadOverrideAsync`, `UninitializeOverride`, `EnterCriticalSectionAsync`, `MakeSubViewModel`.
  - [`ViewModel/Abstraction/ViewModelSlim.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/ViewModel/Abstraction/ViewModelSlim.cs)
    — light: `IsInitialized`, `IsViewUnloaded`, `ServiceProvider`, `[Command("LoadCommand")]`;
    `ViewModelSlim<TPage>` adds `[Command("NavigateCommand")]`.
- **Views** live in `UI/Xaml/View/` (`Page/`, `Card/`, `Dialog/`, `Window/`, `Specialized/`, `Shell/`);
  ViewModels in `ViewModel/`; the mapping is by `DataContext`.
- **Messaging** — `IMessenger` (singleton `WeakReferenceMessenger`) carries `InfoBarMessage`
  (`Error`/`Warning`/`Success`/`Information`, plus overloads with title/action button) to
  [`InfoBarView`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/UI/Xaml/View/InfoBarView.xaml.cs)
  via [`Service/Notification/InfoBarService.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Service/Notification/InfoBarService.cs).
  This is the standard non-modal feedback channel (modal questions go through
  `IContentDialogFactory` / `IContentDialogQueue`).

### 5.3 Page / window lifetime

- **Material switching keeps one control instance** — every materialized control is a
  `WinUI.LiquidGlass` type that derives from the WinUI control it replaces (`LiquidGlassButton :
  Button`, `LiquidGlassTextBox : TextBox`, …), marked with
  `shuxcth:ControlMaterialState.IsManaged="True"`. `UI/Xaml/Control/Theme/MaterialAppearance.cs`
  swaps its appearance: in the default material it assigns `MaterialNative{Kind}Style` (from
  `MaterialNative.xaml`, `BasedOn` the framework default style) when the element has no caller
  style, and clears the glass brush; in the liquid-glass material it restores the caller style and
  the glass brush. **Do not** reintroduce `cwc:SwitchPresenter` material trees, mirrored
  `x:Bind …Glass` properties, `ThemeSynchronization`, or a second control instance.
- **Mirror only caller-defined theme brushes into helper controls** — `MaterialCardButton` hosts the
  real `Button` that carries the home-card body, so it forwards the card's `Foreground` to that
  button. Copying the host's *resolved* `Foreground` (its default, or a theme brush resolved while
  the card is still detached from its window) writes a local value that outranks the button style's
  `{ThemeResource ButtonForeground}` and freezes the card text in the theme that happened to be
  active at construction — black text on a dark card when the system theme is light. Forward a color
  only when the caller set one (local value or style setter); otherwise `ClearValue` so the helper
  control keeps its own theme expression.
- **Native styles must not override the font** — a `MaterialNative{Kind}Style` stays based on the
  framework default style and must not set `FontFamily`. The glass default styles use the framework
  font, so forcing `MiSans` only in the native material changed control content fonts when the
  material switched. A caller style that genuinely wants another font still sets it locally.
  **The framework font is MiSans, and only `FontStyle.xaml` makes it so:** its
  `ContentControlThemeFontFamily` / `PivotHeaderItemFontFamily` aliases are what every framework
  template (button, ComboBox, NavigationViewItem, MenuFlyoutItem, `TitleBar`) reads. Deleting those
  aliases (as the 2026-10-24 material rewrite did) leaves the `TextBlock` styles on MiSans but
  silently switches *control content* to Segoe UI / Microsoft YaHei UI — both materials inherit the
  mismatch, so it is a global font regression, not a material bug.
- **Glass pointer motion lives on the control, not the template** — in WinUI.LiquidGlass v1.3.1,
  `PointerMotionHelper` calls `MotionAnimation.hpp`, which sets Scale on the control's backing Visual
  and uses the enabled XAML Translation channel. Never write UIElement.Scale on these controls:
  the library has already called GetElementVisual. Swapping in a native style does not stop a
  glass button's float/sway. `MaterialAppearance` neutralizes `RestScale`, `PointerOverScale`,
  `PressedScale`, `FocusedScale`, `Elasticity` and `PointerDisplacement`, stops the composition
  animations in the native material, and restores the values captured at load when glass returns.
- **Captured appearance survives an unload** — `MaterialAppearance` keeps the caller style and the
  control's own glass brush in a `ConditionalWeakTable` keyed by the control and only removes the
  control from the refresh set in `Release`. Re-capturing on the next `Loaded` would record the
  `MaterialNative{Kind}Style` that `ApplyCore` assigned as if the caller had set it, and the control
  could never return to glass. An `Unloaded` that arrives after a newer `Loaded` is ignored with an
  `IsLoaded` guard, matching the guard in the glass visual model
  (`microsoft/microsoft-ui-xaml#8402`).
- **The glass brush lives in `Background`** — a liquid-glass control assigns its `GlassBrush` to its
  own `Background` in its constructor and its glass template only forwards that local value. A
  template that forwards `Background` therefore paints the composition brush (or nothing) instead
  of the theme brush, which is what made controls look blank outside the glass material. A caller
  style that declares `Background` (accent/danger/setting styles) keeps its own fill in both
  materials; a caller-assigned local `Background` binding is never overwritten.
- **`LiquidGlassToggleSwitch` is not a `ToggleSwitch`** — it derives from `ToggleButton`, so
  `ToggleSwitch`-typed `Style`s and `BehaviorBase<ToggleSwitch>`/`BehaviorBase<…>` behaviors do not
  apply (a wrong behavior base throws `XamlParseException` while the page loads, and the frame then
  silently stays on the previous page). Use `MaterialNativeToggleSwitchStyle` plus the
  `Checked`/`Unchecked` events, and target behaviors at a base type the glass control satisfies
  (see `ToggleSwitchHeaderHitTestVisibleBehavior`).
- **The native toggle template must not reuse the glass element names** — `KubeToggleSwitchVisualModel`
  looks up `SwitchKnob`, `SwitchKnobSurface` and `Track` by exact name on every template change.
  Naming the native template's elements the same way lets the glass model attach its knob
  translation/scale and composition track to the native switch, which leaves a glass-like surface
  behind in the default material. Prefix the native names (`NativeSwitchKnob`, …). `ToggleButton`
  never drives the native `ToggleSwitch`'s `ToggleStates`, so the knob movement lives in the
  `CommonStates` Storyboards as a `TranslateTransform.X` animation.
- **The native toggle switch drag lives in a template `Thumb`** — a `ToggleButton` has no switch drag
  of its own, so `MaterialNativeToggleSwitchTemplate` overlays `NativeSwitchThumb` (as the WinUI
  `ToggleSwitch` template does) and `NativeToggleSwitchDrag` moves
  `NativeKnobTranslateTransform.X` while it is dragged, then toggles `IsOn` when the drag ends past
  the midpoint. The `DraggingOff`/`DraggingOn` states repeat the resting appearance without the knob
  storyboard, so the direct translation is not overridden by a held animation; keep them with the
  thumb. The thumb marks the pointer press handled, so a plain tap is toggled by its `Tapped` event
  (`ButtonBase.Click` never runs there).
- **`shuxcth:MaterialSwap` hosts the kinds that cannot be restyled in place** — `Slider`,
  `PasswordBox` and `SearchBox` glass types hide the native thumb or paint an inner control, so
  those sites declare `MaterialSwap.Native` and `MaterialSwap.Glass` children. Keep event handlers
  and code-behind name matching (`ReferenceEquals(sender, X)` pairs) on both instances.
- **Native AOT XAML connectors must not cast custom controls** — `{x:Bind}` generates connector
  casts for each bound element, and a cast to an application control can fail with `E_NOINTERFACE`
  (issues #389, #435; microsoft/microsoft-ui-xaml#12726). A `DataTemplate` root must stay a framework
  type — wrap a custom root (`VerticalCard`, `SettingsCard`, …) in a single-child `Grid` — and use
  classic `{Binding}` for properties bound on custom controls; the source type must expose those
  properties through `GeneratedBindableCustomProperty` or `IBindableCustomPropertyImplementation`,
  never the reflection-only fallback. **`SettingsExpander.ItemTemplate` must root at `SettingsCard`**
  because the control applies its `SettingsCard` style to the realized item root in `ElementPrepared`.
  A `Grid` root (including the old #389 workaround) throws `COMException 0x800F1000`, surfaced as a
  XAML stowed exception `0xc000027b`; use `{Binding}` rather than a wrapper there.
- **Templates shared by `Skill` and `ProudSkill` bind through `ISkillNameIcon`** — after the
  protobuf migration these are unrelated types (`ProudSkill` no longer derives from `Skill`), so a
  header template used by both the skill and talent pivots must use
  `x:DataType="shmma:ISkillNameIcon"`. A template typed as one of the concrete classes silently
  drops the other list's name/icon.
- **A XAML-only crash can be invisible under the debugger** — `ExceptionHandling` calls
  `Debugger.Break()` on a XAML unhandled exception, so an attached debugger pauses and you can
  continue; always reproduce without one.
- Pages derive from
  [`UI/Xaml/Control/ScopedPage.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/UI/Xaml/Control/ScopedPage.cs).
  `Loading` creates an `IServiceScope` from `XamlRoot.XamlContext().ServiceProvider`; a page's
  `InitializeDataContext<TViewModel>()` resolves the VM **from that scope**, then calls
  `Resurrect()`, sets `CancellationToken` (page `viewCts`) and `DeferContentLoader`, and assigns
  `DataContext`. `Unloaded` cancels the page token, takes the VM `CriticalSection`, calls
  `Uninitialize()`, clears `DataContext`, then disposes the token source and the scope.
- A VM instance is **reused** across activations (`Resurrect()` resets `Initialization`,
  `IsViewUnloaded` and the load task), so per-activation state must be re-established in
  `LoadOverrideAsync`, not in the constructor.
- Windows are controller-managed (`XamlWindowController`, `UI/Windowing`), also scope-based.
  Services that need a scope call `IServiceProvider.CreateScope()` explicitly (171 sites — legacy,
  `CODE_REVIEW.md#ARCH-02`).
- Work that outlives a page must use `XamlApplicationLifetime.ShutdownToken`; never block on the UI
  dispatcher without a timeout (`CODE_REVIEW.md#BUG-20`).

### 5.4 HTTP layer

- [`Core/IO/Http/RetryHttpHandler.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Core/IO/Http/RetryHttpHandler.cs)
  — `DelegatingHandler`, **3 attempts total, idempotent methods only**
  (`GET/HEAD/OPTIONS/PUT/DELETE`); `POST`/`PATCH` fail fast so sign-in / uploads are never applied
  twice. Exponential backoff with jitter (`~200 ms`, `~400 ms`, cancellable). Retries on transport
  errors and on 5xx. On a TLS failure it also rewrites the URI to the current server domain
  (`IServerDomainService`). Opt out per request with
  `request.Options.Set(RetryHttpHandler.DisableRetry, true)`.
- `IServerDomainService` (singleton) owns the current domain mode; **never** mutate domain state
  from a handler or a static field. `ServerDomainRedirectHandler` reuses
  `RewriteHostToCurrentMode` (host-only rewrite, query preserved).
- Request construction: `HttpRequestMessageBuilder` (fluent) via `IHttpRequestMessageBuilderFactory`.
- Responses: `TypedHttpResponse<T>`, validated with
  [`Web/Response/ResponseValidator.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Web/Response/ResponseValidator.cs)
  (`DefaultResponseValidator`, `TypedResponseValidator<TData>` resolved through
  `ICommonResponseValidator<T>` / `ITypedResponseValidator<T>`, registered by
  `AddResponseValidation()`).
- All clients are configured in one place:
  `ServiceCollectionExtension.AddConfiguredHttpClients()`
  ([`ServiceCollectionExtension.HttpClient.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Core/DependencyInjection/ServiceCollectionExtension.HttpClient.cs)),
  called from `DependencyInjection.Initialize`.

### 5.5 Metadata initialization

- **Two layers.** `IMetadataProvider`
  (`Service/Metadata/Provider/IMetadataProvider.cs`) is one data source: `Kind` / `IsInitialized` /
  `Cache` / `InitializeAsync` / `FromCacheOrSourceAsync<T>` / `ClearCache`. `IMetadataService` is the
  manager and the only type consumers inject: it creates and holds providers, picks a source, falls
  back, switches, broadcasts cache clears and schedules retries. `MetadataProviderFactory` is the only
  keyed resolution point (`GetRequiredKeyedService`), so no page or view model sees a provider.
- **Providers** are keyed singletons registered on `IMetadataProvider`: `GitMetadataProvider`
  (key `MetadataSourceKind.Git`, diagnostics interface `IGitMetadataProvider`) reads the JSON tree from
  a shallow clone of `Snap.Metadata`; `ProtoMetadataProvider` (key `MetadataSourceKind.Proto`,
  diagnostics interface `IProtoMetadataProvider`) reads `GenshinMetadata.{locale}.hutaobin`
  (`IV(16) ‖ AES-256-CBC(zlib(protobuf)), PKCS7`) and maps 30 categories on demand.
  `MetadataSourceKind.Auto` is a preference only and is never a DI key.
- **Startup.** `AppActivation` warms the service in the background
  (`IMetadataService.InitializeInternalAsync()`), but `InitializeAsync()` is self-starting and
  idempotent, so a page can never wait on initialization nobody triggered. `MetadataSourceOptions`
  (`SettingKeys.MetadataSource`) stores `Auto`/`Proto`/`Git`; `Auto` tries `[Proto, Git]` and an
  explicit `Proto` fallback reports once. A failed start is registered with
  `INetworkRetryCoordinator`, which re-runs it after the network recovers.
- **Caching.** `MetadataCache` keys are `Metadata.{Git|Proto}.{locale}.…` and carry a generation
  counter; they are the only keys `ClearCache` removes. `SwitchAsync` clears the previous provider
  first, and the manager broadcasts `ClearCache` to every provider it created. Proto keeps its parsed
  `LanguageMetadata` for the process lifetime and maps categories in the background, so pages never
  decode or map the bundle on the UI thread.
- **Bundle transport.** `HttpMetadataBundleSource` downloads
  `{apiRoot}/static/metadata/GenshinMetadata.{locale}.hutaobin` (one file per locale; there is no
  manifest yet), writes a `.tmp` file, validates it by bounded size and by decoding, then replaces the
  local bundle atomically. It stores the response ETag beside the bundle and sends `If-None-Match` on
  later initialization; a `304` reuses the local bundle, while a network failure or invalid publish
  keeps the previous unexpired file. Cache freshness is measured from the last successful ETag
  validation (or bundle download when no ETag is present) and expires after 21 days; expired bundles
  and their ETags are removed and are not used as offline fallback. A cached refresh times out after
  30 seconds; an initial download gets two minutes. Missing/invalid ETags trigger an unconditional
  refresh.
  `SettingKeys.MetadataBundlePath` is a developer override that skips the download.
- **Proto startup uses the cached bundle when its game version matches.** The current game version is
  computed from local time by `GenshinVersionSchedule` (release instants at 06:00 UTC+8; the table
  records the non-42-day versions: 1.1 was 44 days, 2.7 62, 2.8 43, 3.1–3.3 35, and 6.x ended at
  6.7 before 7.0). Only versions after the last table entry use the 42-day cadence, so a future
  exception must be added to the table. When a fresh cached bundle's `MetadataBundle.version` equals
  that version, `ProtoMetadataProvider` maps it immediately and runs the ETag check in the
  background; a `200` download is decoded, swapped in and its derived cache cleared without
  restarting. When the versions differ, the provider waits for the conditional request and loads
  the resulting bundle even if it still does not match the computed version. A missing cache always
  downloads. Background refreshes are silent (no `MetadataInitialization` activity updates) and are
  serialized with the foreground refresh in `HttpMetadataBundleSource`.
- **Ids from the game or the Hutao server may be newer than the metadata.** A character, weapon or
  material can exist in the game before the metadata has it. Resolve such ids through `GetAvatar` /
  `GetWeapon` / `GetMaterial` (`MetadataServiceContextExtension`), never `IdAvatarMap[id]` and the
  like: those helpers return a `UnknownMetadata` stand-in that keeps the id, is named 未知物品 and
  uses the `Item_Unknown` icon, instead of throwing. A stand-in has no skills, constellations,
  ascension or grow curves, so code that reads those checks `UnknownMetadata.IsUnknown` first
  (`SummaryAvatarFactory` is the example). Wish records keep the item id the game sends; only a
  record with neither a known name nor an id is held back until the metadata catches up.
- Pages read through the `GetContextAsync` extensions
  (`Service/Metadata/ContextAbstraction/MetadataServiceContextExtension.cs`) and the
  `Service/Metadata/MetadataServiceImmutable*Extension.cs` projections; both go through
  `FromCacheOrSourceAsync<T>`.
- Supporting services: `GitRepositoryService` (clones/updates the metadata repositories),
  [`Service/BackgroundActivity/BackgroundActivity.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Service/BackgroundActivity/BackgroundActivity.cs)
  (observable activity state for the UI; metadata download progress is reported on `MetadataInitialization`, the activity `MainView` binds),
  [`Service/Network/NetworkRetryCoordinator.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Service/Network/NetworkRetryCoordinator.cs)
  (re-runs startup work after the network recovers — this one is the best-quality recent code in
  the repo and a good template).
- The proto schema is kept under `Proto/*.proto` as a **reference contract only**: it is not compiled
  and there is no `Proto/Generated` folder or protoc step. The wire contract is the `protobuf-net`
  attributes on `Model/Metadata` plus `MetadataProtoModel` (scalar identity serializers and the
  `DateTimeOffset` string member) and `Wire/MetadataBundle`. The producer (`MetadataBuilder`) annotates
  its own output models with the same field numbers. The application references `protobuf-net.Core`
  (compile-time `[ProtoModel]`; `PBN9001` is in `NoWarn`) and writes the bundle from the same model.
  Identifier/level/count fields are `uint32`; the producer narrows every `double` to `float`. See
  [`docs/proto-metadata.md`](https://github.com/SnapHutaoRemasteringProject/Snap.Hutao.Remastered/blob/62fd33d7128a591ffdc45f403b630a6badc4184d/docs/proto-metadata.md) §16 for the migration record. `ProtoInclude`
  encodes a subtype as a nested message under the include field number; it does not flatten derived
  members into the base message. Thus the namecard contract is fields 1–2 on `NameDescription`, plus
  a field-100 submessage containing `AvatarNameCard` fields 3–4. Producer and consumer must use that
  same shape.
  **Every model that inherits from a proto-contract base must travel in that nested shape, on both
  sides.** A material is a `DisplayItem` subtype, so the bundle carries fields 1–8 at the message root
  and `material_type`/`effect_description` inside the field-100 submessage; a producer that writes the
  members flat (`id`…`icon`, 9–10 in the same message, as the original `material.proto` described)
  makes the client resolve every material as `MATERIAL_NONE`, which empties the backpack 养成道具/任务
  tabs and pushes their items into 材料. `BaseValue`'s subtypes nest the same way (100 =
  `AvatarBaseValue`, 101 = `MonsterBaseValue`); a flat monster base value drops every element
  抗性 to 0. Fix this in the producer (`MetadataBuilder` `Model/DisplayItem` + `Model/Material`,
  `Model/BaseValue`) and republish the `.hutaobin` bundles — do not add a client-side wire DTO for a
  record whose domain model already carries the tags.
- **Absent repeated fields deserialize as `default`, not empty** — protobuf-net does not touch a
  member when its repeated field is missing, so every non-nullable collection property in the
  metadata models (`ImmutableArray<T>`, `ImmutableHashSet<T>`, `HashSet<T>`, …) must carry an
  `= [];` initializer. Otherwise LINQ (`SelectMany`, `Any`, collection expressions) throws
  `NullReferenceException` on the default struct/reference value (e.g.
  `ReliquarySet.EquipAffixIds`, `GachaEvent.UpPurpleList`). The producer omits empty repeated
  fields, so this is also the normal case for a banner with no up items, not only corrupt input.

### 5.6 Native AOT branch and JSON contracts

- Plugin SDK 2.0 verifies a package against its approved SHA-256 before activation. WinRT contracts
  connect the native plugin to the host. Mapped modules stay resident until process exit. Host and
  plugin dialogs share the content-dialog queue. See the [plugin architecture](https://snaphutaorp.org/en/development/PluginSDK2-Architecture).
  Earlier reviews of managed plugin loading describe the retired design.
- Runtime C# scripting was removed with user authorization. Roslyn workspace/EF design-time
  packages belong to the database generation host, not the application runtime. Keep the
  production query/model generation entry in `scripts/Generate-DatabaseAot.ps1`.
- The .NET SDK is the build toolchain; the target framework/runtime and EF Core NuGet
  packages have their own version numbering. Root `Directory.Packages.props` uses one
  shared `HutaoDotNetPackageVersion=11.*` for the .NET and EF packages. Retain this floating
  policy, without a separate EF version property, SDK pin or generated-version gate.
  `dotnet-ef` is optional; its tools must match the EF runtime major version
  ([official guidance](https://learn.microsoft.com/en-us/ef/core/get-started/overview/install)).
  Our hosts call EF Design services directly, so no separate CLI tool is required.
  At the user's request, use Debug for local builds and Native AOT validation.
- Database startup uses `DatabaseSchema.Upgrade`, not EF's runtime migration discovery. Generated
  SQL is derived from the 49 registered migration snapshots, including restored published
  migration `20261022144006_MakeBackpackEquippedAvatarIdNullable` and the launch preset migration
  `20261219021228_AddLaunchGamePresetConfig`; migration source changes require
  regeneration through the application build or `scripts/Generate-DatabaseAot.ps1`. Do not edit the generated SQL/catalog.
  The schema host regenerates SQL on build; runtime validates SQL hashes, history and foreign keys
  within one write transaction. See [database implementation and verification](https://snaphutaorp.org/en/development/maintainers/database-aot).
- AOT development/validation projects live under `src/Snap.Hutao.Remastered` and are included
  in the solution. Their purpose, commands and standard EF AOT migration alternatives are
  documented in [AOT development](src/Snap.Hutao.Remastered/AOT.md). They are not app payloads.
- All csproj package versions are centrally declared in the root `Directory.Packages.props`;
  retain package-specific asset/publish metadata in the projects. Do not reintroduce inline versions.
  The user removed the two standalone AotSmoke test projects. Keep the production generation
  projects and their verification entry points; do not describe removed native JSON checks as current tests.
  Floating versions are intentional; restore normally, or use --force-evaluate to refresh them.
- Build-only ProjectReferences order the application after Model and Model after Schema.
  Each host owns its generation step, and the app refreshes generated inputs after reference resolution. When changing
  migrations, models, queries, persistence DTOs or EF dependencies, build the app or run
  `scripts/Generate-DatabaseAot.ps1` and include the generated changes in the commit.
  `-Check -Native` checks generated content and runs the actual native data host. `GenerateEfModel=true`
  and `GenerateEfQueries=true` are internal bootstrap flags; acceptance uses the full model and interceptors. Keep database
  filtering/ordering in SQL; captured gacha enum parameters use `long` numeric comparisons because
  rc.3 otherwise dynamically constructs enum type mappings. Never edit generated output by hand.
- External persistence Fixtures and their generator/check commands were removed at the user's
  request. The model host retains direct production-DTO CRUD payloads and basic JSON round trips;
  previous deep legacy-fixture validation is historical, not current coverage.
- `JsonSerializeContexts.Generated` combines generated contexts as `IJsonTypeInfoResolver`s on
  the caller's options. Do not construct each context with a cloned options instance: nested
  converters must resolve contracts through the same options and resolver chain.
- XAML binding annotations for entities/DTOs also compiled by `Snap.Hutao.Database.Model` must
  stay in application-only partial declarations (`Model/Entity/*.Presentation.cs` or
  `UI/Xaml/Data/BindingProperties`). The database host must not acquire WinUI/WinRT dependencies
  merely to expose a display property in the application.
- Generic selection models cannot use `GeneratedBindableCustomProperty`. Their application-only
  partials explicitly implement `IBindableCustomPropertyImplementation`; use the shared
  `NameValueItemTemplate` for named selections and preserve the original typed item/value.
- WinRT reference/enum DP getters needing cast roots use explicit declarations in `*.Properties.cs`
  with `DynamicWindowsRuntimeCast` on the actual getter. Do not reintroduce duplicate declarative
  generator requests for those properties or remove their registration defaults/callbacks.
- `JsonSerialize` freezes the options on first use and retrieves their cached `JsonTypeInfo`.
  An unconfigured resolver, missing contract or resolver error is reported to the caller; the
  facade never creates reflection options or catches those errors to retry with a different policy.
- `JsonOptions.Default` and `JsonOptions.Create` use generated contracts in both managed and native
  builds. Managed-only reflection compatibility requires an explicit `JsonOptions.CreateReflection`
  call (annotated for trimming/dynamic-code requirements) and an enabled reflection feature switch.
  Custom options must supply their own resolver; configuring a new resolver deliberately replaces
  the generated registry. Register new roots instead of adding an implicit reflection fallback.
- Legacy AI files use `AgentJsonContext.Default.Options` for their two list roots, preserving the
  serializer defaults instead of the application's permissive network JSON policy.
- Current AI conversation options use `AgentConversationJsonOptions.Create`: generated application
  contracts precede the SDK resolver, while SDK types use their own contracts to retain internal
  JSON-included approval state. Keep the previous SDK naming/number/converter policy. Native checks
  cover all 24 observable content discriminators and conversation/checkpoint/approval round trips.
- Source-linked JSON tests cover the real facade, converters and the small diagnostics/legacy
  contexts. They do not validate the other domain contexts or Windows XAML generation.
  See [Native AOT build and deployment guidance](https://snaphutaorp.org/en/development/maintainers/aot-readiness) and the
  [historical resolver verification](https://github.com/SnapHutaoRemasteringProject/Snap.Hutao.Remastered/blob/32976c2f4b7ef2f8053b34131ffd7fdbae5b5722/docs/aot-blockers.md#14-2026-11-10json-解析器契约修复).

### 5.7 Localization

- Base language is **Chinese (Simplified)**; English is maintained by the core team; every other
  locale is community-maintained (Crowdin, see `crowdin.yml`).
- One key set, 15 locale files: `Resource/Localization/SH.resx` (source) + `SH.<locale>.resx`,
  and a separate `SHRegex.resx` family for regex strings.
- **New UI strings go into `SH.resx` only.** Do not edit `SH.<locale>.resx` in the same PR; the
  core team and Crowdin handle downstream locales.
- Accessing strings:
  - C#: the resx generator emits a static `SH` class — `SH.SomeKey` for plain strings,
    `SH.FormatSomeKey(arg0, …)` for parameterized ones. Never build UI text by concatenation.
  - XAML: `{shuxm:ResourceString Name=SomeKey}` (the repo's markup extension, ~1350 uses).
  - `SH.Culture` is set during container bootstrap (`InitializeCulture`).
- Hard-coded Chinese literals in `.cs`/XAML are known debt (`CODE_REVIEW.md#LOC-01/02/03`); do not
  add more.

### 5.8 Threading & async

- `ITaskContext` (singleton) is the way to get onto the UI thread: `SwitchToMainThreadAsync()` /
  `BeginInvokeOnMainThread(...)`. Any UI-object mutation after `ConfigureAwait(false)` must go
  through it (`CODE_REVIEW.md#BUG-18` is the cautionary tale).
- `SafeForget()` ([`Core/Threading/TaskExtension.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Core/Threading/TaskExtension.cs))
  is `async void` + Sentry mechanism — acceptable only at lifecycle boundaries (activation,
  fire-and-forget UI callbacks), never to hide a failure you could handle.
- Primitives: `AsyncLock`/`AsyncSemaphore`/`AsyncKeyedLock` (semaphores that do not leak), plus
  `SemaphoreSlim` extensions (`EnterAsync`, `Enter()`).
- `ValueTask` is preferred over `Task` where a synchronous completion is common; the generator's own
  analyzer (`SH003`) enforces this.

### 5.9 Sentry performance instrumentation

- A desktop app has no incoming request, so `TracesSampleRate = 1.0` alone produces no performance
  data: every measured operation must start a transaction explicitly.
  [`Core/Diagnostics/SentrySpanScope.cs`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Core/Diagnostics/SentrySpanScope.cs)
  is the only wrapper.
  - `StartTransaction(name, operation)` — page load, startup step, migration.
  - `StartCommand(typeName)` — a UI command; names the transaction `<Type>.<Method>` with operation
    `ui.command`.
  - `StartOperation(name, operation)` — a service entry point that can be a child of an active
    command or the transaction root when a background job calls it.
  - `StartChild(operation, description)` — nested work; **no-op when no transaction is active**, so
    HTTP and SQL instrumentation never creates a transaction per request/statement.
- Instrumentation outside view models:

  | Area | Where | Span |
  |---|---|---|
  | Page load | `ViewModel.RunLoadAsync`, `UserViewModel.LoadAsync`, the five `ViewModelSlim` `LoadAsync` overrides | `<ViewModel>.Load` / `ui.load` |
  | Startup redirect | `SingleInstanceCoordinator`, `PrivateNamedPipeClient` | `app.startup.redirect`, `pipe.*` |
  | HTTP | `SentryTracingHttpMessageHandler` (outermost client handler) | `http.client` |
  | SQL | `SentryDbCommandInterceptor` (attached in `AddDatabase`) | `db.sql` |
  | Repository / save | `RepositoryExtension.Execute`, `DbSetExtension` | `db.repository`, `db.save` |
  | EF migration | `ServiceCollectionExtension.AddDatabase` | `db.migration` |
  | Business services | Metadata, Git, Update, GachaLog, Achievement, User, DailyNote, game-record refresh, Plugin, Inventory, Cultivation, Backpack, game launch/package | `*.refresh` and similar |

- Span data must not contain tokens, cookies, query strings or absolute user paths. File names and
  entity names are fine; raw SQL (`db.statement`) carries parameter placeholders, not values.
- Do not wrap a wait the user controls (game process lifetime, an open dialog) in a transaction;
  start the span after the interaction, around the bounded work. Cheap synchronous commands (copy,
  navigate, filter) intentionally stay untraced.

## 6. Coding Conventions (rules, not descriptions)

- **MVVM first** — UI logic in ViewModels; code-behind only for view mechanics. No business
  decisions in `Page`/`Window` code-behind (`CODE_REVIEW.md#ARCH-04`).
- **`x:Bind` starts at a typed `DataContext`** — a view that binds its view model declares one
  shadow property in its code-behind
  (`public new FooViewModel DataContext { get => Unsafe.As<FooViewModel>(base.DataContext); set => base.DataContext = value; }`,
  with `using System.Runtime.CompilerServices;` in every such view — the getter does not use a checked cast),
  and XAML writes `{x:Bind DataContext.Bar, Mode=OneWay}`. The shadow does **not** replace the
  dependency property: `DataContext` is still the DP, so one-way tracking keeps working through
  `RegisterPropertyChangedCallback(DataContextProperty)` and `DataContext` may be assigned later
  (pages assign it in `Loading`). Never write `x:Bind ((vm:Type)DataContext).Bar` and never bind the
  view model through `{Binding}` — the cast is per binding-site noise that this property removes.
  (Element casts such as `((PivotItem)Pivot.SelectedItem).Tag` are a different case and stay.)
  The property **cannot** move into a generic base such as `ScopedPage<TViewModel>`: the XAML root
  tag *is* the generated partial's base-class declaration, so a code-behind base other than the tag
  fails with `CS0263`, and WinUI XAML has no `x:TypeArguments` to spell `ScopedPage<FooViewModel>`
  in the tag (verified; generic base members are also invisible to `x:Bind`).
  A **source generator** cannot emit it either: `x:Bind` resolves members of the x:Class root from a
  type snapshot that excludes generator output, so `{x:Bind Vm.Bar}` fails with `WMC1110 … not found
  on type '<View>'` while the same member on the *view model* type resolves fine (verified on a
  throwaway WinUI project; a build-time `*.g.cs` written into `obj` and added to `@(Compile)` does
  work, but that extra build step was judged not worth it — the 30 hand-written lines stay).
- **Async for I/O**, no UI-thread blocking, no `.Result`/`.Wait()` without a timeout.
- **Replacing a persisted collection is parse-first and transactional** — build the complete new
  row set first, then swap it in one transaction
  ([`BackpackRepository.ReplaceBackpackItemRangeByArchiveId`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Service/Backpack/BackpackRepository.cs)
  is the template). Never delete and insert through separate scopes: a failure in between leaves the
  user with an empty or partial collection and no error. A refresh that replaces stored data must
  also return a truthful result when its source cannot be read — `RefreshByEmbeddedYae` parses the
  Yae packet first and returns `false` (UI warning, old archive intact) instead of persisting a
  partial parse (review N3).
- **Guard clauses** — `ArgumentNullException.ThrowIfNull(x)` (237 uses) and
  `Verify.Operation(condition, "why")` (14 uses; `Verify`/`Requires` come from
  `Microsoft.VisualStudio.Validation` via `global using Microsoft;`). Prefer these over `!`,
  which the generator-side analyzer `SH007` also rejects.
- **Exceptions** — app-specific failures go through
  [`HutaoException`](src/Snap.Hutao.Remastered/Snap.Hutao.Remastered/Core/ExceptionService/HutaoException.cs)
  helpers: `HutaoException.Throw`, `ThrowIf`, `ThrowIfNot`, `InvalidOperation`, `IO`,
  `OperationCanceled`, `Argument`, `InvalidCast`, `UnauthorizedAccess`. `catch` must log, report or
  rethrow — a bare `catch { }` is a review blocker (`CODE_REVIEW.md#BUG-19`).
- **Nullability** — enabled and enforced by the compiler; use
  `[NotNullWhen(true)]`/`[MaybeNull]`/`[field: MaybeNull]` rather than `!`.
- **No `var` in the main application project** — the WinUI app project (`Snap.Hutao.Remastered`) strictly
  bans the `var` keyword. Declare the explicit type for every local, `foreach` element, `using`
  declaration, tuple deconstruction and lambda parameter; do not rely on type inference. This applies to
  the app's production code and its XAML code-behind. The test project and the tool/generation projects
  (`Snap.Hutao.Database.Model`, `Snap.Hutao.Database.Schema`, the EF compiled-model output,
  `MetadataBuilder`, `Snap.Hutao.Plugin.SDK` tooling, etc.) are **allowed** to use `var`.
- **Analyzer discipline** — `EnforceCodeStyleInBuild=true` is set in the **app csproj only**
  (not in the test project). There is no `TreatWarningsAsErrors`, and `.editorconfig` leaves almost
  every rule at `suggestion`/`none`, so the build being green does **not** mean the analyzers agree.
  Therefore: do not introduce new warnings, and **do not add `[SuppressMessage]` / `#pragma`
  suppressions** — 171 + 90 already exist (`CODE_REVIEW.md#ENG-03`). If you must suppress, add a
  real `Justification` (`SA1404` is disabled, so this is by convention, not by analyzer).
- **Generated code is generated** — DI registrations, constructors, command properties, observable
  properties, resx accessors and dependency properties come from the source generator. Never
  hand-write what a generator produces, and never edit files under `obj/`.
- **Visibility** — use the narrowest visibility that works. `public` is required only where it is
  genuinely part of a contract: documented external contracts, XAML-facing types, and members bound from
  XAML. For implementation details, `internal`/`private` are acceptable and preferred (the
  generator's `SH001` even demands `internal` for non-contract types).
  **Never perform a repository-wide visibility rewrite** — the last one (a single commit touching
  2017 files) produced the rename damage tracked by `CODE_REVIEW.md#BUG-10` and 12 `SH001`
  suppressions.
- **`unsafe`** is allowed for Win32 interop and hot paths only; keep it inside a small, documented
  API surface.
- **Public API naming** — identifiers must read as English words. `public` must never appear inside
  an identifier; that is the `BUG-10` rename damage (the former `Readpublic`/`WritepublicAsync`/
  `InitializepublicAsync` names now read `ReadInternal`/`WriteInternalAsync`/
  `InitializeInternalAsync`). When refactoring implementation helpers, prefer a descriptive suffix
  (`Internal`, `Core`, `Async`) over a visibility keyword.

## 7. Working in This Repo

- **Branches** — `dev` is the integration branch and the target for all PRs (local and
  `origin/dev` exist; `alpha.yml` builds `dev` and PRs into `dev`, `canary.yml` builds everything
  except `main`/`release`/`dependabot/**`). Canary uses `scripts/PrepareCanarySource.ps1` to merge
  the exact triggering commit and other open, non-draft PR branches from this repository into
  `dev`; it verifies trigger ancestry and records the compiled source commit in the run summary.
  A feature-branch push is included even before its PR exists. `main` is the default/release branch; do not open PRs
  against `main`. `backup`/`main-backup` are archival.
- **Ignore build output** — `bin/`, `obj/`, `TestResults/` and the stray
  `src/Snap.Hutao.Remastered/{Snap.Hutao.Plugin.SDK,TestPlugin}/{bin,obj}` directories are
  artifacts, not sources.
- **Validate before proposing** — build the solution, run `dotnet test`, and smoke-test the feature
  in the app (F5 or the built exe). State explicitly what you did and did not run.
- **Keep edits scoped** — one `CODE_REVIEW.md` ID per PR where practical; reference it in the PR
  description (`Refs BUG-03`) and link issues with `Fixes #123`.
- **Do not** change `.appxmanifest` capabilities, downgrade the SDK/`LangVersion`, reintroduce a
  `global.json` SDK pin (see §1), or replace existing services with new singletons/global state.
- **Documentation is part of the change** — if you change a fact this file asserts (framework
  version, branch, attribute, command name, threshold), update this file in the same PR, and append
  a row to `CODE_REVIEW.md` §14.

## 8. Known drift & TODO

Reality that does **not** match the rules above. Every entry is deliberate debt with its tracking
ID — do not "fix" these by documenting them as if they were intended.

| # | Drift | Where | ID |
|---|---|---|---|
| 1 | `IMetadataServiceInitialization.InitializepublicAsync` is a mechanical-rename artifact; the target name is `InitializeAsync` (public API change → next major) | `Service/Metadata/IMetadataServiceInitialization.cs`, callers in `MetadataService`, `LegacyMetadataService`, `AppActivation`, `MainViewModel` | BUG-10 |
| 2 | Same rename damage in the Zstandard streams: `Readpublic`, `ReadpublicAsync`, `Writepublic`, `WritepublicAsync`, `Flushpublic`, `FlushpublicAsync` → `*Core`/`*Async` | `Core/IO/Compression/Zstandard/*` | BUG-10 |
| 3 | Repository-wide `internal` removal (0 occurrences left) + 12 `SH001` suppressions; `public` was mandated uniformly, which is what caused #1/#2 | whole repo | BUG-10 |
| 4 | Two ViewModel lifecycle state machines (`ViewModel` vs `ViewModelSlim`), derived classes assign `IsInitialized` on their own | `ViewModel/Abstraction/*` | ARCH-03 |
| 5 | Analyzer severities are advisory: 54 `suggestion`, 18 `none`, 2 `warning`, **0** `error`; no `TreatWarningsAsErrors`/`AnalysisLevel`; `NoWarn` swallows `CA2012`; `SA1404` disabled | `src/Snap.Hutao.Remastered/.editorconfig`, app csproj | ENG-01, ENG-02 |
| 6 | Test project cannot reference the app (0 `ProjectReference`, explicit source links, TFM `net11.0` vs `net11.0-windows…`) | `Snap.Hutao.Remastered.Test.csproj` | BUG-02 |
| 7 | Manifest allows Windows 10 `10.0.19041.0` while the public support statement says Windows 10 22H2 (Jan-2025) / Windows 11 22H2 — reconcile one of the two | `Package*.appxmanifest`, project docs site | — |
| 8 | No CI quality gate: none of the 8 workflows runs `dotnet test` or `dotnet format --verify-no-changes` | `.github/workflows/` | ENG-05 |
| 11 | Dead code / stale config: `build.cake` targets a non-existent `.sln`, commented-out `#pragma` block in `Web/Hoyolab/SaltConstants.cs`; the 396-line `LegacyMetadataService` was removed with the metadata provider rework (its part of ENG-08 is resolved) | `build.cake`, `Web/Hoyolab/SaltConstants.cs` | ENG-08 |
| 12 | Normal builds do not emit generator source copies; `AotAnalysis=true` enables diagnostics only, without another generated-source output tree | app csproj | ENG-09 |
| 13 | 171 `[SuppressMessage]` + 90 `#pragma warning disable`, several without `Justification` | repo-wide | ENG-03 |
| 14 | Hard-coded Chinese UI text still present in `.cs` string literals and XAML attribute values (`TestPage`, `LaunchGamePage` worst) and no gate against new ones | repo-wide | LOC-01/02/03 |
| 15 | `ScopedPage` creates its `IServiceScope` only on the first `Loading` (handler unsubscribed) and disposes a `CancellationTokenSource` field it keeps handing out — a second activation throws | `UI/Xaml/Control/ScopedPage.cs` | BUG-05 |
| 16 | Legacy scope plumbing: 272 constructors/partial ctors take `IServiceProvider`, 171 `CreateScope()` calls, 4 `*ScopeContext` bags, 12 `Ioc.Default` uses | repo-wide | ARCH-01, ARCH-02 |
| 17 | `.github/copilot-instructions.md` and `CONTRIBUTING.md` had pre-rename paths / wrong branch names (`src/Snap.Hutao`, `Snap.Hutao.sln`, `develop`, `dev-master`); corrected on 2026-10-11, keep them in sync | `.github/copilot-instructions.md`, `CONTRIBUTING.md` | ENG-10 |

## 9. Changelog of this document

| Date | Change |
|---|---|
| 2026-12-19 | Added game launch preset configs (#422): `launch_game_preset_config` stores named snapshots (`LaunchGamePresetConfig.SettingsJson`) mirrored after the backpack reliquary score config flow (`IsActive`, `InnerId`, repository/service CRUD and preset dialog). Presets cover only display/performance/window/platform/touch/injection settings; changing one of those launch options auto-saves the active preset (`LaunchGamePresetSettings.Subscribe`). The launch page preset combo applies a saved snapshot immediately and the gear dialog supports new/delete/apply. Added migration `20261219021228_AddLaunchGamePresetConfig` (49 migrations, 26 database entities) and regenerated the database SQL/catalog/model. |
| 2026-12-17 | Added `UnknownMetadata` stand-ins (§5.5): `GetAvatar`/`GetWeapon`/`GetMaterial` no longer throw for ids newer than the metadata, and the direct `IdAvatarMap`/`IdWeaponMap` lookups for game or Hutao-server ids in 我的角色, wish history, 深境螺旋, 幻想真境剧诗, 养成计划 and team statistics go through them. Unknown wish items keep the id the game sends (issue #457). |
| 2026-12-12 | The proto metadata bundle cache now expires after 21 days instead of 7 (`MetadataBundleConstants.MaxCacheAge`), so an offline client keeps a validated bundle for half a normal 42-day version cycle before it is removed and the source falls back to Git. §5.5 updated. |
| 2026-12-11 | Fixed the Dependabot NuGet entry point in `.github/dependabot.yml`: `directory` pointed at the pre-rename path `/src/Snap.Hutao` (no such directory, so no NuGet updates ran) and now points at `/src/Snap.Hutao.Remastered`, which contains `Snap.Hutao.Remastered.slnx`; removed the resolved drift row from §8. |
| 2026-12-05 | Generalized the Native AOT XAML connector rule in §5.3 beyond wiki views: a `DataTemplate` root must stay a framework type (wrap a custom root in a single-child `Grid`), and properties bound on custom controls use classic `{Binding}` with generated bindable accessors. Fixes the 幽境危战 page crash (#435, Sentry `SNAP-HUTAO-REMASTERED-16Z`). |
| 2026-12-05 | Inner-loop builds no longer run ReadyToRun. `PublishReadyToRun` now defaults to `false` in the csproj, so `dotnet build`, F5/MSIX deploy and the MSIX `GetPackagingOutputs` optimization path skip crossgen; Cake publish paths already pass `/p:PublishReadyToRun=true` (`build-runtime.cake`), and Native AOT passes `false`. Measured on this repo: removes ~14 s from a one-file incremental build and ~2 min from a cold R2R cache rebuild. `Build/ReadyToRun.targets` still copies R2R images to `bin` whenever the property is explicitly `true`. |
| 2026-12-05 | The native toggle switch appearance regains the drag interaction that disappeared when the glass `ToggleButton` template replaced the native `ToggleSwitch` (#432): `MaterialNativeToggleSwitchTemplate` now overlays a `NativeSwitchThumb` and `NativeToggleSwitchDrag` moves the knob with the drag and toggles `IsOn` past the midpoint. `DraggingOff`/`DraggingOn` repeat the resting appearance without the knob storyboard so the direct translation is not held back; plain taps still toggle through the thumb's `Tapped` event. |
| 2026-12-05 | Root-caused the empty backpack 养成道具/任务 tabs in the producer: the published bundle wrote materials flat, while the client reads a material as a `DisplayItem` sub-message and silently dropped the flat `material_type` (every material = `MATERIAL_NONE`). `MetadataBuilder` now nests `Material` under `DisplayItem` (field 100) and `AvatarBaseValue`/`MonsterBaseValue` under a shared `BaseValue` contract (100/101), which also restores the monster 抗性 values; all 15 `.hutaobin` bundles were regenerated. No client code change was needed. |
| 2026-12-05 | The guide now decides the image preload step from the snapshot alone: `GuideNavigation.ShouldPreloadResources(bool hasBundledImages)` returns `!hasBundledImages`, so an MSIX or development build without a valid `BundledImages` snapshot also shows the category ZIP preload instead of always skipping. `StaticResourceOptions.BundledImagesDescription` uses the "not included" text for every build without a snapshot, and the now-unused `ViewGuideBundledImagesOnDemand` resource was removed from all 15 resx files. |
| 2026-12-05 | Bundled image snapshots are now opt-in in CI: the four build workflows pass `vars.BUNDLED_IMAGES_ENABLE` to `Get-BundledImages.ps1`, which returns without bundling unless the value is `1`; the three `BUNDLED_IMAGES_*` variables are only read when the switch is on. Documented in the [bundled image distribution guide](https://snaphutaorp.org/en/development/maintainers/bundled-images). |
| 2026-11-29 | Proto metadata startup is now version-aware: `GenshinVersionSchedule` computes the current game version from local time (explicit non-42-day starts through 7.2, 42-day extrapolation afterwards). `ProtoMetadataProvider` maps a matching cached bundle immediately and refreshes its ETag in the background, reloading the bundle and clearing derived caches when a download arrives; a mismatched cached bundle waits for the check and is then loaded even if it still does not match. `HttpMetadataBundleSource` now exposes local lookup and a serialized `SynchronizeAsync` with optional activity reporting, and codec reads allow the background atomic replacement. |
| 2026-11-29 | Inno Setup no longer bundles or installs the Visual C++ Redistributable: removed `VC_redist.x64.exe` (and its `IsVCInstalled`/`InitializeSetup` install flow) from `Installer/installer.iss`, deleted the tracked binary, and dropped the `VC Redist` download task from all three Cake scripts. |
| 2026-11-29 | Fixed WikiAvatar namecard protobuf contract by matching producer and client inheritance layouts: `AvatarNameCard` inherits `NameDescription`, the base owns fields 1–2, and `ProtoInclude(100, AvatarNameCard)` carries subtype fields 3–4 in a nested message. Verified the producer-to-client bundle round trip for all four fields. Namecard `CachedImage`/`ItemIcon` use classic bindings backed by generated WinRT property accessors to avoid Native AOT connector casts. |
| 2026-11-28 | Fixed the recurring Native AOT wiki grid crash (#389): the generated `WikiAvatarPage_obj4_Bindings.Connect` cast its bound custom `ItemIcon`, so avatar/weapon/monster grid templates now use classic bindings on `ItemIcon` and retain compiled bindings on framework elements. Added generated WinRT bindable-property accessors for the exact model properties those bindings read, avoiding reflection fallback. The three wiki `SettingsExpander` item templates also use classic bindings while keeping `SettingsCard` roots, avoiding both the custom-control connector cast and the `Grid`-root style exception; documented the rule in §5.3. |
| 2026-11-28 | Proto metadata bundle now refreshes with Cloudflare ETag validation (`If-None-Match` / `304`), persists the ETag beside the atomically validated bundle, expires cache entries after 7 days since successful validation/download, retains unexpired cache on refresh failures, and limits cached refreshes to 30 seconds. |
| 2026-11-22 | Split metadata into `IMetadataProvider` (keyed Git/Proto providers) and the `IMetadataService` manager, added the proto bundle source (codec, HTTP bundle source, 30 category adapters, `MetadataCache` with generation-based `ClearCache`, source switching/fallback/network retry), vendored the `uint32` schema with committed generated C#, and deleted `LegacyMetadataService`; §5.5 rewritten, §8 #11 updated. |
| 2026-11-10 | Replaced runtime EF migrations with generated versioned SQL and an atomic, history-validating SQLite upgrade runner; added source fingerprint checks, EF-created legacy database parity verification, and an actual Native AOT database test project. EF model/query work remains separate. |
| 2026-11-10 | Replaced cloned per-context JSON options and the hidden reflection retry with a shared generated resolver chain; preserved resolver errors and first-use freezing, registered dictionary/legacy list roots, source-linked their real contexts, and documented the AOT branch's removed plugin scope and validation limits. |
| 2026-11-08 | Added Sentry performance instrumentation (§5.9): every page load and the startup named-pipe redirect start a transaction, and HTTP, SQL, repository/save, EF migration, metadata/git/update/gacha/achievement/user/daily-note/record/plugin/inventory/cultivation/backpack/game-launch/game-package work is captured as nested spans through `SentrySpanScope`; documented the transaction-vs-child policy and the "no user-controlled waits in a transaction" rule. |
| 2026-11-08 | All 30 typed `DataContext` shadow properties in the binding views read the base dependency property through `Unsafe.As<T>` instead of a checked `(T)base.DataContext` cast, and every such view imports `System.Runtime.CompilerServices`; documented in §6. |
| 2026-11-08 | `MaterialCardButton` no longer copies the host's resolved `Foreground` onto its inner buttons as a local value; it forwards only a caller-defined color and otherwise clears the local value, so home-card text keeps `ButtonForeground`'s theme expression instead of the application theme captured at construction (black text on dark cards). Documented the rule in §5.3. |
| 2026-11-08 | Added per-domain generated JSON contexts (`InterProcessJsonContext`, `UserJsonContext`, `UigfJsonContext`, …) composed by `JsonSerializeContexts`, plus the `JsonSerialize` AOT facade; migrated the remaining direct `JsonSerializer` reflection call sites, made `JsonSerialize` consult generated contexts directly and `JsonOptions.Default` keep the reflection resolver, and linked `JsonSerialize.cs` into the test project. |
| 2026-10-31 | Removed the `global.json` SDK pin (`chore: do not use global.json to control dotnet version`) and dropped TODO #18: the build uses the installed .NET 11 SDK, CI installs major `11`, and §1/§2/§7 now forbid reintroducing a pin. |
| 2026-10-31 | Restored the pre-rename names `InitializeInternalAsync` (metadata initialization) and `ReadInternal`/`WriteInternal`/`FlushInternal` (Zstandard streams), removed TODOs #1/#2 and renumbered the drift table; §5.5 no longer records the rename defect. |
| 2026-10-31 | Restored the `ContentControlThemeFontFamily` / `PivotHeaderItemFontFamily` → `MiSans` aliases and the MiSans fallback in `CascadiaMonoAndMiSans` that the 2026-10-24 material rewrite deleted; documented in §5.3 that those aliases are the only thing that makes framework control content MiSans. |
| 2026-10-25 | Kept captured material appearance across unload/reload (`ConditionalWeakTable`) and ignored stale `Unloaded` events; removed the ToggleButton border/padding from the native toggle-switch template and bound its header through the control's Content alias; gave the native toggle its own element names and restored the knob `TranslateTransform` slide animation; made native styles stop overriding `FontFamily`; synchronized both `MaterialSwap` slider instances in the reliquary score dialog; neutralized `PointerMotionHelper` scale/translation and pointer lighting in the native material and restored them on glass; documented all of it in §5.3. |
| 2026-10-24 | Backpack refresh now parses before it writes, reports a parse failure as `false` (warning + untouched archive) instead of success, and replaces stored items in one transaction; documented the parse-first/transactional rule in §6 (review N3). |
| 2026-10-24 | Plugin enable/disable now commits after the plugin hook (`OnEnable`/`OnDisable` → package move → `IsEnabled`), and every `PluginInfo` observable write goes through a main-thread helper; documented the contract in §5.6 (review N1). |
| 2026-10-24 | Replaced the cwc:SwitchPresenter material trees (317 blocks) with single glass instances plus MaterialAppearance/MaterialNative.xaml style-and-background switching; MaterialSwap for slider/password/search; documented the glass-brush, caller-background and ToggleSwitch/behavior rules in §5.3. |
| 2026-10-24 | Removed the 921 `x:Bind ((vm:Type)DataContext)` casts: every binding view now declares one typed `DataContext` shadow property (§6); documented that `DataContext` stays a dependency property so one-way tracking is unchanged. |
| 2026-10-20 | Enabled default R2R for Debug and Release; connected the SDK-selected images to local runnable output and MSIX deployment, switched all Cake packaging inputs to publish output, and added final-image header validation. |
| 2026-10-20 | Separated JSON wire policy from reflection, added generated infrastructure/metadata collection contracts, static enum converters, typed ID/HTTP metadata APIs, and finite cultivation navigation. |
| 2026-10-20 | Adopted source-generated settings/database JSON and EF's compiled model; preserved plugin/script support, storage formats, and migrations. Removed extra experiment scripts; retained optional AOT diagnostics. |
| 2026-10-18 | Document Canary's explicit trigger-commit merge, ancestry verification and compiled-source summary, including pushes made before a PR exists. |
| 2026-10-18 | Recounted source-linked production files and test methods after adding account-initialization thread-affinity regression tests; documented their explicit Windows dependency doubles. |
| 2026-10-11 | Full "spec vs reality" audit (`CODE_REVIEW.md#ENG-10`): .NET 10→11, `[RelayCommand]`→`[Command("…")]`, observable partial properties, both ViewModel base classes, `develop`→`dev`, accurate `RetryHttpHandler` semantics, plugin/ALC section, DI attribute matrix, localization mechanism, build quirks, test-project caveat, visibility rule rewritten, §8 Known drift added. |
