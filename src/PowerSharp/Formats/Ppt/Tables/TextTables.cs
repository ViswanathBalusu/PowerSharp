// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>The text types of <c>TextTypeEnum</c> ([MS-PPT] section 2.13.33), which are also the instances of <c>TextMasterStyleAtom</c>.</summary>
internal enum PptTextType : uint
{
    /// <summary>Title placeholder text.</summary>
    Title = 0,

    /// <summary>Body placeholder text.</summary>
    Body = 1,

    /// <summary>Notes placeholder text.</summary>
    Notes = 2,

    /// <summary>Any other text.</summary>
    Other = 4,

    /// <summary>Center body placeholder text, the subtitle.</summary>
    CenterBody = 5,

    /// <summary>Center title placeholder text.</summary>
    CenterTitle = 6,

    /// <summary>Half-sized body placeholder text.</summary>
    HalfBody = 7,

    /// <summary>Quarter-sized body placeholder text.</summary>
    QuarterBody = 8,
}

/// <summary>The text tables of spec 22 section 5.3.2.</summary>
internal static class TextTables
{
    /// <summary>The number of values of <see cref="PptTextType"/>, the one that is not used included.</summary>
    internal const int TextTypeCount = 9;

    // TextAlignmentEnum 0 to 6.
    private static readonly TextAlignment[] s_alignments =
    [
        TextAlignment.Left, TextAlignment.Center, TextAlignment.Right, TextAlignment.Justify, TextAlignment.Distributed, TextAlignment.ThaiDistributed,
        TextAlignment.JustifyLow,
    ];

    // TextFontAlignmentEnum 0 to 3: roman, hanging, center, uphold fixed.
    private static readonly FontAlignment[] s_fontAlignments =
        [FontAlignment.Baseline, FontAlignment.Top, FontAlignment.Center, FontAlignment.Bottom];

    // TextTabTypeEnum 0 to 3.
    private static readonly TabAlignment[] s_tabAlignments = [TabAlignment.Left, TabAlignment.Center, TabAlignment.Right, TabAlignment.Decimal];

    /// <summary>Returns whether a value is a member of <c>TextTypeEnum</c>.</summary>
    /// <param name="value">The value of a <c>TextHeaderAtom</c>.</param>
    /// <returns><see langword="false"/> for 3 and values above 8.</returns>
    internal static bool IsTextType(uint value)
    {
        return value < TextTypeCount && value != 3;
    }

    /// <summary>Gives the text type whose styles the styles of a type differ from.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The title or body type for the types 5 to 8, otherwise <paramref name="type"/>.</returns>
    internal static PptTextType GetBaseType(PptTextType type)
    {
        return type switch
        {
            PptTextType.CenterTitle => PptTextType.Title,
            PptTextType.CenterBody or PptTextType.HalfBody or PptTextType.QuarterBody => PptTextType.Body,
            _ => type,
        };
    }

    /// <summary>Maps a <c>TextAlignmentEnum</c> value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="alignment">The alignment.</param>
    /// <returns><see langword="false"/> when the value is not defined.</returns>
    internal static bool TryGetAlignment(ushort value, out TextAlignment alignment)
    {
        return TryGet(s_alignments, value, out alignment);
    }

    /// <summary>Maps a <c>TextFontAlignmentEnum</c> value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="alignment">The alignment.</param>
    /// <returns><see langword="false"/> when the value is not defined.</returns>
    internal static bool TryGetFontAlignment(ushort value, out FontAlignment alignment)
    {
        return TryGet(s_fontAlignments, value, out alignment);
    }

    /// <summary>Maps a <c>TextTabTypeEnum</c> value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="alignment">The alignment.</param>
    /// <returns><see langword="false"/> when the value is not defined.</returns>
    internal static bool TryGetTabAlignment(ushort value, out TabAlignment alignment)
    {
        return TryGet(s_tabAlignments, value, out alignment);
    }

    /// <summary>Gives the <c>TextAlignmentEnum</c> value of an alignment.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <returns>The value, that of left for an alignment without one.</returns>
    internal static ushort FromAlignment(TextAlignment alignment)
    {
        return FindIndex(s_alignments, alignment);
    }

    /// <summary>Gives the <c>TextFontAlignmentEnum</c> value of a font alignment.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <returns>The value, that of roman for the automatic alignment, which the format does not have.</returns>
    internal static ushort FromFontAlignment(FontAlignment alignment)
    {
        return FindIndex(s_fontAlignments, alignment);
    }

    /// <summary>Gives the <c>TextTabTypeEnum</c> value of a tab alignment.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <returns>The value.</returns>
    internal static ushort FromTabAlignment(TabAlignment alignment)
    {
        return FindIndex(s_tabAlignments, alignment);
    }

    private static ushort FindIndex<T>(T[] table, T value)
    {
        return (ushort)Math.Max(Array.IndexOf(table, value), 0);
    }

    private static bool TryGet<T>(T[] table, ushort value, out T result)
    {
        bool known = value < table.Length;
        result = known ? table[value] : table[0];
        return known;
    }
}
