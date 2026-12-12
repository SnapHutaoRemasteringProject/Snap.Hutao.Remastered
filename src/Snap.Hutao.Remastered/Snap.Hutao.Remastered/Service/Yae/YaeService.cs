// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Google.Protobuf;
using Microsoft.UI.Xaml.Controls;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.Yae;
using Snap.Hutao.Remastered.Factory.ContentDialog;
using Snap.Hutao.Remastered.Model.InterChange.Achievement;
using Snap.Hutao.Remastered.Model.InterChange.Inventory;
using Snap.Hutao.Remastered.Model.Metadata;
using Snap.Hutao.Remastered.Service.Feature;
using Snap.Hutao.Remastered.Service.Game;
using Snap.Hutao.Remastered.Service.Game.FileSystem;
using Snap.Hutao.Remastered.Service.Game.Launching;
using Snap.Hutao.Remastered.Service.Game.Launching.Context;
using Snap.Hutao.Remastered.Service.Game.Launching.Invoker;
using Snap.Hutao.Remastered.Service.Metadata;
using Snap.Hutao.Remastered.Service.Notification;
using Snap.Hutao.Remastered.Service.User;
using Snap.Hutao.Remastered.Service.Yae.Achievement;
using Snap.Hutao.Remastered.Service.Yae.PlayerStore;
using Snap.Hutao.Remastered.Service.Yae.Quest;
using Snap.Hutao.Remastered.ViewModel.Game;
using Snap.Hutao.Remastered.ViewModel.User;
using System.Collections.Immutable;
using System.Diagnostics;

namespace Snap.Hutao.Remastered.Service.Yae;

[Service(ServiceLifetime.Singleton, typeof(IYaeService))]
public sealed partial class YaeService : IYaeService
{
    private readonly IContentDialogFactory contentDialogFactory;
    private readonly IServiceProvider serviceProvider;
    private readonly IFeatureService featureService;
    private readonly IMetadataService metadataService;
    private readonly IUserService userService;
    private readonly ITaskContext taskContext;
    private readonly IMessenger messenger;

    [GeneratedConstructor]
    public partial YaeService(IServiceProvider serviceProvider);

    public async ValueTask<UIAF?> GetAchievementAsync(IViewModelSupportLaunchExecution viewModel)
    {
        ContentDialog dialog = await contentDialogFactory
            .CreateForIndeterminateProgressAsync(SH.ServiceYaeWaitForGameResponseMessage)
            .ConfigureAwait(false);

        using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
        {
            await taskContext.SwitchToBackgroundAsync();
            using (YaeDataArrayReceiver receiver = new())
            {
                try
                {
                    UserAndUid? userAndUid = await userService.GetCurrentUserAndUidAsync().ConfigureAwait(false);
                    LaunchExecutionInvocationContext context = new()
                    {
                        ViewModel = viewModel,
                        ServiceProvider = serviceProvider,
                        LaunchOptions = serviceProvider.GetRequiredService<LaunchOptions>(),
                        Identity = GameIdentity.Create(userAndUid, viewModel.GameAccount),
                    };

                    if (!TryGetGameVersion(context, out string? version, out bool isOversea))
                    {
                        return default;
                    }

                    AchievementFieldId? fieldId = await featureService.GetAchievementFieldIdAsync(version).ConfigureAwait(false);
                    ArgumentNullException.ThrowIfNull(fieldId);

                    TargetNativeConfiguration config = TargetNativeConfiguration.Create(fieldId.NativeConfig, isOversea);
                    YaeDataRequest request = new() { PacketCmdIds = [config.AchievementCmdId], PlayerPropTypes = [] };
                    await new YaeLaunchExecutionInvoker(config, receiver, request).InvokeAsync(context).ConfigureAwait(false);

                    UIAF? uiaf = default;
                    foreach (YaeData data in receiver.Array)
                    {
                        using (data)
                        {
                            if (data.Kind is YaeCommandKind.ResponsePacket && data.CmdId == config.AchievementCmdId)
                            {
                                Debug.Assert(uiaf is null);
                                uiaf = AchievementParser.Parse(data.Bytes, fieldId);
                            }
                        }
                    }

                    return uiaf;
                }
                catch (Exception ex)
                {
                    messenger.Send(InfoBarMessage.Error(ex));
                    return default;
                }
            }
        }
    }

