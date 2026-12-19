// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.WinUI.Collections;
using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Core.Diagnostics;
using Snap.Hutao.Remastered.Core.Logging;
using Snap.Hutao.Remastered.Core.Setting;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.Model;
using Snap.Hutao.Remastered.Model.Calculable;
using Snap.Hutao.Remastered.Model.Entity;
using Snap.Hutao.Remastered.Model.Entity.Primitive;
using Snap.Hutao.Remastered.Model.Intrinsic;
using Snap.Hutao.Remastered.Model.Metadata;
using Snap.Hutao.Remastered.Service;
using Snap.Hutao.Remastered.Service.AvatarInfo;
using Snap.Hutao.Remastered.Service.AvatarInfo.Factory;
using Snap.Hutao.Remastered.Service.Cultivation;
using Snap.Hutao.Remastered.Service.Cultivation.Consumption;
using Snap.Hutao.Remastered.Service.Cultivation.Offline;
using Snap.Hutao.Remastered.Service.Metadata.ContextAbstraction;
using Snap.Hutao.Remastered.Service.Notification;
using Snap.Hutao.Remastered.Service.User;
using Snap.Hutao.Remastered.UI.Xaml.Control.AutoSuggestBox;
using Snap.Hutao.Remastered.UI.Xaml.Data;
using Snap.Hutao.Remastered.UI.Xaml.View.Dialog;
using Snap.Hutao.Remastered.ViewModel.User;
using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Event.Calculate;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using CalculatorAvatarPromotionDelta = Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Event.Calculate.AvatarPromotionDelta;
using CalculatorBatchConsumption = Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Event.Calculate.BatchConsumption;
using CalculatorConsumption = Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Event.Calculate.Consumption;
using CalculatorItemHelper = Snap.Hutao.Remastered.Web.Hoyolab.Takumi.Event.Calculate.ItemHelper;

namespace Snap.Hutao.Remastered.ViewModel.AvatarProperty;

[BindableCustomPropertyProvider]
[Service(ServiceLifetime.Scoped)]
public sealed partial class AvatarPropertyViewModel : Abstraction.ViewModel, IRecipient<UserAndUidChangedMessage>, IDisposable
{
    private static readonly ReliquaryScoreConfigPreset[] BuiltInScorePresets =
    [
        ReliquaryScoreConfigPreset.Default,
        ReliquaryScoreConfigPreset.ATKScaler,
        ReliquaryScoreConfigPreset.HPScaler,
        ReliquaryScoreConfigPreset.DEFScaler,
        ReliquaryScoreConfigPreset.EM,
    ];

    private readonly ExclusiveTokenProvider refreshTokenProvider = new();
    private readonly AvatarPropertyViewModelScopeContext scopeContext;

    private readonly Dictionary<uint, AvatarReliquaryScoreSetting> avatarScoreSettings = [];
    private ImmutableDictionary<Guid, BackpackReliquaryScoreConfig> savedScoreConfigs = ImmutableDictionary<Guid, BackpackReliquaryScoreConfig>.Empty;
    private IAdvancedCollectionView<AvatarView>? attachedAvatars;
    private bool isUpdatingScoreOption;

    private SummaryFactoryMetadataContext? metadataContext;

