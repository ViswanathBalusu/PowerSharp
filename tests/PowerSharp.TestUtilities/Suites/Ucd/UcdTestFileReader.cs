// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Testing.Suites.Ucd;

/// <summary>
/// Reads the conformance files of the Unicode Character Database into typed cases (T36.17.02, FR-TST-370). The files of a Unicode version are the suite that
/// <see cref="SuiteName"/> names in <c>tests/external-suites.json</c>, which also has the number of cases that have to pass. Cases are read as they are asked for.
/// </summary>
/// <example>
/// <code>
/// ExternalSuites suites = ExternalSuites.Open(root);
/// foreach (BreakTestCase item in UcdTestFileReader.ReadBreakTest(suites.ReadLines(UcdTestFileReader.SuiteName("17.0.0"), "LineBreakTest.txt")))
/// {
///     // item.Text, item.Boundaries
/// }
/// </code>
/// </example>
public static class UcdTestFileReader
{
    private const string LevelsPrefix = "@Levels:";
    private const string ReorderPrefix = "@Reorder:";
    private const string PartPrefix = "@Part";
    private const string GroupPrefix = "# group:";
    private const string SubgroupPrefix = "# subgroup:";
    private const string Boundary = "\u00F7";
    private const string NoBoundary = "\u00D7";

