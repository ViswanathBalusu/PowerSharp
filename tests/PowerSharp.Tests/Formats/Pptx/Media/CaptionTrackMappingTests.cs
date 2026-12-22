// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary>Caption tracks in PPTX after [MS-PPTX] tracksInfo and the Track part (T15.04.03, SR-MED-013, FR-MED-063).</summary>
[TestClass]
public sealed class CaptionTrackMappingTests
{
    private const string Vtt = "WEBVTT\n\n00:00.000 --> 00:01.000\nHello <b>there</b>\n";
    private const string TrackType = "http://schemas.microsoft.com/office/2017/04/relationships/track";

    private static readonly XNamespace s_p173 = "http://schemas.microsoft.com/office/powerpoint/2017/3/main";
    private static readonly XNamespace s_p14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace s_rels = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly string[] s_labels = ["Far", "Changed", "Second"];

    [TestMethod]
    public void NewTracks_AreWrittenAsTracksInfoWithTrackParts()
    {
        byte[] package = Deck(out Guid first);

        XElement media = ObjectDecks.Xml(package, ObjectDecks.Slide1).Descendants(s_p14 + "media").Single();
        XElement info = media.Descendants(s_p173 + "tracksInfo").Single();
        XElement[] tracks = [.. info.Element(s_p173 + "trackLst")!.Elements(s_p173 + "track")];

        Assert.AreEqual("{3AFAAA56-56D3-431D-BCD4-E75A35582382}", info.Parent!.Attribute("uri")!.Value);
        Assert.AreEqual("media", info.Attribute("displayLoc")!.Value);
        Assert.HasCount(2, tracks);
        Assert.AreEqual(first, Guid.Parse(tracks[0].Attribute("id")!.Value));
        Assert.AreEqual("English", tracks[0].Attribute("label")!.Value);
        Assert.AreEqual("en-US", tracks[0].Attribute("lang")!.Value);
        Assert.IsNull(tracks[1].Attribute("lang"));
        string id = tracks[0].Attribute(s_r + "embed")!.Value;
        XElement relationship = ObjectDecks.Xml(package, "ppt/slides/_rels/slide1.xml.rels").Elements(s_rels + "Relationship").Single(item => item.Attribute("Id")!.Value == id);
        Assert.AreEqual(TrackType, relationship.Attribute("Type")!.Value);
        Assert.AreEqual(Vtt, ObjectDecks.Text(package, "ppt/" + relationship.Attribute("Target")!.Value.Replace("../", string.Empty, StringComparison.Ordinal).TrimStart('/').Replace("ppt/", string.Empty, StringComparison.Ordinal)));
        StringAssert.Contains(ObjectDecks.Text(package, "[Content_Types].xml"), "text/vtt");
    }

    [TestMethod]
    public void ReadAndSavedAgain_TracksAreTheSame()
    {
        byte[] package = Deck(out Guid first);

        using Presentation presentation = ObjectDecks.Load(package);
        CaptionTrackCollection captions = Video(presentation).Captions;
        byte[] saved = ObjectDecks.Save(presentation);

        Assert.HasCount(2, captions);
        Assert.AreEqual(first, captions[0].Id);
        Assert.AreEqual("en-US", captions[0].Language);
        Assert.AreEqual(Vtt, Read(captions[0]));
        Assert.AreEqual(ObjectDecks.Text(package, ObjectDecks.Slide1), ObjectDecks.Text(saved, ObjectDecks.Slide1));
        CollectionAssert.AreEqual(ObjectDecks.PartNames(package), ObjectDecks.PartNames(saved));
    }

