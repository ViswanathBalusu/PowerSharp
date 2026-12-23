// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Rendering.SvgConversion;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SvgConversion;

/// <summary>T14.20.03: text becomes text boxes at its first baseline, or outlines (spec 14 section 6.10).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-570")]
public sealed class TextMapperTests
{
    private const string Label = "<text x=\"20\" y=\"100\" font-family=\"Arial\" font-size=\"40\" font-weight=\"bold\" fill=\"#C00000\">Label</text>";

    [TestMethod]
    public void Text_BecomesATextBox()
    {
        using var scene = new SvgCase(Label);

        var box = (AutoShape)scene.Leaves.Single();
        PowerSharp.RichText.Run run = box.TextBody!.Paragraphs.Single().Runs.Single();
        Assert.AreEqual("Label", run.Text);
        Assert.AreEqual(40 * SvgCase.Px, run.Properties.Size!.Value.Emu);
        Assert.IsTrue(run.Properties.Bold);
        Assert.IsFalse(run.Properties.Italic);
        Assert.AreEqual(20 * SvgCase.Px, box.Transform!.Offset!.Value.X.Emu);

        // The top of the box lies an ascent above the baseline of 100, and the ascent of a font is less than its size and more than half of it.
        long top = box.Transform.Offset.Value.Y.Emu;
        Assert.IsTrue(top > 60 * SvgCase.Px && top < 80 * SvgCase.Px, top.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void TextAsShapes_GivesOutlinesOnTheBaseline()
    {
        using var scene = new SvgCase(Label.Replace("Label", "HIT", System.StringComparison.Ordinal), new SvgToShapesOptions { TextAsShapes = true });

        var shape = (AutoShape)scene.Leaves.Single();
        Assert.IsInstanceOfType<CustomGeometry>(shape.Geometry);
        Assert.IsNull(shape.TextBody?.Paragraphs.SelectMany(static paragraph => paragraph.Runs).FirstOrDefault());

        // Capital letters without a curve stand on the baseline.
        double bottom = (shape.Transform!.Offset!.Value.Y.Emu + shape.Transform.Extent!.Value.Height.Emu) / (double)SvgCase.Px;
        Assert.AreEqual(100, bottom, 1);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }
}