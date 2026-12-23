// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Media;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Formats.Odf.Media;

[TestClass]
public sealed class OdfMediaReaderTests
{
    private static string Plugin(string href, string type, string parameters = "")
    {
        return "<draw:plugin xlink:href=\"" + href + "\" draw:mime-type=\"" + type + "\">" + parameters + "</draw:plugin>";
    }

    private static string Param(string name, string value)
    {
        return "<draw:param draw:name=\"" + name + "\" draw:value=\"" + value + "\"/>";
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-254")]
    [DataRow("video/mp4")]
    [DataRow("application/vnd.sun.star.media", DisplayName = "the type of the player")]
    public void Mp4WithPoster_IsAVideo(string type)
    {
        byte[] video = OdfPackageRun.Mp4();
        byte[] poster = TestPng.Create(16, 9);
        using var run = OdfPackageRun.Open(("Media/clip.mp4", video, "video/mp4"), ("Pictures/p.png", poster, "image/png"));
        var frame = (VideoFrame)run.Shape(OdfPackageRun.Frame(
            Plugin("Media/clip.mp4", type, Param("Loop", "true") + Param("Mute", "true") + Param("VolumeDB", "-20") + Param("Zoom", "fit")) + "<draw:image xlink:href=\"Pictures/p.png\"/>",
            "draw:name=\"clip\""));
        MediaAsset asset = ((EmbeddedMedia)frame.Source).Asset;
        Assert.AreEqual(BlobId.Compute(video), asset.Data);
        Assert.AreEqual("video/mp4", asset.ContentType);
        Assert.AreEqual("clip", frame.Name);
        Assert.AreEqual(BlobId.Compute(poster), run.Read.Presentation.Images.Find(frame.Fill.Blip.Image!.Value)!.Id);

        // 20 dB less is a tenth of the amplitude.
        Assert.AreEqual(new MediaVolume(new Ratio(10_000), true), frame.Playback.Volume);
        Assert.IsTrue(frame.Playback.Loop);
        Assert.AreEqual(MediaStart.WhenClicked, frame.Playback.Start);
        Assert.IsTrue(frame.Preserved.Any(static p => p.LocalName == "param" && p.Text!.Contains("Zoom", StringComparison.Ordinal)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-254")]
    [Requirement("FR-ODP-250")]
    [Requirement("FR-ODP-255")]
    public void FilesOfAPackage_AreSavedToPptx()
    {
        using var run = OdfPackageRun.Open(
            ("Media/clip.mp4", OdfPackageRun.Mp4(), "video/mp4"),
            ("Pictures/p.png", TestPng.Create(16, 9), "image/png"),
            ("Object 1/", [], "application/vnd.oasis.opendocument.text"),
            ("Object 1/content.xml", "<a/>"u8.ToArray(), "text/xml"));
        _ = run.Shape(
            OdfPackageRun.Frame(Plugin("Media/clip.mp4", "video/mp4", Param("VolumeDB", "-6"))) + OdfPackageRun.Frame("<draw:object xlink:href=\"./Object 1\"/><draw:image xlink:href=\"Pictures/p.png\"/>"));
        using var saved = new MemoryStream();
        run.Read.Presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var loaded = Presentation.Load(saved);
        var video = (VideoFrame)loaded.Slides[0].Shapes.Shapes[0];
        Assert.IsInstanceOfType<EmbeddedMedia>(video.Source);
        Assert.AreEqual(50_119, video.Playback.Volume.Level.Units);
        Assert.IsNull(video.Format.Fill);
        OleEmbeddedData data = ((EmbeddedOle)((OleObjectFrame)loaded.Slides[0].Shapes.Shapes[1]).Source).Data;
        Assert.AreEqual(((EmbeddedOle)((OleObjectFrame)run.Read.Presentation.Slides[0].Shapes.Shapes[1]).Source).Data.Data, data.Data);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-254")]
    public void Mp3_IsASoundWithTheIcon()
    {
        using var run = OdfPackageRun.Open(("Media/a.bin", OdfPackageRun.Mp3(), string.Empty));
        var frame = (AudioFrame)run.Shape(OdfPackageRun.Frame(Plugin("./Media/a.bin", "application/vnd.sun.star.media", Param("Loop", "false") + Param("Mute", "false") + Param("VolumeDB", "0"))));
        Assert.AreEqual("audio/mpeg", ((EmbeddedMedia)frame.Source).Asset.ContentType);
        Assert.AreEqual(new MediaVolume(Ratio.One, false), frame.Playback.Volume);
        Assert.IsFalse(frame.Playback.Loop);
        Assert.IsNotNull(frame.Fill.Blip.Image);
        Assert.IsEmpty(run.Read.ShapeCodes);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-254")]
    [DataRow("../a.wav", "application/vnd.sun.star.media", "a.wav", false)]
    [DataRow("https://example.com/watch", "video/mp4", "https://example.com/watch", true)]
    public void MediaOutsideTheDocument_IsALink(string href, string type, string target, bool video)
    {
        using var run = OdfPackageRun.Open();
        var frame = (MediaFrame)run.Shape(OdfPackageRun.Frame(Plugin(href, type)));
        Assert.AreEqual(video ? MediaKind.Video : MediaKind.Audio, frame.MediaKind);
        Assert.AreEqual(target, ((LinkedMedia)frame.Source).Target.OriginalString);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-254")]
    public void MissingAndUnknownMedia_KeepTheElement()
    {
        using var run = OdfPackageRun.Open(("Media/x", "not media"u8.ToArray(), string.Empty));
        Shape unknown = run.Shape(OdfPackageRun.Frame(Plugin("Media/x", "application/x-flash")) + OdfPackageRun.Frame(Plugin("Media/gone.mp4", "video/mp4")));
        Assert.IsTrue(unknown.Preserved.Any(static p => p.LocalName == "plugin"));
        Assert.IsTrue(run.Read.Presentation.Slides[0].Shapes.Shapes[1].Preserved.Any(static p => p.LocalName == "plugin"));
        Assert.AreEqual(1, run.Read.Count("PS2306"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-254")]
    [DataRow(0.0, 100_000)]
    [DataRow(6.0, 100_000)]
    [DataRow(-6.0, 50_119)]
    [DataRow(-40.0, 1_000)]
    [DataRow(-200.0, 0)]
    [DataRow(double.NaN, 100_000)]
    public void Volume_IsTheAmplitudeOfTheChange(double decibel, int expected)
    {
        Assert.AreEqual(expected, OdfMediaReader.ToLevel(decibel).Units);
    }
}
