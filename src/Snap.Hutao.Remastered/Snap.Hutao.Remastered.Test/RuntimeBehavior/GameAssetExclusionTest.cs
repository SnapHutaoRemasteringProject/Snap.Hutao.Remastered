using Snap.Hutao.Remastered.Service.Game.Package.Advanced;
using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Downloader.Proto;
using System.IO;

namespace Snap.Hutao.Remastered.Test.RuntimeBehavior;

[TestClass]
public sealed class GameAssetExclusionTest
{
    private const string Video = "StreamingAssets/VideoAssets/StandaloneWindows64/Cs_Test.usm";

    private string gameDirectory = default!;

    [TestInitialize]
    public void Initialize()
    {
        gameDirectory = Path.Combine(Path.GetTempPath(), $"hutao-exclusion-{Guid.NewGuid():N}");
        Directory.CreateDirectory(gameDirectory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        Directory.Delete(gameDirectory, true);
    }

    [TestMethod]
    public void ToRemovableVideoPathAcceptsOnlyFilesInTheVideoFolder()
    {
        Assert.AreEqual(Video, GameAssetExclusion.ToRemovableVideoPath(Video));
        Assert.AreEqual(Video, GameAssetExclusion.ToRemovableVideoPath(Video.Replace('/', '\\')));
        Assert.IsNull(GameAssetExclusion.ToRemovableVideoPath("../config.ini"));
        Assert.IsNull(GameAssetExclusion.ToRemovableVideoPath("StreamingAssets/VideoAssets/../../config.ini"));
        Assert.IsNull(GameAssetExclusion.ToRemovableVideoPath("C:/Windows/notepad.exe"));
        Assert.IsNull(GameAssetExclusion.ToRemovableVideoPath("StreamingAssets/AssetBundles/blocks.blk"));
        Assert.IsNull(GameAssetExclusion.ToRemovableVideoPath("StreamingAssets/VideoAssets/"));
        Assert.IsNull(GameAssetExclusion.ToRemovableVideoPath($"{Video}:stream"));
    }

    [TestMethod]
    public void ToDataRelativePathStripsEitherDataFolder()
    {
        Assert.AreEqual(Video, GameAssetExclusion.ToDataRelativePath($"YuanShen_Data/{Video}"));
        Assert.AreEqual(Video, GameAssetExclusion.ToDataRelativePath($"GenshinImpact_Data\\{Video.Replace('/', '\\')}"));
        Assert.IsNull(GameAssetExclusion.ToDataRelativePath("YuanShen.exe"));
        Assert.IsNull(GameAssetExclusion.ToDataRelativePath($"Other_Data/{Video}"));
    }

    [TestMethod]
    public async Task MissingFileReadsAsEmpty()
    {
        Assert.IsTrue((await GameAssetExclusion.ReadAsync(gameDirectory)).IsEmpty);
    }

    [TestMethod]
    public async Task WriteThenReadRoundTripsAndDropsUnsafePaths()
    {
        await GameAssetExclusion.WriteAsync(gameDirectory, [Video, $"/{Video.ToUpperInvariant()}", "../outside.usm", "C:/absolute.usm", "  "]);

        GameAssetExclusion exclusion = await GameAssetExclusion.ReadAsync(gameDirectory);
        Assert.AreEqual(1, exclusion.Paths.Count);
        Assert.IsTrue(exclusion.Contains($"YuanShen_Data/{Video}"));
        Assert.IsTrue(exclusion.Contains($"genshinimpact_data/{Video.ToUpperInvariant()}"));
        Assert.IsFalse(exclusion.Contains("YuanShen_Data/StreamingAssets/VideoAssets/StandaloneWindows64/Other.usm"));
    }

    [TestMethod]
    public async Task WritingEmptyListDeletesFile()
    {
        await GameAssetExclusion.WriteAsync(gameDirectory, [Video]);
        Assert.IsTrue(File.Exists(Path.Combine(gameDirectory, GameAssetExclusion.FileName)));

        await GameAssetExclusion.WriteAsync(gameDirectory, []);
        Assert.IsFalse(File.Exists(Path.Combine(gameDirectory, GameAssetExclusion.FileName)));
    }

    [TestMethod]
    public async Task RemoveFromManifestDropsExcludedAssetsAndReportsTheirSize()
    {
        await GameAssetExclusion.WriteAsync(gameDirectory, [Video]);
        GameAssetExclusion exclusion = await GameAssetExclusion.ReadAsync(gameDirectory);

        SophonManifestProto manifest = new()
        {
            Assets =
            {
                Asset($"YuanShen_Data/{Video}", 100, 30, 40),
                Asset("YuanShen_Data/StreamingAssets/Kept.blk", 50, 20),
            },
        };

        (long downloadBytes, long bytes) = exclusion.RemoveFrom(manifest);

        Assert.AreEqual(1, manifest.Assets.Count);
        Assert.AreEqual("YuanShen_Data/StreamingAssets/Kept.blk", manifest.Assets[0].AssetName);
        Assert.AreEqual(70L, downloadBytes);
        Assert.AreEqual(100L, bytes);
    }

    [TestMethod]
    public async Task RemoveFromPatchKeepsSharedPatchFileUntilNoFileUsesIt()
    {
        const string Second = "StreamingAssets/VideoAssets/StandaloneWindows64/Cs_Second.usm";
        PatchManifest manifest = new()
        {
            FileDatas =
            {
                PatchedFile($"YuanShen_Data/{Video}", 100, "shared", 500),
                PatchedFile($"YuanShen_Data/{Second}", 200, "shared", 500),
                PatchedFile("YuanShen_Data/StreamingAssets/Kept.blk", 300, "own", 50),
            },
        };

        await GameAssetExclusion.WriteAsync(gameDirectory, [Video]);
        GameAssetExclusion.ExcludedPatchTotals first = (await GameAssetExclusion.ReadAsync(gameDirectory)).RemoveFrom(manifest, "7.1");
        Assert.AreEqual(new GameAssetExclusion.ExcludedPatchTotals(0, 0, 100, 1), first);
        Assert.AreEqual(2, manifest.FileDatas.Count);

        await GameAssetExclusion.WriteAsync(gameDirectory, [Video, Second]);
        GameAssetExclusion.ExcludedPatchTotals second = (await GameAssetExclusion.ReadAsync(gameDirectory)).RemoveFrom(manifest, "7.1");
        Assert.AreEqual(new GameAssetExclusion.ExcludedPatchTotals(500, 1, 200, 1), second);
        Assert.AreEqual(1, manifest.FileDatas.Count);
    }

    private static AssetProperty Asset(string name, long size, params long[] chunkSizes)
    {
        AssetProperty asset = new() { AssetName = name, AssetSize = size };
        foreach (long chunkSize in chunkSizes)
        {
            asset.AssetChunks.Add(new AssetChunk { ChunkSize = chunkSize });
        }

        return asset;
    }

    private static FileData PatchedFile(string name, long size, string patchId, long patchFileSize)
    {
        return new()
        {
            FileName = name,
            FileSize = size,
            PatchesEntries =
            {
                new PatchesEntry { Key = "7.1", PatchInfo = new PatchInfo { Id = patchId, PatchFileSize = patchFileSize } },
            },
        };
    }
}
