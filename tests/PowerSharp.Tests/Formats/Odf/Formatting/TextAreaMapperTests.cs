// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Formatting;

/// <summary>Text-area and display properties (T23.07.06), one case per attribute value.</summary>
[TestClass]
public sealed class TextAreaMapperTests
{
    private const string Box = "<draw:frame draw:style-name=\"gr1\" svg:width=\"4cm\" svg:height=\"2cm\"><draw:text-box><text:p>x</text:p></draw:text-box></draw:frame>";
    private const string Rect = "<draw:rect draw:style-name=\"gr1\" svg:width=\"4cm\" svg:height=\"2cm\"><text:p>x</text:p></draw:rect>";

    private static TextBodyProperties Read(OdfReadRun run, string properties, string shape = Box)
    {
        return OdfFormatRun.Read(run, properties, shape: shape).TextBody!.Properties;
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-174")]
    [DataRow("left", false, "")]
    [DataRow("center", true, "")]
    [DataRow("right", false, "PS2325")]
    [DataRow("justify", false, "")]
    public void HorizontalAlignment_Maps(string value, bool center, string codes)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(center, Read(run, "draw:textarea-horizontal-align=\"" + value + "\"").AnchorCenter);
        Assert.AreEqual(codes, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-174")]
    [DataRow("top", TextAnchor.Top)]
    [DataRow("middle", TextAnchor.Center)]
    [DataRow("bottom", TextAnchor.Bottom)]
    [DataRow("justify", TextAnchor.Top)]
    public void VerticalAlignment_Maps(string value, TextAnchor expected)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(expected, Read(run, "draw:textarea-vertical-align=\"" + value + "\"").Anchor);
        Assert.AreEqual(0, run.ShapeCodes.Length);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-174")]
    public void Padding_IsTheInsets_AndASideWinsOverAll()
    {
        using var run = new OdfReadRun();
        TextBodyProperties body = Read(run, "fo:padding=\"1mm\" fo:padding-left=\"2mm\" fo:padding-bottom=\"3mm\"");
        Assert.AreEqual(new Length(72_000), body.InsetLeft);
        Assert.AreEqual(new Length(36_000), body.InsetTop);
        Assert.AreEqual(new Length(36_000), body.InsetRight);
        Assert.AreEqual(new Length(108_000), body.InsetBottom);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-174")]
    [DataRow("draw:auto-grow-height=\"true\"", "Shape", "")]
    [DataRow("draw:auto-grow-height=\"false\"", "None", "")]
    [DataRow("draw:auto-grow-width=\"true\"", "Shape", "")]
    [DataRow("draw:auto-grow-width=\"false\"", "None", "")]
    [DataRow("draw:fit-to-size=\"true\"", "Normal", "PS2325")]
    [DataRow("draw:fit-to-size=\"all\"", "Normal", "PS2325")]
    [DataRow("draw:fit-to-size=\"proportional\"", "Normal", "PS2325")]
    [DataRow("draw:fit-to-size=\"shrink-to-fit\"", "Normal", "")]
    [DataRow("draw:fit-to-size=\"false\" draw:auto-grow-height=\"true\"", "Shape", "")]
    [DataRow("style:shrink-to-fit=\"true\"", "Normal", "")]
    [DataRow("style:shrink-to-fit=\"false\"", null, "")]
    public void Fitting_Maps(string properties, string? expected, string codes)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(expected, Read(run, properties).Autofit?.GetType().Name);
        Assert.AreEqual(codes, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-174")]
    public void Growing_IsForTextBoxesOnly()
    {
        using var run = new OdfReadRun();
        Assert.IsNull(Read(run, "draw:auto-grow-height=\"true\"", Rect).Autofit);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-174")]
    [DataRow("wrap", TextWrapping.Square)]
    [DataRow("no-wrap", TextWrapping.None)]
    public void Wrapping_Maps(string value, TextWrapping expected)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(expected, Read(run, "fo:wrap-option=\"" + value + "\"", Rect).Wrap);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-174")]
    [DataRow("style", "lr-tb", VerticalTextKind.Horizontal)]
    [DataRow("style", "rl-tb", VerticalTextKind.Horizontal)]
    [DataRow("style", "lr", VerticalTextKind.Horizontal)]
    [DataRow("style", "rl", VerticalTextKind.Horizontal)]
    [DataRow("style", "tb-rl", VerticalTextKind.EastAsianVertical)]
    [DataRow("style", "tb", VerticalTextKind.EastAsianVertical)]
    [DataRow("style", "tb-lr", VerticalTextKind.MongolianVertical)]
    [DataRow("loext", "tb-rl90", VerticalTextKind.Vertical)]
    [DataRow("loext", "bt-lr", VerticalTextKind.Vertical270)]
    [DataRow("style", "page", null)]
    public void WritingMode_Maps(string prefix, string value, VerticalTextKind? expected)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(expected, Read(run, prefix + ":writing-mode=\"" + value + "\"").VerticalType);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-174")]
    [DataRow("draw:textarea-horizontal-align")]
    [DataRow("draw:textarea-vertical-align")]
    [DataRow("draw:fit-to-size")]
    [DataRow("fo:wrap-option")]
    [DataRow("style:writing-mode")]
    [DataRow("fo:padding")]
    public void InvalidValues_AreReported(string attribute)
    {
        using var run = new OdfReadRun();
        _ = Read(run, attribute + "=\"-1x\"");
        Assert.AreNotEqual(0, run.Count("PS2308"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-175")]
    public void DisplayProperties_AreKeptWithTheShape()
    {
        using var run = new OdfReadRun();
        AutoShape shape = OdfFormatRun.Read(run, "draw:visible-area-left=\"1cm\" draw:visible-area-width=\"3cm\" draw:ole-draw-aspect=\"4\" draw:frame-display-border=\"false\"");
        Assert.AreEqual(1, shape.Preserved.Count(static p => p.LocalName == "graphic-properties"));
    }
}
