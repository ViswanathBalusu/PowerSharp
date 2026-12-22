// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// What the reader keeps beside the property sets of a text body of a loaded deck, for the edits that copy a property set inside that body (FR-TXT-244): the extensions of
/// hyperlinks, which <see cref="Hyperlink"/> has no place for, and the texts of attributes whose value was clamped. For a body that was not read it copies nothing.
/// </summary>
internal readonly struct TextEditReadState
{
    private readonly TextBodyReadResult? _details;

    private TextEditReadState(TextBodyReadResult? details)
    {
        _details = details;
    }

    /// <summary>Finds what the reader kept for a body.</summary>
    /// <param name="body">The body that is edited, or <see langword="null"/> for a paragraph outside a body.</param>
    /// <returns>The state; empty for a body that was not read.</returns>
    public static TextEditReadState Of(TextBody? body)
    {
        return new TextEditReadState(body?.Parent switch
        {
            TableCell or PowerSharp.Charts.ChartElement => CellTextBodyMapping.GetDetails(body),
            SmartArtPoint point => point.TextDetails,
            Shape shape when shape.Presentation is { } presentation => PageShapeReaders.FindHome(presentation, shape)?.Readers.GetTextDetails(shape),
            _ => null,
        });
    }

    /// <summary>Gives a copy of run properties what was kept for the properties it was made from.</summary>
    /// <param name="source">The properties that were copied.</param>
    /// <param name="copy">The copy.</param>
    public void Copy(RunProperties source, RunProperties copy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(copy);
        TextValueForms.CopyOriginals(source, copy);

        // The result holds its nodes for as long as the deck lives, so only a copy that has something to keep is added.
        if (_details is { } details && details.HyperlinkExtensionsOf(source) is { ClickExtensions.IsDefaultOrEmpty: false } or { HoverExtensions.IsDefaultOrEmpty: false })
        {
            _details!.CopyNode(_details, source, copy);
        }
    }

    /// <summary>Gives a paragraph what was kept for the formatting that was copied from another one.</summary>
    /// <param name="source">The paragraph whose paragraph properties and end-of-paragraph run properties were copied.</param>
    /// <param name="copy">The paragraph that holds the copies.</param>
    public void CopyFormatting(Paragraph source, Paragraph copy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(copy);
        TextValueForms.CopyOriginals(source.Properties, copy.Properties);
        if (source.Properties.DefaultRunPropertiesOrNull is { } from && copy.Properties.DefaultRunPropertiesOrNull is { } to)
        {
            Copy(from, to);
        }

        Copy(source.EndProperties, copy.EndProperties);
    }
}
