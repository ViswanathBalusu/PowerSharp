// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guides/imaging.md</c> (T14.30.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImagingGuideSnippets
{
    [TestMethod]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere()
    {
        GuideDocument.AssertCompiled("imaging.md", "ImagingGuideSnippets.cs");
        GuideDocument.AssertLinks("imaging.md");
    }

    [TestMethod]
    public void TheProgramOfTheGuide_Runs()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-guide-");
        try
        {
            using var source = RasterImage.Create(64, 48, PixelFormat.Rgb24);
            using var stream = new MemoryStream();
            source.Encode(stream, new PngEncoderOptions());
            string photoPath = Path.Combine(directory.FullName, "photo.png");
            string metafilePath = Path.Combine(directory.FullName, "drawing.emf");
            File.WriteAllBytes(photoPath, stream.ToArray());
            File.WriteAllBytes(metafilePath, Metafile());

            Run(photoPath, metafilePath);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // An enhanced metafile with one rectangle, written by the record layouts of [MS-EMF] section 2.3.
    private static byte[] Metafile()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        int[] header = [1, 88, 0, 0, 99, 99, 0, 0, 2540, 2540, 0x464D4520, 0x10000, 88 + 24 + 20, 3, 1, 0, 0, 0, 1000, 1000, 254, 254];
        int[] rectangle = [43, 24, 10, 10, 90, 90];
        int[] end = [14, 20, 0, 16, 20];
        foreach (int[] record in new[] { header, rectangle, end })
        {
            foreach (int value in record)
            {
                writer.Write(value);
            }
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static void Run(string photoPath, string metafilePath)
    {
        // Decoding and encoding.
        byte[] data = File.ReadAllBytes(photoPath);
        ImageFormat format = ImageSniffer.DetectFormat(data);
        using var image = RasterImage.Decode(data);
        using var jpeg = new MemoryStream();
        image.Encode(jpeg, new JpegEncoderOptions(Quality: 85, Background: null));

        // Limits and diagnostics.
        var sink = new CollectingDiagnosticsSink();
        var options = new DecodeOptions { Limits = ImageLimits.Default with { MaxPixels = 1_000, Action = LimitAction.Fail }, Diagnostics = sink };
        bool tooLarge = false;
        try
        {
            using var rejected = RasterImage.Decode(data, options);
        }
        catch (ResourceLimitExceededException)
        {
            tooLarge = true;
        }

        // ICC profiles.
        IccProfile profile = image.Profile ?? IccProfile.Srgb;
        var toSrgb = IccTransform.ToSrgb(profile);
        byte[] pixel = [200, 100, 50, 255];
        byte[] converted = new byte[4];
        toSrgb.ConvertPixels(pixel, PixelFormat.Rgba32, converted, PixelFormat.Rgba32, pixelCount: 1);

        // CCITT fax data, with the parameters of the PDF filter.
        byte[] fax = [0xC0, 0x04, 0x00, 0x40];
        Bitonal page = CcittFax.Decode(fax, new CcittFaxParameters(K: -1, Columns: 8, Rows: 2));

        // Metafiles and SVG.
        VectorImage drawing = MetafileInterpreter.Interpret(File.ReadAllBytes(metafilePath), new MetafileOptions());
        var svg = SvgDocument.Load("<svg xmlns='http://www.w3.org/2000/svg' width='40' height='30'><rect width='20' height='30'/></svg>"u8, new SvgLoadOptions());
        VectorImage shapes = svg.Interpret(new SvgInterpretOptions());
        using RenderedImage rendered = new ManagedRasterBackend().Render(shapes.Content, new RasterOptions { Scale = 4 }, CancellationToken.None);

        Assert.AreEqual(ImageFormat.Png, format);
        Assert.IsTrue(tooLarge);
        Assert.AreEqual((8, 2), (page.Width, page.Height));
        Assert.IsGreaterThan(0f, drawing.Size.Width);
        Assert.AreEqual((120, 90), (rendered.Width, rendered.Height));
    }
}
