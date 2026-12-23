// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>The deck and the checks that the tests of the shape operations share: three boxes A, B and C from back to front.</summary>
internal static class ShapeOps
{
    internal static OperationTestKit Kit { get; } = new(new OperationEngine(OperationRegistry.Core));

    internal static (ShapeDeck Deck, AutoShape A, AutoShape B, AutoShape C) Three()
    {
        var deck = new ShapeDeck();
        AutoShape a = Add(deck.Slide, new AutoShape { Name = "A" }, transform: Full(100, 200, 400, 100));
        AutoShape b = Add(deck.Slide, new AutoShape { Name = "B" }, transform: Full(1000, 500, 200, 300));
        AutoShape c = Add(deck.Slide, new AutoShape { Name = "C" }, transform: Full(2000, 900, 100, 100));
        // Created on first use; an operation that reads them must not count as a change.
        _ = deck.Master.Theme;
        _ = deck.Slide.Comments;
        _ = deck.Presentation.Images;
        return (deck, a, b, c);
    }

    internal static string Ref(Shape shape)
    {
        return ElementRef.Of(shape).ToString();
    }

    internal static string[] RefsOf(params Shape[] shapes)
    {
        return [.. shapes.Select(Ref)];
    }

    internal static string Order(ShapeDeck deck)
    {
        return string.Concat(deck.Slide.Shapes.Shapes.Select(static shape => shape.Name));
    }

    /// <summary>The order, names, transforms and locks of the shapes; the history that an undo leaves behind is not part of it.</summary>
    internal static string State(ShapeDeck deck)
    {
        return string.Join(";", deck.Slide.Shapes.Shapes.Select(static shape => shape.Name + " " + shape.Transform + " " + shape.Locks + " " + shape.DeclaredGeometry));
    }

    /// <summary>Runs the checks that every operation needs: dry run equal to the real run, one undo step, and a rejected batch without a trace.</summary>
    internal static void DryRunUndoAndRollback(Func<ShapeDeck, DeckOperation> operation, Action<ShapeDeck>? prepare = null)
    {
        ShapeDeck dry = Prepared();
        ShapeDeck real = Prepared();
        _ = Kit.DryRunEqualsRealRun(dry.Presentation, real.Presentation, ApplyOptions.Default, operation(real));

        ShapeDeck deck = Prepared();
        string before = State(deck);
        _ = Kit.Apply(deck.Presentation, operation(deck)).Applied();
        Assert.AreNotEqual(before, State(deck));
        Assert.IsNotNull(deck.Presentation.History!.Undo());
        Assert.AreEqual(before, State(deck));

        ShapeDeck rejected = Prepared();
        _ = Kit.RollsBack(rejected.Presentation, operation(rejected), new SetRotationOperation { Target = "slide:999/shape:1", Degrees = 1 });

        ShapeDeck Prepared()
        {
            (ShapeDeck made, _, _, _) = Three();
            prepare?.Invoke(made);
            return made;
        }
    }

    internal static OpError SingleError(ShapeDeck deck, DeckOperation operation)
    {
        ApplyResult result = Kit.RollsBack(deck.Presentation, operation).Result;
        Assert.AreEqual(1, result.Errors.Count, string.Join("; ", result.Errors));
        Assert.IsFalse(string.IsNullOrEmpty(result.Errors[0].Hint));
        return result.Errors[0];
    }
}
