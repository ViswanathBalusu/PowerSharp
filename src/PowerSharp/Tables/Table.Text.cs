// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Tables;

// Cell text and bulk formatting (spec 13 section 3.3, FR-TBL-047, FR-TBL-101, FR-TBL-108). Each call is one change.
public sealed partial class Table
{
    private static readonly string[] s_paragraphSeparators = ["\r\n", "\n", "\r", "\u2029"];

    /// <summary>
    /// Replaces the text of a cell, keeping the formatting of its first paragraph and first run (FR-TBL-101). A line feed starts a new paragraph, a vertical tab a line
    /// break. A position inside a merged area means the origin of the area.
    /// </summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="text">The new text.</param>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the grid.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The text has a character that a paragraph cannot hold.</exception>
    public void SetText(int row, int column, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        TableCell cell = this[row, column].MergeOrigin;
        string[] lines = text.Split(s_paragraphSeparators, StringSplitOptions.None);
        foreach (string line in lines)
        {
            TextValidation.ThrowIfInvalidParagraphText(line, nameof(text));
            TextLimits.RequireParagraphText(cell, line);
        }

        using var batch = ChangeBatch.Begin(this);
        TextBody body = cell.EnsureTextBody();
        Paragraph template = body.Paragraphs[0].CreateEmptyWithSameFormatting();
        RunProperties run = FirstRunProperties(body) ?? template.EndProperties;
        var paragraphs = new Paragraph[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            paragraphs[i] = template.CreateEmptyWithSameFormatting();
            if (lines[i].Length > 0)
            {
                paragraphs[i].AppendParagraphText(lines[i], run);
            }
        }

        // The new paragraphs go in front; a body keeps at least one, so the old ones leave from the end.
        for (int i = 0; i < paragraphs.Length; i++)
        {
            _ = body.InsertParagraph(i, paragraphs[i]);
        }

        while (body.Paragraphs.Count > paragraphs.Length)
        {
            body.RemoveParagraphAt(body.Paragraphs.Count - 1);
        }
    }

    /// <summary>
    /// Sets the declared members of the given properties on every cell of a range (FR-TBL-108): run properties on every run, break, field and paragraph end, paragraph
    /// properties on every paragraph, body properties on every text body. Members that are <see langword="null"/> are left as they are.
    /// </summary>
    /// <param name="range">The cells.</param>
    /// <param name="run">The character properties, or <see langword="null"/>.</param>
    /// <param name="paragraph">The paragraph properties, or <see langword="null"/>.</param>
    /// <param name="body">The body properties, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the grid.</exception>
    public void ApplyTextFormat(TableRange range, RunProperties? run = null, ParagraphProperties? paragraph = null, TextBodyProperties? body = null)
    {
        CheckInside(range);
        if (run is null && paragraph is null && body is null)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        foreach (TableCell cell in CellsOf(range))
        {
            TextBody text = cell.EnsureTextBody();
            if (body is not null)
            {
                Apply(body, text.Properties);
            }

            foreach (Paragraph item in text.Paragraphs)
            {
                if (paragraph is not null)
                {
                    Apply(paragraph, item.Properties);
                }

                if (run is not null)
                {
                    foreach (InlineItem inline in item.Items)
                    {
                        RunProperties? target = inline switch
                        {
                            Run r => r.Properties,
                            LineBreak b => b.Properties,
                            TextField f => f.Properties,
                            _ => null,
                        };
                        if (target is not null)
                        {
                            Apply(run, target);
                        }
                    }

                    Apply(run, item.EndProperties);
                }
            }
        }
    }

    /// <summary>
    /// Sets the transparency of the declared fills of the cells of a range as an alpha transform on their colors (FR-TBL-047): solid fills, gradient stops and pattern
    /// colors. A cell without such a declared fill (it inherits one, or has a picture or no fill) stays as it is.
    /// </summary>
    /// <param name="range">The cells.</param>
    /// <param name="transparency">From 0 (opaque) to 100 percent (invisible).</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the grid, or the transparency is not from 0 to 100 percent.</exception>
    public void SetFillTransparency(TableRange range, Ratio transparency)
    {
        CheckInside(range);
        Ratio alpha = AlphaOf(transparency);
        using var batch = ChangeBatch.Begin(this);
        foreach (TableCell cell in CellsOf(range))
        {
            if (cell.FormatOrNull is { Fill: { } fill } format)
            {
                format.Fill = WithAlpha(fill, alpha);
            }
        }
    }

