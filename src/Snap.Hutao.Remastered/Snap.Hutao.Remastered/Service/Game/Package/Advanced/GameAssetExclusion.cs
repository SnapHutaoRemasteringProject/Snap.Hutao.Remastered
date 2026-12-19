// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Downloader.Proto;
using System.Collections.Immutable;
using System.IO;
using System.Text;

namespace Snap.Hutao.Remastered.Service.Game.Package.Advanced;

/// <summary>
/// The game assets a user removed from one installation, kept in the game folder so the list
/// travels with the game. Install, verify, update and predownload skip every listed asset.
/// </summary>
/// <remarks>
/// Paths are relative to the data folder (<c>StreamingAssets/VideoAssets/…</c>, the form the
/// Cutscene metadata uses), so the list stays valid when the server switches the data folder
/// between <see cref="GameConstants.YuanShenData"/> and <see cref="GameConstants.GenshinImpactData"/>.
/// </remarks>
public sealed class GameAssetExclusion
{
    public const string FileName = "snap_hutao_excluded_assets.txt";

    /// <summary>The only folder the cutscene manager deletes from, relative to the data folder.</summary>
    public const string VideoFolder = "StreamingAssets/VideoAssets/";

    public static readonly GameAssetExclusion Empty = new(ImmutableHashSet<string>.Empty.WithComparer(StringComparer.OrdinalIgnoreCase));

    private GameAssetExclusion(ImmutableHashSet<string> paths)
    {
        Paths = paths;
    }

    /// <summary>Data-folder-relative paths, compared case-insensitively, with forward slashes.</summary>
    public ImmutableHashSet<string> Paths { get; }

    public bool IsEmpty { get => Paths.IsEmpty; }

    public static async ValueTask<GameAssetExclusion> ReadAsync(string gameDirectory, CancellationToken token = default)
    {
        string filePath = Path.Combine(gameDirectory, FileName);
        if (!File.Exists(filePath))
        {
            return Empty;
        }

        string[] lines = await File.ReadAllLinesAsync(filePath, Encoding.UTF8, token).ConfigureAwait(false);
        ImmutableHashSet<string>.Builder builder = ImmutableHashSet.CreateBuilder<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines)
        {
            if (NormalizeDataRelativePath(line) is { } path)
            {
                builder.Add(path);
            }
        }

