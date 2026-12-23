// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Formats.Ppt.Slides;

namespace PowerSharp.Tests.Formats.Ppt.Media;

/// <summary>The movies of a .ppt file (T22.15.02, FR-PPT-233), read from records written byte by byte.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-233")]
public sealed class VideoMapperTests
{
    private const int Avi = 0x1006;
    private const int Mci = 0x1007;

    private static VideoFrame Load(int container, uint flags, string? path, bool hasAction = true)
    {
        byte[] video = PptRecords.Container(
            0x1005, 0, PptRecords.Atom(0x1004, PptRecords.U32(1, flags)), path is null ? [] : PptRecords.CString(0, path));
        PptDeck deck = ObjectRecords.Deck(
            ObjectRecords.PictureFrame,
            0,
            PptRecords.Container((ushort)container, 0, video),
            ObjectRecords.Reference(1),
            hasAction ? ObjectRecords.MediaAction() : []);
        var frame = (VideoFrame)deck.Load().Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual(string.Empty, string.Join(' ', deck.Sink.Diagnostics.Where(static d => d.Severity > DiagnosticSeverity.Info)));
        return frame;
    }

    [TestMethod]
    [DataRow(Avi, @"C:\films\film.avi", "file:///C:/films/film.avi")]
    [DataRow(Mci, @"\\server\share\film.mpg", "file://server/share/film.mpg")]
    public void Movie_IsALinkedVideoWithThePictureAsPoster(int container, string path, string expected)
    {
        VideoFrame frame = Load(container, 0, path);

        Assert.AreEqual(expected, ((LinkedMedia)frame.Source).Target.ToString());
        Presentation presentation = frame.FindAncestor<Slide>()!.Presentation!;
        CollectionAssert.AreEqual(ObjectRecords.Poster, ObjectRecords.ReadAll(presentation.Blobs.Get(frame.Image!.Value.Id).OpenRead()));
    }

    [TestMethod]
    [DataRow(0u, false, false)]
    [DataRow(1u, true, false)]
    [DataRow(2u, false, true)]
    [DataRow(7u, true, true)]
    public void Flags_AreLoopAndRewind(uint flags, bool loop, bool rewind)
    {
        VideoFrame frame = Load(Avi, flags, @"C:\film.avi");

        Assert.AreEqual(loop, frame.Playback.Loop);
        Assert.AreEqual(rewind, frame.Playback.Rewind);
    }

    [TestMethod]
    public void Narration_OfAMovieIsKeptWithItsRecord()
    {
        // p:audio has isNarration and p:video has not, so the model cannot hold it for a movie.
        VideoFrame frame = Load(Avi, 4, @"C:\film.avi");

        Assert.IsFalse(frame.IsNarration);
        CollectionAssert.AreEqual(PptRecords.Atom(0x1004, PptRecords.U32(1, 4)), frame.Preserved.Single(static p => p.IsBinary && p.Data.Length == 16).Data.ToArray());
    }

    [TestMethod]
    public void Movie_WithoutAnActionAndFlags_AddsNoTiming()
    {
        Slide slide = Load(Avi, 0, @"C:\film.avi", hasAction: false).FindAncestor<Slide>()!;

        Assert.IsNull(SlideTiming.Of(slide)?.RootOrNull);
    }

    [TestMethod]
    public void Movie_WithoutAPath_IsMissingMedia()
    {
        Assert.IsInstanceOfType<MissingMedia>(Load(Mci, 0, null).Source);
    }
}
