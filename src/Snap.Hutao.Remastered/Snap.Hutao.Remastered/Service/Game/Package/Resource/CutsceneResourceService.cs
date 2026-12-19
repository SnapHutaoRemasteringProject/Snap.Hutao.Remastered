// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.Diagnostics;
using Snap.Hutao.Remastered.Model.Metadata;
using Snap.Hutao.Remastered.Service.Game.FileSystem;
using Snap.Hutao.Remastered.Service.Game.Package.Advanced;
using Snap.Hutao.Remastered.Service.Metadata;
using System.Collections.Immutable;
using System.IO;
using MetadataCutscene = Snap.Hutao.Remastered.Model.Metadata.Cutscene;

namespace Snap.Hutao.Remastered.Service.Game.Package.Resource;

[Service(ServiceLifetime.Singleton, typeof(ICutsceneResourceService))]
public sealed partial class CutsceneResourceService : ICutsceneResourceService
{
    private readonly IMetadataService metadataService;

    [GeneratedConstructor]
    public partial CutsceneResourceService(IServiceProvider serviceProvider);

    public async ValueTask<ImmutableArray<CutsceneResource>> GetResourcesAsync(IGameFileSystemView gameFileSystem, CancellationToken token = default)
    {
        ImmutableArray<MetadataCutscene> cutscenes = await metadataService.GetCutsceneArrayAsync(token).ConfigureAwait(false);
        ImmutableArray<Chapter> chapters = await metadataService.GetChapterArrayAsync(token).ConfigureAwait(false);
        ImmutableArray<MainQuest> mainQuests = await metadataService.GetMainQuestArrayAsync(token).ConfigureAwait(false);

        Dictionary<uint, Chapter> chapterById = [];
        foreach (Chapter chapter in chapters)
        {
            chapterById.TryAdd(chapter.Id, chapter);
        }

        Dictionary<uint, MainQuest> mainQuestById = [];
        foreach (MainQuest mainQuest in mainQuests)
        {
            mainQuestById.TryAdd(mainQuest.Id, mainQuest);
        }

        GameAssetExclusion exclusion = await GameAssetExclusion.ReadAsync(gameFileSystem.GameDirectory, token).ConfigureAwait(false);
        string dataDirectory = gameFileSystem.DataDirectory;

        ImmutableArray<CutsceneResource>.Builder builder = ImmutableArray.CreateBuilder<CutsceneResource>(cutscenes.Length);
        foreach (MetadataCutscene cutscene in cutscenes)
        {
            if (string.IsNullOrEmpty(cutscene.Path))
            {
                continue;
            }

            // A listed file that is still on disk counts as present, so it can be removed again.
            CutsceneResourceState state = File.Exists(Path.Combine(dataDirectory, cutscene.Path))
                ? CutsceneResourceState.Present
                : exclusion.Paths.Contains(cutscene.Path) ? CutsceneResourceState.Removed : CutsceneResourceState.Missing;

            chapterById.TryGetValue(cutscene.ChapterId, out Chapter? chapter);
            mainQuestById.TryGetValue(cutscene.QuestId, out MainQuest? mainQuest);

            builder.Add(new()
            {
                Path = cutscene.Path,
                Title = mainQuest?.Title ?? chapter?.Title ?? Path.GetFileNameWithoutExtension(cutscene.Path),
                Description = FormatDescription(chapter, cutscene),
                Version = cutscene.Version,
                Traveler = cutscene.Traveler,
                Size = cutscene.Size,
                State = state,
            });
        }

        return [.. builder
            .OrderByDescending(static resource => Version.TryParse(resource.Version, out Version? version) ? version : new())
            .ThenBy(static resource => resource.Description, StringComparer.CurrentCulture)
            .ThenBy(static resource => resource.Path, StringComparer.OrdinalIgnoreCase)];
    }

    public async ValueTask<ImmutableArray<string>> RemoveAsync(IGameFileSystemView gameFileSystem, IReadOnlyCollection<string> paths)
    {
        using SentrySpanScope span = SentrySpanScope.StartOperation("game.cutscene.remove", "game");
        span.SetData("game.cutscene.count", paths.Count);

        string gameDirectory = gameFileSystem.GameDirectory;
        string dataDirectory = gameFileSystem.DataDirectory;
        ImmutableArray<string>.Builder failed = ImmutableArray.CreateBuilder<string>();

        // Metadata is input: only a normalized path inside the video folder is recorded or deleted.
        List<string> removable = [];
        foreach (string path in paths)
        {
            if (GameAssetExclusion.ToRemovableVideoPath(path) is { } videoPath)
            {
                removable.Add(videoPath);
            }
            else
            {
                failed.Add(path);
            }
        }

        ImmutableHashSet<string> previous = (await GameAssetExclusion.ReadAsync(gameDirectory).ConfigureAwait(false)).Paths;

        // Record the removal before deleting: if the process dies halfway, the files already
        // gone stay excluded instead of being downloaded again by the next verify.
        await GameAssetExclusion.WriteAsync(gameDirectory, previous.Union(removable)).ConfigureAwait(false);

        List<string> notDeleted = [];
        foreach (string path in removable)
        {
            try
            {
                File.Delete(Path.Combine(dataDirectory, path));
            }
            catch (IOException)
            {
                // Locked or in use: the file stays, so it must not stay on the list.
                notDeleted.Add(path);
            }
            catch (UnauthorizedAccessException)
            {
                notDeleted.Add(path);
            }
        }

        if (notDeleted.Count > 0)
        {
            // Keep the list truthful: a file still on disk would otherwise be skipped by
            // updates and go stale.
            await GameAssetExclusion.WriteAsync(gameDirectory, previous.Union(removable).Except(notDeleted, StringComparer.OrdinalIgnoreCase)).ConfigureAwait(false);
            failed.AddRange(notDeleted);
        }

        return failed.ToImmutable();
    }

    public async ValueTask UnmarkRemovedAsync(IGameFileSystemView gameFileSystem, IReadOnlyCollection<string> paths)
    {
        string gameDirectory = gameFileSystem.GameDirectory;
        GameAssetExclusion exclusion = await GameAssetExclusion.ReadAsync(gameDirectory).ConfigureAwait(false);
        await GameAssetExclusion.WriteAsync(gameDirectory, exclusion.Paths.Except(paths)).ConfigureAwait(false);
    }

    private static string FormatDescription(Chapter? chapter, MetadataCutscene cutscene)
    {
        string? chapterText = chapter switch
        {
            { Number: { Length: > 0 } number, Title: { Length: > 0 } title } => $"{number} {title}",
            { Title: { Length: > 0 } title } => title,
            _ => default,
        };

        string traveler = cutscene.Traveler switch
        {
            CutsceneTraveler.Boy => SH.ServiceGameCutsceneTravelerBoy,
            CutsceneTraveler.Girl => SH.ServiceGameCutsceneTravelerGirl,
            _ => string.Empty,
        };

        return string.Join(" · ", new[] { chapterText, cutscene.Version, traveler }.Where(static part => !string.IsNullOrEmpty(part)));
    }
}
