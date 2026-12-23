// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.RoundTrip;
using PowerSharp.Tests.Formats.Ppt.Slides;
using static PowerSharp.Tests.Formats.Ppt.Timing.TimeRecords;

namespace PowerSharp.Tests.Formats.Ppt.Timing;

/// <summary>What the animation of a slide is read from (T22.14.04, FR-PPT-203): each source has an effect that no other source has.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TimingSourceSelectorTests
{
    private const string RoundTrip = "presetID='31'";
    private const string Extended = "presetID='32'";
    private const string Legacy = "presetID='22'";
    private const uint Current = 1;
    private const uint Stale = 2;
    private const uint Absent = 0;

    // The hash of the settings, which the tests of the hash compare with files of PowerPoint.
    private static uint Hash()
    {
        return RoundTripHashes.ComputeAnimationHash([(ShapeId, SettingsBody(0x0A, 2))]);
    }

    private static byte[] HashRecord(ushort type, uint state)
    {
        return state == Absent ? [] : PptRecords.Atom(type, PptRecords.U32(state == Current ? Hash() : Hash() ^ 0x55));
    }

    private static byte[] TimingPart(string content)
    {
        return RoundTripPackages.Zip(
            ("_rels/.rels", RoundTripPackages.Rels(("http://schemas.microsoft.com/office/2006/relationships/timingInfo", "drs/timingInfo.xml"))),
            ("drs/timingInfo.xml", "<p:timing xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">" + content + "</p:timing>"));
    }

    private static PptDeck Create(uint roundTrip, uint extended, bool hasSettings = true, string? part = null)
    {
        const string Tree =
            "<p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst><p:par><p:cTn id=\"2\" presetID=\"31\" presetClass=\"entr\" presetSubtype=\"0\" "
            + "fill=\"hold\" nodeType=\"clickEffect\"/></p:par></p:childTnLst></p:cTn></p:par></p:tnLst>";
        byte[] tree = Root(Node(ParallelNode, 3, null, null, PropertyList(Integer(0x09, 32), Integer(0x0A, 0), Integer(0x0B, 1), Integer(0x14, 1))));
        return Deck(
            [Shape(settings: hasSettings ? Settings(0x0A, 2) : null)],
            extended == Absent ? [] : Tag(HashRecord(0x2B00, extended), tree),
            HashRecord(0x2B0D, roundTrip),
            roundTrip == Absent ? [] : PptRecords.Atom(0x2B0B, TimingPart(part ?? Tree)));
    }

    [TestMethod]
    [Requirement("FR-PPT-203")]
    [DataRow(Current, Current, RoundTrip)]
    [DataRow(Current, Absent, RoundTrip)]
    [DataRow(Stale, Current, Extended)]
    [DataRow(Absent, Current, Extended)]
    [DataRow(Stale, Stale, Legacy)]
    [DataRow(Absent, Stale, Legacy)]
    [DataRow(Absent, Absent, Legacy)]
    public void Source_IsTheNewestWithACurrentHash(uint roundTrip, uint extended, string expected)
    {
        string markup = Markup(Saved(Create(roundTrip, extended).Load(), "timing"));

        foreach (string source in s_sources)
        {
            Assert.AreEqual(source == expected, markup.Contains(source, StringComparison.Ordinal), source);
        }
    }

    private static readonly string[] s_sources = [RoundTrip, Extended, Legacy];

    [TestMethod]
    [Requirement("FR-PPT-203")]
    [DataRow(LegacyAnimationMode.PreferExtendedTiming, RoundTrip)]
    [DataRow(LegacyAnimationMode.LegacyOnly, Legacy)]
    [DataRow(LegacyAnimationMode.Ignore, "none")]
    public void Mode_ChoosesTheSources(LegacyAnimationMode mode, string expected)
    {
        using var file = new MemoryStream(Create(Current, Current).ToFile());
        using Presentation presentation = PptPresentationLoader.Load(file, DocumentFormat.Ppt, new LoadOptions(), pptOptions: new PptLoadOptions { LegacyAnimation = mode });

        Assert.Contains(expected, Markup(Saved(presentation, "timing")));
    }

    [TestMethod]
    [Requirement("FR-PPT-203")]
    public void BrokenRoundTripPart_LeavesTheTree()
    {
        Assert.Contains(Extended, Markup(Saved(Create(Current, Current, part: "<p:tnLst>").Load(), "timing")));
    }

    [TestMethod]
    [Requirement("FR-PPT-203")]
    public void StaleTimingOfAShapeWithoutSettings_IsNotUsed()
    {
        // An older program took the animation away.
        Assert.AreEqual("none", Markup(Saved(Create(Current, Current, hasSettings: false, part: s_shapeEffect).Load(), "timing")));
    }

    [TestMethod]
    [Requirement("FR-PPT-203")]
    [DataRow(2050u, "<spTgt spid='2050'/>")]
    [DataRow(2051u, Extended)]
    public void RoundTripPart_NumbersTheShapesByTheLowBits(uint shapeId, string expected)
    {
        uint hash = RoundTripHashes.ComputeAnimationHash([(shapeId, SettingsBody(0x0A, 2))]);
        byte[] tree = Root(Node(ParallelNode, 3, null, null, PropertyList(Integer(0x09, 32), Integer(0x0B, 1), Integer(0x14, 1))));
        PptDeck deck = Deck(
            [Shape(shapeId, Settings(0x0A, 2))], Tag(tree), PptRecords.Atom(0x2B0D, PptRecords.U32(hash)), PptRecords.Atom(0x2B0B, TimingPart(s_shapeEffect)));

        Assert.Contains(expected, Markup(Saved(deck.Load(), "timing")));
    }

    private static readonly string s_shapeEffect =
        "<p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst><p:set><p:cBhvr><p:cTn id=\"2\" dur=\"1\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr>"
        + "<p:to><p:strVal val=\"visible\"/></p:to></p:set></p:childTnLst></p:cTn></p:par></p:tnLst>";
}
