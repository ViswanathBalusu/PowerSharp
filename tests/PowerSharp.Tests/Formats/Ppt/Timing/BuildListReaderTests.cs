// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using static PowerSharp.Tests.Formats.Ppt.Timing.TimeRecords;

namespace PowerSharp.Tests.Formats.Ppt.Timing;

/// <summary>The build list of a .ppt file (T22.14.02, FR-PPT-201), read from records written byte by byte.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BuildListReaderTests
{
    private const ushort ParagraphBuild = 0x2B08;
    private const ushort ChartBuild = 0x2B04;
    private const ushort DiagramBuild = 0x2B06;

    private static XElement? Load(params byte[][] builds)
    {
        byte[] effect = BehaviorNode(0xF131, 0xF13A, PptRecords.U32(1, 0), Target(), ["style.visibility"], null, String(1, "visible"));
        PptDeck deck = Deck([Shape()], Tag(Root(effect), Builds(builds)));
        XElement? list = Saved(deck.Load(), "bldLst");
        CollectionAssert.DoesNotContain(deck.Codes, "PS2215");
        return list;
    }

    // buildLevel, then fAnimBackground, fReverse, fUserSetAnimBackground and fAutomatic, then the delay.
    private static byte[] Paragraphs(uint kind, uint level, byte background, byte reverse, byte userSet, byte automatic, uint delay)
    {
        return PptRecords.Atom(0x2B09, [.. PptRecords.U32(kind, level), background, reverse, userSet, automatic, .. PptRecords.U32(delay)]);
    }

    [TestMethod]
    [Requirement("FR-PPT-201")]
    [DataRow(0u, 1u, (byte)0, (byte)0, (byte)0, (byte)0, "<bldP spid='2050' grpId='1' build='allAtOnce'/>")]
    [DataRow(1u, 1u, (byte)0, (byte)0, (byte)1, (byte)0, "<bldP spid='2050' grpId='1' build='p' autoUpdateAnimBg='0'/>")]
    [DataRow(1u, 2u, (byte)1, (byte)1, (byte)0, (byte)1, "<bldP spid='2050' grpId='1' build='p' bldLvl='2' animBg='1' rev='1' advAuto='1500'/>")]
    [DataRow(2u, 1u, (byte)0, (byte)0, (byte)0, (byte)0, "<bldP spid='2050' grpId='1' build='cust'/>")]
    [DataRow(3u, 1u, (byte)1, (byte)0, (byte)0, (byte)0, "<bldP spid='2050' grpId='1' animBg='1'/>")]
    public void ParagraphBuild_HasItsLevelAndFlags(uint kind, uint level, byte background, byte reverse, byte userSet, byte automatic, string expected)
    {
        XElement? list = Load(Build(ParagraphBuild, 1, ShapeId, 1, false, Paragraphs(kind, level, background, reverse, userSet, automatic, 1500)));

        Assert.AreEqual("<bldLst>" + expected + "</bldLst>", Markup(list));
    }

    [TestMethod]
    [Requirement("FR-PPT-201")]
    public void ParagraphBuild_HasTemplatesForItsLevels()
    {
        byte[] node = Node(ParallelNode, 3, null, null, PropertyList(Integer(0x09, 1), Integer(0x0A, 0), Integer(0x0B, 1), Integer(0x14, 1)));

        XElement? list = Load(Build(ParagraphBuild, 1, ShapeId, 0, false, Paragraphs(1, 1, 0, 0, 0, 0, 0), PptRecords.Atom(0x2B0A, PptRecords.U32(2)), node));

        Assert.AreEqual(
            "<bldLst><bldP spid='2050' grpId='0' build='p'><tmplLst><tmpl lvl='2'><tnLst><par><cTn fill='hold' presetID='1' presetSubtype='0' presetClass='entr' nodeType='clickEffect'/></par></tnLst>"
            + "</tmpl></tmplLst></bldP></bldLst>",
            Markup(list));
    }

    [TestMethod]
    [Requirement("FR-PPT-201")]
    [DataRow(0u, (byte)1, "<bldAsOne/>")]
    [DataRow(1u, (byte)1, "<bldSub><bldChart bld='series'/></bldSub>")]
    [DataRow(2u, (byte)1, "<bldSub><bldChart bld='category'/></bldSub>")]
    [DataRow(3u, (byte)0, "<bldSub><bldChart bld='seriesEl' animBg='0'/></bldSub>")]
    [DataRow(4u, (byte)1, "<bldSub><bldChart bld='categoryEl'/></bldSub>")]
    public void ChartBuild_HasItsParts(uint kind, byte background, string expected)
    {
        XElement? list = Load(Build(ChartBuild, 2, ShapeId, 0, true, PptRecords.Atom(0x2B05, [.. PptRecords.U32(kind), background, 0, 0, 0])));

        Assert.AreEqual("<bldLst><bldGraphic spid='2050' grpId='0' uiExpand='1'>" + expected + "</bldGraphic></bldLst>", Markup(list));
    }

    [TestMethod]
    [Requirement("FR-PPT-201")]
    public void DiagramBuild_HasItsKind()
    {
        XElement? list = Load(Build(DiagramBuild, 3, ShapeId, 0, false, PptRecords.Atom(0x2B07, PptRecords.U32(2))));

        Assert.AreEqual("<bldLst><bldDgm spid='2050' grpId='0' bld='depthByBranch'/></bldLst>", Markup(list));
    }

    [TestMethod]
    [Requirement("FR-PPT-201")]
    public void Build_WithoutItsShape_IsLeftOut()
    {
        Assert.AreEqual("none", Markup(Load(Build(ParagraphBuild, 1, 999, 0, false, Paragraphs(0, 1, 0, 0, 0, 0, 0)))));
    }

    [TestMethod]
    [Requirement("FR-PPT-201")]
    public void RealDeck_HasTheBuildsOfThePowerPointConversion()
    {
        TimingPairs.AssertEqual("ppt-animation-builds");
    }
}
