// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Omml;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// The limits of spec 19 section 8.2 (T19.22.01, FR-MTH-230): content of a deck beyond them is kept as it was read with PS1904 and the load goes on; code that builds or converts beyond them gets an exception
/// that names the limit. The limit of the layout, <c>Math.MaxAssemblyRepetitions</c>, is tested with the layout (<c>StretchyGlyphTests</c>).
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
        int[] expected = [64, 100_000, 10_000, 65_536, 1024 * 1024];

        CollectionAssert.AreEqual(expected, new[] { MathLimits.MaxNestingDepth, MathLimits.MaxNodesPerItem, MathLimits.MaxMatrixCells, MathLimits.MaxLatexLength, MathLimits.MaxMathMLLength });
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
        Assert.Contains("Math.MaxNestingDepth", error.Message);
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
        Assert.Contains("Math.MaxLatexLength", error.Message);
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
