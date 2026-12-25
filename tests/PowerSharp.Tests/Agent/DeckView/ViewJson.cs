// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Shapes;
using PowerSharp.Tests.Agent.Operations.Formatting;

namespace PowerSharp.Tests.Agent.FormattingViews;

/// <summary>The deck of the formatting operations described, and one of its nodes as JSON.</summary>
internal static class ViewJson
{
    public static Presentation Deck(params string[] operations)
    {
        Presentation deck = FormatOps.Deck();
        foreach (string operation in operations)
        {
            ApplyResult result = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch(operation));
            Assert.IsEmpty(result.Errors, operation);
        }

        return deck;
    }

    public static JsonElement Node(Presentation deck, object node, DetailLevel detail = DetailLevel.Style)
    {
        DeckView view = deck.Describe(new DescribeOptions(detail));
        string reference = (node is Slide slide ? ElementRef.Of(slide) : ElementRef.Of((Shape)node)).ToString();
        using var document = JsonDocument.Parse(view.ToJson());
        return Find(document.RootElement, reference)?.Clone() ?? throw new AssertFailedException("No node " + reference + " in " + view.ToJson());
    }

    public static JsonElement Shape(Presentation deck, string name, DetailLevel detail = DetailLevel.Style)
    {
        return Node(deck, FormatOps.ShapeOf(deck, name), detail);
    }

    private static JsonElement? Find(JsonElement element, string reference)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("ref", out JsonElement found) && found.GetString() == reference)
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
