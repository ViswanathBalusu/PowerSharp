// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>The modes of <see cref="PptxSaveOptions.MathFallback"/> (T19.04.03, SR-MTH-007, FR-MTH-213).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-007")]
[Requirement("FR-MTH-213")]
public sealed class MathFallbackModeTests
{
    private const string Formatted = "<a14:m><m:oMath xmlns:m=\"" + OmmlReadHarness.M + "\"><m:f><m:num><m:r><a:rPr lang=\"en-US\" sz=\"2400\" i=\"1\"><a:latin typeface=\"Cambria Math\"/></a:rPr><m:t>a</m:t></m:r></m:num>"
        + "<m:den><m:r><a:rPr lang=\"en-US\"/><m:t>b</m:t></m:r></m:den></m:f></m:oMath></a14:m>";

    [TestMethod]
    [DataRow(null)]
    [DataRow(MathFallbackPolicy.LinearText)]
    [DataRow(MathFallbackPolicy.Picture)]
    public void LinearText_IsTheShapeWithUnicodeMath_InTheFormattingOfTheMath(MathFallbackPolicy? policy)
    {
        const string Before = "<a:r><a:rPr lang=\"en-US\" b=\"1\"/><a:t>if </a:t></a:r>";
        using Presentation deck = MathDeck.Load(MathDeck.Shape(Before + Formatted), out _);
        deck.Slides[0].Name = "changed";
        var sink = new RecordingDiagnosticsSink();

        XElement block = MathDeck.Blocks(MathDeck.Save(deck, FakeMathSnapshots.Options(policy, sink: sink))).Single();

        MathDeck.AssertSame(
            MathDeck.Parse(MathDeck.Shape(Before + "<a:r><a:rPr lang=\"en-US\" sz=\"2400\" i=\"1\"><a:latin typeface=\"Cambria Math\"/></a:rPr><a:t>a/b</a:t></a:r>")),
            MathDeck.Fallback(block));
        Assert.AreEqual(1, sink.Codes.Count(static code => code.ToString() == "PS1908"));
    }

    [TestMethod]
    public void ChangedMath_GetsLinearText_InsteadOfItsOldPicture()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone), MathDeck.PictureFallback()), out _);
        MathDeck.Edit(MathDeck.Items(deck).Single());

        XElement fallback = MathDeck.Fallback(MathDeck.Blocks(MathDeck.Save(deck)).Single());

        Assert.IsEmpty(fallback.Descendants(MathDeck.A("blip")));
        Assert.AreEqual("c/b", string.Concat(fallback.Descendants(MathDeck.A("t")).Select(static text => text.Value)));
    }

    [TestMethod]
    public void AServiceWithoutAPicture_GivesLinearText()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Shape(MathDeck.Zone), out _);
        deck.Slides[0].Name = "changed";

        XElement fallback = MathDeck.Fallback(MathDeck.Blocks(MathDeck.Save(deck, FakeMathSnapshots.Options(MathFallbackPolicy.Picture, new FakeMathSnapshots([])))).Single());

        Assert.AreEqual("a/b", string.Concat(fallback.Descendants(MathDeck.A("t")).Select(static text => text.Value)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void None_WritesNoFallback_ForNewAndChangedMath(bool hadFallback)
    {
        using Presentation deck = MathDeck.Load(hadFallback ? MathDeck.Block(MathDeck.Shape(MathDeck.Zone), MathDeck.PictureFallback()) : MathDeck.Shape(MathDeck.Zone), out _);
        MathDeck.Edit(MathDeck.Items(deck).Single());

        XElement block = MathDeck.Blocks(MathDeck.Save(deck, FakeMathSnapshots.Options(MathFallbackPolicy.None))).Single();

        Assert.AreEqual("Choice", block.Elements().Single().Name.LocalName);
    }

    [TestMethod]
    public void ABlockWithoutAFallback_GetsOneWhenItsMathChanges()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone), null), out _);
        MathDeck.Edit(MathDeck.Items(deck).Single());

        XElement block = MathDeck.Blocks(MathDeck.Save(deck)).Single();

        Assert.HasCount(2, block.Elements());
        Assert.AreEqual("c/b", string.Concat(MathDeck.Fallback(block).Descendants(MathDeck.A("t")).Select(static text => text.Value)));
    }

    [TestMethod]
    public void MathThatWasNotRead_IsLeftOutOfTheLinearText()
    {
        const string Unread = "<a14:m><x:other/></a14:m>";
        using Presentation deck = MathDeck.Load(MathDeck.Block(MathDeck.Shape(MathDeck.Zone + Unread), MathDeck.PictureFallback()), out _);
        MathDeck.Edit(MathDeck.Items(deck).Single());

        XElement block = MathDeck.Blocks(MathDeck.Save(deck)).Single();

        Assert.HasCount(2, block.Elements().First().Descendants(XName.Get("m", OmmlReadHarness.A14)));
        Assert.IsEmpty(MathDeck.Fallback(block).Descendants(XName.Get("m", OmmlReadHarness.A14)));
    }

    [TestMethod]
    public void AnUndefinedPolicy_IsRejected()
    {
        using var deck = Presentation.Create();

        _ = Assert.Throws<ArgumentException>(() => MathDeck.Save(deck, FakeMathSnapshots.Options((MathFallbackPolicy)9)));
    }
}
