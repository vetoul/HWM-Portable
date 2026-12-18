using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hwm.Host;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class SetupTests
{
    [STATestMethod]
    public void StorageBarRendersReadOnlyInventoryAndRefreshes()
    {
        var window = new SetupWindow();
        try
        {
            var host = new Inventory(new HyperV(), new Memory(null, null, null), [], null,
                [new Volume("Sample", 100, 75)]);
            var content = (FrameworkElement)window.Content;
            foreach (var free in new[] { 75, 50 })
            {
                window.ShowInventory(host with { Volumes = [new Volume("Sample", 100, free)] });
                content.Measure(new Size(840, 650));
                content.Arrange(new Rect(0, 0, 840, 650));
                content.UpdateLayout();
                var bar = FindBar(window.Volumes);
                Assert.IsNotNull(bar);
                Assert.AreEqual(1 - free / 100.0, bar.Value);
            }
        }
        finally { window.Close(); }
    }

    private static ProgressBar? FindBar(DependencyObject root)
    {
        if (root is ProgressBar bar) return bar;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindBar(VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }
}
