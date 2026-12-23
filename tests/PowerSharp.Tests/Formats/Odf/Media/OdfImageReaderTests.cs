// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Formats.Odf.Media;

[TestClass]
public sealed class OdfImageReaderTests
{
    private static readonly byte[] s_svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40\" height=\"20\"/>"u8.ToArray();

    private static string Image(string href)
    {
        return "<draw:image xlink:href=\"" + href + "\"><text:p/></draw:image>";
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-250")]
    [Requirement("FR-ODP-253")]
    [DataRow("Pictures/a.jpg", "image/jpeg", "Pictures/a.jpg", DisplayName = "PNG named and declared as JPEG")]
    [DataRow("Pictures/a", "", "./Pictures/a", DisplayName = "no extension, no type, dot path")]
    [DataRow("Pictures/a b.png", "image/png", "Pictures/a%20b.png", DisplayName = "escaped name")]
    public void PackageImage_IsKnownByItsBytes(string name, string mediaType, string href)
    {
        byte[] png = TestPng.Create(40, 20);
        using var run = OdfPackageRun.Open((name, png, mediaType));
        var picture = (PictureFrame)run.Shape(OdfPackageRun.Frame(Image(href)));
        ImageReference image = picture.Fill.Blip.Image!.Value;
        Assert.AreEqual("image/png", image.ContentType);
        Assert.AreEqual(BlobId.Compute(png), run.Read.Presentation.Images.Find(image)!.Id);
        Assert.HasCount(1, run.Read.Presentation.Images);
        Assert.IsEmpty(run.Read.ShapeCodes);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-251")]
    public void SvgWithARaster_IsAnSvgPictureWithFallback()
    {
        using var run = OdfPackageRun.Open(("Pictures/v.svg", s_svg, "image/svg+xml"), ("Pictures/v.png", TestPng.Create(40, 20), "image/png"));
        var picture = (PictureFrame)run.Shape(OdfPackageRun.Frame(Image("Pictures/v.svg") + Image("Pictures/v.png")));
        Assert.AreEqual("image/svg+xml", picture.Fill.Blip.SvgImage!.Value.ContentType);
        Assert.AreEqual("image/png", picture.Fill.Blip.Image!.Value.ContentType);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-250")]
    [DataRow("https://example.com/a.png", "https://example.com/a.png")]
    [DataRow("../a.png", "a.png", DisplayName = "beside the document")]
    [DataRow("../../in/a.png", "../in/a.png", DisplayName = "one folder up")]
    public void ExternalImage_IsALinkThatNothingOpens(string href, string expected)
    {
        using var run = OdfPackageRun.Open();
        var picture = (PictureFrame)run.Shape(OdfPackageRun.Frame(Image(href)));
        Assert.AreEqual(expected, picture.Fill.Blip.Link!.OriginalString);
        Assert.IsNull(picture.Fill.Blip.Image);
        Assert.IsEmpty(run.Read.ShapeCodes);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-253")]
    public void MissingAndUnknownFiles_AreReportedAndKept()
    {
        using var run = OdfPackageRun.Open(("Pictures/a.png", Encoding.ASCII.GetBytes("no image at all"), "image/png"));
        Shape shape = run.Shape(OdfPackageRun.Frame(Image("Pictures/a.png") + Image("Pictures/gone.png")));
        Assert.AreEqual(2, shape.Preserved.Count(static p => p.LocalName == "image"));
        Assert.AreEqual(2, run.Read.Count("PS2306"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-250")]
    public void Sound_IsAWaveFileOfTheDocument()
    {
        byte[] wave = [.. "RIFF"u8, 4, 0, 0, 0, .. "WAVE"u8];
        using var run = OdfPackageRun.Open(("Media/s.wav", wave, "audio/x-wav"), ("Media/s.mp3", OdfPackageRun.Mp3(), "audio/mpeg"));
        CollectionAssert.AreEqual(wave, run.Read.Document.SoundLookup!("Media/s.wav")!.Data.ToArray());
        Assert.IsNull(run.Read.Document.SoundLookup!("Media/s.mp3"));
        Assert.AreEqual("audio/mpeg", OdfMediaReader.FindAudio(run.Read.Document, "Media/s.mp3")!.ContentType);
        Assert.IsNull(OdfMediaReader.FindAudio(run.Read.Document, "Media/gone.mp3"));
    }
}
