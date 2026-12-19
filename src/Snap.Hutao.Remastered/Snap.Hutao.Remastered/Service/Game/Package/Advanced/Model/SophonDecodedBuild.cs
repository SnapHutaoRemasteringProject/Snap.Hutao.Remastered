// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Downloader.Proto;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Game.Package.Advanced.Model;

public sealed class SophonDecodedBuild
{
    private static readonly Func<AssetProperty, int> SumAssetPropertyAssetChunks = property => property.AssetChunks.Count;
    private static readonly Func<SophonDecodedManifest, int> SumSophonDecodedManifestAssets = manifest => manifest.Data.Assets.Sum(SumAssetPropertyAssetChunks);

    public SophonDecodedBuild(string tag, long downloadTotalBytes, long uncompressedTotalBytes, ImmutableArray<SophonDecodedManifest> manifests)
    {
        Tag = tag;
        DownloadTotalBytes = downloadTotalBytes;
        UncompressedTotalBytes = uncompressedTotalBytes;
        Manifests = manifests;
    }

    public string Tag { get; }

    public long DownloadTotalBytes { get; }

    public long UncompressedTotalBytes { get; }

    /// <summary>
    /// One main package and several audio packages followed up.
    /// </summary>
    public ImmutableArray<SophonDecodedManifest> Manifests { get; }

    public int TotalChunks { get => Manifests.Sum(SumSophonDecodedManifestAssets); }

    /// <summary>A copy that keeps only the matching assets, with totals recomputed from them.</summary>
    public SophonDecodedBuild WhereAssets(Func<AssetProperty, bool> predicate)
    {
        long downloadTotalBytes = 0L;
        long uncompressedTotalBytes = 0L;
        ImmutableArray<SophonDecodedManifest>.Builder manifests = ImmutableArray.CreateBuilder<SophonDecodedManifest>();
        foreach (SophonDecodedManifest manifest in Manifests)
        {
            SophonManifestProto data = new();
            foreach (AssetProperty asset in manifest.Data.Assets)
            {
                if (!predicate(asset))
                {
                    continue;
                }

                data.Assets.Add(asset);
                downloadTotalBytes += asset.AssetChunks.Sum(static chunk => chunk.ChunkSize);
                uncompressedTotalBytes += asset.AssetSize;
            }

            if (data.Assets.Count > 0)
            {
                manifests.Add(manifest.WithData(data));
            }
        }

        return new(Tag, downloadTotalBytes, uncompressedTotalBytes, manifests.ToImmutable());
    }
}