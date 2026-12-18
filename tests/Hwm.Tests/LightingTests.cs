using System.Windows.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class LightingTests
{
    private readonly LightingProfile profile = new(
        [new("strip", "front", "case"), new("strip", "side", "case", true)], "#FFCCAF");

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

    [STATestMethod]
    public void WindowBindsASelectionAndValidatesColorWithoutTouchingHardware()
    {
        var window = new LightingWindow();
        try
        {
            window.Rows.ItemsSource = profile.Zones;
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
