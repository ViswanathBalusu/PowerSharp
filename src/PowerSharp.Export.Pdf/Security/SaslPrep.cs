// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// Password preparation of the revision 6 standard security handler (ISO 32000-2 section 7.6.4.3.3, spec 27 FR-PDF-365): the SASLprep
/// profile of stringprep (RFC 4013, RFC 3454) followed by UTF-8 encoding truncated to 127 bytes.
/// </summary>
/// <remarks>
/// <para>
/// The steps are those of RFC 4013: map (the characters of table B.1 are removed, the non-ASCII spaces of table C.1.2 become U+0020),
/// normalize with NFKC (<see cref="Normalizer"/> of <c>PowerSharp.Text</c>, so the result does not depend on the platform's ICU or NLS),
/// reject the prohibited characters (tables C.1.2, C.2.1, C.2.2, C.3, C.4, C.5, C.6, C.7, C.8 and C.9, and the unassigned code points)
/// and apply the bidirectional rule of RFC 3454 section 6. A password that fails a check is rejected with <c>PS2731</c>; neither the
/// diagnostic nor the exception names the password or the character.
/// </para>
/// <para>
/// Two checks use data that the runtime provides instead of the Unicode 3.2 tables of RFC 3454: a code point counts as unassigned
/// (table A.1) when <see cref="CharUnicodeInfo"/> reports <see cref="UnicodeCategory.OtherNotAssigned"/>, so a password may use characters
/// that Unicode added after 3.2 (emoji, for one); and table D.2 (strong left-to-right) is approximated by the letters and
/// the spacing marks that table D.1 (right-to-left) does not cover. Table D.1 is complete, and the letters of the Hebrew, Arabic,
/// Syriac, Thaana, N'Ko, Samaritan and the other right-to-left blocks that Unicode added later count as right-to-left too.
/// </para>
/// </remarks>
internal static class SaslPrep
{
    /// <summary>The longest prepared password, in UTF-8 bytes (ISO 32000-2 Algorithm 2.A).</summary>
    public const int MaxPasswordBytes = 127;

    // Table B.1 (RFC 3454): mapped to nothing. The ranges are in order; each pair is the first and the last code point.
    private static ReadOnlySpan<int> MappedToNothing =>
    [
        0x00AD, 0x00AD, 0x034F, 0x034F, 0x1806, 0x1806, 0x180B, 0x180D, 0x200B, 0x200D, 0x2060, 0x2060, 0xFE00, 0xFE0F, 0xFEFF, 0xFEFF,
    ];

    // Table C.1.2: non-ASCII space characters, mapped to U+0020.
    private static ReadOnlySpan<int> NonAsciiSpaces =>
    [
        0x00A0, 0x00A0, 0x1680, 0x1680, 0x2000, 0x200B, 0x202F, 0x202F, 0x205F, 0x205F, 0x3000, 0x3000,
    ];

    // The prohibited output of tables C.2.1, C.2.2, C.3, C.4, C.5, C.6, C.7, C.8 and C.9, merged into ranges and in order. C.1.2 joins them
    // through NonAsciiSpaces.
    private static ReadOnlySpan<int> Prohibited =>
    [
        0x0000, 0x001F, 0x007F, 0x009F, 0x0340, 0x0341, 0x06DD, 0x06DD, 0x070F, 0x070F, 0x180E, 0x180E, 0x200C, 0x200F, 0x2028, 0x202E,
        0x2060, 0x2063, 0x206A, 0x206F, 0x2FF0, 0x2FFB, 0xD800, 0xDFFF, 0xE000, 0xF8FF, 0xFDD0, 0xFDEF, 0xFEFF, 0xFEFF, 0xFFF9, 0xFFFF,
        0x1D173, 0x1D17A, 0xE0001, 0xE0001, 0xE0020, 0xE007F,
    ];

