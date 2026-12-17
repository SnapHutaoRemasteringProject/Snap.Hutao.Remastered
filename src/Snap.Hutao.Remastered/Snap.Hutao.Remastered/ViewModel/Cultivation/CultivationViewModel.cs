// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.Database;
using Snap.Hutao.Remastered.Core.Diagnostics;
using Snap.Hutao.Remastered.Core.ExceptionService;
using Snap.Hutao.Remastered.Core.Logging;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.Model.Entity;
using Snap.Hutao.Remastered.Model.Metadata;
using Snap.Hutao.Remastered.Model.Primitive;
using Snap.Hutao.Remastered.Service.AvatarInfo;
using Snap.Hutao.Remastered.Service.Backpack;
using Snap.Hutao.Remastered.Service.Cultivation;
using Snap.Hutao.Remastered.Service.Cultivation.Consumption;
using Snap.Hutao.Remastered.Service.Cultivation.Offline;
using Snap.Hutao.Remastered.Service.Inventory;
using Snap.Hutao.Remastered.Service.Metadata;
using Snap.Hutao.Remastered.Service.Metadata.ContextAbstraction;
using Snap.Hutao.Remastered.Service.Navigation;
using Snap.Hutao.Remastered.Service.Notification;
using Snap.Hutao.Remastered.Service.User;
using Snap.Hutao.Remastered.Service.Yae;
using Snap.Hutao.Remastered.UI.Xaml.Control.AutoSuggestBox;
using Snap.Hutao.Remastered.UI.Xaml.Data;
using Snap.Hutao.Remastered.UI.Xaml.View.Dialog;
using Snap.Hutao.Remastered.ViewModel.Game;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics;
using AvatarPromotionDelta = Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Event.Calculate.AvatarPromotionDelta;
using CalculateBatchConsumption = Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Event.Calculate.BatchConsumption;
using DetailedCharacter = Snap.Hutao.Remastered.Web.Hoyolab.Takumi.GameRecord.Avatar.DetailedCharacter;
using PromotionDelta = Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Event.Calculate.PromotionDelta;

namespace Snap.Hutao.Remastered.ViewModel.Cultivation;

[SuppressMessage("", "CA1001")]
[BindableCustomPropertyProvider]
[Service(ServiceLifetime.Scoped)]
public sealed partial class CultivationViewModel : Abstraction.ViewModel
{
    private readonly ExclusiveTokenProvider exclusiveTokenProvider = new();

    private readonly IBackpackService backpackService;
    private readonly AvatarInfoRepositoryOperation avatarInfoRepositoryOperation;
    private readonly IContentDialogFactory contentDialogFactory;
    private readonly ICultivationService cultivationService;
    private readonly INavigationService navigationService;
    private readonly IInventoryService inventoryService;
    private readonly IServiceProvider serviceProvider;
    private readonly IMetadataService metadataService;
    private readonly ITaskContext taskContext;
    private readonly IUserService userService;
    private readonly IYaeService yaeService;
    private readonly IMessenger messenger;

    private CultivationMetadataContext? metadataContext;

    [GeneratedConstructor]
    public partial CultivationViewModel(IServiceProvider serviceProvider);

    public IAdvancedDbCollectionView<CultivateProject>? Projects
    {
        get;
        set
        {
            AdvancedCollectionViewCurrentChanged.Detach(field, OnCurrentProjectChanged);
            SetProperty(ref field, value);
            AdvancedCollectionViewCurrentChanged.Attach(field, OnCurrentProjectChanged);
        }
    }

    [ObservableProperty]
    public partial ImmutableArray<InventoryItemView> InventoryItems { get; set; } = [];

    [ObservableProperty]
    public partial IAdvancedCollectionView<CultivateEntryView>? CultivateEntries { get; set; }

    [ObservableProperty]
    public partial bool EntriesUpdating { get; set; }

