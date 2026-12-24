// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Pictures;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Disclosure;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-163")]
public sealed class AiContentMarkingTests
{
    [TestMethod]
    public void Records_AreListedAgainAfterSavingAndLoading()
    {
        using Presentation deck = ScanDecks.Create();
        AutoShape text = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "Sales grew");
        AiChange[] changes = [new(ElementRef.Of(deck.Slides[0]), AiChangeKind.Generated), new(ElementRef.Of(text), AiChangeKind.Edited)];

        _ = AiContentMarking.Mark(deck, new AiChangeSet("translate & check", "model <1>", ProvenanceDecks.Time, changes));
        using Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(deck));

        AiChangeSet read = AiContentMarking.GetChangeSets(loaded).Single();
        Assert.AreEqual("translate & check", read.Feature);
        Assert.AreEqual("model <1>", read.ModelId);
        Assert.AreEqual(ProvenanceDecks.Time, read.Time);
        CollectionAssert.AreEqual(changes, read.Changes.ToArray());
        Assert.AreSame(loaded.Slides[0], AiContentMarking.FindSlides(loaded).Single());
    }

    [TestMethod]
    public void Pictures_SayWhatMadeThem()
    {
        using Presentation deck = ScanDecks.Create();
        PictureFrame png = ProvenanceDecks.Picture(deck, ProvenanceDecks.Png());
        PictureFrame jpeg = ProvenanceDecks.Picture(deck, ProvenanceDecks.Jpeg());
        PictureFrame described = ProvenanceDecks.Picture(deck, ProvenanceDecks.Png());

        AiMarkingResult result = AiContentMarking.Mark(deck, ProvenanceDecks.Set(
            new AiChange(ElementRef.Of(png), AiChangeKind.ImageGenerated),
            new AiChange(ElementRef.Of(jpeg), AiChangeKind.ImageEdited),
            new AiChange(ElementRef.Of(described), AiChangeKind.Generated)));

        Assert.AreEqual(DigitalSourceTypeWriter.TrainedAlgorithmicMedia, DigitalSourceTypeWriter.Read(ProvenanceDecks.FileOf(png)));
        Assert.AreEqual(DigitalSourceTypeWriter.CompositeWithTrainedAlgorithmicMedia, DigitalSourceTypeWriter.Read(ProvenanceDecks.FileOf(jpeg)));
        CollectionAssert.AreEqual(ProvenanceDecks.Png(), ProvenanceDecks.FileOf(described), "Only the text about this picture is from a model.");
        Assert.HasCount(2, result.MarkedImages);
        Assert.IsEmpty(result.UnmarkedImages);
    }

    [TestMethod]
    public void APictureThatCannotBeMarked_IsRecordedAndNamed()
    {
        using Presentation deck = ScanDecks.Create();
        byte[] signed = ProvenanceDecks.Png(("caBX", [0, 0, 0, 8]));
        PictureFrame picture = ProvenanceDecks.Picture(deck, signed);

        AiMarkingResult result = AiContentMarking.Mark(deck, ProvenanceDecks.Set(new AiChange(ElementRef.Of(picture), AiChangeKind.ImageGenerated)));

        AiUnmarkedImage unmarked = result.UnmarkedImages.Single();
        Assert.AreEqual(ElementRef.Of(picture), unmarked.Ref);
        Assert.Contains("C2PA", unmarked.Reason);
        CollectionAssert.AreEqual(signed, ProvenanceDecks.FileOf(picture));
        Assert.HasCount(1, AiContentMarking.GetChangeSets(deck));
    }

    [TestMethod]
    public void TheSameChangeAgain_ReplacesItsRecord()
    {
        using Presentation deck = ProvenanceDecks.Generated();
        AiChange change = AiContentMarking.GetChangeSets(deck)[0].Changes[0];

        _ = AiContentMarking.Mark(deck, new AiChangeSet("generateDeck", "model-1", ProvenanceDecks.Time.AddHours(1), [change]));
        _ = AiContentMarking.Mark(deck, new AiChangeSet("notes", "model-1", ProvenanceDecks.Time, [change]));

        IReadOnlyList<AiChangeSet> sets = AiContentMarking.GetChangeSets(deck);
        Assert.HasCount(2, sets);
        Assert.AreEqual(ProvenanceDecks.Time.AddHours(1), sets[0].Time);
        Assert.AreEqual("notes", sets[1].Feature);
        Assert.HasCount(1, deck.CustomXmlParts);
    }

    [TestMethod]
    public void ARefToNothing_ChangesNothing()
    {
        using Presentation deck = ProvenanceDecks.Generated();
        long version = deck.Version;
        PictureFrame lost = ProvenanceDecks.Picture(deck, ProvenanceDecks.Png());
        var reference = ElementRef.Of(lost);
        _ = deck.Slides[0].Shapes.Shapes.Remove(lost);
        version = deck.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => AiContentMarking.Mark(deck, ProvenanceDecks.Set(new AiChange(reference, AiChangeKind.ImageGenerated))));

        Assert.AreEqual(version, deck.Version);
        Assert.HasCount(1, AiContentMarking.GetChangeSets(deck));
    }

    [TestMethod]
    public void ADamagedOrForeignRecord_GivesWhatCanBeRead()
    {
        using Presentation deck = ScanDecks.Create();
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        _ = deck.CustomXmlParts.Add(
            $"""
            <aiGeneration xmlns="{AiContentMarking.RecordNamespace}" version="1">
              <record feature="f" model="m" time="2026-12-24T10:30:00Z"><change ref="{slide}" kind="generated"/><change ref="???" kind="generated"/><change ref="{slide}" kind="other"/></record>
              <record feature="" model="m" time="2026-12-24T10:30:00Z"><change ref="{slide}" kind="generated"/></record>
              <record feature="f" model="m" time="yesterday"><change ref="{slide}" kind="generated"/></record>
            </aiGeneration>
            """);
        _ = deck.CustomXmlParts.Add("<aiGeneration xmlns=\"urn:other\"/>");

        Assert.HasCount(1, AiContentMarking.GetChangeSets(deck).Single().Changes);
    }

    [TestMethod]
    public void NamesOfASet_AreChecked()
    {
        foreach (string name in new[] { "", " ", "a\nb", "\uD800", new string('a', 257) })
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => new AiChangeSet(name, "m", ProvenanceDecks.Time, []));
            _ = Assert.ThrowsExactly<ArgumentException>(() => new AiChangeSet("f", name, ProvenanceDecks.Time, []));
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => new AiChangeSet("f", "m", ProvenanceDecks.Time, [new AiChange(ElementRef.Deck, (AiChangeKind)9)]));
        Assert.AreEqual(TimeSpan.Zero, new AiChangeSet("f", "m", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(2)), []).Time.Offset);
    }

    [TestMethod]
    [Requirement("FR-ENH-082")]
    public void TheSanitizer_RemovesTheRecords_AndSaysThatPicturesKeepTheirMetadata()
    {
        using Presentation deck = ProvenanceDecks.Generated();
        PictureFrame picture = ProvenanceDecks.Picture(deck, ProvenanceDecks.Png());
        _ = AiContentMarking.Mark(deck, ProvenanceDecks.Set(new AiChange(ElementRef.Of(picture), AiChangeKind.ImageGenerated)));
        _ = deck.CustomXmlParts.Add("<other xmlns=\"urn:other\"/>");

        SanitizeResult custom = deck.Sanitize(new SanitizeOptions { Categories = [SanitizeCategory.CustomXmlParts] });

        Assert.Contains("aiGenerationRecords", custom.NotRemoved.Single().Reason);
        Assert.HasCount(1, deck.CustomXmlParts);
        Assert.IsNotEmpty(AiContentMarking.GetChangeSets(deck));

        SanitizeResult records = deck.Sanitize(new SanitizeOptions { Categories = [SanitizeCategory.AiGenerationRecords] });

        Assert.AreEqual(ElementRef.Of(picture), records.NotRemoved.Single().Refs.Single());
        Assert.IsEmpty(AiContentMarking.GetChangeSets(deck));
        Assert.DoesNotContain("model-1", Encoding.Latin1.GetString(ObjectDecks.Save(deck)));
    }
}
