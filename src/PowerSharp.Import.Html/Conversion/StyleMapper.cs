// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Import.Html;

/// <summary>Makes model paragraphs of the paragraphs of a document: CSS becomes run and paragraph properties by spec 31 section 5.2 (SR-IMP-060 to SR-IMP-080).</summary>
/// <remarks>With <see cref="HtmlImportOptions.InheritTargetFormatting"/> only the properties that author CSS or a semantic rule of the browser sets are written (FR-IMP-369).</remarks>
internal sealed class StyleMapper
{
    /// <summary>The highest paragraph level.</summary>
    internal const int MaxLevel = 8;

    private const long HangingIndentEmu = 342_900;
    private const long MaxMarginEmu = 51_206_400;
    private const int MaxRunLength = 1_000_000;
    private const double HeavyThicknessPoints = 1.5;
    private const double NormalLineHeight = 1.2;

    private static readonly RunFormat s_nothing = new();

    private readonly HtmlConversion _conversion;
    private readonly bool _writesAll;
    private readonly bool _isTargetBold;
    private readonly bool _isTargetItalic;
    private readonly Dictionary<(InlineFormat Format, ComputedStyle? Title), RunFormat> _formats = new(new FormatComparer());

    /// <summary>Initializes the mapper of one import.</summary>
    /// <param name="conversion">The document and the options.</param>
    /// <param name="isTargetBold">Whether text without properties is bold in the target.</param>
    /// <param name="isTargetItalic">Whether text without properties is italic in the target.</param>
    internal StyleMapper(HtmlConversion conversion, bool isTargetBold = false, bool isTargetItalic = false)
    {
        _conversion = conversion;
        _writesAll = !conversion.Options.InheritTargetFormatting;
        _isTargetBold = isTargetBold;
        _isTargetItalic = isTargetItalic;
    }

    /// <summary>Makes a paragraph.</summary>
    /// <param name="block">The content.</param>
    /// <param name="isTitle">Whether the paragraph is the title of a slide, which has the formatting of its placeholder instead of that of a heading.</param>
    /// <param name="startAt">The start value of the numbering, or <see langword="null"/> for that of the marker.</param>
    /// <returns>The paragraph, which belongs to no text body yet.</returns>
    internal Paragraph Map(HtmlTextBlock block, bool isTitle = false, int? startAt = null)
    {
        var paragraph = new Paragraph();
        ComputedStyle? title = isTitle ? block.HeadingStyle : null;
        MapParagraph(block, paragraph.Properties, title);
        if (startAt is { } start && paragraph.Properties.Bullet is Bullet.AutoNumber numbering)
        {
            paragraph.Properties.Bullet = new Bullet.AutoNumber(numbering.Scheme, Math.Clamp(start, 1, short.MaxValue));
        }

        RunFormat? current = null;
        var texts = new List<string>();
        foreach (HtmlInline item in block.Items)
        {
            RunFormat format = FormatOf(item.Format, title);
            if (item.Text is null)
            {
                AppendRuns(paragraph, current, texts);
                RunProperties properties = new();
                Apply(format, properties, string.Empty);
                paragraph.AppendLineBreak(properties);
                current = null;
                continue;
            }

            if (current is not null && current != format)
            {
                AppendRuns(paragraph, current, texts);
            }

            current = format;
            texts.Add(item.Text);
        }

        AppendRuns(paragraph, current, texts);
        if (block.Items.Count == 0)
        {
            Apply(FormatOf(block.Format, title), paragraph.EndProperties, string.Empty);
        }

        return paragraph;
    }

    /// <summary>Makes the color of CSS that of a model.</summary>
    /// <param name="color">The color.</param>
    /// <param name="current">The value of <c>currentcolor</c>.</param>
    /// <returns>The color with its opacity.</returns>
    internal static ColorSpec ColorOf(CssColor color, CssColor current)
    {
        CssColor used = color.IsCurrentColor ? current : color;
        var spec = ColorSpec.FromSrgb(used.Rgb);
        return used.Alpha < 1 ? spec.WithAlpha(Ratio.FromFraction(Math.Clamp(used.Alpha, 0, 1))) : spec;
    }

