using System.IO;
using Hwm.Host;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class HostTests
{
    private static readonly HyperV Running = new()
    {
        PlatformEnabled = true, HypervisorRunning = true, ManagementRunning = true, PowerShellEnabled = true
    };

    [TestMethod]
    public void RunningHypervisorCanMaskVirtualizationFlags()
    {
        var host = Running with { CpuSupported = false, FirmwareEnabled = false };
        Assert.AreEqual(HyperVStatus.Ready, host.Status);
    }

    [TestMethod]
    public void SecurityHypervisorAloneDoesNotMakeAHostReady()
    {
        var host = Running with { PlatformEnabled = false };
        Assert.AreEqual(HyperVStatus.NotInstalled, host.Status);
    }

    [TestMethod]
    public void MissingProviderIsNotAConfirmedFailureOrSuccess()
    {
        Assert.AreEqual(HyperVStatus.Unknown, new HyperV().Status);
        Assert.AreEqual(HyperVStatus.Unknown, (Running with { ManagementRunning = null }).Status);
    }

    [TestMethod]
    public void DistinguishesFirmwareFromWindowsFeatures()
    {
        var off = Running with { HypervisorRunning = false, PlatformEnabled = false, FirmwareEnabled = false };
        Assert.AreEqual(HyperVStatus.FirmwareDisabled, off.Status);
        Assert.AreEqual(HyperVStatus.NotInstalled, (off with { FirmwareEnabled = true }).Status);
        Assert.AreEqual(HyperVStatus.Unsupported, (off with { CpuSupported = false }).Status);
    }

    [TestMethod]
    public void DistinguishesMissingToolsAndStoppedServices()
    {
        Assert.AreEqual(HyperVStatus.ToolsMissing, (Running with { PowerShellEnabled = false }).Status);
        Assert.AreEqual(HyperVStatus.HypervisorInactive, (Running with { HypervisorRunning = false }).Status);
        Assert.AreEqual(HyperVStatus.ManagementStopped, (Running with { ManagementRunning = false }).Status);
    }

    [TestMethod]
    public void FolderCheckOnlyReadsExistingStorage()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var marker = Path.Join(folder.FullName, "keep.txt");
            File.WriteAllText(marker, "unchanged");
            var missing = Path.Join(folder.FullName, "missing");
            Assert.IsNotNull(StorageFolder.Check(missing).Problem);
            Assert.IsNotNull(StorageFolder.Check("relative").Problem);
            Assert.IsNotNull(StorageFolder.Check(marker).Problem);
            Assert.IsTrue(StorageFolder.Check(folder.FullName).FreeBytes > 0);
            CollectionAssert.AreEqual(new[] { marker }, Directory.GetFileSystemEntries(folder.FullName));
            Assert.AreEqual("unchanged", File.ReadAllText(marker));
        }
        finally
        {
            File.Delete(Path.Join(folder.FullName, "keep.txt"));
            folder.Delete();
        }
    }
}
