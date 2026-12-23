// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>
/// The values of a level that later declarations build on. The binary format stores the left margin, the position of the first line, the bullet flag
/// and the bullet character apart, while the model needs them together: an indent is relative to the margin and a bullet names its character.
/// </summary>
/// <param name="LeftMargin">The left margin in master units.</param>
/// <param name="Indent">The position of the first line in master units, from the same origin.</param>
/// <param name="HasBullet">Whether paragraphs of the level have a bullet.</param>
/// <param name="BulletChar">The bullet character.</param>
internal readonly record struct TextLevelState(int LeftMargin, int Indent, bool HasBullet, char BulletChar)
{
    /// <summary>The bullet of a level that no record names a character for; it is the one of the defaults that PowerPoint writes.</summary>
    internal const char DefaultBulletChar = '\u2022';

    /// <summary>Gets the state in front of the first record: no margins and no bullet.</summary>
    internal static TextLevelState Initial => new(0, 0, false, DefaultBulletChar);
}

/// <summary>
/// Maps a <see cref="TextPFException"/> to declared paragraph properties (T22.06.03, FR-PPT-097, SR-PPT-030, SR-PPT-031). Only what the mask names
/// becomes a declared value; values outside the ranges of the model are brought to the nearest one.
/// </summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625, which converted files with the values: <c>charWrap</c> is <c>eaLnBrk</c>, <c>overflow</c> is
/// <c>hangingPunct</c>, and tab positions count from the edge of the text also when the same structure has a left margin.
/// </remarks>
internal static class TextPFExceptionMapper
{
    private const int CharWrap = 1;
    private const int WordWrap = 2;
    private const int Overflow = 4;
    private const int MaxSpacingPercent = 13_200;
    private const long MaxSpacingCentipoints = 158_400;
    private const int MinBulletPercent = 25;
    private const int MaxBulletPercent = 400;
    private const int MaxPoints = 4000;
    private const int UnitsPerPercent = 1000;

    // ST_TextMargin: 0 to 51206400 EMU, which is 32256 master units.
    private const int MaxMargin = 32_256;

    /// <summary>Declares the values.</summary>
    /// <param name="source">The values.</param>
    /// <param name="target">The properties that take them.</param>
    /// <param name="state">The state of the level, which is brought up to date.</param>
    /// <param name="context">The context of the load.</param>
    internal static void Apply(in TextPFException source, ParagraphProperties target, ref TextLevelState state, TextMappingContext context)
    {
        if (source.Masks == PFMasks.None)
        {
            return;
        }

        ApplyBullet(source, target, ref state, context);
        if (source.Has(PFMasks.Align) && TextTables.TryGetAlignment(source.Alignment, out TextAlignment alignment))
        {
            target.Alignment = alignment;
        }

        if (source.Has(PFMasks.LineSpacing))
        {
            target.LineSpacing = ToSpacing(source.LineSpacing);
        }

        if (source.Has(PFMasks.SpaceBefore))
        {
            target.SpaceBefore = ToSpacing(source.SpaceBefore);
        }

        if (source.Has(PFMasks.SpaceAfter))
        {
            target.SpaceAfter = ToSpacing(source.SpaceAfter);
        }

        if (source.Has(PFMasks.LeftMargin | PFMasks.Indent))
        {
            state = state with
            {
                LeftMargin = source.Has(PFMasks.LeftMargin) ? source.LeftMargin : state.LeftMargin,
                Indent = source.Has(PFMasks.Indent) ? source.Indent : state.Indent,
            };
            SetMargins(target, state);
        }

        if (source.Has(PFMasks.DefaultTabSize))
        {
            target.LoadDefaultTabSize(MasterUnits.ToLength(source.DefaultTabSize));
        }

        if (source.Has(PFMasks.TabStops))
        {
            target.LoadTabStops(ToTabStops(source.TabStops));
        }

        if (source.Has(PFMasks.FontAlign) && TextTables.TryGetFontAlignment(source.FontAlign, out FontAlignment fontAlignment))
        {
            target.FontAlignment = fontAlignment;
        }

        if (source.Has(PFMasks.CharWrap))
        {
            target.EastAsianLineBreak = (source.WrapFlags & CharWrap) != 0;
        }

        if (source.Has(PFMasks.WordWrap))
        {
            // The flag says that lines break between words; the model says whether a Latin word may break.
            target.LatinLineBreak = (source.WrapFlags & WordWrap) == 0;
        }

        if (source.Has(PFMasks.Overflow))
        {
            target.HangingPunctuation = (source.WrapFlags & Overflow) != 0;
        }

        if (source.Has(PFMasks.TextDirection))
        {
            target.RightToLeft = source.TextDirection == 1;
        }
    }

