// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.Logging;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using Windows.Management.Deployment;

namespace Snap.Hutao.Remastered.Service.Update;

public sealed partial class UpdateService
{
    private static async Task<DeploymentResult> InstallMirrorMsixAsync(string cdk, bool isAlpha, Version? offeredVersion, IProgress<DeploymentProgress> progress, CancellationToken token)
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
                // Windows may still hold the file. The next download replaces it.
            }
        }
    }

    private static async Task DownloadMirrorMsixAsync(string cdk, bool isAlpha, Version? offeredVersion, string path, IProgress<DeploymentProgress> progress, CancellationToken token)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(cdk))
            {
                throw new MirrorChyanException(SH.ServiceUpdateMirrorChyanInvalid);
            }

            await using FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            MirrorChyanMsixPackage package = await GetMirrorMsixPackageAsync(cdk.Trim(), isAlpha, token).ConfigureAwait(false);
            if ((isAlpha && (package.Version is not { } version || version <= HutaoRuntime.Version || (offeredVersion is not null && version < offeredVersion)))
                || !Uri.TryCreate(package.Url, UriKind.Absolute, out Uri? packageUri)
                || packageUri.Scheme != Uri.UriSchemeHttps
                || packageUri.UserInfo.Length != 0)
            {
                throw new InvalidDataException();
            }

            using HttpClient client = new();
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(30));
            await MirrorChyanClient.DownloadAsync(client, packageUri, package.Sha256, file,
                value => progress.Report(new DeploymentProgress { state = DeploymentProgressState.Processing, percentage = value }), timeout.Token).ConfigureAwait(false);
        }
        catch (MirrorChyanApiException ex)
        {
            string reason = ex.Code switch
            {
                7001 => SH.ServiceUpdateMirrorChyanExpired,
                7002 => SH.ServiceUpdateMirrorChyanInvalid,
                7003 => SH.ServiceUpdateMirrorChyanQuota,
                7004 => SH.ServiceUpdateMirrorChyanMismatch,
                7005 => SH.ServiceUpdateMirrorChyanBlocked,
                8001 => SH.ServiceUpdateMirrorChyanMissing,
                1001 or 8002 or 8003 or 8004 => SH.ServiceUpdateMirrorChyanParameters,
                8009 => SH.ServiceUpdateMirrorChyanTestKey,
                _ => SH.ServiceUpdateMirrorChyanUnknown,
            };
            throw new MirrorChyanException(SH.FormatServiceUpdateMirrorChyanApiError(ex.Code, reason));
        }
        catch (InvalidDataException)
        {
            throw new MirrorChyanException(SH.ServiceUpdateMirrorChyanPackageUnavailable);
        }
        catch (CryptographicException)
        {
            throw new MirrorChyanException(SH.ServiceUpdateMirrorChyanIntegrity);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            throw new MirrorChyanException(SH.ServiceUpdateMirrorChyanForbidden);
        }
        catch (Exception ex) when (ex is HttpRequestException or HttpIOException or JsonException || (ex is OperationCanceledException && !token.IsCancellationRequested))
        {
            throw new MirrorChyanException(SH.ServiceUpdateMirrorChyanNetwork);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new MirrorChyanException(SH.ServiceUpdateMirrorChyanStorage);
        }
    }

    private static async ValueTask<Version?> TryGetMirrorAlphaVersionAsync(CancellationToken token)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            MirrorChyanMsixPackage package = await GetMirrorMsixPackageAsync(null, isAlpha: true, timeout.Token).ConfigureAwait(false);
            return package.Version;
        }
        catch (Exception exception) when ((exception is HttpRequestException or IOException or InvalidDataException or MirrorChyanApiException or JsonException or OperationCanceledException)
            && !token.IsCancellationRequested)
        {
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug("Mirror Chyan Alpha version lookup failed", "update"));
            return null;
        }
    }

    private static async Task<MirrorChyanMsixPackage> GetMirrorMsixPackageAsync(string? cdk, bool isAlpha, CancellationToken token)
    {
        // Keep the CDK outside tracing handlers and never forward it on redirects.
        using HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
        return await MirrorChyanClient.GetPackageAsync(client, cdk, isAlpha, token).ConfigureAwait(false);
    }

    private sealed class MirrorChyanException(string message) : Exception(message);

    private sealed class InstallProgress(IProgress<DeploymentProgress> progress) : IProgress<DeploymentProgress>
    {
        public void Report(DeploymentProgress value)
        {
            value.percentage = 80 + (value.percentage / 5);
            progress.Report(value);
        }
    }
}
