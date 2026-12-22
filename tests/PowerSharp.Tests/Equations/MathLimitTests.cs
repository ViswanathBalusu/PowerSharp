// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.Formats.Pptx.Omml;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// The limits of spec 19 section 8.2 (T19.22.01, FR-MTH-230): content of a deck beyond them is kept as it was read with PS1904 and the load goes on; code that builds or converts beyond them gets an exception
/// that names the limit. The limit of the layout, <c>MathMaxAssemblyRepetitions</c>, is tested with the layout (<c>StretchyGlyphTests</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-230")]
public sealed class MathLimitTests
{
    private const string Run = "<m:r><m:t>x</m:t></m:r>";

    [TestMethod]
    public void TheLimits_AreThoseOfTheSpec()
    {
        int[] expected = [64, 100_000, 10_000, 65_536, 1024 * 1024, 1_000];
        ResourceLimits catalog = ResourceLimits.Server;

        CollectionAssert.AreEqual(
            expected,
            new[] { catalog.MathMaxNestingDepth, catalog.MathMaxNodesPerItem, catalog.MathMaxMatrixCells, catalog.MathMaxLatexLength, catalog.MathMaxMathMLLength, catalog.MathMaxAssemblyRepetitions });
        CollectionAssert.AreEqual(expected[..3], new[] { MathLimits.MaxNestingDepth, MathLimits.MaxNodesPerItem, MathLimits.MaxMatrixCells });
        Assert.AreEqual(Live(catalog.MathMaxLatexLength), Live(MathLimits.MaxLatexLength));
        Assert.AreEqual(catalog.MathMaxLatexLength, new LatexReadOptions().MaxLength);
        Assert.AreEqual(catalog.MathMaxMathMLLength, new MathMLReadOptions().MaxLength);
    }

    [TestMethod]
    public void Reader_AppliesTheLimitsOfTheLoad_WhenTheyAreLower()
    {
        ResourceLimits server = ResourceLimits.Server;
        const string Root = "<m:rad><m:deg/><m:e>" + Run + "</m:e></m:rad>";

        Assert.AreEqual(1, CountRead(Root, server with { MathMaxNestingDepth = 1, MathMaxNodesPerItem = 2 }));
        Assert.AreEqual(0, CountRead(Root, server with { MathMaxNodesPerItem = 1 }));
        Assert.AreEqual(0, CountRead("<m:rad><m:deg/><m:e>" + Root + "</m:e></m:rad>", server with { MathMaxNestingDepth = 1 }));
        Assert.AreEqual(0, CountRead("<m:m><m:mr><m:e/><m:e/></m:mr></m:m>", server with { MathMaxMatrixCells = 1 }));
        Assert.AreEqual(0, CountRead(string.Concat(Enumerable.Repeat("<m:r/>", 100_001)), server with { MathMaxNodesPerItem = int.MaxValue }), "The model holds no more.");
    }

    [TestMethod]
    public void Edit_NodesPerItem()
    {
        MathZone zone = FullZone(out MathRadical root);

        AssertRefused(() => zone.Add(MathBuilder.Text("x")));
        AssertRefused(() => zone.Insert(0, MathBuilder.Text("x")));
        AssertRefused(() => root.Base.Add(MathBuilder.Text("x")));
        AssertRefused(() => zone.Join(ZoneOf(1)));
        AssertRefused(() => zone.Delimit());
        Assert.HasCount(99_998, zone.Nodes);

        zone.RemoveAt(0);
        zone.Add(MathBuilder.Text("x"));
        AssertRefused(() => zone.Add(MathBuilder.Text("x")));
        MathZone copy = zone.Clone();
        AssertRefused(() => copy.Add(MathBuilder.Text("x")));
    }

    [TestMethod]
    public void Edit_NodesPerItem_CountsEveryZoneOfAParagraph()
    {
        var paragraph = new MathParagraph();
        MathZone first = paragraph.Zones[0];
        first.Add(MathBuilder.Text("x"));
        MathZone full = FullZone(out _);

        AssertRefused(() => paragraph.AddZone(full));
        first.Clear();
        paragraph.AddZone(full);
        AssertRefused(() => first.Add(MathBuilder.Text("x")));
        AssertRefused(() => paragraph.Clone().Zones[0].Add(MathBuilder.Text("x")));

        paragraph.RemoveZoneAt(1);
        first.Add(MathBuilder.Text("x"));
        AssertRefused(() => full.Add(MathBuilder.Text("x")));
    }

