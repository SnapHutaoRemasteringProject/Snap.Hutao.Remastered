// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Common;
using CommunityToolkit.Mvvm.ComponentModel;
using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.Setting;
using Snap.Hutao.Remastered.Service.Notification;
using Snap.Hutao.Remastered.Web.Hutao;
using Snap.Hutao.Remastered.Web.Hutao.Redeem;
using Snap.Hutao.Remastered.Web.Hutao.Response;
using Snap.Hutao.Remastered.Web.Response;

namespace Snap.Hutao.Remastered.Service.Hutao;

[Service(ServiceLifetime.Singleton)]
public sealed partial class HutaoUserOptions : ObservableObject
{
    private const string SessionLockKey = nameof(LogoutOrUnregisterAsync);

    private readonly IServiceProvider serviceProvider;
    private readonly ITaskContext taskContext;
    private readonly IMessenger messenger;

    private readonly AsyncKeyedLock<string> operationLock = new();
    private readonly AsyncManualResetEvent loginEvent = new();
    private readonly AsyncManualResetEvent infoEvent = new();

    private AuthTokenExpiration authTokenExpiration;
    private int sessionVersion;

    [GeneratedConstructor]
    public partial HutaoUserOptions(IServiceProvider serviceProvider);

    [ObservableProperty]
    public partial bool IsLoggedIn { get; set; }

