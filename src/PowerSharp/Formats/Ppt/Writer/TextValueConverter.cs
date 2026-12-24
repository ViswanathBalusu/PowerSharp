// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>The paragraph formatting of a text or of a level of a style, with a value for every bit, in the units of the file.</summary>
/// <param name="Values">The formatting that PowerPoint 97 knows; its masks name every field.</param>
/// <param name="Bullet">The automatic number or picture of the bullet, or the default value for neither.</param>
internal readonly record struct ParagraphValues(TextPFException Values, BulletExtension Bullet);

/// <summary>The character formatting of a run or of a level of a style, with a value for every bit, in the units of the file.</summary>
/// <param name="Values">The formatting that PowerPoint 97 knows; its masks name every field.</param>
/// <param name="ComplexScriptFont">The index in the font collection of PowerPoint 2002, or <see cref="FontTableBuilder.NoFont"/>.</param>
internal readonly record struct CharacterValues(TextCFException Values, ushort ComplexScriptFont);

/// <summary>The bullet formatting that a <c>TextPFException9</c> has.</summary>
/// <param name="Picture">The index of the picture plus one, or 0.</param>
/// <param name="IsNumbered">Whether the bullet is an automatic number.</param>
/// <param name="Scheme">The value of the numbering scheme.</param>
/// <param name="StartAt">The first number.</param>
internal readonly record struct BulletExtension(int Picture, bool IsNumbered, ushort Scheme, short StartAt)
{
    private const uint PictureBit = 1u << 23;
    private const uint SchemeBit = 1u << 24;
    private const uint NumberedBit = 1u << 25;

    internal void Write(RecordWriter writer)
    {
        writer.WriteUInt32((Picture > 0 ? PictureBit : 0) | (IsNumbered ? SchemeBit | NumberedBit : 0));
        if (Picture > 0)
        {
            writer.WriteUInt16((ushort)(Picture - 1));
        }

        if (IsNumbered)
        {
            writer.WriteUInt16(1);
            writer.WriteUInt16(Scheme);
            writer.WriteInt16(StartAt);
        }
    }
}

/// <summary>
/// Converts the effective formatting of text to the values of the file (FR-PPT-319, FR-PPT-320), the inverse of <see cref="TextPFExceptionMapper"/> and
/// <see cref="TextCFExceptionMapper"/>.
/// </summary>
/// <remarks>
/// Every result has all values, so that two of them can be compared field by field; <see cref="Reduce(in TextPFException, in TextPFException, PFMasks)"/> leaves those that differ from
/// what the text inherits in the file. What the format does not have is reported by the conversion planner, and written as its rules say: the first stop of a gradient, the
/// foreground of a pattern, any underline as a single one.
/// </remarks>
internal sealed class TextValueConverter
{
    /// <summary>Every bit of the paragraph masks: bit 9 is reserved and bits 22 to 31 belong to the extensions.</summary>
    internal const PFMasks AllParagraphBits = (PFMasks)0x003F_FDFF;

    /// <summary>The bits that a text states in its ruler.</summary>
    internal const PFMasks RulerBits = PFMasks.LeftMargin | PFMasks.Indent | PFMasks.DefaultTabSize | PFMasks.TabStops;

    /// <summary>Every bit of the character masks, as PowerPoint writes them for the first level of a master style.</summary>
    internal const CFMasks AllCharacterBits = (CFMasks)0x00EF_FFFF;

    private const CFMasks FlagBits = CFMasks.Bold | CFMasks.Italic | CFMasks.Underline | CFMasks.Shadow | CFMasks.Kumi | CFMasks.Emboss;
    private const PFMasks NumberBits = PFMasks.HasBullet | PFMasks.BulletChar;
    private const int UnitsPerPercent = 1000;
    private const int MaxPosition = 100;
    private const ushort BulletIsOn = 1;
    private const ushort BulletHasOwnFont = 2;
    private const ushort BulletHasOwnColor = 4;
    private const ushort BulletHasOwnSize = 8;

    private readonly FontTableBuilder _fonts;
    private readonly Func<ImageReference, int?>? _pictures;
    private readonly bool _dropsApproximations;

