// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.Text.Json;
using Snap.Hutao.Remastered.Model.Intrinsic;

namespace Snap.Hutao.Remastered.Service.Game.Preset;

/// <summary>
/// 游戏启动器预设中保存的设置快照，仅包含显示、性能、窗口、平台、触屏与注入参数。
/// 游戏路径、账号与全局联动开关不属于预设内容。
/// </summary>
public sealed class LaunchGamePresetSettings
{
    public bool AreCommandLineArgumentsEnabled { get; set; } = true;

    public bool IsFullScreen { get; set; } = true;

    public bool IsBorderless { get; set; }

    public bool IsExclusive { get; set; }

    public bool IsScreenWidthEnabled { get; set; } = true;

    public int ScreenWidth { get; set; } = 1920;

    public bool IsScreenHeightEnabled { get; set; } = true;

    public int ScreenHeight { get; set; } = 1080;

    public bool IsMonitorEnabled { get; set; } = true;

    public int MonitorIndex { get; set; }

    public bool IsPlatformTypeEnabled { get; set; }

    public PlatformType PlatformType { get; set; } = PlatformType.PC;

    public bool IsWindowsHDREnabled { get; set; }

    public bool IsIslandEnabled { get; set; }

    public bool IsSetFieldOfViewEnabled { get; set; } = true;

    public float TargetFov { get; set; } = 45f;

    public bool DisablePlayerPerspective { get; set; } = true;

    public bool DisablePlayerDiveMosaic { get; set; }

    public bool DisableFog { get; set; }

    public bool IsSetTargetFrameRateEnabled { get; set; } = true;

    public int TargetFps { get; set; } = 60;

    public bool IsBackgroundFrameRateEnabled { get; set; }

    public int BackgroundTargetFps { get; set; } = 3;

    public bool RemoveOpenTeamProgress { get; set; }

    public bool EnableInLevelClockPageSpeedUp { get; set; }

    public bool HideQuestBanner { get; set; }

    public bool DisableEventCameraMove { get; set; }

    public bool DisableShowDamageText { get; set; }

    public bool UsingTouchScreen { get; set; }

    public bool GamepadHotSwitchEnabled { get; set; }

    public bool RedirectCombineEntry { get; set; }

    public int CombineMenuHotkey { get; set; }

    public bool WeakMapCheck { get; set; }

    public bool ResinListItemId000106Allowed { get; set; } = true;

    public bool ResinListItemId000201Allowed { get; set; } = true;

    public bool ResinListItemId107009Allowed { get; set; } = true;

    public bool ResinListItemId107012Allowed { get; set; } = true;

    public bool ResinListItemId220007Allowed { get; set; } = true;

    public bool DisplayPaimon { get; set; }

    public bool DebugMode { get; set; }

    public bool HidePlayerInfo { get; set; }

    public bool HideGrass { get; set; }

    public bool FastSkipTalk { get; set; }

    public bool RedirectCatherine { get; set; }

    public bool LegacyPaimonMenu { get; set; }

