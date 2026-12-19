// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Service.Game.AdvancedStart.Model;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Game.AdvancedStart;

public interface IInstalledApplicationService
{
    ValueTask<ImmutableArray<InstalledApplication>> GetInstalledApplicationsAsync();
}
