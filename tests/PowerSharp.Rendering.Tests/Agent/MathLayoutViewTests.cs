// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Equations;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>The field <c>mathLayout</c> of DeckView (spec 19 section 12.1, T19.18.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-400")]
public sealed class MathLayoutViewTests
{
    private static JsonElement[] Layout(FitTestDeck deck, DetailLevel detail = DetailLevel.Layout)
    {
        string json = deck.Presentation.Describe(new DescribeOptions(detail) { Contributors = RenderingDeckView.CreateContributors(deck.Fonts) }).ToJson();
        return [.. FontLintDeck.Members(json, "mathLayout").SelectMany(static list => list.EnumerateArray())];
    }

    private static void Append(TextBody body, string latex)
    {
        Paragraph paragraph = body.Paragraphs[0];
        paragraph.InsertItem(paragraph.Items.Count, MathItem.FromLatex(latex));
    }

    [TestMethod]
    public void Equation_HasItsMetricsAndFits()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("a ", width: 400, height: 100);
        Append(body, "x+y");

        JsonElement entry = Layout(deck).Single();

        StringAssert.EndsWith(entry.GetProperty("ref").GetString(), "/math:0", StringComparison.Ordinal);
        Paragraph paragraph = body.Paragraphs[0];
        InlineObjectMetrics expected = new MathInlineObjectProvider(deck.Fonts).Measure(paragraph.Items[^1], ((Run)paragraph.Items[0]).GetEffective());
        Assert.IsGreaterThan(0, entry.GetProperty("widthPt").GetDouble());
        Assert.AreEqual(expected.WidthPt, entry.GetProperty("widthPt").GetDouble(), 0.1);
        Assert.AreEqual(expected.AscentPt, entry.GetProperty("ascentPt").GetDouble(), 0.1);
        Assert.AreEqual(expected.DescentPt, entry.GetProperty("descentPt").GetDouble(), 0.1);
        Assert.IsFalse(entry.GetProperty("overflows").GetBoolean());
    }

    [TestMethod]
    public void EquationWiderThanTheBox_Overflows()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("a ", width: 40, height: 100);
        Append(body, "abcdefghijklmnop");

        Assert.IsTrue(Layout(deck).Single().GetProperty("overflows").GetBoolean());
    }

    [TestMethod]
    public void Field_IsAbsentWithoutEquationsAndBelowLayout()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("plain", width: 400);
        Assert.IsEmpty(Layout(deck));
        Append(body, "x");

        Assert.IsEmpty(Layout(deck, DetailLevel.Content));
    }
}
