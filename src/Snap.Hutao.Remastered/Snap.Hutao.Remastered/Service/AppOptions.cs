// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.
// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml;
using Snap.Hutao.Remastered.Core.Property;
using Snap.Hutao.Remastered.Core.Setting;
using Snap.Hutao.Remastered.Model;
using Snap.Hutao.Remastered.Service.Abstraction;
using Snap.Hutao.Remastered.Service.BackgroundImage;
using Snap.Hutao.Remastered.Service.BackgroundMediaPlayer;
using Snap.Hutao.Remastered.UI.Xaml.Control.Theme;
using Snap.Hutao.Remastered.UI.Xaml.Media.Backdrop;
using Snap.Hutao.Remastered.Web.Bridge;
using Snap.Hutao.Remastered.Web;
using Snap.Hutao.Remastered.Web.Hoyolab;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;

namespace Snap.Hutao.Remastered.Service;

[Service(ServiceLifetime.Singleton)]
public sealed partial class AppOptions : DbStoreOptions
{
    private readonly IServerDomainService serverDomain;

    [GeneratedConstructor(CallBaseConstructor = true)]
    public partial AppOptions(IServiceProvider serviceProvider);

    public static bool NotifyIconCreated { get => XamlApplicationLifetime.NotifyIconCreated; }

    public Lazy<ImmutableArray<NameValue<ElementTheme>>> LazyElementThemes { get; } = new(static () =>
    [
        new(SH.CoreWindowThemeLight, Microsoft.UI.Xaml.ElementTheme.Light),
        new(SH.CoreWindowThemeDark, Microsoft.UI.Xaml.ElementTheme.Dark),
        new(SH.CoreWindowThemeSystem, Microsoft.UI.Xaml.ElementTheme.Default),
    ]);

    public Lazy<ImmutableArray<NameValue<Region>>> LazyRegions { get; } = new(static () =>
    {
        Debug.Assert(XamlApplicationLifetime.CultureInfoInitialized);
        return KnownRegions.Value;
    });

    public Lazy<ImmutableArray<NameValue<TimeSpan>>> LazyCalendarServerTimeZoneOffsets { get; } = new(static () =>
    {
        Debug.Assert(XamlApplicationLifetime.CultureInfoInitialized);
        return KnownServerRegionTimeZones.Value;
    });

    public ImmutableArray<NameValue<BackdropType>> BackdropTypes { get; } = ImmutableCollectionsNameValue.FromEnum<BackdropType>(type => type >= 0);

    public ImmutableArray<NameValue<ControlMaterial>> ControlMaterials { get; } =
    [
        new(SH.ViewPageSettingControlMaterialDefault, UI.Xaml.Control.Theme.ControlMaterial.Default),
        new(SH.ViewPageSettingControlMaterialLiquidGlass, UI.Xaml.Control.Theme.ControlMaterial.LiquidGlass),
    ];

    public ImmutableArray<NameValue<BackgroundImageType>> BackgroundImageTypes { get; } = ImmutableCollectionsNameValue.FromEnum<BackgroundImageType>(type => type.GetLocalizedDescription(SH.ResourceManager, CultureInfo.CurrentCulture) ?? string.Empty);

    public ImmutableArray<NameValue<BackgroundMediaType>> BackgroundMediaTypes { get; } = ImmutableCollectionsNameValue.FromEnum<BackgroundMediaType>(type =>
        type switch
        {
            BackgroundMediaPlayer.BackgroundMediaType.None => SH.ViewPageSettingBackgroundMediaNone,
            BackgroundMediaPlayer.BackgroundMediaType.LocalFolder => SH.ViewPageSettingBackgroundMediaLocalFolder,
            BackgroundMediaPlayer.BackgroundMediaType.OfficialLauncher => SH.ViewPageSettingBackgroundMediaOfficialLauncherVideo,
            _ => string.Empty
        });

    public ImmutableArray<NameValue<BridgeShareSaveType>> BridgeShareSaveTypes { get; } = ImmutableCollectionsNameValue.FromEnum<BridgeShareSaveType>(type => type.GetLocalizedDescription(SH.ResourceManager, CultureInfo.CurrentCulture) ?? string.Empty);

    public ImmutableArray<NameValue<ServerDomainMode>> ServerDomainModes { get; } = ImmutableCollectionsNameValue.FromEnum<ServerDomainMode>(mode => mode.GetLocalizedDescription(SH.ResourceManager, CultureInfo.CurrentCulture) ?? string.Empty);