    /// <summary>Makes a length of points, rounded to 1/100 point.</summary>
    /// <param name="points">The points.</param>
    /// <param name="most">The largest value.</param>
    /// <returns>The length, not negative.</returns>
    internal static Length LengthOf(double points, double most)
    {
        return Length.FromPoints(Math.Round(Math.Clamp(points, 0, most), 2, MidpointRounding.AwayFromZero));
    }

    private static void AppendRuns(Paragraph paragraph, RunFormat? format, List<string> texts)
    {
        if (texts.Count == 0)
        {
            return;
        }

        string text = texts.Count == 1 ? texts[0] : string.Concat(texts);
        texts.Clear();
        for (int start = 0; start < text.Length;)
        {
            // A run has a limit of its own, which one paragraph of HTML can reach.
            int end = Math.Min(text.Length, start + MaxRunLength);
            if (end < text.Length && char.IsHighSurrogate(text[end - 1]))
            {
                end--;
            }

            string part = start == 0 && end == text.Length ? text : text[start..end];
            RunProperties properties = new();
            Apply(format!, properties, part);
            paragraph.AppendRun(part, properties);
            start = end;
        }
    }

    private static void Apply(RunFormat format, RunProperties properties, string text)
    {
        if (ReferenceEquals(format, s_nothing))
        {
            return;
        }

        properties.Bold = format.Bold;
        properties.Italic = format.Italic;
        properties.Underline = format.Underline;
        properties.Strike = format.Strike;
        properties.Baseline = format.Baseline;
        properties.Size = format.SizeCentipoints is { } size ? Length.FromPoints(size / 100d) : null;
        properties.Spacing = format.SpacingCentipoints is { } spacing ? Length.FromPoints(spacing / 100d) : null;
        properties.Caps = format.Caps;
        properties.Language = format.Language;
        properties.ClickHyperlink = format.Link;
        properties.Fill = format.Color is { } color ? Fill.Solid(color) : null;
        properties.Highlight = format.Highlight;
        if (format.Font is { } font)
        {
            properties.Latin = font.Latin;
            (bool hasEastAsian, bool hasComplex) = ScriptsOf(text);
            properties.EastAsian = hasEastAsian ? font.EastAsian : null;
            properties.ComplexScript = hasComplex ? font.ComplexScript : null;
        }
    }

    // Whether PowerPoint draws characters of the text with the font for East Asian or for complex scripts.
    private static (bool EastAsian, bool Complex) ScriptsOf(string text)
    {
        bool eastAsian = false;
        bool complex = false;
        foreach (char c in text)
        {
            if (c < '\u0590')
            {
                continue;
            }

            eastAsian |= c is (>= '\u1100' and <= '\u11FF') or (>= '\u2E80' and <= '\u9FFF') or (>= '\uA960' and <= '\uA97F') or (>= '\uAC00' and <= '\uD7FF')
                or (>= '\uD840' and <= '\uD8BF') or (>= '\uF900' and <= '\uFAFF') or (>= '\uFE30' and <= '\uFE4F') or (>= '\uFF00' and <= '\uFFEF');
            complex |= c is <= '\u109F' or (>= '\u1780' and <= '\u17FF') or (>= '\uFB1D' and <= '\uFDFF') or (>= '\uFE70' and <= '\uFEFE');
        }

        return (eastAsian, complex);
    }

    private static long ToEmu(double points)
    {
        return (long)Math.Round(Math.Clamp(points * Length.EmuPerPoint, -MaxMarginEmu, MaxMarginEmu), MidpointRounding.AwayFromZero);
    }

