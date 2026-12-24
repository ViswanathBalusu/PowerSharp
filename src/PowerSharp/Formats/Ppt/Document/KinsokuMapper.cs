// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using PowerSharp.Formats.Ppt.Records;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>
/// Maps the East Asian line-break settings (T22.07.04, FR-PPT-112): the <c>KinsokuContainer</c> of the environment and the <c>Kinsoku9Container</c>
/// of the PP9 document tag, whose levels take precedence. A customized level gives the character lists and the language they are for, a strict one
/// the strict rules; the standard level declares nothing.
/// </summary>
internal static class KinsokuMapper
{
    private const uint Standard = 0;
    private const uint Strict = 1;
    private const uint Custom = 2;
    private const string DefaultLanguage = "ja-JP";

    /// <summary>Declares the settings.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="kinsoku">The <c>KinsokuContainer</c>, or <see langword="null"/>.</param>
    /// <param name="kinsoku9">The <c>Kinsoku9Container</c>, or <see langword="null"/>.</param>
    /// <param name="presentation">The presentation.</param>
    internal static void Apply(RecordReader reader, RecordEntry? kinsoku, RecordEntry? kinsoku9, Presentation presentation)
    {
        uint? level = null;
        bool? strict = null;
        string language = DefaultLanguage;
        string? leading = null;
        string? following = null;
        if (kinsoku is { } container)
        {
            level = ReadLevel(reader, container);
            strict = ToStrict(level);
            ReadLists(reader, container, ref leading, ref following);
        }

        if (kinsoku9 is { } container9)
        {
            if (ReadLevel(reader, container9) is { } levels)
            {
                (level, language) = Combine(levels);
                strict = ToStrict((levels >> 6) & 3);
            }

            ReadLists(reader, container9, ref leading, ref following);
        }

        // The model has strict rules when nothing is declared, so the standard ones have to be stated.
        presentation.Settings.StrictFirstAndLastChars = strict;
        if (level == Custom && (leading ?? following) is not null)
        {
            presentation.Kinsoku = new KinsokuSettings
            {
                Language = language,
                InvalidLineStartChars = leading ?? string.Empty,
                InvalidLineEndChars = following ?? string.Empty,
            };
        }
    }

    // KinsokuAtom ([MS-PPT] 2.9.3): 0 has the standard rules, 1 the strict ones for Japanese and 2 those of the lists.
    private static bool? ToStrict(uint? level)
    {
        return level switch
        {
            Standard => false,
            Strict => true,
            _ => null,
        };
    }

    // Two bits each for Korean, Simplified Chinese, Traditional Chinese and Japanese; at most one language is customized.
    private static (uint Level, string Language) Combine(uint levels)
    {
        uint japanese = (levels >> 6) & 3;
        return (levels & 3) == Custom ? (Custom, "ko-KR")
            : ((levels >> 2) & 3) == Custom ? (Custom, "zh-CN")
            : ((levels >> 4) & 3) == Custom ? (Custom, "zh-TW")
            : (japanese, DefaultLanguage);
    }

    private static uint? ReadLevel(RecordReader reader, in RecordEntry container)
    {
        return DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.KinsokuAtom, 4, out _, out ReadOnlySequence<byte> body)
            ? DocumentReports.ReadUInt32(body, 0)
            : null;
    }

    private static void ReadLists(RecordReader reader, in RecordEntry container, ref string? leading, ref string? following)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type != (ushort)RecordType.CString)
            {
                continue;
            }

            if (child.Header.Instance == 0)
            {
                leading ??= CStringAtom.Read(reader, child, out _);
            }
            else if (child.Header.Instance == 1)
            {
                following ??= CStringAtom.Read(reader, child, out _);
            }
        }
    }
}
