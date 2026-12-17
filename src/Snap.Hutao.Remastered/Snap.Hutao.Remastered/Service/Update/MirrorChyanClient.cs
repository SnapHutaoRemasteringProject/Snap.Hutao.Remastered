// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.ExceptionService;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace Snap.Hutao.Remastered.Service.Update;

internal static class MirrorChyanClient
{
    public const int BufferSize = 81920;
    public const uint DownloadProgressLimit = 80;
    public const string ApiClientName = nameof(MirrorChyanClient);
    public const string DownloadClientName = nameof(MirrorChyanClient) + ".Download";

    public static async Task<MirrorChyanMsixPackage> GetPackageAsync(HttpClient client, string? cdk, bool isAlpha, CancellationToken token)
    {
        string channel = isAlpha ? "alpha" : "stable";
        string endpoint = $"https://mirrorchyan.com/api/resources/SnapHutaoRemastered_msix/latest?os=win&arch=x64&channel={channel}&cdk={Uri.EscapeDataString(cdk ?? string.Empty)}";
        using HttpResponseMessage response = await client.GetAsync(endpoint, token).ConfigureAwait(false);
        MirrorChyanMsixResponse result = await ReadResponseAsync(response, token).ConfigureAwait(false);
        if (result.Data is { } package && (!isAlpha || string.Equals(package.Channel, channel, StringComparison.OrdinalIgnoreCase)))
        {
            return package;
        }

        throw new InvalidDataException();
    }

    public static async Task DownloadAsync(HttpClient client, Uri uri, string? sha256, Stream destination, Action<uint?> report, CancellationToken token)
    {
        if (sha256 is not { Length: 64 } || !sha256.All(Uri.IsHexDigit))
        {
            throw new CryptographicException();
        }

        // A signed URL is for a single transfer. Never probe it or split it into ranges.
        using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            await ReadResponseAsync(response, token).ConfigureAwait(false);
            throw new InvalidDataException();
        }

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using Stream input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        long? length = response.Content.Headers.ContentLength;
        long received = 0;
        byte[] buffer = new byte[BufferSize];
        int count;
        while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            hash.AppendData(buffer, 0, count);
            await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            received += count;
            // Report every write, even when the total is unknown or the percentage has not changed.
            report(length is > 0 ? (uint)Math.Min(DownloadProgressLimit, received * DownloadProgressLimit / length.Value) : null);
        }

        if (received == 0 || !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new CryptographicException();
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
            string reason = result.Code switch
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
            throw HutaoException.Throw(SH.FormatServiceUpdateMirrorChyanApiError(result.Code, reason));
        }

        response.EnsureSuccessStatusCode();
        return result ?? throw new JsonException();
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(MirrorChyanMsixResponse))]
internal sealed partial class MirrorChyanMsixJsonContext : JsonSerializerContext;

internal sealed class MirrorChyanMsixResponse
{
    public required int Code { get; init; }

    public MirrorChyanMsixPackage? Data { get; init; }
}

internal sealed class MirrorChyanMsixPackage
{
    public string? Sha256 { get; init; }

    public string? Url { get; init; }

    public string? Channel { get; init; }

    [JsonPropertyName("version_name")]
    public string? VersionName { get; init; }

    [JsonIgnore]
    public Version? Version => System.Version.TryParse(VersionName?.TrimStart('v', 'V'), out Version? version) ? version : null;
}
