// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Reads;

/// <summary>Answers why text looks as it does (spec 11 FR-TXT-146): where each effective value comes from. It changes nothing.</summary>
public static class FormattingExplanation
{
    /// <summary>
    /// Returns the explanation of every effective value of a run, field or line break, of a paragraph, or of a text body, as
    /// <c>{"ref": ..., "properties": [...]}</c> where each entry is what <see cref="TextExplanationJson.Serialize"/> writes.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">The ref of a run, paragraph or text body, without a text range.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentException">The ref does not resolve, has a range, or addresses something without text formatting.</exception>
    public static string ExplainFormatting(this Presentation presentation, ElementRef reference)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(reference);
        if (reference.Range is not null)
        {
            throw new ArgumentException("A range can hold several formats; give the ref of a run, a paragraph or a text.", nameof(reference));
        }

        if (!RefResolver.Default.TryResolve(presentation, reference, out object? node, out RefError? error))
        {
            throw new ArgumentException("The ref " + reference + " does not resolve: " + error, nameof(reference));
        }

        var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("ref", reference.ToString());
            writer.WriteStartArray("properties");
            foreach (EffectiveExplanation explanation in Of(node, nameof(reference)))
            {
                writer.WriteRawValue(TextExplanationJson.Serialize(explanation));
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static List<EffectiveExplanation> Of(object node, string parameterName)
    {
        switch (node)
        {
            case Run run:
                return Of(run.GetEffective());
            case TextField field:
                return Of(field.GetEffective());
            case LineBreak lineBreak:
                return Of(lineBreak.GetEffective());
            case Paragraph paragraph:
                EffectiveParagraphProperties values = paragraph.GetEffective();
                var list = new List<EffectiveExplanation>();
                foreach (ParagraphProperty property in Enum.GetValues<ParagraphProperty>())
                {
                    list.Add(values.Explain(property));
                }

                return list;
            case TextBody body:
                EffectiveTextBodyProperties frame = body.GetEffective();
                var entries = new List<EffectiveExplanation>();
                foreach (TextBodyProperty property in Enum.GetValues<TextBodyProperty>())
                {
                    entries.Add(frame.Explain(property));
                }

                return entries;
            default:
                throw new ArgumentException("A " + node.GetType().Name + " has no text formatting; give the ref of a run, a paragraph or a text.", parameterName);
        }
    }

    private static List<EffectiveExplanation> Of(EffectiveRunProperties values)
    {
        var list = new List<EffectiveExplanation>();
        foreach (RunProperty property in Enum.GetValues<RunProperty>())
        {
            list.Add(values.Explain(property));
        }

        return list;
    }
}