    /// <summary>Declares the margins of a state: the indent of the model is the difference of the two positions.</summary>
    /// <param name="target">The properties.</param>
    /// <param name="state">The state.</param>
    internal static void SetMargins(ParagraphProperties target, TextLevelState state)
    {
        int left = Math.Clamp(state.LeftMargin, 0, MaxMargin);
        target.MarginLeft = MasterUnits.ToLength(left);
        target.Indent = MasterUnits.ToLength(Math.Clamp(state.Indent - left, -MaxMargin, MaxMargin));
    }

    /// <summary>Maps tab stops.</summary>
    /// <param name="source">The tab stops, or <see langword="null"/>.</param>
    /// <returns>The tab stops of the model; a type that is not defined is a left tab.</returns>
    internal static TabStop[] ToTabStops(PptTabStop[]? source)
    {
        if (source is null)
        {
            return [];
        }

        var tabs = new TabStop[source.Length];
        for (int i = 0; i < tabs.Length; i++)
        {
            _ = TextTables.TryGetTabAlignment(source[i].Type, out TabAlignment alignment);
            tabs[i] = new TabStop(MasterUnits.ToLength(source[i].Position), alignment);
        }

        return tabs;
    }

    /// <summary>Maps a spacing (SR-PPT-030).</summary>
    /// <param name="value">Not negative: percent; negative: master units, 12.5 hundredths of a point each.</param>
    /// <returns>The spacing.</returns>
    internal static TextSpacing ToSpacing(short value)
    {
        return value >= 0
            ? TextSpacing.FromPercent(new Ratio(Math.Min((int)value, MaxSpacingPercent) * UnitsPerPercent))
            : TextSpacing.FromPoints(Length.FromCentipoints(Math.Min(((-(long)value * 25) + 1) / 2, MaxSpacingCentipoints)));
    }

    /// <summary>Gives a bullet for a character, or the default one for a character that text cannot hold.</summary>
    /// <param name="value">The character.</param>
    /// <returns>The bullet.</returns>
    internal static Bullet ToBullet(char value)
    {
        bool valid = value >= ' ' && !char.IsSurrogate(value) && value < '\uFFFE';
        return new Bullet.Character((valid ? value : TextLevelState.DefaultBulletChar).ToString());
    }

    private static void ApplyBullet(in TextPFException source, ParagraphProperties target, ref TextLevelState state, TextMappingContext context)
    {
        if (source.Has(PFMasks.BulletChar) && source.BulletChar != '\0')
        {
            state = state with { BulletChar = source.BulletChar };
        }

        if (source.Has(PFMasks.HasBullet))
        {
            state = state with { HasBullet = source.IsBulletOn };
            target.Bullet = state.HasBullet ? ToBullet(state.BulletChar) : new Bullet.None();
        }
        else if (source.Has(PFMasks.BulletChar) && state.HasBullet)
        {
            target.Bullet = ToBullet(state.BulletChar);
        }

        // A value is valid when its flag is set; a flag that the mask names and that is not set means that the bullet follows the text.
        if (source.Has(PFMasks.BulletColor) && source.IsBulletColorOwn)
        {
            if (context.MapColor(source.BulletColor) is { } color)
            {
                target.BulletColor = new BulletColor.Explicit(color);
            }
        }
        else if (source.Has(PFMasks.BulletHasColor) && !source.IsBulletColorOwn)
        {
            target.BulletColor = new BulletColor.FollowText();
        }

        if (source.Has(PFMasks.BulletSize) && source.IsBulletSizeOwn)
        {
            if (source.BulletSize != 0)
            {
                target.BulletSize = source.BulletSize > 0
                    ? new BulletSize.Percent(new Ratio(Math.Clamp((int)source.BulletSize, MinBulletPercent, MaxBulletPercent) * UnitsPerPercent))
                    : new BulletSize.Points(new Length(Math.Min(-source.BulletSize, MaxPoints) * Length.EmuPerPoint));
            }
        }
        else if (source.Has(PFMasks.BulletHasSize) && !source.IsBulletSizeOwn)
        {
            target.BulletSize = new BulletSize.FollowText();
        }

        if (source.Has(PFMasks.BulletFont) && source.IsBulletFontOwn)
        {
            if (context.GetTypeface(source.BulletFontRef) is { } font)
            {
                target.BulletFont = new BulletTypeface.Explicit(font);
            }
        }
        else if (source.Has(PFMasks.BulletHasFont) && !source.IsBulletFontOwn)
        {
            target.BulletFont = new BulletTypeface.FollowText();
        }
    }
}
