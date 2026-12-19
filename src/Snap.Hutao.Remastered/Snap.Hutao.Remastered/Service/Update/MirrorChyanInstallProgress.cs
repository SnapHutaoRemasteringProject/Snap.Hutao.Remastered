// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Web.MirrorChyan;
using Windows.Management.Deployment;

namespace Snap.Hutao.Remastered.Service.Update;

internal sealed class MirrorChyanInstallProgress(IProgress<DeploymentProgress> progress) : IProgress<DeploymentProgress>
{
    public void Report(DeploymentProgress value)
    {
        const uint Start = MirrorChyanClient.DownloadProgressLimit;
        value.percentage = Start + (value.percentage * (100 - Start) / 100);
        progress.Report(value);
    }
}
