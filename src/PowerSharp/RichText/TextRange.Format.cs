// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <content>Formatting a range and clearing its formatting (spec 11 section 6.6.4, FR-TXT-235 and FR-TXT-236).</content>
public readonly partial struct TextRange
{
    /// <summary>
    /// Applies a patch to the runs, fields and line breaks of the range, and to the end-of-paragraph run properties of the paragraphs whose
    /// end the range covers. Runs are split at the ends of the range when the patch changes them; nothing outside the range changes and no runs
    /// are merged. An empty range changes nothing. The call is one change.
    /// </summary>
    /// <param name="patch">The change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="patch"/> or its <see cref="RunFormatPatch.Clear"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value of the patch is not one that the run properties accept; nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">Splitting would exceed <c>Text.MaxItemsPerParagraph</c>; PS1111 is reported and nothing changes.</exception>
    public void ApplyRunFormat(RunFormatPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        ArgumentNullException.ThrowIfNull(patch.Clear, nameof(patch));
        Format(properties => ApplyPatch(properties, patch));
    }

    /// <summary>
    /// Removes declared values from the runs, fields, line breaks and covered end-of-paragraph run properties of the range, so that they
    /// inherit again. Runs are split at the ends of the range when something is removed from them. An empty range changes nothing.
    /// </summary>
    /// <param name="properties">The properties to remove.</param>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A member is not a <see cref="RunProperty"/>.</exception>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">Splitting would exceed <c>Text.MaxItemsPerParagraph</c>; PS1111 is reported and nothing changes.</exception>
    public void ClearRunFormat(IReadOnlySet<RunProperty> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        Format(target => Clear(target, properties));
    }

    // Applies a patch to one set of run properties; also the bulk formatting of TextBody.Format.
    internal static void ApplyPatch(RunProperties target, RunFormatPatch patch)
    {
        Clear(target, patch.Clear);
        target.Size = patch.Size ?? target.Size;
        target.Bold = patch.Bold ?? target.Bold;
        target.Italic = patch.Italic ?? target.Italic;
        if (patch.Underline is { } underline)
        {
            target.Underline = underline;
        }

        if (patch.Strike is { } strike)
        {
            target.Strike = strike;
        }

        if (patch.Caps is { } caps)
        {
            target.Caps = caps;
        }

        target.Spacing = patch.Spacing ?? target.Spacing;
        target.KerningMinSize = patch.KerningMinSize ?? target.KerningMinSize;
        if (patch.Baseline is { } baseline)
        {
            target.Baseline = baseline;
        }

        target.Latin = patch.Latin ?? target.Latin;
        target.EastAsian = patch.EastAsian ?? target.EastAsian;
        target.ComplexScript = patch.ComplexScript ?? target.ComplexScript;
        target.Symbol = patch.Symbol ?? target.Symbol;
        target.Highlight = patch.Highlight ?? target.Highlight;
        if (patch.Language is { } language)
        {
            target.Language = language;
        }
    }

    private static void Clear(RunProperties target, IReadOnlySet<RunProperty> properties)
    {
        foreach (RunProperty property in properties)
        {
            ModelProperty.ThrowIfUndefined(property, nameof(properties));
        }

        // In the order of the enumeration, whatever the order of the set.
        foreach (RunProperty property in Enum.GetValues<RunProperty>())
        {
            if (!properties.Contains(property))
            {
                continue;
            }

            switch (property)
            {
                case RunProperty.Size:
                    target.Size = null;
                    break;
                case RunProperty.Bold:
                    target.Bold = null;
                    break;
                case RunProperty.Italic:
                    target.Italic = null;
                    break;
                case RunProperty.Underline:
                    target.Underline = null;
                    break;
                case RunProperty.Strike:
                    target.Strike = null;
                    break;
                case RunProperty.Caps:
                    target.Caps = null;
                    break;
                case RunProperty.Spacing:
                    target.Spacing = null;
                    break;
                case RunProperty.KerningMinSize:
                    target.KerningMinSize = null;
                    break;
                case RunProperty.Baseline:
                    target.Baseline = null;
                    break;
                case RunProperty.Language:
                    target.Language = null;
                    break;
                case RunProperty.AlternateLanguage:
                    target.AlternateLanguage = null;
                    break;
                case RunProperty.Latin:
                    target.Latin = null;
                    break;
                case RunProperty.EastAsian:
                    target.EastAsian = null;
                    break;
                case RunProperty.ComplexScript:
                    target.ComplexScript = null;
                    break;
                case RunProperty.Symbol:
                    target.Symbol = null;
                    break;
                case RunProperty.Highlight:
                    target.Highlight = null;
                    break;
                case RunProperty.ClickHyperlink:
                    target.ClickHyperlink = null;
                    break;
                case RunProperty.HoverHyperlink:
                    target.HoverHyperlink = null;
                    break;
                case RunProperty.RightToLeft:
                    target.RightToLeft = null;
                    break;
                case RunProperty.Kumimoji:
                    target.Kumimoji = null;
                    break;
                case RunProperty.NormalizeHeight:
                    target.NormalizeHeight = null;
                    break;
                case RunProperty.NoProof:
                    target.NoProof = null;
                    break;

                // These have no typed member yet (T11.28.01): their elements are preserved content.
                case RunProperty.Fill:
                    RemoveElements(target, "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill");
                    break;
                case RunProperty.Outline:
                    RemoveElements(target, "ln");
                    break;
                case RunProperty.Effects:
                    RemoveElements(target, "effectLst", "effectDag");
                    break;
                case RunProperty.UnderlineLine:
                    RemoveElements(target, "uLn", "uLnTx");
                    break;
                case RunProperty.UnderlineFill:
                    RemoveElements(target, "uFill", "uFillTx");
                    break;
                default:
                    throw new InvalidOperationException("The run property " + property + " cannot be cleared. Add it to TextRange.Clear.");
            }
        }
    }

    private static void RemoveElements(RunProperties target, params ReadOnlySpan<string> localNames)
    {
        if (target.PreservedOrNull is not { } preserved)
        {
            return;
        }

        for (int i = preserved.Count - 1; i >= 0; i--)
        {
            PreservedPayload payload = preserved[i];
            if (payload.Kind == PreservedKind.Element
                && string.Equals(payload.NamespaceUri, PptxNames.DrawingMl, StringComparison.Ordinal)
                && localNames.Contains(payload.LocalName))
            {
                preserved.RemoveAt(i);
            }
        }
    }

    // Changes the properties of everything in the range. The change is tried on a detached set first: it refuses invalid values before
    // anything changes, and tells which runs at the ends have to be split.
    private void Format(Action<RunProperties> change)
    {
        TextBody body = Current();
        change(new RunProperties());
        if (Length == 0)
        {
            return;
        }

        (int first, int from) = Locate(body, Start);
        (int last, int to) = Locate(body, End);
        ItemPlace start = RunSplitter.FindStart(body.Paragraphs[first], from);
        ItemPlace end = RunSplitter.FindEnd(body.Paragraphs[last], to);
        int atStart = Splits(body.Paragraphs[first], start);
        int atEnd = Splits(body.Paragraphs[last], end);
        TextLimits.RequireItemRoom(body.Paragraphs[first], first == last ? atStart + atEnd : atStart);
        TextLimits.RequireItemRoom(body.Paragraphs[last], atEnd);

        bool toTextEnd = End == AgentText.GetLength(body);
        var state = TextEditReadState.Of(body);
        using var batch = ChangeBatch.Begin(body);
        for (int k = first; k <= last; k++)
        {
            Paragraph paragraph = body.Paragraphs[k];
            int length = AgentText.GetLength(paragraph);
            int low = k == first ? from : 0;
            int high = k == last ? to : length;
            int index = 0;
            int stop = 0;
            if (low < high)
            {
                (index, stop) = RunSplitter.Isolate(paragraph, low, high, Changes, state);

                // Items without text at an end of the paragraph are covered with it.
                index = low == 0 ? 0 : index;
                stop = high == length ? paragraph.Items.Count : stop;
            }
            else if (length == 0 && k < last)
            {
                stop = paragraph.Items.Count;
            }

            for (; index < stop; index++)
            {
                if (RunSplitter.PropertiesOf(paragraph.Items[index]) is { } properties)
                {
                    change(properties);
                }
            }

            // The paragraph mark: the separator behind the paragraph, or the end of the text.
            if (k < last || toTextEnd)
            {
                change(paragraph.EndProperties);
            }
        }

        bool Changes(Run run)
        {
            RunProperties copy = run.Properties.Clone();
            change(copy);
            return !copy.DeclaresSameAs(run.Properties);
        }

        int Splits(Paragraph paragraph, ItemPlace place)
        {
            return place.Inside > 0 && Changes((Run)paragraph.Items[place.Index]) ? 1 : 0;
        }
    }
}
