// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.Diagnostics;
using Snap.Hutao.Remastered.Core.ExceptionService;
using Snap.Hutao.Remastered.Core.LifeCycle;
using Snap.Hutao.Remastered.Core.Logging;
using Snap.Hutao.Remastered.Core.Setting;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.Factory.Process;
using Snap.Hutao.Remastered.Service.Hutao;
using Snap.Hutao.Remastered.Service.Notification;
using Snap.Hutao.Remastered.UI.Xaml.View.Dialog;
using Snap.Hutao.Remastered.Web.Hutao;
using Snap.Hutao.Remastered.Web.Hutao.Response;
using Snap.Hutao.Remastered.Web.MirrorChyan;
using Snap.Hutao.Remastered.Web.Response;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Xml.Linq;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace Snap.Hutao.Remastered.Service.Update;

[Service(ServiceLifetime.Singleton, typeof(IUpdateService))]
public sealed partial class UpdateService : IUpdateService
{
    private const string AppInstallerHost = "package.snaphutaorp.org";
    private const string PublishPackageName = "E8B6E2B3-D2A0-4435-A81D-2A16AAF405C8";
    private const string AlphaPackageName = "7f0db578-026f-4e0b-a75b-d5d06bb0a74c";
    private const string UpdaterFilename = "Snap.Hutao.Remastered.Deployment.exe";

    private int updatePromptActive;

    // Avoid injecting services directly
    private readonly IServiceProvider serviceProvider;

    [GeneratedConstructor]
    public partial UpdateService(IServiceProvider serviceProvider);

    public string? UpdateInfo { get; set; }

