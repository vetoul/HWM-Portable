using System.Net;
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
    public void AddressFallbackIsLazyBoundedAndOnlyUsedForMatchedAdapters()
    {
        var addresses = Enumerable.Range(1, 8).Select(i => new IPAddress(i)).ToArray();
        var fixedGuest = pairing with { Address = addresses[0].ToString() };
        var dynamicGuest = fixedGuest with { AdapterMac = "sample" };
        var calls = 0;
        IPAddress[] Lookup(string mac)
        {
            Assert.AreEqual("sample", mac);
            calls++;
            return [IPAddress.Any, IPAddress.Loopback, .. addresses];
        }

        CollectionAssert.AreEqual(addresses[..1], Guest.Candidates(fixedGuest, null, Lookup).ToArray());
        Assert.AreEqual(addresses[1], Guest.Candidates(dynamicGuest, addresses[1], Lookup).First());
        Assert.AreEqual(0, calls);
        CollectionAssert.AreEqual(new[] { addresses[1], addresses[0], addresses[2], addresses[3], addresses[4] },
            Guest.Candidates(dynamicGuest, addresses[1], Lookup).ToArray());
        Assert.AreEqual(1, calls);
    }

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
