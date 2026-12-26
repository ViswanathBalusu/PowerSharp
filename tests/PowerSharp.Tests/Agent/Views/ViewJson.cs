// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>Reads members of the deck node of a described presentation.</summary>
internal static class ViewJson
{
    /// <summary>Gets a member of the deck node, or <see langword="null"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="detail">The level.</param>
    /// <param name="name">The member.</param>
    /// <returns>Its value.</returns>
    public static JsonElement? Member(Presentation presentation, DetailLevel detail, string name)
    {
        var root = JsonElement.Parse(presentation.Describe(new DescribeOptions(detail)).ToJson());
        JsonElement deck = root.TryGetProperty("deck", out JsonElement node) ? node : root;
        return deck.TryGetProperty(name, out JsonElement value) ? value : null;
    }

    /// <summary>Gets the values of a member that occurs anywhere under an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The member.</param>
    /// <returns>The values.</returns>
    public static IEnumerable<JsonElement> All(JsonElement element, string name)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Array => element.EnumerateArray().SelectMany(item => All(item, name)),
            JsonValueKind.Object => element.EnumerateObject().SelectMany(property => property.Name == name ? [property.Value] : All(property.Value, name)),
            _ => [],
        };
    }

    /// <summary>Saves a presentation and loads the file.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="format">The format.</param>
    /// <returns>The loaded presentation.</returns>
    public static Presentation Reload(Presentation presentation, DocumentFormat format)
    {
        using var file = new MemoryStream();
        presentation.Save(file, format);
        return ObjectDecks.Load(file.ToArray());
    }
}
