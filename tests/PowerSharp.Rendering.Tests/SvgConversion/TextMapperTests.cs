// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Rendering.SvgConversion;
using PowerSharp.RichText;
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

    [TestMethod]
    public void ALine_IsOneBoxWithARunForEachStyle()
    {
        using var scene = new SvgCase("<text x=\"100\" y=\"50\" text-anchor=\"middle\" font-family=\"Arial\" font-size=\"20\">Save <tspan font-weight=\"bold\" fill=\"#C00000\">40%</tspan> now</text>");

        var box = (AutoShape)scene.Leaves.Single();
        PowerSharp.RichText.Paragraph paragraph = box.TextBody!.Paragraphs.Single();
        Assert.AreEqual("Save |40%| now", string.Join('|', paragraph.Runs.Select(static run => run.Text)));
        Assert.AreEqual("False|True|False", string.Join('|', paragraph.Runs.Select(static run => run.Properties.Bold)));

        // The box is centered on the anchor, so that a wider font grows to both sides.
        Assert.AreEqual(TextAlignment.Center, paragraph.Properties.Alignment);
        Assert.AreEqual(100, (box.Transform!.Offset!.Value.X.Emu + (box.Transform.Extent!.Value.Width.Emu / 2.0)) / SvgCase.Px, 0.05);
    }

    [TestMethod]
    public void NewPositions_StartNewBoxes()
    {
        using var scene = new SvgCase("<text x=\"10\" y=\"50\" font-family=\"Arial\" font-size=\"20\">one<tspan x=\"10\" dy=\"24\">two</tspan><tspan x=\"120\">three</tspan></text>");

        Assert.AreEqual("one|two|three", string.Join('|', scene.Leaves.Select(static shape => ((AutoShape)shape).TextBody!.Paragraphs.Single().Runs.Single().Text)));
    }

    [TestMethod]
    public void ShiftsSpacingAndLines_BecomeProperties()
    {
        using var scene = new SvgCase(
            "<text x=\"10\" y=\"50\" font-family=\"Arial\" font-size=\"20\">x<tspan dy=\"-6\" font-size=\"12\">2</tspan></text>"
            + "<text x=\"10\" y=\"90\" font-family=\"Arial\" font-size=\"20\" letter-spacing=\"3\">wide</text>"
            + "<text x=\"10\" y=\"130\" font-family=\"Arial\" font-size=\"20\" text-decoration=\"underline line-through\">lines</text>");

        PowerSharp.RichText.Run[][] boxes = [.. scene.Leaves.Select(static shape => ((AutoShape)shape).TextBody!.Paragraphs.Single().Runs.ToArray())];
        Assert.AreEqual(3, boxes.Length);

        // Superscript shows at two thirds of its size: 18 for 12; it is 6 of 18 up.
        Assert.IsNull(boxes[0][0].Properties.Baseline);
        Assert.AreEqual(18 * SvgCase.Px, boxes[0][1].Properties.Size!.Value.Emu);
        Assert.AreEqual(33.333, boxes[0][1].Properties.Baseline!.Value.Units / 1000.0, 0.05);

        // 3 pixels are 2.25 points.
        Assert.AreEqual(2.25 * 12_700, boxes[1].Single().Properties.Spacing!.Value.Emu, 130);
        Assert.AreEqual(TextUnderline.Single, boxes[2].Single().Properties.Underline);
        Assert.AreEqual(TextStrike.Single, boxes[2].Single().Properties.Strike);
    }

    [TestMethod]
    public void TurnedText_StaysTextInATurnedBox()
    {
        using var scene = new SvgCase("<text transform=\"translate(100 150) rotate(-90)\" font-family=\"Arial\" font-size=\"24\">Units sold</text>");

        var box = (AutoShape)scene.Leaves.Single();
        Assert.AreEqual("Units sold", box.TextBody!.Paragraphs.Single().Runs.Single().Text);
        Assert.AreEqual(270, box.Transform!.Rotation!.Value.Degrees, 0.01);
        Assert.IsGreaterThan(0.95, scene.Similarity());
    }

    [TestMethod]
    [DataRow("<path id=\"p\" d=\"M20 150 A80 80 0 0 1 180 150\" fill=\"none\"/><text font-family=\"Arial\" font-size=\"20\"><textPath xlink:href=\"#p\">Along a curve</textPath></text>")]
    [DataRow("<text x=\"20\" y=\"100\" font-family=\"Arial\" font-size=\"30\" fill=\"none\" stroke=\"#C00000\">Outline</text>")]
    [DataRow("<text transform=\"matrix(1 0 .5 1 0 0)\" x=\"20\" y=\"100\" font-family=\"Arial\" font-size=\"30\">Slanted</text>")]
    public void WhatABoxCannotShow_StaysOutlines(string element)
    {
        using var scene = new SvgCase(element.Replace("xlink:href", "href", System.StringComparison.Ordinal));

        Assert.IsNotEmpty(scene.Leaves);
        Assert.IsTrue(scene.Leaves.All(static shape => shape is AutoShape { IsTextBox: false, Geometry: CustomGeometry }));
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }
}
