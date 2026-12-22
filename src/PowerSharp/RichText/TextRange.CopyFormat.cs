// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx;
using PowerSharp.Pictures;

namespace PowerSharp.RichText;

/// <content>The format painter (spec 11 FR-TXT-243).</content>
public readonly partial struct TextRange
{
    /// <summary>
    /// Copies the declared run properties of the first run of <paramref name="source"/> onto this range, and with <paramref name="includeParagraph"/>
    /// also the paragraph properties of the paragraph that the source starts in onto every paragraph the range touches (FR-TXT-243). The runs of
    /// the range declare exactly the formatting of the source afterwards: what the source does not declare inherits. Hyperlinks, bookmarks and
    /// proofing marks of the target stay as they are. The source may be in another shape, slide or presentation; the images of
    /// picture fills come along. An empty target range changes no run. The call is one change.
    /// </summary>
    /// <param name="source">The range to copy the formatting from.</param>
    /// <param name="includeParagraph"><see langword="true"/> to copy the paragraph properties too.</param>
    /// <exception cref="InvalidOperationException">A body changed after its range was made, or a range is the default value.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">Splitting would exceed <c>Text.MaxItemsPerParagraph</c>; PS1111 is reported and nothing changes.</exception>
    public void CopyFormatFrom(TextRange source, bool includeParagraph = false)
    {
        TextBody from = source.Current();
        TextBody body = Current();
        (int index, int offset) = Locate(from, source.Start);
        Paragraph paragraph = from.Paragraphs[index];
        RunProperties run = FirstRunProperties(paragraph, offset, source.Length).Clone();
        ParagraphProperties? paragraphFormat = includeParagraph ? paragraph.Properties.Clone() : null;
        bool samePart = ReferenceEquals(TextImport.PageOf(from), TextImport.PageOf(body));
        (int first, _) = Locate(body, Start);
        (int last, _) = Locate(body, End);

        using var batch = ChangeBatch.Begin(body);
        Func<ImageReference, ImageReference?>? image = null;
        if (from.Presentation is { } home && body.Presentation is { } destination && !ReferenceEquals(home, destination))
        {
            image = TextImport.Importer(new ImageImporter(home, destination));
        }

        Format(target => CopyRunFormat(run, target, samePart, image));
        if (paragraphFormat is not null)
        {
            for (int k = first; k <= last; k++)
            {
                CopyParagraphFormat(paragraphFormat, body.Paragraphs[k].Properties, image);
            }
        }
    }

    // The run the range starts with; for an empty range the run that ends or starts at the place, else the end-of-paragraph properties.
    private static RunProperties FirstRunProperties(Paragraph paragraph, int offset, int length)
    {
        int start = 0;
        RunProperties? before = null;
        foreach (InlineItem item in paragraph.Items)
        {
            int end = start + item.AgentLength;
            if (item is Run run)
            {
                if (length > 0 ? end > offset : end >= offset && item.AgentLength > 0)
                {
                    return run.Properties;
                }

                before = run.Properties;
            }

            start = end;
        }

        return before ?? paragraph.EndProperties;
    }

    internal static void CopyRunFormat(RunProperties source, RunProperties target, bool samePart, Func<ImageReference, ImageReference?>? image = null)
    {
        target.Size = source.Size;
        target.Bold = source.Bold;
        target.Italic = source.Italic;
        if (source.Underline == TextUnderline.Unknown)
        {
            target.SetUnknownUnderline(source.UnderlineRawToken!);
        }
        else
        {
            target.Underline = source.Underline;
        }

        if (source.Strike == TextStrike.Unknown)
        {
            target.SetUnknownStrike(source.StrikeRawToken!);
        }
        else
        {
            target.Strike = source.Strike;
        }

        if (source.Caps == TextCaps.Unknown)
        {
            target.SetUnknownCaps(source.CapsRawToken!);
        }
        else
        {
            target.Caps = source.Caps;
        }

        target.Spacing = source.Spacing;
        target.KerningMinSize = source.KerningMinSize;
        target.SetBaselineFromFile(source.Baseline);
        target.SetLanguageFromFile(source.Language);
        target.SetAlternateLanguageFromFile(source.AlternateLanguage);
        target.Kumimoji = source.Kumimoji;
        target.NormalizeHeight = source.NormalizeHeight;
        target.NoProof = source.NoProof;
        target.Latin = source.Latin;
        target.EastAsian = source.EastAsian;
        target.ComplexScript = source.ComplexScript;
        target.Symbol = source.Symbol;
        target.Highlight = source.Highlight;
        target.RightToLeft = source.RightToLeft;
        target.CopyFormattingFrom(source, image);
        CopyDrawingElements(source, target, samePart);
    }

    // An element with an image that a reader without the part kept as raw XML.
    private static void CopyDrawingElements(RunProperties source, RunProperties target, bool samePart)
    {
        var copied = new List<PreservedPayload>();
        if (source.PreservedOrNull is { } preserved)
        {
            foreach (PreservedPayload payload in preserved)
            {
                if (IsDrawingElement(payload) && (samePart || payload.RelationshipReferences.Count == 0))
                {
                    copied.Add(payload);
                }
            }
        }

        var existing = new List<PreservedPayload>();
        var others = new List<PreservedPayload>();
        if (target.PreservedOrNull is { } held)
        {
            foreach (PreservedPayload payload in held)
            {
                (IsDrawingElement(payload) ? existing : others).Add(payload);
            }
        }

        if (existing.Count == copied.Count && SameEntries(existing, copied))
        {
            return;
        }

        target.Preserved.RestorePayloads([.. copied, .. others]);
    }

    private static bool SameEntries(List<PreservedPayload> left, List<PreservedPayload> right)
    {
        for (int i = 0; i < left.Count; i++)
        {
            if (!left[i].IsSameEntryAs(right[i]) && !string.Equals(left[i].Text, right[i].Text, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDrawingElement(PreservedPayload payload)
    {
        return payload.Kind == PreservedKind.Element
            && string.Equals(payload.NamespaceUri, PptxNames.DrawingMl, StringComparison.Ordinal)
            && payload.LocalName is "ln" or "noFill" or "solidFill" or "gradFill" or "blipFill" or "pattFill" or "grpFill"
                or "effectLst" or "effectDag" or "uLnTx" or "uLn" or "uFillTx" or "uFill";
    }

    internal static void CopyParagraphFormat(ParagraphProperties source, ParagraphProperties target, Func<ImageReference, ImageReference?>? image)
    {
        target.Level = source.Level;
        target.MarginLeft = source.MarginLeft;
        target.MarginRight = source.MarginRight;
        target.Indent = source.Indent;
        if (source.Alignment == TextAlignment.Unknown)
        {
            target.SetAlignmentToken(source.AlignmentRawToken!);
        }
        else
        {
            target.Alignment = source.Alignment;
        }

        target.LoadDefaultTabSize(source.DefaultTabSize);
        target.RightToLeft = source.RightToLeft;
        target.EastAsianLineBreak = source.EastAsianLineBreak;
        target.LatinLineBreak = source.LatinLineBreak;
        target.HangingPunctuation = source.HangingPunctuation;
        if (source.FontAlignment == RichText.FontAlignment.Unknown)
        {
            target.SetFontAlignmentToken(source.FontAlignmentRawToken!);
        }
        else
        {
            target.FontAlignment = source.FontAlignment;
        }

        target.LineSpacing = source.LineSpacing;
        target.SpaceBefore = source.SpaceBefore;
        target.SpaceAfter = source.SpaceAfter;
        target.BulletColor = source.BulletColor;
        target.BulletSize = source.BulletSize;
        target.BulletFont = source.BulletFont;
        target.Bullet = image is not null && source.Bullet is Bullet.Picture picture ? picture.MapImages(image) : source.Bullet;
        target.LoadTabStops(source.TabStops);
    }
}
