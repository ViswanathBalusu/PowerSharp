// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Tables;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Text;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>The format of a run. All lengths are in points.</summary>
internal sealed record RunStyle
{
    /// <summary>Gets the font.</summary>
    public required PdfFont Font { get; init; }

    /// <summary>Gets the size that the run declares: for superscripts and subscripts that of text on the baseline.</summary>
    public required double Size { get; init; }

    /// <summary>Gets the paint of the glyphs, or <see langword="null"/> when they are not filled.</summary>
    public PdfPaint? Fill { get; init; }

    /// <summary>Gets the opacity of the fill.</summary>
    public double Alpha { get; init; } = 1;

    /// <summary>Gets the line around the glyphs, or <see langword="null"/>.</summary>
    public PdfStroke? Stroke { get; init; }

    /// <summary>Gets a value that tells whether the text is bold.</summary>
    public bool IsBold { get; init; }

    /// <summary>Gets a value that tells whether the text is italic.</summary>
    public bool IsItalic { get; init; }

    /// <summary>Gets a value that tells whether the text is underlined.</summary>
    public bool IsUnderlined { get; init; }

    /// <summary>Gets a value that tells whether the text is struck through.</summary>
    public bool IsStruck { get; init; }

    /// <summary>Gets how far superscripts are above the baseline relative to the main size; negative for subscripts, 0 for other text.</summary>
    public double Rise { get; init; }

    /// <summary>Gets the space after each character besides that of the font.</summary>
    public double Spacing { get; init; }

    /// <summary>Gets the link, or <see langword="null"/>.</summary>
    public PdfLink? Link { get; init; }

    /// <summary>Gets the language, or <see langword="null"/> when it is not known.</summary>
    public string? Language { get; init; }
}

/// <summary>Text with one format.</summary>
/// <param name="Text">The text.</param>
/// <param name="Style">The format.</param>
/// <param name="Bounds">The box in the coordinates of the frame.</param>
internal sealed record ReconstructedRun(string Text, RunStyle Style, PdfRectangle Bounds);

/// <summary>Finds the format of the characters of paragraphs (spec 31 section 6.5 step 6, FR-IMP-316, SR-IMP-014).</summary>
internal sealed class RunAttributes
{
    /// <summary>The size of superscripts and subscripts relative to the size that their run declares (spec 12 section 6.11.2).</summary>
    public const double ScriptScale = 2.0 / 3;

    // Section 6.5 step 6.
    private const double MaxRuleThickness = 0.12;
    private const double MinRuleCoverage = 0.5;
    private const double UnderlineAbove = 0.05;
    private const double UnderlineBelow = 0.25;
    private const double StrikeLow = 0.2;
    private const double StrikeHigh = 0.45;
    private const double MaxScriptSize = 0.8;
    private const double MinScriptShift = 0.2;

    // FR-IMP-316.
    private const double MaxSizeDifference = 0.25;

    // A rule that goes on beyond the text separates it from something and does not underline it.
    private const double MaxRuleOverhang = 1;

    // Kerning moves the letters of a word by less than this on average; spacing that is set differs by more from word to word.
    private const double MinSpacing = 0.02;
    private const double SpacingDifference = 0.05;

    // Superscripts are drawn at two thirds of their size here, and by other programs at 58 to 70 percent. Such text gets the size of its line.
    private const double ScriptSizeTolerance = 0.15;

    // A page of rules over a page of text is compared this often at most; the rules that are left stay shapes.
    private const long MaxComparisons = 20_000_000;

    private readonly Dictionary<TextMark, List<(int First, int Count, PdfLink Link)>> _links = [];
    private readonly LanguageTags _languages;
    private readonly HashSet<GlyphBox> _underlined = [];
    private readonly HashSet<GlyphBox> _struck = [];

    /// <summary>Initializes the attributes of a page.</summary>
    /// <param name="links">The links of the page, or <see langword="null"/>.</param>
    /// <param name="languages">Finds the language of text; <see langword="null"/> when only the content states it.</param>
    public RunAttributes(IReadOnlyList<PlacedLink>? links, LanguageTags? languages = null)
    {
        _languages = languages ?? new LanguageTags(null, null);
        foreach (PlacedLink link in links ?? [])
        {
            foreach (LinkedGlyphs glyphs in link.Glyphs)
            {
                if (!_links.TryGetValue(glyphs.Mark, out List<(int First, int Count, PdfLink Link)>? parts))
                {
                    _links.Add(glyphs.Mark, parts = []);
                }

                parts.Add((glyphs.First, glyphs.Count, link.Link));
            }
        }
    }

