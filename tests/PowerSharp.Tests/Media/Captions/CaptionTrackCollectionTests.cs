// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Media;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media.Captions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-060")]
[Requirement("FR-MED-067")]
public sealed class CaptionTrackCollectionTests
{
    private const string Vtt = "WEBVTT\n\n00:00.000 --> 00:01.000\n<i>Hi</i>\n";

    private static MemoryStream Stream(string text)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(text));
    }

    private static CaptionTrackCollection Captions()
    {
        return new VideoFrame(new LinkedMedia(new Uri("v.mp4", UriKind.Relative))).Captions;
    }

    [TestMethod]
    public void AddWebVtt_KeepsBytesLabelLanguageAndText()
    {
        CaptionTrackCollection captions = Captions();

        CaptionTrack first = captions.AddWebVtt(Stream(Vtt), "English", "en-US");
        CaptionTrack second = captions.AddSrt(Stream("1\n00:00:00,000 --> 00:00:01,000\nHallo\n"), "Deutsch");

        Assert.HasCount(2, captions);
        Assert.AreNotEqual(first.Id, second.Id);
        Assert.AreEqual(BlobId.Compute(Encoding.UTF8.GetBytes(Vtt)), first.Data);
        Assert.AreEqual(Vtt, new StreamReader(first.OpenRead()).ReadToEnd());
        Assert.AreEqual(("English", "en-US"), (first.Label, first.Language));
        Assert.AreEqual("Hi", first.GetPlainText());
        Assert.AreEqual("Hallo", second.GetPlainText());
        Assert.AreEqual(first.Id, Captions().AddWebVtt(Stream(Vtt), "English", "en-US").Id);
    }

    [TestMethod]
    public void AddWebVtt_InvalidFileOrLanguage_Throws()
    {
        CaptionTrackCollection captions = Captions();

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => captions.AddWebVtt(Stream("WEBVTT\n\nbad\n"), "x"));
        Assert.Contains("Line 3", error.Message);
        _ = Assert.ThrowsExactly<ArgumentException>(() => captions.AddWebVtt(Stream(Vtt), "x", "not a tag"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => captions.AddWebVtt(Stream(Vtt), string.Empty));
        Assert.HasCount(0, captions);
    }

    [TestMethod]
    public void Remove_DropsTheTrack_AndRefusesAForeignOne()
    {
        CaptionTrackCollection captions = Captions();
        CaptionTrack track = captions.AddWebVtt(Stream(Vtt), "x");

        captions.Remove(track);

        Assert.HasCount(0, captions);
        _ = Assert.ThrowsExactly<ArgumentException>(() => captions.Remove(track));
    }

    [TestMethod]
    public void CloneOfTheFrame_CopiesTheTracks()
    {
        using var presentation = Presentation.Create();
        using var other = Presentation.Create();
        MediaAsset asset = presentation.Media.Add(new byte[] { 1, 2, 3 }, "video/mp4");
        var frame = new VideoFrame(new EmbeddedMedia(asset));
        _ = frame.Captions.AddWebVtt(Stream(Vtt), "English", "en");

        var copy = (VideoFrame)((PowerSharp.Shapes.IDetachedCopy)frame).CopyContent();

        Assert.AreEqual(frame.Captions[0].Data, copy.Captions.Single().Data);
        Assert.AreEqual("English", copy.Captions[0].Label);
    }
}
