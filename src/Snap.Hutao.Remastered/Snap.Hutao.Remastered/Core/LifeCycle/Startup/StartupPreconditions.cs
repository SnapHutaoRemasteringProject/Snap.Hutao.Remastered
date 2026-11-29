// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.Setting;
using Snap.Hutao.Remastered.Win32;

namespace Snap.Hutao.Remastered.Core.LifeCycle.Startup;

/// <summary>
/// Process-wide prerequisites and user-facing warnings evaluated before the container and the
/// XAML application are created.
/// </summary>
internal static class StartupPreconditions
{
    public static void ConfigureProcessEnvironment()
    {
        Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "00000000");
        Environment.SetEnvironmentVariable("DOTNET_SYSTEM_BUFFERS_SHAREDARRAYPOOL_MAXARRAYSPERPARTITION", "128");
        AppContext.SetData("MVVMTOOLKIT_ENABLE_INOTIFYPROPERTYCHANGING_SUPPORT", false);
    }

    public static void ShowExistingInstanceUnreachable()
    {
        const string Message = """
            已有一个 Snap Hutao Remastered 实例正在运行，但无法将本次启动转交给它（可能以管理员身份运行）。
            请从任务栏恢复正在运行的实例。
            Another Snap Hutao Remastered instance is already running but this launch could not be handed to it (it may be running elevated). Restore it from the taskbar.
            """;
        HutaoNative.Instance.ShowErrorMessage("Snap Hutao Remastered", Message);
    }

    public static void WarnIfWindowsVersionUnsupported()
    {
        if (HutaoNative.Instance.IsCurrentWindowsVersionSupported())
        {
            return;
        }

        if (!LocalSetting.Get(SettingKeys.LowWindowsVersionWarningShown, false))
        {
            const string Message = """
                Snap Hutao Remastered 无法在版本低于 10.0.19045.5371 的 Windows 上运行，请更新系统。
                Snap Hutao Remastered cannot run on Windows versions earlier than 10.0.19045.5371. Please update your system.
                """;
            HutaoNative.Instance.ShowErrorMessage("Warning | 警告", Message);
            LocalSetting.Set(SettingKeys.LowWindowsVersionWarningShown, true);
        }
    }
}
