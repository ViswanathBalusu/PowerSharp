// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// Step <c>parallel</c> (T35.08.02, NFR-NFR-124): what runs on several threads elsewhere gives the bytes of every other runtime where there is only one thread, as in a browser. The deck has no
/// text, because a browser has no fonts, and nothing is compressed.
/// </summary>
internal static class ParallelStep
{
    private const int Degree = 4;
    private const int Slides = 6;
    private const string Expected = "0CEBA2F3639AB41501C7490FAB659DB7AC235EC5F6A368A79B86A40186C2BDBA";

    internal static SmokeStep Create()
    {
        return new SmokeStep("parallel", static _ =>
        {
            string actual = Hash();
            SmokeFailureException.ThrowUnless(actual == Expected, $"The hash of the pages is {actual}, expected {Expected}.");
        });
    }

    private static string Hash()
    {
        using var deck = Presentation.Create();
        for (int i = 0; i < Slides; i++)
        {
            Slide slide = deck.Slides.Add(deck.Layouts[^1]);
            for (int j = 0; j <= i; j++)
            {
                _ = slide.Shapes.Shapes.AddAutoShape(
                    (PresetShape)(((i * 7) + j) % 20),
                    new Rect2D(Length.FromPoints(40 + (90 * j)), Length.FromPoints(60 + (40 * i)), Length.FromPoints(80), Length.FromPoints(60)));
            }
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var render = new RenderOptions { MaxDegreeOfParallelism = Degree };
        using (var pages = new MemoryStream())
        {
            deck.SaveAsTiff(pages, new TiffOptions { Compression = TiffOutputCompression.None, Raster = new RasterOptions { Format = RasterFormat.Tiff, Dpi = 48f }, Render = render });
            hash.AppendData(pages.ToArray());
        }

        using (var pdf = new MemoryStream())
        {
            // Without the version of the library and the date of the presentation, which are not the same tomorrow.
            var date = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var metadata = new PdfMetadataOptions { Creator = "smoke", Producer = "smoke", Created = date, Modified = date, DocumentId = Guid.Empty };
            _ = deck.SaveAsPdf(pdf, new PdfExportOptions { Rendering = render, Metadata = metadata, Compression = new PdfCompressionOptions { ContentStreams = PdfStreamCompression.None, ObjectStreams = false } });
            hash.AppendData(pdf.ToArray());
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
