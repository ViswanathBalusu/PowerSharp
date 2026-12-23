// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Charts;

/// <summary>Puts the current parts of a label into its own text (T17.16.03, FR-CHR-083).</summary>
internal static class RichLabelBuilder
{
    /// <summary>Gets a copy of the text of a label in which each field for a part is a run with its text and the formatting of the field.</summary>
    /// <param name="rich">The text of the file; it is not changed.</param>
    /// <param name="label">What the label shows.</param>
    internal static TextBody Build(TextBody rich, DataLabelResolver label)
    {
        ArgumentNullException.ThrowIfNull(rich);
        TextBody body = rich.Clone();
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            for (int i = 0; i < paragraph.Items.Count; i++)
            {
                if (paragraph.Items[i] is TextField field && DataLabel.GetField(field.Type) is not null)
                {
                    paragraph.RemoveItemAt(i);
                    paragraph.InsertItem(i, new Run(label.GetFieldText(field), field.Properties));
                }
            }
        }

        return body;
    }
}
