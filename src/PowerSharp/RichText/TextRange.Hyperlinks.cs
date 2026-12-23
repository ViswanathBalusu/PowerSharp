// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <content>Setting hyperlinks on a range (spec 11 FR-TXT-190 and FR-TXT-191).</content>
public readonly partial struct TextRange
{
    /// <summary>
    /// Sets or removes the hyperlinks of the runs and fields of the range. Runs that the range covers in part are split at its ends. Line
    /// breaks and the end-of-paragraph run properties are left as they are. An empty range changes nothing.
    /// </summary>
    /// <param name="click">The hyperlink that a click follows, or <see langword="null"/> to remove it.</param>
    /// <param name="hover">The hyperlink that pointing at the text follows, or <see langword="null"/> to remove it.</param>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// Splitting would give a paragraph more than <c>Text.MaxItemsPerParagraph</c> items; PS1111 is reported and nothing changes.
    /// </exception>
    public void SetHyperlink(Hyperlink? click, Hyperlink? hover = null)
    {
        ChangeLinks(
            run =>
            {
                run.ClickHyperlink = click;
                run.HoverHyperlink = hover;
            },
            run => Equals(run.ClickHyperlink, click) && Equals(run.HoverHyperlink, hover));
    }

    /// <summary>Sets or removes one of the two hyperlinks of the runs and fields of the range; the other stays as it is.</summary>
    internal void SetHyperlinkOf(HyperlinkTrigger trigger, Hyperlink? link)
    {
        ChangeLinks(
            run =>
            {
                if (trigger == HyperlinkTrigger.Click)
                {
                    run.ClickHyperlink = link;
                }
                else
                {
                    run.HoverHyperlink = link;
                }
            },
            run => Equals(trigger == HyperlinkTrigger.Click ? run.ClickHyperlink : run.HoverHyperlink, link));
    }

    private void ChangeLinks(Action<RunProperties> change, Func<RunProperties, bool> hasLinks)
    {
        TextBody body = Current();
        if (Length == 0)
        {
            return;
        }

        (int first, int from) = Locate(body, Start);
        (int last, int to) = Locate(body, End);

        // Only the runs at the two ends are split, so the limits can be checked before anything changes.
        ItemPlace start = RunSplitter.FindStart(body.Paragraphs[first], from);
        ItemPlace end = RunSplitter.FindEnd(body.Paragraphs[last], to);
        int atStart = Splits(body.Paragraphs[first], start);
        int atEnd = Splits(body.Paragraphs[last], end);
        TextLimits.RequireItemRoom(body.Paragraphs[first], first == last ? atStart + atEnd : atStart);
        TextLimits.RequireItemRoom(body.Paragraphs[last], atEnd);

        var state = TextEditReadState.Of(body);
        using var batch = ChangeBatch.Begin(body);
        for (int k = first; k <= last; k++)
        {
            Paragraph paragraph = body.Paragraphs[k];
            int low = k == first ? from : 0;
            int high = k == last ? to : AgentText.GetLength(paragraph);
            if (low == high)
            {
                continue;
            }

            (int index, int stop) = RunSplitter.Isolate(paragraph, low, high, run => !hasLinks(run.Properties), state);
            IReadOnlyList<InlineItem> items = paragraph.Items;
            for (; index < stop; index++)
            {
                if (items[index] is Run or TextField)
                {
                    change(RunSplitter.PropertiesOf(items[index])!);
                }
            }
        }

        int Splits(Paragraph paragraph, ItemPlace place)
        {
            return place.Inside > 0 && !hasLinks(((Run)paragraph.Items[place.Index]).Properties) ? 1 : 0;
        }
    }
}