    [GeneratedConstructor]
    public partial AvatarPropertyViewModel(IServiceProvider serviceProvider);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormattedTotalAvatarCount))]
    public partial Summary? Summary { get; set; }

    [ObservableProperty]
    public partial SearchData? SearchData { get; set; }

    [ObservableProperty]
    public partial ImmutableArray<AvatarReliquaryScoreOption> ScoreConfigOptions { get; set; } = [];

    [ObservableProperty]
    public partial AvatarReliquaryScoreOption? CurrentScoreOption { get; set; }

    public string FormattedTotalAvatarCount { get => SH.FormatViewModelAvatarPropertyTotalAvatarCountHint(Summary?.Avatars.Count ?? 0); }

    public ImmutableArray<NameValue<AvatarPropertySortDescriptionKind>> SortDescriptionKinds { get; } = ImmutableCollectionsNameValue.FromEnum<AvatarPropertySortDescriptionKind>(static type => type.GetLocalizedDescription(SH.ResourceManager, CultureInfo.CurrentCulture) ?? string.Empty);

    // TODO: Replace with IObservableProperty
    public NameValue<AvatarPropertySortDescriptionKind>? SortDescriptionKind
    {
        get => field ??= Selection.Initialize(SortDescriptionKinds, UnsafeLocalSetting.Get(SettingKeys.AvatarPropertySortDescriptionKind, AvatarPropertySortDescriptionKind.Default));
        set
        {
            if (value is not null && SetProperty(ref field, value))
            {
                UnsafeLocalSetting.Set(SettingKeys.AvatarPropertySortDescriptionKind, value.Value);
                PrivateSortAvatars();
            }
        }
    }

    public void Receive(UserAndUidChangedMessage message)
    {
        CancellationToken accountToken = refreshTokenProvider.GetNewToken();
        if (message.UserAndUid is not { } userAndUid)
        {
            return;
        }

        RefreshAfterInitializationAsync(userAndUid, accountToken).SafeForget();
    }

    private async Task RefreshAfterInitializationAsync(UserAndUid userAndUid, CancellationToken accountToken)
    {
        using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken, accountToken);
        try
        {
            // Cancel both the initialization wait and an already running refresh
            // when the account changes again or the page is unloaded.
            if (await Initialization.Task.WaitAsync(linkedCts.Token).ConfigureAwait(false))
            {
                await PrivateRefreshAsync(userAndUid, RefreshOptionKind.None, linkedCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public override void Dispose()
    {
        if (attachedAvatars is not null) attachedAvatars.PropertyChanged -= OnAvatarsPropertyChanged;
        AdvancedCollectionViewCurrentChanged.Detach(attachedAvatars, OnAvatarsCurrentChanged);
        attachedAvatars = default;
        refreshTokenProvider.Dispose();
        base.Dispose();
    }

    protected override async ValueTask<bool> LoadOverrideAsync(CancellationToken token)
    {
        if (!await scopeContext.MetadataService.InitializeAsync().ConfigureAwait(false))
        {
            return false;
        }

        metadataContext = await scopeContext.MetadataService.GetContextAsync<SummaryFactoryMetadataContext>(token).ConfigureAwait(false);
        ImmutableArray<AvatarReliquaryScoreOption> scoreConfigOptions = PrepareScoreConfigurations();
        SearchData searchData = SearchData.CreateForAvatarProperty();

        // 必须先于下方刷新赋值，刷新设置 Summary 时会立即用其解析评分算法
        await scopeContext.TaskContext.SwitchToMainThreadAsync();
        ScoreConfigOptions = scoreConfigOptions;

        if (await scopeContext.UserService.GetCurrentUserAndUidAsync().ConfigureAwait(false) is { } userAndUid)
        {
            using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(token, refreshTokenProvider.GetNewToken());
            await PrivateRefreshAsync(userAndUid, RefreshOptionKind.None, linkedCts.Token).ConfigureAwait(false);
        }

        await scopeContext.TaskContext.SwitchToMainThreadAsync();
        SearchData = searchData;

        return true;
    }

    [Command("RefreshFromHoyolabGameRecordCommand")]
    private async Task RefreshByHoyolabGameRecordAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Refresh", "AvatarPropertyViewModel.Command"));

        using SentrySpanScope span = SentrySpanScope.StartCommand(nameof(AvatarPropertyViewModel));

        if (await scopeContext.UserService.GetCurrentUserAndUidAsync().ConfigureAwait(false) is { } userAndUid)
        {
            using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken, refreshTokenProvider.GetNewToken());
            await PrivateRefreshAsync(userAndUid, RefreshOptionKind.RequestFromHoyolabGameRecord, linkedCts.Token).ConfigureAwait(false);
        }
    }

    [SuppressMessage("", "SH003")]
    private async Task PrivateRefreshAsync(UserAndUid userAndUid, RefreshOptionKind optionKind, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(metadataContext);

        try
        {
            Summary? summary;
            using (await EnterCriticalSectionAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                ContentDialog dialog = await scopeContext.ContentDialogFactory
                    .CreateForIndeterminateProgressAsync(SH.ViewModelAvatarPropertyFetch)
                    .ConfigureAwait(false);
                token.ThrowIfCancellationRequested();

                using (await scopeContext.ContentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    summary = await scopeContext.AvatarInfoService
                        .GetSummaryAsync(metadataContext, userAndUid, optionKind, token)
                        .ConfigureAwait(false);
                }
            }

            await scopeContext.TaskContext.SwitchToMainThreadAsync();
            token.ThrowIfCancellationRequested();
            Summary = summary;
            PrivateSortAvatars();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void PrivateSortAvatars()
    {
        ArgumentNullException.ThrowIfNull(SortDescriptionKind);
        if (Summary?.Avatars is not { } avatars)
        {
            return;
        }

        using (avatars.DeferRefresh())
        {
            avatars.SortDescriptions.Clear();
            foreach (ref readonly SortDescription sd in AvatarPropertySortDescriptions.Get(SortDescriptionKind.Value).AsSpan())
            {
                avatars.SortDescriptions.Add(sd);
            }
        }

        avatars.MoveCurrentToFirst();

        // 当前角色变化后重算评分，MoveCurrentToFirst 未触发 CurrentChanged 时兜底
        if (Summary is { } summary)
        {
            ApplyCurrentAvatarScoreOption(summary);
        }
    }

    partial void OnSummaryChanged(Summary? value)
    {
        if (attachedAvatars is not null) attachedAvatars.PropertyChanged -= OnAvatarsPropertyChanged;
        AdvancedCollectionViewCurrentChanged.Detach(attachedAvatars, OnAvatarsCurrentChanged);
        attachedAvatars = value?.Avatars;
        AdvancedCollectionViewCurrentChanged.Attach(attachedAvatars, OnAvatarsCurrentChanged);
        if (attachedAvatars is not null) attachedAvatars.PropertyChanged += OnAvatarsPropertyChanged;

        if (value is not null)
        {
            ApplyCurrentAvatarScoreOption(value);
        }
    }

    private void OnAvatarsPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        // The formatted text depends on both Summary and its live collection.
        if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName is "Count")
        {
            OnPropertyChanged(nameof(FormattedTotalAvatarCount));
        }
    }

    partial void OnCurrentScoreOptionChanged(AvatarReliquaryScoreOption? value)
    {
        // 切换角色时的下拉同步会走到这里，此时不应保存设置，重算由 ApplyCurrentAvatarScoreOption 负责
        if (isUpdatingScoreOption || value is null || Summary?.Avatars.CurrentItem is not { } avatar)
        {
            return;
        }

        uint avatarId = (uint)avatar.Id;
        AvatarReliquaryScoreSetting setting = new()
        {
            AvatarId = avatarId,
            Algorithm = value.Algorithm,
            PresetKey = value.PresetKey,
            ConfigId = value.ConfigId,
        };

        avatarScoreSettings[avatarId] = setting;
        scopeContext.AvatarInfoService.SaveAvatarReliquaryScoreSetting(setting);

        ApplyScoreOption(avatar, value);
    }

    private void OnAvatarsCurrentChanged(object? sender, object e)
    {
        if (Summary is { } summary)
        {
            ApplyCurrentAvatarScoreOption(summary);
        }
    }

    /// <summary>
    /// 将当前选中角色的已保存评分算法同步到下拉，并按该算法就地重算其圣遗物分数与总分
    /// </summary>
    private void ApplyCurrentAvatarScoreOption(Summary summary)
    {
        if (summary.Avatars.CurrentItem is not { } avatar)
        {
            return;
        }

        AvatarReliquaryScoreOption option = ResolveScoreOption((uint)avatar.Id);

        isUpdatingScoreOption = true;
        CurrentScoreOption = option;
        isUpdatingScoreOption = false;

        ApplyScoreOption(avatar, option);
    }

    private AvatarReliquaryScoreOption ResolveScoreOption(uint avatarId)
    {
        AvatarReliquaryScoreOption? option = null;

        if (avatarScoreSettings.TryGetValue(avatarId, out AvatarReliquaryScoreSetting? setting))
        {
            option = setting.Algorithm switch
            {
                AvatarReliquaryScoreAlgorithm.Preset => ScoreConfigOptions.FirstOrDefault(o => o.Algorithm is AvatarReliquaryScoreAlgorithm.Preset && o.PresetKey == setting.PresetKey),
                AvatarReliquaryScoreAlgorithm.SavedConfig => ScoreConfigOptions.FirstOrDefault(o => o.Algorithm is AvatarReliquaryScoreAlgorithm.SavedConfig && o.ConfigId == setting.ConfigId),
                _ => null,
            };
        }

        // 未保存过算法的角色、以及引用的配置已被删除的角色，均回退到米游社推荐属性
        return option ?? ScoreConfigOptions.First(static o => o.Algorithm is AvatarReliquaryScoreAlgorithm.HoyolabRecommend);
    }

    private void ApplyScoreOption(AvatarView avatar, AvatarReliquaryScoreOption option)
    {
        Func<FightProperty, double>? getWeight = option.Algorithm switch
        {
            AvatarReliquaryScoreAlgorithm.Preset => scopeContext.BackpackService.CreatePreset(option.PresetKey).GetWeight,
            AvatarReliquaryScoreAlgorithm.SavedConfig => savedScoreConfigs.GetValueOrDefault(option.ConfigId) is { } config ? config.GetWeight : null,
            _ => null,
        };

        double totalScore = 0;

        foreach (ReliquaryView reliquary in avatar.Reliquaries)
        {
            ImmutableArray<(FightProperty PropertyType, string Value)> subProperties = reliquary.ComposedSubProperties.SelectAsArray(static property => (property.Type, property.Value));

            double score = getWeight is null
                ? ReliquaryScoreCalculator.Calculate(avatar.RecommendedSubProperties, subProperties, avatar.EnergyType, avatar.IsCritEffective)
                : ReliquaryScoreCalculator.CalculateWithWeights(subProperties, getWeight);

            reliquary.SetScoreValue(score);
            totalScore += score;
        }

        avatar.Score = totalScore;
    }

    [Command("ConfigureScoreCommand")]
    private async Task ConfigureScoreAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("ConfigureScore", "AvatarPropertyViewModel.Command"));

        // 在切到后台线程前取值，避免读取视图模型状态时与 UI 线程的更新竞争
        ImmutableArray<BackpackReliquaryScoreConfig> allConfigs = scopeContext.BackpackService.GetAllReliquaryScoreConfigs();
        BackpackReliquaryScoreConfig initialConfig = ResolveDialogInitialConfig();

        BackpackReliquaryScoreConfigDialog dialog = await scopeContext.ContentDialogFactory
            .CreateInstanceAsync<BackpackReliquaryScoreConfigDialog>(scopeContext.ServiceProvider)
            .ConfigureAwait(false);

        BackpackReliquaryScoreConfig? result = await dialog.GetInputAsync(
            allConfigs,
            initialConfig,
            scopeContext.BackpackService.CreatePreset,
            scopeContext.BackpackService.DeleteReliquaryScoreConfig).ConfigureAwait(false);

        if (result is null)
        {
            return;
        }

        // 尚未落库的未命名默认预设与内置「默认」预设完全等价，不必新建一条冗余配置，直接应用内置预设；
        // 若对话框编辑的是已有配置，必须走保存流程，否则用户在对话框里的改动会被静默丢弃
        if (result.IsTransientDefaultPreset)
        {
            await scopeContext.TaskContext.SwitchToMainThreadAsync();
            ApplyScoreOptionAfterRefresh(static o => o.Algorithm is AvatarReliquaryScoreAlgorithm.Preset && o.PresetKey is ReliquaryScoreConfigPreset.Default);
            return;
        }

        BackpackReliquaryScoreConfig saved = scopeContext.BackpackService.SaveReliquaryScoreConfig(result);

        await scopeContext.TaskContext.SwitchToMainThreadAsync();
        ApplyScoreOptionAfterRefresh(o => o.Algorithm is AvatarReliquaryScoreAlgorithm.SavedConfig && o.ConfigId == saved.InnerId);
    }

    /// <summary>
    /// 评分配置对话框确认后重新读取配置列表，并把当前角色切换到匹配的评分算法
    /// </summary>
    private void ApplyScoreOptionAfterRefresh(Func<AvatarReliquaryScoreOption, bool> predicate)
    {
        ScoreConfigOptions = PrepareScoreConfigurations();

        if (Summary?.Avatars.CurrentItem is not { } avatar)
        {
            return;
        }

        AvatarReliquaryScoreOption option = ScoreConfigOptions.FirstOrDefault(predicate) ?? ResolveScoreOption((uint)avatar.Id);

        // 先置空再赋值：选项是值相等的 record，这样能确保一定触发通知，
        // 让下拉重新绑定到新列表中的实例（替换 ItemsSource 后下拉会先清空选中项）
        CurrentScoreOption = null;
        CurrentScoreOption = option;
    }

    /// <summary>
    /// 评分配置对话框的初始配置：当前角色用着已保存的配置时就用它，否则用背包当前激活的配置。
    /// 内置预设没有对应的持久化配置，若用它做初始值，用户直接确定就会多出一行与预设同名的配置。
    /// </summary>
    private BackpackReliquaryScoreConfig ResolveDialogInitialConfig()
    {
        if (Summary?.Avatars.CurrentItem is { } avatar)
        {
            AvatarReliquaryScoreOption option = ResolveScoreOption((uint)avatar.Id);
            if (option.Algorithm is AvatarReliquaryScoreAlgorithm.SavedConfig
                && savedScoreConfigs.GetValueOrDefault(option.ConfigId) is { } saved)
            {
                return saved;
            }
        }

        return scopeContext.BackpackService.GetActiveReliquaryScoreConfig();
    }

    private ImmutableArray<AvatarReliquaryScoreOption> PrepareScoreConfigurations()
    {
        ImmutableArray<BackpackReliquaryScoreConfig> configs = scopeContext.BackpackService.GetAllReliquaryScoreConfigs();
        savedScoreConfigs = configs.ToImmutableDictionary(static config => config.InnerId);

        avatarScoreSettings.Clear();
        foreach (AvatarReliquaryScoreSetting setting in scopeContext.AvatarInfoService.GetAvatarReliquaryScoreSettings())
        {
            avatarScoreSettings[setting.AvatarId] = setting;
        }

        return BuildScoreConfigOptions(configs);
    }

    private static ImmutableArray<AvatarReliquaryScoreOption> BuildScoreConfigOptions(ImmutableArray<BackpackReliquaryScoreConfig> configs)
    {
        ImmutableArray<AvatarReliquaryScoreOption>.Builder builder = ImmutableArray.CreateBuilder<AvatarReliquaryScoreOption>();
        builder.Add(new(SH.ViewPageAvatarPropertyScoreAlgorithmHoyolabRecommend, AvatarReliquaryScoreAlgorithm.HoyolabRecommend, ReliquaryScoreConfigPreset.Default, Guid.Empty));

        foreach (ReliquaryScoreConfigPreset preset in BuiltInScorePresets)
        {
            builder.Add(new(preset.GetLocalizedDescriptionOrDefault(SH.ResourceManager, CultureInfo.CurrentCulture) ?? preset.ToString(), AvatarReliquaryScoreAlgorithm.Preset, preset, Guid.Empty));
        }

        foreach (BackpackReliquaryScoreConfig config in configs)
        {
            // 已落库的配置一律列出：被过滤掉会让用户刚保存的配置无法选中，
            // 引用了它的角色也会静默退回米游社推荐
            string name = string.IsNullOrEmpty(config.Name)
                ? config.PresetKey.GetLocalizedDescriptionOrDefault(SH.ResourceManager, CultureInfo.CurrentCulture) ?? config.PresetKey.ToString()
                : config.Name;

            builder.Add(new(name, AvatarReliquaryScoreAlgorithm.SavedConfig, config.PresetKey, config.InnerId));
        }

        return builder.ToImmutable();
    }

    [Command("CultivateCommand")]
    private async Task CultivateAsync(AvatarView? avatar)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Cultivate", "AvatarPropertyViewModel.Command"));

        if (avatar is null)
        {
            return;
        }

        if (avatar.Weapon is null)
        {
            scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelAvatarPropertyCalculateWeaponNull));
            return;
        }

        CalculableOptions options = new(avatar, avatar.Weapon);
        CultivatePromotionDeltaDialog dialog = await scopeContext.ContentDialogFactory
            .CreateInstanceAsync<CultivatePromotionDeltaDialog>(scopeContext.ServiceProvider, options)
            .ConfigureAwait(false);

        if (await dialog.GetPromotionDeltaAsync().ConfigureAwait(false) is not (true, { } deltaOptions))
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(metadataContext);
        if (IsAvatarMetadataMissing(deltaOptions.Delta, metadataContext) || IsWeaponMetadataMissing(deltaOptions.Delta, metadataContext))
        {
            scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryMetadataMissing));
            return;
        }

        CalculatorBatchConsumption batchConsumption = OfflineCalculator.CalculateBatchConsumption(deltaOptions.Delta, metadataContext);

        if (!await SaveCultivationAsync(batchConsumption.Items.Single(), deltaOptions).ConfigureAwait(false))
        {
            scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddWarning));
        }
    }

    [Command("AddAvatarToPlanCommand")]
    private async Task AddAvatarToPlanAsync(AvatarView? avatar)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("AddAvatarToPlan", "AvatarPropertyViewModel.Command"));

        if (avatar is null)
        {
            return;
        }

        CalculableOptions options = new(avatar, null);
        CultivatePromotionDeltaDialog dialog = await scopeContext.ContentDialogFactory
            .CreateInstanceAsync<CultivatePromotionDeltaDialog>(scopeContext.ServiceProvider, options)
            .ConfigureAwait(false);

        if (await dialog.GetPromotionDeltaAsync().ConfigureAwait(false) is not (true, { } deltaOptions))
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(metadataContext);
        ArgumentNullException.ThrowIfNull(avatar.Weapon);

        ICalculable weapon = avatar.Weapon.ToCalculable();
        deltaOptions.Delta.Weapon = new()
        {
            Id = avatar.Weapon!.Id,
            LevelCurrent = weapon.LevelCurrent,
            LevelTarget = weapon.LevelCurrent,
        };

        if (IsAvatarMetadataMissing(deltaOptions.Delta, metadataContext))
        {
            scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryMetadataMissing));
            return;
        }

        CalculatorBatchConsumption batchConsumption = OfflineCalculator.CalculateBatchConsumption(deltaOptions.Delta, metadataContext);

        if (!await SaveAvatarOnlyCultivationAsync(batchConsumption.Items.Single(), deltaOptions).ConfigureAwait(false))
        {
            scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddWarning));
        }
    }

    [Command("AddWeaponToPlanCommand")]
    private async Task AddWeaponToPlanAsync(AvatarView? avatar)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("AddWeaponToPlan", "AvatarPropertyViewModel.Command"));

        if (avatar is null || avatar.Weapon is null)
        {
            if (avatar is null) return;
            scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelAvatarPropertyCalculateWeaponNull));
            return;
        }

        CalculableOptions options = new(null, avatar.Weapon);
        CultivatePromotionDeltaDialog dialog = await scopeContext.ContentDialogFactory
            .CreateInstanceAsync<CultivatePromotionDeltaDialog>(scopeContext.ServiceProvider, options)
            .ConfigureAwait(false);

        if (await dialog.GetPromotionDeltaAsync().ConfigureAwait(false) is not (true, { } deltaOptions))
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(metadataContext);

        deltaOptions.Delta.AvatarId = avatar.Id;
        deltaOptions.Delta.AvatarLevelCurrent = avatar.LevelNumber;
        deltaOptions.Delta.AvatarLevelTarget = avatar.LevelNumber;
        deltaOptions.Delta.SkillList = [];

        if (IsWeaponMetadataMissing(deltaOptions.Delta, metadataContext))
        {
            scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryMetadataMissing));
            return;
        }

        CalculatorBatchConsumption batchConsumption = OfflineCalculator.CalculateBatchConsumption(deltaOptions.Delta, metadataContext);

        if (!await SaveWeaponOnlyCultivationAsync(batchConsumption.Items.Single(), deltaOptions).ConfigureAwait(false))
        {
            scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddWarning));
        }
    }
    [Command("BatchCultivateCommand")]
    private async Task BatchCultivateAsync(bool full)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI($"Batch cultivate, full: {full}", "AvatarPropertyViewModel.Command"));

        if (Summary is not { Avatars: { } avatars })
        {
            return;
        }

        ImmutableArray<AvatarView> targetAvatars;

        if (!full)
        {
            AvatarPropertyMultiAvatarCultivateSelectDialog selectDialog = await scopeContext.ContentDialogFactory
                .CreateInstanceAsync<AvatarPropertyMultiAvatarCultivateSelectDialog>(scopeContext.ServiceProvider)
                .ConfigureAwait(false);

            await scopeContext.TaskContext.SwitchToMainThreadAsync();
            selectDialog.Avatars = avatars;
            if (!await selectDialog.SelectAvatarsAsync().ConfigureAwait(false))
            {
                return;
            }

            if (!selectDialog.SelectedAvatars.Any())
            {
                scopeContext.Messenger.Send(InfoBarMessage.Warning(SH.ViewModelAvatarPropertyBatchCultivateNoSelectedAvatar));
                return;
            }

            targetAvatars = selectDialog.SelectedAvatars;
        }
        else
        {
            targetAvatars = [.. avatars.Source];
        }

        CultivatePromotionDeltaBatchDialog dialog = await scopeContext.ContentDialogFactory
            .CreateInstanceAsync<CultivatePromotionDeltaBatchDialog>(scopeContext.ServiceProvider)
            .ConfigureAwait(false);

        if (await dialog.GetPromotionDeltaBaselineAsync().ConfigureAwait(false) is not (true, { } baseline))
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(baseline.Delta.Weapon);

        ContentDialog progressDialog = await scopeContext.ContentDialogFactory
            .CreateForIndeterminateProgressAsync(SH.ViewModelAvatarPropertyBatchCultivateProgressTitle)
            .ConfigureAwait(false);

        BatchCultivateResult result = default;
        using (await scopeContext.ContentDialogFactory.BlockAsync(progressDialog).ConfigureAwait(false))
        {
            ArgumentNullException.ThrowIfNull(metadataContext);

            ImmutableArray<CalculatorAvatarPromotionDelta>.Builder deltasBuilder = ImmutableArray.CreateBuilder<CalculatorAvatarPromotionDelta>();
            foreach (AvatarView avatar in targetAvatars)
            {
                // A character or weapon newer than the local metadata cannot be calculated.
                if (!baseline.Delta.TryGetNonErrorCopy(avatar, out CalculatorAvatarPromotionDelta? copy)
                    || IsAvatarMetadataMissing(copy, metadataContext)
                    || IsWeaponMetadataMissing(copy, metadataContext))
                {
                    ++result.SkippedCount;
                    continue;
                }

                deltasBuilder.Add(copy);
            }

            ImmutableArray<CalculatorAvatarPromotionDelta> deltas = deltasBuilder.ToImmutable();

            CalculatorBatchConsumption batchConsumption = OfflineCalculator.CalculateBatchConsumption(deltas, metadataContext);

            foreach ((CalculatorConsumption consumption, CalculatorAvatarPromotionDelta delta) in batchConsumption.Items.Zip(deltas))
            {
                if (!await SaveCultivationAsync(consumption, new(delta, baseline.Strategy), true).ConfigureAwait(false))
                {
                    break;
                }

                ++result.SucceedCount;
            }
        }

        InfoBarMessage message = result.SkippedCount > 0
            ? InfoBarMessage.Warning(SH.FormatViewModelCultivationBatchAddIncompleted(result.SucceedCount, result.SkippedCount))
            : InfoBarMessage.Success(SH.FormatViewModelCultivationBatchAddCompleted(result.SucceedCount, result.SkippedCount));

        scopeContext.Messenger.Send(message);
    }

    private static bool IsAvatarMetadataMissing(CalculatorAvatarPromotionDelta delta, SummaryFactoryMetadataContext context)
    {
        return UnknownMetadata.IsUnknown(context.GetAvatar(delta.AvatarId));
    }

    private static bool IsWeaponMetadataMissing(CalculatorAvatarPromotionDelta delta, SummaryFactoryMetadataContext context)
    {
        ArgumentNullException.ThrowIfNull(delta.Weapon);
        return UnknownMetadata.IsUnknown(context.GetWeapon(delta.Weapon.Id));
    }

    private async ValueTask<bool> SaveAvatarOnlyCultivationAsync(CalculatorConsumption consumption, CultivatePromotionDeltaOptions options, bool isBatch = false)
    {
        LevelInformation levelInformation = LevelInformation.From(options.Delta);

        InputConsumption avatarInput = new()
        {
            Type = CultivateType.AvatarAndSkill,
            ItemId = options.Delta.AvatarId,
            Items = CalculatorItemHelper.Merge(consumption.AvatarConsume, consumption.AvatarSkillConsume),
            LevelInformation = levelInformation,
            Strategy = options.Strategy,
        };

        ConsumptionSaveResultKind avatarSaveKind = await scopeContext.CultivationService.SaveConsumptionAsync(avatarInput).ConfigureAwait(false);

        InfoBarMessage? avatarMessage = avatarSaveKind switch
        {
            ConsumptionSaveResultKind.NoProject => InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddWarning),
            ConsumptionSaveResultKind.Skipped => isBatch ? default : InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveSkippedHint),
            ConsumptionSaveResultKind.NoItem => isBatch ? default : InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveNoItemHint),
            ConsumptionSaveResultKind.Added => isBatch ? default : InfoBarMessage.Success(SH.ViewModelCultivationEntryAddSuccess),
            _ => default,
        };

        if (avatarMessage is not null)
        {
            scopeContext.Messenger.Send(avatarMessage);
        }

        return avatarSaveKind is not ConsumptionSaveResultKind.NoProject;
    }

    private async ValueTask<bool> SaveWeaponOnlyCultivationAsync(CalculatorConsumption consumption, CultivatePromotionDeltaOptions options, bool isBatch = false)
    {
        LevelInformation levelInformation = LevelInformation.From(options.Delta);

        ArgumentNullException.ThrowIfNull(options.Delta.Weapon);

        InputConsumption weaponInput = new()
        {
            Type = CultivateType.Weapon,
            ItemId = options.Delta.Weapon.Id,
            Items = consumption.WeaponConsume,
            LevelInformation = levelInformation,
            Strategy = options.Strategy,
        };

        ConsumptionSaveResultKind weaponSaveKind = await scopeContext.CultivationService.SaveConsumptionAsync(weaponInput).ConfigureAwait(false);
        InfoBarMessage? weaponMessage = weaponSaveKind switch
        {
            ConsumptionSaveResultKind.NoProject => InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddWarning),
            ConsumptionSaveResultKind.Skipped => isBatch ? default : InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveSkippedHint),
            ConsumptionSaveResultKind.NoItem => isBatch ? default : InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveNoItemHint),
            ConsumptionSaveResultKind.Added => isBatch ? default : InfoBarMessage.Success(SH.ViewModelCultivationEntryAddSuccess),
            _ => default,
        };

        if (weaponMessage is not null)
        {
            scopeContext.Messenger.Send(weaponMessage);
        }

        return weaponSaveKind is not ConsumptionSaveResultKind.NoProject;
    }
    /// <returns><see langword="true"/> if we can continue saving consumptions, otherwise <see langword="false"/>.</returns>
    private async ValueTask<bool> SaveCultivationAsync(CalculatorConsumption consumption, CultivatePromotionDeltaOptions options, bool isBatch = false)
    {
        LevelInformation levelInformation = LevelInformation.From(options.Delta);

        InputConsumption avatarInput = new()
        {
            Type = CultivateType.AvatarAndSkill,
            ItemId = options.Delta.AvatarId,
            Items = CalculatorItemHelper.Merge(consumption.AvatarConsume, consumption.AvatarSkillConsume),
            LevelInformation = levelInformation,
            Strategy = options.Strategy,
        };

        ConsumptionSaveResultKind avatarSaveKind = await scopeContext.CultivationService.SaveConsumptionAsync(avatarInput).ConfigureAwait(false);

        InfoBarMessage? avatarMessage = avatarSaveKind switch
        {
            ConsumptionSaveResultKind.NoProject => InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddWarning),
            ConsumptionSaveResultKind.Skipped => isBatch ? default : InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveSkippedHint),
            ConsumptionSaveResultKind.NoItem => isBatch ? default : InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveNoItemHint),
            ConsumptionSaveResultKind.Added => isBatch ? default : InfoBarMessage.Success(SH.ViewModelCultivationEntryAddSuccess),
            _ => default,
        };

        if (avatarMessage is not null)
        {
            scopeContext.Messenger.Send(avatarMessage);
        }

        if (avatarSaveKind is ConsumptionSaveResultKind.NoProject)
        {
            return false;
        }

        ArgumentNullException.ThrowIfNull(options.Delta.Weapon);

        InputConsumption weaponInput = new()
        {
            Type = CultivateType.Weapon,
            ItemId = options.Delta.Weapon.Id,
            Items = consumption.WeaponConsume,
            LevelInformation = levelInformation,
            Strategy = options.Strategy,
        };

        ConsumptionSaveResultKind weaponSaveKind = await scopeContext.CultivationService.SaveConsumptionAsync(weaponInput).ConfigureAwait(false);
        InfoBarMessage? weaponMessage = weaponSaveKind switch
        {
            ConsumptionSaveResultKind.NoProject => InfoBarMessage.Warning(SH.ViewModelCultivationEntryAddWarning),
            ConsumptionSaveResultKind.Skipped => isBatch ? default : InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveSkippedHint),
            ConsumptionSaveResultKind.NoItem => isBatch ? default : InfoBarMessage.Information(SH.ViewModelCultivationConsumptionSaveNoItemHint),
            ConsumptionSaveResultKind.Added => isBatch ? default : InfoBarMessage.Success(SH.ViewModelCultivationEntryAddSuccess),
            _ => default,
        };

        if (weaponMessage is not null)
        {
            scopeContext.Messenger.Send(weaponMessage);
        }

        return weaponSaveKind is not ConsumptionSaveResultKind.NoProject;
    }

    [Command("ExportToTextCommand")]
    private async Task ExportToTextAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Export as text to ClipBoard", "AvatarPropertyViewModel.Command"));

        if (Summary is not { Avatars.CurrentItem: { } avatar })
        {
            return;
        }

        InfoBarMessage message = await scopeContext.ClipboardProvider.SetTextAsync(AvatarViewTextTemplating.GetTemplatedText(avatar)).ConfigureAwait(false)
            ? InfoBarMessage.Success(SH.ViewModelAvatatPropertyExportTextSuccess)
            : InfoBarMessage.Warning(SH.ViewModelAvatatPropertyExportTextError);

        scopeContext.Messenger.Send(message);
    }

    [Command("ExportAllToTextCommand")]
    private async Task ExportAllToTextAsync()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Export all as text to ClipBoard", "AvatarPropertyViewModel.Command"));

        if (Summary is not { Avatars: { } avatars })
        {
            return;
        }

        StringBuilder stringBuilder = new();

        foreach (AvatarView avatar in avatars)
        {
            stringBuilder.AppendLine(AvatarViewTextTemplating.GetTemplatedText(avatar));
        }

        InfoBarMessage message = await scopeContext.ClipboardProvider.SetTextAsync(stringBuilder.ToString()).ConfigureAwait(false)
            ? InfoBarMessage.Success(SH.ViewModelAvatatPropertyExportTextSuccess)
            : InfoBarMessage.Warning(SH.ViewModelAvatatPropertyExportTextError);

        scopeContext.Messenger.Send(message);
    }

    [Command("FilterCommand")]
    private void ApplyFilter()
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateUI("Filter", "AvatarPropertyViewModel.Command"));

        if (Summary is null)
        {
            return;
        }

        Summary.Avatars.Filter = AvatarViewFilter.Compile(SearchData);
        OnPropertyChanged(nameof(FormattedTotalAvatarCount));

        if (Summary.Avatars.CurrentItem is null)
        {
            Summary.Avatars.MoveCurrentToFirst();
        }
    }
}
