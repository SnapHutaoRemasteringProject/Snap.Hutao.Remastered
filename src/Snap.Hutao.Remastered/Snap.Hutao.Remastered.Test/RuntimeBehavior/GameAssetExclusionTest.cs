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
    public void ToDataRelativePathStripsEitherDataFolder()
    {
        Assert.AreEqual(Video, GameAssetExclusion.ToDataRelativePath($"YuanShen_Data/{Video}"));
        Assert.AreEqual(Video, GameAssetExclusion.ToDataRelativePath($"GenshinImpact_Data\\{Video.Replace('/', '\\')}"));
        Assert.IsNull(GameAssetExclusion.ToDataRelativePath("YuanShen.exe"));
        Assert.IsNull(GameAssetExclusion.ToDataRelativePath($"Other_Data/{Video}"));
    }

    [TestMethod]
    public void MissingFileReadsAsEmpty()
    {
        Assert.IsTrue(GameAssetExclusion.Read(gameDirectory).IsEmpty);
    }

    [TestMethod]
    public void WriteThenReadRoundTripsAndDropsUnsafePaths()
    {
        GameAssetExclusion.Write(gameDirectory, [Video, $"/{Video.ToUpperInvariant()}", "../outside.usm", "C:/absolute.usm", "  "]);

        GameAssetExclusion exclusion = GameAssetExclusion.Read(gameDirectory);
        Assert.AreEqual(1, exclusion.Paths.Count);
        Assert.IsTrue(exclusion.Contains($"YuanShen_Data/{Video}"));
        Assert.IsTrue(exclusion.Contains($"genshinimpact_data/{Video.ToUpperInvariant()}"));
        Assert.IsFalse(exclusion.Contains("YuanShen_Data/StreamingAssets/VideoAssets/StandaloneWindows64/Other.usm"));
    }

    [TestMethod]
    public void WritingEmptyListDeletesFile()
    {
        GameAssetExclusion.Write(gameDirectory, [Video]);
        Assert.IsTrue(File.Exists(Path.Combine(gameDirectory, GameAssetExclusion.FileName)));

        GameAssetExclusion.Write(gameDirectory, []);
        Assert.IsFalse(File.Exists(Path.Combine(gameDirectory, GameAssetExclusion.FileName)));
    }

    [TestMethod]
    public void RemoveFromManifestDropsExcludedAssetsAndReportsTheirSize()
    {
        GameAssetExclusion.Write(gameDirectory, [Video]);
        GameAssetExclusion exclusion = GameAssetExclusion.Read(gameDirectory);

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
    public void RemoveFromPatchKeepsSharedPatchFileUntilNoFileUsesIt()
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

        GameAssetExclusion.Write(gameDirectory, [Video]);
        GameAssetExclusion.ExcludedPatchTotals first = GameAssetExclusion.Read(gameDirectory).RemoveFrom(manifest, "7.1");
        Assert.AreEqual(new GameAssetExclusion.ExcludedPatchTotals(0, 0, 100, 1), first);
        Assert.AreEqual(2, manifest.FileDatas.Count);

        GameAssetExclusion.Write(gameDirectory, [Video, Second]);
        GameAssetExclusion.ExcludedPatchTotals second = GameAssetExclusion.Read(gameDirectory).RemoveFrom(manifest, "7.1");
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
