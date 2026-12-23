// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>A <c>TextRuler</c> ([MS-PPT] section 2.9.30): the tab stops and margins of a text.</summary>
internal sealed class TextRuler
{
    private const int LeftMarginBit = 3;
    private const int IndentBit = 8;

    private readonly short?[] _leftMargins = new short?[StyleTextPropReader.LevelCount];
    private readonly short?[] _indents = new short?[StyleTextPropReader.LevelCount];

    /// <summary>Gets the default tab size in master units, or <see langword="null"/>.</summary>
    internal ushort? DefaultTabSize { get; private init; }

    /// <summary>Gets the tab stops, or <see langword="null"/>.</summary>
    internal PptTabStop[]? TabStops { get; private init; }

    /// <summary>Gets the left margin of a level in master units, or <see langword="null"/>.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The value.</returns>
    internal short? GetLeftMargin(int level)
    {
        return _leftMargins[level];
    }

    /// <summary>Gets the first-line position of a level in master units, or <see langword="null"/>.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The value.</returns>
    internal short? GetIndent(int level)
    {
        return _indents[level];
    }

    /// <summary>Reads the body of a <c>TextRulerAtom</c> or <c>DefaultRulerAtom</c>.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The ruler, or <see langword="null"/> when the body ends early.</returns>
    internal static TextRuler? Read(ReadOnlySpan<byte> data)
    {
        var cursor = new TextAtomCursor(data);
        uint flags = cursor.ReadUInt32();
        if ((flags & 2) != 0)
        {
            _ = cursor.ReadInt16();
        }

        var ruler = new TextRuler
        {
            DefaultTabSize = (flags & 1) != 0 ? cursor.ReadUInt16() : null,
            TabStops = (flags & 4) != 0 ? PptTabStop.ReadAll(ref cursor) : null,
        };
        for (int level = 0; level < StyleTextPropReader.LevelCount; level++)
        {
            ruler._leftMargins[level] = (flags & (1u << (LeftMarginBit + level))) != 0 ? cursor.ReadInt16() : null;
            ruler._indents[level] = (flags & (1u << (IndentBit + level))) != 0 ? cursor.ReadInt16() : null;
        }

        return cursor.IsTruncated ? null : ruler;
    }
}

/// <summary>
/// Maps a ruler to the list-style levels of a text (T22.06.05, FR-PPT-102). A margin that the ruler leaves out is the inherited one: the indent of the
/// model is relative to the margin, so both are declared when either is given.
/// </summary>
internal static class TextRulerMapper
{
    /// <summary>Declares the values of a ruler.</summary>
    /// <param name="ruler">The ruler.</param>
    /// <param name="style">The list style of the text body.</param>
    /// <param name="levels">The inherited state of the five levels, which is brought up to date.</param>
    internal static void Apply(TextRuler ruler, ListStyle style, Span<TextLevelState> levels)
    {
        TabStop[]? tabs = ruler.TabStops is { Length: > 0 } stops ? TextPFExceptionMapper.ToTabStops(stops) : null;
        for (int level = 0; level < StyleTextPropReader.LevelCount; level++)
        {
            short? left = ruler.GetLeftMargin(level);
            short? indent = ruler.GetIndent(level);
            if (left is null && indent is null && tabs is null && ruler.DefaultTabSize is null)
            {
                continue;
            }

            ParagraphProperties target = style.GetOrCreateLevel(level);
            if (left is not null || indent is not null)
            {
                levels[level] = levels[level] with { LeftMargin = left ?? levels[level].LeftMargin, Indent = indent ?? levels[level].Indent };
                TextPFExceptionMapper.SetMargins(target, levels[level]);
            }

            if (tabs is not null)
            {
                target.LoadTabStops(tabs);
            }

            if (ruler.DefaultTabSize is { } size)
            {
                target.LoadDefaultTabSize(MasterUnits.ToLength(size));
            }
        }
    }
}