    /// <summary>Finds the lines under and through text.</summary>
    /// <param name="lines">The lines of text of the page.</param>
    /// <param name="paths">The paths with lines that nothing else uses.</param>
    /// <returns>The paths that are nothing but such lines and become no shapes.</returns>
    public IReadOnlyList<RuledPath> FindRules(IEnumerable<TextLine> lines, IReadOnlyList<RuledPath> paths)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(paths);
        RuledPath[] usable = [.. paths.Where(static path => !path.HasOther && path.Areas.Count == 0)];
        if (usable.Length == 0)
        {
            return [];
        }

        List<(RuleSegment Segment, TextLine Line, bool IsStrike)> found = [];
        long comparisons = 0;
        foreach (IGrouping<TextFrame, TextLine> group in lines.GroupBy(static line => line.Frame))
        {
            PlacedRule[] rules = [.. usable.SelectMany(static path => path.Segments).Select(segment => Place(segment, group.Key)).OfType<PlacedRule>().OrderBy(static rule => rule.Across)];
            foreach (TextLine line in group)
            {
                double top = line.Baseline - (StrikeHigh * line.Size);
                double bottom = line.Baseline + (UnderlineBelow * line.Size);
                for (int i = FindFirst(rules, top); i < rules.Length && rules[i].Across <= bottom; i++)
                {
                    PlacedRule rule = rules[i];
                    double offset = rule.Across - line.Baseline;
                    bool isStrike = offset <= -StrikeLow * line.Size;
                    double overhang = MaxRuleOverhang * line.Size;
                    if ((!isStrike && offset < -UnderlineAbove * line.Size) || rule.Segment.Thickness > MaxRuleThickness * line.Size
                        || rule.From < line.Start - overhang || rule.To > line.End + overhang)
                    {
                        comparisons++;
                        continue;
                    }

                    comparisons += line.Glyphs.Count;
                    if (comparisons > MaxComparisons)
                    {
                        return Apply(found, []);
                    }

                    if (line.Glyphs.Any(glyph => IsCovered(glyph, rule)))
                    {
                        found.Add((rule.Segment, line, isStrike));
                    }
                }
            }
        }

