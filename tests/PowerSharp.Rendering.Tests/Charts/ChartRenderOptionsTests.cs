// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>The options of what PowerPoint does not draw (T17.31.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-CHR-006")]
[Requirement("FR-CHR-195")]
public sealed class ChartRenderOptionsTests
{
    [TestMethod]
    public void Defaults_AreThoseOfTheSpec()
    {
        ChartRenderOptions options = new RenderOptions().Charts;

        Assert.AreEqual(ChartRenderOptions.Default, options);
        Assert.IsFalse(options.ColorVisionSafe);
        Assert.IsFalse(options.ResolveLabelCollisions);
        Assert.AreEqual(HiddenDataTableMode.Auto, options.Accessibility.DataTable);
        Assert.IsTrue(options.Accessibility.UseSummaryAltText);
        Assert.AreEqual(2_000, options.Accessibility.MaxDataTableCells);
    }

    [TestMethod]
    public void Values_AreChecked()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new RenderOptions { Charts = null! });
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new ChartRenderOptions { Accessibility = null! });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ChartAccessibilityOptions { DataTable = (HiddenDataTableMode)3 });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ChartAccessibilityOptions { MaxDataTableCells = 3 });
        Assert.AreEqual(4, new ChartAccessibilityOptions { MaxDataTableCells = 4 }.MaxDataTableCells);
    }

    [TestMethod]
    public void Copies_ChangeOneValue_AndAreEqualByValue()
    {
        ChartRenderOptions options = ChartRenderOptions.Default with { Accessibility = ChartAccessibilityOptions.Default with { DataTable = HiddenDataTableMode.Off } };

        Assert.AreEqual(HiddenDataTableMode.Off, options.Accessibility.DataTable);
        Assert.IsTrue(options.Accessibility.UseSummaryAltText);
        Assert.AreEqual(HiddenDataTableMode.Auto, ChartRenderOptions.Default.Accessibility.DataTable);
        Assert.AreEqual(new ChartRenderOptions { Accessibility = new ChartAccessibilityOptions { DataTable = HiddenDataTableMode.Off } }, options);
    }
}
