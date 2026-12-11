// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// Math content that the model does not understand, kept verbatim at its position among the nodes of a zone or an argument and written
/// back unchanged: an unknown OMML element, or an element of another namespace inside math (spec 19 section 3.3, FR-MTH-003,
/// FR-MTH-012, SR-MTH-011).
/// </summary>
/// <remarks>
/// <para>
/// Only format readers create preserved nodes. The node is opaque: it has no arguments and no control properties, and its
/// <see cref="Payload"/> is immutable, so editing code can move, remove or copy the node but never change what it holds. A zone or an
/// argument keeps the node at the position where the reader found it, so the content is re-emitted at that position. Unknown
/// attributes of known elements are not nodes; they are preserved payloads of the node that carries them (FR-MTH-012).
/// </para>
/// <para>
/// The node counts as one level of nesting (FR-MTH-008) whatever the payload holds, because the payload is not modelled. The XML
/// depth limit of the reader bounds what the payload can nest. Writers of the format named by <see cref="PreservedPayload.Format"/>
/// re-emit the node; writers of other formats drop it and report it, as for every preserved payload (spec 01 section 6.4).
/// </para>
/// </remarks>
public sealed class PreservedMathNode : MathNode
{
    /// <summary>Initializes a detached node that holds <paramref name="payload"/>. For readers.</summary>
    /// <param name="payload">The XML of the element exactly as read: an element or an alternate-content block.</param>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="payload"/> is binary, or is not an element or an alternate-content block.</exception>
    internal PreservedMathNode(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.IsBinary || payload.Kind is not (PreservedKind.Element or PreservedKind.AlternateContent))
        {
            throw new ArgumentException(
                "A preserved math node holds the XML of an element or an alternate-content block, not " + payload + ".",
                nameof(payload));
        }

        Payload = payload;
    }

    /// <summary>Gets the content exactly as the reader found it.</summary>
    public PreservedPayload Payload { get; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "PreservedMathNode";

    /// <inheritdoc/>
    internal override bool HasControlProperties => false;

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        // The content is opaque: the node owns no argument.
    }

    /// <summary>
    /// Creates a detached copy that holds the same payload (payloads are immutable, so the copy shares it) and the preserved content of
    /// this node (FR-MTH-009).
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    public override PreservedMathNode Clone()
    {
        var copy = new PreservedMathNode(Payload);
        CopyCommonTo(copy);
        return copy;
    }
}
