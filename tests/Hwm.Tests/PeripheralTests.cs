using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Hwm.Tests;

[TestClass]
public sealed class PeripheralTests
{
    private const string Keyboard = """
        {"name":"Sample Board","display_name":"","type":5,"active_mode":0,"modes":[{"name":"Off"},{"name":"Static"}]}
        """;
    private const string Mouse = """
        {"name":"Sample Mouse","display_name":"Pointer","type":6,"active_mode":1,"modes":[{"name":"Off"},{"name":"Static"}]}
        """;

    private static string Snapshot(params string[] items) => "{\"controllers\":[" + string.Join(",", items) + "]}";

    [TestMethod]
    public void ScanUsesTheCliDisplayNameAndIgnoresEnumerationOrder()
    {
        var first = OpenRgbController.ReadSnapshot(Snapshot(Keyboard, Mouse));
        var again = OpenRgbController.ReadSnapshot(Snapshot(Mouse, Keyboard));
        CollectionAssert.AreEqual(first, again);
        Assert.AreEqual((new Zone("Pointer", "Mouse"), "Static"), first[0]);
        Assert.AreEqual((new Zone("Sample Board", "Keyboard"), "Off"), first[1]);
        foreach (var files in new[] { LightingFiles.Aura, LightingFiles.Peripherals })
        {
            Assert.IsTrue(Path.IsPathFullyQualified(files.Profile));
            Assert.IsTrue(Path.IsPathFullyQualified(files.Preview));
        }
        Assert.AreNotEqual(LightingFiles.Aura.Profile, LightingFiles.Peripherals.Profile);
        Assert.AreNotEqual(LightingFiles.Aura.Preview, LightingFiles.Peripherals.Preview);
    }

    [TestMethod]
    public void RejectsAmbiguousSelectorsAndUnsupportedModesBeforeControl()
    {
        foreach (var input in new[]
        {
            Snapshot(Keyboard, Keyboard), Snapshot(Keyboard, Keyboard.Replace("Board", "Board Mini")),
            Snapshot(Mouse.Replace("Pointer", "2nd Mouse")), Snapshot(Mouse.Replace("Static", "Wave")),
            Snapshot(Mouse.Replace("\"type\":6", "\"type\":1"))
        })
            Assert.ThrowsExactly<InvalidDataException>(() => OpenRgbController.ReadSnapshot(input));
    }
}
