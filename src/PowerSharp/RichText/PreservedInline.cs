// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// Inline content of a paragraph that the model does not understand, kept verbatim at its position and written back unchanged:
/// an unknown element, an extension element, or an <c>mc:AlternateContent</c> block whose chosen branch is not understood (spec
/// 11 section 3.3, FR-TXT-013). It contributes U+FFFC to agent text (spec 11 section 6.5).
/// </summary>
/// <remarks>
/// Only format readers create preserved items. The content is immutable; a paragraph may remove the item or move it like any
/// other. Writers of the format named by <see cref="PreservedPayload.Format"/> re-emit it; writers of other formats drop it and
/// report it, as for every preserved payload (spec 01 section 6.4).
/// </remarks>
public sealed class PreservedInline : InlineItem
{
    /// <summary>Initializes a detached item that holds <paramref name="payload"/>. For readers.</summary>
    /// <param name="payload">The XML of the element exactly as read: an element or an alternate-content block.</param>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="payload"/> is binary, or is not an element or an alternate-content block.</exception>
    internal PreservedInline(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.IsBinary || payload.Kind is not (PreservedKind.Element or PreservedKind.AlternateContent))
        {
            throw new ArgumentException(
                "A preserved inline item holds the XML of an element or an alternate-content block, not " + payload + ".",
                nameof(payload));
        }

        Payload = payload;
    }

    /// <summary>Gets the content exactly as the reader found it.</summary>
    public PreservedPayload Payload { get; }

    /// <summary>Gets 1: preserved content contributes U+FFFC to agent text.</summary>
    public override int AgentLength => 1;

    /// <inheritdoc/>
    internal override string DiagnosticName => "PreservedInline";

    /// <inheritdoc/>
    internal override void AppendAgentText(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append(TextValidation.ObjectReplacement);
    }
}