    /// <summary>Sets the transparency of the declared <see cref="Background"/> of the table; see <see cref="SetFillTransparency"/>.</summary>
    /// <param name="transparency">From 0 (opaque) to 100 percent (invisible).</param>
    /// <exception cref="ArgumentOutOfRangeException">The transparency is not from 0 to 100 percent.</exception>
    public void SetBackgroundTransparency(Ratio transparency)
    {
        Ratio alpha = AlphaOf(transparency);
        if (Background is { } fill)
        {
            Background = WithAlpha(fill, alpha);
        }
    }

    private static Ratio AlphaOf(Ratio transparency)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(transparency.Units, nameof(transparency));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(transparency.Units, Ratio.UnitsPerWhole, nameof(transparency));
        return new Ratio(Ratio.UnitsPerWhole - transparency.Units);
    }

    private static Fill WithAlpha(Fill fill, Ratio alpha)
    {
        switch (fill)
        {
            case SolidFill solid:
                return solid with { Color = solid.Color.WithAlpha(alpha) };
            case GradientFill gradient:
                var stops = new GradientStop[gradient.Stops.Count];
                for (int i = 0; i < stops.Length; i++)
                {
                    stops[i] = new GradientStop(gradient.Stops[i].Position, gradient.Stops[i].Color.WithAlpha(alpha));
                }

                return gradient with { Stops = stops };
            case PatternFill pattern:
                return pattern with { Foreground = pattern.Foreground?.WithAlpha(alpha), Background = pattern.Background?.WithAlpha(alpha) };
            default:
                return fill;
        }
    }

    private void CheckInside(TableRange range)
    {
        if (range.RowSpan < 1 || range.ColumnSpan < 1 || range.LastRow >= Rows.Count || range.LastColumn >= Columns.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, "The range is not inside the grid of the table.");
        }
    }

    private IEnumerable<TableCell> CellsOf(TableRange range)
    {
        for (int r = range.Row; r <= range.LastRow; r++)
        {
            for (int c = range.Column; c <= range.LastColumn; c++)
            {
                yield return Rows[r].CellList[c];
            }
        }
    }

    private static RunProperties? FirstRunProperties(TextBody body)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (Run run in paragraph.Runs)
            {
                return run.Properties;
            }
        }

        return null;
    }

    private static void Apply(RunProperties from, RunProperties to)
    {
        to.Size = from.Size ?? to.Size;
        to.Bold = from.Bold ?? to.Bold;
        to.Italic = from.Italic ?? to.Italic;
        if (from.Underline is { } underline && underline != TextUnderline.Unknown)
        {
            to.Underline = underline;
        }

        if (from.Strike is { } strike && strike != TextStrike.Unknown)
        {
            to.Strike = strike;
        }

        if (from.Caps is { } caps && caps != TextCaps.Unknown)
        {
            to.Caps = caps;
        }

        to.Spacing = from.Spacing ?? to.Spacing;
        to.KerningMinSize = from.KerningMinSize ?? to.KerningMinSize;
        to.Baseline = from.Baseline ?? to.Baseline;
        to.Language = from.Language ?? to.Language;
        to.AlternateLanguage = from.AlternateLanguage ?? to.AlternateLanguage;
        to.Kumimoji = from.Kumimoji ?? to.Kumimoji;
        to.NormalizeHeight = from.NormalizeHeight ?? to.NormalizeHeight;
        to.NoProof = from.NoProof ?? to.NoProof;
        to.Latin = from.Latin ?? to.Latin;
        to.EastAsian = from.EastAsian ?? to.EastAsian;
        to.ComplexScript = from.ComplexScript ?? to.ComplexScript;
        to.Symbol = from.Symbol ?? to.Symbol;
        to.Highlight = from.Highlight ?? to.Highlight;
        to.ClickHyperlink = from.ClickHyperlink ?? to.ClickHyperlink;
        to.HoverHyperlink = from.HoverHyperlink ?? to.HoverHyperlink;
        to.RightToLeft = from.RightToLeft ?? to.RightToLeft;
    }

    private static void Apply(ParagraphProperties from, ParagraphProperties to)
    {
        to.Level = from.Level ?? to.Level;
        to.MarginLeft = from.MarginLeft ?? to.MarginLeft;
        to.MarginRight = from.MarginRight ?? to.MarginRight;
        to.Indent = from.Indent ?? to.Indent;
        if (from.Alignment is { } alignment && alignment != TextAlignment.Unknown)
        {
            to.Alignment = alignment;
        }

        to.DefaultTabSize = from.DefaultTabSize ?? to.DefaultTabSize;
        to.RightToLeft = from.RightToLeft ?? to.RightToLeft;
        to.EastAsianLineBreak = from.EastAsianLineBreak ?? to.EastAsianLineBreak;
        to.LatinLineBreak = from.LatinLineBreak ?? to.LatinLineBreak;
        to.HangingPunctuation = from.HangingPunctuation ?? to.HangingPunctuation;
        if (from.FontAlignment is { } font && font != RichText.FontAlignment.Unknown)
        {
            to.FontAlignment = font;
        }

        to.LineSpacing = from.LineSpacing ?? to.LineSpacing;
        to.SpaceBefore = from.SpaceBefore ?? to.SpaceBefore;
        to.SpaceAfter = from.SpaceAfter ?? to.SpaceAfter;
        to.BulletColor = from.BulletColor ?? to.BulletColor;
        to.BulletSize = from.BulletSize ?? to.BulletSize;
        to.BulletFont = from.BulletFont ?? to.BulletFont;
        to.Bullet = from.Bullet ?? to.Bullet;
        if (from.TabStops is { } tabStops)
        {
            to.SetTabStops(tabStops);
        }

        Apply(from.DefaultRunProperties, to.DefaultRunProperties);
    }

    private static void Apply(TextBodyProperties from, TextBodyProperties to)
    {
        to.Rotation = from.Rotation ?? to.Rotation;
        to.SpaceFirstLastParagraph = from.SpaceFirstLastParagraph ?? to.SpaceFirstLastParagraph;
        if (from.VerticalOverflow is { } verticalOverflow && verticalOverflow != TextVerticalOverflow.Unknown)
        {
            to.VerticalOverflow = verticalOverflow;
        }

        if (from.HorizontalOverflow is { } horizontalOverflow && horizontalOverflow != TextHorizontalOverflow.Unknown)
        {
            to.HorizontalOverflow = horizontalOverflow;
        }

        if (from.VerticalType is { } verticalType && verticalType != VerticalTextKind.Unknown)
        {
            to.VerticalType = verticalType;
        }

        if (from.Wrap is { } wrap && wrap != TextWrapping.Unknown)
        {
            to.Wrap = wrap;
        }

        to.InsetLeft = from.InsetLeft ?? to.InsetLeft;
        to.InsetTop = from.InsetTop ?? to.InsetTop;
        to.InsetRight = from.InsetRight ?? to.InsetRight;
        to.InsetBottom = from.InsetBottom ?? to.InsetBottom;
        to.ColumnCount = from.ColumnCount ?? to.ColumnCount;
        to.ColumnSpacing = from.ColumnSpacing ?? to.ColumnSpacing;
        to.RightToLeftColumns = from.RightToLeftColumns ?? to.RightToLeftColumns;
        to.FromWordArt = from.FromWordArt ?? to.FromWordArt;
        if (from.Anchor is { } anchor && anchor != TextAnchor.Unknown)
        {
            to.Anchor = anchor;
        }

        to.AnchorCenter = from.AnchorCenter ?? to.AnchorCenter;
        to.ForceAntialias = from.ForceAntialias ?? to.ForceAntialias;
        to.Upright = from.Upright ?? to.Upright;
        to.CompatibleLineSpacing = from.CompatibleLineSpacing ?? to.CompatibleLineSpacing;
        to.Warp = from.Warp ?? to.Warp;
        to.Autofit = from.Autofit ?? to.Autofit;
        to.Scene3D = from.Scene3D ?? to.Scene3D;
        to.Text3D = from.Text3D ?? to.Text3D;
    }
}
