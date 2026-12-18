using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class SessionTests
{
    [TestMethod]
    public async Task LoginCancelsASlowServerRequestBeforeApplyingWindowsPriority()
    {
        var waiting = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        await using var checks = new GuestChecks((server, token) =>
        {
            calls++;
            if (!server)
            {
                Assert.IsTrue(waiting.Task.IsCanceled);
                return Task.FromResult(0);
            }
            token.Register(() => waiting.TrySetCanceled());
            return waiting.Task;
        });
        Assert.IsNull(await checks.PollAsync(true, 0, default));
        Assert.IsNull(await checks.PollAsync(true, 3000, default));
        Assert.AreEqual(1, calls);
        Assert.IsNull(await checks.PollAsync(false, 6000, default));
        Assert.AreEqual(0, await checks.PollAsync(false, 9000, default));
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task FailedChecksRetrySoonerThanHealthyRenewals()
    {
        int calls = 0;
        await using var checks = new GuestChecks((_, _) => Task.FromResult(++calls == 1 ? 1 : 0));
        await checks.PollAsync(false, 0, default);
        Assert.AreEqual(1, await checks.PollAsync(false, 3000, default));
        await checks.PollAsync(false, 17999, default);
        Assert.AreEqual(1, calls);
        await checks.PollAsync(false, 18000, default);
        Assert.AreEqual(0, await checks.PollAsync(false, 21000, default));
        await checks.PollAsync(false, 47999, default);
        Assert.AreEqual(2, calls);
        await checks.PollAsync(false, 48000, default);
        Assert.AreEqual(3, calls);
    }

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
