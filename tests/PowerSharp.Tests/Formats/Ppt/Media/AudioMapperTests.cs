// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Formats.Ppt.Slides;

namespace PowerSharp.Tests.Formats.Ppt.Media;

/// <summary>The audio objects of a .ppt file (T22.15.01, FR-PPT-230 to FR-PPT-232), read from records written byte by byte.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AudioMapperTests
{
    private static readonly byte[] s_wave =
    [
        .. "RIFF"u8, 40, 0, 0, 0, .. "WAVEfmt "u8, 16, 0, 0, 0, 1, 0, 1, 0, 0x40, 0x1F, 0, 0, 0x40, 0x1F, 0, 0, 1, 0, 8, 0, .. "data"u8, 4, 0, 0, 0, 1, 2, 3, 4,
    ];

    private static byte[] MediaAtom(uint id, uint flags = 0)
    {
        return PptRecords.Atom(0x1004, PptRecords.U32(id, flags));
    }

    private static byte[] Sound(uint id, string name, byte[] data)
    {
        return PptRecords.Container(
            0x07E6,
            0,
            PptRecords.CString(0, name),
            PptRecords.CString(1, ".WAV"),
            PptRecords.CString(2, id.ToString(CultureInfo.InvariantCulture)),
            PptRecords.Atom(0x07E7, data));
    }

    private static byte[] Sounds(params byte[][] sounds)
    {
        return PptRecords.Container(0x07E4, 5, [PptRecords.Atom(0x07E5, PptRecords.U32(10)), .. sounds]);
    }

    private static AudioFrame Load(byte[] externalObject, out PptDeck deck, params byte[][] documentRecords)
    {
        deck = ObjectRecords.Deck(ObjectRecords.PictureFrame, 0, externalObject, ObjectRecords.Reference(1), ObjectRecords.MediaAction());
        deck.DocumentRecords.AddRange(documentRecords);
        return (AudioFrame)deck.Load().Slides[0].Shapes.Shapes.Single();
    }

    [TestMethod]
    [Requirement("FR-PPT-230")]
    [Requirement("FR-PPT-231")]
    public void EmbeddedWave_RefersToTheSoundOfTheCollection()
    {
        byte[] sound = PptRecords.Container(0x100F, 0, MediaAtom(1), PptRecords.Atom(0x1013, PptRecords.U32(7, 1500)));

        AudioFrame frame = Load(sound, out PptDeck deck, Sounds(Sound(3, "other.wav", [1]), Sound(7, "ding.wav", s_wave)));

        var source = (EmbeddedWave)frame.Source;
        Presentation presentation = frame.FindAncestor<Slide>()!.Presentation!;
        Assert.AreEqual("ding.wav", source.Name);
        CollectionAssert.AreEqual(s_wave, ObjectRecords.ReadAll(source.Asset.OpenRead()));
        Assert.AreEqual("Thing", frame.Name);
        Assert.IsNotNull(frame.Image);
        Assert.AreEqual(2, presentation.Media.Count, "Also the sound that nothing uses is there.");
        Assert.AreEqual(string.Empty, string.Join(' ', deck.Sink.Diagnostics.Where(static d => d.Severity > DiagnosticSeverity.Info)));
    }

    [TestMethod]
    [Requirement("FR-PPT-231")]
    public void EmbeddedWave_WithoutItsSound_IsMissingMedia()
    {
        byte[] sound = PptRecords.Container(0x100F, 0, MediaAtom(1), PptRecords.Atom(0x1013, PptRecords.U32(9, 1500)));

        Assert.IsInstanceOfType<MissingMedia>(Load(sound, out _, Sounds(Sound(7, "ding.wav", s_wave))).Source);
    }

    [TestMethod]
    [Requirement("FR-PPT-232")]
    [DataRow(0x1010, @"C:\sounds\song.wav", "file:///C:/sounds/song.wav")]
    [DataRow(0x100D, @"tunes\tune.mid", @"tunes\tune.mid")]
    public void LinkedAudio_HasItsPath(int container, string path, string expected)
    {
        AudioFrame frame = Load(PptRecords.Container((ushort)container, 0, MediaAtom(1), PptRecords.CString(0, path)), out PptDeck deck);

        Assert.AreEqual(expected, ((LinkedMedia)frame.Source).Target.ToString());
        Assert.AreEqual(string.Empty, string.Join(' ', deck.Sink.Diagnostics.Where(static d => d.Severity > DiagnosticSeverity.Info)));
    }

    [TestMethod]
    [Requirement("FR-PPT-232")]
    public void LinkedAudio_WithoutAPath_IsMissingMedia()
    {
        Assert.IsInstanceOfType<MissingMedia>(Load(PptRecords.Container(0x1010, 0, MediaAtom(1)), out _).Source);
    }

    [TestMethod]
    [Requirement("FR-PPT-232")]
    public void CdAudio_HasItsTracksAndTimes()
    {
        byte[] cd = PptRecords.Container(0x100E, 0, MediaAtom(1), PptRecords.Atom(0x1012, [2, 0, 5, 40, 3, 1, 15, 0]));

        var source = (CdAudio)Load(cd, out _).Source;

        Assert.AreEqual(new AudioCdRange(2, TimeSpan.FromSeconds(5), 3, TimeSpan.FromSeconds(75)), source.Range);
    }

    [TestMethod]
    [Requirement("FR-PPT-232")]
    public void CdAudio_WithAShortAtom_IsMissingMediaAndReported()
    {
        AudioFrame frame = Load(PptRecords.Container(0x100E, 0, MediaAtom(1), PptRecords.Atom(0x1012, [2, 0, 5])), out PptDeck deck);

        Assert.IsInstanceOfType<MissingMedia>(frame.Source);
        CollectionAssert.Contains(deck.Codes, "PS2204");
    }

    [TestMethod]
    [Requirement("FR-PPT-231")]
    public void SlideWithoutATiming_PlaysTheMediaOnAClickWithTheFlags()
    {
        byte[] linked = PptRecords.Container(0x1010, 0, MediaAtom(1, 7), PptRecords.CString(0, @"C:\a.wav"));

        AudioFrame frame = Load(linked, out _);
        MediaPlayback playback = frame.Playback;

        Assert.AreEqual(MediaStart.WhenClicked, playback.Start);
        Assert.AreEqual(new Ratio(80_000), playback.Volume.Level);
        Assert.IsTrue(playback.Loop);
        Assert.IsTrue(playback.Rewind);
        Assert.IsTrue(frame.IsNarration);
    }

    [TestMethod]
    [Requirement("FR-PPT-230")]
    [Requirement("FR-PPT-232")]
    public void RealDeck_HasTheMediaOfThePowerPointConversion()
    {
        using Presentation actual = PptCorpus.Load("ppt-media");
        using Presentation expected = PptCorpus.Load("ppt-media-converted");

        string[] left = [.. actual.Slides.SelectMany(static s => s.Shapes.Shapes).OfType<MediaFrame>().Select(Describe)];
        string[] right = [.. expected.Slides.SelectMany(static s => s.Shapes.Shapes).OfType<MediaFrame>().Select(Describe)];

        CollectionAssert.AreEqual(right, left);
        Assert.HasCount(7, left);
        Assert.AreEqual(expected.Media.Count, actual.Media.Count);
    }

    private static string Describe(MediaFrame frame)
    {
        string source = frame.Source switch
        {
            EmbeddedWave wave => wave.Name + " " + Convert.ToHexString(ObjectRecords.ReadAll(wave.Asset.OpenRead())),
            LinkedMedia link => link.Target.ToString(),
            CdAudio cd => cd.Range.ToString(),
            var other => other.ToString(),
        };
        return frame.Kind + " " + source + " " + (frame.Image is not null);
    }
}
