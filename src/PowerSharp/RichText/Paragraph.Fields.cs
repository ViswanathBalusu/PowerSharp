// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <summary>Creating fields (spec 11 FR-TXT-011, FR-TXT-170 and FR-TXT-171).</summary>
public sealed partial class Paragraph
{
    /// <summary>
    /// Appends a field. When the paragraph belongs to a presentation the field gets the next GUID of its deterministic generator at once
    /// (FR-TXT-011), and on a page its cached text is its value at this moment (<see cref="TextField.Evaluate"/>); elsewhere it is empty.
    /// </summary>
    /// <param name="type">The field type, for example <see cref="FieldType.SlideNumber"/>.</param>
    /// <param name="properties">
    /// The run properties to copy, or <see langword="null"/> to format the field like text typed at the end of the paragraph. The field owns a copy.
    /// </param>
    /// <returns>The new field.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The paragraph has <c>Text.MaxItemsPerParagraph</c> items; PS1111 is reported and nothing changes.</exception>
    public TextField AppendField(FieldType type, RunProperties? properties = null)
    {
        RunProperties? source = null;
        if (properties is null)
        {
            (properties, source) = TextEditing.FormatAt(this, _items.Count);
        }

        var field = new TextField(type, properties);
        if (source is not null)
        {
            TextEditReadState.Of(Body).Copy(source, field.Properties);
        }

        AttachField(_items.Count, field);
        return field;
    }

    /// <summary>Attaches a new field and gives it its value, as one change. </summary>
    /// <param name="index">The position.</param>
    /// <param name="field">A detached field.</param>
    internal void AttachField(int index, TextField field)
    {
        using var batch = ChangeBatch.Begin(this);
        Attach(index, field);
        if (field.Type.Kind == FieldKind.Unknown)
        {
            return;
        }

        for (ModelNode? node = Parent; node is not null; node = node.Parent)
        {
            if (node is SlideBase page)
            {
                // A header or footer text can hold line breaks, which the text of a field cannot.
                string value = field.Evaluate(ContextOf(page, field.Type.Kind)).ReplaceLineEndings(" ").Replace('\v', ' ');
                if (value.Length > 0)
                {
                    field.CachedText = value;
                }

                return;
            }
        }
    }

    // FieldContext.For makes the header and footer view of the page, which only header and footer fields need: creating another field
    // leaves the page as it was.
    internal static FieldContext ContextOf(SlideBase page, FieldKind kind)
    {
        if (kind is FieldKind.Header or FieldKind.Footer)
        {
            return FieldContext.For(page);
        }

        Slide? slide = page as Slide ?? page.Parent as Slide;
        return new FieldContext { SlideNumber = slide is { Number: >= 0 and var number } ? number : null, TimeProvider = page.HomePresentation.TimeProvider };
    }
}
