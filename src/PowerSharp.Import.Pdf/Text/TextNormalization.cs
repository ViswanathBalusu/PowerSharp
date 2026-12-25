// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>A text mark with what editable text can say instead of its geometry.</summary>
/// <param name="Mark">The mark.</param>
/// <param name="IsBold">Whether it is bold: its font is, or it was drawn more than once with a small offset (spec 31 FR-IMP-227).</param>
/// <param name="IsItalic">Whether it is italic: its font is, or it leans like italic type (FR-IMP-228).</param>
/// <param name="CharacterSpacing">The space after each glyph in page space with which glyphs that are not stretched fill the same width (FR-IMP-228).</param>
internal sealed record NormalizedText(TextMark Mark, bool IsBold, bool IsItalic, double CharacterSpacing);

/// <summary>Prepares text marks for editable text.</summary>
internal static class TextNormalization
{
    private const double MaxBoldOffset = 0.1;
    private const double MinItalicAngle = 5;
    private const double MaxItalicAngle = 20;

    // Matrices are rounded in files, so a smaller lean is none.
    private const double UprightAngle = 0.5;

    // Repeated text follows soon, but some producers repeat a paragraph and not a line.
    private const int MaxCandidates = 8;

    /// <summary>Normalizes the text of a page.</summary>
    /// <param name="marks">The marks in painting order. Marks that are not text are ignored.</param>
    /// <param name="guard">Receives PS3120.</param>
    /// <returns>The text in painting order, without the repetitions.</returns>
    public static IReadOnlyList<NormalizedText> Normalize(IEnumerable<PageMark> marks, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(guard);
        List<NormalizedText> texts = [];
        Dictionary<(PdfFont Font, int Hash), Queue<int>> recent = [];
        foreach (PageMark item in marks)
        {
            if (item is not TextMark mark)
            {
                continue;
            }

            (PdfFont, int) key = (mark.Font, HashOf(mark));
            if (!recent.TryGetValue(key, out Queue<int>? candidates))
            {
                recent.Add(key, candidates = new Queue<int>());
            }

            int same = Find(texts, candidates, mark);
            if (same >= 0)
            {
                texts[same] = texts[same] with { IsBold = true };
                continue;
            }

            if (candidates.Count == MaxCandidates)
            {
                _ = candidates.Dequeue();
            }

            candidates.Enqueue(texts.Count);
            texts.Add(new NormalizedText(mark, mark.Font.Descriptor.IsBold, IsItalic(mark, guard), GetSpacing(mark)));
        }

        return texts;
    }

    private static int HashOf(TextMark mark)
    {
        var hash = default(HashCode);
        foreach (TextGlyph glyph in mark.Glyphs)
        {
            hash.Add(glyph.Code);
        }

        return hash.ToHashCode();
    }

    private static int Find(List<NormalizedText> texts, Queue<int> candidates, TextMark mark)
    {
        foreach (int index in candidates)
        {
            if (IsRepetition(texts[index].Mark, mark))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsRepetition(TextMark first, TextMark second)
    {
        if (first.Glyphs.Length != second.Glyphs.Length || first.Matrix != second.Matrix || first.Fill != second.Fill || first.Mode != second.Mode || first.Alpha != second.Alpha)
        {
            return false;
        }

        double most = MaxBoldOffset * first.Size;
        for (int i = 0; i < first.Glyphs.Length; i++)
        {
            PdfPoint a = first.Glyphs[i].Origin;
            PdfPoint b = second.Glyphs[i].Origin;
            (double x, double y) = (a.X - b.X, a.Y - b.Y);
            if (first.Glyphs[i].Code != second.Glyphs[i].Code || !((x * x) + (y * y) <= most * most))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsItalic(TextMark mark, LimitGuard guard)
    {
        double angle = mark.Shear * 180 / Math.PI;
        if (angle is >= MinItalicAngle and <= MaxItalicAngle)
        {
            return true;
        }

        if (Math.Abs(angle) > UprightAngle)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfGeometryApproximated);
        }

        return mark.Font.Descriptor.IsItalic;
    }

    private static double GetSpacing(TextMark mark)
    {
        double width = 0;
        foreach (TextGlyph glyph in mark.Glyphs)
        {
            width += glyph.Width;
        }

        return mark.CharacterSpacing + (width / mark.Glyphs.Length * mark.Size * (mark.HorizontalScale - 1));
    }
}
