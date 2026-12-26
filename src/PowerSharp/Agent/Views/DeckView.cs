// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// A deterministic description of a presentation for language models at one detail level (spec 38 section 5.1, FR-AIX-010): the deck
/// node with the fields of the registered contributors and every node below it, each carrying its ref, plus the deck version and ETag
/// that agents pass back as <c>ifMatchVersion</c> (FR-AIX-113).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ToJson"/> writes, in this order, <c>detail</c>, <c>layout</c> (<c>available</c> or <c>unavailable</c>, FR-AIX-213),
/// <c>deck</c>, then the volatile <c>version</c> and <c>etag</c> last, so that an edit changes the end of the text and earlier output stays
/// a stable prompt prefix (FR-AIX-112). A view is immutable, holds no reference to the model and is safe to share between threads.
/// </para>
/// </remarks>
public sealed class DeckView
{
    private static readonly Lazy<JsonTypeInfo<DeckView>> s_typeInfo = new(DeckViewJsonContext.CreateOutputTypeInfo);

    /// <summary>Creates a view; the describe pipeline is the only producer.</summary>
    /// <param name="detail">The detail level.</param>
    /// <param name="isLayoutAvailable">Whether a layout provider supplied the layout-derived fields.</param>
    /// <param name="deck">The deck node.</param>
    /// <param name="version">The presentation version the view shows.</param>
    /// <param name="etag">The entity tag of that version.</param>
    internal DeckView(DetailLevel detail, bool isLayoutAvailable, DeckViewNode deck, long version, string etag)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentException.ThrowIfNullOrEmpty(etag);
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        if (detail is < DetailLevel.Outline or > DetailLevel.Full)
        {
            throw new ArgumentOutOfRangeException(nameof(detail), detail, "The value is not a defined detail level.");
        }

        Detail = detail;
        IsLayoutAvailable = isLayoutAvailable;
        Deck = deck;
        Version = version;
        ETag = etag;
    }

    /// <summary>Gets the detail level of the view.</summary>
    [JsonPropertyOrder(0)]
    public DetailLevel Detail { get; }

    /// <summary>
    /// Gets a value indicating whether a layout provider supplied the layout-derived fields (text overflow, chart element bounds, SmartArt
    /// node positions); without one those fields are omitted and the JSON says <c>"layout": "unavailable"</c> (FR-AIX-213).
    /// </summary>
    [JsonIgnore]
    public bool IsLayoutAvailable { get; }

    /// <summary>Gets the deck node, whose ref is <c>deck</c>.</summary>
    [JsonPropertyOrder(2)]
    public DeckViewNode Deck { get; }

    /// <summary>Gets the presentation version the view shows (<see cref="Presentation.Version"/>).</summary>
    [JsonPropertyOrder(3)]
    public long Version { get; }

    /// <summary>Gets the entity tag that combines the identity of the presentation and <see cref="Version"/> (spec 38 section 6.4).</summary>
    [JsonPropertyName("etag")]
    [JsonPropertyOrder(4)]
    public string ETag { get; }

    /// <summary>Gets the JSON token of <see cref="IsLayoutAvailable"/>.</summary>
    [JsonInclude]
    [JsonPropertyName("layout")]
    [JsonPropertyOrder(1)]
    internal string LayoutStatus => IsLayoutAvailable ? "available" : "unavailable";

    /// <summary>
    /// Writes the view as a compact outline for a prompt (spec 38 sections 5.1 and 5.4): refs in brackets, and every string of the document inside
    /// <c>&lt;document_content&gt;</c> tags with <c>&lt;</c>, control and bidirectional characters escaped.
    /// </summary>
    /// <returns>The text; the same view gives the same text.</returns>
    public string ToPromptText()
    {
        return PromptTextWriter.Write(this);
    }

    /// <summary>
    /// Returns the view as compact JSON through the source-generated <c>DeckViewJsonContext</c>. The same view always gives the same text,
    /// independent of culture and platform (FR-AIX-011).
    /// </summary>
    /// <returns>The JSON text.</returns>
    /// <remarks>
    /// Letters of every script are written as they are; control characters, bidirectional formatting characters, characters outside the
    /// Basic Multilingual Plane and the HTML-sensitive characters <c>&lt; &gt; &amp; ' "</c> are written as <c>\u</c> escapes.
    /// </remarks>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, s_typeInfo.Value);
    }
}
