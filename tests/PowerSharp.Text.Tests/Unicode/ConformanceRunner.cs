// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Text.Tests.Unicode.Bidi;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode;

/// <summary>What a conformance file gave.</summary>
/// <param name="FileName">The name of the file.</param>
/// <param name="Cases">The number of cases in it.</param>
/// <param name="Passed">The number of cases that pass.</param>
/// <param name="Failures">The first cases that fail, with what was expected.</param>
internal sealed record ConformanceReport(string FileName, int Cases, int Passed, IReadOnlyList<string> Failures)
{
    public override string ToString()
    {
        double rate = Cases == 0 ? 0 : 100.0 * Passed / Cases;
        return string.Create(CultureInfo.InvariantCulture, $"{FileName} {UnicodeData.UnicodeVersion}: {Passed} of {Cases} cases pass ({rate:0.###} %)");
    }
}

/// <summary>
/// Runs the conformance files of the Unicode Character Database (T12.22.02, TR-LYT-003) of the version that the library has, from
/// <c>eng/unicode/&lt;version&gt;</c>. A runner gives <see langword="null"/> for a case that passes and a description for one that does not.
/// </summary>
internal static class ConformanceRunner
{
    private const int MaxFailures = 20;

    private static readonly SortedDictionary<string, Func<IEnumerable<string>, IEnumerable<string?>>> s_files = new(StringComparer.Ordinal)
    {
        ["BidiTest.txt"] = BidiClasses,
        ["BidiCharacterTest.txt"] = BidiCharacters,
        ["LineBreakTest.txt"] = lines => Breaks(lines, LineBreaks),
        ["GraphemeBreakTest.txt"] = lines => Breaks(lines, GraphemeBoundaries),
        ["WordBreakTest.txt"] = lines => Breaks(lines, WordBoundaries),
        ["NormalizationTest.txt"] = Normalizations,
        ["emoji-test.txt"] = EmojiSequences,
    };

    /// <summary>Gets the names of the files.</summary>
    internal static IEnumerable<string> FileNames => s_files.Keys;

    /// <summary>Runs a file.</summary>
    internal static ConformanceReport Run(string fileName)
    {
        return Run(fileName, File.ReadLines(GetPath(fileName), Encoding.UTF8));
    }

    /// <summary>Runs lines as if they were those of a file.</summary>
    internal static ConformanceReport Run(string fileName, IEnumerable<string> lines)
    {
        int cases = 0;
        int passed = 0;
        List<string> failures = [];
        foreach (string? failure in s_files[fileName](lines))
        {
            cases++;
            if (failure is null)
            {
                passed++;
            }
            else if (failures.Count < MaxFailures)
            {
                failures.Add(failure);
            }
        }

        return new ConformanceReport(fileName, cases, passed, failures);
    }

    /// <summary>Gets the path of a file of the Unicode version that the library has.</summary>
    internal static string GetPath(string fileName)
    {
        return Path.Combine(LineBreaking.LineBreakConformanceTests.RepositoryRoot(), "eng", "unicode", UnicodeData.UnicodeVersion.ToString(), fileName);
    }

