// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg.Writer;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of solid paints (T29.03.03, FR-SVG-024, SR-SVG-004): <c>#rrggbb</c> in lower case from the 8-bit channels, and <c>fill-opacity</c> or <c>stroke-opacity</c> when the alpha is
/// below 1. The channel values are worked out as <c>round(255 × c)</c> for components that are not ties.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgPaintWriterTests
{
    private static string Write(Action<SvgPageBuffer> write)
    {
        var buffer = new SvgPageBuffer();
        _ = buffer.StartElement("rect");
        write(buffer);
        _ = buffer.EndElement();
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            buffer.ReplayTo(writer);
            writer.Finish();
        }

        const string Start = "<rect ";
        const string End = " />";
        string markup = text.ToString();
        if (markup == "<rect />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Start, markup);
        Assert.EndsWith(End, markup);
        return markup[Start.Length..^End.Length];
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    [DataRow(0f, 0f, 0f, "#000000")]
    [DataRow(1f, 1f, 1f, "#ffffff")]
    [DataRow(1f, 0f, 0f, "#ff0000")]
    [DataRow(0.2f, 0.4f, 0.6f, "#336699")]
    [DataRow(0.0196078431f, 0.9686274509f, 0.6745098039f, "#05f7ac")]
    public void Colors_AreLowerCaseHexOfTheEightBitChannels(float r, float g, float b, string expected)
    {
        Assert.AreEqual(expected, SvgPaintWriter.FormatColor(new ColorF(r, g, b, 1f)));
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    public void Colors_OutsideZeroToOne_AreClamped()
    {
        Assert.AreEqual("#ff0000", SvgPaintWriter.FormatColor(new ColorF(3f, -2f, 0f, 1f)));
        Assert.AreEqual("#336699", SvgPaintWriter.FormatColor(new Rgba32(0x33, 0x66, 0x99, 0x10)), "The alpha of a color is not part of the hex digits.");
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    [DataRow(1f, "1")]
    [DataRow(0.5f, "0.5")]
    [DataRow(0.25f, "0.25")]
    [DataRow(0.1234f, "0.123")]
    [DataRow(0.9996f, "1")]
    [DataRow(0.0004f, "0")]
    [DataRow(0f, "0")]
    [DataRow(-0.5f, "0")]
    [DataRow(2f, "1")]
    [DataRow(float.NaN, "0")]
    public void Opacity_IsTheAlphaClampedWithThreeDigits(float alpha, string expected)
    {
        Assert.AreEqual(expected, SvgPaintWriter.FormatOpacity(new ColorF(0f, 0f, 0f, alpha)));
        Assert.AreEqual(expected != "0", SvgPaintWriter.IsVisible(new ColorF(0f, 0f, 0f, alpha)));
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    [Requirement("SR-SVG-004")]
    public void AnOpaqueFill_HasNoOpacityAttribute()
    {
        Assert.AreEqual("fill=\"#336699\"", Write(static b => SvgPaintWriter.WriteFill(b, new ColorF(0.2f, 0.4f, 0.6f, 1f))));
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    [Requirement("SR-SVG-004")]
    public void AFillBelowFullAlpha_HasFillOpacity()
    {
        Assert.AreEqual("fill=\"#336699\" fill-opacity=\"0.5\"", Write(static b => SvgPaintWriter.WriteFill(b, new ColorF(0.2f, 0.4f, 0.6f, 0.5f))));
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    [Requirement("SR-SVG-010")]
    public void AStroke_HasStrokeAndStrokeOpacity()
    {
        Assert.AreEqual("stroke=\"#ff0000\"", Write(static b => SvgPaintWriter.WriteStroke(b, new ColorF(1f, 0f, 0f, 1f))));
        Assert.AreEqual("stroke=\"#ff0000\" stroke-opacity=\"0.75\"", Write(static b => SvgPaintWriter.WriteStroke(b, new ColorF(1f, 0f, 0f, 0.75f))));
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    public void AnAlphaThatRoundsToOpaque_WritesNoOpacity()
    {
        Assert.AreEqual("fill=\"#000000\"", Write(static b => SvgPaintWriter.WriteFill(b, new ColorF(0f, 0f, 0f, 0.9996f))));
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    public void Writers_RefuseANullBuffer()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPaintWriter.WriteFill(null!, default));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPaintWriter.WriteStroke(null!, default));
    }
}