    [ObservableProperty]
    public partial bool IncompleteFirst { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<StatisticsCultivateItem>? StatisticsItems { get; set; }

    [ObservableProperty]
    public partial ResinStatistics? ResinStatistics { get; set; }

    [ObservableProperty]
    public partial SearchData? SearchData { get; set; }

    protected override async ValueTask<bool> LoadOverrideAsync(CancellationToken token)
    {
        string stage = "Starting";
        void ReportStage(string next)
        {
            stage = next;
            Debug.WriteLine($"[Cultivation.Load] {stage}");
        }

        try
        {
            ReportStage("Waiting for metadata initialization");
            if (!await metadataService.InitializeAsync().ConfigureAwait(false))
            {
                return false;
            }

            ReportStage("Loading cultivation metadata context");
            metadataContext = await metadataService.GetContextAsync<CultivationMetadataContext>(token).ConfigureAwait(false);
            ReportStage("Creating search tokens");
            SearchData searchData = SearchData.CreateForCultivation();

            ReportStage("Waiting for view-model critical section");
            using (await EnterCriticalSectionAsync().ConfigureAwait(false))
            {
                ReportStage("Loading projects");
                IAdvancedDbCollectionView<CultivateProject> projects = await cultivationService.GetProjectCollectionAsync().ConfigureAwait(false);
                await taskContext.SwitchToMainThreadAsync();
                ReportStage("Publishing projects");
                Projects = projects;
                Projects.MoveCurrentTo(Projects.Source.SelectedOrFirstOrDefault());
            }

            // Force update when re-entering the page
            if (Projects.CurrentItem is not null && CultivateEntries is null)
            {
                ReportStage("Loading current project entries");
                await UpdateEntryCollectionAsync(Projects.CurrentItem).ConfigureAwait(false);
            }

            await taskContext.SwitchToMainThreadAsync();
            ReportStage("Publishing search tokens");
            SearchData = searchData;
            ReportStage("Load override completed");

            return true;
        }
        catch (Exception exception)
        {
            // SafeForget reports the original exception to Sentry. Retain the
            // failing step there as well as in Visual Studio's Debug output.
            exception.Data["Cultivation.LoadStage"] = stage;
            Debug.WriteLine($"[Cultivation.Load] Failed at {stage}: {exception}");
            throw;
        }
    }

    protected override void UninitializeOverride()
    {
        using (Projects?.SuppressChangeCurrentItem())
        {
            Projects = default;
        }
    }

    private void OnCurrentProjectChanged(object? sender, object? e)
    {
        UpdateEntryCollectionAsync(Projects?.CurrentItem).SafeForget();
    }

    [Command("AddProjectCommand")]
    private async Task AddProjectAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Add project", "CultivationViewModel.Command"));

        CultivateProjectDialog dialog = await contentDialogFactory.CreateInstanceAsync<CultivateProjectDialog>(serviceProvider).ConfigureAwait(false);
        (bool isOk, CultivateProject project) = await dialog.CreateProjectAsync().ConfigureAwait(false);

        if (!isOk)
        {
            return;
        }

        InfoBarMessage message = await cultivationService.TryAddProjectAsync(project).ConfigureAwait(false) switch
        {
            ProjectAddResultKind.Added => InfoBarMessage.Success(SH.ViewModelCultivationProjectAdded),
            ProjectAddResultKind.InvalidName => InfoBarMessage.Information(SH.ViewModelCultivationProjectInvalidName),
            ProjectAddResultKind.AlreadyExists => InfoBarMessage.Information(SH.ViewModelCultivationProjectAlreadyExists),
            _ => throw HutaoException.NotSupported(),
        };

        messenger.Send(message);
    }

    [Command("RemoveProjectCommand")]
    private async Task RemoveProjectAsync(CultivateProject? project)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Remove project", "CultivationViewModel.Command"));

        if (project is null)
        {
            return;
        }

        ContentDialogResult result = await contentDialogFactory
            .CreateForConfirmCancelAsync(
                SH.ViewModelCultivationRemoveProjectTitle,
                SH.ViewModelCultivationRemoveProjectContent)
            .ConfigureAwait(false);

        if (result is not ContentDialogResult.Primary)
        {
            return;
        }