    [TestMethod]
    [DataRow(64, true)]
    [DataRow(65, false)]
    public void Reader_NestingDepth(int depth, bool isRead)
    {
        AssertRead(string.Concat(Enumerable.Repeat("<m:rad><m:deg/><m:e>", depth)) + Run + string.Concat(Enumerable.Repeat("</m:e></m:rad>", depth)), isRead);
    }

    [TestMethod]
    [DataRow(100_000, true)]
    [DataRow(100_001, false)]
    public void Reader_NodesPerItem(int count, bool isRead)
    {
        AssertRead(string.Concat(Enumerable.Repeat("<m:r/>", count)), isRead);
    }

    [TestMethod]
    [DataRow(100, true)]
    [DataRow(101, false)]
    public void Reader_MatrixCells(int rows, bool isRead)
    {
        AssertRead("<m:m>" + string.Concat(Enumerable.Repeat("<m:mr>" + string.Concat(Enumerable.Repeat("<m:e/>", 100)) + "</m:mr>", rows)) + "</m:m>", isRead);
    }

    [TestMethod]
    public void Builder_NestingDepth()
    {
        MathNode node = MathBuilder.Text("x");
        for (int i = 0; i < 64; i++)
        {
            node = MathBuilder.Sqrt(node);
        }

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Sqrt(node));
        Assert.Contains("MathMaxNestingDepth", error.Message);
    }

    [TestMethod]
    public void Builder_MatrixCells()
    {
        _ = new MathMatrix(100, 100);

        _ = Assert.Throws<ArgumentException>(static () => new MathMatrix(101, 100));
    }

    [TestMethod]
    public void Latex_Length()
    {
        Assert.IsNotNull(MathItem.FromLatex(new string('x', 65_536)));

        MathParseException error = Assert.ThrowsExactly<MathParseException>(static () => MathItem.FromLatex(new string('x', 65_537)));
        Assert.Contains("MathMaxLatexLength", error.Message);
    }

    // 100,000 nodes: 99,997 runs, and a radical in a radical with a run in it.
    private static MathZone FullZone(out MathRadical root)
    {
        MathZone zone = ZoneOf(99_997);
        root = MathBuilder.Sqrt(MathBuilder.Text("y"));
        MathRadical outer = MathBuilder.Sqrt(root);
        zone.Add(outer);
        return zone;
    }

    // Keeps the compiler from comparing two constants.
    private static int Live(int value)
    {
        return value;
    }

    private static MathZone ZoneOf(int count)
    {
        var zone = new MathZone();
        for (int i = 0; i < count; i++)
        {
            zone.Add(MathBuilder.Text("x"));
        }

        return zone;
    }

    private static void AssertRefused(Action edit)
    {
        Assert.Contains("MathMaxNodesPerItem", Assert.ThrowsExactly<InvalidOperationException>(edit).Message);
    }

    private static int CountRead(string nodes, ResourceLimits limits)
    {
        byte[] package = AreaDecks.BuildSlide(MathDeck.Shape("<a14:m><m:oMath xmlns:m=\"" + OmmlReadHarness.M + "\">" + nodes + "</m:oMath></a14:m>"));
        using var deck = Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Limits = limits });
        return MathDeck.Items(deck).Length;
    }

    // Loads a deck with the equation in front of a shape that must be read in any case, and saves it: what was not read comes back too.
    private static void AssertRead(string nodes, bool isRead)
    {
        string math = "<a14:m><m:oMath xmlns:m=\"" + OmmlReadHarness.M + "\">" + nodes + "</m:oMath></a14:m>";
        using Presentation deck = MathDeck.Load(MathDeck.Shape(math) + MathDeck.Shape(MathDeck.Zone, 3), out RecordingDiagnosticsSink sink);

        Assert.HasCount(isRead ? 2 : 1, MathDeck.Items(deck));
        Assert.AreEqual(isRead ? 0 : 1, sink.Codes.Count(static code => code.ToString() == "PS1904"));
        deck.Slides[0].Name = "changed";
        MathDeck.AssertSame(MathDeck.Parse(math), MathDeck.Tree(MathDeck.Save(deck)).Descendants(System.Xml.Linq.XName.Get("m", OmmlReadHarness.A14)).First());
    }
}
