// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Service.Game.Configuration;
using Snap.Hutao.Remastered.Service.Game.FileSystem;
using Snap.Hutao.Remastered.Service.Game.Package.Advanced.Model;
using System.Collections.Immutable;
using System.IO;

namespace Snap.Hutao.Remastered.Service.Game.Package.Advanced.PackageOperation;

[Service(ServiceLifetime.Transient, typeof(IGamePackageOperation), Key = GamePackageOperationKind.Update)]
public sealed class GamePackageUpdateOperation : GamePackageOperation
{
    public override async ValueTask ExecuteAsync(GamePackageServiceContext context)
    {
        SophonDecodedBuild? remoteBuild = context.Operation.RemoteBuild;
        ArgumentNullException.ThrowIfNull(remoteBuild);

        ImmutableArray<SophonAssetOperation> diffAssets = context.Information.DiffAssetOperations;
        int downloadTotalChunks = context.Information.DownloadTotalChunks;
        int installTotalChunks = context.Information.InstallTotalChunks;
        long downloadTotalBytes = context.Information.DownloadTotalBytes;
        long installTotalBytes = context.Information.InstallTotalBytes;

        InitializeDuplicatedChunkNames(context, diffAssets.SelectMany(a => a.DiffChunks.Select(c => c.AssetChunk)));

        context.Progress.Report(new GamePackageOperationReport.Reset(SH.ServiceGamePackageAdvancedUpdating, downloadTotalChunks, installTotalChunks, downloadTotalBytes, installTotalBytes));

        if (context.Operation.PatchBuild is { } patchBuild)
        {
            await context.Operation.Asset.InstallOrPatchAssetsAsync(context, patchBuild).ConfigureAwait(false);
            await context.Operation.Asset.DeletePatchDeprecatedFilesAsync(context, patchBuild).ConfigureAwait(false);
        }
        else
        {
            await context.Operation.Asset.UpdateDiffAssetsAsync(context, diffAssets).ConfigureAwait(false);
        }

        await context.Operation.Asset.EnsureChannelSdkAsync(context).ConfigureAwait(false);

        await PrivateVerifyAndRepairAsync(context, remoteBuild, remoteBuild.UncompressedTotalBytes, remoteBuild.TotalChunks).ConfigureAwait(false);

        // The version files and the chunk cleanup are writes too: hold them while the operation is paused.
        await context.WaitForExecutionAsync().ConfigureAwait(false);
        GameInstallationMetadataRepair.Commit(context.Operation.GameFileSystem.GameConfigurationFilePath, context.Operation.GameFileSystem.ScriptVersionFilePath, Version.Parse(remoteBuild.Tag));

        if (Directory.Exists(context.Operation.EffectiveChunksDirectory))
        {
            Directory.Delete(context.Operation.EffectiveChunksDirectory, true);
        }

        // Only now is the update complete; reporting Finish earlier showed completion while files were still written.
        context.Progress.Report(new GamePackageOperationReport.Finish(context.Operation.Kind));
    }
}