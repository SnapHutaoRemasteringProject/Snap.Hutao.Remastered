// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Factory.ContentDialog;

namespace Snap.Hutao.Remastered.Service.Game.Package.Advanced;

/// <summary>
/// The dialog shown when the game process blocks an update or verify: before it starts, and while it is paused.
/// </summary>
internal static class GameProcessRunningDialog
{
    /// <summary>Asks whether to end the game process, and ends it if the user agrees.</summary>
    /// <returns><see langword="true"/> once the game process is gone; <see langword="false"/> if the user cancels or it could not be ended.</returns>
    /// <param name="isMainWindow">
    /// <see langword="true"/> for the main window, whose dialogs go through the shared queue;
    /// <see langword="false"/> for another window (the operation window), which the queue does not accept.
    /// </param>
    [WinRT.DynamicWindowsRuntimeCast(typeof(Style))]
    [SuppressMessage("", "RS0030", Justification = "The dialog queue only serves the main window.")]
    public static async ValueTask<bool> ShowAndTryEndProcessAsync(IContentDialogFactory contentDialogFactory, XamlRoot? xamlRoot, ElementTheme theme, bool isMainWindow)
    {
        ITaskContext taskContext = contentDialogFactory.TaskContext;
        await taskContext.SwitchToMainThreadAsync();
        if (xamlRoot is null)
        {
            return false;
        }

        ContentDialog dialog = new()
        {
            XamlRoot = xamlRoot,
            Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style,
            Title = SH.ServicePackageAdvancedGameIsRunningTitle,
            Content = SH.ServicePackageAdvancedGameIsRunning,
            PrimaryButtonText = SH.ViewPageLaunchGameKillGameProcessAction,
            CloseButtonText = SH.ContentDialogCancelCloseButtonText,

            // Ending the process is a hard kill; Enter should not do it by accident.
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = theme,
        };

        ContentDialogResult result;
        if (isMainWindow)
        {
            result = await contentDialogFactory.EnqueueAndShowAsync(dialog).ShowTask.ConfigureAwait(false);
        }
        else
        {
            result = await dialog.ShowAsync();
        }

        if (result is not ContentDialogResult.Primary)
        {
            return false;
        }

        // Reports its own failure (for example access denied) to the user.
        return await GameLifeCycle.TryKillGameProcessAsync(taskContext).ConfigureAwait(false);
    }
}