        await cultivationService.RemoveProjectAsync(project).ConfigureAwait(false);
        await taskContext.SwitchToMainThreadAsync();
        Projects?.MoveCurrentToFirst();
    }

    private async ValueTask UpdateEntryCollectionAsync(CultivateProject? project, bool refresh = false)
    {
        if (project is null)
        {
            return;
        }

        await taskContext.SwitchToMainThreadAsync();
        EntriesUpdating = true;

        try
        {
            CultivationMetadataContext context = await metadataService
                .GetContextAsync<CultivationMetadataContext>()
                .ConfigureAwait(false);

            ObservableCollection<CultivateEntryView> entries = await cultivationService
                .GetCultivateEntryCollectionAsync(project, context, refresh)
                .ConfigureAwait(false);

            await taskContext.SwitchToMainThreadAsync();

            IAdvancedCollectionView<CultivateEntryView> entriesView = entries.AsAdvancedCollectionView();
            entriesView.Filter = CultivateEntryViewFilter.Compile(SearchData, context);
            CultivateEntries = entriesView;

            await UpdateInventoryItemsAsync().ConfigureAwait(false);

            await taskContext.SwitchToMainThreadAsync();

            await UpdateStatisticsItemsAsync().ConfigureAwait(false);
        }
        finally
        {
            await taskContext.SwitchToMainThreadAsync();
            EntriesUpdating = false;
        }
    }

    [Command("RemoveEntryCommand")]
    private async Task RemoveEntryAsync(CultivateEntryView? entry)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Remove entry", "CultivationViewModel.Command"));

        await taskContext.SwitchToMainThreadAsync();
        if (entry is not null && CultivateEntries is { } entries)
        {
            int index = entries.Source.IndexOf(entry);
            if (index < 0 || !entries.Remove(entry)) return;
            try
            {
                await cultivationService.RemoveCultivateEntryAsync(entry.EntryId).ConfigureAwait(false);
            }
            catch
            {
                await taskContext.SwitchToMainThreadAsync();
                entries.Source.Insert(Math.Min(index, entries.Source.Count), entry);
                throw;
            }
            await UpdateStatisticsItemsAsync().ConfigureAwait(false);
        }
    }

    [Command("FinishStateCommand")]
    private async Task UpdateFinishedStateAsync(CultivateItemView? item)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Toggle item finish state", "CultivationViewModel.Command"));

        await taskContext.SwitchToMainThreadAsync();
        if (item is not null && CultivateEntries?.Source.Any(entry => entry.Items.Contains(item)) is true)
        {
            bool previous = item.IsFinished;
            item.IsFinished = !previous;
            bool saved;
            try
            {
                await taskContext.SwitchToBackgroundAsync();
                saved = cultivationService.SaveCultivateItem(item);
            }
            catch
            {
                await taskContext.SwitchToMainThreadAsync();
                item.IsFinished = previous;
                throw;
            }
            await taskContext.SwitchToMainThreadAsync();
            if (!saved)
            {
                item.IsFinished = previous;
                await UpdateEntryCollectionAsync(Projects?.CurrentItem, refresh: true).ConfigureAwait(false);
                return;
            }
            await UpdateStatisticsItemsAsync().ConfigureAwait(false);
        }
    }

    [Command("SaveInventoryItemCommand")]
    private async Task SaveInventoryItemAsync(InventoryItemView? inventoryItem)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Save inventory item", "CultivationViewModel.Command"));

        if (inventoryItem is not null)
        {
            inventoryService.SaveInventoryItem(inventoryItem);
            await UpdateStatisticsItemsAsync().ConfigureAwait(false);
        }
    }

    [Command("RefreshInventoryByEmbeddedYaeCommand")]
    private async Task RefreshInventoryByEmbeddedYaeAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory2.CreateUI("Refresh inventory", "CultivationViewModel.Command", [("source", "Embedded Yae")]));

        if (Projects?.CurrentItem is null || metadataContext is null)
        {
            return;
        }

        if (!HutaoRuntime.IsProcessElevated)
        {
            await contentDialogFactory.CreateForConfirmAsync(SH.ViewModelYaeProcessNotElevatedTitle, SH.ViewModelYaeProcessNotElevatedDescription).ConfigureAwait(false);
            return;
        }

        using (await EnterCriticalSectionAsync().ConfigureAwait(false))
        {
            EmbeddedYaeLaunchExecutionViewModel viewModel = serviceProvider.GetRequiredService<EmbeddedYaeLaunchExecutionViewModel>();
            if (!await viewModel.InitializeAsync().ConfigureAwait(false))
            {
                return;
            }

            RefreshOptions options = RefreshOptions.CreateForEmbeddedYae(Projects.CurrentItem, yaeService, viewModel);
            await inventoryService.RefreshInventoryAsync(options).ConfigureAwait(false);

            await UpdateInventoryItemsAsync().ConfigureAwait(false);
            await UpdateStatisticsItemsAsync().ConfigureAwait(false);
        }
    }

    [Command("RefreshInventoryByCalculatorCommand")]
    private async Task RefreshInventoryByCalculatorAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory2.CreateUI("Refresh inventory", "CultivationViewModel.Command", [("source", "Web Calculator")]));

        if (Projects?.CurrentItem is null || metadataContext is null)
        {
            return;
        }

        using (await EnterCriticalSectionAsync().ConfigureAwait(false))
        {
            ContentDialog dialog = await contentDialogFactory
                .CreateForIndeterminateProgressAsync(SH.ViewModelCultivationRefreshInventoryProgress)
                .ConfigureAwait(false);

            using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
            {
                await inventoryService.RefreshInventoryAsync(RefreshOptions.CreateForWebCalculator(Projects.CurrentItem, metadataContext)).ConfigureAwait(false);

                await UpdateInventoryItemsAsync().ConfigureAwait(false);
                await UpdateStatisticsItemsAsync().ConfigureAwait(false);
            }
        }
    }

    [Command("RefreshInventoryByBackpackArchiveCommand")]
    private async Task RefreshInventoryByBackpackArchiveAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory2.CreateUI("Refresh inventory", "CultivationViewModel.Command", [("source", "Backpack Archive")]));

        if (Projects?.CurrentItem is null || metadataContext is null)
        {
            return;
        }

        BackpackArchivePickerDialog dialog = await contentDialogFactory.CreateInstanceAsync<BackpackArchivePickerDialog>(serviceProvider).ConfigureAwait(false);
        (bool isOk, BackpackArchive archive) = await dialog.GetSelectedArchiveAsync().ConfigureAwait(false);

        if (!isOk || archive is null)
        {
            return;
        }

        using (await EnterCriticalSectionAsync().ConfigureAwait(false))
        {
            ContentDialog waitDialog = await contentDialogFactory
                .CreateForIndeterminateProgressAsync(SH.ViewModelCultivationRefreshInventoryProgress)
                .ConfigureAwait(false);

            using (await contentDialogFactory.BlockAsync(waitDialog).ConfigureAwait(false))
            {
                ImmutableArray<BackpackItem> backpackItems = backpackService.GetBackpackItemImmutableArrayByArchiveId(archive.InnerId);
                inventoryService.SaveInventoryItemsFromBackpackArchive(Projects.CurrentItem, backpackItems, metadataContext);

                await UpdateInventoryItemsAsync().ConfigureAwait(false);
                await UpdateStatisticsItemsAsync().ConfigureAwait(false);
            }
        }
    }

    [Command("SyncAvatarInfoByHoyolabGameRecordCommand")]
    private async Task SyncAvatarInfoByHoyolabGameRecordAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory2.CreateUI("Sync avatar info", "CultivationViewModel.Command", [("source", "Hoyolab game record")]));

        if (Projects?.CurrentItem is not { } project || metadataContext is not { } context || CultivateEntries is null)
        {
            return;
        }

        if (await userService.GetCurrentUserAndUidAsync().ConfigureAwait(false) is not { } userAndUid)
        {
            messenger.Send(InfoBarMessage.Warning(SH.MustSelectUserAndUid));
            return;
        }

        using SentrySpanScope span = SentrySpanScope.StartCommand(nameof(CultivationViewModel));

        using (await EnterCriticalSectionAsync().ConfigureAwait(false))
        {
            ContentDialog progressDialog = await contentDialogFactory
                .CreateForIndeterminateProgressAsync(SH.ViewModelCultivationSyncAvatarInfoProgress)
                .ConfigureAwait(false);

            int updated = 0;
            int skipped = 0;

            using (await contentDialogFactory.BlockAsync(progressDialog).ConfigureAwait(false))
            {
                ImmutableArray<CultivateEntryView> entries = [.. CultivateEntries.Source];

                ImmutableArray<Model.Entity.AvatarInfo> avatarInfos = await avatarInfoRepositoryOperation
                    .UpdateDbAvatarInfosAsync(userAndUid, CancellationToken.None)
                    .ConfigureAwait(false);

                Dictionary<AvatarId, DetailedCharacter> characterMap = [];
                foreach (ref readonly Model.Entity.AvatarInfo avatarInfo in avatarInfos.AsSpan())
                {
                    if (avatarInfo.Info2 is { } character)
                    {
                        characterMap[character.Base.Id] = character;
                    }
                }

                if (characterMap.Count is 0)
                {
                    messenger.Send(InfoBarMessage.Information(SH.ViewModelCultivationSyncAvatarInfoNoCharacter));
                    return;
                }

                foreach (CultivateEntryView entryView in entries)
                {
                    if (entryView.Type is not Model.Entity.Primitive.CultivateType.AvatarAndSkill)
                    {
                        continue;
                    }

                    if (entryView.Entry.LevelInformation is not { } levelInfo)
                    {
                        ++skipped;
                        continue;
                    }

                    if (!characterMap.TryGetValue(entryView.Id, out DetailedCharacter? character))
                    {
                        ++skipped;
                        continue;
                    }

                    if (!context.IdAvatarMap.TryGetValue(entryView.Id, out Model.Metadata.Avatar.Avatar? avatar))
                    {
                        ++skipped;
                        continue;
                    }

                    if (avatar.SkillDepot.CompositeSkillsNoInherents is not [{ } skillA, { } skillE, { } skillQ, ..])
                    {
                        ++skipped;
                        continue;
                    }

                    if (levelInfo.AvatarLevelTo is 0U || levelInfo.SkillALevelTo is 0U || levelInfo.SkillELevelTo is 0U || levelInfo.SkillQLevelTo is 0U)
                    {
                        ++skipped;
                        continue;
                    }

                    // The game record skill id matches the metadata proud skill id.
                    FrozenDictionary<SkillId, SkillLevel> talents = character.Skills.ToFrozenDictionary(static s => s.SkillId, static s => s.Level);
                    FrozenDictionary<SkillId, SkillLevel> extraLevels = AvatarSkillExtraLevelResolver.Resolve(avatar.SkillDepot, character.Constellations);

                    if (!talents.TryGetValue(skillA.Id, out SkillLevel talentA)
                        || !talents.TryGetValue(skillE.Id, out SkillLevel talentE)
                        || !talents.TryGetValue(skillQ.Id, out SkillLevel talentQ))
                    {
                        ++skipped;
                        continue;
                    }

                    // The game record talent level contains the constellation and inherent talent bonus,
                    // the cultivation plan only consumes the non extra leveled 1 - 10 level.
                    uint levelA = GetNonExtraLevel(skillA.Id, talentA, extraLevels);
                    uint levelE = GetNonExtraLevel(skillE.Id, talentE, extraLevels);
                    uint levelQ = GetNonExtraLevel(skillQ.Id, talentQ, extraLevels);

                    AvatarPromotionDelta delta = new()
                    {
                        AvatarId = avatar.Id,
                        AvatarLevelCurrent = Math.Min((uint)character.Base.Level, levelInfo.AvatarLevelTo),
                        AvatarLevelTarget = levelInfo.AvatarLevelTo,
                        AvatarPromoteLevel = character.Base.PromoteLevel,
                        SkillList =
                        [
                            new PromotionDelta { Id = skillA.GroupId, LevelCurrent = Math.Min(levelA, levelInfo.SkillALevelTo), LevelTarget = levelInfo.SkillALevelTo },
                            new PromotionDelta { Id = skillE.GroupId, LevelCurrent = Math.Min(levelE, levelInfo.SkillELevelTo), LevelTarget = levelInfo.SkillELevelTo },
                            new PromotionDelta { Id = skillQ.GroupId, LevelCurrent = Math.Min(levelQ, levelInfo.SkillQLevelTo), LevelTarget = levelInfo.SkillQLevelTo },
                        ],
                    };

                    LevelInformation levelInformation = LevelInformation.From(delta);
                    if (IsSameLevelInformation(levelInfo, levelInformation))
                    {
                        ++skipped;
                        continue;
                    }

                    CalculateBatchConsumption batchConsumption = OfflineCalculator.CalculateWikiAvatarConsumption(delta, avatar);
                    if (batchConsumption.OverallConsume.IsEmpty)
                    {
                        ++skipped;
                        continue;
                    }

                    InputConsumption input = new()
                    {
                        Type = Model.Entity.Primitive.CultivateType.AvatarAndSkill,
                        ItemId = avatar.Id,
                        Items = batchConsumption.OverallConsume,
                        LevelInformation = levelInformation,
                        Strategy = ConsumptionSaveStrategyKind.OverwriteExisting,
                    };

                    await cultivationService.SaveConsumptionAsync(input).ConfigureAwait(false);
                    ++updated;
                }

                await UpdateEntryCollectionAsync(project).ConfigureAwait(false);
            }

            InfoBarMessage message = updated > 0
                ? InfoBarMessage.Success(SH.FormatViewModelCultivationSyncAvatarInfoCompleted(updated, skipped))
                : InfoBarMessage.Information(SH.ViewModelCultivationSyncAvatarInfoNoCharacter);

            messenger.Send(message);
        }
    }

    private static uint GetNonExtraLevel(SkillId skillId, SkillLevel level, FrozenDictionary<SkillId, SkillLevel> extraLevels)
    {
        uint result = (uint)level;
        if (extraLevels.TryGetValue(skillId, out SkillLevel extraLevel))
        {
            uint extra = (uint)extraLevel;
            result = result > extra ? result - extra : 1U;
        }

        return result;
    }

    private static bool IsSameLevelInformation(CultivateEntryLevelInformation current, LevelInformation updated)
    {
        return current.AvatarLevelFrom == updated.AvatarLevelFrom
            && current.AvatarLevelTo == updated.AvatarLevelTo
            && current.AvatarIsPromoting == updated.AvatarIsPromoting
            && current.SkillALevelFrom == updated.SkillALevelFrom
            && current.SkillALevelTo == updated.SkillALevelTo
            && current.SkillELevelFrom == updated.SkillELevelFrom
            && current.SkillELevelTo == updated.SkillELevelTo
            && current.SkillQLevelFrom == updated.SkillQLevelFrom
            && current.SkillQLevelTo == updated.SkillQLevelTo;
    }

    [Command("ClearInventoryCommand")]
    private async Task ClearInventoryAsync(CultivateProject? project)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Clear inventory", "CultivationViewModel.Command"));

        if (project is null)
        {
            return;
        }

        ContentDialogResult result = await contentDialogFactory
            .CreateForConfirmCancelAsync(
                SH.ViewModelCultivationClearInventoryTitle,
                SH.ViewModelCultivationClearInventoryContent)
            .ConfigureAwait(false);

        if (result is not ContentDialogResult.Primary)
        {
            return;
        }

        ContentDialog dialog = await contentDialogFactory
            .CreateForIndeterminateProgressAsync(SH.ViewModelCultivationClearInventoryProgress)
            .ConfigureAwait(false);
        using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
        {
            inventoryService.RemoveInventoryItems(project);

            await UpdateInventoryItemsAsync().ConfigureAwait(false);
            await UpdateStatisticsItemsAsync().ConfigureAwait(false);
        }
    }

    [Command("RefreshStatisticsItemsCommand")]
    private async Task UpdateStatisticsItemsAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory2.CreateUI("Refresh statistics items", "CultivationViewModel.Command"));

        // https://github.com/DGP-Studio/Snap.Hutao.Remastered/issues/2044
        // Force clear the list and bring view to the top to prevent UI dead loop
        await taskContext.SwitchToMainThreadAsync();
        StatisticsItems = null;
        ResinStatistics = null;

        if (Projects?.CurrentItem is null)
        {
            return;
        }

        if (metadataContext is null)
        {
            return;
        }

        await taskContext.SwitchToBackgroundAsync();

        CancellationToken token = exclusiveTokenProvider.GetNewToken();
        StatisticsCultivateItemCollection statistics;
        ResinStatistics resinStatistics;
        try
        {
            statistics = await cultivationService.GetStatisticsCultivateItemCollectionAsync(Projects.CurrentItem, metadataContext, token).ConfigureAwait(false);
            resinStatistics = await cultivationService.GetResinStatisticsAsync(statistics, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (IncompleteFirst)
        {
            statistics.SortAsIncompleteFirst();
        }

        await taskContext.SwitchToMainThreadAsync();
        StatisticsItems = statistics.ToObservableCollection();
        ResinStatistics = resinStatistics;
    }

    private async ValueTask UpdateInventoryItemsAsync()
    {
        // https://github.com/DGP-Studio/Snap.Hutao.Remastered/issues/2044
        // Force clear the list and bring view to the top to prevent UI dead loop
        await taskContext.SwitchToMainThreadAsync();
        InventoryItems = [];

        if (Projects?.CurrentItem is null || metadataContext is null)
        {
            return;
        }

        await taskContext.SwitchToMainThreadAsync();
        InventoryItems = inventoryService.GetInventoryItemViews(metadataContext, Projects.CurrentItem, SaveInventoryItemCommand);
    }

    [Command("ModifyEntryCommand")]
    private async Task ModifyEntryAsync(CultivateEntryView? entryView)
    {
        await taskContext.SwitchToMainThreadAsync();

        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Modify entry", "CultivationViewModel.Command"));

        if (entryView?.Entry is not { } entry)
        {
            return;
        }

        if (metadataContext is null || Projects?.CurrentItem is null)
        {
            return;
        }

        AvatarPromotionDelta delta = new();

        switch (entry.Type)
        {
            case Model.Entity.Primitive.CultivateType.AvatarAndSkill:
                {
                    if (entryView.Avatar is not { } calculableAvatar)
                    {
                        return;
                    }

                    delta.AvatarId = calculableAvatar.AvatarId;
                    delta.AvatarLevelCurrent = Math.Clamp(calculableAvatar.LevelCurrent, calculableAvatar.LevelMin, calculableAvatar.LevelMax);
                    delta.AvatarLevelTarget = Math.Clamp(calculableAvatar.LevelTarget, calculableAvatar.LevelMin, calculableAvatar.LevelMax);
                    delta.AvatarPromoteLevel = calculableAvatar.PromoteLevel;
                    delta.SkillList = calculableAvatar.Skills.SelectAsArray(static skill => new PromotionDelta
                    {
                        Id = skill.GroupId,
                        LevelCurrent = Math.Clamp(skill.LevelCurrent, skill.LevelMin, skill.LevelMax),
                        LevelTarget = Math.Clamp(skill.LevelTarget, skill.LevelMin, skill.LevelMax),
                    });

                    break;
                }

            case Model.Entity.Primitive.CultivateType.Weapon:
                {
                    if (entryView.Weapon is not { } calculableWeapon)
                    {
                        return;
                    }

                    delta.Weapon = new PromotionDelta
                    {
                        Id = calculableWeapon.WeaponId,
                        LevelCurrent = Math.Clamp(calculableWeapon.LevelCurrent, calculableWeapon.LevelMin, calculableWeapon.LevelMax),
                        LevelTarget = Math.Clamp(calculableWeapon.LevelTarget, calculableWeapon.LevelMin, calculableWeapon.LevelMax),
                        WeaponPromoteLevel = calculableWeapon.PromoteLevel,
                    };

                    break;
                }

            default:
                return;
        }

        CalculateBatchConsumption batchConsumption;
        InputConsumption input;

        switch (entry.Type)
        {
            case Model.Entity.Primitive.CultivateType.AvatarAndSkill:
                {
                    Model.Metadata.Avatar.Avatar avatar = metadataContext.GetAvatar(entry.Id);
                    if (UnknownMetadata.IsUnknown(avatar))
                    {
                        messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryMetadataMissing));
                        return;
                    }

                    batchConsumption = OfflineCalculator.CalculateWikiAvatarConsumption(delta, avatar);

                    if (batchConsumption.OverallConsume.IsEmpty)
                    {
                        messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddNoConsumptionWarning));
                        return;
                    }

                    input = new()
                    {
                        Type = Model.Entity.Primitive.CultivateType.AvatarAndSkill,
                        ItemId = avatar.Id,
                        Items = batchConsumption.OverallConsume,
                        LevelInformation = LevelInformation.From(delta),
                        Strategy = ConsumptionSaveStrategyKind.OverwriteExisting,
                    };

                    break;
                }

            case Model.Entity.Primitive.CultivateType.Weapon:
                {
                    Model.Metadata.Weapon.Weapon weapon = metadataContext.GetWeapon(entry.Id);
                    if (UnknownMetadata.IsUnknown(weapon))
                    {
                        messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryMetadataMissing));
                        return;
                    }

                    batchConsumption = OfflineCalculator.CalculateWikiWeaponConsumption(delta, weapon);

                    if (batchConsumption.OverallConsume.IsEmpty)
                    {
                        messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddNoConsumptionWarning));
                        return;
                    }

                    input = new()
                    {
                        Type = Model.Entity.Primitive.CultivateType.Weapon,
                        ItemId = weapon.Id,
                        Items = batchConsumption.OverallConsume,
                        LevelInformation = LevelInformation.From(delta),
                        Strategy = ConsumptionSaveStrategyKind.OverwriteExisting,
                    };

                    break;
                }

            default:
                return;
        }

        ConsumptionSaveResultKind result = await cultivationService.SaveConsumptionAsync(input).ConfigureAwait(false);

        InfoBarMessage? message = result switch
        {
            ConsumptionSaveResultKind.NoProject => InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddWarning),
            ConsumptionSaveResultKind.NoItem => InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveNoItemHint),
            ConsumptionSaveResultKind.Added => InfoBarMessage.Success(SH.ViewModelCultivationEntryModifySuccess),
            _ => null,
        };

        await taskContext.SwitchToMainThreadAsync();

        if (message is not null)
        {
            messenger.Send(message);
        }

        CultivateProject? currentProject = Projects?.CurrentItem;

        await UpdateEntryCollectionAsync(currentProject).ConfigureAwait(false);
    }

    [Command("NavigateToPageCommand")]
    private void NavigateToPage(string? typeString)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory2.CreateUI($"Navigate to {typeString}", "CultivationViewModel.Command"));

        if (typeString is not null)
        {
            Type pageType = typeString switch
            {
                "Snap.Hutao.Remastered.UI.Xaml.View.Page.WikiAvatarPage" => typeof(UI.Xaml.View.Page.WikiAvatarPage),
                "Snap.Hutao.Remastered.UI.Xaml.View.Page.WikiWeaponPage" => typeof(UI.Xaml.View.Page.WikiWeaponPage),
                "Snap.Hutao.Remastered.UI.Xaml.View.Page.AvatarPropertyPage" => typeof(UI.Xaml.View.Page.AvatarPropertyPage),
                _ => throw new ArgumentException("Unknown cultivation navigation target.", nameof(typeString)),
            };
            navigationService.Navigate(pageType, NavigationExtraData.Default, true);
        }
    }

    [Command("FilterCommand")]
    private void ApplyFilter()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Filter", "CultivationViewModel.Command"));

        if (CultivateEntries is null || metadataContext is null)
        {
            return;
        }

        CultivateEntries.Filter = CultivateEntryViewFilter.Compile(SearchData, metadataContext);
        CultivateEntries.Refresh();
    }
}