    /// <summary>Initializes a new instance of the <see cref="TextValueConverter"/> class.</summary>
    /// <param name="fonts">The fonts of the file.</param>
    /// <param name="pictures">Gives the index of a bullet picture in the file, or <see langword="null"/> for one that the file does not get.</param>
    /// <param name="dropsApproximations">Whether a fill or underline that the format has only something like is left out.</param>
    internal TextValueConverter(FontTableBuilder fonts, Func<ImageReference, int?>? pictures, bool dropsApproximations = false)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        _fonts = fonts;
        _pictures = pictures;
        _dropsApproximations = dropsApproximations;
    }

    /// <summary>Converts the formatting of a paragraph.</summary>
    /// <param name="query">The paragraph, or a level of a style.</param>
    /// <param name="bullet">Its bullet.</param>
    /// <returns>The values.</returns>
    internal ParagraphValues ToParagraph(TextQuery query, EffectiveBullet bullet)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(bullet);
        EffectiveParagraphProperties source = ParagraphChains.Resolve(query, bullet);
        BulletSize? size = ParagraphChains.BulletSize.Resolve(query).Value is { } own and not BulletSize.FollowText ? own : null;
        long left = MasterUnits.FromLength(source.MarginLeft);
        var values = new TextPFException
        {
            Masks = AllParagraphBits,
            BulletFlags = (ushort)((bullet.Kind == BulletKind.None ? 0 : BulletIsOn) | (bullet.FontFollowsText ? 0 : BulletHasOwnFont)
                | (bullet.ColorFollowsText ? 0 : BulletHasOwnColor) | (size is null ? 0 : BulletHasOwnSize)),
            BulletChar = bullet.Character is { Length: > 0 } character ? character[0] : TextLevelState.DefaultBulletChar,
            BulletFontRef = bullet.FontFollowsText || bullet.Font is not { } font ? (ushort)0 : GetBulletFont(font),
            BulletSize = ToBulletSize(size),
            BulletColor = bullet.ColorFollowsText || bullet.Color is not { } color
                ? new ColorIndexStruct(0, 0, 0, ColorIndexStruct.Undefined)
                : ToColor(color, query.Scope.Theme),
            Alignment = TextTables.FromAlignment(source.Alignment),
            LineSpacing = ToSpacing(source.LineSpacing),
            SpaceBefore = ToSpacing(source.SpaceBefore),
            SpaceAfter = ToSpacing(source.SpaceAfter),
            LeftMargin = ToInt16(left),
            Indent = ToInt16(MasterUnits.FromLength(source.MarginLeft + source.Indent)),
            DefaultTabSize = (ushort)Math.Clamp(MasterUnits.FromLength(source.DefaultTabSize), 0, ushort.MaxValue),
            TabStops = ToTabStops(source.TabStops),
            FontAlign = TextTables.FromFontAlignment(source.FontAlignment),
            WrapFlags = (ushort)((source.EastAsianLineBreak ? 1 : 0) | (source.LatinLineBreak ? 0 : 2) | (source.HangingPunctuation ? 4 : 0)),
            TextDirection = source.RightToLeft ? (ushort)1 : (ushort)0,
        };
        return new ParagraphValues(values, ToExtension(bullet));
    }

    /// <summary>Converts the formatting of a run.</summary>
    /// <param name="source">The effective formatting.</param>
    /// <param name="theme">The theme that resolves its colors.</param>
    /// <param name="emboss">Whether the run has the emboss flag of the format, which the model keeps only for a file that had it.</param>
    /// <returns>The values.</returns>
    internal CharacterValues ToCharacters(EffectiveRunProperties source, EffectiveTheme? theme, bool emboss = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ushort latin = _fonts.GetIndex(source.Latin.Typeface, source.Latin.Declared);
        CFMasks style = (source.Bold ? CFMasks.Bold : CFMasks.None)
            | (source.Italic ? CFMasks.Italic : CFMasks.None)
            | (source.Underline == TextUnderline.None || (_dropsApproximations && source.Underline != TextUnderline.Single) ? CFMasks.None : CFMasks.Underline)
            | (source.Effects is EffectList { OuterShadow: not null } ? CFMasks.Shadow : CFMasks.None)
            | (source.Kumimoji ? CFMasks.Kumi : CFMasks.None)
            | (emboss ? CFMasks.Emboss : CFMasks.None);
        var values = new TextCFException
        {
            Masks = AllCharacterBits,
            FontStyle = (ushort)style,
            FontRef = latin,
            OldEastAsianFontRef = _fonts.GetIndex(source.EastAsian.Typeface, source.EastAsian.Declared),
            AnsiFontRef = latin,
            SymbolFontRef = _fonts.GetIndex(source.Symbol?.Typeface, source.Symbol?.Declared),
            FontSize = (short)Math.Clamp((source.Size.Emu + (Length.EmuPerPoint / 2)) / Length.EmuPerPoint, 1, 4000),
            Color = ToColor(source.Fill, theme),
            Position = (short)Math.Clamp(RoundPercent(source.Baseline), -MaxPosition, MaxPosition),
        };
        return new CharacterValues(values, _fonts.GetIndex10(source.ComplexScript.Typeface, source.ComplexScript.Declared));
    }

    /// <summary>Converts a level of a style without any text.</summary>
    /// <param name="scope">The scope whose lists are read.</param>
    /// <param name="level">The level, from 0.</param>
    /// <returns>The values.</returns>
    internal (ParagraphValues Paragraph, CharacterValues Characters) ToLevel(TextScope scope, int level)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var query = new TextQuery(scope, level, null, null);
        EffectiveRunProperties run = RunChains.ResolveAll(query);
        return (ToParagraph(query, BulletResolver.Resolve(query, run, hasText: true)), ToCharacters(run, scope.Theme));
    }

    /// <summary>Keeps the paragraph values that differ from others and those that are named.</summary>
    /// <param name="value">The values.</param>
    /// <param name="inherited">What applies when a value is not written.</param>
    /// <param name="declared">The values that are written in any case.</param>
    /// <returns>The values with the masks of what is written.</returns>
    internal static TextPFException Reduce(in TextPFException value, in TextPFException inherited, PFMasks declared)
    {
        var changedFlags = (PFMasks)(value.BulletFlags ^ inherited.BulletFlags);
        PFMasks masks = (declared & AllParagraphBits)
            | (changedFlags & PFMasks.AnyBulletFlag)
            | (value.BulletChar != inherited.BulletChar ? PFMasks.BulletChar : PFMasks.None)
            | (value.IsBulletFontOwn && value.BulletFontRef != inherited.BulletFontRef ? PFMasks.BulletHasFont | PFMasks.BulletFont : PFMasks.None)
            | (value.IsBulletColorOwn && value.BulletColor != inherited.BulletColor ? PFMasks.BulletHasColor | PFMasks.BulletColor : PFMasks.None)
            | (value.IsBulletSizeOwn && value.BulletSize != inherited.BulletSize ? PFMasks.BulletHasSize | PFMasks.BulletSize : PFMasks.None)
            | (value.Alignment != inherited.Alignment ? PFMasks.Align : PFMasks.None)
            | (value.LineSpacing != inherited.LineSpacing ? PFMasks.LineSpacing : PFMasks.None)
            | (value.SpaceBefore != inherited.SpaceBefore ? PFMasks.SpaceBefore : PFMasks.None)
            | (value.SpaceAfter != inherited.SpaceAfter ? PFMasks.SpaceAfter : PFMasks.None)
            | (value.LeftMargin != inherited.LeftMargin ? PFMasks.LeftMargin : PFMasks.None)
            | (value.Indent != inherited.Indent ? PFMasks.Indent : PFMasks.None)
            | (value.DefaultTabSize != inherited.DefaultTabSize ? PFMasks.DefaultTabSize : PFMasks.None)
            | (HasSameTabs(value, inherited) ? PFMasks.None : PFMasks.TabStops)
            | (value.FontAlign != inherited.FontAlign ? PFMasks.FontAlign : PFMasks.None)
            | ((PFMasks)((uint)(value.WrapFlags ^ inherited.WrapFlags) << 17) & PFMasks.AnyWrapFlag)
            | (value.TextDirection != inherited.TextDirection ? PFMasks.TextDirection : PFMasks.None);

        // The flag that says that a value is the bullet's own goes with the value: a reader takes a value whose flag is not set for none.
        if (value.IsBulletFontOwn && (masks & PFMasks.BulletHasFont) != 0)
        {
            masks |= PFMasks.BulletFont;
        }

        if (value.IsBulletColorOwn && (masks & PFMasks.BulletHasColor) != 0)
        {
            masks |= PFMasks.BulletColor;
        }

        if (value.IsBulletSizeOwn && (masks & PFMasks.BulletHasSize) != 0)
        {
            masks |= PFMasks.BulletSize;
        }

        return value with { Masks = masks };
    }

    /// <summary>Keeps the character values that differ from others and those that are named.</summary>
    /// <param name="value">The values.</param>
    /// <param name="inherited">What applies when a value is not written.</param>
    /// <param name="declared">The values that are written in any case.</param>
    /// <returns>The values with the masks of what is written.</returns>
    internal static TextCFException Reduce(in TextCFException value, in TextCFException inherited, CFMasks declared)
    {
        CFMasks masks = (declared & AllCharacterBits)
            | ((CFMasks)(uint)(value.FontStyle ^ inherited.FontStyle) & FlagBits)
            | (value.FontRef != inherited.FontRef ? CFMasks.Typeface | CFMasks.AnsiTypeface : CFMasks.None)
            | (value.OldEastAsianFontRef != inherited.OldEastAsianFontRef ? CFMasks.OldEastAsianTypeface : CFMasks.None)
            | (value.SymbolFontRef != inherited.SymbolFontRef ? CFMasks.SymbolTypeface : CFMasks.None)
            | (value.FontSize != inherited.FontSize ? CFMasks.Size : CFMasks.None)
            | (value.Color != inherited.Color ? CFMasks.Color : CFMasks.None)
            | (value.Position != inherited.Position ? CFMasks.Position : CFMasks.None);
        return value with { Masks = masks };
    }

    /// <summary>Gives the masks of what a paragraph declares itself.</summary>
    /// <param name="source">The properties of the paragraph.</param>
    /// <returns>The masks.</returns>
    internal static PFMasks GetDeclared(ParagraphProperties source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (source.Bullet is null ? PFMasks.None : source.Bullet is Bullet.None ? PFMasks.HasBullet : NumberBits)
            | (source.BulletFont is null ? PFMasks.None : PFMasks.BulletHasFont)
            | (source.BulletColor is null ? PFMasks.None : PFMasks.BulletHasColor)
            | (source.BulletSize is null ? PFMasks.None : PFMasks.BulletHasSize)
            | (source.Alignment is null ? PFMasks.None : PFMasks.Align)
            | (source.LineSpacing is null ? PFMasks.None : PFMasks.LineSpacing)
            | (source.SpaceBefore is null ? PFMasks.None : PFMasks.SpaceBefore)
            | (source.SpaceAfter is null ? PFMasks.None : PFMasks.SpaceAfter)
            | (source.MarginLeft is null ? PFMasks.None : PFMasks.LeftMargin | PFMasks.Indent)
            | (source.Indent is null ? PFMasks.None : PFMasks.Indent)
            | (source.DefaultTabSize is null ? PFMasks.None : PFMasks.DefaultTabSize)
            | (source.TabStops is null ? PFMasks.None : PFMasks.TabStops)
            | (source.FontAlignment is null ? PFMasks.None : PFMasks.FontAlign)
            | (source.EastAsianLineBreak is null ? PFMasks.None : PFMasks.CharWrap)
            | (source.LatinLineBreak is null ? PFMasks.None : PFMasks.WordWrap)
            | (source.HangingPunctuation is null ? PFMasks.None : PFMasks.Overflow)
            | (source.RightToLeft is null ? PFMasks.None : PFMasks.TextDirection);
    }

    /// <summary>Gives the masks of what a run declares itself.</summary>
    /// <param name="source">The properties of the run.</param>
    /// <returns>The masks.</returns>
    internal static CFMasks GetDeclared(RunProperties source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (source.Bold is null ? CFMasks.None : CFMasks.Bold)
            | (source.Italic is null ? CFMasks.None : CFMasks.Italic)
            | (source.Underline is null ? CFMasks.None : CFMasks.Underline)
            | (source.Effects is null ? CFMasks.None : CFMasks.Shadow)
            | (source.Kumimoji is null ? CFMasks.None : CFMasks.Kumi)
            | (source.Latin is null ? CFMasks.None : CFMasks.Typeface | CFMasks.AnsiTypeface)
            | (source.EastAsian is null ? CFMasks.None : CFMasks.OldEastAsianTypeface)
            | (source.Symbol is null ? CFMasks.None : CFMasks.SymbolTypeface)
            | (source.Size is null ? CFMasks.None : CFMasks.Size)
            | (source.Fill is null ? CFMasks.None : CFMasks.Color)
            | (source.Baseline is null ? CFMasks.None : CFMasks.Position);
    }

    /// <summary>Converts a color.</summary>
    /// <param name="color">The color.</param>
    /// <param name="theme">The theme that resolves it.</param>
    /// <returns>The entry of the color scheme when the color is one of its eight without changes, else the RGB color.</returns>
    internal static ColorIndexStruct ToColor(ColorSpec color, EffectiveTheme? theme)
    {
        if (color.Kind == ColorKind.Scheme && color.Transforms.Count == 0 && ColorSchemeMap.TryGetIndex(color.Scheme, out int index))
        {
            return new ColorIndexStruct(0, 0, 0, (byte)index);
        }

        if (theme is null)
        {
            return new ColorIndexStruct(0, 0, 0, ColorIndexStruct.SRgb);
        }

        var rgb = Quantization.ToRgb24(theme.Resolve(color));
        return new ColorIndexStruct(rgb.R, rgb.G, rgb.B, ColorIndexStruct.SRgb);
    }

    /// <summary>Converts a line, paragraph or text spacing.</summary>
    /// <param name="value">The spacing.</param>
    /// <returns>Percent from 0, or master units below 0.</returns>
    internal static short ToSpacing(TextSpacing value)
    {
        return value.Unit == TextSpacingUnit.Points
            ? (short)-Math.Min(((value.Points.ToCentipoints() * 2) + 12) / 25, short.MaxValue)
            : (short)Math.Clamp(RoundPercent(value.Percent), 0, 13_200);
    }

    private ColorIndexStruct ToColor(Fill fill, EffectiveTheme? theme)
    {
        ColorSpec? color = fill switch
        {
            SolidFill solid => solid.Color,
            not SolidFill when _dropsApproximations => null,
            GradientFill { Stops: { Count: > 0 } stops } => stops[0].Color,
            PatternFill pattern => pattern.Foreground,
            _ => null,
        };
        return ToColor(color ?? ColorSpec.FromScheme(SchemeColor.Text1), theme);
    }

    private static int RoundPercent(Ratio value)
    {
        return (int)Math.Round((double)value.Units / UnitsPerPercent, MidpointRounding.AwayFromZero);
    }

    private static short ToInt16(long value)
    {
        return (short)Math.Clamp(value, short.MinValue, short.MaxValue);
    }

    private static short ToBulletSize(BulletSize? size)
    {
        return size switch
        {
            BulletSize.Percent percent => (short)Math.Clamp(RoundPercent(percent.Value), 25, 400),
            BulletSize.Points points => (short)-Math.Clamp((points.Value.Emu + (Length.EmuPerPoint / 2)) / Length.EmuPerPoint, 1, 4000),
            _ => 100,
        };
    }

    private static PptTabStop[] ToTabStops(IReadOnlyList<TabStop> source)
    {
        if (source.Count == 0)
        {
            return [];
        }

        var tabs = new PptTabStop[source.Count];
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i] = new PptTabStop(ToInt16(MasterUnits.FromLength(source[i].Position)), TextTables.FromTabAlignment(source[i].Alignment));
        }

        return tabs;
    }

    private static bool HasSameTabs(in TextPFException value, in TextPFException other)
    {
        return (value.TabStops ?? []).AsSpan().SequenceEqual(other.TabStops ?? []);
    }

    private ushort GetBulletFont(ResolvedTextFont font)
    {
        ushort index = _fonts.GetIndex(font.Typeface, font.Declared);
        return index == FontTableBuilder.NoFont ? (ushort)0 : index;
    }

    private BulletExtension ToExtension(EffectiveBullet bullet)
    {
        if (bullet is { Kind: BulletKind.AutoNumber, Scheme: { } scheme } && AutoNumberSchemeMap.TryGetValue(scheme, out ushort value))
        {
            return new BulletExtension(0, true, value, ToInt16(bullet.StartAt));
        }

        return bullet is { Kind: BulletKind.Picture, Picture: { } picture } && _pictures?.Invoke(picture) is { } index
            ? new BulletExtension(index + 1, false, 0, 0)
            : default;
    }
}
