// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Testing.Fonts.ColorTestFont;

namespace PowerSharp.Export.Xps.Tests.Text;

/// <summary>Color glyphs in XPS files (T28.06.04, FR-XPS-074): layers and pictures, followed by transparent text.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorGlyphExportTests
{
    private const string Emoji = "\U0001F601";

    [TestMethod]
    [Requirement("FR-XPS-074")]
    public void Layers_AreFilledPathsUnderTransparentText()
    {
        XElement page = Export([("COLR", ColrV0((5, [(1, 0), (2, 1)]))), ("CPAL", Palette)], "A" + Emoji + "A").Page;

        // The order of the page: text, the layers in their order, the transparent text over them, text.
        string content = string.Join(", ", Content(page).Select(static e => e.Name.LocalName + " " + (string?)e.Attribute("Fill")));
        Assert.AreEqual("Glyphs #000000, Path #FF0000, Path #00FF00, Glyphs #00000000, Glyphs #000000", content);
        Assert.AreEqual("A" + Emoji + "A", Text(page));
    }

    [TestMethod]
    [Requirement("FR-XPS-074")]
    public void Gradients_AreBrushes()
    {
        byte[] colr = ColrV1([(5, Glyph(1, Gradient(4, [0, 0, 0, 1000, 1000, 0], 0, (0, 0), (1, 1))))]);

        XElement page = Export([("COLR", colr), ("CPAL", Palette)], Emoji).Page;

        Assert.HasCount(1, page.Descendants().Where(static e => e.Name.LocalName == "LinearGradientBrush"));
        Assert.AreEqual(Emoji, Text(page));
    }

    /// <summary>XPS has no sweep gradient: the glyph is a raster island, and its text is written once.</summary>
    [TestMethod]
    [Requirement("FR-XPS-074")]
    public void SweepGradients_ArePictures()
    {
        byte[] colr = ColrV1([(5, Glyph(1, Gradient(8, [500, 500, 0, 16384], 0, (0, 0), (1, 1))))]);

        (XElement page, Dictionary<string, byte[]> parts) = Export([("COLR", colr), ("CPAL", Palette)], "A" + Emoji + "A");

        Assert.HasCount(1, parts.Keys.Where(static name => name.Contains("/Images/", StringComparison.Ordinal)));
        Assert.HasCount(1, page.Descendants().Where(static e => e.Name.LocalName == "ImageBrush"));
        Assert.AreEqual("A" + Emoji + "A", Text(page));
    }

    [TestMethod]
    [Requirement("FR-XPS-074")]
    public void Bitmaps_ArePicturesStoredOnce()
    {
        (XElement page, Dictionary<string, byte[]> parts) = Export([("sbix", Sbix())], Emoji + "A" + Emoji);

        Assert.HasCount(1, parts.Keys.Where(static name => name.Contains("/Images/", StringComparison.Ordinal)));
        Assert.HasCount(2, page.Descendants().Where(static e => e.Name.LocalName == "ImageBrush"));
        Assert.AreEqual(Emoji + "A" + Emoji, Text(page));
    }

    /// <summary>A mark that the font does not have shares the cluster of the emoji; the text of both stays.</summary>
    [TestMethod]
    [Requirement("FR-XPS-074")]
    [Requirement("FR-XPS-075")]
    public void ColorGlyphWithAMissingMark_KeepsItsText()
    {
        XElement page = Export([("COLR", ColrV0((5, [(1, 0)]))), ("CPAL", Palette)], "A" + Emoji + "\u0301").Page;

        Assert.AreEqual("A" + Emoji + "\u0301", Text(page));
        Assert.IsFalse(page.Descendants().Any(static e => ((string?)e.Attribute("Indices"))?.Split(';').Any(static g => g.Split(',')[0].Split(')')[^1] == "0") == true));
    }

    [TestMethod]
    [Requirement("FR-XPS-074")]
    public void ColorsOff_WritesTheOutlinesAsText()
    {
        XElement page = Export([("COLR", ColrV0((5, [(1, 0)]))), ("CPAL", Palette)], "A" + Emoji, ColorGlyphMode.Never).Page;

        Assert.HasCount(1, Content(page));
        Assert.AreEqual("#000000", (string?)Content(page)[0].Attribute("Fill"));
        Assert.AreEqual("A" + Emoji, Text(page));
    }

    // The elements that draw something, without the background of the slide.
    private static XElement[] Content(XElement page)
    {
        return [.. page.Descendants().Where(static e => e.Name.LocalName is "Path" or "Glyphs" && (string?)e.Attribute("Fill") != "#FFFFFF")];
    }

    private static string Text(XElement page)
    {
        return string.Concat(page.Descendants().Select(static e => (string?)e.Attribute("UnicodeString")));
    }

    private static (XElement Page, Dictionary<string, byte[]> Parts) Export((string, byte[])[] tables, string text, ColorGlyphMode mode = ColorGlyphMode.PowerPoint)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(0), Length.FromPoints(0), Length.FromPoints(600), Length.FromPoints(200)), "text");
        shape.Format.Fill = Fill.None;
        shape.Format.Line = new LineProperties(fill: Fill.None);
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        var font = new TextFont("Color Test");
        _ = shape.TextBody.Paragraphs[0].AppendRun(text, new RunProperties
        {
            Size = Length.FromPoints(100),
            Latin = font,
            EastAsian = font,
            Symbol = font,
            Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)),
        });
        var fonts = new FontOptions { Sources = new FontSources { IncludeSystemFonts = false, MemoryFonts = [Create(tables)] } };
        using var output = new MemoryStream();
        _ = deck.SaveAsXps(output, new XpsExportOptions { Thumbnail = null, Rendering = new RenderOptions { Fonts = fonts, ColorGlyphs = mode } });
        _ = XpsTestPackage.Check(output.ToArray());
        Dictionary<string, byte[]> parts = XpsTestPackage.Read(output.ToArray());
        return (XpsTestPackage.Load(parts[XpsExported.PageName]), parts);
    }

    /// <summary>One strike of 20 pixels with a picture of 10 by 10 pixels for glyph 5.</summary>
    private static byte[] Sbix()
    {
        using var image = RasterImage.Create(10, 10, PixelFormat.Rgba32);
        for (int y = 0; y < 10; y++)
        {
            image.GetRowSpan(y).Fill(0xFF);
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        byte[] glyph = [.. U16(0, 0), .. "png "u8, .. stream.ToArray()];
        int start = 4 + (4 * (GlyphCount + 1));
        byte[] strike = U16(20, 72);
        for (int i = 0; i <= GlyphCount; i++)
        {
            strike = [.. strike, .. U32(i <= 5 ? start : start + glyph.Length)];
        }

        return [.. U16(1, 1), .. U32(1, 12), .. strike, .. glyph];
    }
}
