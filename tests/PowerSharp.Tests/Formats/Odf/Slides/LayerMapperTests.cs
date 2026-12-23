// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Slides;

/// <summary>Tests of <see cref="LayerMapper"/> (T23.04.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-092")]
public sealed class LayerMapperTests
{
    private const string Layers =
        "<draw:layer-set><draw:layer draw:name=\"layout\"/><draw:layer draw:name=\"Secret\" draw:display=\"none\"/><draw:layer draw:name=\"Fixed\" draw:protected=\"true\"/>"
        + "<draw:layer draw:name=\"Print\" draw:display=\"printer\"/></draw:layer-set>";

    [TestMethod]
    [DataRow("layout", false, false)]
    [DataRow("Secret", true, false)]
    [DataRow("Fixed", false, true)]
    [DataRow("Print", false, false)]
    [DataRow("Unknown", false, false)]
    public void Apply_Layer_HidesOrLocksAndKeepsItsName(string layer, bool hidden, bool locked)
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, Layers + OdfReadRun.Master).ReadContent(
            "<draw:page draw:master-page-name=\"Default\"><draw:frame draw:layer=\"" + layer + "\" svg:width=\"1cm\" svg:height=\"1cm\"><draw:text-box/></draw:frame></draw:page>");
        Shape shape = run.Presentation.Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual(hidden, shape.IsHidden);
        Assert.AreEqual(locked ? ShapeLockFlags.Move | ShapeLockFlags.Resize : ShapeLockFlags.None, shape.Locks);
        Assert.IsTrue(StyleNameMemory.TryGet(shape, OdfNamespace.Draw, "layer", out string? name));
        Assert.AreEqual(layer, name);
        Assert.IsEmpty(run.Codes.Where(static c => c != "PS2310"));
    }

    [TestMethod]
    public void ReadLayerSet_DuplicateAndInvalid_AreReported()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(
            string.Empty,
            "<draw:layer-set><draw:layer draw:name=\"A\" draw:display=\"none\"/><draw:layer draw:name=\"A\"/><draw:layer draw:name=\"B\" draw:display=\"moon\" draw:protected=\"maybe\"/></draw:layer-set>" + OdfReadRun.Master);
        Assert.IsTrue(run.Layers.Layers["A"].IsHidden, "the first layer of a name counts");
        Assert.IsFalse(run.Layers.Layers["B"].IsHidden);
        Assert.IsFalse(run.Layers.Layers["B"].IsProtected);
        Assert.AreEqual(1, run.Count("PS2306"));
        Assert.IsGreaterThan(0, run.Count("PS2308"));
    }
}
