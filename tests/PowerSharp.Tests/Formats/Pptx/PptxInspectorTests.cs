// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

[TestClass]
[Requirement("FR-PPTX-260")]
public sealed class PptxInspectorTests
{
    [TestMethod]
    public void Inspect_ReportsStructureFacts()
    {
        using var stream = new MemoryStream(PptxPropertyDeck.Build());

        PresentationInfo info = Presentation.Inspect(stream, new InspectOptions { IncludeContentSummary = true });

        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.AreEqual(2, info.SlideCount);
        Assert.AreEqual(9_144_000, info.SlideSize!.Value.Width.Emu);
        Assert.AreEqual(6_858_000, info.SlideSize.Value.Height.Emu);
        Assert.AreEqual(SlideSizePreset.Screen4x3, info.SlideSize.Value.Preset);
        Assert.IsFalse(info.HasMacros);
        Assert.IsFalse(info.HasDigitalSignatures);
        Assert.IsFalse(info.IsEncrypted);
        Assert.AreEqual(false, info.HasSensitivityLabels);
        PresentationContentSummary content = info.Content!;
        Assert.AreEqual(2, content.SlideCount);
        Assert.AreEqual(1, content.NotesPageCount);
        Assert.AreEqual(3, content.CommentCount);
        Assert.AreEqual(1, content.CustomXmlPartCount);
        Assert.AreEqual(1, content.ExternalRelationshipCount);
        Assert.AreEqual(1, content.EmbeddedObjectCount);
    }

    [TestMethod]
    public void Inspect_MacrosAndSignature_AreReported()
    {
        using var stream = new MemoryStream(PptxPropertyDeck.Build(macros: true, signed: true));

        PresentationInfo info = Presentation.Inspect(stream);

        Assert.AreEqual(DocumentFormat.Pptm, info.Format);
        Assert.IsTrue(info.HasMacros);
        Assert.IsTrue(info.HasDigitalSignatures);
        Assert.IsNull(info.Content);
    }

    [TestMethod]
    public void ReadProperties_ReadsThePropertyParts()
    {
        using var stream = new MemoryStream(PptxPropertyDeck.Build());

        DocumentProperties properties = Presentation.Inspect(stream).ReadProperties();

        Assert.AreEqual("Old title", properties.Core.Title);
        Assert.AreEqual("Contoso", properties.Extended.Company);
    }

    [TestMethod]
    public void Inspect_ReadsNoSlideEntry()
    {
        byte[] deck = PptxPropertyDeck.Build();
        List<(int Start, int End)> slides = [];
        foreach (string number in (string[])["1", "2"])
        {
            int start = deck.AsSpan().IndexOf(Encoding.UTF8.GetBytes(PptxPropertyDeck.SlideMarker + number));
            Assert.IsGreaterThan(0, start);
            slides.Add((start, start + PptxPropertyDeck.SlideMarker.Length + 20001));
        }

        using var stream = new TrackingStream(deck);
        PresentationInfo info = Presentation.Inspect(stream, new InspectOptions { IncludeContentSummary = true });

        Assert.AreEqual(2, info.SlideCount);

        // A directory scan may read a little past a local header; no read may reach into the body of a slide.
        foreach ((int start, int end) in slides)
        {
            Assert.IsFalse(stream.Reads.Any(read => read.Start < end - 1000 && read.End > start + 1000), "A slide entry was read.");
        }
    }

    private sealed class TrackingStream(byte[] content) : MemoryStream(content, writable: false)
    {
        public List<(long Start, long End)> Reads { get; } = [];

        public override int Read(byte[] buffer, int offset, int count)
        {
            long start = Position;
            int read = base.Read(buffer, offset, count);
            Reads.Add((start, start + read));
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            byte[] copy = new byte[buffer.Length];
            int read = Read(copy, 0, copy.Length);
            copy.AsSpan(0, read).CopyTo(buffer);
            return read;
        }
    }
}
