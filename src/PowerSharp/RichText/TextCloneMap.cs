// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;

namespace PowerSharp.RichText;

/// <summary>
/// What a clone of a text body or paragraph has to translate when the copy is going to another part or presentation than its
/// source (spec 01 section 6.4, T01.05.02, spec 11 section 6.6): the relationship IDs inside preserved payloads, and the slides and
/// custom shows that hyperlinks of text runs jump to. A clone made without a map (<see langword="null"/>, which is what the
/// public <c>Clone()</c> methods pass) copies everything as it is: payloads are shared, and a link keeps its target, so the copy is
/// right for a node that stays in the presentation of its source.
/// </summary>
/// <remarks>
/// The cloners of shapes (T09.08.06), slides (T07.14.01) and table cells pass one map for every text body they copy: the same
/// <see cref="RelationshipId"/> as the one they give <c>RelationshipReferenceRewriter</c> for the payloads of the shape, and the same
/// <see cref="Target"/> as the <c>mapTarget</c> they give <c>Shape.CopyHyperlinksFrom</c>.
/// </remarks>
internal sealed class TextCloneMap
{
    /// <summary>Initializes a map.</summary>
    /// <param name="relationshipId">
    /// Returns the ID the copy uses for a relationship ID of the source that a preserved payload records, or <see langword="null"/> to
    /// keep the ID. It is called once per recorded reference, in text order, for every payload of the cloned nodes.
    /// <see langword="null"/> keeps every ID.
    /// </param>
    /// <param name="target">
    /// Maps a slide or custom-show node that a hyperlink of the source jumps to onto the node of the copy, or onto <see langword="null"/>
    /// when it has none, in which case the link of the copy does nothing (FR-DOM-225). <see langword="null"/> keeps every target.
    /// </param>
    /// <param name="image">
    /// Maps an image that a picture bullet of the source draws (and an image that its blip names besides) onto the image of the copy, which is the same handle when the copy goes to the same presentation and its image collection
    /// holds the image otherwise, or onto <see langword="null"/> when the copy has none, in which case the copy declares no bullet. It is a pure function of its argument: it can be called more than once for one image.
    /// <see langword="null"/> keeps every image.
    /// </param>
    /// <param name="payload">Gives what the copy holds for a preserved payload, before its relationship IDs are translated. <see langword="null"/> keeps every payload.</param>
    internal TextCloneMap(Func<string, string?>? relationshipId = null, Func<ModelNode, ModelNode?>? target = null, Func<ImageReference, ImageReference?>? image = null, Func<PreservedPayload, PreservedPayload>? payload = null)
    {
        Payload = payload;
        RelationshipId = relationshipId;
        Target = target;
        Image = image;
    }

    /// <summary>Gets the translation of relationship IDs of preserved payloads, or <see langword="null"/> to keep them.</summary>
    internal Func<string, string?>? RelationshipId { get; }

    /// <summary>Gets the translation of slide and custom-show targets of hyperlinks, or <see langword="null"/> to keep them.</summary>
    internal Func<ModelNode, ModelNode?>? Target { get; }

    /// <summary>Gets the change of preserved payloads before their relationship IDs are translated, or <see langword="null"/> to keep them.</summary>
    internal Func<PreservedPayload, PreservedPayload>? Payload { get; }

    /// <summary>Gets the translation of the images of picture bullets, or <see langword="null"/> to keep them.</summary>
    internal Func<ImageReference, ImageReference?>? Image { get; }
}