    private void MapParagraph(HtmlTextBlock block, ParagraphProperties properties, ComputedStyle? title)
    {
        ComputedStyle style = block.Format.Style;
        TextDirection direction = block.Override ?? style.Direction;
        if (_writesAll || block.Override is not null || style.IsDeclared(CssProperty.Direction))
        {
            properties.RightToLeft = direction == TextDirection.Rtl;
        }

        if (_writesAll || style.IsDeclared(CssProperty.TextAlign))
        {
            bool isRightToLeft = direction == TextDirection.Rtl;
            properties.Alignment = style.TextAlign switch
            {
                TextAlignKind.Center => TextAlignment.Center,
                TextAlignKind.Justify => TextAlignment.Justify,
                TextAlignKind.Left => TextAlignment.Left,
                TextAlignKind.Right => TextAlignment.Right,
                TextAlignKind.Start => isRightToLeft ? TextAlignment.Right : TextAlignment.Left,
                _ => isRightToLeft ? TextAlignment.Left : TextAlignment.Right,
            };
        }

        if (_writesAll || style.IsDeclared(CssProperty.LineHeight))
        {
            properties.LineSpacing = style.LineHeight.Kind switch
            {
                LineHeightKind.Normal => null,
                LineHeightKind.Length => TextSpacing.FromPoints(LengthOf(style.LineHeight.Value, 1584)),
                _ => TextSpacing.FromPercent(Ratio.FromFraction(Math.Clamp(style.LineHeight.Value / NormalLineHeight, 0, 132))),
            };
        }

        // The space around a title, its indentation and its bullet are those of the layout.
        if (title is not null && !_writesAll)
        {
            properties.SpaceBefore = title.OriginOf(CssProperty.MarginTop) == StyleOrigin.Author ? SpaceOf(block.SpaceBefore) : null;
            properties.SpaceAfter = title.OriginOf(CssProperty.MarginBottom) == StyleOrigin.Author ? SpaceOf(block.SpaceAfter) : null;
            return;
        }

        properties.SpaceBefore = SpaceOf(block.SpaceBefore);
        properties.SpaceAfter = SpaceOf(block.SpaceAfter);
        MapIndents(block, properties, style);
    }

    private void MapIndents(HtmlTextBlock block, ParagraphProperties properties, ComputedStyle style)
    {
        bool isIndentDeclared = style.OriginOf(CssProperty.TextIndent) == StyleOrigin.Author;
        double? left = block.MarginLeft ?? (_writesAll ? 0 : null);
        if (block.ListDepth > 0)
        {
            properties.Level = Math.Min(block.ListDepth - 1, MaxLevel);
            properties.Bullet = block.Marker?.Bullet ?? new Bullet.None();
            properties.BulletFont = block.Marker?.Font is { } font ? new BulletTypeface.Explicit(font) : null;
            bool hangs = block.Marker is not null && !isIndentDeclared;
            properties.Indent = new Length(isIndentDeclared ? ToEmu(style.TextIndentPoints) : hangs ? -HangingIndentEmu : 0);
            if (left is { } margin)
            {
                // The marker has no room left of the text box.
                properties.MarginLeft = new Length(Math.Max(hangs ? HangingIndentEmu : 0, ToEmu(margin)));
            }

            return;
        }

        if (left is { } own)
        {
            properties.MarginLeft = new Length(Math.Max(0, ToEmu(own)));
        }

        if (_writesAll)
        {
            properties.Bullet = new Bullet.None();
        }

        if (_writesAll || isIndentDeclared)
        {
            properties.Indent = new Length(ToEmu(style.TextIndentPoints));
        }
    }

    private static TextSpacing? SpaceOf(double? points)
    {
        return points is { } space ? TextSpacing.FromPoints(LengthOf(space, 1584)) : null;
    }

    private RunFormat FormatOf(InlineFormat format, ComputedStyle? title)
    {
        if (!_formats.TryGetValue((format, title), out RunFormat? known))
        {
            known = MakeFormat(format, title);
            _formats.Add((format, title), known);
        }

        return known;
    }

