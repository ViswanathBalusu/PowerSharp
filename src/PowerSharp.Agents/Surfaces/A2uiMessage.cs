// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Collections.Generic;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.Agents;

/// <summary>
/// A form or a report as A2UI 1.0 messages (FR-AGT-300), for a front end that shows them with any renderer of A2UI. The host makes it by itself: the same input gives the same bytes,
/// and no model writes any of it. What comes from a deck, a file or a model is only in the data of the surface, never in its structure (FR-AGT-302).
/// </summary>
/// <param name="SurfaceId">The ID of the surface: that of the interaction when it asks something.</param>
/// <param name="InteractionId">The interaction that the surface asks, or <see langword="null"/> for a report.</param>
/// <param name="Messages">The messages, as an array.</param>
/// <param name="PlainText">What the surface says, as plain text. Send it with the surface, for those who do not see one (FR-AGT-304).</param>
public sealed record A2uiSurface(string SurfaceId, string? InteractionId, JsonElement Messages, string PlainText)
{
    /// <summary>The ID of the basic catalog. A surface has no component of another one.</summary>
    public const string BasicCatalogId = "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json";

    /// <summary>The media type of A2UI messages.</summary>
    public const string MediaType = "application/a2ui+json";

    /// <summary>The version of A2UI, which every message names.</summary>
    public static string Version => "1.0";

    /// <summary>Makes the form for a question of the host.</summary>
    /// <param name="interaction">The question.</param>
    /// <returns>The surface.</returns>
    public static A2uiSurface OfInteraction(Interaction interaction)
    {
        System.ArgumentNullException.ThrowIfNull(interaction);
        return InteractionSurfaces.Create(interaction);
    }

    /// <summary>Makes the report of the lint findings of a deck.</summary>
    /// <param name="surfaceId">The ID that the surface gets.</param>
    /// <param name="lint">The findings, as the shared state has them.</param>
    /// <returns>The surface, which asks nothing.</returns>
    public static A2uiSurface OfLint(string surfaceId, LintSummary lint)
    {
        System.ArgumentException.ThrowIfNullOrEmpty(surfaceId);
        System.ArgumentNullException.ThrowIfNull(lint);
        return ReportSurfaces.Lint(surfaceId, lint);
    }

    /// <summary>Makes the preview of an outline.</summary>
    /// <param name="surfaceId">The ID that the surface gets.</param>
    /// <param name="outline">The outline: JSON of the schema <c>deck-outline</c>.</param>
    /// <returns>The surface, which asks nothing.</returns>
    public static A2uiSurface OfOutline(string surfaceId, JsonElement outline)
    {
        System.ArgumentException.ThrowIfNullOrEmpty(surfaceId);
        return ReportSurfaces.Outline(surfaceId, outline);
    }

    /// <summary>Makes the report that a file is ready. It has no address: every door gives files out in its own way.</summary>
    /// <param name="artifact">The file. Its ID is that of the surface.</param>
    /// <returns>The surface, which asks nothing.</returns>
    public static A2uiSurface OfExport(ArtifactSummary artifact)
    {
        System.ArgumentNullException.ThrowIfNull(artifact);
        return ReportSurfaces.Export(artifact);
    }

    /// <summary>
    /// Makes the answer to a question of what a renderer sends when a person presses a button of its surface (FR-AGT-303). The host checks the answer after that like every other
    /// one: whether the question is open, whose it is and whether the values fit.
    /// </summary>
    /// <param name="message">The A2UI message, which nobody has checked.</param>
    /// <param name="open">The open questions of the run that the message is for.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="AgentHostException">The message is no action of a surface of the host (<c>PSA4106</c>), or its question is not among the open ones (<c>PSA4104</c>).</exception>
    public static InteractionResponse ReadAction(JsonElement message, IReadOnlyList<Interaction> open)
    {
        System.ArgumentNullException.ThrowIfNull(open);
        return SurfaceActionConverter.Convert(message, open);
    }

    /// <summary>
    /// Makes the values of a form what the schema of the answer wants. A renderer has a number as text and a choice as a list. Everything that this does not know stays as it is, for
    /// the check of the host to refuse.
    /// </summary>
    /// <param name="interaction">The question.</param>
    /// <param name="response">The <c>response</c> of the action.</param>
    /// <returns>The payload of the answer.</returns>
    public static JsonElement ReadResponse(Interaction interaction, JsonElement response)
    {
        System.ArgumentNullException.ThrowIfNull(interaction);
        return SurfaceActionConverter.ReadValues(interaction, response);
    }
}

/// <summary>The names in A2UI messages, and how they are written.</summary>
internal static class A2uiMessage
{
    /// <summary>The action that answers a question.</summary>
    internal const string Resolve = "powersharp.resolve";

    /// <summary>The action that closes a question without an answer.</summary>
    internal const string Cancel = "powersharp.cancel";

    /// <summary>The member of the context of an action with the ID of the question.</summary>
    internal const string InteractionId = "interactionId";

    /// <summary>The member of the context of an action with the answer.</summary>
    internal const string Response = "response";

    // Words of a deck are escaped as in the shared state.
    private static readonly JsonWriterOptions s_options = new() { Encoder = Encoder, MaxDepth = InteractionJson.MaxDepth };

    private static JavaScriptEncoder Encoder => AgentUiStateJson.Encoder;

    /// <summary>Gets JSON as an element.</summary>
    internal static JsonElement ToElement(JsonNode node)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, s_options))
        {
            node.WriteTo(writer);
        }

        return JsonElement.Parse(buffer.WrittenSpan, new JsonDocumentOptions { MaxDepth = InteractionJson.MaxDepth });
    }
}
