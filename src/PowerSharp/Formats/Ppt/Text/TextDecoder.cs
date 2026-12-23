// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>Decodes the characters of a <c>TextCharsAtom</c> or <c>TextBytesAtom</c> (T22.06.01, FR-PPT-092).</summary>
internal static class TextDecoder
{
    private const char Replacement = '\uFFFD';

    /// <summary>
    /// Decodes the text. A character that text of the model cannot hold (a control character, an unpaired surrogate or a noncharacter; spec 11
    /// FR-TXT-004) becomes U+FFFD with PS2226, one for one, so that the positions of runs and fields stay valid.
    /// </summary>
    /// <param name="reader">The reader of the atom.</param>
    /// <param name="atom">The atom.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="reporter">The reporter of the load.</param>
    /// <returns>The text, in which U+000D ends a paragraph and U+000B is a line break.</returns>
    /// <exception cref="ResourceLimitExceededException">The atom has more characters than <see cref="PptLimits.MaxTextAtomCharacters"/>.</exception>
    internal static string Decode(RecordReader reader, in RecordEntry atom, PptLimits limits, DiagnosticsReporter reporter)
    {
        bool wide = atom.Header.Type == (ushort)RecordType.TextCharsAtom;
        long length = wide ? atom.BodyLength / 2 : atom.BodyLength;
        PptLimits.Require(reporter, PptLimits.TextAtomCharactersId, limits.MaxTextAtomCharacters, length, Locate(atom.Offset));
        if (length == 0)
        {
            return string.Empty;
        }

        ReadOnlySequence<byte> body = reader.Body(atom);
        char[] characters = new char[length];
        int position = 0;
        byte low = 0;
        bool half = false;
        foreach (ReadOnlyMemory<byte> segment in body)
        {
            foreach (byte value in segment.Span)
            {
                if (!wide)
                {
                    characters[position++] = (char)value;
                }
                else if (half)
                {
                    characters[position++] = (char)(low | (value << 8));
                    half = false;
                }
                else
                {
                    low = value;
                    half = true;
                }
            }
        }

        int replaced = ReplaceInvalid(characters);
        if (replaced > 0)
        {
            reporter.Report(
                DiagnosticDescriptors.InvalidTextCharactersReplaced,
                Locate(atom.Offset),
                [new KeyValuePair<string, string>("count", replaced.ToString(CultureInfo.InvariantCulture))]);
        }

        return new string(characters);
    }

    private static DiagnosticLocation Locate(long offset)
    {
        return new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: offset);
    }

    private static int ReplaceInvalid(Span<char> text)
    {
        int replaced = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is (>= ' ' and < '\uD800') or '\t' or '\r' or '\v' or (>= '\uE000' and < '\uFFFE'))
            {
                continue;
            }

            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }

            text[i] = Replacement;
            replaced++;
        }

        return replaced;
    }
}