    /// <summary>Gets the name of the suite of a Unicode version in <c>tests/external-suites.json</c>.</summary>
    /// <param name="unicodeVersion">The version with its three numbers, for example <c>17.0.0</c>.</param>
    /// <returns>The name.</returns>
    public static string SuiteName(string unicodeVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unicodeVersion);
        return "ucd-" + unicodeVersion + "-tests";
    }

    /// <summary>Reads <c>BidiTest.txt</c>.</summary>
    /// <param name="lines">The lines of the file.</param>
    /// <returns>The cases.</returns>
    /// <exception cref="FormatException">A line does not have the format of the file.</exception>
    public static IEnumerable<BidiTestCase> ReadBidiTest(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return Read(lines);

        static IEnumerable<BidiTestCase> Read(IEnumerable<string> lines)
        {
            int?[] levels = [];
            int[] order = [];
            foreach ((int number, string data, _) in Data(lines))
            {
                if (data.StartsWith(LevelsPrefix, StringComparison.Ordinal))
                {
                    levels = ParseLevels(number, data[LevelsPrefix.Length..]);
                }
                else if (data.StartsWith(ReorderPrefix, StringComparison.Ordinal))
                {
                    order = ParseNumbers(number, data[ReorderPrefix.Length..]);
                }
                else if (data[0] != '@')
                {
                    // Another line with an at sign is reserved for later versions, and to be skipped (the header of the file).
                    string[] fields = Fields(number, data, 2);
                    string[] classes = Tokens(fields[0]);
                    if (classes.Length != levels.Length || !int.TryParse(fields[1].Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int directions) || directions is 0 or > 7)
                    {
                        throw Malformed(number, data);
                    }

                    yield return new BidiTestCase(number, classes, directions, levels, order);
                }
            }
        }
    }

    /// <summary>Reads <c>BidiCharacterTest.txt</c>.</summary>
    /// <param name="lines">The lines of the file.</param>
    /// <returns>The cases.</returns>
    /// <exception cref="FormatException">A line does not have the format of the file.</exception>
    public static IEnumerable<BidiCharacterTestCase> ReadBidiCharacterTest(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return Read(lines);

        static IEnumerable<BidiCharacterTestCase> Read(IEnumerable<string> lines)
        {
            foreach ((int number, string data, _) in Data(lines))
            {
                string[] fields = Fields(number, data, 5);
                int[] codePoints = [.. Tokens(fields[0]).Select(token => ParseCodePoint(number, token))];
                int?[] levels = ParseLevels(number, fields[3]);
                int[] header = ParseNumbers(number, fields[1] + " " + fields[2]);
                if (levels.Length != codePoints.Length || header.Length != 2)
                {
                    throw Malformed(number, data);
                }

                yield return new BidiCharacterTestCase(number, codePoints, header[0], header[1], levels, ParseNumbers(number, fields[4]));
            }
        }
    }

    /// <summary>Reads <c>LineBreakTest.txt</c>, <c>GraphemeBreakTest.txt</c>, <c>WordBreakTest.txt</c> or <c>SentenceBreakTest.txt</c>.</summary>
    /// <param name="lines">The lines of the file.</param>
    /// <returns>The cases.</returns>
    /// <exception cref="FormatException">A line does not have the format of the file.</exception>
    public static IEnumerable<BreakTestCase> ReadBreakTest(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return Read(lines);

        static IEnumerable<BreakTestCase> Read(IEnumerable<string> lines)
        {
            foreach ((int number, string data, string comment) in Data(lines))
            {
                // Marks and code points take turns, and a mark is first and last.
                string[] tokens = Tokens(data);
                var text = new System.Text.StringBuilder();
                List<int> boundaries = [];
                for (int i = 0; i < tokens.Length; i++)
                {
                    if (i % 2 != 0)
                    {
                        text.Append(char.ConvertFromUtf32(ParseCodePoint(number, tokens[i])));
                    }
                    else if (tokens[i] == Boundary)
                    {
                        boundaries.Add(text.Length);
                    }
                    else if (tokens[i] != NoBoundary)
                    {
                        throw Malformed(number, data);
                    }
                }

                yield return tokens.Length % 2 != 0 ? new BreakTestCase(number, text.ToString(), boundaries, comment) : throw Malformed(number, data);
            }
        }
    }

    /// <summary>Reads <c>NormalizationTest.txt</c>.</summary>
    /// <param name="lines">The lines of the file.</param>
    /// <returns>The cases.</returns>
    /// <exception cref="FormatException">A line does not have the format of the file.</exception>
    public static IEnumerable<NormalizationTestCase> ReadNormalizationTest(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return Read(lines);

        static IEnumerable<NormalizationTestCase> Read(IEnumerable<string> lines)
        {
            int part = 0;
            foreach ((int number, string data, _) in Data(lines))
            {
                if (data[0] == '@')
                {
                    part = data.StartsWith(PartPrefix, StringComparison.Ordinal) && int.TryParse(data[PartPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                        ? value
                        : throw Malformed(number, data);
                    continue;
                }

                string[] columns = [.. Fields(number, data, 5).Take(5).Select(field => ToText(number, field))];
                yield return new NormalizationTestCase(number, part, columns[0], columns[1], columns[2], columns[3], columns[4]);
            }
        }
    }

    /// <summary>Reads <c>emoji-test.txt</c>.</summary>
    /// <param name="lines">The lines of the file.</param>
    /// <returns>The cases.</returns>
    /// <exception cref="FormatException">A line does not have the format of the file.</exception>
    public static IEnumerable<EmojiTestCase> ReadEmojiTest(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return Read(lines);

        static IEnumerable<EmojiTestCase> Read(IEnumerable<string> lines)
        {
            string group = string.Empty;
            string subgroup = string.Empty;
            int number = 0;
            foreach (string line in lines)
            {
                number++;
                if (line.StartsWith(GroupPrefix, StringComparison.Ordinal))
                {
                    group = line[GroupPrefix.Length..].Trim();
                }
                else if (line.StartsWith(SubgroupPrefix, StringComparison.Ordinal))
                {
                    subgroup = line[SubgroupPrefix.Length..].Trim();
                }
                else if (Split(line) is ({ Length: > 0 } data, string comment))
                {
                    string[] fields = Fields(number, data, 2);
                    EmojiTestStatus status = fields[1].Trim() switch
                    {
                        "component" => EmojiTestStatus.Component,
                        "fully-qualified" => EmojiTestStatus.FullyQualified,
                        "minimally-qualified" => EmojiTestStatus.MinimallyQualified,
                        "unqualified" => EmojiTestStatus.Unqualified,
                        _ => throw Malformed(number, data),
                    };
                    yield return new EmojiTestCase(number, ToText(number, fields[0]), status, group, subgroup, comment);
                }
            }
        }
    }

    private static IEnumerable<(int Number, string Data, string Comment)> Data(IEnumerable<string> lines)
    {
        int number = 0;
        foreach (string line in lines)
        {
            number++;
            (string data, string comment) = Split(line);
            if (data.Length != 0)
            {
                yield return (number, data, comment);
            }
        }
    }

    private static (string Data, string Comment) Split(string line)
    {
        int comment = line.IndexOf('#', StringComparison.Ordinal);
        return comment < 0 ? (line.Trim(), string.Empty) : (line[..comment].Trim(), line[(comment + 1)..].Trim());
    }

    private static string[] Fields(int number, string data, int count)
    {
        string[] fields = data.Split(';');
        return fields.Length >= count ? fields : throw Malformed(number, data);
    }

    // In the files, x is the level of a character that rule X9 removes.
    private static int?[] ParseLevels(int number, string field)
    {
        return [.. Tokens(field).Select(token => token == "x" ? (int?)null : ParseNumbers(number, token)[0])];
    }

    private static int[] ParseNumbers(int number, string field)
    {
        return [.. Tokens(field).Select(token => int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : throw Malformed(number, field))];
    }

    private static string ToText(int number, string field)
    {
        string[] tokens = Tokens(field);
        return tokens.Length != 0 ? string.Concat(tokens.Select(token => char.ConvertFromUtf32(ParseCodePoint(number, token)))) : throw Malformed(number, field);
    }

    private static int ParseCodePoint(int number, string token)
    {
        return int.TryParse(token, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value) && System.Text.Rune.IsValid(value) ? value : throw Malformed(number, token);
    }

    private static string[] Tokens(string field)
    {
        return field.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    private static FormatException Malformed(int number, string data)
    {
        return new FormatException(string.Create(CultureInfo.InvariantCulture, $"Line {number} does not have the format of the file: {data}"));
    }
}
