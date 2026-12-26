// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of pictures of pages with their text over it (T31.20.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-276")]
[Requirement("RR-IMP-013")]
public sealed class PictureWithTextTests
{
    // Every glyph is half an em wide.
    private static readonly string s_font = "<< /Type /Font /Subtype /TrueType /BaseFont /Unknown /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 126 /Widths ["
        + string.Join(' ', Enumerable.Repeat("500", 95)) + "] /FontDescriptor << /Type /FontDescriptor /FontName /Unknown /Flags 32 /Ascent 800 /Descent -200 >> >>";

    // Red to the left, and large text on the white right half.
    private const string Content = "1 0 0 rg 0 0 100 100 re f 0 g BT /F 60 Tf 110 30 Td (HH) Tj ET";

    private static PdfImportOptions Options(PdfTextLayer layer)
    {
        return new PdfImportOptions { Mode = PdfImportMode.PictureWithText, TextLayer = layer, Rasterizer = ListRun.CreateRasterizer, Fonts = TestFonts.Options };
    }

    private static byte[] Page(string content, string resources = "", params (string Text, byte[]? Data)[] objects)
    {
        return PdfPagesFile.Create(string.Empty, [(content, $"/Resources << /Font << /F {s_font} >> {resources} >>")], objects);
    }

    internal static bool IsTransparent(Run run)
    {
        return ((Formatting.SolidFill)run.Properties.Fill!).Color.Transforms.Any(static transform => transform is { Kind: ColorTransformKind.Alpha, Value: 0 });
    }

    // The parts of the right half of the picture that are dark, and the color to the left.
    private static (bool HasText, string Left) Look(Presentation presentation, Slide slide)
    {
        var frame = (PictureFrame)slide.Shapes.Shapes[0];
        byte[] file = presentation.Images.Single(image => image.Reference.Equals(frame.Image)).ReadAllBytes().ToArray();
        using var picture = RasterImage.Decode(file);
        int samples = picture.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        bool hasText = false;
        for (int y = 0; y < picture.Height; y++)
        {
            ReadOnlySpan<byte> row = picture.GetRowSpan(y);
            for (int x = (picture.Width / 2) + 5; x < picture.Width; x++)
            {
                hasText |= row[x * samples] < 100;
            }
        }

        return (hasText, Convert.ToHexString(picture.GetRowSpan(picture.Height / 2).Slice(5 * samples, 3)));
    }

    [TestMethod]
    [DataRow(PdfTextLayer.Transparent, true, true)]
    [DataRow(PdfTextLayer.Visible, false, false)]
    public void TheText_IsInThePictureOrInTheTextBoxes(PdfTextLayer layer, bool isInPicture, bool isTransparent)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, Page(Content), Options(layer));
        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual(("pictureWithText", 0, 1, 1), (unit.ModeUsed, unit.Shapes, unit.TextBoxes, unit.Pictures));
        Assert.AreEqual((isInPicture, "FF0000"), Look(presentation, result.Slides[0]));

        // The text can be found and has its size.
        TextBody body = ((AutoShape)result.Slides[0].Shapes.Shapes[1]).TextBody!;
        Assert.AreEqual("HH", body.GetPlainText());
        Run run = body.Paragraphs[0].Runs.OfType<Run>().Single();
        Assert.AreEqual(60, run.Properties.Size!.Value.ToPoints(), 0.01);
        Assert.AreEqual(isTransparent, IsTransparent(run));
    }

    [TestMethod]
    public void TheVisibleLayer_KeepsWhatIsNoText()
    {
        // A form with a rectangle and text, blended with half of its opacity.
        byte[] pdf = Page(
            "/G gs /X Do", "/ExtGState << /G << /ca .5 /CA .5 >> >> /XObject << /X 3 0 R >>",
            ($"<< /Subtype /Form /BBox [0 0 200 100] /Group << /S /Transparency >> /Resources << /Font << /F {s_font} >> >> >>", System.Text.Encoding.ASCII.GetBytes(Content)));
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, pdf, Options(PdfTextLayer.Visible));
        (bool hasText, string left) = Look(presentation, result.Slides[0]);
        Assert.IsFalse(hasText);
        Assert.MatchesRegex("^FF(7F|80)(7F|80)$", left);
        Assert.AreEqual(1, result.Report.Units[0].TextBoxes);
    }

    [TestMethod]
    public void InvisibleText_StaysInvisibleInTheVisibleLayer()
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, Page("0 0 9 9 re f BT /F 10 Tf 3 Tr 20 20 Td (Scan) Tj ET"), Options(PdfTextLayer.Visible));
        Run run = ((AutoShape)result.Slides[0].Shapes.Shapes[1]).TextBody!.Paragraphs[0].Runs.OfType<Run>().Single();
        Assert.IsTrue(IsTransparent(run));
    }

    [TestMethod]
    public void AnUndefinedLayer_IsRejected()
    {
        using var presentation = Presentation.Create();
        PdfImportOptions options = Options((PdfTextLayer)9);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfImporter.ImportPages(presentation, Page(Content), options));
    }
}
