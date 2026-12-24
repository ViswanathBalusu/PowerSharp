// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>
/// Checks what a client says that the person looks at (FR-AGT-071). A value that the schema does not allow ends the request; a ref that the deck does not have is dropped,
/// because the deck can have changed since the client sent it. What is left names elements of the deck and nothing else, so a client can put no words into the context.
/// </summary>
internal static class ClientStateValidator
{
    private const string Pointer = "/state/client";
    private const double MaxZoom = 100;

    /// <summary>Reads the <c>client</c> member and no other.</summary>
    /// <exception cref="AgentHostException">It has a value of the wrong kind (<c>PSA4110</c>).</exception>
    internal static ClientState? Read(JsonElement state)
    {
        if (state.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        if (state.ValueKind != JsonValueKind.Object)
        {
            throw HostErrors.Rejected("The state is a JSON object.", "/state");
        }

        if (!state.TryGetProperty("client"u8, out JsonElement client) || client.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        ClientState? read;
        try
        {
            read = client.Deserialize(AgentUiStateJsonContext.Default.ClientState);
        }
        catch (JsonException exception)
        {
            throw HostErrors.Rejected("The client member of the state does not match its schema.", Pointer, exception);
        }

        Validate(read);
        return read;
    }

    /// <summary>Checks the bounds of the schema.</summary>
    /// <exception cref="AgentHostException">A value is beyond them (<c>PSA4110</c>).</exception>
    internal static void Validate(ClientState? client)
    {
        if (client is null)
        {
            return;
        }

        if (client.Selection.Count > ClientState.MaxSelection)
        {
            throw HostErrors.Rejected("At most 100 elements can be selected.", Pointer + "/selection");
        }

        foreach (ElementRef? item in client.Selection)
        {
            if (item is null)
            {
                throw HostErrors.Rejected("A selected element has no ref.", Pointer + "/selection");
            }
        }

        if (client.View?.Zoom is { } zoom && !(zoom > 0 && zoom <= MaxZoom))
        {
            throw HostErrors.Rejected("The zoom is above 0 and at most 100.", Pointer + "/view/zoom");
        }
    }

    /// <summary>Gets the slide and the selected elements that the deck has. The caller has the lock of the deck.</summary>
    internal static (ElementRef? Slide, IReadOnlyList<ElementRef> Selection) Resolve(Presentation presentation, ClientState? client)
    {
        if (client is null)
        {
            return (null, []);
        }

        ElementRef? slide = client.CurrentSlide is { } current && RefResolver.Default.TryResolve(presentation, current, out object? node, out _) && node is Slide found
            ? ElementRef.Of(found)
            : null;
        var selection = new List<ElementRef>();
        foreach (ElementRef item in client.Selection)
        {
            if (!selection.Contains(item) && RefResolver.Default.TryResolve(presentation, item, out _, out _))
            {
                selection.Add(item);
            }
        }

        return (slide, selection);
    }
}
