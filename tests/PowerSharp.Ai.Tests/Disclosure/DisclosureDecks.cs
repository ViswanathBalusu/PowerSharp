// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Ai.Tests.Disclosure;

/// <summary>Options with a clock that stands still.</summary>
internal sealed record DisclosureOptionsOfTests : AiFeatureOptions
{
    public DisclosureOptionsOfTests()
    {
        TimeProvider = new StandingClock();
    }

    private sealed class StandingClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return DisclosureDecks.Time;
        }
    }
}

/// <summary>A deck with one text box, and a change of it.</summary>
internal static class DisclosureDecks
{
    public const string ShapeName = "Before";

    public static readonly DateTimeOffset Time = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    public static Presentation Create()
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.Zero, Length.Zero, Length.FromInches(2), Length.FromInches(1)), "Text").Name = ShapeName;
        return deck;
    }

    public static Shape ShapeOf(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes[^1];
    }

    public static IEnumerable<AiChange> Rename(Presentation deck)
    {
        Shape shape = ShapeOf(deck);
        shape.Name = "After";
        return [new AiChange(ElementRef.Of(shape), AiChangeKind.Edited)];
    }
}
