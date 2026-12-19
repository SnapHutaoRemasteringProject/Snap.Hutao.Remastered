// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Service.Game.AdvancedStart;

public interface IAdvancedStartProgramLauncher
{
    bool IsAvailable(string target);

    void Launch(string target);
}
