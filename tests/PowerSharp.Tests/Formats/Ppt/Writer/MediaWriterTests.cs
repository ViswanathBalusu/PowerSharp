// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Tests of <see cref="MediaWriter"/> (T22.20.05, FR-PPT-329): sounds in the collection, links, and posters with PS2246.</summary>
[TestClass]
public sealed class MediaWriterTests
{
    private static readonly byte[] s_movie = [0, 0, 0, 0x18, .. "ftypmp42"u8, 0, 0, 0, 0, .. "mp42isom"u8];

    private static Rect2D Box => PictureDeck.Box(914_400, 914_400, 914_400, 914_400);

    [TestMethod]
    public void Write_WaveSound_IsOnceInTheSoundCollection()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] wave = AnimationDeck.CreateWave(3);
        MediaAsset asset = presentation.Media.Add(new MemoryStream(wave), "audio/wav");
        _ = slide.Shapes.Shapes.AddAudio(new EmbeddedWave(asset, "bell.wav"), Box);
        _ = slide.Shapes.Shapes.AddAudio(new EmbeddedWave(asset, "bell.wav"), Box);

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.WriteCodes);
        Assert.IsEmpty(written.ReadCodes, string.Join('\n', written.ReadMessages));
        Assert.HasCount(1, written.Document[RecordType.SoundCollection].Children.Where(static record => record.Type == RecordType.Sound).ToArray());
        AudioFrame[] frames = [.. written.Presentation.Slides[0].Shapes.Shapes.OfType<AudioFrame>()];
        Assert.HasCount(2, frames);
        var source = (EmbeddedWave)frames[1].Source;
        Assert.AreEqual("bell.wav", source.Name);
        CollectionAssert.AreEqual(wave, ObjectRecords.ReadAll(source.Asset.OpenRead()));
        Assert.AreEqual(HyperlinkActionType.StartStopMedia, frames[0].ClickAction?.ActionType);
    }

    [TestMethod]
    public void Write_SoundOfAnActionAndOfAFrame_ShareOneSound()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] wave = AnimationDeck.CreateWave(3);
        AudioFrame frame = slide.Shapes.Shapes.AddAudio(new EmbeddedWave(presentation.Media.Add(new MemoryStream(wave), "audio/wav"), "bell.wav"), Box);
        frame.HoverAction = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav("bell.wav", wave) };

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(1u, written.Document[RecordType.SoundCollection][RecordType.SoundCollectionAtom].Number(0));
        Assert.AreEqual("bell.wav", written.Presentation.Slides[0].Shapes.Shapes.Single().HoverAction?.Sound?.Name);
    }

    [TestMethod]
    [DataRow(false, "C:\\Data\\song.wav", RecordType.ExternalWavAudioLink)]
    [DataRow(false, "C:\\Data\\song.mp3", RecordType.ExternalWavAudioLink)]
    [DataRow(false, "tune.MID", RecordType.ExternalMidiAudio)]
    [DataRow(true, "C:\\Data\\film.avi", RecordType.ExternalAviMovie)]
    [DataRow(true, "https://example.org/film.mp4", RecordType.ExternalMciMovie)]
    public void Write_Link_HasTheRecordOfItsKind(bool isVideo, string target, object type)
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        var source = new LinkedMedia(new Uri(target, UriKind.RelativeOrAbsolute));
        MediaFrame frame = isVideo ? slide.Shapes.Shapes.AddVideo(source, Box) : slide.Shapes.Shapes.AddAudio(source, Box);

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.WriteCodes);
        Assert.IsTrue(written.Document[RecordType.ExternalObjectList].Has((RecordType)type));
        var actual = (MediaFrame)written.Presentation.Slides[0].Shapes.Shapes.Single();
        Assert.AreEqual(frame.GetType(), actual.GetType());
        Assert.AreEqual(target, ((LinkedMedia)actual.Source).Target.OriginalString);
    }

    // The frames of a PPT have no markup of a PPTX yet, and were written as pictures without media.
    [TestMethod]
    public void MediaOfAPpt_AreInThePptxSavedFromIt()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] wave = AnimationDeck.CreateWave(3);
        _ = slide.Shapes.Shapes.AddAudio(new EmbeddedWave(presentation.Media.Add(new MemoryStream(wave), "audio/wav"), "bell.wav"), Box);
        _ = slide.Shapes.Shapes.AddAudio(new CdAudio(new AudioCdRange(2, TimeSpan.FromSeconds(3), 4, TimeSpan.FromSeconds(5))), Box);
        _ = slide.Shapes.Shapes.AddAudio(new LinkedMedia(new Uri("song.wav", UriKind.Relative)), Box);
        _ = slide.Shapes.Shapes.AddVideo(new LinkedMedia(new Uri("film.avi", UriKind.Relative)), Box);
        var written = WrittenPpt.Write(presentation);
        using var output = new MemoryStream();

        written.Presentation.Save(output, DocumentFormat.Pptx);

        using var actual = Presentation.Load(output.ToArray());
        MediaFrame[] frames = [.. actual.Slides[0].Shapes.Shapes.Cast<MediaFrame>()];
        CollectionAssert.AreEqual(wave, ObjectRecords.ReadAll(((EmbeddedWave)frames[0].Source).Asset.OpenRead()));
        Assert.AreEqual("bell.wav", ((EmbeddedWave)frames[0].Source).Name);
        Assert.AreEqual(new AudioCdRange(2, TimeSpan.FromSeconds(3), 4, TimeSpan.FromSeconds(5)), ((CdAudio)frames[1].Source).Range);
        Assert.AreEqual("song.wav", ((LinkedMedia)frames[2].Source).Target.OriginalString);
        Assert.AreEqual("film.avi", ((LinkedMedia)((VideoFrame)frames[3]).Source).Target.OriginalString);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("media\\film.mp4")]
    public void Write_EmbeddedVideo_BecomesALinkOrItsPoster(string? target)
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        _ = slide.Shapes.Shapes.AddVideo(s_movie, Box, "video/mp4");
        var links = new Links(target);

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { MediaLinks = links });

        WrittenRecord.AreEqual(written.WriteCodes, "PS2246");
        Assert.AreEqual("video/mp4", links.Asked.Single().ContentType);
        Shape actual = written.Presentation.Slides[0].Shapes.Shapes.Single();
        if (target is null)
        {
            Assert.AreEqual(typeof(PictureFrame), actual.GetType());
            Assert.IsNotNull(((PictureFrame)actual).Image);
            Assert.IsFalse(written.Document.Has(RecordType.ExternalObjectList));
        }
        else
        {
            Assert.AreEqual(target, ((LinkedMedia)((VideoFrame)actual).Source).Target.OriginalString);
        }
    }

    [TestMethod]
    public void Write_EmbeddedVideoWithoutAHandler_KeepsItsPoster()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        _ = slide.Shapes.Shapes.AddVideo(s_movie, Box, "video/mp4");

        var written = WrittenPpt.Write(presentation);

        WrittenRecord.AreEqual(written.WriteCodes, "PS2246");
        Assert.AreEqual(typeof(PictureFrame), written.Presentation.Slides[0].Shapes.Shapes.Single().GetType());
    }

    [TestMethod]
    public void Write_MediaOfPowerPoint_AreTheSame()
    {
        using Presentation presentation = PptCorpus.Load("ppt-media");

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.WriteCodes);
        Assert.IsEmpty(written.ReadCodes, string.Join('\n', written.ReadMessages));
        CollectionAssert.AreEqual(
            DescribeList(WrittenPpt.ReadCorpus("ppt-media")[0][RecordType.ExternalObjectList]), DescribeList(written.Document[RecordType.ExternalObjectList]));
        MediaFrame[] before = [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<MediaFrame>()];
        MediaFrame[] after = [.. written.Presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<MediaFrame>()];
        Assert.HasCount(before.Length, after);
        for (int i = 0; i < before.Length; i++)
        {
            // The start and the volume are in the timing of the slide.
            Assert.AreEqual(before[i].Playback.Loop, after[i].Playback.Loop, before[i].Name);
            Assert.AreEqual(before[i].Playback.Rewind, after[i].Playback.Rewind, before[i].Name);
            if (before[i].Source is EmbeddedWave wave)
            {
                var other = (EmbeddedWave)after[i].Source;
                Assert.AreEqual(wave.Name, other.Name);
                CollectionAssert.AreEqual(ObjectRecords.ReadAll(wave.Asset.OpenRead()), ObjectRecords.ReadAll(other.Asset.OpenRead()));
            }
            else
            {
                Assert.AreEqual(before[i].Source, after[i].Source);
            }
        }
    }

    private static Presentation CreateSlide(out Slide slide)
    {
        var presentation = Presentation.Create();
        slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return presentation;
    }

    // The identifiers are those of the file.
    private static string[] DescribeList(WrittenRecord list)
    {
        return [.. list.All.Where(static record => record.Type != RecordType.ExternalObjectListAtom).Select(static record => record.Type + " v" + record.Version + " i" + record.Instance + " " + record.Type switch
        {
            _ when record.Version == 0xF => string.Empty,
            RecordType.CString => Encoding.Unicode.GetString(record.Body),
            RecordType.ExternalMediaAtom => "flags " + record.Number(4),

            // PowerPoint asks the system for the length of a sound and gets some milliseconds more than its samples have.
            RecordType.ExternalWavAudioEmbeddedAtom => "sound " + record.Number(0) + " of " + (record.Number(4) / 100),
            _ => Convert.ToHexString(record.Body),
        })];
    }

    private sealed class Links(string? target) : IMediaLinkHandler
    {
        public List<MediaAsset> Asked { get; } = [];

        public string? GetLinkTarget(MediaAsset media)
        {
            Asked.Add(media);
            return target;
        }
    }
}
