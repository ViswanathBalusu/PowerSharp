// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agent.TestKit;

/// <summary>Proves that a typed call and the operation that mirrors it leave the same presentation (FR-AIX-144).</summary>
public static class EquivalenceKit
{
    /// <summary>
    /// Makes two equal decks, calls the typed API on one, applies the operations to the other and asserts that both have the same state and
    /// that the state changed, so that two calls that do nothing do not pass.
    /// </summary>
    /// <typeparam name="TDeck">What the test builds: the presentation and the nodes it names.</typeparam>
    /// <param name="createDeck">Makes a deck, the same one every time. Leave history off: the engine records a batch as one step, typed calls one step each.</param>
    /// <param name="presentation">Gets the presentation of a deck.</param>
    /// <param name="typed">Makes the change with the typed API.</param>
    /// <param name="operations">The operations that mirror the typed calls on a deck.</param>
    /// <param name="engine">The engine that applies them.</param>
    /// <param name="snapshot">What is compared; the whole state by default (<see cref="DeckStateDump"/>).</param>
    /// <returns>The result of the operations.</returns>
    public static ApplyResult AssertEquivalent<TDeck>(
        Func<TDeck> createDeck,
        Func<TDeck, Presentation> presentation,
        Action<TDeck> typed,
        Func<TDeck, DeckOperation[]> operations,
        OperationEngine engine,
        Func<Presentation, string>? snapshot = null)
    {
        ArgumentNullException.ThrowIfNull(createDeck);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(typed);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(engine);
        Func<Presentation, string> read = snapshot ?? (static deck => new DeckStateDump().Dump(deck));
        TDeck direct = createDeck();
        TDeck engined = createDeck();
        string before = read(presentation(direct));
        typed(direct);
        ApplyResult result = engine.Apply(presentation(engined), operations(engined), new ApplyOptions(Lint: false));
        Assert.IsTrue(result.Succeeded, "The operations were not applied: " + string.Join("; ", result.Errors));
        string after = read(presentation(direct));
        Assert.AreNotEqual(before, after, "The typed call changed nothing.");
        DeckStateDump.AssertSame(after, read(presentation(engined)), "The typed call and the operations differ.");
        return result;
    }
}
