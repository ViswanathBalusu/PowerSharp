// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Text;

namespace PowerSharp.Tests.Agent.Operations.Equations;

[TestClass]
[Requirement("FR-MTH-405")]
[Requirement("FR-MTH-077")]
public sealed class MathConversionOperationTests
{
    [TestMethod]
    [DataRow("Energy $E=mc^2$ of mass", "Energy |[E=mc^{2}]| of mass")]
    [DataRow("$a$ and $b$", "[a]| and |[b]")]
    [DataRow("It costs $5 and $10", "It costs $5 and $10")]
    [DataRow("From $5 to 7$ a piece", "From |[5to7]| a piece")]
    [DataRow("US$ 5 or $ 6 $", "US$ 5 or $ 6 $")]
    [DataRow("Only \\$x\\$ here", "Only \\$x\\$ here")]
    [DataRow("$\\farc{a}{b}$ stays, $c$ does not", "$\\farc{a}{b}$ stays, |[c]| does not")]
    [DataRow("$$a+b$$", "[[a+b]]")]
    [DataRow("Before $$a+b$$ after $c$", "Before\n[[a+b]]\nafter |[c]")]
    [DataRow("$$a$$ $$b$$", "[[a]]\n[[b]]")]
    [DataRow("$$$$ and $$", "$$$$ and $$")]
    public void ConvertLatexText_ConvertsWhatIsLatex(string text, string expected)
    {
        using Presentation deck = TextOps.Deck();
        TextBody body = TextOps.Body(deck);
        while (body.Paragraphs.Count > 1)
        {
            body.RemoveParagraphAt(1);
        }

        body.Paragraphs[0].Text = text;
        _ = body.ConvertLatexText();

        Assert.AreEqual(expected, Show(body));
        _ = body.ConvertLatexText();
        Assert.AreEqual(expected, Show(body));
    }

    [TestMethod]
    public void ConvertLatexText_TakesTheKindsThatAreAskedFor()
    {
        const string Text = """{ "op": "setText", "target": "@B", "text": "$a$ and $$b$$" }, """;
        using Presentation inline = TextOps.Deck();
        using Presentation display = TextOps.Deck();
        _ = MathDecks.Apply(inline, Text + """{ "op": "convertLatexText", "target": "@B", "display": false }""");
        _ = MathDecks.Apply(display, Text + """{ "op": "convertLatexText", "target": "@B", "inline": false }""");

        Assert.AreEqual("[a]| and $$b$$", Show(TextOps.Body(inline)));
        Assert.AreEqual("$a$ and\n[[b]]", Show(TextOps.Body(display)));
    }

    [TestMethod]
    public void ConvertLatexText_GoesOverRuns_AndTakesTheSizeOfTheText()
    {
        using Presentation deck = TextOps.Deck();
        Paragraph paragraph = TextOps.Body(deck).Paragraphs[0];
        ((Run)paragraph.Items[0]).Text = "Revenue $x";
        ((Run)paragraph.Items[1]).Text = "^2$ grew";

        LatexTextResult result = paragraph.ConvertLatexText();

        Assert.AreEqual("x^{2}", result.Converted.Single().ToLatex());
        CollectionAssert.AreEqual(new[] { "Revenue ", null, " grew" }, paragraph.Items.Select(static item => (item as Run)?.Text).ToArray());
        var script = (MathSuperscript)((MathZone)((MathItem)paragraph.Items[1]).Content).Nodes.Single();
        Assert.AreEqual(Length.FromPoints(24), ((MathRun)script.Base.Nodes.Single()).DrawingProperties!.Size);
    }

