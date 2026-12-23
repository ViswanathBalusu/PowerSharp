// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.RichText;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;

[TestClass]
[Requirement("FR-TXT-423")]
public sealed class FormatTextOperationTests
{
    private static Presentation Apply(string json)
    {
        Presentation deck = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json(json));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.Message)));
        return deck;
    }

    private static Run[] Runs(Presentation deck, int paragraph)
    {
        return [.. TextOps.Body(deck).Paragraphs[paragraph].Items.Cast<Run>()];
    }

    [TestMethod]
    public void EveryMemberIsSet()
    {
        Presentation deck = Apply(
            """{ "ops": [ { "op": "formatText", "target": "@B/text/para:1", "format": { "size": 20, "bold": true, "italic": true, "underline": "double", "strike": "single", "caps": "all", "spacing": 1.5, "kerning": 12, "subscript": true, "font": "Contoso", "eastAsianFont": "East", "complexScriptFont": "Complex", "symbolFont": "Symbol", "color": "accent2", "highlight": "#FFFF00", "language": "fr-FR" } } ] }""");

        RunProperties set = Runs(deck, 1).Single().Properties;
        Assert.AreEqual(Length.FromPoints(20), set.Size);
        Assert.AreEqual((true, true, TextUnderline.Double, TextStrike.Single, TextCaps.All), (set.Bold, set.Italic, set.Underline, set.Strike, set.Caps));
        Assert.AreEqual((Length.FromPoints(1.5), Length.FromPoints(12), Ratio.FromPercent(-25), "fr-FR"), (set.Spacing, set.KerningMinSize, set.Baseline, set.Language));
        Assert.AreEqual(("Contoso", "East", "Complex", "Symbol"), (set.Latin!.Typeface, set.EastAsian!.Typeface, set.ComplexScript!.Typeface, set.Symbol!.Typeface));
        Assert.IsNotNull(set.Fill);
        Assert.IsNotNull(set.Highlight);
    }

    [TestMethod]
    public void RunsOfEqualFormattingAreJoinedUnlessNormalizeIsFalse()
    {
        const string Format = """ "format": { "bold": true, "italic": true } """;

        Assert.HasCount(1, Runs(Apply("{ \"ops\": [ { \"op\": \"formatText\", \"target\": \"@B/text/para:0\", " + Format + "} ] }"), 0));
        Assert.HasCount(2, Runs(Apply("{ \"ops\": [ { \"op\": \"formatText\", \"target\": \"@B/text/para:0\", \"normalize\": false, " + Format + "} ] }"), 0));
    }

    [TestMethod]
    public void ClearRemovesDeclaredValuesFromSeveralTargets()
    {
        Presentation deck = Apply(
            """{ "ops": [ { "op": "formatText", "targets": [ "@B/text/para:0@0..7", "@B/text/para:1" ], "format": { "clear": [ "size" ] } } ] }""");

        Assert.IsNull(Runs(deck, 0)[0].Properties.Size);
        Assert.IsNotNull(Runs(deck, 0)[^1].Properties.Size);
        Assert.IsNull(Runs(deck, 1)[0].Properties.Size);
    }
}