    public static LaunchGamePresetSettings Capture(LaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new()
        {
            AreCommandLineArgumentsEnabled = options.AreCommandLineArgumentsEnabled.Value,
            IsFullScreen = options.IsFullScreen.Value,
            IsBorderless = options.IsBorderless.Value,
            IsExclusive = options.IsExclusive.Value,
            IsScreenWidthEnabled = options.IsScreenWidthEnabled.Value,
            ScreenWidth = options.ScreenWidth.Value,
            IsScreenHeightEnabled = options.IsScreenHeightEnabled.Value,
            ScreenHeight = options.ScreenHeight.Value,
            IsMonitorEnabled = options.IsMonitorEnabled.Value,
            MonitorIndex = options.Monitor.Value?.Value ?? 0,
            IsPlatformTypeEnabled = options.IsPlatformTypeEnabled.Value,
            PlatformType = options.PlatformType.Value,
            IsWindowsHDREnabled = options.IsWindowsHDREnabled.Value,
            IsIslandEnabled = options.IsIslandEnabled.Value,
            IsSetFieldOfViewEnabled = options.IsSetFieldOfViewEnabled.Value,
            TargetFov = options.TargetFov.Value,
            DisablePlayerPerspective = options.DisablePlayerPerspective.Value,
            DisablePlayerDiveMosaic = options.DisablePlayerDiveMosaic.Value,
            DisableFog = options.DisableFog.Value,
            IsSetTargetFrameRateEnabled = options.IsSetTargetFrameRateEnabled.Value,
            TargetFps = options.TargetFps.Value,
            IsBackgroundFrameRateEnabled = options.IsBackgroundFrameRateEnabled.Value,
            BackgroundTargetFps = options.BackgroundTargetFps.Value,
            RemoveOpenTeamProgress = options.RemoveOpenTeamProgress.Value,
            EnableInLevelClockPageSpeedUp = options.EnableInLevelClockPageSpeedUp.Value,
            HideQuestBanner = options.HideQuestBanner.Value,
            DisableEventCameraMove = options.DisableEventCameraMove.Value,
            DisableShowDamageText = options.DisableShowDamageText.Value,
            UsingTouchScreen = options.UsingTouchScreen.Value,
            GamepadHotSwitchEnabled = options.GamepadHotSwitchEnabled.Value,
            RedirectCombineEntry = options.RedirectCombineEntry.Value,
            CombineMenuHotkey = options.CombineMenuHotkey.Value,
            WeakMapCheck = options.WeakMapCheck.Value,
            ResinListItemId000106Allowed = options.ResinListItemId000106Allowed.Value,
            ResinListItemId000201Allowed = options.ResinListItemId000201Allowed.Value,
            ResinListItemId107009Allowed = options.ResinListItemId107009Allowed.Value,
            ResinListItemId107012Allowed = options.ResinListItemId107012Allowed.Value,
            ResinListItemId220007Allowed = options.ResinListItemId220007Allowed.Value,
            DisplayPaimon = options.DisplayPaimon.Value,
            DebugMode = options.DebugMode.Value,
            HidePlayerInfo = options.HidePlayerInfo.Value,
            HideGrass = options.HideGrass.Value,
            FastSkipTalk = options.FastSkipTalk.Value,
            RedirectCatherine = options.RedirectCatherine.Value,
            LegacyPaimonMenu = options.LegacyPaimonMenu.Value,
        };
    }

    public static void Subscribe(LaunchOptions options, PropertyChangedEventHandler handler)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(handler);

        INotifyPropertyChanged[] properties =
        [
            options.AreCommandLineArgumentsEnabled,
            options.IsFullScreen,
            options.IsBorderless,
            options.IsExclusive,
            options.IsScreenWidthEnabled,
            options.ScreenWidth,
            options.IsScreenHeightEnabled,
            options.ScreenHeight,
            options.IsMonitorEnabled,
            options.Monitor,
            options.IsPlatformTypeEnabled,
            options.PlatformType,
            options.IsWindowsHDREnabled,
            options.IsIslandEnabled,
            options.IsSetFieldOfViewEnabled,
            options.TargetFov,
            options.DisablePlayerPerspective,
            options.DisablePlayerDiveMosaic,
            options.DisableFog,
            options.IsSetTargetFrameRateEnabled,
            options.TargetFps,
            options.IsBackgroundFrameRateEnabled,
            options.BackgroundTargetFps,
            options.RemoveOpenTeamProgress,
            options.EnableInLevelClockPageSpeedUp,
            options.HideQuestBanner,
            options.DisableEventCameraMove,
            options.DisableShowDamageText,
            options.UsingTouchScreen,
            options.GamepadHotSwitchEnabled,
            options.RedirectCombineEntry,
            options.CombineMenuHotkey,
            options.WeakMapCheck,
            options.ResinListItemId000106Allowed,
            options.ResinListItemId000201Allowed,
            options.ResinListItemId107009Allowed,
            options.ResinListItemId107012Allowed,
            options.ResinListItemId220007Allowed,
            options.DisplayPaimon,
            options.DebugMode,
            options.HidePlayerInfo,
            options.HideGrass,
            options.FastSkipTalk,
            options.RedirectCatherine,
            options.LegacyPaimonMenu,
        ];

