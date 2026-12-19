// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Web.MirrorChyan;

internal sealed class MirrorChyanMsixResponse
{
    public required int Code { get; init; }

    public MirrorChyanMsixPackage? Data { get; init; }
}
