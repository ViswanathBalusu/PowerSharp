// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Export;

/// <summary>A shape that a perspective camera sees, in every export that draws scenes (T24.06.09).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-185")]
public sealed partial class PerspectiveExportTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(".pdf")]
    [DataRow(".svg")]
    [DataRow(".xps")]
    [DataRow(".png")]
    [DataRow(".html")]
    [DataRow(".emf")]
    [DataRow(".xaml")]
    public void EveryRun_WritesTheSameBytes(string extension)
    {
        byte[] first = Convert(extension);

        CollectionAssert.AreEqual(first, Convert(extension));
    }

    [TestMethod]
    [DataRow(".svg")]
    [DataRow(".html")]
    public void Markup_HoldsTheWarpedPicture(string extension)
    {
        string markup = Encoding.UTF8.GetString(Convert(extension));

        AssertWarped(System.Convert.FromBase64String(EmbeddedPng().Match(markup).Groups[1].Value));
    }

    [TestMethod]
    public void Xps_HoldsTheWarpedPicture()
    {
        using var package = new ZipArchive(new MemoryStream(Convert(".xps")));

        AssertWarped(Read(package.Entries.Single(IsPagePicture)));
    }

    /// <summary>The picture of the PDF has the pixels of that of the XPS file: 300 for each inch.</summary>
    [TestMethod]
    public void Pdf_HoldsTheWarpedPicture()
    {
        using var package = new ZipArchive(new MemoryStream(Convert(".xps")));
        using var expected = RasterImage.Decode(new MemoryStream(Read(package.Entries.Single(IsPagePicture))));

        string pdf = Encoding.Latin1.GetString(Convert(".pdf"));

        Assert.Contains("/Subtype/Image", pdf.Replace(" ", string.Empty, StringComparison.Ordinal));
        Assert.Contains($"/Width {expected.Width}", pdf);
        Assert.Contains($"/Height {expected.Height}", pdf);
    }

    [TestMethod]
    public void Png_ShowsTheWarpedShape()
    {
        AssertWarped(Convert(".png"));
    }

    /// <summary>The far side is above and shorter; the nearest parallel view has two sides of one length.</summary>
    private static void AssertWarped(byte[] file)
    {
        using var picture = RasterImage.Decode(new MemoryStream(file));
        var widths = new List<int>();
        for (int row = 0; row < picture.Height; row++)
        {
            int width = 0;
            ReadOnlySpan<byte> pixels = picture.GetRowSpan(row);
            int size = pixels.Length / picture.Width;
            for (int at = 0; at + 2 < pixels.Length; at += size)
            {
                // The red of the shape, on white or on nothing.
                width += pixels[at] > 150 && pixels[at + 1] < 80 && pixels[at + 2] < 80 && (size < 4 || pixels[at + 3] > 128) ? 1 : 0;
            }

            if (width > 0)
            {
                widths.Add(width);
            }
        }

        Assert.IsGreaterThan(20, widths.Count);
        int upper = widths[widths.Count / 10];
        int lower = widths[^(widths.Count / 10)];
        Assert.IsLessThan(lower * 0.95, upper, $"{upper} above, {lower} below");
    }

    // Not the thumbnail of the package.
    private static bool IsPagePicture(ZipArchiveEntry entry)
    {
        return entry.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && !entry.FullName.Contains("thumbnail", StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream source = entry.Open();
        using var copy = new MemoryStream();
        source.CopyTo(copy);
        return copy.ToArray();
    }

    private byte[] Convert(string extension)
    {
        using var presentation = Presentation.Create();

        // The files hold the dates of the deck.
        presentation.Properties.Core.Created = presentation.Properties.Core.Modified = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(100), Length.FromPoints(100), Length.FromPoints(240), Length.FromPoints(120)));
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 40, 40));
        shape.Format.Line = new LineProperties(fill: Fill.None);
        shape.Format.Scene3D = new Scene3D(new Camera3D(PresetCamera.PerspectiveRelaxed, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
        string folder = Directory.CreateDirectory(Path.Combine(TestContext.TestRunDirectory ?? Path.GetTempPath(), "perspective", Guid.NewGuid().ToString("N"))).FullName;

        ConversionResult result = Converter.Convert(presentation, Path.Combine(folder, "deck" + extension));

        return File.ReadAllBytes(result.Outputs[0]);
    }

    [GeneratedRegex("data:image/png;base64,([A-Za-z0-9+/=]+)")]
    private static partial Regex EmbeddedPng();
}