    [TestMethod]
    public void ConvertLatexText_ReportsWhatItMade_AndWhatItCannotRead()
    {
        using Presentation deck = TextOps.Deck();
        ApplyResult result = MathDecks.Apply(
            deck, """{ "op": "setText", "target": "@B", "text": "$a$ and $\\farc{b}$, then $$c$$ and $\\nope$" }, { "op": "convertLatexText", "target": "@B" }""");

        JsonElement data = result.Operations[1].Data!.Value;
        Assert.AreEqual(2, data.GetProperty("converted").GetInt32());
        Assert.AreEqual(2, data.GetProperty("failed").GetInt32());
        CollectionAssert.AreEqual(
            new[] { TextOps.Json("@B/text/para:0/math:0"), TextOps.Json("@B/text/para:1/math:0") }, data.GetProperty("refs").EnumerateArray().Select(static item => item.GetString()).ToArray());
        foreach (JsonElement failure in data.GetProperty("failures").EnumerateArray())
        {
            // The ref is that of the span after the conversion: the text there can be replaced.
            string reference = failure.GetProperty("ref").GetString()!;
            string expected = JsonSerializer.Serialize(failure.GetProperty("text").GetString());
            _ = MathDecks.Apply(deck, "{ \"op\": \"setLanguage\", \"target\": \"" + reference + "\", \"language\": \"en-GB\", \"expectText\": " + expected + " }");
            Assert.IsFalse(string.IsNullOrEmpty(failure.GetProperty("message").GetString()));
        }
    }

    [TestMethod]
    public void ConvertLatexText_OfTheDeck_LeavesChartsAndSmartArtAlone()
    {
        using Presentation deck = TextOps.Deck();
        _ = MathDecks.Apply(deck, """
            { "op": "addSmartArt", "target": "@S", "bounds": { "x": "10%", "y": "10%", "width": "50%", "height": "50%" }, "nodes": [ { "text": "One $x$" } ] },
            { "op": "setText", "target": "@B", "text": "$x$" }
            """);

        ApplyResult result = MathDecks.Apply(deck, """{ "op": "convertLatexText" }""");

        Assert.AreEqual(1, result.Operations[0].Data!.Value.GetProperty("converted").GetInt32());
    }

    [TestMethod]
    [DataRow("", "a", "\U0001D44E")]
    [DataRow(", \"format\": \"latex\"", "a", "a")]
    public void ConvertMathToText_WritesTheNotation_InTheLookOfTheEquation(string format, string first, string expected)
    {
        using Presentation deck = MathDecks.Deck();
        Assert.AreEqual(first, MathDecks.At(deck, 0, 0).ToLatex());
        _ = MathDecks.Apply(deck, """{ "op": "setMathFormat", "target": "@B", "size": 30 }""");
        string text = MathPlainText.GetPlainText(MathDecks.At(deck, 0, 0).Content, format.Length == 0 ? MathTextMode.Linear : MathTextMode.Latex);

        ApplyResult result = MathDecks.Apply(deck, "{ \"op\": \"convertMathToText\", \"target\": \"@B/text/para:0/math:0\"" + format + " }");

        var run = (Run)TextOps.Body(deck).Paragraphs[0].Items[1];
        Assert.AreEqual(text, run.Text);
        Assert.IsTrue(run.Text == expected || run.Text == first, run.Text);
        Assert.AreEqual(Length.FromPoints(30), run.Properties.Size);
        Assert.AreEqual("Cambria Math", run.Properties.Latin!.Typeface);
        JsonElement entry = result.Operations[0].Data!.Value.GetProperty("texts").EnumerateArray().Single();
        Assert.AreEqual(text, entry.GetProperty("text").GetString());
    }

    [TestMethod]
    public void ConvertMathToText_OfTheDeck_LeavesNoEquation()
    {
        using Presentation deck = MathDecks.Deck();
        ApplyResult result = MathDecks.Apply(deck, """{ "op": "convertMathToText", "format": "latex" }""");

        Assert.AreEqual(3, result.Operations[0].Data!.Value.GetProperty("converted").GetInt32());
        Assert.AreEqual("Revenue agrewb", TextOps.Body(deck).Paragraphs[0].Text);
        Assert.AreEqual("E=mc^{2}", TextOps.Body(deck).Paragraphs[3].Text);
    }

    // Items with | between them and paragraphs on lines; [x] is an equation in the line, [[x]] display math.
    private static string Show(TextBody body)
    {
        return string.Join("\n", body.Paragraphs.Select(static paragraph => string.Join("|", paragraph.Items.Select(static item => item switch
        {
            MathItem { IsDisplay: true } math => "[[" + math.ToLatex() + "]]",
            MathItem math => "[" + math.ToLatex() + "]",
            Run run => run.Text,
            _ => "?",
        }))));
    }
}