    [TestMethod]
    public void ChangedAndRemovedTracks_AreWrittenSo()
    {
        using Presentation presentation = ObjectDecks.Load(Deck(out Guid first));
        CaptionTrackCollection captions = Video(presentation).Captions;
        captions.Remove(captions[1]);
        captions[0].Label = "Renamed";
        captions[0].Language = null;

        byte[] saved = ObjectDecks.Save(presentation);
        using Presentation again = ObjectDecks.Load(saved);

        CaptionTrack track = Video(again).Captions.Single();
        Assert.AreEqual(first, track.Id);
        Assert.AreEqual("Renamed", track.Label);
        Assert.IsNull(track.Language);
        Assert.AreEqual(Vtt, Read(track));
        Assert.HasCount(1, ObjectDecks.PartNames(saved).Where(static name => name.EndsWith(".vtt", StringComparison.Ordinal)));

        Video(again).Captions.Remove(Video(again).Captions[0]);
        byte[] empty = ObjectDecks.Save(again);
        Assert.IsFalse(ObjectDecks.Xml(empty, ObjectDecks.Slide1).Descendants(s_p173 + "tracksInfo").Any());
        Assert.IsFalse(ObjectDecks.PartNames(empty).Any(static name => name.EndsWith(".vtt", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void AnInvalidFile_IsKeptByteForByte_AndReported()
    {
        byte[] package = Deck(out _);
        const string Broken = "not captions";
        string part = ObjectDecks.PartNames(package).First(static name => name.EndsWith(".vtt", StringComparison.Ordinal));
        byte[] damaged = Replace(package, part, Encoding.UTF8.GetBytes(Broken));
        var reported = new List<string>();

        using Presentation presentation = ObjectDecks.Load(damaged, new Sink(reported));
        CaptionTrackCollection captions = Video(presentation).Captions;
        byte[] saved = ObjectDecks.Save(presentation);

        Assert.HasCount(2, captions);
        CollectionAssert.Contains(reported, "PS1503");
        Assert.AreEqual(Broken, ObjectDecks.Text(saved, part));
    }

    [TestMethod]
    public void UnmodeledTracks_StayWhenTheModeledOnesChange()
    {
        const string Linked = "<p173:track xmlns:p173=\"http://schemas.microsoft.com/office/powerpoint/2017/3/main\" id=\"{11111111-2222-3333-4444-555555555555}\" label=\"Far\" r:link=\"rIdFar\"/>";
        byte[] package = ObjectDecks.Edit(
            Deck(out _),
            xml => xml.Replace("</p173:trackLst>", Linked + "</p173:trackLst>", StringComparison.Ordinal),
            ObjectDecks.Relationship("rIdFar", TrackType, "https://example.com/far.vtt", isExternal: true));

        using Presentation presentation = ObjectDecks.Load(package);
        CaptionTrackCollection captions = Video(presentation).Captions;
        captions[0].Label = "Changed";
        XElement[] tracks = [.. ObjectDecks.Xml(ObjectDecks.Save(presentation), ObjectDecks.Slide1).Descendants(s_p173 + "track")];

        Assert.HasCount(2, captions);
        CollectionAssert.AreEquivalent(s_labels, tracks.Select(static track => track.Attribute("label")!.Value).ToArray());
    }

    private static byte[] Deck(out Guid first)
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2));
        VideoFrame video = presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1, 2, 3 }, bounds, "video/mp4");
        first = video.Captions.AddWebVtt(new MemoryStream(Encoding.UTF8.GetBytes(Vtt)), "English", "en-US").Id;
        _ = video.Captions.AddWebVtt(new MemoryStream(Encoding.UTF8.GetBytes("WEBVTT\n")), "Second");
        return ObjectDecks.Save(presentation);
    }

    private static VideoFrame Video(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<VideoFrame>().Single();
    }

    private static string Read(CaptionTrack track)
    {
        using var reader = new StreamReader(track.OpenRead());
        return reader.ReadToEnd();
    }

    private static byte[] Replace(byte[] package, string name, byte[] content)
    {
        var copy = new MemoryStream();
        copy.Write(package);
        using (var zip = new System.IO.Compression.ZipArchive(copy, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(name)!.Delete();
            using Stream entry = zip.CreateEntry(name).Open();
            entry.Write(content);
        }

        return copy.ToArray();
    }

    private sealed class Sink(List<string> codes) : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            codes.Add(diagnostic.Code.ToString());
            return DiagnosticAction.Continue;
        }
    }
}
