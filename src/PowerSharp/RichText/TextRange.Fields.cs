// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <content>Inserting fields (spec 11 FR-TXT-170 and FR-TXT-171).</content>
public readonly partial struct TextRange
{
    /// <summary>
    /// Inserts a field at an empty range, or in place of the text of the range. The field is formatted like the text it replaces, or like
    /// inserted text (spec 11 section 6.6.2), and its cached text is its value on the page at this moment. The range is stale afterwards.
    /// </summary>
    /// <param name="type">The field type.</param>
    /// <returns>The field.</returns>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The paragraph would exceed <c>Text.MaxItemsPerParagraph</c>; PS1111 is reported and nothing changes.</exception>
    public TextField InsertField(FieldType type)
    {
        TextBody body = Current();
        (int index, int offset) = Locate(body, Start);
        Paragraph paragraph = body.Paragraphs[index];
        ItemPlace place = RunSplitter.FindStart(paragraph, offset);
        RequireItemRoom(body, Length > 0 || place.Inside > 0 ? 2 : 1);
        RunProperties? replaced = Length > 0 && place.Index < paragraph.Items.Count ? RunSplitter.PropertiesOf(paragraph.Items[place.Index]) : null;

        var state = TextEditReadState.Of(body);
        using var batch = ChangeBatch.Begin(body);
        if (Length > 0)
        {
            Remove(body, null);
            place = RunSplitter.FindStart(paragraph, offset);
        }

        int at = place.Index;
        if (place.Inside > 0)
        {
            _ = paragraph.SplitRun(at, place.Inside, state);
            at++;
        }

        (RunProperties format, RunProperties source) = replaced is null ? TextEditing.FormatAt(paragraph, at) : (TextEditing.FormatOf(replaced), replaced);
        var field = new TextField(type, format);
        state.Copy(source, field.Properties);
        paragraph.AttachField(at, field);
        return field;
    }
}
