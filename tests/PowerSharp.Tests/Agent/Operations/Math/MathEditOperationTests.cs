// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Text;

namespace PowerSharp.Tests.Agent.Operations.Equations;

[TestClass]
[Requirement("FR-MTH-403")]
public sealed class MathEditOperationTests
{
    [TestMethod]
    public void SetMath_ReplacesTheEquation_AndKeepsItsKindAndLook()
    {
        using Presentation deck = MathDecks.Deck();
        _ = MathDecks.Apply(deck, """{ "op": "setMathFormat", "target": "@B/text/para:3/math:0", "size": 30, "color": "#C00000", "font": "STIX Two Math", "justification": "right" }""");

        _ = MathDecks.Apply(deck, """{ "op": "setMath", "target": "@B/text/para:3/math:0", "latex": "\\sqrt{z}" }, { "op": "setMath", "target": "@B/text/para:0/math:1", "unicodeMath": "c" }""");

        MathItem display = MathDecks.At(deck, 3, 0);
        var root = (MathRadical)((MathParagraph)display.Content).Zones.Single().Nodes.Single();
        RunProperties format = ((MathRun)root.Base.Nodes.Single()).DrawingProperties!;
        Assert.AreEqual(MathJustification.Right, ((MathParagraph)display.Content).Justification);
        Assert.AreEqual(Length.FromPoints(30), format.Size);
        Assert.AreEqual("STIX Two Math", format.Latin!.Typeface);
        Assert.IsInstanceOfType<SolidFill>(format.Fill);
        Assert.IsFalse(MathDecks.At(deck, 0, 1).IsDisplay);
        Assert.AreEqual("c", MathDecks.At(deck, 0, 1).ToLatex());
    }

    [TestMethod]
    public void SetMath_WithTheLatexOfTheView_GoesThrough_AndWithAnotherItDoesNot()
    {
        using Presentation deck = MathDecks.Deck();
        string latex = MathDecks.At(deck, 3, 0).ToLatex();
        _ = MathDecks.Apply(deck, "{ \"op\": \"setMath\", \"target\": \"@B/text/para:3/math:0\", \"latex\": \"y\", \"expectLatex\": \"" + latex + "\" }");

        OpError error = MathDecks.Error("""{ "op": "setMath", "target": "@B/text/para:3/math:0", "latex": "y", "expectLatex": "E" }""", "PSA3802");
        StringAssert.EndsWith(error.JsonPointer, "/expectLatex", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DeleteMath_TakesTheIndexesBeforeTheOperation_AndKeepsTheParagraphs()
    {
        using Presentation deck = MathDecks.Deck();
        ApplyResult result = MathDecks.Apply(deck, """{ "op": "deleteMath", "targets": [ "@B/text/para:0/math:0", "@B/text/para:0/math:1", "@B/text/para:3/math:0" ] }""");

        TextBody body = TextOps.Body(deck);
        Assert.HasCount(3, result.Operations[0].Deleted);
        Assert.HasCount(4, body.Paragraphs);
        Assert.IsFalse(body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>().Any());
        Assert.AreEqual("Revenue grew", body.Paragraphs[0].Text);
    }

    [TestMethod]
    [Requirement("FR-MTH-404")]
    public void SetMathFormat_OfASlide_FormatsEveryEquation()
    {
        using Presentation deck = MathDecks.Deck();
        ApplyResult result = MathDecks.Apply(deck, """{ "op": "setMathFormat", "target": "@S", "size": 20, "bold": true, "justification": "left" }""");

        Assert.AreEqual(3, result.Operations[0].Data!.Value.GetProperty("formatted").GetInt32());
        foreach (MathItem item in TextOps.Body(deck).Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>())
        {
            MathZone zone = item.Content as MathZone ?? ((MathParagraph)item.Content).Zones[0];
            MathRun run = zone.Nodes.OfType<MathRun>().First();
            Assert.AreEqual(Length.FromPoints(20), run.DrawingProperties!.Size);
            Assert.IsTrue(run.DrawingProperties.Bold);
        }

        Assert.AreEqual(MathJustification.Left, ((MathParagraph)MathDecks.At(deck, 3, 0).Content).Justification);
    }

    [TestMethod]
    public void EveryEdit_CanBeUndone()
    {
        foreach (string operation in new[]
        {
            """{ "op": "setMath", "target": "@B/text/para:3/math:0", "latex": "y" }""",
            """{ "op": "deleteMath", "target": "@B/text/para:0/math:0" }""",
            """{ "op": "setMathFormat", "target": "@B", "size": 20, "justification": "left" }""",
            """{ "op": "convertMathToText", "target": "@B" }""",
            """{ "op": "setText", "target": "@B", "text": "a $x$ b $$y$$ c" }, { "op": "convertLatexText", "target": "@B" }""",
        })
        {
            using Presentation deck = MathDecks.Deck();
            _ = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);
            string before = MathDecks.Snapshot(deck);
            _ = MathDecks.Apply(deck, operation);
            string after = MathDecks.Snapshot(deck);

            Assert.AreNotEqual(before, after, operation);
            Assert.IsNotNull(deck.History!.Undo());
            Assert.AreEqual(before, MathDecks.Snapshot(deck), operation);
            Assert.IsNotNull(deck.History.Redo());
            Assert.AreEqual(after, MathDecks.Snapshot(deck), operation);
        }
    }
}
