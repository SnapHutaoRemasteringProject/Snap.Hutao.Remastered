// Copyright (c) Millennium-Science-Technology-R-D-Inst. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Service.Game.AdvancedStart;

namespace Snap.Hutao.Remastered.Test.RuntimeBehavior;

[TestClass]
public sealed class AdvancedStartProgramTargetTest
{
    [TestMethod]
    public void PackagedApplicationTargetCarriesAumid()
    {
        string target = AdvancedStartProgramTarget.CreatePackagedApplication("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App");
        AdvancedStartProgramTarget parsed = AdvancedStartProgramTarget.Parse(target);

        Assert.AreEqual(AdvancedStartProgramTargetKind.PackagedApplication, parsed.Kind);
        Assert.AreEqual("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", parsed.Argument);
    }

    [TestMethod]
    public void ShellNamespaceTargetIsDetected()
    {
        AdvancedStartProgramTarget parsed = AdvancedStartProgramTarget.Parse("shell:AppsFolder\\Contoso.App_123!App");

        Assert.AreEqual(AdvancedStartProgramTargetKind.PackagedApplication, parsed.Kind);
        Assert.AreEqual("Contoso.App_123!App", parsed.Argument);

        AdvancedStartProgramTarget shell = AdvancedStartProgramTarget.Parse("shell:ControlPanelFolder");
        Assert.AreEqual(AdvancedStartProgramTargetKind.Shell, shell.Kind);
    }

    [TestMethod]
    public void ShortcutAndExecutableTargetsAreClassified()
    {
        Assert.AreEqual(AdvancedStartProgramTargetKind.Shortcut, AdvancedStartProgramTarget.Parse(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Tool.lnk").Kind);
        Assert.AreEqual(AdvancedStartProgramTargetKind.Shortcut, AdvancedStartProgramTarget.Parse(@"C:\Apps\Tool.appref-ms").Kind);
        Assert.AreEqual(AdvancedStartProgramTargetKind.Executable, AdvancedStartProgramTarget.Parse(@"C:\Apps\Tool.exe").Kind);
    }
}