    public async ValueTask<CheckUpdateResult> CheckUpdateAsync(CancellationToken token = default)
    {
        using SentrySpanScope span = SentrySpanScope.StartOperation("update.check", "update");
        span.SetData("update.current_version", $"{HutaoRuntime.Version}");

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            CheckUpdateResult checkUpdateResult = new();
            try
            {
                ITaskContext taskContext = scope.ServiceProvider.GetRequiredService<ITaskContext>();
                await taskContext.SwitchToBackgroundAsync();

                if (RuntimeEnvironment.IsPackaged)
                {
                    Uri? descriptorUri = GetPackagedAppInstallerUri();
                    if (descriptorUri is null)
                    {
                        checkUpdateResult.Kind = CheckUpdateResultKind.AppInstallerUnavailable;
                        return checkUpdateResult;
                    }

                    Version? remoteVersion = null;
                    try
                    {
                        remoteVersion = await GetRemoteAppInstallerVersionAsync(descriptorUri, token).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or System.Xml.XmlException
                        || (ex is OperationCanceledException && !token.IsCancellationRequested))
                    {
                        SentrySdk.CaptureException(ex);
                    }

                    if (IsAlphaPackage() && (remoteVersion is null || remoteVersion <= HutaoRuntime.Version))
                    {
                        Version? mirrorVersion = await TryGetMirrorAlphaVersionAsync(token).ConfigureAwait(false);
                        if (mirrorVersion is not null && (remoteVersion is null || mirrorVersion > remoteVersion))
                        {
                            remoteVersion = mirrorVersion;
                            checkUpdateResult.IsMirrorChyanOnly = true;
                        }
                    }

                    if (remoteVersion is not null)
                    {
                        checkUpdateResult.PackageInformation = new HutaoPackageInformation { Version = remoteVersion };
                        checkUpdateResult.Kind = !LocalSetting.Get(SettingKeys.OverrideUpdateVersionComparison, false)
                            && HutaoRuntime.Version >= remoteVersion
                            ? CheckUpdateResultKind.AlreadyUpdated
                            : CheckUpdateResultKind.UpdateAvailable;
                        return checkUpdateResult;
                    }

                    // Only public packages can fall back to the public release metadata and Mirror Chyan.
                    if (!IsPublishPackage())
                    {
                        checkUpdateResult.Kind = CheckUpdateResultKind.VersionApiInvalidResponse;
                        return checkUpdateResult;
                    }
                }

                HutaoInfrastructureClient infrastructureClient = scope.ServiceProvider.GetRequiredService<HutaoInfrastructureClient>();
                HutaoResponse<HutaoPackageInformation> response = await infrastructureClient.GetHutaoVersionInformationAsync(token).ConfigureAwait(false);

                if (!ResponseValidator.TryValidate(response, scope.ServiceProvider, out HutaoPackageInformation? packageInformation))
                {
                    checkUpdateResult.Kind = CheckUpdateResultKind.VersionApiInvalidResponse;
                    return checkUpdateResult;
                }

                checkUpdateResult.Kind = CheckUpdateResultKind.UpdateAvailable;
                checkUpdateResult.PackageInformation = packageInformation;

                if (!LocalSetting.Get(SettingKeys.OverrideUpdateVersionComparison, false))
                {
                    // Launched in an updated version
                    if (HutaoRuntime.Version >= checkUpdateResult.PackageInformation.Version)
                    {
                        checkUpdateResult.Kind = CheckUpdateResultKind.AlreadyUpdated;
                        return checkUpdateResult;
                    }
                }

                return checkUpdateResult;
            }
            finally
            {
                span.SetData("update.result", checkUpdateResult.Kind.ToString());
                UpdateInfo = checkUpdateResult.Kind switch
                {
                    CheckUpdateResultKind.UpdateAvailable => SH.FormatViewModelSettingUpdateAvailable(checkUpdateResult.PackageInformation?.Version.ToString()),
                    CheckUpdateResultKind.AlreadyUpdated => SH.ViewModelSettingAlreadyUpdated,
                    CheckUpdateResultKind.VersionApiInvalidResponse or CheckUpdateResultKind.VersionApiInvalidSha256 => SH.ViewModelSettingCheckUpdateFailed,
                    CheckUpdateResultKind.AppInstallerUnavailable => SH.ServiceUpdateAppInstallerUnavailable,
                    _ => default,
                };
            }
        }
    }

    public async ValueTask TriggerUpdateAsync(CheckUpdateResult result, bool isAutomatic = false, CancellationToken token = default)
    {
        if (result.Kind is CheckUpdateResultKind.AppInstallerUnavailable)
        {
            using IServiceScope unavailableScope = serviceProvider.CreateScope();
            unavailableScope.ServiceProvider.GetRequiredService<IMessenger>()
                .Send(InfoBarMessage.Error(SH.ServiceUpdateAppInstallerUnavailable));
            return;
        }

        if (result.Kind is not CheckUpdateResultKind.UpdateAvailable)
        {
            return;
        }

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            ICurrentXamlWindowReference currentXamlWindowReference = scope.ServiceProvider.GetRequiredService<ICurrentXamlWindowReference>();
            IContentDialogFactory contentDialogFactory = scope.ServiceProvider.GetRequiredService<IContentDialogFactory>();
            IMessenger messenger = scope.ServiceProvider.GetRequiredService<IMessenger>();
            MsixUpdateProgress updateProgress = scope.ServiceProvider.GetRequiredService<MsixUpdateProgress>();

            await contentDialogFactory.TaskContext.SwitchToMainThreadAsync();
            if (currentXamlWindowReference.Window is null || Interlocked.Exchange(ref updatePromptActive, 1) != 0)
            {
                return;
            }

            try
            {
                if (updateProgress.IsUpdating)
                {
                    return;
                }

                // The user already skipped this version once, don't prompt again on automatic checks.
                // A manual check from the setting page always shows the dialog, so the user can
                // still choose to update.
                if (isAutomatic && IsVersionSkipped(result.PackageInformation?.Version))
                {
                    return;
                }

                ContentDialogResult installUpdateUserConsentResult = await contentDialogFactory
                    .CreateForConfirmCancelWithSecondaryAsync(
                        SH.FormatViewTitleUpdatePackageAvailableTitle(result.PackageInformation?.Version),
                        RuntimeEnvironment.IsUnpackaged ? SH.ServiceUpdateRecommendPackaged : SH.ViewTitileUpdatePackageAvailableContent,
                        SH.ViewTitleUpdatePackageSkipVersionButtonText)
                    .ConfigureAwait(false);

                if (installUpdateUserConsentResult is ContentDialogResult.Secondary)
                {
                    SkipVersion(result.PackageInformation?.Version, messenger);
                    return;
                }

                if (installUpdateUserConsentResult is not ContentDialogResult.Primary)
                {
                    return;
                }

                bool isUnpackaged = RuntimeEnvironment.IsUnpackaged;
                Uri? descriptorUri = isUnpackaged ? null : GetPackagedAppInstallerUri();
                if (!isUnpackaged && descriptorUri is null)
                {
                    messenger.Send(InfoBarMessage.Warning(SH.ServiceUpdateAppInstallerUnavailable));
                    return;
                }

                bool isAlphaPackage = !isUnpackaged && IsAlphaPackage();
                // Canary packages only have their own App Installer feed.
                if (!isUnpackaged && !isAlphaPackage && !IsPublishPackage())
                {
                    await InstallFromFeedAsync(descriptorUri!, updateProgress).ConfigureAwait(false);
                    return;
                }

                DownloadSourceDialog sourceDialog = await contentDialogFactory
                    .CreateInstanceAsync<DownloadSourceDialog>(scope.ServiceProvider)
                    .ConfigureAwait(false);
                (bool confirmed, DownloadSourceKind source) = await sourceDialog
                    .GetDownloadSourceAsync(offerPackaged: isUnpackaged, offerOfficial: !result.IsMirrorChyanOnly)
                    .ConfigureAwait(false);
                if (!confirmed)
                {
                    return;
                }

                if (source is DownloadSourceKind.AppInstaller && isUnpackaged)
                {
                    await InstallFromFeedAsync(GetAppInstallerUri("Publish"), updateProgress).ConfigureAwait(false);
                    return;
                }

                if (source is DownloadSourceKind.Official && !isUnpackaged)
                {
                    await InstallFromFeedAsync(descriptorUri!, updateProgress).ConfigureAwait(false);
                    return;
                }

                if (source is DownloadSourceKind.MirrorChyan)
                {
                    MirrorChyanCdkDialog cdkDialog = await contentDialogFactory
                        .CreateInstanceAsync<MirrorChyanCdkDialog>(scope.ServiceProvider)
                        .ConfigureAwait(false);
                    (bool accepted, string cdk) = await cdkDialog.GetCdkAsync().ConfigureAwait(false);
                    if (!accepted)
                    {
                        return;
                    }

                    LocalSetting.Set(SettingKeys.MirrorChyanCdk, cdk);
                    if (!isUnpackaged)
                    {
                        await InstallMirrorChyanUpdateAsync(cdk, isAlphaPackage, result.PackageInformation?.Version, updateProgress, messenger, token).ConfigureAwait(false);
                        return;
                    }
                }
                else if (source is not DownloadSourceKind.Official || result.PackageInformation?.Validation is not { Length: > 0 })
                {
                    messenger.Send(InfoBarMessage.Error(SH.ViewModelSettingCheckUpdateFailed));
                    return;
                }

                await LaunchUnpackagedUpdaterAsync(source).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Access to the path '?' is denied.
                // 0x80070002 无法启动服务，原因可能是已被禁用或与其相关联的设备没有启动
                // The process cannot access the file '?' because it is being used by another process.
                // 0x80070005 Attempted to perform an unauthorized operation.
                messenger.Send(InfoBarMessage.Error(ex));
            }
            finally
            {
                Volatile.Write(ref updatePromptActive, 0);
            }
        }
    }

    private async ValueTask InstallMirrorChyanUpdateAsync(string cdk, bool isAlpha, Version? offeredVersion, MsixUpdateProgress updateProgress, IMessenger messenger, CancellationToken token)
    {
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, XamlApplicationLifetime.ShutdownToken);
        try
        {
            await updateProgress.RunAsync(
                progress => InstallMirrorMsixAsync(cdk, isAlpha, offeredVersion, progress, lifetime.Token),
                downloadProgressLimit: MirrorChyanClient.DownloadProgressLimit).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && XamlApplicationLifetime.ShutdownToken.IsCancellationRequested)
        {
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug("Mirror Chyan download cancelled on shutdown", "update"));
        }
        catch (HutaoException ex)
        {
            messenger.Send(InfoBarMessage.Error(ex.Message.TrimEnd()));
        }
    }

    private async Task<DeploymentResult> InstallMirrorMsixAsync(string cdk, bool isAlpha, Version? offeredVersion, IProgress<DeploymentProgress> progress, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(cdk))
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanInvalid);
        }

        PackageManager packageManager = new();
        // UpdatePackageAsync uses the existing package volume and cannot take a target volume.
        RequireSystemPackageVolume(packageManager);
        string path = Path.Combine(Windows.Storage.ApplicationData.Current.TemporaryFolder.Path, "MirrorChyan.msix");
        try
        {
            await DownloadMirrorMsixAsync(cdk.Trim(), isAlpha, offeredVersion, path, progress, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            // Keep Windows' block requests local. Deployment owns the final 20% of progress.
            return await packageManager.UpdatePackageAsync(new Uri(path), [], DeploymentOptions.ForceApplicationShutdown)
                .AsTask(new MirrorChyanInstallProgress(progress))
                .ConfigureAwait(false);
        }
        finally
        {
            TryDeleteMirrorMsix(path);
        }
    }

    private static void TryDeleteMirrorMsix(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug($"Mirror Chyan cleanup failed ({ex.HResult:X8})", "update"));
        }
    }

    private static Uri ValidateMirrorChyanPackage(MirrorChyanMsixPackage package, bool isAlpha, Version? offeredVersion)
    {
        if (isAlpha && (package.Version is not { } version || version <= HutaoRuntime.Version || (offeredVersion is not null && version < offeredVersion)))
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanPackageUnavailable);
        }

        if (!Uri.TryCreate(package.Url, UriKind.Absolute, out Uri? uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0)
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanPackageUnavailable);
        }

        return uri;
    }

    private async Task DownloadMirrorMsixAsync(string cdk, bool isAlpha, Version? offeredVersion, string path, IProgress<DeploymentProgress> progress, CancellationToken token)
    {
        try
        {
            await using FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None, MirrorChyanClient.BufferSize, useAsync: true);
            MirrorChyanMsixPackage package = await GetMirrorMsixPackageAsync(cdk, isAlpha, token).ConfigureAwait(false);
            Uri packageUri = ValidateMirrorChyanPackage(package, isAlpha, offeredVersion);

            using HttpClient client = serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(MirrorChyanClient.DownloadClientName);
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(MirrorChyanClient.DownloadTimeout);
            await MirrorChyanClient.DownloadAsync(client, packageUri, package.Sha256, file,
                (uint? value) => progress.Report(new DeploymentProgress
                {
                    state = value.HasValue ? DeploymentProgressState.Processing : DeploymentProgressState.Queued,
                    percentage = value.GetValueOrDefault(),
                }), timeout.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanForbidden);
        }
        catch (Exception ex) when (ex is HttpRequestException or HttpIOException or JsonException
            || (ex is OperationCanceledException && !token.IsCancellationRequested))
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanNetwork);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanStorage);
        }
    }

    private async ValueTask<Version?> TryGetMirrorAlphaVersionAsync(CancellationToken token)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            MirrorChyanMsixPackage package = await GetMirrorMsixPackageAsync(null, isAlpha: true, timeout.Token).ConfigureAwait(false);
            return package.Version;
        }
        catch (Exception exception) when ((exception is HttpRequestException or IOException or HutaoException or JsonException or OperationCanceledException)
            && !token.IsCancellationRequested)
        {
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug("Mirror Chyan Alpha version lookup failed", "update"));
            return null;
        }
    }

    private async Task<MirrorChyanMsixPackage> GetMirrorMsixPackageAsync(string? cdk, bool isAlpha, CancellationToken token)
    {
        using HttpClient client = serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(MirrorChyanClient.ApiClientName);
        return await MirrorChyanClient.GetPackageAsync(client, cdk, isAlpha, token).ConfigureAwait(false);
    }

    private static bool IsVersionSkipped(Version? version)
    {
        return version is not null && LocalSetting.Get(SettingKeys.SkippedUpdateVersion, string.Empty) == version.ToString();
    }

    private static void SkipVersion(Version? version, IMessenger messenger)
    {
        if (version is null)
        {
            return;
        }

        LocalSetting.Set(SettingKeys.SkippedUpdateVersion, version.ToString());
        messenger.Send(InfoBarMessage.Success(SH.FormatViewTitleUpdatePackageSkipVersionInfoBarMessage(version)));
    }

    private static async ValueTask<Version?> GetRemoteAppInstallerVersionAsync(Uri uri, CancellationToken token)
    {
        using HttpClient client = new();
        using HttpResponseMessage response = await client.GetAsync(uri, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using Stream stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        XDocument descriptor = await XDocument.LoadAsync(stream, LoadOptions.None, token).ConfigureAwait(false);
        XElement? root = descriptor.Root;
        // Duplicate MainPackage elements are also a malformed remote descriptor.
        XElement[] mainPackages = root?.Elements().Where(element => element.Name.LocalName == "MainPackage").Take(2).ToArray() ?? [];
        XElement? main = mainPackages.Length == 1 ? mainPackages[0] : null;
        if (root is null
            || root.Name.LocalName != "AppInstaller"
            || (string?)root.Attribute("Uri") != uri.AbsoluteUri
            || (string?)main?.Attribute("Name") != Package.Current.Id.Name
            || (string?)main?.Attribute("Publisher") != Package.Current.Id.Publisher)
        {
            return null;
        }

        string? value = (string?)main?.Attribute("Version");
        return Version.TryParse(value, out Version? remoteVersion) ? remoteVersion : null;
    }

    private static bool IsPublishPackage() => string.Equals(Package.Current.Id.Name, PublishPackageName, StringComparison.Ordinal);

    private static bool IsAlphaPackage() => string.Equals(Package.Current.Id.Name, AlphaPackageName, StringComparison.OrdinalIgnoreCase);

    private static Uri GetAppInstallerUri(string channel) => new($"https://{AppInstallerHost}/{channel}/Snap.Hutao.Remastered.{channel}.x64.appinstaller");

    private static Uri? GetPackagedAppInstallerUri()
    {
        return Package.Current.Id.Name switch
        {
            PublishPackageName => GetAppInstallerUri("Publish"),
            AlphaPackageName => GetAppInstallerUri("Alpha"),
            "52127695-c6a7-406e-916a-693b905e8ba7" => GetAppInstallerUri("Canary"),
            _ => null,
        };
    }

    private static ValueTask InstallFromFeedAsync(Uri descriptorUri, MsixUpdateProgress updateProgress)
    {
        // Use the Windows deployment API with the hosted XML. This does not require
        // a local descriptor or the browser's ms-appinstaller protocol handler.
        return updateProgress.RunAsync(progress =>
        {
            PackageManager packageManager = new();
            return packageManager.RequestAddPackageByAppInstallerFileAsync(
                descriptorUri,
                AddPackageByAppInstallerOptions.ForceTargetAppShutdown,
                RequireSystemPackageVolume(packageManager)).AsTask(progress);
        });
    }

    private static PackageVolume RequireSystemPackageVolume(PackageManager packageManager)
    {
        // The restriction applies to the MSIX being deployed, regardless of
        // whether deployment starts from a packaged or unpackaged process.
        // https://github.com/SnapHutaoRemasteringProject/Snap.Hutao.Remastered/issues/24
        PackageVolume systemVolume = packageManager.FindPackageVolumes().FirstOrDefault(static volume => volume.IsSystemVolume && !volume.IsOffline)
            ?? throw new InvalidOperationException(SH.ServiceUpdateSystemPackageVolumeUnavailable);

        // An in-place update cannot move an existing package between volumes.
        if (RuntimeEnvironment.IsPackaged
            && !string.Equals(
                Path.GetPathRoot(Package.Current.InstalledLocation.Path),
                Path.GetPathRoot(systemVolume.PackageStorePath),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(SH.ServiceUpdateMovePackageToSystemVolume);
        }

        return systemVolume;
    }

    private async ValueTask LaunchUnpackagedUpdaterAsync(DownloadSourceKind downloadSource)
    {
        using SentrySpanScope span = SentrySpanScope.StartChild("update.launch_updater", $"{downloadSource}");
        string updaterTargetPath = HutaoRuntime.GetDataUpdateCacheDirectoryFile(UpdaterFilename);
        InstalledLocation.CopyFileFromApplicationUri($"ms-appx:///{UpdaterFilename}", updaterTargetPath);

        using (IServiceScope scope = serviceProvider.CreateScope())
        {
            HutaoUserOptions hutaoUserOptions = scope.ServiceProvider.GetRequiredService<HutaoUserOptions>();

            CommandLineBuilder commandLineBuilder = new();
            commandLineBuilder.Append("--update");
            commandLineBuilder.Append("--installer-kind", "Installer");
            if (hutaoUserOptions.IsLoggedIn)
            {
                commandLineBuilder.Append("--api-key", await hutaoUserOptions.GetAccessTokenAsync().ConfigureAwait(false));
            }

            commandLineBuilder.Append("--source", downloadSource.ToString());

            if (downloadSource is DownloadSourceKind.MirrorChyan)
            {
                string cdk = LocalSetting.Get(SettingKeys.MirrorChyanCdk, string.Empty);
                if (!string.IsNullOrEmpty(cdk))
                {
                    commandLineBuilder.Append("--cdk", cdk);
                }

                commandLineBuilder.Append("--res-id", "SnapHutaoRemastered");
            }

            // The updater will request UAC permissions itself
            ProcessFactory.StartUsingShellExecute(commandLineBuilder.ToString(), updaterTargetPath);

            // The EXE installer needs the running executable files to be released.
            ITaskContext taskContext = scope.ServiceProvider.GetRequiredService<ITaskContext>();
            App app = serviceProvider.GetRequiredService<App>();
            taskContext.InvokeOnMainThread(app.Exit);

            // base.Exit() may leave the unpackaged process running.
            SentrySdk.Flush();
            Environment.Exit(0);
        }
    }
}
