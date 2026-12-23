// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Globalization;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>A <c>TextSIException</c> ([MS-PPT] section 2.9.32): language, spelling and other information of characters.</summary>
internal sealed record TextSpecialInfo
{
    private const int SpellFlag = 1 << 0;
    private const int LanguageFlag = 1 << 1;
    private const int AlternateLanguageFlag = 1 << 2;
    private const int RunIdFlag = 1 << 5;
    private const int BidiFlag = 1 << 6;
    private const int SmartTagFlag = 1 << 9;

    /// <summary>Gets the <c>SpellingFlags</c>, or <see langword="null"/>.</summary>
    internal ushort? Spelling { get; private init; }

    /// <summary>Gets the language, or <see langword="null"/>.</summary>
    internal ushort? Language { get; private init; }

    /// <summary>Gets the alternate language, or <see langword="null"/>.</summary>
    internal ushort? AlternateLanguage { get; private init; }

    /// <summary>Gets <c>pp10runid</c>, or 0.</summary>
    internal int RunId { get; private init; }

    /// <summary>Gets the bytes of the structure when it holds data without a model equivalent (bidirectional, smart tag or run-ID data).</summary>
    internal byte[]? Unmapped { get; private init; }

    /// <summary>Reads the structure; the caller checks <see cref="TextAtomCursor.IsTruncated"/>.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The values.</returns>
    internal static TextSpecialInfo Read(ref TextAtomCursor cursor)
    {
        int start = cursor.Position;
        uint flags = cursor.ReadUInt32();
        ushort? spelling = (flags & SpellFlag) != 0 ? cursor.ReadUInt16() : null;
        ushort? language = (flags & LanguageFlag) != 0 ? cursor.ReadUInt16() : null;
        ushort? alternate = (flags & AlternateLanguageFlag) != 0 ? cursor.ReadUInt16() : null;
        if ((flags & BidiFlag) != 0)
        {
            _ = cursor.ReadUInt16();
        }

        uint runId = (flags & RunIdFlag) != 0 ? cursor.ReadUInt32() : 0;
        if ((flags & SmartTagFlag) != 0)
        {
            cursor.Skip(cursor.ReadUInt32() * 4L);
        }

        return new TextSpecialInfo
        {
            Spelling = spelling,
            Language = language,
            AlternateLanguage = alternate,
            RunId = (int)(runId & 0xF),
            Unmapped = (flags & (BidiFlag | RunIdFlag | SmartTagFlag)) != 0 && !cursor.IsTruncated ? cursor.Since(start).ToArray() : null,
        };
    }
}

/// <summary>Characters with the same special information.</summary>
/// <param name="End">The position behind the last character, the terminating character of the text included.</param>
/// <param name="Info">The information.</param>
internal readonly record struct TextSpecialInfoRun(int End, TextSpecialInfo Info);

/// <summary>Maps the special information of characters to run properties (T22.06.05, FR-PPT-103, SR-PPT-034).</summary>
internal static class SpecialInfoMapper
{
    /// <summary>The name of the preserved record of data without a model equivalent.</summary>
    internal const string RecordName = "TextSIException";

    private const int SpellingErrorFlag = 1;
    private const ushort NoLanguage = 0;
    private const ushort NoProofing = 0x0400;

    /// <summary>Reads a <c>TextSpecialInfoAtom</c>; what lies behind the end of the text is left out, and text without a run has no information.</summary>
    /// <param name="data">The body of the atom.</param>
    /// <param name="textLength">The number of characters of the text, without the terminating one.</param>
    /// <returns>The runs.</returns>
    internal static List<TextSpecialInfoRun> Read(ReadOnlySpan<byte> data, int textLength)
    {
        var runs = new List<TextSpecialInfoRun>();
        var cursor = new TextAtomCursor(data);
        long covered = 0;
        int total = textLength + 1;
        while (covered < total && cursor.Remaining > 0)
        {
            uint count = cursor.ReadUInt32();
            var info = TextSpecialInfo.Read(ref cursor);
            if (cursor.IsTruncated)
            {
                break;
            }

            if (count > 0)
            {
                covered = Math.Min(covered + count, total);
                runs.Add(new TextSpecialInfoRun((int)covered, info));
            }
        }

        return runs;
    }

    /// <summary>Declares the values.</summary>
    /// <param name="info">The information.</param>
    /// <param name="target">The run properties.</param>
    internal static void Apply(TextSpecialInfo info, RunProperties target)
    {
        if (info.Language is { } language)
        {
            if (language == NoProofing)
            {
                target.NoProof = true;
            }
            else if (language != NoLanguage)
            {
                target.SetLanguageFromFile(LcidTable.ToTag(language));
            }
        }

        if (info.AlternateLanguage is { } alternate && alternate is not (NoLanguage or NoProofing))
        {
            target.SetAlternateLanguageFromFile(LcidTable.ToTag(alternate));
        }

        if (info.Spelling is { } spelling && (spelling & SpellingErrorFlag) != 0)
        {
            target.SpellingError = true;
        }

        if (info.Unmapped is { } data)
        {
            target.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, RecordName, data));
        }
    }
}
