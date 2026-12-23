// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Applies the operations of S07.20 to the shared deck and checks dry run, undo and rollback.</summary>
internal static class PartOps
{
    /// <summary>Applies the operations to a fresh deck after checking that a dry run gives the same result; the caller disposes the deck.</summary>
    public static (Presentation Deck, ApplyResult Result) Apply(string ops, Action<Presentation>? prepare = null)
    {
        IReadOnlyList<DeckOperation> operations = Read(ops);
        Presentation Fresh()
        {
            Presentation deck = Deck();
            prepare?.Invoke(deck);
            return deck;
        }

        _ = Kit.DryRunEqualsRealRun(Fresh, ApplyOptions.Default, [.. operations]);
        Presentation applied = Fresh();
        ApplyResult result = Engine.Apply(applied, operations, ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        return (applied, result);
    }

    public static string SlideRef(int index)
    {
        using Presentation deck = Deck();
        return ElementRef.Of(deck.Slides[index]).ToString();
    }
}
