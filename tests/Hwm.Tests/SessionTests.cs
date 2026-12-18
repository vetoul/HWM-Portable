using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class SessionTests
{
    [TestMethod]
    public void ServerModeNeedsSustainedAbsenceAndEndsOnLoginOrUncertainty()
    {
        var policy = new SessionPolicy();
        Assert.IsFalse(policy.ShouldUseServer(false, 0));
        Assert.IsFalse(policy.ShouldUseServer(false, 14999));
        Assert.IsTrue(policy.ShouldUseServer(false, 15000));
        Assert.IsFalse(policy.ShouldUseServer(null, 15001));
        Assert.IsFalse(policy.ShouldUseServer(false, 20000));
        Assert.IsTrue(policy.ShouldUseServer(false, 35000));
        Assert.IsFalse(policy.ShouldUseServer(true, 35001));
    }
}
