// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>Names and bytes of rewritten math (T19.03.03, SR-MTH-057, SR-MTH-058, FR-MTH-018).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-057")]
[Requirement("SR-MTH-058")]
public sealed class MathDeterminismTests
{
    [TestMethod]
    public void TheSameModel_GivesTheSameBytes()
    {
        byte[][] saves = [Save(), Save()];

        Assert.IsTrue(saves[0].AsSpan().SequenceEqual(saves[1]));

        static byte[] Save()
        {
            using Presentation deck = MathDeck.Load(MathDeck.Shape("<a14:m xmlns:m=\"" + OmmlReadHarness.M + "\" xmlns:w=\"" + OmmlReadHarness.W + "\">" + MathFixtures.Paragraph + "</a14:m>"), out _);
            MathDeck.Items(deck).Single().MarkContentEdited();
            deck.Slides[0].Name = "changed";
            return MathDeck.Save(deck);
        }
    }

    [TestMethod]
    public void MathReadWithOtherPrefixes_IsWrittenWithTheUsualOnes()
    {
        MathZone zone = OmmlReadHarness.ReadZone("<q:r xmlns:q=\"" + OmmlReadHarness.M + "\"><q:t>x</q:t></q:r>", out _);

        Assert.AreEqual("<m:oMath xmlns:m=\"" + OmmlReadHarness.M + "\"><m:r><m:t>x</m:t></m:r></m:oMath>", OmmlWriteHarness.WriteRaw(zone));
    }

    [TestMethod]
    public void AStrictDeck_HoldsStrictMath_WrittenOrKept()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone + MathDeck.Zone), MathDeck.PictureFallback()), out _);
        MathDeck.Items(deck)[0].MarkContentEdited();
        deck.Slides[0].Name = "changed";

        byte[] strict = MathDeck.Save(deck, new PowerSharp.SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });

        string slide = MathDeck.PartText(strict, "ppt/slides/slide1.xml");
        Assert.DoesNotContain(OmmlReadHarness.M, slide);
        Assert.Contains(OmmlReadHarness.MStrict, slide);
        using Presentation again = MathDeck.Load(strict, out _);
        Assert.HasCount(2, MathDeck.Items(again));
        Assert.IsTrue(MathDeck.Items(again).All(static item => ((MathZone)item.Content).Nodes.Single() is MathFraction));
    }
}
