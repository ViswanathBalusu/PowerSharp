// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Conformance.Pictures;

/// <summary>
/// Pictures that no decoder accepts do not fail the document, are reported when they are drawn, and are written back as they were (T14.25.05, FR-IMG-706, TR-IMG-014). Loading does not decode a picture, so the
/// diagnostic comes with the first output that needs its pixels.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-IMG-706")]
[Requirement("TR-IMG-014")]
public sealed class UndecodableImageRoundTripTests
{
    private static readonly Dictionary<string, (string Name, string ContentType, Func<byte[]> Content)> s_images = new(StringComparer.Ordinal)
    {
        ["an unknown format"] = ("image2.bin", "image/x-powersharp-test", static () => [.. Enumerable.Range(0, 300).Select(static i => (byte)(i * 7))]),
        ["an unknown format that says PNG"] = ("image2.png", "image/png", static () => Encoding.ASCII.GetBytes("this is no picture")),
        ["a truncated PNG"] = ("image2.png", "image/png", static () => Png()[..60]),
        ["a JPEG with a corrupt scan"] = ("image2.jpg", "image/jpeg", CorruptJpeg),
        ["a codec that is not built in"] = ("image2.wdp", "image/vnd.ms-photo", static () => [0x49, 0x49, 0xBC, 0x01, 0x08, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00]),
        ["an empty part"] = ("image2.png", "image/png", static () => []),
    };

    public static IEnumerable<string> Images()
    {
        return s_images.Keys;
    }

    [TestMethod]
    [DynamicData(nameof(Images))]
    public void LoadAndSave_KeepsTheBytesAndTheContentType(string image)
    {
        byte[] input = Deck(image);

        foreach (byte[] output in new[] { Save(input, static _ => { }), FeatureCorpus.Rewrite(input) })
        {
            AssertKept(image, input, output);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Images))]
    public void AnEditElsewhere_DoesNotTouchTheImage(string image)
    {
        byte[] input = Deck(image);

        byte[] output = Save(input, static presentation =>
        {
            presentation.Slides[0].Shapes.Shapes[0].Name = "edited";
            presentation.Slides[0].Shapes.Shapes[0].AltText = "edited too";
            presentation.Slides[1].Name = "edited";
        });

        AssertKept(image, input, output);
        Assert.Contains("edited too", Text(output, "ppt/slides/slide1.xml"));
    }

    [TestMethod]
    [DynamicData(nameof(Images))]
    public void DrawingTheSlide_ReportsTheImage(string image)
    {
        var diagnostics = new CollectingDiagnosticsSink();
        using var presentation = Presentation.Load(Deck(image), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = diagnostics } });

        using RenderedImage drawn = presentation.Slides[0].RenderToImage(render: new RenderOptions { Diagnostics = diagnostics });

        Assert.IsTrue(diagnostics.Diagnostics.Any(static item => item.Code.ToString() is "PS1401" or "PS1402" or "PS1404" or "PS1406" or "PS1414"), image + ": " + string.Join(", ", diagnostics.Diagnostics.Select(static item => item.Code)));
    }

    private static byte[] Deck(string image)
    {
        (string name, string contentType, Func<byte[]> content) = s_images[image];
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(FixtureDeck.Shape(2) + PictureDecks.Picture(3, "<a:blip r:embed=\"rIdDamaged\"/><a:stretch><a:fillRect/></a:stretch>") + PictureDecks.Picture(4, "<a:blip r:embed=\"" + FixtureDeck.Picture + "\"/><a:stretch><a:fillRect/></a:stretch>"));
        deck.Attach(slide, "rIdDamaged", FixtureDeck.OfficeRelationship + "image", "/ppt/media/" + name, contentType, content());
        deck.Slide(FixtureDeck.Shape(2));
        return deck.Build();
    }

    private static byte[] Save(byte[] input, Action<Presentation> edit)
    {
        using var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
        Assert.HasCount(3, presentation.Slides[0].Shapes.Shapes);
        edit(presentation);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static void AssertKept(string image, byte[] input, byte[] output)
    {
        (string name, string contentType, Func<byte[]> content) = s_images[image];
        Assert.AreSequenceEqual(PictureRoundTripTests.ImageParts(input), PictureRoundTripTests.ImageParts(output));
        using var zip = new ZipArchive(new MemoryStream(output, writable: false));
        using var bytes = new MemoryStream();
        using (Stream stream = zip.GetEntry("ppt/media/" + name)!.Open())
        {
            stream.CopyTo(bytes);
        }

        Assert.AreSequenceEqual(content(), bytes.ToArray());
        Assert.Contains("\"" + contentType + "\"", Text(output, "[Content_Types].xml"));
        Assert.Contains("media/" + name, Text(output, "ppt/slides/_rels/slide1.xml.rels"));
    }

    private static string Text(byte[] package, string entry)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using var reader = new StreamReader(zip.GetEntry(entry)!.Open());
        return reader.ReadToEnd();
    }

    private static byte[] Png()
    {
        var picture = new RgbaImage(32, 32);
        return TestPng.Write(picture);
    }

    // The headers of a gray picture of 16 by 16 pixels with tables that are complete, and a scan that starts with codes the tables do not have.
    private static byte[] CorruptJpeg()
    {
        var file = new List<byte> { 0xFF, 0xD8, 0xFF, 0xDB, 0x00, 0x43, 0x00 };
        file.AddRange(Enumerable.Repeat((byte)16, 64));
        file.AddRange([0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x10, 0x00, 0x10, 0x01, 0x01, 0x11, 0x00]);

        // One code of two bits for each table: every other bit pattern is an error.
        foreach (byte table in new byte[] { 0x00, 0x10 })
        {
            file.AddRange([0xFF, 0xC4, 0x00, 0x14, table, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        }

        file.AddRange([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]);
        file.AddRange([0xEE, 0xBB, 0x77, 0xEE, 0xBB, 0x77, 0xFF, 0xD9]);
        return [.. file];
    }
}
