// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Agent.DeckViewShapes;

/// <summary>A one-slide deck and the JSON of a shape in its view.</summary>
internal static class ShapeViews
{
    public static (Presentation Deck, Slide Slide) NewSlide()
    {
        var deck = Presentation.Create();
        return (deck, deck.Slides.Add(deck.Masters[0].Layouts[6]));
    }

    public static Rect2D Box(int x, int y, int cx, int cy)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(cx), Length.FromPoints(cy));
    }

    public static JsonElement Shape(Presentation deck, Shape shape, DetailLevel detail)
    {
        using var document = JsonDocument.Parse(deck.Describe(new DescribeOptions(detail)).ToJson());
        string reference = ElementRef.Of(shape).ToString();
        return Find(document.RootElement, reference)?.Clone() ?? throw new AssertFailedException("No node " + reference);
    }

    private static JsonElement? Find(JsonElement element, string reference)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("ref", out JsonElement found) && found.GetString() == reference && element.TryGetProperty("kind", out _))
            {
                return element;
            }

            foreach (JsonProperty member in element.EnumerateObject())
            {
                if (Find(member.Value, reference) is { } inner)
                {
                    return inner;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                if (Find(item, reference) is { } inner)
                {
                    return inner;
                }
            }
        }

        return null;
    }
}
