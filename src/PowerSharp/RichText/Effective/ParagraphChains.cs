// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>The chains of the paragraph and bullet properties (spec 11 section 6.1.3).</summary>
internal static class ParagraphChains
{
    internal static readonly TextPropertyChain<Bullet> Bullet = Reference(ParagraphProperty.Bullet, static paragraph => paragraph.Bullet, TextDefaults.Bullet);
    internal static readonly TextPropertyChain<BulletColor> BulletColor =
        Reference(ParagraphProperty.BulletColor, static paragraph => paragraph.BulletColor, TextDefaults.BulletColor);

    internal static readonly TextPropertyChain<BulletSize> BulletSize =
        Reference(ParagraphProperty.BulletSize, static paragraph => paragraph.BulletSize, TextDefaults.BulletSize);

    internal static readonly TextPropertyChain<BulletTypeface> BulletFont =
        Reference(ParagraphProperty.BulletFont, static paragraph => paragraph.BulletFont, TextDefaults.BulletFont);

    private static readonly TextPropertyChain<Length> s_marginLeft = Value(ParagraphProperty.MarginLeft, static paragraph => paragraph.MarginLeft, Length.Zero);
    private static readonly TextPropertyChain<Length> s_marginRight = Value(ParagraphProperty.MarginRight, static paragraph => paragraph.MarginRight, Length.Zero);
    private static readonly TextPropertyChain<Length> s_indent = Value(ParagraphProperty.Indent, static paragraph => paragraph.Indent, Length.Zero);
    private static readonly TextPropertyChain<Length> s_tabSize = Value(ParagraphProperty.DefaultTabSize, static paragraph => paragraph.DefaultTabSize, TextDefaults.TabSize);
    private static readonly TextPropertyChain<bool> s_rightToLeft = Value(ParagraphProperty.RightToLeft, static paragraph => paragraph.RightToLeft, false);
    private static readonly TextPropertyChain<TextAlignment> s_alignment = TextChain.Paragraph(
        ParagraphProperty.Alignment,
        TextChain.Value<ParagraphProperties, TextAlignment>(static paragraph => paragraph.Alignment),
        static query => OfficeDeviations.GetDefaultAlignment(s_rightToLeft.Resolve(query).Value));

    private static readonly TextPropertyChain<bool> s_eastAsianLineBreak =
        Value(ParagraphProperty.EastAsianLineBreak, static paragraph => paragraph.EastAsianLineBreak, true);

    private static readonly TextPropertyChain<bool> s_latinLineBreak = Value(ParagraphProperty.LatinLineBreak, static paragraph => paragraph.LatinLineBreak, false);

    // [MS-OI29500] 2.1.1406(d): PowerPoint hangs punctuation unless a level turns it off.
    private static readonly TextPropertyChain<bool> s_hangingPunctuation =
        Value(ParagraphProperty.HangingPunctuation, static paragraph => paragraph.HangingPunctuation, true);

    private static readonly TextPropertyChain<FontAlignment> s_fontAlignment =
        Value(ParagraphProperty.FontAlignment, static paragraph => paragraph.FontAlignment, FontAlignment.Auto);

    private static readonly TextPropertyChain<TextSpacing> s_lineSpacing =
        Value(ParagraphProperty.LineSpacing, static paragraph => paragraph.LineSpacing, TextDefaults.LineSpacing);

    private static readonly TextPropertyChain<TextSpacing> s_spaceBefore =
        Value(ParagraphProperty.SpaceBefore, static paragraph => paragraph.SpaceBefore, TextDefaults.ParagraphSpacing);

    private static readonly TextPropertyChain<TextSpacing> s_spaceAfter =
        Value(ParagraphProperty.SpaceAfter, static paragraph => paragraph.SpaceAfter, TextDefaults.ParagraphSpacing);

    private static readonly TextPropertyChain<IReadOnlyList<TabStop>> s_tabStops =
        Reference(ParagraphProperty.TabStops, static paragraph => paragraph.TabStops, TextDefaults.TabStops);

    /// <summary>Resolves every paragraph property; the caller resolves the bullet, which depends on the content of the paragraph.</summary>
    internal static EffectiveParagraphProperties Resolve(TextQuery query, EffectiveBullet bullet)
    {
        return new EffectiveParagraphProperties(query)
        {
            Level = query.Level,
            MarginLeft = s_marginLeft.Resolve(query).Value,
            MarginRight = s_marginRight.Resolve(query).Value,
            Indent = s_indent.Resolve(query).Value,
            Alignment = s_alignment.Resolve(query).Value,
            DefaultTabSize = s_tabSize.Resolve(query).Value,
            RightToLeft = s_rightToLeft.Resolve(query).Value,
            EastAsianLineBreak = s_eastAsianLineBreak.Resolve(query).Value,
            LatinLineBreak = s_latinLineBreak.Resolve(query).Value,
            HangingPunctuation = s_hangingPunctuation.Resolve(query).Value,
            FontAlignment = s_fontAlignment.Resolve(query).Value,
            LineSpacing = s_lineSpacing.Resolve(query).Value,
            SpaceBefore = s_spaceBefore.Resolve(query).Value,
            SpaceAfter = s_spaceAfter.Resolve(query).Value,
            TabStops = s_tabStops.Resolve(query).Value is { Count: > 0 } tabs ? Array.AsReadOnly([.. tabs]) : TextDefaults.TabStops,
            Bullet = bullet,
            DefaultRun = RunChains.Resolve(query.WithRun(null)),
        };
    }

    internal static EffectiveExplanation Explain(ParagraphProperty property, TextQuery query)
    {
        return property switch
        {
            ParagraphProperty.MarginLeft => s_marginLeft.Explain(query),
            ParagraphProperty.MarginRight => s_marginRight.Explain(query),
            ParagraphProperty.Indent => s_indent.Explain(query),
            ParagraphProperty.Alignment => s_alignment.Explain(query),
            ParagraphProperty.DefaultTabSize => s_tabSize.Explain(query),
            ParagraphProperty.RightToLeft => s_rightToLeft.Explain(query),
            ParagraphProperty.EastAsianLineBreak => s_eastAsianLineBreak.Explain(query),
            ParagraphProperty.LatinLineBreak => s_latinLineBreak.Explain(query),
            ParagraphProperty.HangingPunctuation => s_hangingPunctuation.Explain(query),
            ParagraphProperty.FontAlignment => s_fontAlignment.Explain(query),
            ParagraphProperty.LineSpacing => s_lineSpacing.Explain(query),
            ParagraphProperty.SpaceBefore => s_spaceBefore.Explain(query),
            ParagraphProperty.SpaceAfter => s_spaceAfter.Explain(query),
            ParagraphProperty.TabStops => s_tabStops.Explain(query),
            ParagraphProperty.Bullet => Bullet.Explain(query),
            ParagraphProperty.BulletColor => BulletColor.Explain(query),
            ParagraphProperty.BulletSize => BulletSize.Explain(query),
            ParagraphProperty.BulletFont => BulletFont.Explain(query),
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "The value is not a member of the enumeration."),
        };
    }

    private static TextPropertyChain<T> Value<T>(ParagraphProperty property, Func<ParagraphProperties, T?> read, T builtInDefault)
        where T : struct
    {
        return TextChain.Paragraph(property, TextChain.Value(read), _ => builtInDefault);
    }

    private static TextPropertyChain<T> Reference<T>(ParagraphProperty property, Func<ParagraphProperties, T?> read, T builtInDefault)
        where T : class
    {
        return TextChain.Paragraph(property, ResolutionChain.Reference(read), _ => builtInDefault);
    }
}