    public async ValueTask<ImmutableArray<uint>?> GetCompletedParentQuestIdsAsync(IViewModelSupportLaunchExecution viewModel)
    {
        ContentDialog dialog = await contentDialogFactory
            .CreateForIndeterminateProgressAsync(SH.ServiceYaeWaitForGameResponseMessage)
            .ConfigureAwait(false);

        using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
        {
            await taskContext.SwitchToBackgroundAsync();
            using (YaeDataArrayReceiver receiver = new())
            {
                try
                {
                    UserAndUid? userAndUid = await userService.GetCurrentUserAndUidAsync().ConfigureAwait(false);
                    LaunchExecutionInvocationContext context = new()
                    {
                        ViewModel = viewModel,
                        ServiceProvider = serviceProvider,
                        LaunchOptions = serviceProvider.GetRequiredService<LaunchOptions>(),
                        Identity = GameIdentity.Create(userAndUid, viewModel.GameAccount),
                    };

                    if (!TryGetGameVersion(context, out string? version, out bool isOversea))
                    {
                        return default;
                    }

                    AchievementFieldId? achievementFieldId = await featureService.GetAchievementFieldIdAsync(version).ConfigureAwait(false);
                    ArgumentNullException.ThrowIfNull(achievementFieldId);

                    TargetNativeConfiguration config = TargetNativeConfiguration.Create(achievementFieldId.NativeConfig, isOversea);
                    YaeDataRequest request = new()
                    {
                        PacketCmdIds = [config.ParentQuestCmdId],
                        PlayerPropTypes = [],
                    };

                    await new YaeLaunchExecutionInvoker(config, receiver, request).InvokeAsync(context).ConfigureAwait(false);

                    List<ByteString> parentQuestListPackets = [];
                    foreach (YaeData data in receiver.Array)
                    {
                        using (data)
                        {
                            if (data.Kind is YaeCommandKind.ResponsePacket && data.CmdId == config.ParentQuestCmdId)
                            {
                                parentQuestListPackets.Add(data.Bytes);
                            }
                        }
                    }

                    ImmutableArray<MainQuest> mainQuests = [];
                    ImmutableArray<Chapter> chapters = [];
                    try
                    {
                        if (await metadataService.InitializeAsync().ConfigureAwait(false))
                        {
                            mainQuests = await metadataService.GetMainQuestArrayAsync().ConfigureAwait(false);
                            chapters = await metadataService.GetChapterArrayAsync().ConfigureAwait(false);
                        }
                    }
                    catch (Exception)
                    {
                        // Metadata only assists field discovery; parsing still works without it.
                    }

                    HashSet<uint> knownParentQuestIds = [.. mainQuests.Select(static quest => (uint)quest.Id)];
                    HashSet<uint> knownChapterQuestIds = [];
                    foreach (Chapter chapter in chapters)
                    {
                        if ((uint)chapter.BeginQuestId is not 0)
                        {
                            knownChapterQuestIds.Add((uint)chapter.BeginQuestId);
                        }

                        if ((uint)chapter.EndQuestId is not 0)
                        {
                            knownChapterQuestIds.Add((uint)chapter.EndQuestId);
                        }
                    }

                    return QuestParser.ParseCompletedParentQuestIds(
                        parentQuestListPackets,
                        knownParentQuestIds,
                        knownChapterQuestIds);
                }
                catch (Exception ex)
                {
                    messenger.Send(InfoBarMessage.Error(ex));
                    return default;
                }
            }
        }
    }

