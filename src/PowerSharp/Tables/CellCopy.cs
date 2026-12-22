// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.RichText;

namespace PowerSharp.Tables;

/// <summary>
/// Fills the cells that the structural edits make (spec 13 sections 6.7 and 6.8, FR-TBL-007, FR-TBL-109). The targets are new cells that are not in the table yet, so
/// filling them records nothing; the images that their preserved content refers to are recorded in the presentation of the table.
/// </summary>
internal static class CellCopy
{
    /// <summary>Gives a new cell the formatting of another one and an empty text body with its first-paragraph and end-of-paragraph defaults.</summary>
    internal static void Formatting(Table table, TableCell? source, TableCell target)
    {
        var body = new TextBody();
        if (source is not null)
        {
            CopyFormat(table, source, target);
            if (source.TextBody is { } text)
            {
                _ = body.InsertParagraph(0, text.Paragraphs[0].CreateEmptyWithSameFormatting());
                body.RemoveParagraphAt(1);
            }
        }

        ((ITextBodyOwner)target).SetTextBody(body);
    }

    /// <summary>Makes a new cell a copy of another one: text, formatting and preserved content. The identifier of the cell is not copied, as it names one cell.</summary>
    internal static void Full(Table table, TableCell source, TableCell target)
    {
        CopyFormat(table, source, target);
        PreservedPayload? preservedBody = source.PreservedTextBody;
        foreach (PreservedPayload payload in Payloads(source))
        {
            if (!ReferenceEquals(payload, preservedBody))
            {
                target.Preserved.Add(payload);
            }
        }

        CopyImages(table, source, target);
        if (source.TextBody is { } body)
        {
            TextBody copy = body.Clone();
            ((ITextBodyOwner)target).SetTextBody(copy);
            CopyTextImages(table, body, copy);
        }
        else if (preservedBody is not null)
        {
            target.PreservedTextBody = preservedBody;
        }
        else
        {
            ((ITextBodyOwner)target).SetTextBody(new TextBody());
        }
    }

    /// <summary>Records for a copy of a node the images that the preserved content of the node refers to (FR-IMG-047).</summary>
    internal static void CopyImages(Table table, ModelNode source, ModelNode copy)
    {
        _ = table.Presentation?.Images.CopyPreservedUsages(source, copy);
    }

    internal static IReadOnlyList<PreservedPayload> Payloads(ModelNode node)
    {
        return node.PreservedOrNull is { } content ? [.. content] : [];
    }

    private static void CopyFormat(Table table, TableCell source, TableCell target)
    {
        if (source.FormatOrNull is not { } format)
        {
            return;
        }

        CellFormat copy = target.Format;
        copy.CopyDeclaredFrom(format);
        foreach (PreservedPayload payload in Payloads(format))
        {
            copy.Preserved.Add(payload);
        }

        CellPropertiesMapping.CopyDetails(format, copy);
        CopyImages(table, format, copy);
    }

    private static void CopyTextImages(Table table, TextBody source, TextBody copy)
    {
        CopyImages(table, source, copy);
        for (int i = 0; i < source.Paragraphs.Count; i++)
        {
            Paragraph from = source.Paragraphs[i];
            Paragraph to = copy.Paragraphs[i];
            CopyImages(table, from, to);
            CopyImages(table, from.Properties, to.Properties);
            CopyImages(table, from.EndProperties, to.EndProperties);
        }
    }
}
