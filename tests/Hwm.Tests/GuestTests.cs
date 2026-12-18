using Hwm.Host;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class GuestTests
{
    private readonly Pairing pairing = new("", "", Guid.NewGuid().ToString("N"), 1024, 100);
    private GuestSample Reading => new(pairing.Enrollment, Guid.NewGuid(), 2048, 1024, "100000 100000",
        (1024L * 1024 * 1024).ToString(), "desktop");

    [TestMethod]
    public void RequiresLiveMemoryAndTheEnrolledGuest()
    {
        Assert.IsTrue(Reading.Matches(pairing, false));
        Assert.IsFalse((Reading with { Enrollment = Guid.NewGuid().ToString("N") }).Matches(pairing, false));
        Assert.IsFalse((Reading with { Boot = Guid.Empty }).Matches(pairing, false));
        Assert.IsFalse((Reading with { AvailableMiB = 4096 }).Matches(pairing, false));
    }

    [TestMethod]
    public void ChecksBothControlsAndAcceptsStricterLimits()
    {
        Assert.IsFalse((Reading with { CpuMax = "100001 100000" }).Matches(pairing, false));
        Assert.IsFalse((Reading with { MemoryHigh = "max" }).Matches(pairing, false));
        Assert.IsTrue((Reading with { CpuMax = "40000 50000", MemoryHigh = "524288" }).Matches(pairing, false));
        var server = Reading with { Mode = "server", CpuMax = "max 100000", MemoryHigh = "max" };
        Assert.IsFalse(server.Matches(pairing, false));
        Assert.IsTrue(server.Matches(pairing, true));
    }
}
