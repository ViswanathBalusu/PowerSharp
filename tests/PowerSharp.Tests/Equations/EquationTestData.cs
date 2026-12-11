// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Equations;

namespace PowerSharp.Tests.Equations;

/// <summary>Reads the pinned Unicode data files and the symbol source that the equation table tests compare the generated tables with.</summary>
internal static class EquationTestData
{
    /// <summary>The SHA-256 of <c>MathClass.txt</c> of Unicode 17.0.0, as pinned in tools/MathTablesGen/MathClassGen.cs.</summary>
    public const string MathClassSha256 = "9799fa9018e6adea5f5fa0fba3b48b591df2d392268b67edefa8305c3ae9b5f7";

    /// <summary>One line of <c>UnicodeData.txt</c>.</summary>
    /// <param name="Name">The character name.</param>
    /// <param name="Category">The general category.</param>
    /// <param name="CombiningClass">The canonical combining class.</param>
    /// <param name="Decomposition">The decomposition field, such as <c>&lt;compat&gt; 0020 0301</c>.</param>
    internal sealed record UnicodeDataRow(string Name, string Category, int CombiningClass, string Decomposition);

    public static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    public static string UcdFile(string name)
    {
        return Path.Combine(RepositoryRoot(), "eng", "unicode", "17.0.0", name);
    }

    /// <summary>Reads every <c>code point ; class</c> line of <c>MathClass.txt</c> (single code points; the file has no ranges).</summary>
    public static Dictionary<int, UnicodeMathClass> ReadMathClassFile()
    {
        var result = new Dictionary<int, UnicodeMathClass>();
        foreach (string line in File.ReadLines(UcdFile("MathClass.txt"), Encoding.UTF8))
        {
            string text = line.Trim();
            if (text.Length == 0 || text.StartsWith('#'))
            {
                continue;
            }

            string[] fields = text.Split(';');
            int codePoint = int.Parse(fields[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            result.Add(codePoint, FromLetter(fields[1].Trim()[0]));
        }

        return result;
    }

    public static UnicodeMathClass FromLetter(char letter)
    {
        return letter switch
        {
            'N' => UnicodeMathClass.Normal,
            'A' => UnicodeMathClass.Alphabetic,
            'B' => UnicodeMathClass.Binary,
            'C' => UnicodeMathClass.Closing,
            'D' => UnicodeMathClass.Diacritic,
            'F' => UnicodeMathClass.Fence,
            'G' => UnicodeMathClass.GlyphPart,
            'L' => UnicodeMathClass.Large,
            'O' => UnicodeMathClass.Opening,
            'P' => UnicodeMathClass.Punctuation,
            'R' => UnicodeMathClass.Relation,
            'S' => UnicodeMathClass.Space,
            'U' => UnicodeMathClass.Unary,
            'V' => UnicodeMathClass.Vary,
            'X' => UnicodeMathClass.Special,
            _ => throw new ArgumentOutOfRangeException(nameof(letter), letter, "Not a MathClass.txt class letter."),
        };
    }

    /// <summary>Reads the rows of <c>UnicodeData.txt</c> for the code points asked for.</summary>
    public static Dictionary<int, UnicodeDataRow> ReadUnicodeData(IEnumerable<int> wanted)
    {
        HashSet<int> set = [.. wanted];
        var result = new Dictionary<int, UnicodeDataRow>();
        foreach (string line in File.ReadLines(UcdFile("UnicodeData.txt"), Encoding.UTF8))
        {
            string[] fields = line.Split(';');
            int codePoint = int.Parse(fields[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            if (set.Contains(codePoint))
            {
                result[codePoint] = new UnicodeDataRow(fields[1], fields[2], int.Parse(fields[3], CultureInfo.InvariantCulture), fields[5]);
            }
        }

        return result;
    }
}
