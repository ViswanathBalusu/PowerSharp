// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>
/// The operation <c>fitText</c> (T12.19.05). The long text has eight words of four characters with a space; its box is 60 pt high and 200 pt wide. A word is two
/// ems wide and a line one em high, so that at a size of s points a line takes (200 + s / 2) / (2.5 s) words, rounded down.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-454")]
public sealed class FitTextOperationTests
{
    [TestMethod]
    public void ShrinkFont_WritesTheLargestSizeThatFits()
    {
        using var deck = new FontOps();
        SetSize(deck.Long, 40);

        ApplyResult result = deck.Applied("""{ "op": "fitText", "target": "@Long", "mode": "shrinkFont" }""");

        double size = SizeOf(deck.Long);
        Assert.IsTrue(size is >= 10 and < 40, size.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual(size, result.Operations[0].Data!.Value.GetProperty("results")[0].GetProperty("fontSize").GetDouble(), 0.01);
        Assert.IsTrue(result.Operations[0].Data!.Value.GetProperty("results")[0].GetProperty("fits").GetBoolean());
        Assert.IsFalse(deck.Services.TextFit!.Measure(deck.Long.Parent!, default).Overflows);

        // Half a point more does not fit.
        SetSize(deck.Long, size + 0.5);
        Assert.IsTrue(deck.Services.TextFit.Measure(deck.Long.Parent!, default).Overflows);
    }

    [TestMethod]
    public void ShrinkFont_LeavesTextThatFits()
    {
        using var deck = new FontOps();
        SetSize(deck.Short, 12);

        _ = deck.Applied("""{ "op": "fitText", "target": "@Short", "mode": "shrinkFont" }""");
        Assert.AreEqual(12, SizeOf(deck.Short), 0.01);

        // With a largest size the text grows to it.
        _ = deck.Applied("""{ "op": "fitText", "target": "@Short", "mode": "shrinkFont", "maxSize": "14pt" }""");
        Assert.AreEqual(14, SizeOf(deck.Short), 0.01);
    }

    [TestMethod]
    [Requirement("FR-LYT-455")]
    public void TextThatDoesNotFitAtTheSmallestSize_GetsItAndAWarning()
    {
        using var deck = new FontOps();
        SetSize(deck.Long, 60);

        ApplyResult result = deck.Applied("""{ "op": "fitText", "target": "@Long", "mode": "shrinkFont", "minSize": "50pt" }""");

        Assert.AreEqual(50, SizeOf(deck.Long), 0.01);
        OperationDiagnostic warning = result.Operations[0].Diagnostics.Single(static d => d.Code == "PSA1207");
        StringAssert.Contains(warning.Message, "50 pt", System.StringComparison.Ordinal);
        Assert.IsFalse(string.IsNullOrEmpty(warning.Hint));
        Assert.IsFalse(result.Operations[0].Data!.Value.GetProperty("results")[0].GetProperty("fits").GetBoolean());
    }

    [TestMethod]
    public void Autofit_WritesTheScale()
    {
        using var deck = new FontOps();
        SetSize(deck.Long, 30);
        Ratio expected = deck.Services.TextFit!.Measure(deck.Long.Parent!, default).FontScale;
        Assert.IsTrue(expected < Ratio.One);

        _ = deck.Applied("""{ "op": "fitText", "targets": [ "@Long" ] }""");

        Assert.AreEqual(expected, ((Autofit.Normal)deck.Long.Properties.Autofit!).FontScale);
        Assert.AreEqual(30, SizeOf(deck.Long), 0.01);
    }

    private static double SizeOf(TextBody body)
    {
        return body.Paragraphs[0].Items.OfType<Run>().Select(static run => run.GetEffective().Size.ToPoints()).Distinct().Single();
    }

    private static void SetSize(TextBody body, double points)
    {
        Text.FitTestDeck.SetSize(body, points);
    }
}
