// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Pictures;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>One level of a <c>TextMasterStyleAtom</c>.</summary>
/// <param name="Level">The level, 0 to 4.</param>
/// <param name="Paragraph">The paragraph formatting.</param>
/// <param name="Characters">The character formatting.</param>
internal readonly record struct TextMasterStyleLevel(int Level, TextPFException Paragraph, TextCFException Characters);

/// <summary>The margins and bullets that the levels of the text types of a master have, which the text of its slides builds on.</summary>
internal sealed class TextStyleTable
{
    private readonly TextLevelState[] _states = new TextLevelState[TextTables.TextTypeCount * StyleTextPropReader.LevelCount];

    /// <summary>Initializes a table in which no level has margins or a bullet.</summary>
    internal TextStyleTable()
    {
        Array.Fill(_states, TextLevelState.Initial);
    }

    /// <summary>Initializes a copy of a table.</summary>
    /// <param name="source">The table to copy.</param>
    internal TextStyleTable(TextStyleTable source)
    {
        source._states.CopyTo(_states, 0);
    }

    /// <summary>Gets the five levels of a text type.</summary>
    /// <param name="type">The type; one that is not defined is treated as other text.</param>
    /// <returns>The states, which the caller may change.</returns>
    internal Span<TextLevelState> this[PptTextType type]
    {
        get
        {
            uint index = TextTables.IsTextType((uint)type) ? (uint)type : (uint)PptTextType.Other;
            return _states.AsSpan((int)index * StyleTextPropReader.LevelCount, StyleTextPropReader.LevelCount);
        }
    }

    /// <summary>Gives the types 5 to 8 the levels of the title or body type, whose styles theirs differ from.</summary>
    internal void InheritBaseTypes()
    {
        for (uint type = (uint)PptTextType.CenterBody; type < TextTables.TextTypeCount; type++)
        {
            this[TextTables.GetBaseType((PptTextType)type)].CopyTo(this[(PptTextType)type]);
        }
    }
}

/// <summary>
/// Maps <c>TextMasterStyleAtom</c> records and their PP9 and PP10 additions to list styles (T22.07.01, FR-PPT-110, FR-PPT-041).
/// </summary>
/// <remarks>
/// The levels 2 to 5 of the types title, body, notes and other hold only what differs from the level in front of them, which [MS-PPT] does not say:
/// PowerPoint 16.0 build 20625 writes the files that way and reads them back with the values accumulated. The levels of the types 5 to 8 differ from
/// the same level of the title or body type.
/// </remarks>
internal static class TextMasterStyleMapper
{
    /// <summary>Reads the body of a <c>TextMasterStyleAtom</c>.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="type">The text type, the instance of the record.</param>
    /// <returns>The levels that are complete, at most five.</returns>
    internal static List<TextMasterStyleLevel> Read(ReadOnlySpan<byte> data, PptTextType type)
    {
        var cursor = new TextAtomCursor(data);
        int count = Math.Min((int)cursor.ReadUInt16(), StyleTextPropReader.LevelCount);
        var levels = new List<TextMasterStyleLevel>(count);
        for (int i = 0; i < count; i++)
        {
            int level = type >= PptTextType.CenterBody ? cursor.ReadUInt16() : i;
            var paragraph = TextPFException.Read(ref cursor);
            var characters = TextCFException.Read(ref cursor);
            if (cursor.IsTruncated)
            {
                break;
            }

            if (level < StyleTextPropReader.LevelCount)
            {
                levels.Add(new TextMasterStyleLevel(level, paragraph, characters));
            }
        }

        return levels;
    }

    /// <summary>Declares the levels in a list style.</summary>
    /// <param name="levels">The levels.</param>
    /// <param name="type">The text type.</param>
    /// <param name="target">The list style, or <see langword="null"/> to bring only <paramref name="table"/> up to date.</param>
    /// <param name="table">The levels of the master.</param>
    /// <param name="context">The context of the load.</param>
    internal static void Apply(
        IReadOnlyList<TextMasterStyleLevel> levels, PptTextType type, ListStyle? target, TextStyleTable table, TextMappingContext context)
    {
        Span<TextLevelState> states = table[type];
        bool accumulate = TextTables.GetBaseType(type) == type;
        for (int i = 0; i < levels.Count; i++)
        {
            ParagraphProperties properties = target?.GetOrCreateLevel(levels[i].Level) ?? new ParagraphProperties();
            TextLevelState state = states[levels[i].Level];
            for (int k = accumulate ? 0 : i; k <= i; k++)
            {
                TextPFExceptionMapper.Apply(levels[k].Paragraph, properties, ref state, context);
                TextCFExceptionMapper.Apply(levels[k].Characters, properties.DefaultRunProperties, context);
            }

            states[levels[i].Level] = state;
        }

        if (!accumulate || levels.Count == 0)
        {
            return;
        }

        // Levels that the record leaves out have the values of the last one.
        for (int level = levels.Count; level < states.Length; level++)
        {
            states[level] = states[levels.Count - 1];
        }
    }

    /// <summary>Adds a <c>TextMasterStyle9Atom</c>: picture bullets and automatic numbering.</summary>
    /// <param name="data">The body of the atom.</param>
    /// <param name="type">The text type.</param>
    /// <param name="target">The list style.</param>
    /// <param name="table">The levels of the master.</param>
    /// <param name="pictures">Gives the picture of an index, or <see langword="null"/>.</param>
    internal static void Apply9(
        ReadOnlySpan<byte> data, PptTextType type, ListStyle target, TextStyleTable table, Func<int, ImageReference?>? pictures)
    {
        var cursor = new TextAtomCursor(data);
        int count = Math.Min((int)cursor.ReadUInt16(), StyleTextPropReader.LevelCount);
        for (int level = 0; level < count; level++)
        {
            var paragraph = TextPFException9.Read(ref cursor);
            _ = StyleTextProp9Mapper.ReadCharacterException(ref cursor);
            if (cursor.IsTruncated)
            {
                return;
            }

            if (paragraph.BlipRef is not null || paragraph.HasAutoNumber is not null)
            {
                StyleTextProp9Mapper.Apply(paragraph, target.GetOrCreateLevel(level), table[type][level].HasBullet, pictures);
            }
        }
    }

    /// <summary>Adds a <c>TextMasterStyle10Atom</c>: typefaces.</summary>
    /// <param name="data">The body of the atom.</param>
    /// <param name="target">The list style.</param>
    /// <param name="context">The context of the load.</param>
    internal static void Apply10(ReadOnlySpan<byte> data, ListStyle target, TextMappingContext context)
    {
        var cursor = new TextAtomCursor(data);
        int count = Math.Min((int)cursor.ReadUInt16(), StyleTextPropReader.LevelCount);
        for (int level = 0; level < count; level++)
        {
            var characters = TextCFException10.Read(ref cursor);
            if (cursor.IsTruncated)
            {
                return;
            }

            if (characters != default)
            {
                characters.Apply(target.GetOrCreateLevel(level).DefaultRunProperties, context);
            }
        }
    }
}
