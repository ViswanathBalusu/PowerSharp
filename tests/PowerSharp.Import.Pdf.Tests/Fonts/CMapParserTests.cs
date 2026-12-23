// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>CMap files (T31.12.01).</summary>
[TestClass]
[Requirement("FR-IMP-193")]
public sealed class CMapParserTests
{
    private const string Codespace = "1 begincodespacerange <0000> <FFFF> endcodespacerange ";

    [TestMethod]
    public void Parse_ReadsEverySection()
    {
        var context = new PdfOpenContext();

        CMap map = Parse(
            context,
            "%!PS-Adobe-3.0 Resource-CMap\n/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Test-V def /WMode 1 def\n"
                + "2 begincodespacerange <00> <80> <8140> <9FFC> endcodespacerange\n"
                + "1 begincidrange <20> <7e> 1 endcidrange 2 begincidchar <8140> 633 <80> 97 endcidchar\n"
                + "1 beginnotdefrange <00> <1f> 7 endnotdefrange 1 beginnotdefchar <7f> 8 endnotdefchar\n"
                + "2 beginbfchar <41> <0061> <42> <D83DDE00> endbfchar\n"
                + "3 beginbfrange <50> <52> <0070> <60> <61> [<00660066> /germandbls] <70> <71> <00410042> endbfrange\n"
                + "endcmap");

        Assert.AreEqual("Test-V", map.Name);
        Assert.IsTrue(map.IsVertical);
        Assert.AreEqual(1, Cid(map, 0x20, 1));
        Assert.AreEqual(95, Cid(map, 0x7E, 1));
        Assert.AreEqual(633, Cid(map, 0x8140, 2));
        Assert.AreEqual(97, Cid(map, 0x80, 1));
        Assert.AreEqual(-1, Cid(map, 0x20, 2));
        Assert.AreEqual(-1, Cid(map, 0x1F, 1));
        Assert.AreEqual(7, map.GetNotdefCid(new PdfCode(0x1F, 1)));
        Assert.AreEqual(8, map.GetNotdefCid(new PdfCode(0x7F, 1)));
        Assert.AreEqual(0, map.GetNotdefCid(new PdfCode(0x20, 1)));
        Assert.AreEqual("a", map.GetText(0x41, 1));
        Assert.AreEqual("\U0001F600", map.GetText(0x42, 1));
        Assert.AreEqual("r", map.GetText(0x52, 1));
        Assert.AreEqual("ff", map.GetText(0x60, 1));
        Assert.AreEqual("\u00DF", map.GetText(0x61, 1));
        Assert.AreEqual("AC", map.GetText(0x71, 1));
        Assert.IsNull(map.GetText(0x43, 1));
        Assert.AreEqual(0, context.Count("PS3104"));
    }

    // Later mappings win; the rest of the earlier range keeps its values.
    [TestMethod]
    [DataRow("<0010> <0030> 100 <0018> <0020> 500", 0x0F, -1)]
    [DataRow("<0010> <0030> 100 <0018> <0020> 500", 0x17, 107)]
    [DataRow("<0010> <0030> 100 <0018> <0020> 500", 0x18, 500)]
    [DataRow("<0010> <0030> 100 <0018> <0020> 500", 0x20, 508)]
    [DataRow("<0010> <0030> 100 <0018> <0020> 500", 0x21, 117)]
    [DataRow("<0010> <0030> 100 <0018> <0020> 500", 0x30, 132)]
    [DataRow("<0018> <0020> 500 <0010> <0030> 100", 0x18, 108)]
    [DataRow("<0010> <0020> 100 <0010> <0020> 200", 0x11, 201)]
    [DataRow("<0010> <0020> 100 <0005> <0012> 200 <0012> <0013> 300", 0x12, 300)]
    [DataRow("<0010> <0020> 100 <0005> <0012> 200 <0012> <0013> 300", 0x14, 104)]
    public void OverlappingRanges_TheLaterOneWins(string ranges, int code, int cid)
    {
        Assert.AreEqual(cid, Cid(Parse(new PdfOpenContext(), Codespace + "9 begincidrange " + ranges + " endcidrange"), code, 2));
    }

    // Compares the sweep with the definition, for many ranges with every kind of overlap.
    [TestMethod]
    public void OverlappingRanges_AgreeWithTheDefinition()
    {
        for (int round = 0; round < 50; round++)
        {
            System.Random random = TestRandom.CreateWithSeed(round);
            var builder = new RangeTable<int>.Builder();
            int[] expected = new int[256];
            System.Array.Fill(expected, -1);
            for (int i = 0; i < 40; i++)
            {
                int low = random.Next(256);
                int high = System.Math.Min(255, low + random.Next(40));
                builder.Add((ulong)low, (ulong)high, i);
                for (int key = low; key <= high; key++)
                {
                    expected[key] = (i * 1000) + key - low;
                }
            }

            RangeTable<int> table = builder.Build();
            for (int key = 0; key < 256; key++)
            {
                Assert.AreEqual(expected[key], table.TryGet((ulong)key, out int value, out ulong offset) ? (value * 1000) + (int)offset : -1);
            }

            Assert.IsLessThanOrEqualTo(80, table.Count);
        }
    }

