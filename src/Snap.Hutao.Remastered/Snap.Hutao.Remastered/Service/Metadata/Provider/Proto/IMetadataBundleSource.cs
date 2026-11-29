// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Metadata.Provider.Proto;

/// <summary>
/// Locates and refreshes the local bundle file. A separate contract so a future git or snapshot
/// source can replace HTTP without touching <see cref="ProtoMetadataProvider"/>.
/// </summary>
public interface IMetadataBundleSource
{
    /// <summary>
    /// Whether <see cref="SynchronizeAsync"/> can observe a remote update. A developer override path
    /// is a fixed local file, so it never starts a background refresh.
    /// </summary>
    bool IsRemoteRefreshEnabled { get; }

    /// <summary>
    /// Returns the local bundle path without touching the network, or null when no usable file is
    /// present. Expired cache entries are removed here.
    /// </summary>
    string? GetLocalBundlePath();

    /// <summary>
    /// Conditionally refreshes the local bundle and returns the usable path. A <c>304</c> or a failed
    /// refresh keeps the previous file; null means no bundle is available (no network and no cached
    /// file). Never deletes the previous bundle on failure.
    /// </summary>
    ValueTask<MetadataBundleSyncResult> SynchronizeAsync(bool reportActivity, CancellationToken token = default);
}