    public ImmutableArray<NameValue<LastWindowCloseBehavior>> LastWindowCloseBehaviors { get; } = ImmutableCollectionsNameValue.FromEnum<LastWindowCloseBehavior>(static @enum => @enum.GetLocalizedDescription(SH.ResourceManager, CultureInfo.CurrentCulture) ?? string.Empty);

    [field: MaybeNull]
    public IObservableProperty<bool> IsEmptyOverviewVisible { get => field ??= CreateProperty(SettingKeys.IsEmptyOverviewVisible, false); }

    [field: MaybeNull]
    public IObservableProperty<bool> IsEmptyHistoryWishVisible { get => field ??= CreateProperty(SettingKeys.IsEmptyHistoryWishVisible, false); }

    [field: MaybeNull]
    public IObservableProperty<bool> IsUnobtainedWishItemVisible { get => field ??= CreateProperty(SettingKeys.IsUnobtainedWishItemVisible, false); }

    [field: MaybeNull]
    public IObservableProperty<BackdropType> BackdropType { get => field ??= CreateProperty(SettingKeys.SystemBackdropType, UI.Xaml.Media.Backdrop.BackdropType.Mica); }

    [field: MaybeNull]
    public IObservableProperty<ElementTheme> ElementTheme { get => field ??= CreateProperty(SettingKeys.ElementTheme, Microsoft.UI.Xaml.ElementTheme.Default); }

    [field: MaybeNull]
    public IObservableProperty<ControlMaterial> ControlMaterial
    {
        get
        {
            if (field is null)
            {
                field = CreateProperty(SettingKeys.ControlMaterial, UI.Xaml.Control.Theme.ControlMaterial.Default)
                    .WithValueChangedCallback(OnControlMaterialChanged, this);
                OnControlMaterialChanged(field.Value, this);
            }

            return field;
        }
    }

    private static void OnControlMaterialChanged(ControlMaterial material, AppOptions appOptions)
    {
        // System backdrops leave stale pixels beneath liquid glass. Also
        // normalize a persisted glass selection before applying it at startup.
        BackdropOverrideState<BackdropType> previous = new(appOptions.IsGlassBackdropOverrideActive.Value, appOptions.BackdropBeforeGlass.Value, appOptions.BackdropType.Value);
        BackdropOverrideState<BackdropType> next = previous.Select(material is UI.Xaml.Control.Theme.ControlMaterial.LiquidGlass, UI.Xaml.Media.Backdrop.BackdropType.None);
        if (next != previous)
        {
            appOptions.BackdropBeforeGlass.Value = next.Previous;
            appOptions.IsGlassBackdropOverrideActive.Value = next.IsActive;
            appOptions.BackdropType.Value = next.Current;
        }
    }

    [field: MaybeNull]
    private IObservableProperty<bool> IsGlassBackdropOverrideActive { get => field ??= CreateProperty("GlassBackdropOverrideActive", false); }

    [field: MaybeNull]
    private IObservableProperty<BackdropType> BackdropBeforeGlass { get => field ??= CreateProperty("BackdropBeforeGlass", UI.Xaml.Media.Backdrop.BackdropType.None); }

    [field: MaybeNull]
    public IObservableProperty<BackgroundImageType> BackgroundImageType { get => field ??= CreateProperty(SettingKeys.BackgroundImageType, BackgroundImage.BackgroundImageType.None); }

    [field: MaybeNull]
    public IObservableProperty<string> BackgroundImagePath { get => field ??= CreateProperty(SettingKeys.BackgroundImagePath, string.Empty); }

    [field: MaybeNull]
    public IObservableProperty<BackgroundMediaType> BackgroundMediaType { get => field ??= CreateProperty(SettingKeys.BackgroundMediaType, BackgroundMediaPlayer.BackgroundMediaType.None); }

    [field: MaybeNull]
    public IObservableProperty<string> BackgroundMediaPath { get => field ??= CreateProperty(SettingKeys.BackgroundMediaPath, string.Empty); }

    [field: MaybeNull]
    public IObservableProperty<bool> IsBackgroundMediaMuted { get => field ??= CreateProperty(SettingKeys.IsBackgroundMediaMuted, true); }

