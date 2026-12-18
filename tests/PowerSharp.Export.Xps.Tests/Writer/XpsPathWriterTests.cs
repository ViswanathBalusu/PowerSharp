// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the <c>Path</c> element of a fill or a stroke with a solid color (T28.03.04, FR-XPS-024, FR-XPS-040, SR-XPS-013, SR-XPS-020): the attributes, their order, the color
/// text with and without alpha, and the fills and strokes that write nothing.
/// </summary>
/// <remarks>
/// The expected markup is written by hand from the grammar of ECMA-388: <c>#RRGGBB</c> or <c>#AARRGGBB</c> for a color, the abbreviated geometry of
/// <see cref="XpsGeometryWriter"/> for <c>Data</c>. The page is read back with <see cref="XDocument"/>.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsPathWriterTests
{
    private const string MsXpsNamespace = "http://schemas.microsoft.com/xps/2005/06";

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    private static Path Square()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .LineTo(new Vector2(10f, 0f))
            .LineTo(new Vector2(10f, 10f))
            .LineTo(new Vector2(0f, 10f))
            .Close()
            .ToPath();
    }

    // The elements that the action wrote into the root canvas, as "Name[a=v;b=w]".
    private static string Written(Action<FixedPageWriter> write)
    {
        using var stream = new MemoryStream();
        using (var page = FixedPageWriter.Begin(XpsVariant.MsXps, 960d, 540d, null, null, stream))
        {
            write(page);
            page.Complete();
        }

        XElement root = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray())).Root!.Elements().Single();
        return string.Concat(root.Elements().Select(static e =>
        {
            Assert.AreEqual(MsXpsNamespace, e.Name.NamespaceName);
            return e.Name.LocalName + "[" + string.Join(';', e.Attributes().Select(static a => a.Name.LocalName + "=" + a.Value)) + "]";
        }));
    }

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void FormatColor_OmitsTheAlphaWhenOpaque_AndUsesUpperCase()
    {
        Assert.AreEqual("#FF0000", XpsPathWriter.FormatColor(s_red));
        Assert.AreEqual("#0A1B2C", XpsPathWriter.FormatColor(ColorFExtensions.FromRgba8(new Rgba32(0x0A, 0x1B, 0x2C, 0xFF))));
        Assert.AreEqual("#000000", XpsPathWriter.FormatColor(new ColorF(0f, 0f, 0f, 1f)));
        Assert.AreEqual("#FFFFFF", XpsPathWriter.FormatColor(new ColorF(1f, 1f, 1f, 1f)));
    }

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void FormatColor_PutsTheAlphaFirst_WhenNotOpaque()
    {
        Assert.AreEqual("#80123456", XpsPathWriter.FormatColor(ColorFExtensions.FromRgba8(new Rgba32(0x12, 0x34, 0x56, 0x80))));
        Assert.AreEqual("#01FEDCBA", XpsPathWriter.FormatColor(ColorFExtensions.FromRgba8(new Rgba32(0xFE, 0xDC, 0xBA, 0x01))));
    }

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void FormatColor_ClampsComponentsToEightBits()
    {
        Assert.AreEqual("#FF0000", XpsPathWriter.FormatColor(new ColorF(3f, -1f, float.NaN, 1f)));
    }

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void IsVisible_IsFalseOnlyForAnAlphaOfZeroAtEightBits()
    {
        Assert.IsFalse(XpsPathWriter.IsVisible(new ColorF(1f, 0f, 0f, 0f)));
        Assert.IsFalse(XpsPathWriter.IsVisible(new ColorF(1f, 0f, 0f, 0.001f)), "An alpha of 0.001 quantizes to 0 at 8 bits: nothing would be drawn.");
        Assert.IsTrue(XpsPathWriter.IsVisible(new ColorF(1f, 0f, 0f, 0.01f)));
        Assert.IsTrue(XpsPathWriter.IsVisible(s_red));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    [Requirement("SR-XPS-013")]
    public void WriteFill_IsOnePathWithDataAndFill()
    {
        string markup = Written(page => Assert.IsTrue(XpsPathWriter.WriteFill(page, Square(), FillRule.NonZero, s_red)));

        Assert.AreEqual("Path[Data=F1 M 0,0 L 10,0 L 10,10 L 0,10 Z;Fill=#FF0000]", markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    [Requirement("SR-XPS-013")]
    public void WriteFill_CarriesTheFillRuleOfTheCommand()
    {
        string markup = Written(page => XpsPathWriter.WriteFill(page, Square(), FillRule.EvenOdd, ColorFExtensions.FromRgba8(new Rgba32(0, 0x80, 0, 0x40))));

        Assert.AreEqual("Path[Data=F0 M 0,0 L 10,0 L 10,10 L 0,10 Z;Fill=#40008000]", markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void WriteFill_WritesNothing_ForAnEmptyPathOrATransparentColor()
    {
        string markup = Written(page =>
        {
            Assert.IsFalse(XpsPathWriter.WriteFill(page, Path.Empty, FillRule.NonZero, s_red));
            Assert.IsFalse(XpsPathWriter.WriteFill(page, Square(), FillRule.NonZero, new ColorF(1f, 0f, 0f, 0f)));
            Assert.IsFalse(XpsPathWriter.WriteStroke(page, Path.Empty, new StrokeStyle(1f), s_red));
            Assert.IsFalse(XpsPathWriter.WriteStroke(page, Square(), new StrokeStyle(1f), new ColorF(1f, 0f, 0f, 0f)));
        });

        Assert.AreEqual(string.Empty, markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    [Requirement("SR-XPS-013")]
    [Requirement("SR-XPS-020")]
    public void WriteStroke_IsOnePathWithStrokeAndNoFill()
    {
        var style = new StrokeStyle(2f, StrokeCap.Square, StrokeJoin.Round, 3f, [6f, 2f], 3f, capsOnDashes: false);

        string markup = Written(page => Assert.IsTrue(XpsPathWriter.WriteStroke(page, Square(), style, ColorFExtensions.FromRgba8(new Rgba32(0, 0, 0xFF, 0x80)))));

        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 10,0 L 10,10 L 0,10 Z;Stroke=#800000FF;StrokeDashArray=3 1;StrokeDashCap=Flat;StrokeDashOffset=1.5;StrokeEndLineCap=Square;StrokeStartLineCap=Square;StrokeLineJoin=Round;StrokeMiterLimit=3;StrokeThickness=2]",
            markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-027")]
    public void WriteStroke_OfAHairline_IsThreeQuartersOfAPoint()
    {
        string markup = Written(page => XpsPathWriter.WriteStroke(page, Square(), StrokeStyle.Hairline, s_red));

        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 10,0 L 10,10 L 0,10 Z;Stroke=#FF0000;StrokeEndLineCap=Flat;StrokeStartLineCap=Flat;StrokeLineJoin=Miter;StrokeMiterLimit=10;StrokeThickness=0.75]",
            markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void WriteStroke_LeavesThePageAsItWas_WhenAValueCannotBeWritten()
    {
        string markup = Written(page => _ = Assert.ThrowsExactly<ArgumentException>(() => XpsPathWriter.WriteStroke(page, Square(), new StrokeStyle(2e9f), s_red)));

        Assert.AreEqual(string.Empty, markup, "The width is checked before the element starts, so no half-written Path is left.");
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void WriteRectangle_FillsThePageRectangle()
    {
        string markup = Written(page => Assert.IsTrue(XpsPathWriter.WriteRectangle(page, 960f, 540f, ColorFExtensions.FromRgba8(new Rgba32(0xFF, 0xFF, 0xFF, 0xFF)))));

        Assert.AreEqual("Path[Data=F1 M 0,0 L 960,0 L 960,540 L 0,540 Z;Fill=#FFFFFF]", markup);
        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 12.5,0 L 12.5,7.25 L 0,7.25 Z;Fill=#80102030]",
            Written(page => XpsPathWriter.WriteRectangle(page, 12.5f, 7.25f, ColorFExtensions.FromRgba8(new Rgba32(0x10, 0x20, 0x30, 0x80)))));
        Assert.AreEqual(string.Empty, Written(page => Assert.IsFalse(XpsPathWriter.WriteRectangle(page, 960f, 540f, new ColorF(1f, 1f, 1f, 0f)))));
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        using var stream = new MemoryStream();
        using var page = FixedPageWriter.Begin(XpsVariant.MsXps, 10d, 10d, null, null, stream);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteFill(null!, Square(), FillRule.NonZero, s_red));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteFill(page, null!, FillRule.NonZero, s_red));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteStroke(page, Square(), null!, s_red));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteRectangle(null!, 1f, 1f, s_red));
    }
}
