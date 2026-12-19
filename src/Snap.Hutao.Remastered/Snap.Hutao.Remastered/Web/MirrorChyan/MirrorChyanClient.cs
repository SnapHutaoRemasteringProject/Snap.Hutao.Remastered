// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.ExceptionService;
using Snap.Hutao.Remastered.Core.Logging;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace Snap.Hutao.Remastered.Web.MirrorChyan;

internal static class MirrorChyanClient
{
    // Match the resources in mirrorchyan_release.yml.
    private const string LatestEndpoint = "https://mirrorchyan.com/api/resources";
    private const string PackagedResourceId = "SnapHutaoRemastered_msix";
    private const string UnpackagedResourceId = "SnapHutaoRemastered";

    public const int BufferSize = 81920;
    public const uint DownloadProgressLimit = 80;
    public const string ApiClientName = nameof(MirrorChyanClient);
    public const string DownloadClientName = nameof(MirrorChyanClient) + ".Download";
    public static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(30);

    public static async Task<MirrorChyanMsixPackage> GetPackageAsync(HttpClient client, string? cdk, bool isAlpha, CancellationToken token)
    {
        string channel = isAlpha ? "alpha" : "stable";
        string endpoint = CreateLatestEndpoint(PackagedResourceId, cdk, channel);
        using HttpResponseMessage response = await client.GetAsync(endpoint, token).ConfigureAwait(false);
        MirrorChyanMsixResponse result = await ReadResponseAsync(response, token).ConfigureAwait(false);
        // The Alpha lookup can return a stable release if no matching Alpha exists.
        if (result.Data is { } package && (!isAlpha || string.Equals(package.Channel, channel, StringComparison.OrdinalIgnoreCase)))
        {
            return package;
        }

        throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanPackageUnavailable);
    }

    public static async ValueTask ReportLaunchAsync(HttpClient client, CancellationToken token)
    {
        try
        {
            // The result is only used by MirrorChyan for launch statistics.
            string resourceId = RuntimeEnvironment.IsPackaged ? PackagedResourceId : UnpackagedResourceId;
            using HttpResponseMessage response = await client
                .GetAsync(CreateLatestEndpoint(resourceId, cdk: null, channel: "stable"), HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug("MirrorChyan launch statistics request failed", "update"));
        }
    }

    private static string CreateLatestEndpoint(string resourceId, string? cdk, string channel)
    {
        return $"{LatestEndpoint}/{resourceId}/latest?os=win&arch=x64&channel={channel}&cdk={Uri.EscapeDataString(cdk ?? string.Empty)}";
    }

    public static async Task DownloadAsync(HttpClient client, Uri uri, string? sha256, Stream destination, Action<uint?> report, CancellationToken token)
    {
        if (sha256 is not { Length: 64 } || !sha256.All(Uri.IsHexDigit))
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanIntegrity);
        }

        // A signed URL is for a single transfer. Never probe it or split it into ranges.
        using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            await ReadResponseAsync(response, token).ConfigureAwait(false);
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanPackageUnavailable);
        }

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using Stream input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        long? contentLength = response.Content.Headers.ContentLength;
        long received = 0;
        byte[] buffer = new byte[BufferSize];
        int count;
        while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            hash.AppendData(buffer, 0, count);
            await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            received += count;
            // Report every write, even when the total is unknown or the percentage has not changed.
            uint? progress = contentLength is > 0
                ? (uint)Math.Min(DownloadProgressLimit, received * DownloadProgressLimit / contentLength.Value)
                : null;
            report(progress);
        }

        string actualSha256 = Convert.ToHexString(hash.GetHashAndReset());
        if (received == 0 || !string.Equals(actualSha256, sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw HutaoException.Throw(SH.ServiceUpdateMirrorChyanIntegrity);
        }
    }

    private static async Task<MirrorChyanMsixResponse> ReadResponseAsync(HttpResponseMessage response, CancellationToken token)
    {
        // A 403 can carry the precise CDK error. Decode it before checking HTTP status.
        MirrorChyanMsixResponse? result;
        try
        {
            result = await response.Content.ReadFromJsonAsync(MirrorChyanMsixJsonContext.Default.MirrorChyanMsixResponse, token).ConfigureAwait(false);
        }
        catch (JsonException) when (!response.IsSuccessStatusCode)
        {
            response.EnsureSuccessStatusCode();
            throw;
        }

        if (result is { Code: not 0 })
        {
            string reason = GetErrorReason(result.Code);
            throw HutaoException.Throw(SH.FormatServiceUpdateMirrorChyanApiError(result.Code, reason));
        }

        response.EnsureSuccessStatusCode();
        return result ?? throw new JsonException("Empty MirrorChyan response.");
    }

    private static string GetErrorReason(int code)
    {
        return code switch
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
    }
}
