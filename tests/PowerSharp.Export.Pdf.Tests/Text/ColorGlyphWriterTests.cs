// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Testing.Fonts.ColorTestFont;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>Color glyphs in PDF files (T27.10.05, FR-PDF-202).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorGlyphWriterTests
{
    private const string Emoji = "\U0001F601";

    /// <summary>The layers are filled paths in the colors of the palette; an invisible text of the font makes them searchable.</summary>
    [TestMethod]
    [Requirement("FR-PDF-202")]
    public void Layers_AreFilledPaths()
    {
        byte[] colr = ColrV0((5, [(1, 0), (2, 1)]));

        (byte[] file, PdfExportResult result) = Export([("COLR", colr), ("CPAL", Palette)]);

        string content = string.Join('\n', ExportedPdf.ContentStreams(file));
        Assert.Contains("1 0 0 rg", content);
        Assert.Contains("0 1 0 rg", content);
        Assert.Contains("3 Tr", content);
        Assert.AreEqual("A" + Emoji + "A", ReadText(file));
        Assert.IsEmpty(result.Summary.Diagnostics.Where(static item => item.Arguments.Any(static argument => argument.Value == "ColorGlyphs")));
    }

    [TestMethod]
    [Requirement("FR-PDF-202")]
    public void Gradients_AreShadings()
    {
        byte[] colr = ColrV1([(5, Glyph(1, Gradient(4, [0, 0, 0, 1000, 1000, 0], 0, (0, 0), (1, 1))))]);

        (byte[] file, _) = Export([("COLR", colr), ("CPAL", Palette)]);

        Assert.Contains("/ShadingType 2", TestDeck.ExportedPdfText(file));
        Assert.AreEqual("A" + Emoji + "A", ReadText(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-202")]
    public void Bitmaps_AreImages()
    {
        (byte[] file, _) = Export([("sbix", Sbix())]);

        (Dictionary<string, object?> image, _) = PdfTextExtractor.Images(file).Single();
        Assert.AreEqual(10d, image["Width"]);
        Assert.AreEqual("A" + Emoji + "A", ReadText(file));
    }

    /// <summary>Without the option the text operators show the one-color outlines, and nothing is drawn as a path.</summary>
    [TestMethod]
    [Requirement("FR-PDF-202")]
    public void OptionOff_ShowsTheOutlinesAsText()
    {
        byte[] colr = ColrV0((5, [(1, 0), (2, 1)]));

        (byte[] file, _) = Export([("COLR", colr), ("CPAL", Palette)], isColored: false);

        string content = string.Join('\n', ExportedPdf.ContentStreams(file));
        Assert.DoesNotContain("1 0 0 rg", content);
        Assert.DoesNotContain("3 Tr", content);
        Assert.AreEqual("A" + Emoji + "A", ReadText(file));
    }

    private static string ReadText(byte[] file)
    {
        return PdfTextExtractor.Extract(file).Single().Text.ReplaceLineEndings(string.Empty);
    }

    private static (byte[] File, PdfExportResult Result) Export((string, byte[])[] tables, bool isColored = true)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(0, 0, 600, 200), "text");
        shape.Format.Fill = Fill.None;
        shape.Format.Line = new LineProperties(fill: Fill.None);
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        var font = new TextFont("Color Test");
        _ = shape.TextBody.Paragraphs[0].AppendRun("A" + Emoji + "A", new RunProperties
        {
            Size = Length.FromPoints(100),
            Latin = font,
            EastAsian = font,
            Symbol = font,
            Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)),
        });
        var fonts = new FontOptions { Sources = new FontSources { IncludeSystemFonts = false, MemoryFonts = [Create(tables)] } };
        return TestDeck.Export(deck, TestDeck.Plain with
        {
            Rendering = new RenderOptions { Fonts = fonts },
            Fonts = new PdfFontOptions { ColorGlyphs = isColored },
        });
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
