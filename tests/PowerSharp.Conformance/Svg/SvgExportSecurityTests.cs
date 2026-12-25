// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Svg.Tests.Security;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Svg;

/// <summary>
/// No exported document holds active content (spec 29 section 8, TR-SVG-005): the scanner of the SVG tests reads whole exports of the corpus, of a picture that is full of script, and of
/// damaged variants of that picture.
/// </summary>
[TestClass]
public sealed class SvgExportSecurityTests
{
    private const string Hostile = "\"><script>alert(1)</script><a href=\"javascript:alert(2)\" onload=\"x()\">";

    private const string Picture =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"200\" height=\"100\" viewBox=\"0 0 200 100\" onload=\"alert(1)\">"
        + "<script>alert(2)</script><style>rect { fill: url(javascript:alert(3)) }</style>"
        + "<rect width=\"200\" height=\"100\" fill=\"#00ff00\" onclick=\"alert(4)\" style=\"stroke: expression(alert(5))\"/>"
        + "<a xlink:href=\"javascript:alert(6)\"><text x=\"10\" y=\"50\" font-family=\"Arial\" font-size=\"12\">&lt;script&gt;alert(7)&lt;/script&gt;</text></a>"
        + "<foreignObject width=\"10\" height=\"10\"><iframe xmlns=\"http://www.w3.org/1999/xhtml\" src=\"javascript:alert(8)\"/></foreignObject>"
        + "<image width=\"10\" height=\"10\" xlink:href=\"data:image/svg+xml,%3Csvg onload='alert(9)'/%3E\"/>"
        + "<set attributeName=\"href\" to=\"javascript:alert(10)\"/></svg>";

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void ExportsOfTheCorpus_HoldNoActiveContent()
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(static f => f.Format == "pptx" && f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        var findings = new List<string>();
        int scanned = 0;
        foreach (CorpusFile file in files)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            Presentation presentation;
            try
            {
                presentation = Presentation.Load(file.CachePath);
            }
            catch (PowerSharpException)
            {
                // What cannot be loaded has no export; the loading tests cover it.
                continue;
            }

            using (presentation)
            {
                int number = 0;
                foreach (Slide slide in presentation.Slides)
                {
                    number++;
                    findings.AddRange(SvgActiveContentScanner.Scan(slide.ToSvgString(), allowEvents: false).Select(f => FormattableString.Invariant($"{file.Id} slide {number}: {f}")));
                    scanned++;
                }
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{files.Length} files, {scanned} documents scanned."));
        Assert.IsEmpty(findings, string.Join(Environment.NewLine, findings.Take(20)));
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    public void ExportsOfAScriptedPicture_HoldNoActiveContent()
    {
        foreach (bool cropped in new[] { false, true })
        {
            foreach (SvgProfile profile in Enum.GetValues<SvgProfile>())
            {
                string svg = Export(Encoding.UTF8.GetBytes(Picture), cropped, SvgExportOptions.Default with { Profile = profile });

                Assert.IsEmpty(SvgActiveContentScanner.Scan(svg, allowEvents: false), svg);
                Assert.Contains("<", svg);
            }
        }
    }

    // A fixed seed, so that a failure repeats. There is no fuzz target of the SVG export.
    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void ExportsOfDamagedScriptedPictures_HoldNoActiveContent()
    {
        var random = new Random(29);
        byte[] source = Encoding.UTF8.GetBytes(Picture);
        string[] pieces = ["<script>", "</a>", "\"", "'", "<", ">", "&", "&#60;", "]]>", "<![CDATA[", " onload=\"a\"", "javascript:", "<!--", "-->"];
        for (int run = 0; run < 200; run++)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            var bytes = new List<byte>(source);
            for (int change = random.Next(1, 4); change > 0; change--)
            {
                int at = random.Next(bytes.Count);
                switch (random.Next(3))
                {
                    case 0:
                        bytes.InsertRange(at, Encoding.UTF8.GetBytes(pieces[random.Next(pieces.Length)]));
                        break;
                    case 1:
                        bytes[at] = (byte)random.Next(256);
                        break;
                    default:
                        bytes.RemoveRange(at, Math.Min(random.Next(1, 20), bytes.Count - at));
                        break;
                }
            }

            string svg;
            try
            {
                svg = Export([.. bytes], run % 2 == 0, SvgExportOptions.Default);
            }
            catch (PowerSharpException)
            {
                // A picture that is refused is not in any document.
                continue;
            }

            Assert.IsEmpty(SvgActiveContentScanner.Scan(svg, allowEvents: false), FormattableString.Invariant($"Run {run}: {svg}"));
        }
    }

    // A slide with one shape that is filled with the picture and that is named and described with script.
    private static string Export(byte[] picture, bool cropped, SvgExportOptions options)
    {
        using var presentation = Presentation.Create();
        ImageReference raster = presentation.Images.Add(Png()).Reference;
        ImageReference vector = presentation.Images.Add(picture).Reference;
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        foreach (Shape placeholder in slide.Shapes.Shapes.ToArray())
        {
            _ = slide.Shapes.Shapes.Remove(placeholder);
        }

        var frame = new Rect2D(Length.FromPoints(72), Length.FromPoints(72), Length.FromPoints(240), Length.FromPoints(160));
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, frame);
        box.Name = Hostile;
        box.AltText = Hostile;
        box.ClickAction = Hyperlink.ToUrl("javascript:alert(11)", allowUnsafeScheme: true);
        RelativeRect? crop = cropped ? new RelativeRect(new Ratio(0), new Ratio(0), new Ratio(50_000), new Ratio(0)) : null;
        box.Format.Fill = new PictureFill(new Blip(raster, svgImage: vector), crop, new StretchMode(null));
        return slide.ToSvgString(options with { Rendering = options.Rendering with { AllowScriptLinks = true } });
    }

    private static byte[] Png()
    {
        using var image = RasterImage.Create(2, 2, PixelFormat.Rgba32);
        for (int y = 0; y < 2; y++)
        {
            image.GetRowSpan(y).Clear();
        }

        using var file = new MemoryStream();
        image.Encode(file, new PngEncoderOptions());
        return file.ToArray();
    }
}