    [field: MaybeNull]
    public IObservableProperty<bool> IsBackgroundMediaLooping { get => field ??= CreateProperty(SettingKeys.IsBackgroundMediaLooping, true); }

    [field: MaybeNull]
    public IObservableProperty<Region> Region { get => field ??= CreatePropertyForStructUsingCustom(SettingKeys.AnnouncementRegion, Web.Hoyolab.Region.CNGF01, Web.Hoyolab.Region.FromRegionString, Web.Hoyolab.Region.ToRegionString); }

    [field: MaybeNull]
    public IObservableProperty<string> GeetestCustomCompositeUrl { get => field ??= CreateProperty(SettingKeys.GeetestCustomCompositeUrl, string.Empty); }

    [field: MaybeNull]
    public IObservableProperty<int> DownloadSpeedLimitPerSecondInKiloByte { get => field ??= CreateProperty(SettingKeys.DownloadSpeedLimitPerSecondInKiloByte, 0); }

    [field: MaybeNull]
    public IObservableProperty<BridgeShareSaveType> BridgeShareSaveType { get => field ??= CreateProperty(SettingKeys.BridgeShareSaveType, Web.Bridge.BridgeShareSaveType.CopyToClipboard); }

    [field: MaybeNull]
    public IObservableProperty<ServerDomainMode> ServerDomainMode
    {
        get
        {
            if (field is null)
            {
                ServerDomainMode initial = UnsafeLocalSetting.Get(SettingKeys.ServerDomainMode, Web.ServerDomainMode.Primary);
                field = new ObservablePropertyValueChangedCallbackWrapper<ServerDomainMode, AppOptions>(new ObservableProperty<ServerDomainMode>(initial), OnServerDomainModeChanged, this);
                serverDomain.SetMode(initial);
            }

            return field;
        }
    }

    private static void OnServerDomainModeChanged(ServerDomainMode mode, AppOptions appOptions)
    {
        appOptions.serverDomain.SetMode(mode);
        UnsafeLocalSetting.Set(SettingKeys.ServerDomainMode, mode);
    }

    [field: MaybeNull]
    public IObservableProperty<TimeSpan> CalendarServerTimeZoneOffset { get => field ??= CreatePropertyForStructUsingCustom(SettingKeys.CalendarServerTimeZoneOffset, ServerRegionTimeZone.CommonOffset, TimeSpan.Parse, static v => v.ToString()); }

    [field: MaybeNull]
    public IObservableProperty<LastWindowCloseBehavior> LastWindowCloseBehavior { get => field ??= CreateProperty(SettingKeys.LastWindowCloseBehavior, Service.LastWindowCloseBehavior.EnsureNotifyIconCreated); }

    [field: MaybeNull]
    public IObservableProperty<bool> IsNotifyIconBackgroundHintEnabled { get => field ??= CreateProperty(SettingKeys.IsNotifyIconBackgroundHintEnabled, true); }

    [field: MaybeNull]
    public IObservableProperty<bool> AutoRestartAsAdmin { get => field ??= CreateProperty(SettingKeys.AutoRestartAsAdmin, false).WithValueChangedCallback(OnAutoRestartAsAdminChanged, this); }

    [field: MaybeNull]
    public IObservableProperty<bool> IsStartupEnabled { get => field ??= CreateProperty(SettingKeys.StartupEnabled, false); }

    [field: MaybeNull]
    public IObservableProperty<bool> IsStartupAsAdminEnabled { get => field ??= CreateProperty(SettingKeys.StartupAsAdminEnabled, false); }

    private static void OnAutoRestartAsAdminChanged(bool isAdminRestart, AppOptions appOptions)
    {
        // When AutoRestartAsAdmin is set to True, automatically set IsStartupAsAdminEnabled to True
        if (isAdminRestart && !appOptions.IsStartupAsAdminEnabled.Value)
        {
            appOptions.IsStartupAsAdminEnabled.Value = true;
        }
        // When AutoRestartAsAdmin is set to False, do NOT automatically change IsStartupAsAdminEnabled

        // Sync to LocalSetting so AdministratorRestart.ShouldRestart() can read it on next startup.
        // Startup runs before DI/SQLite is initialized, so it can only read from LocalSetting (file/registry).
        LocalSetting.Set(SettingKeys.AutoRestartAsAdmin, isAdminRestart);
    }

}
