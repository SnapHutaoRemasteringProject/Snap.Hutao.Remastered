// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Web.MirrorChyan;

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