    // Section 9.7.6.2 and 9.7.6.3: full matches, then the longest partial match, then the shortest codes.
    [TestMethod]
    [DataRow(new byte[] { 0x20, 0x81 }, 0x20u, 1, true)]
    [DataRow(new byte[] { 0x81, 0x40, 0x20 }, 0x8140u, 2, true)]
    [DataRow(new byte[] { 0x81, 0x20, 0x20 }, 0x8120u, 2, false)]
    [DataRow(new byte[] { 0x81 }, 0x81u, 1, false)]
    [DataRow(new byte[] { 0x8E, 0xA1, 0xA1, 0xA1, 0x20 }, 0x8EA1A1A1u, 4, true)]
    [DataRow(new byte[] { 0x8E, 0xA1, 0x20, 0xA1, 0x20 }, 0x8EA120A1u, 4, false)]
    [DataRow(new byte[] { 0xFF, 0xFF }, 0xFFu, 1, false)]
    public void ReadCode_FollowsTheCodespace(byte[] text, uint value, int length, bool isValid)
    {
        CMap map = Parse(new PdfOpenContext(), "3 begincodespacerange <00> <80> <8140> <8DFC> <8EA1A1A1> <8EA2FEFE> endcodespacerange 1 begincidrange <00> <80> 5 endcidrange");

        Assert.AreEqual(new PdfCode(value, length, isValid), map.ReadCode(text));
    }

    [TestMethod]
    public void UseCMap_AddsTheParent()
    {
        var context = new PdfOpenContext();
        CMap parent = Parse(context, "/WMode 1 def 1 begincodespacerange <00> <7F> endcodespacerange 1 begincidrange <00> <7F> 100 endcidrange");

        CMap map = CMapParser.Parse("/Base usecmap 1 begincidchar <41> 7 endcidchar"u8, context.Guard, context.Limits, name => name == "Base" ? parent : null);

        Assert.AreSame(parent, map.Parent);
        Assert.IsTrue(map.IsVertical);
        Assert.AreEqual(7, Cid(map, 0x41, 1));
        Assert.AreEqual(166, Cid(map, 0x42, 1));
        Assert.AreEqual(1, map.ReadCode([0x42, 0x42]).Length);
        Assert.AreEqual(0, context.Count("PS3104"));
        Assert.IsNull(Parse(context, "/Other usecmap").Parent);
        Assert.AreEqual(1, context.Count("PS3104"));
    }

    [TestMethod]
    [Requirement("FR-IMP-503")]
    public void UseCMap_LoopEnds()
    {
        using var fonts = new FontTestDocument(
            null,
            null,
            ("<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding 4 0 R /DescendantFonts [<< /Subtype /CIDFontType0 /BaseFont /Test /W [5 [250]] >>] >>", null),
            ("<< /UseCMap 5 0 R >>", Encoding.ASCII.GetBytes(Codespace + "1 begincidchar <0001> 5 endcidchar")),
            ("<< /UseCMap 4 0 R >>", Encoding.ASCII.GetBytes("1 begincidchar <0002> 6 endcidchar")));

        var font = (Type0Font)fonts.Get(3);

        Assert.AreEqual(5, Cid(font.Encoding, 1, 2));
        Assert.AreEqual(6, Cid(font.Encoding, 2, 2));
        Assert.AreEqual(2, font.Encoding.UseDepth);
        Assert.AreEqual(1, fonts.Document.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("1 begincidrange <0001> <0002> /name <0003> <0004> 9 endcidrange", 3, 9)]
    [DataRow("1 begincidrange <0005> <0002> 4 <0003> <0004> 9 endcidrange", 3, 9)]
    [DataRow("1 begincidrange <0005> <06> 4 <0003> <0004> 9 endcidrange", 3, 9)]
    [DataRow("1 begincidrange 12 <0003> <0004> 9 endcidrange", 3, 9)]
    [DataRow("1 begincidrange <0003> <0004> 70000 <0003> <0004> 9 endcidrange", 3, 9)]
    [DataRow("1 begincidrange <0003> <0004> 9 <0005>", 3, 9)]
    [DataRow("1 begincidrange <0000000003> 1 endcidrange 1 begincidchar <0003> 9 endcidchar", 3, 9)]
    public void DamagedMappings_AreDropped(string section, int code, int cid)
    {
        var context = new PdfOpenContext();

        CMap map = Parse(context, Codespace + section);

        Assert.AreEqual(cid, Cid(map, code, 2));
        Assert.IsGreaterThan(0, context.Count("PS3104"));
    }

    [TestMethod]
    public void MaxCMapRanges_IgnoresTheRest()
    {
        var context = new PdfOpenContext(new PdfImportLimits { MaxCMapRanges = 2 });

        CMap map = Parse(context, Codespace + "3 begincidchar <0001> 1 <0003> 3 <0005> 5 endcidchar 1 beginbfchar <0007> <0041> endbfchar");

        Assert.AreEqual(2, map.RangeCount);
        Assert.AreEqual(3, Cid(map, 3, 2));
        Assert.AreEqual(-1, Cid(map, 5, 2));
        Assert.AreEqual(1, context.Count("PS3119"));
    }

    [TestMethod]
    public void WithoutCodespace_TheMappingsTellTheLength()
    {
        Assert.AreEqual(1, Parse(new PdfOpenContext(), "1 beginbfchar <41> <0041> endbfchar").ReadCode([0x41, 0x41]).Length);
        Assert.AreEqual(2, Parse(new PdfOpenContext(), "nothing").ReadCode([0x41, 0x41]).Length);
    }

    private static CMap Parse(PdfOpenContext context, string text)
    {
        return CMapParser.Parse(Encoding.Latin1.GetBytes(text), context.Guard, context.Limits);
    }

    private static int Cid(CMap map, int code, int length)
    {
        return map.TryGetCid(new PdfCode((uint)code, length), out int cid) ? cid : -1;
    }
}
