// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// Every element and property of Office Math through a load and a save of a whole deck, written from the model (T19.03.04, FR-MTH-015). The fixtures are in the form that the writer gives, so the text that comes
/// back is compared as it is; the decks of PowerPoint are in <see cref="MathCorpusTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-MTH-015")]
public sealed class MathRoundTripTests
{
    // Every element of CT_OMathPara and below in ECMA-376-1:2016 section 22.1.2, except m:ctrlPr and m:t inside others and the document properties of m:mathPr, which PresentationML does not use.
    private static readonly string[] s_elements =
    [
        "acc", "accPr", "aln", "alnScr", "argPr", "argSz", "bar", "barPr", "baseJc", "begChr", "borderBox", "borderBoxPr", "box", "boxPr", "brk", "cGp", "cGpRule", "chr", "count", "cSp", "ctrlPr", "d", "deg",
        "degHide", "den", "diff", "dPr", "e", "endChr", "eqArr", "eqArrPr", "f", "fName", "fPr", "func", "funcPr", "groupChr", "groupChrPr", "grow", "hideBot", "hideLeft", "hideRight", "hideTop", "jc", "lim",
        "limLoc", "limLow", "limLowPr", "limUpp", "limUppPr", "lit", "m", "maxDist", "mc", "mcJc", "mcPr", "mcs", "mPr", "mr", "nary", "naryPr", "noBreak", "nor", "num", "objDist", "oMath", "oMathPara",
        "oMathParaPr", "opEmu", "phant", "phantPr", "plcHide", "pos", "r", "rad", "radPr", "rPr", "rSp", "rSpRule", "scr", "sepChr", "show", "shp", "sPre", "sPrePr", "sSub", "sSubPr", "sSubSup", "sSubSupPr",
        "sSup", "sSupPr", "strikeBLTR", "strikeH", "strikeTLBR", "strikeV", "sty", "sub", "subHide", "sup", "supHide", "t", "transp", "type", "vertJc", "zeroAsc", "zeroDesc", "zeroWid",
    ];

    public static IEnumerable<string[]> Names => MathFixtures.Nodes.Keys.Select(static name => new[] { name });

    [TestMethod]
    public void TheFixtures_HaveEveryElement()
    {
        var found = MathDeck.Parse("<a14:m>" + MathFixtures.Paragraph + "</a14:m>").Descendants().Where(static element => element.Name.NamespaceName == OmmlReadHarness.M).Select(static element => element.Name.LocalName).ToHashSet();

        Assert.AreEqual(string.Empty, string.Join(' ', s_elements.Where(name => !found.Contains(name))));
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void ANode_ComesBackFromADeck(string name)
    {
        AssertRoundTrip("<m:oMath>" + MathFixtures.Nodes[name] + "</m:oMath>");
    }

    [TestMethod]
    public void AParagraphOfAllNodes_ComesBackFromADeck()
    {
        AssertRoundTrip(MathFixtures.Paragraph);
    }

    private static void AssertRoundTrip(string math)
    {
        string source = "<a14:m" + OmmlReadHarness.Declarations + ">" + math + "</a14:m>";
        using Presentation deck = MathDeck.Load(MathDeck.Shape(source), out _);
        MathItem item = MathDeck.Items(deck).Single();
        item.MarkContentEdited();
        Assert.IsNull(item.Xml);
        deck.Slides[0].Name = "changed";

        byte[] saved = MathDeck.Save(deck);

        var name = XName.Get("m", OmmlReadHarness.A14);
        MathDeck.AssertSame(MathDeck.Parse(source), MathDeck.Tree(saved).Descendants(name).Single());

        // And again, from what was saved.
        using Presentation read = MathDeck.Load(saved, out _);
        MathDeck.Items(read).Single().MarkContentEdited();
        read.Slides[0].Name = "changed again";
        MathDeck.AssertSame(MathDeck.Parse(source), MathDeck.Tree(MathDeck.Save(read)).Descendants(name).Single());
    }
}