    // UAX #9: the levels after rule L1 and the visual order, for bidi classes and each paragraph direction of the bit set.
    private static IEnumerable<string?> BidiClasses(IEnumerable<string> lines)
    {
        int[] expectedLevels = [];
        int[] expectedOrder = [];
        foreach (string line in lines)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line.StartsWith("@Levels:", StringComparison.Ordinal))
            {
                expectedLevels = ParseNumbers(line["@Levels:".Length..]);
            }
            else if (line.StartsWith("@Reorder:", StringComparison.Ordinal))
            {
                expectedOrder = ParseNumbers(line["@Reorder:".Length..]);
            }
            else if (line[0] != '@')
            {
                string[] fields = line.Split(';');
                UcdBidiClass[] classes = ResolutionTests.ParseClasses(fields[0]);
                int bits = int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                for (int bit = 0; bit < 3; bit++)
                {
                    if ((bits & (1 << bit)) != 0)
                    {
                        yield return CheckBidiClasses(line, classes, bit, expectedLevels, expectedOrder);
                    }
                }
            }
        }
    }

    private static string? CheckBidiClasses(string line, UcdBidiClass[] classes, int bit, int[] expectedLevels, int[] expectedOrder)
    {
        int[] matches = new int[classes.Length];
        ExplicitLevels.MatchIsolates(classes, matches);
        BidiLineKind[] kinds = Array.ConvertAll(classes, LineReordering.GetKind);
        byte paragraphLevel = bit == 0 ? ExplicitLevels.GetFirstStrongLevel(classes, matches, 0, classes.Length) : (byte)(bit - 1);
        var types = new UcdBidiClass[classes.Length];
        byte[] levels = new byte[classes.Length];
        ExplicitLevels.ResolveLevels(classes, matches, paragraphLevel, types, levels);
        ImplicitLevels.Resolve(classes, [], matches, paragraphLevel, types, levels);
        LineReordering.ApplyL1(kinds, paragraphLevel, levels);
        int[] order = new int[classes.Length];
        LineReordering.Reorder(levels, kinds, 0, order);
        int[] visual = [.. order.Where(i => !ExplicitLevels.IsRemovedByX9(classes[i]))];
        return LevelsMatch(expectedLevels, levels) && visual.SequenceEqual(expectedOrder)
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{line} (paragraph bit {1 << bit}): levels {string.Join(' ', levels)}, order {string.Join(' ', visual)}");
    }

    // UAX #9 through the public classes, for code points.
    private static IEnumerable<string?> BidiCharacters(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split(';');
            int[] codePoints = Array.ConvertAll(Tokens(fields[0]), ParseHex);
            string text = ToText(fields[0]);
            var codePointAt = new Dictionary<int, int>();
            int offset = 0;
            for (int i = 0; i < codePoints.Length; i++)
            {
                codePointAt.Add(offset, i);
                offset += codePoints[i] > 0xFFFF ? 2 : 1;
            }

            var paragraph = BidiParagraph.Create(text, (BidiDirection)int.Parse(fields[1], CultureInfo.InvariantCulture));
            byte[] levels = new byte[text.Length];
            paragraph.GetLineLevels(0, text.Length, levels);
            byte[] resolved = [.. codePointAt.Keys.Select(start => levels[start])];
            int[] order = new int[text.Length];
            paragraph.ReorderLine(0, text.Length, order);
            int[] visual = [.. order.Where(codePointAt.ContainsKey).Select(unit => codePointAt[unit]).Where(i => !ExplicitLevels.IsRemovedByX9(UnicodeData.GetBidiClass(codePoints[i])))];
            yield return paragraph.ParagraphLevel == int.Parse(fields[2], CultureInfo.InvariantCulture)
                && LevelsMatch(ParseNumbers(fields[3]), resolved)
                && visual.SequenceEqual(ParseNumbers(fields[4]))
                    ? null
                    : string.Create(CultureInfo.InvariantCulture, $"{line}: paragraph level {paragraph.ParagraphLevel}, levels {string.Join(' ', resolved)}, order {string.Join(' ', visual)}");
        }
    }

    // UAX #14 and UAX #29: U+00F7 stands where a boundary is.
    private static IEnumerable<string?> Breaks(IEnumerable<string> lines, Func<string, List<int>> find)
    {
        foreach (string line in lines)
        {
            string data = WithoutComment(line);
            if (data.Length == 0)
            {
                continue;
            }

            (string text, List<int> expected) = LineBreaking.LineBreakConformanceTests.ParseCase(data);
            List<int> actual = find(text);
            yield return actual.SequenceEqual(expected) ? null : $"{line.Trim()}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]";
        }
    }

    private static List<int> LineBreaks(string text)
    {
        List<int> result = [];
        var breaks = new LineBreakEnumerator(text);
        while (breaks.MoveNext())
        {
            result.Add(breaks.Current);
        }

        return result;
    }

    private static List<int> GraphemeBoundaries(string text)
    {
        List<int> result = [0];
        var clusters = new GraphemeEnumerator(text);
        while (clusters.MoveNext())
        {
            result.Add(clusters.End);
        }

        return result;
    }

    private static List<int> WordBoundaries(string text)
    {
        List<int> result = [0];
        var words = new WordBoundaryEnumerator(text);
        while (words.MoveNext())
        {
            result.Add(words.End);
        }

        return result;
    }

    // UAX #15: the invariants in the header of the file. With c1 to c5 as the columns, NFC of c1 to c3 is c2 and of c4 and c5 is c4; NFD gives c3 and c5;
    // NFKC and NFKD of every column are c4 and c5.
    private static IEnumerable<string?> Normalizations(IEnumerable<string> lines)
    {
        (UnicodeNormalizationForm Form, int[] Expected)[] invariants =
        [
            (UnicodeNormalizationForm.Nfc, [1, 1, 1, 3, 3]),
            (UnicodeNormalizationForm.Nfd, [2, 2, 2, 4, 4]),
            (UnicodeNormalizationForm.Nfkc, [3, 3, 3, 3, 3]),
            (UnicodeNormalizationForm.Nfkd, [4, 4, 4, 4, 4]),
        ];
        foreach (string line in lines)
        {
            if (line.Length == 0 || line[0] is '#' or '@')
            {
                continue;
            }

            string[] columns = [.. line.Split(';').Take(5).Select(ToText)];
            string? failure = null;
            foreach ((UnicodeNormalizationForm form, int[] expected) in invariants)
            {
                for (int i = 0; i < columns.Length; i++)
                {
                    if (Normalizer.Normalize(columns[i], form) != columns[expected[i]])
                    {
                        failure ??= $"{line}: {form} of column {i + 1} is not column {expected[i] + 1}";
                    }
                }
            }

            yield return failure;
        }
    }

    // UTS #51: each sequence is one emoji segment. Fully qualified ones and components are also one grapheme cluster and shown as emoji.
    private static IEnumerable<string?> EmojiSequences(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            string data = WithoutComment(line);
            if (data.Length == 0)
            {
                continue;
            }

            string[] fields = data.Split(';');
            string text = ToText(fields[0]);
            bool isWhole = fields[1].Trim() is "fully-qualified" or "component";
            var segments = new EmojiSequenceEnumerator(text);
            bool passes = segments.MoveNext()
                && segments.Start == 0
                && segments.Length == text.Length
                && segments.Kind != EmojiSequenceKind.None
                && (!isWhole || (segments.Presentation == EmojiPresentation.Emoji && GraphemeBoundaries(text).Count == 2))
                && !segments.MoveNext();
            yield return passes ? null : line;
        }
    }

    // In the files, x is the level of a character that rule X9 removes.
    private static bool LevelsMatch(int[] expected, byte[] levels)
    {
        return expected.Length == levels.Length && expected.Zip(levels).All(static pair => pair.First < 0 || pair.First == pair.Second);
    }

    private static int[] ParseNumbers(string field)
    {
        return Array.ConvertAll(Tokens(field), static token => token == "x" ? -1 : int.Parse(token, CultureInfo.InvariantCulture));
    }

    private static string ToText(string field)
    {
        return string.Concat(Tokens(field).Select(static token => char.ConvertFromUtf32(ParseHex(token))));
    }

    private static int ParseHex(string token)
    {
        return int.Parse(token, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
    }

    private static string[] Tokens(string field)
    {
        return field.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    private static string WithoutComment(string line)
    {
        int comment = line.IndexOf('#', StringComparison.Ordinal);
        return (comment < 0 ? line : line[..comment]).Trim();
    }
}
