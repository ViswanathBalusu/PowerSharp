// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Tables;

namespace PowerSharp.Privacy.Detectors;

/// <summary>The length of an IBAN by country, from the public IBAN registry of ISO 13616.</summary>
internal static class IbanCountryLengths
{
    private const string Table =
        "AD24AE23AL28AT20AZ28BA20BE16BG22BH22BI27BR29BY28CH21CR22CY28CZ24DE22DJ27DK18DO28EE20EG29ES24FI18FK18FO18FR27GB22GE22GI23GL18GR27GT28HN28HR21HU28IE22IL23IQ23IS26IT27"
        + "JO30KW30KZ20LB28LC32LI21LT20LU20LV21LY25MC27MD24ME22MK19MN20MR27MT31MU30NI28NL18NO15OM23PK24PL28PS29PT25QA29RO24RS22RU33SA24SC31SD18SE24SI19SK24SM27SO23ST25SV28TL23TN24"
        + "TR26UA29VA22VG24XK20YE30";

    private static readonly byte[] s_lengths = Create();

    /// <summary>Gets the length for a country code of two ASCII letters in either case, or 0.</summary>
    public static int Get(char first, char second)
    {
        return char.IsAsciiLetter(first) && char.IsAsciiLetter(second) ? s_lengths[IndexOf(first, second)] : 0;
    }

    private static int IndexOf(char first, char second)
    {
        return (((first | 0x20) - 'a') * 26) + ((second | 0x20) - 'a');
    }

    private static byte[] Create()
    {
        byte[] lengths = new byte[26 * 26];
        for (int i = 0; i < Table.Length; i += 4)
        {
            lengths[IndexOf(Table[i], Table[i + 1])] = (byte)(((Table[i + 2] - '0') * 10) + (Table[i + 3] - '0'));
        }

        return lengths;
    }
}