    public async ValueTask<UIIF?> GetInventoryAsync(IViewModelSupportLaunchExecution viewModel)
    {
        ContentDialog dialog = await contentDialogFactory
            .CreateForIndeterminateProgressAsync(SH.ServiceYaeWaitForGameResponseMessage)
            .ConfigureAwait(false);

        using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
        {
            await taskContext.SwitchToBackgroundAsync();
            UIIF? uiif = default;
            Dictionary<InterestedPropType, double> propMap = [];
            using (YaeDataArrayReceiver receiver = new())
            {
                TargetNativeConfiguration config;
                try
                {
                    UserAndUid? userAndUid = await userService.GetCurrentUserAndUidAsync().ConfigureAwait(false);
                    LaunchExecutionInvocationContext context = new()
                    {
                        ViewModel = viewModel,
                        ServiceProvider = serviceProvider,
                        LaunchOptions = serviceProvider.GetRequiredService<LaunchOptions>(),
                        Identity = GameIdentity.Create(userAndUid, viewModel.GameAccount),
                    };

                    if (!TryGetGameVersion(context, out string? version, out bool isOversea))
                    {
                        return default;
                    }

                    AchievementFieldId? fieldId = await featureService.GetAchievementFieldIdAsync(version).ConfigureAwait(false);
                    ArgumentNullException.ThrowIfNull(fieldId);

                    config = TargetNativeConfiguration.Create(fieldId.NativeConfig, isOversea);
                    YaeDataRequest request = new() { PacketCmdIds = [config.StoreCmdId], PlayerPropTypes = YaeDataRequest.AllPlayerPropTypes };
                    await new YaeLaunchExecutionInvoker(config, receiver, request).InvokeAsync(context).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    messenger.Send(InfoBarMessage.Error(ex));
                    return default;
                }

                foreach (YaeData data in receiver.Array)
                {
                    using (data)
                    {
                        switch (data.Kind)
                        {
                            case YaeCommandKind.ResponsePacket when data.CmdId == config.StoreCmdId:
                                Debug.Assert(uiif is null);
                                uiif = PlayerStoreParser.Parse(data.Bytes);
                                break;
                            case YaeCommandKind.ResponsePlayerProp:
                                {
                                    ref readonly YaePropertyTypeValue typeValue = ref data.PropertyTypeValue;
                                    propMap[typeValue.Type] = typeValue.Value;
                                    break;
                                }
                        }
                    }
                }
            }

            if (uiif is null)
            {
                return default;
            }

            // Unfortunately, we store data in uint rather than double, so we have to truncate the value.
            double count = propMap.GetValueOrDefault(InterestedPropType.PlayerSCoin) - propMap.GetValueOrDefault(InterestedPropType.PlayerWaitSubSCoin);
            UIIFItem mora = UIIFItem.From(202U, (uint)Math.Clamp(count, uint.MinValue, uint.MaxValue));

            return uiif.WithList([mora, .. uiif.List]);
        }
    }

    public async ValueTask<ByteString?> GetPlayerStoreBytesAsync(IViewModelSupportLaunchExecution viewModel)
    {
        ContentDialog dialog = await contentDialogFactory
            .CreateForIndeterminateProgressAsync(SH.ServiceYaeWaitForGameResponseMessage)
            .ConfigureAwait(false);

        using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
        {
            await taskContext.SwitchToBackgroundAsync();
            ByteString? storeBytes = default;
            using (YaeDataArrayReceiver receiver = new())
            {
                TargetNativeConfiguration config;
                try
                {
                    UserAndUid? userAndUid = await userService.GetCurrentUserAndUidAsync().ConfigureAwait(false);
                    LaunchExecutionInvocationContext context = new()
                    {
                        ViewModel = viewModel,
                        ServiceProvider = serviceProvider,
                        LaunchOptions = serviceProvider.GetRequiredService<LaunchOptions>(),
                        Identity = GameIdentity.Create(userAndUid, viewModel.GameAccount),
                    };

                    if (!TryGetGameVersion(context, out string? version, out bool isOversea))
                    {
                        return default;
                    }

                    AchievementFieldId? fieldId = await featureService.GetAchievementFieldIdAsync(version).ConfigureAwait(false);
                    ArgumentNullException.ThrowIfNull(fieldId);

                    config = TargetNativeConfiguration.Create(fieldId.NativeConfig, isOversea);
                    YaeDataRequest request = new() { PacketCmdIds = [config.StoreCmdId], PlayerPropTypes = [] };
                    await new YaeLaunchExecutionInvoker(config, receiver, request).InvokeAsync(context).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    messenger.Send(InfoBarMessage.Error(ex));
                    return default;
                }

                foreach (YaeData data in receiver.Array)
                {
                    using (data)
                    {
                        if (data.Kind is YaeCommandKind.ResponsePacket && data.CmdId == config.StoreCmdId)
                        {
                            storeBytes = data.Bytes;
                            break;
                        }
                    }
                }
            }

            return storeBytes;
        }
    }