        return new(builder.ToImmutable());
    }

    /// <summary>Replaces the stored list. An empty list removes the file.</summary>
    public static async ValueTask WriteAsync(string gameDirectory, IEnumerable<string> dataRelativePaths, CancellationToken token = default)
    {
        string filePath = Path.Combine(gameDirectory, FileName);
        string[] lines = [.. dataRelativePaths
            .Select(NormalizeDataRelativePath)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];

        if (lines.Length is 0)
        {
            File.Delete(filePath);
            return;
        }

        // Write beside the target and swap, so a crash never leaves a half-written list.
        string tempPath = $"{filePath}.tmp";
        await File.WriteAllLinesAsync(tempPath, lines, new UTF8Encoding(false), token).ConfigureAwait(false);
        File.Move(tempPath, filePath, true);
    }

    /// <summary>
    /// Maps a Sophon asset name (<c>YuanShen_Data/StreamingAssets/…</c>) to its data-folder-relative path,
    /// or <see langword="null"/> when the asset is not inside a data folder.
    /// </summary>
    public static string? ToDataRelativePath(string assetName)
    {
        string normalized = assetName.Replace('\\', '/');
        int separator = normalized.IndexOf('/', StringComparison.Ordinal);
        if (separator <= 0)
        {
            return null;
        }

        ReadOnlySpan<char> root = normalized.AsSpan(0, separator);
        if (!root.Equals(GameConstants.YuanShenData, StringComparison.OrdinalIgnoreCase) && !root.Equals(GameConstants.GenshinImpactData, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return normalized[(separator + 1)..];
    }

    /// <summary>
    /// Returns the normalized path when it names a file inside <see cref="VideoFolder"/>, or
    /// <see langword="null"/>. Anything else must never be deleted or recorded, whatever the metadata says.
    /// </summary>
    public static string? ToRemovableVideoPath(string path)
    {
        return NormalizeDataRelativePath(path) is { } normalized
            && normalized.Length > VideoFolder.Length
            && normalized.StartsWith(VideoFolder, StringComparison.OrdinalIgnoreCase)
            ? normalized
            : null;
    }

    public bool Contains(string assetName)
    {
        return !Paths.IsEmpty && ToDataRelativePath(assetName) is { } path && Paths.Contains(path);
    }

    /// <summary>
    /// Drops the assets the user removed, so no operation downloads them again.
    /// Returns the compressed and uncompressed bytes taken out of the manifest totals.
    /// </summary>
    public (long DownloadBytes, long Bytes) RemoveFrom(SophonManifestProto manifest)
    {
        if (IsEmpty)
        {
            return default;
        }

        long downloadBytes = 0L;
        long bytes = 0L;
        for (int index = manifest.Assets.Count - 1; index >= 0; index--)
        {
            AssetProperty asset = manifest.Assets[index];
            if (!Contains(asset.AssetName))
            {
                continue;
            }

            downloadBytes += asset.AssetChunks.Sum(static chunk => chunk.ChunkSize);
            bytes += asset.AssetSize;
            manifest.Assets.RemoveAt(index);
        }

        return (downloadBytes, bytes);
    }

    /// <summary>
    /// Drops the patches of removed assets. Several files can share one patch file, so a patch file
    /// only leaves the download totals once no remaining file uses it.
    /// </summary>
    public ExcludedPatchTotals RemoveFrom(PatchManifest manifest, string originalTag)
    {
        if (IsEmpty)
        {
            return default;
        }

        Dictionary<string, long> patchFileSizesBefore = GetPatchFileSizes(manifest, originalTag);

        long installBytes = 0L;
        long installFiles = 0L;
        for (int index = manifest.FileDatas.Count - 1; index >= 0; index--)
        {
            FileData fileData = manifest.FileDatas[index];
            if (!Contains(fileData.FileName))
            {
                continue;
            }

            if (fileData.PatchesEntries.Any(entry => entry.Key == originalTag))
            {
                installBytes += fileData.FileSize;
                installFiles++;
            }

            manifest.FileDatas.RemoveAt(index);
        }

        Dictionary<string, long> patchFileSizesAfter = GetPatchFileSizes(manifest, originalTag);

        long downloadBytes = 0L;
        long downloadFiles = 0L;
        foreach ((string patchId, long patchFileSize) in patchFileSizesBefore)
        {
            if (!patchFileSizesAfter.ContainsKey(patchId))
            {
                downloadBytes += patchFileSize;
                downloadFiles++;
            }
        }

        return new(downloadBytes, downloadFiles, installBytes, installFiles);

        static Dictionary<string, long> GetPatchFileSizes(PatchManifest manifest, string originalTag)
        {
            Dictionary<string, long> sizes = [];
            foreach (FileData fileData in manifest.FileDatas)
            {
                if (fileData.PatchesEntries.FirstOrDefault(entry => entry.Key == originalTag) is { PatchInfo: { } patchInfo })
                {
                    sizes.TryAdd(patchInfo.Id, patchInfo.PatchFileSize);
                }
            }

            return sizes;
        }
    }

    private static string? NormalizeDataRelativePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string normalized = path.Trim().Replace('\\', '/').TrimStart('/');

        // Never let a listed path escape the data folder (no rooted paths, parent segments or NTFS streams).
        if (normalized.Length is 0 || Path.IsPathRooted(normalized) || normalized.Contains(':', StringComparison.Ordinal) || normalized.Split('/').Any(segment => segment is ".." or "."))
        {
            return null;
        }

        return normalized;
    }

    public readonly record struct ExcludedPatchTotals(long DownloadBytes, long DownloadFiles, long InstallBytes, long InstallFiles);
}
