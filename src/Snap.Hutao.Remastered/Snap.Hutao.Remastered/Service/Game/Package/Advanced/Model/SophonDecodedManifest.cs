// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Downloader.Proto;

namespace Snap.Hutao.Remastered.Service.Game.Package.Advanced.Model;

public sealed class SophonDecodedManifest
{
    public SophonDecodedManifest(string urlPrefix, string urlSuffix, SophonManifestProto sophonData)
    {
        UrlPrefix = string.Intern(urlPrefix);
        UrlSuffix = string.IsNullOrEmpty(urlSuffix) ? string.Empty : string.Intern($"?{urlSuffix}");
        Data = sophonData;
    }

    private SophonDecodedManifest(SophonDecodedManifest source, SophonManifestProto sophonData)
    {
        // UrlSuffix already carries its leading '?': copy it rather than rebuilding it.
        UrlPrefix = source.UrlPrefix;
        UrlSuffix = source.UrlSuffix;
        Data = sophonData;
    }

    public string UrlPrefix { get; }

    public string UrlSuffix { get; }

    public SophonManifestProto Data { get; }

    public SophonDecodedManifest WithData(SophonManifestProto sophonData)
    {
        return new(this, sophonData);
    }
}