    [SuppressMessage("", "SA1500")]
    [SuppressMessage("", "SA1503")]
    [SuppressMessage("", "SA1513")]
    public string? UserName
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                SentrySdk.ConfigureScope(
                    static (scope, userName) =>
                    {
                        scope.User.Email = string.IsNullOrEmpty(userName) || !userName.IsEmail() ? default : userName;
                    },
                    value);
            }
        }
    }

    [ObservableProperty]
    public partial bool IsHutaoCloudAllowed { get; set; }

    [ObservableProperty]
    public partial string? CloudExpireAt { get; set; }

    [ObservableProperty]
    public partial bool IsHutaoCdnAllowed { get; set; }

    [ObservableProperty]
    public partial string? CdnExpireAt { get; set; }

    [ObservableProperty]
    public partial bool IsDeveloper { get; set; }

    [ObservableProperty]
    public partial bool IsMaintainer { get; set; }

    public async ValueTask<string?> GetActualUserNameAsync()
    {
        using (await operationLock.LockAsync(nameof(GetActualUserNameAsync)).ConfigureAwait(false))
        {
            await infoEvent.WaitAsync().ConfigureAwait(false);
            return IsLoggedIn ? UserName : default;
        }
    }

    // ThisCall:RefreshUserInfoAsync
    public async ValueTask<ValueResult<bool, string?>> GetIsHutaoCloudAllowedAsync(CancellationToken token = default)
    {
        await RefreshUserInfoAsync(token).ConfigureAwait(false);
        return new(IsHutaoCloudAllowed, authTokenExpiration.AccessToken);
    }

    // ThisCall:InitializeAsync
    public async ValueTask<string?> GetAccessTokenAsync(CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(GetAccessTokenAsync)).ConfigureAwait(false))
        {
            await loginEvent.WaitAsync().ConfigureAwait(false);

            using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
            {
                if (GetCurrentAccessToken() is { } accessToken)
                {
                    return accessToken;
                }
            }

            await InitializeAsync(token).ConfigureAwait(false);

            using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
            {
                return GetCurrentAccessToken();
            }
        }
    }

    private string? GetCurrentAccessToken()
    {
        return authTokenExpiration.ExpireAt > DateTimeOffset.UtcNow ? authTokenExpiration.AccessToken : null;
    }

    // ThisCall:RefreshTokenAsync
    public async ValueTask InitializeAsync(CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(InitializeAsync)).ConfigureAwait(false))
        {
            try
            {
                string username;
                string refreshToken;
                using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
                {
                    if (GetCurrentAccessToken() is not null)
                    {
                        return;
                    }

                    username = LocalSetting.Get(SettingKeys.PassportUserName, string.Empty);
                    refreshToken = LocalSetting.Get(SettingKeys.PassportRefreshToken, string.Empty);
                    if (!string.IsNullOrEmpty(username))
                    {
                        await taskContext.SwitchToMainThreadAsync();
                        UserName = username;
                    }
                }

                if (!string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(refreshToken))
                {
                    await RefreshTokenAsync(username, refreshToken, token).ConfigureAwait(false);
                }
            }
            finally
            {
                loginEvent.Set();
                infoEvent.Set();
            }
        }
    }

    [SuppressMessage("", "SH003")]
    public Task WaitUserInfoInitializationAsync()
    {
        return infoEvent.WaitAsync();
    }

    // Remote:LoginAsync -> ThisCall:AcceptAuthTokenAsync
    public async ValueTask LoginAsync(string username, string password, bool resuming = false, CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(LoginAsync)).ConfigureAwait(false))
        {
            using (IServiceScope scope = serviceProvider.CreateScope())
            {
                HutaoPassportClient hutaoPassportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();
                HutaoResponse<TokenSet> response = await hutaoPassportClient.LoginAsync(username, password, token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(response, scope.ServiceProvider, out TokenSet? tokenSet))
                {
                    await taskContext.SwitchToMainThreadAsync();
                    UserName = username;
                    loginEvent.Set();
                    infoEvent.Set();
                    return;
                }

                if (!resuming)
                {
                    messenger.Send(InfoBarMessage.Information(response.GetLocalizationMessageOrMessage()));
                }

                await AcceptAuthTokenAsync(username, tokenSet, token).ConfigureAwait(false);
            }
        }
    }

    // Remote:RegisterAsync -> ThisCall:AcceptAuthTokenAsync
    public async ValueTask RegisterAsync(string username, string password, string verifyCode, CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(RegisterAsync)).ConfigureAwait(false))
        {
            using (IServiceScope scope = serviceProvider.CreateScope())
            {
                HutaoPassportClient hutaoPassportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();
                HutaoResponse<TokenSet> response = await hutaoPassportClient.RegisterAsync(username, password, verifyCode, token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(response, scope.ServiceProvider, out TokenSet? tokenSet))
                {
                    await taskContext.SwitchToMainThreadAsync();
                    UserName = username;
                    loginEvent.Set();
                    infoEvent.Set();
                    return;
                }

                messenger.Send(InfoBarMessage.Information(response.GetLocalizationMessageOrMessage()));
                await AcceptAuthTokenAsync(username, tokenSet, token).ConfigureAwait(false);
            }
        }
    }

    // Remote:ResetUserNameAsync -> ThisCall:AcceptAuthTokenAsync
    public async ValueTask ResetUserNameAsync(string username, string newUserName, string verifyCode, string newVerifyCode, CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(ResetUserNameAsync)).ConfigureAwait(false))
        {
            using (IServiceScope scope = serviceProvider.CreateScope())
            {
                HutaoPassportClient hutaoPassportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();
                HutaoResponse<TokenSet> response = await hutaoPassportClient.ResetUserNameAsync(username, newUserName, verifyCode, newVerifyCode, token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(response, scope.ServiceProvider, out TokenSet? tokenSet))
                {
                    return;
                }

                messenger.Send(InfoBarMessage.Information(response.GetLocalizationMessageOrMessage()));
                await AcceptAuthTokenAsync(newUserName, tokenSet, token).ConfigureAwait(false);
            }
        }
    }

    // Remote:ResetPasswordAsync -> ThisCall:AcceptAuthTokenAsync
    public async ValueTask ResetPasswordAsync(string username, string password, string verifyCode, CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(ResetPasswordAsync)).ConfigureAwait(false))
        {
            using (IServiceScope scope = serviceProvider.CreateScope())
            {
                HutaoPassportClient hutaoPassportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();
                HutaoResponse<TokenSet> response = await hutaoPassportClient.ResetPasswordAsync(username, password, verifyCode, token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(response, scope.ServiceProvider, out TokenSet? tokenSet))
                {
                    return;
                }

                messenger.Send(InfoBarMessage.Information(response.GetLocalizationMessageOrMessage()));
                await AcceptAuthTokenAsync(username, tokenSet, token).ConfigureAwait(false);
            }
        }
    }

    // Remote:RefreshTokenAsync -> ThisCall:AcceptAuthTokenAsync
    public async ValueTask RefreshTokenAsync(string username, string refreshToken, CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(RefreshTokenAsync)).ConfigureAwait(false))
        {
            int expectedSessionVersion;
            using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
            {
                if (GetCurrentAccessToken() is not null
                    || !string.Equals(username, LocalSetting.Get(SettingKeys.PassportUserName, string.Empty), StringComparison.Ordinal)
                    || !string.Equals(refreshToken, LocalSetting.Get(SettingKeys.PassportRefreshToken, string.Empty), StringComparison.Ordinal))
                {
                    return;
                }

                expectedSessionVersion = sessionVersion;
            }

            using IServiceScope scope = serviceProvider.CreateScope();
            HutaoPassportClient passportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();
            HutaoResponse<TokenSet> response = await passportClient.RefreshTokenAsync(refreshToken, token).ConfigureAwait(false);

            if (!ResponseValidator.TryValidate(response, scope.ServiceProvider, out TokenSet? tokenSet))
            {
                if (((KnownReturnCode)response.ReturnCode).IsAuthenticationFailure())
                {
                    using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
                    {
                        if (sessionVersion == expectedSessionVersion)
                        {
                            await ClearSessionAsync().ConfigureAwait(false);
                        }
                    }
                }

                return;
            }

            await AcceptAuthTokenAsync(username, tokenSet, token, expectedSessionVersion).ConfigureAwait(false);
        }
    }

    // ThisCall:GetAccessTokenAsync -> ThisCall:PrivateRefreshUserInfoAsync
    public async ValueTask RefreshUserInfoAsync(CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(RefreshUserInfoAsync)).ConfigureAwait(false))
        {
            // Wait previous Info Event
            await infoEvent.WaitAsync().ConfigureAwait(false);

            if (!IsLoggedIn)
            {
                return;
            }

            infoEvent.Reset();

            try
            {
                if (await GetAccessTokenAsync(token).ConfigureAwait(false) is { } accessToken)
                {
                    await PrivateRefreshUserInfoAsync(accessToken, token).ConfigureAwait(false);
                }
            }
            finally
            {
                // GetAccessTokenAsync can fail to refresh while the token is expired, in
                // which case no user info request runs and the reset event would stay
                // unsignaled, hanging every WaitUserInfoInitializationAsync caller.
                infoEvent.Set();
            }
        }
    }

    // ThisCall:GetAccessTokenAsync -> Remote:RevokeAllTokensAsync -> Remote:UnregisterAsync -> ThisCall:LogoutOrUnregisterAsync
    public async ValueTask UnregisterAsync(string username, string password, string verifyCode, CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(UnregisterAsync)).ConfigureAwait(false))
        {
            using (IServiceScope scope = serviceProvider.CreateScope())
            {
                string? accessToken = await GetAccessTokenAsync(token).ConfigureAwait(false);
                HutaoPassportClient hutaoPassportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();
                HutaoResponse revokeResponse = await hutaoPassportClient.RevokeAllTokensAsync(accessToken, token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(revokeResponse, scope.ServiceProvider))
                {
                    return;
                }

                HutaoResponse unregisterResponse = await hutaoPassportClient.UnregisterAsync(accessToken, username, password, verifyCode, token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(unregisterResponse, scope.ServiceProvider))
                {
                    return;
                }

                await LogoutOrUnregisterAsync().ConfigureAwait(false);
                messenger.Send(InfoBarMessage.Information(unregisterResponse.GetLocalizationMessageOrMessage()));
            }
        }
    }

    // ThisCall:GetAccessTokenAsync -> Remote:RevokeTokenAsync -> ThisCall:LogoutOrUnregisterAsync
    public async ValueTask LogoutAsync(CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(LogoutAsync)).ConfigureAwait(false))
        {
            using (IServiceScope scope = serviceProvider.CreateScope())
            {
                string? accessToken = await GetAccessTokenAsync(token).ConfigureAwait(false);
                HutaoPassportClient hutaoPassportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();
                HutaoResponse response = await hutaoPassportClient.RevokeTokenAsync(accessToken, HutaoRuntime.DeviceId, token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(response, scope.ServiceProvider))
                {
                    return;
                }

                await LogoutOrUnregisterAsync().ConfigureAwait(false);
            }
        }
    }

    // ThisCall:GetAccessTokenAsync -> Remote:UseRedeemCodeAsync -> ThisCall:PrivateRefreshUserInfoAsync
    public async ValueTask UseRedeemCodeAsync(string code, CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(UseRedeemCodeAsync)).ConfigureAwait(false))
        {
            using (IServiceScope scope = serviceProvider.CreateScope())
            {
                // Allow unlogged-in users to redeem codes, which will prompt for login if necessary
                string? accessToken = await GetAccessTokenAsync(token).ConfigureAwait(false);
                HutaoRedeemCodeClient hutaoRedeemCodeClient = scope.ServiceProvider.GetRequiredService<HutaoRedeemCodeClient>();
                HutaoResponse<RedeemUseResult> response = await hutaoRedeemCodeClient.UseRedeemCodeAsync(accessToken, new(code), token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(response, scope.ServiceProvider))
                {
                    return;
                }

                messenger.Send(InfoBarMessage.Information(response.GetLocalizationMessageOrMessage()));
                if (!string.IsNullOrEmpty(accessToken))
                {
                    await PrivateRefreshUserInfoAsync(accessToken, token).ConfigureAwait(false);
                }
            }
        }
    }

    // ThisCall:PrivateRefreshUserInfoAsync
    private async ValueTask AcceptAuthTokenAsync(string username, TokenSet tokenSet, CancellationToken token = default, int? expectedSessionVersion = null)
    {
        using (await operationLock.LockAsync(nameof(AcceptAuthTokenAsync)).ConfigureAwait(false))
        {
            // The user info request must run outside the session lock: it can log out when the
            // server rejects the token, which takes that same lock.
            using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
            {
                // A logout or another login may have happened while renewal was in flight.
                if (expectedSessionVersion is { } expected && expected != sessionVersion)
                {
                    return;
                }

                LocalSetting.Update(SettingKeys.PassportUserName, string.Empty, username);
                LocalSetting.Update(SettingKeys.PassportRefreshToken, string.Empty, tokenSet.RefreshToken);

                await taskContext.SwitchToMainThreadAsync();
                UserName = username;
                authTokenExpiration = new(tokenSet);
                sessionVersion++;
                IsLoggedIn = true;
                loginEvent.Set();
            }

            await PrivateRefreshUserInfoAsync(tokenSet.AccessToken, token).ConfigureAwait(false);
        }
    }

    // Remote:GetUserInfoAsync -> ThisCall:LogoutIfSessionCurrentAsync
    private async ValueTask PrivateRefreshUserInfoAsync(string accessToken, CancellationToken token = default)
    {
        using (await operationLock.LockAsync(nameof(PrivateRefreshUserInfoAsync)).ConfigureAwait(false))
        {
            using (IServiceScope scope = serviceProvider.CreateScope())
            {
                try
                {
                    await taskContext.SwitchToBackgroundAsync();
                    HutaoPassportClient passportClient = scope.ServiceProvider.GetRequiredService<HutaoPassportClient>();
                    Response<UserInfo> userInfoResponse = await passportClient.GetUserInfoAsync(accessToken, token).ConfigureAwait(false);

                    if (!ResponseValidator.TryValidate(userInfoResponse, scope.ServiceProvider, out UserInfo? userInfo))
                    {
                        // The persisted session is no longer accepted by the server. Clear the
                        // local login state so the UI stops presenting an expired login as valid.
                        if (((KnownReturnCode)userInfoResponse.ReturnCode).IsAuthenticationFailure())
                        {
                            await LogoutIfSessionCurrentAsync(accessToken).ConfigureAwait(false);
                        }

                        return;
                    }

                    using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
                    {
                        if (!string.Equals(authTokenExpiration.AccessToken, accessToken, StringComparison.Ordinal))
                        {
                            return;
                        }

                        await taskContext.SwitchToMainThreadAsync();
                        IsDeveloper = userInfo.IsLicensedDeveloper;
                        IsMaintainer = userInfo.IsMaintainer;

                        IsHutaoCloudAllowed = IsDeveloper || userInfo.GachaLogExpireAt > DateTimeOffset.Now;
                        CloudExpireAt = userInfo.GachaLogExpireAt > DateTimeOffset.Now
                            ? $"{userInfo.GachaLogExpireAt:yyyy.MM.dd HH:mm:ss}"
                            : SH.ViewServiceHutaoUserCloudNotAllowedDescription;

                        IsHutaoCdnAllowed = IsDeveloper || userInfo.CdnExpireAt > DateTimeOffset.Now;
                        CdnExpireAt = userInfo.CdnExpireAt > DateTimeOffset.Now
                            ? $"{userInfo.CdnExpireAt:yyyy.MM.dd HH:mm:ss}"
                            : SH.ViewServiceHutaoUserCdnNotAllowedDescription;
                    }
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                finally
                {
                    infoEvent.Set();
                }
            }
        }
    }

    // Clears the user data
    private async ValueTask LogoutOrUnregisterAsync()
    {
        using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
        {
            await ClearSessionAsync().ConfigureAwait(false);
        }
    }

    // Clears the user data only when the request that failed still belongs to the current
    // session. Another request may have renewed the token while this one was in flight; the
    // renewal persisted new credentials, and clearing them here would sign the user out even
    // though the server accepted the new session.
    private async ValueTask LogoutIfSessionCurrentAsync(string failedAccessToken)
    {
        using (await operationLock.LockAsync(SessionLockKey).ConfigureAwait(false))
        {
            // The check and the clear share the lock with AcceptAuthTokenAsync, which replaces
            // authTokenExpiration under it, so the session cannot change in between.
            if (!string.Equals(authTokenExpiration.AccessToken, failedAccessToken, StringComparison.Ordinal))
            {
                return;
            }

            await ClearSessionAsync().ConfigureAwait(false);
        }
    }

    private async ValueTask ClearSessionAsync()
    {
        LocalSetting.Set(SettingKeys.PassportUserName, string.Empty);
        LocalSetting.Set(SettingKeys.PassportRefreshToken, string.Empty);

        await taskContext.SwitchToMainThreadAsync();
        authTokenExpiration = default;
        sessionVersion++;
        UserName = default;
        IsLoggedIn = false;
        IsDeveloper = false;
        IsMaintainer = false;
        IsHutaoCloudAllowed = false;
        CloudExpireAt = default;
        IsHutaoCdnAllowed = false;
        CdnExpireAt = default;
    }

    private readonly struct AuthTokenExpiration
    {
        public readonly string AccessToken;
        public readonly DateTimeOffset ExpireAt;

        public AuthTokenExpiration(TokenSet tokenSet)
        {
            AccessToken = tokenSet.AccessToken;
            ExpireAt = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(tokenSet.ExpiresIn);
        }
    }
}