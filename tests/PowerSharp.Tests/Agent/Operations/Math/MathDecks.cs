// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Tests.Agent.Operations.Text;

namespace PowerSharp.Tests.Agent.Operations.Equations;

/// <summary>The deck of <see cref="TextOps"/> with equations in <c>@B</c>: <c>a</c> and <c>b</c> in the first paragraph, and display math in a fourth.</summary>
internal static class MathDecks
{
    public const string Setup = """
        { "op": "insertMath", "target": "@B/text/para:0@12..12", "latex": "b" }, { "op": "insertMath", "target": "@B/text/para:0@8..8", "latex": "a" }, { "op": "insertMath", "target": "@B/text", "latex": "E=mc^2" }
        """;

    public static Presentation Deck()
    {
        Presentation deck = TextOps.Deck();
        _ = Apply(deck, Setup);
        return deck;
    }

    public static ApplyResult Apply(Presentation deck, string operations)
    {
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ " + operations + " ] }"));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        return result;
    }

    public static OpError Error(string operation, string code)
    {
        using Presentation deck = Deck();
        long version = deck.Version;
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ " + operation + " ] }"));
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(version, deck.Version);
        Assert.HasCount(1, result.Errors, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        Assert.AreEqual(code, result.Errors[0].Code, result.Errors[0].Message);
        Assert.IsFalse(string.IsNullOrEmpty(result.Errors[0].Hint), "The error has no hint.");
        return result.Errors[0];
    }

    public static MathItem At(Presentation deck, int paragraph, int index)
    {
        return TextOps.Body(deck).Paragraphs[paragraph].Items.OfType<MathItem>().ElementAt(index);
    }

    /// <summary>The text of <c>@B</c> with the MathML of its equations, which has their formatting too.</summary>
    public static string Snapshot(Presentation deck)
    {
        return string.Join("\n", TextOps.Body(deck).Paragraphs.Select(static paragraph => string.Join(" + ", paragraph.Items.Select(static item =>
            item is MathItem math ? math.ToMathML() + (math.Content as PowerSharp.Equations.MathParagraph)?.Justification : item.GetType().Name + ":" + (item as Run)?.Text))));
    }
}
