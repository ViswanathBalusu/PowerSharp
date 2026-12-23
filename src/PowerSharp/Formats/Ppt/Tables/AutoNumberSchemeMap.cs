// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>The auto-number schemes of <c>TextAutoNumberSchemeEnum</c> ([MS-PPT] section 2.13.31; spec 22 section 5.3.3).</summary>
internal static class AutoNumberSchemeMap
{
    // Indexed by the value of the enumeration, 0x0000 to 0x0028.
    private static readonly AutoNumberScheme[] s_schemes =
    [
        AutoNumberScheme.AlphaLcPeriod,
        AutoNumberScheme.AlphaUcPeriod,
        AutoNumberScheme.ArabicParenR,
        AutoNumberScheme.ArabicPeriod,
        AutoNumberScheme.RomanLcParenBoth,
        AutoNumberScheme.RomanLcParenR,
        AutoNumberScheme.RomanLcPeriod,
        AutoNumberScheme.RomanUcPeriod,
        AutoNumberScheme.AlphaLcParenBoth,
        AutoNumberScheme.AlphaLcParenR,
        AutoNumberScheme.AlphaUcParenBoth,
        AutoNumberScheme.AlphaUcParenR,
        AutoNumberScheme.ArabicParenBoth,
        AutoNumberScheme.ArabicPlain,
        AutoNumberScheme.RomanUcParenBoth,
        AutoNumberScheme.RomanUcParenR,
        AutoNumberScheme.Ea1ChsPlain,
        AutoNumberScheme.Ea1ChsPeriod,
        AutoNumberScheme.CircleNumDbPlain,
        AutoNumberScheme.CircleNumWdWhitePlain,
        AutoNumberScheme.CircleNumWdBlackPlain,
        AutoNumberScheme.Ea1ChtPlain,
        AutoNumberScheme.Ea1ChtPeriod,
        AutoNumberScheme.Arabic1Minus,
        AutoNumberScheme.Arabic2Minus,
        AutoNumberScheme.Hebrew2Minus,
        AutoNumberScheme.Ea1JpnKorPlain,
        AutoNumberScheme.Ea1JpnKorPeriod,
        AutoNumberScheme.ArabicDbPlain,
        AutoNumberScheme.ArabicDbPeriod,
        AutoNumberScheme.ThaiAlphaPeriod,
        AutoNumberScheme.ThaiAlphaParenR,
        AutoNumberScheme.ThaiAlphaParenBoth,
        AutoNumberScheme.ThaiNumPeriod,
        AutoNumberScheme.ThaiNumParenR,
        AutoNumberScheme.ThaiNumParenBoth,
        AutoNumberScheme.HindiAlphaPeriod,
        AutoNumberScheme.HindiNumPeriod,
        AutoNumberScheme.Ea1JpnChsDbPeriod,
        AutoNumberScheme.HindiNumParenR,
        AutoNumberScheme.HindiAlpha1Period,
    ];

    /// <summary>Gets the number of schemes.</summary>
    internal static int Count => s_schemes.Length;

    /// <summary>Maps a value of the enumeration.</summary>
    /// <param name="value">The value.</param>
    /// <param name="scheme">The scheme; <c>arabicPeriod</c> when the value is not defined.</param>
    /// <returns><see langword="false"/> when the value is not defined.</returns>
    internal static bool TryGet(ushort value, out AutoNumberScheme scheme)
    {
        bool known = value < s_schemes.Length;
        scheme = known ? s_schemes[value] : AutoNumberScheme.ArabicPeriod;
        return known;
    }

    /// <summary>Finds the value of a scheme.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="false"/> when the binary format has no such scheme.</returns>
    internal static bool TryGetValue(AutoNumberScheme scheme, out ushort value)
    {
        for (int i = 0; i < s_schemes.Length; i++)
        {
            if (s_schemes[i] == scheme)
            {
                value = (ushort)i;
                return true;
            }
        }

        value = 0;
        return false;
    }
}
