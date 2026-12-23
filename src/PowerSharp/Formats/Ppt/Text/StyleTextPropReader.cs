// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>Paragraphs with the same formatting.</summary>
/// <param name="End">The position behind the last character, the terminating character of the text included.</param>
/// <param name="IndentLevel">The level, 0 to 4.</param>
/// <param name="Properties">The formatting.</param>
internal readonly record struct TextParagraphRun(int End, int IndentLevel, TextPFException Properties);

/// <summary>Characters with the same formatting.</summary>
/// <param name="End">The position behind the last character, the terminating character of the text included.</param>
/// <param name="Properties">The formatting.</param>
internal readonly record struct TextCharacterRun(int End, TextCFException Properties);

/// <summary>The runs of a text. Each list covers the text and its terminating character exactly and holds at least one run.</summary>
/// <param name="Paragraphs">The paragraph runs.</param>
/// <param name="Characters">The character runs.</param>
/// <param name="IsRepaired">Whether the counts in the file did not cover the text exactly.</param>
internal sealed record TextStyleRuns(IReadOnlyList<TextParagraphRun> Paragraphs, IReadOnlyList<TextCharacterRun> Characters, bool IsRepaired);

/// <summary>
/// Splits <c>StyleTextPropAtom</c> and <c>MasterTextPropAtom</c> into runs (T22.06.02, FR-PPT-094 to FR-PPT-096, FR-PPT-101). The counts cover the
/// text and one terminating character; runs that end early are extended by their last run and runs that go further are cut at the end of the text.
/// The number of runs is bounded by the size of the atom.
/// </summary>
internal static class StyleTextPropReader
{
    /// <summary>The number of indent levels.</summary>
    internal const int LevelCount = 5;

    /// <summary>Reads a <c>StyleTextPropAtom</c>.</summary>
    /// <param name="data">The body of the atom; empty when the text has none.</param>
    /// <param name="textLength">The number of characters of the text, without the terminating one.</param>
    /// <returns>The runs.</returns>
    internal static TextStyleRuns Read(ReadOnlySpan<byte> data, int textLength)
    {
        int total = textLength + 1;
        var paragraphs = new List<TextParagraphRun>();
        var characters = new List<TextCharacterRun>();
        bool repaired = false;
        var cursor = new TextAtomCursor(data);
        int covered = 0;
        while (covered < total && cursor.Remaining > 0)
        {
            uint count = cursor.ReadUInt32();
            int level = cursor.ReadUInt16();
            var properties = TextPFException.Read(ref cursor);
            if (cursor.IsTruncated)
            {
                break;
            }

            repaired |= level >= LevelCount;
            if (Advance(ref covered, count, total, ref repaired))
            {
                paragraphs.Add(new TextParagraphRun(covered, Math.Min(level, LevelCount - 1), properties));
            }
        }

        if (covered < total)
        {
            repaired |= !data.IsEmpty;
            TextParagraphRun last = paragraphs.Count > 0 ? paragraphs[^1] : default;
            Extend(paragraphs, last with { End = total });
        }

        covered = 0;
        while (covered < total && cursor.Remaining > 0)
        {
            uint count = cursor.ReadUInt32();
            var properties = TextCFException.Read(ref cursor);
            if (cursor.IsTruncated)
            {
                break;
            }

            if (Advance(ref covered, count, total, ref repaired))
            {
                characters.Add(new TextCharacterRun(covered, properties));
            }
        }

        if (covered < total)
        {
            repaired |= !data.IsEmpty;
            TextCharacterRun last = characters.Count > 0 ? characters[^1] : default;
            Extend(characters, last with { End = total });
        }

        return new TextStyleRuns(paragraphs, characters, repaired);
    }

    /// <summary>Reads a <c>MasterTextPropAtom</c>: the levels of text that has no paragraph runs of its own.</summary>
    /// <param name="data">The body of the atom.</param>
    /// <param name="textLength">The number of characters of the text, without the terminating one.</param>
    /// <returns>The runs, which hold no formatting.</returns>
    internal static TextStyleRuns ReadMasterLevels(ReadOnlySpan<byte> data, int textLength)
    {
        int total = textLength + 1;
        var paragraphs = new List<TextParagraphRun>();
        bool repaired = false;
        var cursor = new TextAtomCursor(data);
        int covered = 0;
        while (covered < total && cursor.Remaining > 0)
        {
            uint count = cursor.ReadUInt32();
            int level = cursor.ReadUInt16();
            if (cursor.IsTruncated)
            {
                break;
            }

            repaired |= level >= LevelCount;
            if (Advance(ref covered, count, total, ref repaired))
            {
                paragraphs.Add(new TextParagraphRun(covered, Math.Min(level, LevelCount - 1), default));
            }
        }

        if (covered < total)
        {
            repaired |= !data.IsEmpty;
            TextParagraphRun last = paragraphs.Count > 0 ? paragraphs[^1] : default;
            Extend(paragraphs, last with { End = total });
        }

        return new TextStyleRuns(paragraphs, [new TextCharacterRun(total, default)], repaired);
    }

    private static bool Advance(ref int covered, uint count, int total, ref bool repaired)
    {
        if (count == 0)
        {
            repaired = true;
            return false;
        }

        if (count > total - covered)
        {
            repaired = true;
            covered = total;
            return true;
        }

        covered += (int)count;
        return true;
    }

    private static void Extend<T>(List<T> runs, T last)
    {
        if (runs.Count > 0)
        {
            runs[^1] = last;
        }
        else
        {
            runs.Add(last);
        }
    }
}