        foreach (INotifyPropertyChanged property in properties)
        {
            property.PropertyChanged += handler;
        }
    }

    public void ApplyTo(LaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.AreCommandLineArgumentsEnabled.Value = AreCommandLineArgumentsEnabled;
        options.IsFullScreen.Value = IsFullScreen;
        options.IsBorderless.Value = IsBorderless;
        options.IsExclusive.Value = IsExclusive;
        options.IsScreenWidthEnabled.Value = IsScreenWidthEnabled;
        options.ScreenWidth.Value = ScreenWidth;
        options.IsScreenHeightEnabled.Value = IsScreenHeightEnabled;
        options.ScreenHeight.Value = ScreenHeight;
        options.IsMonitorEnabled.Value = IsMonitorEnabled;
        options.Monitor.Value = options.Monitors.FirstOrDefault(m => m.Value == MonitorIndex) ?? options.Monitors.FirstOrDefault();
        options.IsPlatformTypeEnabled.Value = IsPlatformTypeEnabled;
        options.PlatformType.Value = PlatformType;
        options.IsWindowsHDREnabled.Value = IsWindowsHDREnabled;
        options.IsIslandEnabled.Value = IsIslandEnabled;
        options.IsSetFieldOfViewEnabled.Value = IsSetFieldOfViewEnabled;
        options.TargetFov.Value = TargetFov;
        options.DisablePlayerPerspective.Value = DisablePlayerPerspective;
        options.DisablePlayerDiveMosaic.Value = DisablePlayerDiveMosaic;
        options.DisableFog.Value = DisableFog;
        options.IsSetTargetFrameRateEnabled.Value = IsSetTargetFrameRateEnabled;
        options.TargetFps.Value = TargetFps;
        options.IsBackgroundFrameRateEnabled.Value = IsBackgroundFrameRateEnabled;
        options.BackgroundTargetFps.Value = BackgroundTargetFps;
        options.RemoveOpenTeamProgress.Value = RemoveOpenTeamProgress;
        options.EnableInLevelClockPageSpeedUp.Value = EnableInLevelClockPageSpeedUp;
        options.HideQuestBanner.Value = HideQuestBanner;
        options.DisableEventCameraMove.Value = DisableEventCameraMove;
        options.DisableShowDamageText.Value = DisableShowDamageText;
        options.UsingTouchScreen.Value = UsingTouchScreen;
        options.GamepadHotSwitchEnabled.Value = GamepadHotSwitchEnabled;
        options.RedirectCombineEntry.Value = RedirectCombineEntry;
        options.CombineMenuHotkey.Value = CombineMenuHotkey;
        options.WeakMapCheck.Value = WeakMapCheck;
        options.ResinListItemId000106Allowed.Value = ResinListItemId000106Allowed;
        options.ResinListItemId000201Allowed.Value = ResinListItemId000201Allowed;
        options.ResinListItemId107009Allowed.Value = ResinListItemId107009Allowed;
        options.ResinListItemId107012Allowed.Value = ResinListItemId107012Allowed;
        options.ResinListItemId220007Allowed.Value = ResinListItemId220007Allowed;
        options.DisplayPaimon.Value = DisplayPaimon;
        options.DebugMode.Value = DebugMode;
        options.HidePlayerInfo.Value = HidePlayerInfo;
        options.HideGrass.Value = HideGrass;
        options.FastSkipTalk.Value = FastSkipTalk;
        options.RedirectCatherine.Value = RedirectCatherine;
        options.LegacyPaimonMenu.Value = LegacyPaimonMenu;
        options.SelectedAspectRatio = options.AspectRatios.Value.FirstOrDefault(a => a.Width == ScreenWidth && a.Height == ScreenHeight);
    }

    public string ToJson()
    {
        return JsonSerialize.Serialize(this, JsonOptions.Default);
    }

    public static LaunchGamePresetSettings? TryFromJson(string json)
    {
        try
        {
            return JsonSerialize.Deserialize<LaunchGamePresetSettings>(json, JsonOptions.Default);
        }
        catch (JsonException ex)
        {
            SentrySdk.CaptureException(ex);
            return null;
        }
    }
}
