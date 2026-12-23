// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Text as freeforms, compared with the page drawn from its display list, as the picture mode draws it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-321")]
public sealed class OutlineTextTests
{
    private static readonly TextConversionOptions s_outlines = new() { TextMode = PdfTextMode.Outlines };

    [TestMethod]
    public void EachLine_IsOneFreeformWithItsText()
    {
        using TextPage page = new TextPage { HasFonts = true }.Lines(50, 100, 20, 24, "First line", "and a second");
        using Presentation presentation = page.Convert(s_outlines);

        Shape[] shapes = [.. presentation.Slides[0].Shapes.Shapes];

        Assert.AreEqual("First line|and a second", string.Join('|', shapes.Select(static shape => shape.AltText)));
        Assert.IsTrue(shapes.All(static shape => shape.Name == "Freeform " + shape.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        var xml = XDocument.Parse(TextPage.SlideXml(presentation));
        Assert.AreEqual(2, xml.Descendants(a + "custGeom").Count());
        Assert.IsFalse(xml.Descendants(a + "t").Any());
    }

    [TestMethod]
    public void ALineOfTwoColors_IsAFreeformForEach()
    {
        using TextPage page = new TextPage { HasFonts = true }.Text(50, 100, 20, "red ").Raw("1 0 0 rg").Text(85, 100, 20, "and");

        Assert.AreEqual("red|and", string.Join('|', page.Plan(s_outlines).Items.Select(static item => item.Text)));
    }

    [TestMethod]
    [DataRow(0.0, "0 g 0 Tr")]
    [DataRow(25.0, "0 0.5 0 rg 0 Tr")]
    [DataRow(0.0, "0 g 1 0 0 RG 1.5 w 2 Tr")]
    public void Outlines_CoverWhatThePageShows(double angle, string state)
    {
        using TextPage page = new TextPage { HasFonts = true }.Raw(state).Text(100, 200, 60, "Rosé & Bg8", angle: angle).Text(150, 100, 24, "Quick brown fox");
        using Presentation presentation = page.Convert(s_outlines);
        using var blobs = new BlobStore();
        var size = new SizeF(960, 540);
        DisplayList picture = new DisplayListAdapter(new ImageStore(page.Document.Document, page.Interpreter.Spaces, blobs), page.Guard).Convert(
            page.Marks, TextPage.ToSlide, size, 72, new ColorF(1, 1, 1, 1));

        byte[] expected = Draw(picture);
        byte[] actual = Draw(presentation.Slides[0].BuildDisplayList());

        double ink = expected.Sum(static value => 255 - value);
        double difference = expected.Zip(actual).Sum(static pair => Math.Abs(pair.First - pair.Second));
        Assert.IsGreaterThan(100_000, ink);
        // Glyphs at an angle are drawn at rounded parts of a pixel, freeforms at their exact place; upright text differs only in how the curves of its lines are flattened.
        Assert.IsLessThan(angle == 0 ? 0.002 : 0.03, difference / ink);
    }

    [TestMethod]
    [Requirement("FR-IMP-202")]
    public void Hybrid_KeepsTextWhoseFontKeepsItsWidths()
    {
        // Every glyph is half an em wide, which no font for this name has.
        using TextPage page = new TextPage { HasFonts = true }.Text(50, 100, 20, "Wide mix");

        Assert.IsTrue(page.Plan(new TextConversionOptions { TextMode = PdfTextMode.Hybrid }).Items.Single() is { Text: "Wide mix" });
        using Presentation outlined = page.Convert(new TextConversionOptions { TextMode = PdfTextMode.Hybrid });
        Assert.StartsWith("Freeform", outlined.Slides[0].Shapes.Shapes.Single().Name);

        // These two letters are half an em wide in the font of the tests too.
        using TextPage alike = new TextPage { HasFonts = true }.Text(50, 100, 20, "vyvy");
        using Presentation editable = alike.Convert(new TextConversionOptions { TextMode = PdfTextMode.Hybrid });
        Assert.StartsWith("TextBox", editable.Slides[0].Shapes.Shapes.Single().Name);
    }

    [TestMethod]
    [Requirement("FR-IMP-202")]
    public void WithoutAnyFont_HybridTextStaysEditable()
    {
        // Neither the file nor the machine has outlines, and the text must not be lost.
        using TextPage page = new TextPage().Text(50, 100, 20, "text");
        using Presentation presentation = page.Convert(new TextConversionOptions { TextMode = PdfTextMode.Hybrid });

        Assert.StartsWith("TextBox", presentation.Slides[0].Shapes.Shapes.Single().Name);
        Assert.IsEmpty(page.Plan(s_outlines).Items);
        Assert.IsTrue(page.Guard.Aggregator!.Counts.ContainsKey("PS3120"));
    }

    // The colors over white, without alpha.
    private static byte[] Draw(DisplayList list)
    {
        using RasterIsland island = new ManagedRasterBackend().Render(IslandRequest.ForPage(list, new RectangleF(0, 0, 960, 540), 72), CancellationToken.None);
        List<byte> values = [];
        for (int y = 0; y < island.PixelSize.Height; y++)
        {
            ReadOnlySpan<byte> row = island.Image.Pixels.Slice(y * island.Image.Stride, 4 * island.PixelSize.Width);
            for (int x = 0; x < row.Length; x += 4)
            {
                int paper = 255 - row[x + 3];
                values.Add((byte)(row[x] + paper));
                values.Add((byte)(row[x + 1] + paper));
                values.Add((byte)(row[x + 2] + paper));
            }
        }

        return [.. values];
    }
}
