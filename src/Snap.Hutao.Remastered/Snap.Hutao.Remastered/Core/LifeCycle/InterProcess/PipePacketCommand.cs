// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

public enum PipePacketCommand : byte
{
    None = 0,
    Exit = 1,

    RedirectActivation = 10,
    RequestElevationStatus = 11,
    ResponseElevationStatus = 12,
    ActivationAccepted = 13,

    ShowToast = 30,
    ShutdownToastHost = 31,

    BetterGenshinImpactToSnapHutaoRequest = 20,
    BetterGenshinImpactToSnapHutaoResponse = 21,
    SnapHutaoToBetterGenshinImpactRequest = 22,
    SnapHutaoToBetterGenshinImpactResponse = 23,
}