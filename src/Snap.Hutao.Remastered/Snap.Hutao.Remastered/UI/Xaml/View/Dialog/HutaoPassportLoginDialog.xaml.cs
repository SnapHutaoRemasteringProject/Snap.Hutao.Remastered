// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.UI.Xaml.Control;
using WinUI.LiquidGlass;

namespace Snap.Hutao.Remastered.UI.Xaml.View.Dialog;

[DependencyProperty<string>("UserName")]
[DependencyProperty<string>("Password")]
public sealed partial class HutaoPassportLoginDialog : ContentDialog
{
    private readonly IContentDialogFactory contentDialogFactory;

    [GeneratedConstructor(InitializeComponent = true)]
    public partial HutaoPassportLoginDialog(IServiceProvider serviceProvider);

    public async ValueTask<ValueResult<bool, (string? UserName, string? Passport)>> GetInputAsync(string? userName = default)
    {
        UserName = userName;
        PasswordRevealToggle.IsChecked = false;
        ContentDialogResult result = await contentDialogFactory.EnqueueAndShowAsync(this).ShowTask.ConfigureAwait(false);
        await contentDialogFactory.TaskContext.SwitchToMainThreadAsync();
        (string? resultUserName, string? resultPassword) = (UserName, Password);
        UserName = string.Empty;
        Password = string.Empty;
        return new(result is ContentDialogResult.Primary, (resultUserName, resultPassword));
    }

    private void OnPasswordRevealChanged(object sender, RoutedEventArgs args)
    {
        PasswordRevealHelper.Apply(PasswordRevealToggle, PasswordRevealIcon, NativePasswordBox, GlassPasswordBox);
    }

    private void OnGlassPasswordBoxLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is LiquidGlassPasswordBox glassPasswordBox)
        {
            PasswordRevealHelper.Apply(glassPasswordBox, PasswordRevealToggle.IsChecked is true);
        }
    }
}