        HashSet<RuleSegment> matched = new(found.Select(static match => match.Segment), ReferenceEqualityComparer.Instance);
        return Apply(found, [.. usable.Where(path => path.Segments.TrueForAll(matched.Contains))]);
    }

    /// <summary>Separates a paragraph into runs.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The runs, without the marker of a list.</returns>
    public IReadOnlyList<ReconstructedRun> CreateRuns(TextParagraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        List<(string Text, RunStyle Style, GlyphBox Glyph)> characters = [];
        GlyphBox[][] lines = [.. paragraph.Lines.Select((line, i) => line.Glyphs.Skip(i == 0 ? paragraph.MarkerLength : 0).ToArray())];
        Dictionary<GlyphBox, double> spacing = FindSpacing(lines);
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Length != 0)
            {
                if (characters.Count != 0)
                {
                    Join(characters, lines[i][0]);
                }

                AddLine(paragraph.Lines[i], lines[i], spacing, characters);
            }
        }

        List<ReconstructedRun> runs = [];
        var text = new StringBuilder();
        PdfRectangle bounds = default;
        for (int i = 0; i < characters.Count; i++)
        {
            (string part, RunStyle style, GlyphBox glyph) = characters[i];
            _ = text.Append(part);
            var box = new PdfRectangle(glyph.Start, glyph.Top, glyph.InkEnd, glyph.Bottom);
            bounds = text.Length == part.Length ? box
                : new PdfRectangle(Math.Min(bounds.X0, box.X0), Math.Min(bounds.Y0, box.Y0), Math.Max(bounds.X1, box.X1), Math.Max(bounds.Y1, box.Y1));
            if (i + 1 < characters.Count && IsSame(style, characters[i + 1].Style))
            {
                // The first style of a run holds for all of it.
                characters[i + 1] = characters[i + 1] with { Style = style };
                continue;
            }

            if (text.Length != 0)
            {
                runs.Add(new ReconstructedRun(text.ToString(), style, bounds));
            }

            _ = text.Clear();
        }

        return runs;
    }

    /// <summary>Gets the format of a glyph that is not a space, without its spacing.</summary>
    /// <param name="line">The line.</param>
    /// <param name="glyph">The glyph.</param>
    /// <returns>The format.</returns>
    public RunStyle GetStyle(TextLine line, GlyphBox glyph)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(glyph);
        TextMark mark = glyph.Mark;
        double rise = (line.Baseline - glyph.Baseline) / line.Size;
        bool isScript = glyph.Size <= MaxScriptSize * line.Size && Math.Abs(rise) >= MinScriptShift;
        double size = isScript ? glyph.Size / ScriptScale : glyph.Size;
        return new RunStyle
        {
            Font = mark.Font,
            Size = isScript && Math.Abs(size - line.Size) <= ScriptSizeTolerance * line.Size ? line.Size : size,
            Fill = mark.Fill,
            Alpha = mark.Alpha,
            Stroke = mark.Stroke,
            IsBold = glyph.IsBold,
            IsItalic = glyph.Source.IsItalic,
            IsUnderlined = _underlined.Contains(glyph),
            IsStruck = _struck.Contains(glyph),
            Rise = isScript ? Math.Round(rise, 2) : 0,
            Link = FindLink(glyph),
            Language = _languages.Find(mark.Scope),
        };
    }

    /// <summary>Tells whether two fonts are the same for editable text: the parts of one font are often embedded on their own.</summary>
    /// <param name="first">A font.</param>
    /// <param name="second">Another font.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    public static bool IsSameFont(PdfFont first, PdfFont second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return ReferenceEquals(first, second) || (first.Names.PostScriptName.Length != 0 && first.Names.PostScriptName == second.Names.PostScriptName);
    }

    private static bool IsSame(RunStyle first, RunStyle second)
    {
        return IsSameFont(first.Font, second.Font) && Math.Abs(first.Size - second.Size) <= MaxSizeDifference
            && first with { Font = second.Font, Size = second.Size } == second;
    }

    private static int FindFirst(PlacedRule[] rules, double across)
    {
        int low = 0;
        int high = rules.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (rules[middle].Across < across)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static PlacedRule? Place(RuleSegment segment, TextFrame frame)
    {
        PdfPoint from = frame.FromSlide(segment.From);
        PdfPoint to = frame.FromSlide(segment.To);

        // Within one degree, like the text itself.
        return Math.Abs(to.Y - from.Y) <= Math.Abs(to.X - from.X) * Math.PI / 180
            ? new PlacedRule(segment, (from.Y + to.Y) / 2, Math.Min(from.X, to.X), Math.Max(from.X, to.X)) : null;
    }

    private static bool IsCovered(GlyphBox glyph, PlacedRule rule)
    {
        double common = Math.Min(glyph.InkEnd, rule.To) - Math.Max(glyph.Start, rule.From);
        return common > 0 && common >= MinRuleCoverage * (glyph.InkEnd - glyph.Start);
    }

    private IReadOnlyList<RuledPath> Apply(List<(RuleSegment Segment, TextLine Line, bool IsStrike)> found, IReadOnlyList<RuledPath> consumed)
    {
        HashSet<RuledPath> used = [.. consumed];
        foreach ((RuleSegment segment, TextLine line, bool isStrike) in found)
        {
            if (used.Contains(segment.Source) && Place(segment, line.Frame) is { } rule)
            {
                foreach (GlyphBox glyph in line.Glyphs)
                {
                    if (IsCovered(glyph, rule))
                    {
                        _ = (isStrike ? _struck : _underlined).Add(glyph);
                    }
                }
            }
        }

        return consumed;
    }

    private PdfLink? FindLink(GlyphBox glyph)
    {
        if (_links.TryGetValue(glyph.Mark, out List<(int First, int Count, PdfLink Link)>? parts))
        {
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                if (glyph.Index >= parts[i].First && glyph.Index < parts[i].First + parts[i].Count)
                {
                    return parts[i].Link;
                }
            }
        }

        return null;
    }

    private void AddLine(TextLine line, GlyphBox[] glyphs, Dictionary<GlyphBox, double> spacing, List<(string Text, RunStyle Style, GlyphBox Glyph)> characters)
    {
        int first = characters.Count;
        for (int i = 0; i < glyphs.Length; i++)
        {
            GlyphBox glyph = glyphs[i];
            RunStyle style;
            if (!glyph.IsSpace)
            {
                style = GetStyle(line, glyph) with { Spacing = spacing.GetValueOrDefault(glyph) };
            }
            else
            {
                // A space looks like the text in front of it, but a superscript, a link or a line under the text does not go on because of a space.
                RunStyle before = characters.Count > first ? characters[^1].Style : GetStyle(line, glyphs[i + 1]);
                RunStyle after = i + 1 < glyphs.Length ? GetStyle(line, glyphs[i + 1]) : before;
                RunStyle model = before.Rise != 0 ? after : before;
                style = model with
                {
                    Rise = before.Rise == after.Rise ? model.Rise : 0,
                    Size = before.Rise != after.Rise ? line.Size : model.Size,
                    Link = before.Link == after.Link ? before.Link : null,
                    IsUnderlined = _underlined.Contains(glyph),
                    IsStruck = _struck.Contains(glyph),
                };
            }

            characters.Add((glyph.Text, style, glyph));
        }
    }

    // Puts what is between two lines at the end of the first one.
    private static void Join(List<(string Text, RunStyle Style, GlyphBox Glyph)> characters, GlyphBox next)
    {
        (string text, RunStyle style, GlyphBox glyph) = characters[^1];
        (bool hasSpace, bool dropsHyphen) = ParagraphBuilder.Join(text, characters.Count > 1 ? characters[^2].Text : string.Empty, next.Text);
        characters[^1] = (dropsHyphen ? text[..^1] : hasSpace ? text + " " : text, style, glyph);
    }

    // Measures the space between the letters of each word. Words with about the same one share its average, which keeps the width of the text.
    private static Dictionary<GlyphBox, double> FindSpacing(GlyphBox[][] lines)
    {
        List<(ArraySegment<GlyphBox> Glyphs, double Sum, int Count)> words = [];
        foreach (GlyphBox[] line in lines)
        {
            int start = 0;
            for (int i = 0; i <= line.Length; i++)
            {
                if (i == line.Length || line[i].IsSpace)
                {
                    words.Add(MeasureWord(new ArraySegment<GlyphBox>(line, start, i - start)));
                    start = i + 1;
                }
            }
        }

        Dictionary<GlyphBox, double> result = [];
        for (int i = 0; i < words.Count;)
        {
            double sum = 0;
            int count = 0;
            int end = i;
            while (end < words.Count && (words[end].Count == 0 || count == 0 || Math.Abs((words[end].Sum / words[end].Count) - (sum / count)) <= SpacingDifference))
            {
                sum += words[end].Sum;
                count += words[end].Count;
                end++;
            }

            double mean = count == 0 ? 0 : sum / count;
            if (Math.Abs(mean) >= MinSpacing)
            {
                foreach (GlyphBox glyph in words[i..end].SelectMany(static word => word.Glyphs))
                {
                    result[glyph] = Math.Round(mean * glyph.Size, 2);
                }
            }

            i = end;
        }

        return result;
    }

    private static (ArraySegment<GlyphBox> Glyphs, double Sum, int Count) MeasureWord(ArraySegment<GlyphBox> glyphs)
    {
        // The order in which mixed text is read does not tell which glyphs are neighbors.
        double sum = 0;
        int count = 0;
        GlyphBox[] sorted = [.. glyphs.OrderBy(static glyph => glyph.Start)];
        for (int i = 1; i < sorted.Length; i++)
        {
            (GlyphBox left, GlyphBox right) = (sorted[i - 1], sorted[i]);

            // Superscripts and glyphs without a width have places of their own.
            if (left.Size == right.Size && left.Baseline == right.Baseline && left.FontWidth > 0 && right.FontWidth > 0)
            {
                sum += (right.Start - left.Start - left.FontWidth) / left.Size;
                count++;
            }
        }

        return (glyphs, sum, count);
    }

    private sealed record PlacedRule(RuleSegment Segment, double Across, double From, double To);
}
