using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

namespace Snap.Hutao.Remastered.Test.RuntimeBehavior;

[TestClass]
public sealed class StartupPipeNameTest
{
    private const string UserSid = "S-1-5-21-1-2-3-1001";
    private const string OtherUserSid = "S-1-5-21-1-2-3-10010";
    private const string Profile = ".0123456789ABCDEF01234567";

    [TestMethod]
    public void DefaultAndProfileEndpointsAreUniqueAcrossUsers()
    {
        Assert.AreNotEqual(StartupPipeName.ForUser(UserSid, ""), StartupPipeName.ForUser(OtherUserSid, ""));
        Assert.AreNotEqual(StartupPipeName.ForUser(UserSid, Profile), StartupPipeName.ForUser(OtherUserSid, Profile));
        Assert.AreNotEqual(StartupPipeName.ForUser(UserSid, ""), StartupPipeName.ForUser(UserSid, Profile));
    }

    [TestMethod]
    public void NotificationHostNamesMustBelongToItsOwnUserAndUseAValidProfile()
    {
        Assert.IsTrue(StartupPipeName.IsForUser(StartupPipeName.ForUser(UserSid, ""), UserSid));
        Assert.IsTrue(StartupPipeName.IsForUser(StartupPipeName.ForUser(UserSid, Profile), UserSid));
        Assert.IsFalse(StartupPipeName.IsForUser(StartupPipeName.ForUser(OtherUserSid, Profile), UserSid));
        Assert.IsFalse(StartupPipeName.IsForUser(StartupPipeName.ForUser(OtherUserSid, ""), UserSid));
        Assert.IsFalse(StartupPipeName.IsForUser(StartupPipeName.ForUser(UserSid, Profile + "0"), UserSid));
        Assert.IsFalse(StartupPipeName.IsForUser(StartupPipeName.ForUser(UserSid, Profile[..^1] + "Z"), UserSid));
        Assert.IsFalse(StartupPipeName.IsForUser("Snap.Hutao.Remastered.PrivateNamedPipe", UserSid));
    }
}