    public async ValueTask<PlayerStoreResult?> GetPlayerStoreResultAsync(IViewModelSupportLaunchExecution viewModel)
    {
        ContentDialog dialog = await contentDialogFactory
            .CreateForIndeterminateProgressAsync(SH.ServiceYaeWaitForGameResponseMessage)
            .ConfigureAwait(false);

        using (await contentDialogFactory.BlockAsync(dialog).ConfigureAwait(false))
        {
            await taskContext.SwitchToBackgroundAsync();
            ByteString? storeBytes = default;
            ByteString? avatarDataBytes = default;
            Dictionary<InterestedPropType, double> propMap = [];
            using (YaeDataArrayReceiver receiver = new())
            {
                TargetNativeConfiguration config;
                try
                {
                    UserAndUid? userAndUid = await userService.GetCurrentUserAndUidAsync().ConfigureAwait(false);
                    LaunchExecutionInvocationContext context = new()
                    {
                        ViewModel = viewModel,
                        ServiceProvider = serviceProvider,
                        LaunchOptions = serviceProvider.GetRequiredService<LaunchOptions>(),
                        Identity = GameIdentity.Create(userAndUid, viewModel.GameAccount),
                    };

                    if (!TryGetGameVersion(context, out string? version, out bool isOversea))
                    {
                        return default;
                    }

                    AchievementFieldId? fieldId = await featureService.GetAchievementFieldIdAsync(version).ConfigureAwait(false);
                    ArgumentNullException.ThrowIfNull(fieldId);

                    config = TargetNativeConfiguration.Create(fieldId.NativeConfig, isOversea);
                    YaeDataRequest request = new()
                    {
                        PacketCmdIds = [config.StoreCmdId, config.AvatarCmdId],
                        PlayerPropTypes = YaeDataRequest.AllPlayerPropTypes,
                    };

                    await new YaeLaunchExecutionInvoker(config, receiver, request).InvokeAsync(context).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    messenger.Send(InfoBarMessage.Error(ex));
                    return default;
                }

                foreach (YaeData data in receiver.Array)
                {
                    using (data)
                    {
                        switch (data.Kind)
                        {
                            case YaeCommandKind.ResponsePacket when data.CmdId == config.StoreCmdId:
                                storeBytes = data.Bytes;
                                break;
                            case YaeCommandKind.ResponsePacket when data.CmdId == config.AvatarCmdId:
                                avatarDataBytes = data.Bytes;
                                break;
                            case YaeCommandKind.ResponsePlayerProp:
                                {
                                    ref readonly YaePropertyTypeValue typeValue = ref data.PropertyTypeValue;
                                    propMap[typeValue.Type] = typeValue.Value;
                                    break;
                                }
                        }
                    }
                }
            }

            if (storeBytes is null)
            {
                return default;
            }

            return new()
            {
                StoreBytes = storeBytes,
                AvatarDataBytes = avatarDataBytes,
                PropMap = propMap,
            };
        }
    }

    private bool TryGetGameVersion(LaunchExecutionInvocationContext context, [NotNullWhen(true)] out string? version, out bool isOversea)
    {
        const string LockTrace = $"{nameof(YaeService)}.{nameof(TryGetGameVersion)}";

        if (context.LaunchOptions.TryGetGameFileSystem(LockTrace, out IGameFileSystem? gameFileSystem) is not GameFileSystemErrorKind.None)
        {
            context.ServiceProvider.GetRequiredService<IMessenger>().Send(InfoBarMessage.Error(SH.ServiceYaeGetGameVersionFailed));
        }

        if (gameFileSystem is null)
        {
            version = default;
            isOversea = false;
            return false;
        }

        using (gameFileSystem)
        {
            if (!gameFileSystem.TryGetGameVersion(out version) || string.IsNullOrEmpty(version))
            {
                messenger.Send(InfoBarMessage.Error(SH.ServiceYaeGetGameVersionFailed));
                isOversea = false;
                return false;
            }

            isOversea = gameFileSystem.IsExecutableOversea;
        }

        return true;
    }
}