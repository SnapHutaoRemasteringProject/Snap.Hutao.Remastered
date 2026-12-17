// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.ExceptionService;
using Snap.Hutao.Remastered.Core.Logging;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using Windows.Management.Deployment;

namespace Snap.Hutao.Remastered.Service.Update;

public sealed partial class UpdateService
{
    private async Task<DeploymentResult> InstallMirrorMsixAsync(string cdk, bool isAlpha, Version? offeredVersion, IProgress<DeploymentProgress> progress, CancellationToken token)
    {
        PackageManager packageManager = new();
        RequireSystemPackageVolume(packageManager);
        string path = Path.Combine(Windows.Storage.ApplicationData.Current.TemporaryFolder.Path, "MirrorChyan.msix");
        try
        {
            await DownloadMirrorMsixAsync(cdk, isAlpha, offeredVersion, path, progress, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            // Keep Windows' block requests local. Deployment owns the final 20% of progress.
            return await packageManager.UpdatePackageAsync(new Uri(path), [], DeploymentOptions.ForceApplicationShutdown)
                .AsTask(new InstallProgress(progress)).ConfigureAwait(false);
        }
        finally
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
    }

    private static Uri GetMirrorPackageUri(MirrorChyanMsixPackage package, bool isAlpha, Version? offeredVersion)
    {
        if (isAlpha)
        {
            Version version = package.Version ?? throw new InvalidDataException();
            if (version <= HutaoRuntime.Version || (offeredVersion is not null && version < offeredVersion))
            {
                throw new InvalidDataException();
            }
        }

        if (!Uri.TryCreate(package.Url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0)
        {
            throw new InvalidDataException();
        }

        return uri;
    }

    private async Task DownloadMirrorMsixAsync(string cdk, bool isAlpha, Version? offeredVersion, string path, IProgress<DeploymentProgress> progress, CancellationToken token)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(cdk))
            {
                throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanInvalid);
            }

            await using FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None, MirrorChyanClient.BufferSize, useAsync: true);
            MirrorChyanMsixPackage package = await GetMirrorMsixPackageAsync(cdk.Trim(), isAlpha, token).ConfigureAwait(false);
            Uri packageUri = GetMirrorPackageUri(package, isAlpha, offeredVersion);

            using HttpClient client = serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(MirrorChyanClient.DownloadClientName);
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(30));
            await MirrorChyanClient.DownloadAsync(client, packageUri, package.Sha256, file,
                (uint? value) => progress.Report(new DeploymentProgress
                {
                    state = value.HasValue ? DeploymentProgressState.Processing : DeploymentProgressState.Queued,
                    percentage = value.GetValueOrDefault(),
                }), timeout.Token).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanPackageUnavailable);
        }
        catch (CryptographicException)
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanIntegrity);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanForbidden);
        }
        catch (Exception ex) when (ex is HttpRequestException or HttpIOException or JsonException || (ex is OperationCanceledException && !token.IsCancellationRequested))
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
        catch (Exception exception) when ((exception is HttpRequestException or IOException or InvalidDataException or HutaoException or JsonException or OperationCanceledException)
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

    private sealed class InstallProgress(IProgress<DeploymentProgress> progress) : IProgress<DeploymentProgress>
    {
        public void Report(DeploymentProgress value)
        {
            const uint Start = MirrorChyanClient.DownloadProgressLimit;
            value.percentage = Start + (value.percentage * (100 - Start) / 100);
            progress.Report(value);
        }
    }
}