    // Table D.1: characters with bidirectional property R or AL.
    private static ReadOnlySpan<int> RandAlCat =>
    [
        0x05BE, 0x05BE, 0x05C0, 0x05C0, 0x05C3, 0x05C3, 0x05D0, 0x05EA, 0x05F0, 0x05F4, 0x061B, 0x061B, 0x061F, 0x061F, 0x0621, 0x063A,
        0x0640, 0x064A, 0x066D, 0x066F, 0x0671, 0x06D5, 0x06DD, 0x06DD, 0x06E5, 0x06E6, 0x06FA, 0x06FE, 0x0700, 0x070D, 0x0710, 0x0710,
        0x0712, 0x072C, 0x0780, 0x07A5, 0x07B1, 0x07B1, 0x200F, 0x200F, 0xFB1D, 0xFB1D, 0xFB1F, 0xFB28, 0xFB2A, 0xFB36, 0xFB38, 0xFB3C,
        0xFB3E, 0xFB3E, 0xFB40, 0xFB41, 0xFB43, 0xFB44, 0xFB46, 0xFBB1, 0xFBD3, 0xFD3D, 0xFD50, 0xFD8F, 0xFD92, 0xFDC7, 0xFDF0, 0xFDFC,
        0xFE70, 0xFE74, 0xFE76, 0xFEFC,
    ];

    // The blocks of right-to-left scripts (Hebrew to Thaana and later additions, presentation forms, and the supplementary-plane scripts).
    private static ReadOnlySpan<int> RightToLeftBlocks =>
    [
        0x0590, 0x08FF, 0xFB1D, 0xFDFF, 0xFE70, 0xFEFF, 0x10800, 0x10FFF, 0x1E800, 0x1EFFF,
    ];

    /// <summary>
    /// Prepares a password (SASLprep, then UTF-8, then the first 127 bytes) as revision 6 uses it for every algorithm.
    /// </summary>
    /// <param name="password">The password; <see langword="null"/> is the empty password.</param>
    /// <param name="reporter">The reporter that receives <c>PS2731</c> before the exception is thrown, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The password bytes, 0 to 127 of them. Truncation is at a byte boundary, as the algorithm says, and may cut a character.</returns>
    /// <exception cref="PowerSharpException">The password contains a prohibited or unassigned character, or breaks the bidirectional rule, code <c>PS2731</c>. The password is not part of the message.</exception>
    public static byte[] PrepareToUtf8(string? password, DiagnosticsReporter? reporter = null)
    {
        if (string.IsNullOrEmpty(password))
        {
            return [];
        }

        if (!TryPrepare(password, out string? prepared))
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.PasswordContainsCharactersAlgorithmCannotEncode;
            (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(
                descriptor,
                new PowerSharpException(descriptor.Code, descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty)));
        }

