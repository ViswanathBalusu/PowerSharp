// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Pictures;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>A <c>TextPFException9</c> ([MS-PPT] section 2.9.22): picture bullets and automatic numbering.</summary>
/// <param name="BlipRef">The index of the picture of the bullet, or <see langword="null"/>.</param>
/// <param name="HasAutoNumber">Whether the paragraph is numbered, or <see langword="null"/>.</param>
/// <param name="Scheme">The <c>TextAutoNumberSchemeEnum</c> value, or <see langword="null"/>.</param>
/// <param name="StartNumber">The first number.</param>
internal readonly record struct TextPFException9(ushort? BlipRef, bool? HasAutoNumber, ushort? Scheme, short StartNumber)
{
    private const uint BlipBit = 1u << 23;
    private const uint SchemeBit = 1u << 24;
    private const uint HasSchemeBit = 1u << 25;

    /// <summary>Reads the structure.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The values.</returns>
    internal static TextPFException9 Read(ref TextAtomCursor cursor)
    {
        uint masks = cursor.ReadUInt32();
        ushort? blip = (masks & BlipBit) != 0 ? cursor.ReadUInt16() : null;
        bool? numbered = (masks & HasSchemeBit) != 0 ? cursor.ReadUInt16() != 0 : null;
        ushort? scheme = (masks & SchemeBit) != 0 ? cursor.ReadUInt16() : null;
        short start = scheme is not null ? cursor.ReadInt16() : (short)1;
        return new TextPFException9(blip, numbered, scheme, start);
    }
}

/// <summary>One item of a <c>StyleTextProp9Atom</c>.</summary>
/// <param name="Paragraph">The paragraph formatting.</param>
/// <param name="RunId">The <c>pp10runid</c> of the characters.</param>
internal readonly record struct StyleTextProp9(TextPFException9 Paragraph, int RunId);

/// <summary>
/// Reads and maps the PP9 text properties: picture bullets and automatic numbering (T22.07.02, FR-PPT-098).
/// </summary>
internal static class StyleTextProp9Mapper
{
    /// <summary>The number of values of a run grouping; an item belongs to the group of its index modulo this number.</summary>
    internal const int GroupCount = 16;

    private const uint RunIdBit = 1u << 20;

    /// <summary>Reads a <c>StyleTextProp9Atom</c>.</summary>
    /// <param name="data">The body of the atom.</param>
    /// <returns>The items.</returns>
    internal static List<StyleTextProp9> Read(ReadOnlySpan<byte> data)
    {
        var items = new List<StyleTextProp9>();
        var cursor = new TextAtomCursor(data);
        while (cursor.Remaining > 0)
        {
            var paragraph = TextPFException9.Read(ref cursor);
            int runId = ReadCharacterException(ref cursor);
            _ = TextSpecialInfo.Read(ref cursor);
            if (cursor.IsTruncated)
            {
                break;
            }

            items.Add(new StyleTextProp9(paragraph, runId));
        }

        return items;
    }

    /// <summary>Reads a <c>TextCFException9</c>.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The <c>pp10runid</c>, or 0.</returns>
    internal static int ReadCharacterException(ref TextAtomCursor cursor)
    {
        return (cursor.ReadUInt32() & RunIdBit) != 0 ? (int)(cursor.ReadUInt32() & 0xF) : 0;
    }

    /// <summary>
    /// Assigns the items of a list to character runs: consecutive runs with the same group share one item, and an item whose index modulo 16 is
    /// not the group of the next such sequence is passed over.
    /// </summary>
    /// <param name="runCount">The number of runs.</param>
    /// <param name="groupOf">Gives the group of a run.</param>
    /// <param name="itemCount">The number of items.</param>
    /// <returns>The index of the item of each run, or -1.</returns>
    internal static int[] Assign(int runCount, Func<int, int> groupOf, int itemCount)
    {
        int[] result = new int[runCount];
        int next = 0;
        int current = -1;
        int previous = -1;
        for (int run = 0; run < runCount; run++)
        {
            int group = groupOf(run);
            if (group != previous)
            {
                next += (group - (next % GroupCount) + GroupCount) % GroupCount;
                current = next < itemCount ? next : -1;
                next++;
                previous = group;
            }

            result[run] = current;
        }

        return result;
    }

    /// <summary>Declares a picture or automatic-number bullet.</summary>
    /// <param name="source">The values.</param>
    /// <param name="target">The paragraph properties.</param>
    /// <param name="hasBullet">Whether the paragraph has a bullet; one without keeps none.</param>
    /// <param name="pictures">Gives the picture of an index, or <see langword="null"/>.</param>
    internal static void Apply(in TextPFException9 source, ParagraphProperties target, bool hasBullet, Func<int, ImageReference?>? pictures)
    {
        if (!hasBullet)
        {
            return;
        }

        if (source.BlipRef is { } blip && blip != ushort.MaxValue && pictures?.Invoke(blip) is { } image)
        {
            target.Bullet = new Bullet.Picture(image);
        }
        else if (source.HasAutoNumber == true)
        {
            // The first scheme of the enumeration is not a default: a numbered paragraph without a scheme gets arabic numbers with a period.
            AutoNumberScheme scheme = AutoNumberScheme.ArabicPeriod;
            if (source.Scheme is { } value)
            {
                _ = AutoNumberSchemeMap.TryGet(value, out scheme);
            }

            target.Bullet = new Bullet.AutoNumber(scheme, Math.Max((int)source.StartNumber, 1));
        }
    }
}