    private RunFormat MakeFormat(InlineFormat format, ComputedStyle? title)
    {
        ComputedStyle style = format.Style;
        bool IsWritten(CssProperty property)
        {
            return _writesAll || style.IsDeclared(property);
        }

        bool isBold = style.FontWeight >= 600;
        bool isItalic = style.FontStyle != FontStyleKind.Normal;
        bool isHeadingWeight = title is not null && !_writesAll && style.OriginOf(CssProperty.FontWeight) == StyleOrigin.UserAgentSemantic && style.FontWeight == title.FontWeight;
        bool isHeadingSize = title is not null && !_writesAll && style.OriginOf(CssProperty.FontSize) == StyleOrigin.UserAgentSemantic && Math.Abs(format.FontSizePoints - title.FontSizePoints) < 1e-9;
        var result = new RunFormat
        {
            Bold = _writesAll ? isBold : !IsWritten(CssProperty.FontWeight) || isHeadingWeight ? null : isBold ? true : format.IsInBold || _isTargetBold ? false : null,
            Italic = _writesAll ? isItalic : !IsWritten(CssProperty.FontStyle) ? null : isItalic ? true : format.IsInItalic || _isTargetItalic ? false : null,
            Baseline = format.Baseline is { } shift ? Ratio.FromFraction(Math.Round(shift, 5)) : _writesAll ? Ratio.Zero : null,
            SizeCentipoints = (_writesAll || format.IsSizeDeclared) && !isHeadingSize ? SizeOf(format.FontSizePoints) : null,
            SpacingCentipoints = IsWritten(CssProperty.LetterSpacing) ? (int)Math.Round(Math.Clamp(style.LetterSpacingPoints * 100, -400_000, 400_000), MidpointRounding.AwayFromZero) : null,
            Color = IsWritten(CssProperty.Color) ? ColorOf(style.Color, new CssColor(default, 1, false)) : null,
            Highlight = format.Highlight is { } highlight ? ColorSpec.FromSrgb(highlight.Rgb) : null,
            Font = IsWritten(CssProperty.FontFamily) ? FontOf(style.FontFamily) : null,
            Language = format.Language,
            Link = format.Link,
        };
        if (IsWritten(CssProperty.TextTransform) || IsWritten(CssProperty.FontVariantCaps))
        {
            result = result with
            {
                Caps = style.TextTransform == TextTransformKind.Uppercase ? TextCaps.All
                    : style.FontVariantCaps is FontVariantCapsKind.SmallCaps or FontVariantCapsKind.AllSmallCaps ? TextCaps.Small
                    : TextCaps.None,
            };
        }

        TextDecorationLines lines = style.EffectiveTextDecoration;
        if (!_writesAll && !format.IsDecorationDeclared)
        {
            return result == s_nothing ? s_nothing : result;
        }

        if ((lines & (TextDecorationLines.Overline | TextDecorationLines.Blink)) != 0)
        {
            _conversion.ReportCss("text-decoration-line");
        }

        // A line that the document does not draw is not mentioned beside one that it does; without any line, none takes the underline away (SR-IMP-062).
        bool isStruck = lines.HasFlag(TextDecorationLines.LineThrough);
        result = result with
        {
            Underline = lines.HasFlag(TextDecorationLines.Underline) ? UnderlineOf(format) : isStruck && !_writesAll ? null : TextUnderline.None,
            Strike = !isStruck ? _writesAll ? TextStrike.None : null
                : format.StrikeStyle == TextDecorationStyleKind.Double ? TextStrike.Double
                : TextStrike.Single,
        };
        return result == s_nothing ? s_nothing : result;
    }

    private static int SizeOf(double points)
    {
        return (int)Math.Clamp(Math.Round(points * 10, MidpointRounding.AwayFromZero) * 10, 100, 400_000);
    }

    private static TextUnderline UnderlineOf(InlineFormat format)
    {
        bool isHeavy = format.UnderlineThickness >= HeavyThicknessPoints;
        return format.UnderlineStyle switch
        {
            TextDecorationStyleKind.Double => TextUnderline.Double,
            TextDecorationStyleKind.Dotted => isHeavy ? TextUnderline.DottedHeavy : TextUnderline.Dotted,
            TextDecorationStyleKind.Dashed => isHeavy ? TextUnderline.DashHeavy : TextUnderline.Dash,
            TextDecorationStyleKind.Wavy => isHeavy ? TextUnderline.WavyHeavy : TextUnderline.Wavy,
            _ => isHeavy ? TextUnderline.Heavy : TextUnderline.Single,
        };
    }