        byte[] encoded = Encoding.UTF8.GetBytes(prepared);
        return encoded.Length <= MaxPasswordBytes ? encoded : encoded.AsSpan(0, MaxPasswordBytes).ToArray();
    }

    /// <summary>Applies the SASLprep profile of stringprep to a password, without the UTF-8 encoding and the truncation.</summary>
    /// <param name="password">The password.</param>
    /// <param name="prepared">The prepared text, or <see langword="null"/> when the password is rejected.</param>
    /// <returns><see langword="true"/> when the password is acceptable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    public static bool TryPrepare(string password, [NotNullWhen(true)] out string? prepared)
    {
        ArgumentNullException.ThrowIfNull(password);
        prepared = null;

        // Step 1, the mapping: table B.1 to nothing, table C.1.2 to U+0020. Every mapped character is in the basic multilingual plane.
        StringBuilder mapped = new(password.Length);
        foreach (char c in password)
        {
            if (InRanges(MappedToNothing, c))
            {
                continue;
            }

            mapped.Append(InRanges(NonAsciiSpaces, c) ? ' ' : c);
        }

        // Step 2, the normalization.
        string normalized = Normalizer.Normalize(mapped.ToString(), UnicodeNormalizationForm.Nfkc);

        // Steps 3 and 4, the prohibited output and the bidirectional check.
        bool hasRandAl = false;
        bool hasL = false;
        bool firstIsRandAl = false;
        bool lastIsRandAl = false;
        int index = 0;
        while (index < normalized.Length)
        {
            int codePoint;
            bool atStart = index == 0;
            char c = normalized[index];
            if (char.IsHighSurrogate(c) && index + 1 < normalized.Length && char.IsLowSurrogate(normalized[index + 1]))
            {
                codePoint = char.ConvertToUtf32(c, normalized[index + 1]);
                index += 2;
            }
            else
            {
                codePoint = c;
                index++;
            }

            if (IsProhibitedOrUnassigned(codePoint))
            {
                return false;
            }

            bool randAl = IsRandAlCat(codePoint);
            if (randAl)
            {
                hasRandAl = true;
            }
            else if (IsLCat(codePoint))
            {
                hasL = true;
            }

            if (atStart)
            {
                firstIsRandAl = randAl;
            }

            lastIsRandAl = randAl;
        }

        if (hasRandAl && (hasL || !firstIsRandAl || !lastIsRandAl))
        {
            return false;
        }

        prepared = normalized;
        return true;
    }

    /// <summary>Gets whether a code point is in table B.1, which stringprep maps to nothing.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> for a code point that SASLprep removes.</returns>
    public static bool IsMappedToNothing(int codePoint)
    {
        return InRanges(MappedToNothing, codePoint);
    }

    /// <summary>Gets whether a code point is in table C.1.2, which SASLprep maps to U+0020.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> for a non-ASCII space.</returns>
    public static bool IsNonAsciiSpace(int codePoint)
    {
        return InRanges(NonAsciiSpaces, codePoint);
    }

    /// <summary>
    /// Gets whether SASLprep prohibits a code point in its output because of the tables C.1.2 to C.9 (not counting unassigned code points).
    /// </summary>
    /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
    /// <returns><see langword="true"/> for a prohibited code point.</returns>
    public static bool IsProhibitedByTables(int codePoint)
    {
        return InRanges(Prohibited, codePoint)
            || InRanges(NonAsciiSpaces, codePoint)
            || ((codePoint & 0xFFFE) == 0xFFFE && codePoint <= 0x10FFFF)
            || codePoint is >= 0xF0000 and <= 0xFFFFD
            || codePoint is >= 0x100000 and <= 0x10FFFD;
    }

    /// <summary>Gets whether a code point is in table D.1 of RFC 3454 (bidirectional property R or AL).</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> for a code point of table D.1.</returns>
    public static bool IsInTableD1(int codePoint)
    {
        return InRanges(RandAlCat, codePoint);
    }

    private static bool IsProhibitedOrUnassigned(int codePoint)
    {
        return codePoint > 0x10FFFF
            || IsProhibitedByTables(codePoint)
            || CharUnicodeInfo.GetUnicodeCategory(codePoint) == UnicodeCategory.OtherNotAssigned;
    }

    private static bool IsRandAlCat(int codePoint)
    {
        if (InRanges(RandAlCat, codePoint))
        {
            return true;
        }

        return InRanges(RightToLeftBlocks, codePoint) && IsLetter(CharUnicodeInfo.GetUnicodeCategory(codePoint));
    }

    private static bool IsLCat(int codePoint)
    {
        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(codePoint);
        return IsLetter(category) || category is UnicodeCategory.SpacingCombiningMark or UnicodeCategory.LetterNumber;
    }

    private static bool IsLetter(UnicodeCategory category)
    {
        return category is UnicodeCategory.UppercaseLetter
            or UnicodeCategory.LowercaseLetter
            or UnicodeCategory.TitlecaseLetter
            or UnicodeCategory.ModifierLetter
            or UnicodeCategory.OtherLetter;
    }

    private static bool InRanges(ReadOnlySpan<int> ranges, int value)
    {
        for (int index = 0; index < ranges.Length; index += 2)
        {
            if (value < ranges[index])
            {
                return false;
            }

            if (value <= ranges[index + 1])
            {
                return true;
            }
        }

        return false;
    }
}
