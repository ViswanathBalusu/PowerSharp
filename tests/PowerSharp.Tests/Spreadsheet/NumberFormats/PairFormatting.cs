// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>Runs the pairs of the corpus through the formatter and reports the failures with the pair file and line (shared by the tests of S16.24).</summary>
internal static class PairFormatting
{
    /// <summary>Formats a pair with the Invariant culture and the date system and General mode of the pair.</summary>
    /// <param name="pair">The pair.</param>
    /// <returns>The formatted value.</returns>
    public static FormattedValue Format(FormatPair pair)
    {
        var code = NumberFormatCode.Parse(pair.Code);
        var context = new NumberFormatContext(
            NumberFormatCulture.Invariant,
            pair.DateSystem,
            pair.Mode == "Cell" ? GeneralFormatMode.Cell : GeneralFormatMode.Chart);
        return pair.Value.Kind switch
        {
            FormatPairValueKind.Number => NumberFormatter.Format(pair.Value.Number, code, context),
            FormatPairValueKind.Text => NumberFormatter.FormatText(pair.Value.Text, code, context),
            FormatPairValueKind.Boolean => NumberFormatter.FormatBoolean(pair.Value.Boolean),
            FormatPairValueKind.Error => NumberFormatter.FormatError(pair.Value.Text!),
            _ => throw new InvalidOperationException("Unknown value kind."),
        };
    }

    /// <summary>Tells whether the first section of the code of a pair is of one of the kinds, in the Invariant culture.</summary>
    /// <param name="pair">The pair.</param>
    /// <param name="kinds">The section kinds.</param>
    /// <returns><see langword="true"/> when the pair belongs to the kinds.</returns>
    public static bool HasSection(FormatPair pair, params NumberFormatSectionKind[] kinds)
    {
        if (pair.Culture != "Invariant")
        {
            return false;
        }

        foreach (NumberFormatSection section in NumberFormatCode.Parse(pair.Code).Sections)
        {
            if (Array.IndexOf(kinds, section.Kind) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Formats every pair and collects the pairs whose text differs from the expected text.</summary>
    /// <param name="pairs">The pairs.</param>
    /// <param name="perFile">The number of pairs run for each file.</param>
    /// <returns>One line per failure.</returns>
    public static List<string> Run(IEnumerable<FormatPair> pairs, SortedDictionary<string, int> perFile)
    {
        var failures = new List<string>();
        foreach (FormatPair pair in pairs)
        {
            perFile[pair.File] = perFile.GetValueOrDefault(pair.File) + 1;
            FormattedValue actual = Format(pair);
            if (actual.Text != pair.Expected)
            {
                failures.Add(pair.Name + ": expected '" + pair.Expected + "' but was '" + actual.Text + "' (" + pair.Value.Number.ToString("R", CultureInfo.InvariantCulture) + ")");
            }
        }

        return failures;
    }
}
