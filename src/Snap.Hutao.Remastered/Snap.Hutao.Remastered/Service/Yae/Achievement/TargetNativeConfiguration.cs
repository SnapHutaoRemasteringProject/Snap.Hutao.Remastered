// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Yae.Achievement;

public sealed class TargetNativeConfiguration
{
    public required uint StoreCmdId { get; init; }

    public required uint AchievementCmdId { get; init; }

    public required uint AvatarCmdId { get; init; }

    public required uint ParentQuestCmdId { get; init; }

    public required uint DoCmd { get; init; }

    public required uint UpdateNormalProperty { get; init; }

    public required uint NewString { get; init; }

    public required uint FindGameObject { get; init; }

    public required uint EventSystemUpdate { get; init; }

    public required uint SimulatePointerClick { get; init; }

    public required uint ToUInt16 { get; init; }

    public required uint TcpStatePtr { get; init; }

    public required uint SharedInfoPtr { get; init; }

    public required uint Decompress { get; init; }

    public static TargetNativeConfiguration Create(NativeConfiguration config, bool isOversea)
    {
        MethodRva methodRva = isOversea ? config.MethodRva.Oversea : config.MethodRva.Chinese;
        uint toUInt16 = methodRva.ToUInt16 ?? methodRva.LegacyToInt32 ?? throw new InvalidOperationException("The native configuration does not provide a ToUInt16 RVA.");

        return new()
        {
            StoreCmdId = config.StoreCmdId,
            AchievementCmdId = config.AchievementCmdId,
            AvatarCmdId = config.AvatarCmdId,
            ParentQuestCmdId = config.ParentQuestCmdId,

            // Method RVAs
            DoCmd = methodRva.DoCmd,
            UpdateNormalProperty = methodRva.UpdateNormalProperty,
            NewString = methodRva.NewString,
            FindGameObject = methodRva.FindGameObject,
            EventSystemUpdate = methodRva.EventSystemUpdate,
            SimulatePointerClick = methodRva.SimulatePointerClick,
            ToUInt16 = toUInt16,
            TcpStatePtr = methodRva.TcpStatePtr,
            SharedInfoPtr = methodRva.SharedInfoPtr,
            Decompress = methodRva.Decompress,
        };
    }
}