// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Core.Logging;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.Service.Notification;
using Snap.Hutao.Remastered.UI.Xaml.Control;
using Snap.Hutao.Remastered.Web.Hutao;
using Snap.Hutao.Remastered.Web.Hutao.Response;
using Snap.Hutao.Remastered.Web.Response;
using WinUI.LiquidGlass;

namespace Snap.Hutao.Remastered.UI.Xaml.View.Dialog;

[DependencyProperty<string>("UserName")]
[DependencyProperty<string>("Password", PropertyChangedCallbackName = nameof(OnPasswordChanged))]
[DependencyProperty<string>("VerifyCode")]
public sealed partial class HutaoPassportResetPasswordDialog : ContentDialog
{
    private readonly IContentDialogFactory contentDialogFactory;
    private readonly IServiceScopeFactory serviceScopeFactory;
    private readonly IMessenger messenger;

    [GeneratedConstructor(InitializeComponent = true)]
    public partial HutaoPassportResetPasswordDialog(IServiceProvider serviceProvider);

    public async ValueTask<ValueResult<bool, (string? UserName, string? Passport, string? VerifyCode)>> GetInputAsync(string? userName)
    {
        InitializeUserNameTextBox(userName);
        PasswordRevealToggle.IsChecked = false;
        UpdatePasswordStrength();
        ContentDialogResult result = await contentDialogFactory.EnqueueAndShowAsync(this).ShowTask.ConfigureAwait(false);
        await contentDialogFactory.TaskContext.SwitchToMainThreadAsync();
        return new(result is ContentDialogResult.Primary, (UserName, Password, VerifyCode));
    }

    [Command("VerifyCommand")]
    private async Task VerifyAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Verify", "HutaoPassportResetPasswordDialog.Command"));

        if (string.IsNullOrEmpty(UserName))
        {
            return;
        }

        if (!UserName.IsEmail())
        {
            messenger.Send(InfoBarMessage.Warning(SH.ViewModelHutaoPassportEmailNotValidHint));
            return;
        }

        using (IServiceScope scope = serviceScopeFactory.CreateScope())
        {
            HutaoPassportClient hutaoPassportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();

            HutaoResponse response = await hutaoPassportClient.RequestVerifyAsync(UserName, VerifyCodeRequestType.ResetPassword).ConfigureAwait(false);
            if (!ResponseValidator.TryValidate(response, scope.ServiceProvider))
            {
                return;
            }

            messenger.Send(InfoBarMessage.Information(response.GetLocalizationMessage()));
        }
    }

    private static void OnPasswordChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is HutaoPassportResetPasswordDialog dialog)
        {
            dialog.UpdatePasswordStrength();
        }
    }

    private void UpdatePasswordStrength()
    {
        if (PasswordStrengthBar is null || PasswordStrengthPanel is null || PasswordStrengthText is null || PasswordErrorText is null)
        {
            return;
        }

        (double value, string text, bool _) = PasswordStrengthPresenter.Present(Password);
        PasswordStrengthBar.Value = value;
        PasswordStrengthText.Text = text;
        PasswordStrengthPanel.Visibility = string.IsNullOrEmpty(Password) ? Visibility.Collapsed : Visibility.Visible;
        PasswordErrorText.Visibility = Visibility.Collapsed;
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (PasswordStrengthPresenter.Present(Password).IsAcceptable)
        {
            return;
        }

        args.Cancel = true;
        PasswordErrorText.Visibility = Visibility.Visible;
    }

    private void OnGeneratePasswordClick(object sender, RoutedEventArgs args)
    {
        Password = PasswordStrengthPresenter.Generate();
        PasswordRevealToggle.IsChecked = true;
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

    private void InitializeUserNameTextBox(string? userName)
    {
        if (string.IsNullOrEmpty(userName))
        {
            return;
        }

        UserName = userName;
        UserNameTextBox.IsEnabled = false;
    }
}
