using System.Windows;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class LinuxSetupTests
{
    private const ulong GiB = 1UL << 30;
    private readonly MemoryPlan plan = new(2, 8, 10, 4);
    private readonly InstallImage image = new("sample", "Sample installer", 3L << 30);
    private readonly VmCreation creation = new("example", "folder", "network", "sample", "", "", 8, 2, 48);

    [TestMethod]
    public void SpaceBudgetIncludesDownloadsAndLeavesRoomForMaximumMemory()
    {
        Assert.IsNull(creation.Problem(plan, image, 61 * GiB));
        Assert.IsNotNull(creation.Problem(plan, image, 61 * GiB - 1));
        Assert.IsNull((creation with { Iso = "local.iso" }).Problem(plan, image, 58 * GiB));
        Assert.IsNotNull(creation.Problem(plan, image, null));
        Assert.IsNotNull((creation with { Target = 8 }).Problem(plan, image, 80 * GiB));
        Assert.IsNotNull((creation with { Maximum = 11 }).Problem(plan, image, 80 * GiB));
        Assert.IsNotNull((creation with { Disk = 23 }).Problem(plan, image, 80 * GiB));
    }

    [TestMethod]
    public void CustomInstallerRequiresLocalMediaAndAReviewedDigest()
    {
        var custom = image with { Id = "custom", Bytes = 0 };
        var request = creation with { Image = custom.Id, Iso = "local.iso" };
        Assert.IsNotNull(request.Problem(plan, custom, 80 * GiB));
        Assert.IsNull((request with { Digest = "reviewed" }).Problem(plan, custom, 80 * GiB));
    }

    [STATestMethod]
    public void SetupSeparatesPendingUnmanagedAndVerifiedGuests()
    {
        var window = new LinuxWindow(null);
        try
        {
            var pending = new LinuxVm(Guid.NewGuid(), "Guest", "Off", false, 3, 6144, 0, "Nothing", 200);
            var verified = pending with { Id = Guid.NewGuid(), Managed = true };
            var existing = pending with { Id = Guid.NewGuid(), Target = null, State = "Running" };
            var data = new LinuxInventory(plan, ["Network"], [pending, verified, existing], true);
            window.ShowInventory(data);
            window.Navigation.SelectedIndex = 1;
            Assert.AreEqual(1, window.Vm.Items.Count);
            Assert.AreEqual(pending, window.Vm.SelectedItem);
            Assert.IsTrue(window.Run.IsEnabled);
            window.Navigation.SelectedIndex = 2;
            Assert.AreEqual(2, window.Vm.Items.Count);
            window.Vm.SelectedItem = pending;
            Assert.IsTrue(window.PairTarget.IsReadOnly);
            Assert.IsFalse(window.Run.IsEnabled);
            window.Fingerprint.Text = "sample";
            window.Vm.SelectedItem = existing;
            Assert.AreEqual("", window.Fingerprint.Text);
            Assert.IsFalse(window.PairTarget.IsReadOnly);
            Assert.IsTrue(window.Run.IsEnabled);
            window.ShowInventory(data with { Service = false }, existing.Id);
            Assert.IsFalse(window.Run.IsEnabled);
            window.Navigation.SelectedIndex = 4;
            Assert.AreEqual(verified, window.Managed.Items.Cast<LinuxVm>().Single());
            Assert.AreEqual(Visibility.Collapsed, window.Run.Visibility);
        }
        finally { window.Close(); }
    }
}
