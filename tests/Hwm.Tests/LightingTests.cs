using System.IO;
using System.Windows.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class LightingTests
{
    private readonly LightingProfile profile = new(
        [new("strip", "front", "case"), new("strip", "side", "case", true)], "#FFCCAF");

    [TestMethod]
    public void PeripheralsWorkWithoutAnAuraService()
    {
        Assert.AreSame(LightingFiles.Peripherals, LightingWindow.InitialProvider(null, true));
        Assert.AreSame(LightingFiles.Peripherals, LightingWindow.InitialProvider(false, true));
        Assert.AreSame(LightingFiles.Aura, LightingWindow.InitialProvider(true, true));
        Assert.AreSame(LightingFiles.Aura, LightingWindow.InitialProvider(null, false));
    }

    [STATestMethod]
    public void EmptyScanDisablesWritesButAllowsClearingAnOldProfile()
    {
        var window = new LightingWindow();
        try
        {
            window.ShowLights(profile.Zones);
            window.ShowLights([]);
            Assert.AreEqual(0, window.Rows.Items.Count);
            Assert.IsFalse(window.Apply.IsEnabled);
            Assert.IsTrue(window.Disable.IsEnabled);
            Assert.AreEqual(System.Windows.Visibility.Visible, window.Empty.Visibility);
            window.ShowLights(profile.Zones);
            Assert.IsTrue(window.Apply.IsEnabled);
            Assert.AreEqual(System.Windows.Visibility.Collapsed, window.Empty.Visibility);
        }
        finally { window.Close(); }
    }

    [TestMethod]
    public void AlwaysOffWinsDuringIdentificationAndEveryModeChange()
    {
        var desktop = new[] { Color.FromRgb(255, 204, 175), Colors.Black };
        CollectionAssert.AreEqual(desktop, profile.Render(false, null));
        CollectionAssert.AreEqual(new[] { Colors.White, Colors.Black }, profile.Render(false, [0, 1]));
        CollectionAssert.AreEqual(new[] { Colors.Black, Colors.Black }, profile.Render(true, [0, 1]));
        CollectionAssert.AreEqual(desktop, profile.Render(false, null));
    }

    [TestMethod]
    public void ReorderedDevicesNeedIdentificationAgain()
    {
        Assert.IsTrue(profile.Matches([new("strip", "front"), new("strip", "side")]));
        Assert.IsFalse(profile.Matches([new("strip", "side"), new("strip", "front")]));
        Assert.IsFalse(profile.Matches([new("strip", "front")]));
    }

    [TestMethod]
    public void AuraWaitsForStartupAndRejectsConnectionsFromAnEarlierService()
    {
        var now = DateTime.UtcNow;
        var started = now.AddSeconds(-30);
        Assert.ThrowsExactly<AuraUnavailableException>(() => AuraController.RequireService(null, now));
        Assert.ThrowsExactly<AuraUnavailableException>(() => AuraController.RequireService(started, now.AddMilliseconds(-1)));
        Assert.AreEqual(started, AuraController.RequireService(started, now));
        Assert.AreEqual(started, AuraController.RequireService(started, now, started));
        Assert.ThrowsExactly<AuraUnavailableException>(() => AuraController.RequireService(started, now, started.AddMinutes(-1)));
    }

    [TestMethod]
    public void AuraNeedsAnInitialModeAndReleasesControlWhenTheServiceDisconnects()
    {
        using var invalid = new MemoryStream([2]);
        Assert.AreEqual(1, AuraWorker.Listen(invalid, (_, _) => Assert.Fail()));

        using var updates = new MemoryStream([0, 1]);
        var released = false;
        var result = AuraWorker.Listen(updates, (blackout, stopping) =>
        {
            Assert.IsTrue(stopping.WaitHandle.WaitOne(TimeSpan.FromSeconds(5)));
            Assert.IsTrue(blackout());
            released = true;
        });
        Assert.AreEqual(0, result);
        Assert.IsTrue(released);
    }

    [STATestMethod]
    public void NamingAndExcludingOneLightDoesNotChangeIdenticalEntries()
    {
        var window = new LightingWindow();
        try
        {
            var lights = new Zone[] { new("Strip", "Strip_1"), new("Pad", "Logo"), new("Strip", "Strip_1") };
            window.ShowLights(lights);
            Assert.AreEqual("2 controllers · 3 lights", window.Count.Text);
            var rows = window.Rows.Items.Cast<LightRow>().ToArray();
            Assert.AreEqual("LED 1", rows.Single(r => r.Index == 0).Title);
            Assert.AreEqual("Logo", rows.Single(r => r.Index == 1).Title);

            window.Rows.SelectedItem = rows.Single(r => r.Index == 2);
            window.GroupName.Text = "Side";
            window.SetGroup.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            window.ToggleOff.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));

            var selected = (LightRow)window.Rows.SelectedItem;
            Assert.AreEqual(2, selected.Index);
            Assert.AreEqual("Side", selected.Title);
            Assert.AreEqual("LED 1 · Always off", selected.Detail);
            Assert.AreEqual(new Zone("Strip", "Strip_1"), lights[0]);
            Assert.AreEqual(new Zone("Pad", "Logo"), lights[1]);
            Assert.AreEqual("Strip_1", lights[2].Name);
        }
        finally { window.Close(); }
    }

    [STATestMethod]
    public void WindowBindsASelectionAndValidatesColorWithoutTouchingHardware()
    {
        var window = new LightingWindow();
        try
        {
            window.ShowLights(profile.Zones);
            window.Rows.SelectAll();
            Assert.AreEqual(2, window.Rows.SelectedItems.Count);
            window.Hex.Text = "invalid";
            Assert.IsNull(window.Sample.Fill);
            window.Hex.Text = profile.Color;
            Assert.IsNotNull(window.Sample.Fill);
            window.Measure(new System.Windows.Size(730, 730));
            window.Arrange(new System.Windows.Rect(0, 0, 730, 730));
            window.UpdateLayout();
        }
        finally { window.Close(); }
    }
}
