// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Carries the surfaces of the host as the A2UI extension of A2A says (FR-AGT-310, FR-AGT-311). A client gets one when it has activated the extension and its message says that it
/// can show one. The same question is next to it in the form of PowerSharp, so nobody needs a renderer.
/// </summary>
internal static class A2uiParts
{
    /// <summary>The extension.</summary>
    internal const string ExtensionUri = "https://a2ui.org/a2a-extension/a2ui/v1.0";

    /// <summary>The member of the metadata of a message in which a client says what it can show.</summary>
    internal const string Capabilities = "a2uiRendererCapabilities";

    /// <summary>The member of the metadata of a part that marks it as A2UI. Clients from before A2A 1.0 know no other mark.</summary>
    internal const string MimeType = "mimeType";

    private static readonly JsonElement s_mark = JsonElement.Parse("{\"" + MimeType + "\":\"" + A2uiSurface.MediaType + "\"}");

    private static readonly JsonElement s_parameters = JsonElement.Parse("{\"supportedCatalogIds\":[\"" + A2uiSurface.BasicCatalogId + "\"],\"acceptsInlineCatalogs\":false}");

    /// <summary>Gets what the Agent Card says of the extension.</summary>
    internal static WireExtension Extension { get; } = new(ExtensionUri, "Shows the questions of the agent as A2UI 1.0 surfaces.", Required: false, s_parameters);

    /// <summary>Tells whether the answer to a request may have surfaces. What a client said with an earlier message does not count.</summary>
    internal static bool IsWanted(HttpRequest http, InputMessage message)
    {
        return message.CanShowA2ui && A2AHeaders.ReadExtensions(http.Headers, [ExtensionUri]).Count > 0;
    }

    /// <summary>Reads whether a client can show the basic catalog. Whatever it says in another way than the extension does is no reason to refuse its message.</summary>
    internal static bool CanShow(JsonElement message)
    {
        return Member(message, "metadata") is { } metadata
            && Member(metadata, Capabilities) is { } versions
            && Member(versions, A2uiSurface.Version) is { } capabilities
            && capabilities.TryGetProperty("supportedCatalogIds"u8, out JsonElement catalogs)
            && catalogs.ValueKind == JsonValueKind.Array
            && catalogs.EnumerateArray().Any(static id => id.ValueKind == JsonValueKind.String && id.ValueEquals(A2uiSurface.BasicCatalogId));
    }

    /// <summary>Makes the part with a surface.</summary>
    internal static WirePart Write(A2uiSurface surface)
    {
        return new WirePart { Data = surface.Messages, MediaType = A2uiSurface.MediaType, Metadata = s_mark };
    }

    /// <summary>Reads the actions of a part.</summary>
    /// <param name="part">The part.</param>
    /// <param name="questions">The open questions of the task.</param>
    /// <exception cref="A2AException">The part is no list of messages.</exception>
    /// <exception cref="AgentHostException">A message is no action on one of the questions.</exception>
    internal static IEnumerable<InteractionResponse> Read(InputPart part, IReadOnlyList<Interaction> questions)
    {
        if (part.Value.ValueKind != JsonValueKind.Array || part.Value.GetArrayLength() == 0)
        {
            throw A2AError.InvalidParams.Because("The data of an A2UI part is a list of messages.", part.Field + ".data");
        }

        return part.Value.EnumerateArray().Select(message => A2uiSurface.ReadAction(message, questions));
    }

    /// <summary>Tells whether a part is A2UI, by either mark.</summary>
    internal static bool IsA2ui(InputPart part)
    {
        return part.Kind == PartKind.Data && (Is(part.MediaType) || Is(part.MimeType));
    }

    private static bool Is(string? mediaType)
    {
        return mediaType?.Split(';')[0].Trim().Equals(A2uiSurface.MediaType, StringComparison.OrdinalIgnoreCase) == true;
    }

    private static JsonElement? Member(JsonElement owner, string name)
    {
        return owner.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object ? value : null;
    }
}