    // The choice of the caller, else the first family that is a font, else what stands for the first generic one (SR-IMP-066).
    private RunFonts? FontOf(IReadOnlyList<FontFamilyName> families)
    {
        if (families.Count == 0)
        {
            // The initial font of CSS is that of the browser; here it is that of the presentation.
            return RunFonts.Theme;
        }

        if (_conversion.Options.ChooseFontFamily?.Invoke([.. families.Select(static family => family.Name)]) is { Length: > 0 } chosen)
        {
            return RunFonts.Named(Clean(chosen));
        }

        foreach (FontFamilyName family in families)
        {
            if (!IsGeneric(family) && Clean(family.Name) is { Length: > 0 } name)
            {
                return RunFonts.Named(name);
            }
        }

        foreach (FontFamilyName family in families)
        {
            switch (family.Name.ToLowerInvariant())
            {
                case "system-ui" or "ui-sans-serif" or "ui-rounded" or "sans-serif" or "-apple-system" or "blinkmacsystemfont":
                    return RunFonts.Theme;
                case "serif" or "ui-serif":
                    return RunFonts.Named("Times New Roman");
                case "monospace" or "ui-monospace":
                    return RunFonts.Named("Courier New");
                case "cursive":
                    return RunFonts.Named("Comic Sans MS");
                case "fantasy":
                    return RunFonts.Named("Impact");
                default:
                    break;
            }
        }

        return null;
    }

    // Two names that browsers know as the font of the system are no fonts that a presentation can name.
    private static bool IsGeneric(FontFamilyName family)
    {
        return family.IsGeneric || family.Name.Equals("-apple-system", StringComparison.OrdinalIgnoreCase) || family.Name.Equals("BlinkMacSystemFont", StringComparison.OrdinalIgnoreCase);
    }

    // A name comes from the document: no control characters, and no reference to a theme font, which "+mn-lt" would be.
    private static string Clean(string name)
    {
        return string.Concat(name.EnumerateRunes().Where(static rune => rune.Value >= ' ' && rune.Value is not (0xFFFE or 0xFFFF))).TrimStart('+', ' ').TrimEnd();
    }

    /// <summary>The fonts of a run for its scripts.</summary>
    private sealed record RunFonts(TextFont Latin, TextFont EastAsian, TextFont ComplexScript)
    {
        internal static RunFonts Theme { get; } = new(
            TextFont.FromTheme(ThemeFontRef.MinorLatin),
            TextFont.FromTheme(ThemeFontRef.MinorEastAsian),
            TextFont.FromTheme(ThemeFontRef.MinorComplexScript));

        internal static RunFonts Named(string name)
        {
            var font = new TextFont(name);
            return new RunFonts(font, font, font);
        }
    }

    /// <summary>The run properties that one formatting gives; texts with equal ones are one run.</summary>
    private sealed record RunFormat
    {
        internal bool? Bold { get; init; }

        internal bool? Italic { get; init; }

        internal TextUnderline? Underline { get; init; }

        internal TextStrike? Strike { get; init; }

        internal Ratio? Baseline { get; init; }

        internal int? SizeCentipoints { get; init; }

        internal int? SpacingCentipoints { get; init; }

        internal TextCaps? Caps { get; init; }

        internal RunFonts? Font { get; init; }

        internal ColorSpec? Color { get; init; }

        internal ColorSpec? Highlight { get; init; }

        internal string? Language { get; init; }

        internal Hyperlink? Link { get; init; }
    }

    private sealed class FormatComparer : IEqualityComparer<(InlineFormat Format, ComputedStyle? Title)>
    {
        public bool Equals((InlineFormat Format, ComputedStyle? Title) x, (InlineFormat Format, ComputedStyle? Title) y)
        {
            return ReferenceEquals(x.Format, y.Format) && ReferenceEquals(x.Title, y.Title);
        }

        public int GetHashCode((InlineFormat Format, ComputedStyle? Title) obj)
        {
            return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Format);
        }
    }
}
