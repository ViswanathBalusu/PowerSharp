// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Tables.Effective;

/// <summary>
/// The text contribution of the table style to the text of a cell (spec 13 section 6.5, FR-TBL-085): per property, from the highest region of
/// the cell's merge area that declares it. Theme fonts stay references and colors stay unresolved. Reads the model only.
/// </summary>
internal static class TableTextStyleProvider
{
    internal static EffectiveTableTextStyle Resolve(TableStyle? style, IReadOnlyList<TableRegion> regions)
    {
        return new EffectiveTableTextStyle
        {
            Bold = Flag(style, StylePartMerger.FindFlag(style, regions, static text => text.Bold)),
            Italic = Flag(style, StylePartMerger.FindFlag(style, regions, static text => text.Italic)),
            Latin = Value(style, StylePartMerger.Find(style, regions, static part => Font(part, ThemeFontRef.MajorLatin, ThemeFontRef.MinorLatin, static f => f.Latin))),
            EastAsian = Value(style, StylePartMerger.Find(style, regions, static part => Font(part, ThemeFontRef.MajorEastAsian, ThemeFontRef.MinorEastAsian, static f => f.EastAsian))),
            ComplexScript = Value(style, StylePartMerger.Find(style, regions, static part => Font(part, ThemeFontRef.MajorComplexScript, ThemeFontRef.MinorComplexScript, static f => f.ComplexScript))),
            Color = Value(style, StylePartMerger.Find(style, regions, static part => part.Text?.Color ?? (part.Text?.Font as ReferencedTableFontStyle)?.Color)),
        };
    }

    private static TextFont? Font(TableStylePart part, ThemeFontRef major, ThemeFontRef minor, Func<TypefaceTableFontStyle, TextFont?> explicitFont)
    {
        return part.Text?.Font switch
        {
            TypefaceTableFontStyle typefaces => explicitFont(typefaces),
            ReferencedTableFontStyle { Index: TableFontIndex.Major } => TextFont.FromTheme(major),
            ReferencedTableFontStyle { Index: TableFontIndex.Minor } => TextFont.FromTheme(minor),
            _ => null,
        };
    }

    private static EffectiveValue<bool?> Flag(TableStyle? style, (bool Value, TableRegion Region)? found)
    {
        return found is { } flag ? new EffectiveValue<bool?>(flag.Value, SourceLevel.ListStyle, style, flag.Region) : TableResolution.Default<bool?>(null);
    }

    private static EffectiveValue<T?> Value<T>(TableStyle? style, (T Value, TableRegion Region)? found)
        where T : class
    {
        return found is { } value ? new EffectiveValue<T?>(value.Value, SourceLevel.ListStyle, style, value.Region) : TableResolution.Default<T?>(null);
    }
}
