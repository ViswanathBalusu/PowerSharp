// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Suites;
using PowerSharp.Testing.Suites.Ucd;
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
/// Runs the conformance files of the Unicode Character Database (T12.22.02, TR-LYT-003) of the version that the library has: the suite of that version in
/// <c>tests/external-suites.json</c>, read by <see cref="UcdTestFileReader"/>. A runner gives <see langword="null"/> for a case that passes and a description for one
/// that does not.
/// </summary>
internal static class ConformanceRunner
{
    private const int MaxFailures = 20;

    private static readonly Lazy<ExternalSuites> s_suites = new(static () => ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)));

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

    /// <summary>Gets the suite of the Unicode version of the library, with the number of cases that each file has to pass.</summary>
    internal static ExternalSuite Suite => s_suites.Value.Get(SuiteName);

    private static string SuiteName => UcdTestFileReader.SuiteName(UnicodeData.UnicodeVersion.ToString());

    /// <summary>Runs a file.</summary>
    internal static ConformanceReport Run(string fileName)
    {
        return Run(fileName, ReadLines(fileName));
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

    /// <summary>Reads a file of the Unicode version that the library has.</summary>
    internal static IEnumerable<string> ReadLines(string fileName)
    {
        return s_suites.Value.ReadLines(SuiteName, fileName);
    }

    // UAX #9: the levels after rule L1 and the visual order, for bidi classes and each paragraph direction of the bit set.
    private static IEnumerable<string?> BidiClasses(IEnumerable<string> lines)
    {
        foreach (BidiTestCase item in UcdTestFileReader.ReadBidiTest(lines))
        {
            UcdBidiClass[] classes = ResolutionTests.ParseClasses(string.Join(' ', item.Classes));
            for (int bit = 0; bit < 3; bit++)
            {
                if ((item.ParagraphDirections & (1 << bit)) != 0)
                {
                    yield return CheckBidiClasses(item, classes, bit);
                }
            }
        }
    }

    private static string? CheckBidiClasses(BidiTestCase item, UcdBidiClass[] classes, int bit)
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
        return LevelsMatch(item.Levels, levels) && visual.SequenceEqual(item.VisualOrder)
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"line {item.Line}, {string.Join(' ', item.Classes)} (paragraph bit {1 << bit}): levels {string.Join(' ', levels)}, order {string.Join(' ', visual)}");
    }

    // UAX #9 through the public classes, for code points.
    private static IEnumerable<string?> BidiCharacters(IEnumerable<string> lines)
    {
        foreach (BidiCharacterTestCase item in UcdTestFileReader.ReadBidiCharacterTest(lines))
        {
            string text = item.Text;
            var codePointAt = new Dictionary<int, int>();
            int offset = 0;
            for (int i = 0; i < item.CodePoints.Count; i++)
            {
                codePointAt.Add(offset, i);
                offset += item.CodePoints[i] > 0xFFFF ? 2 : 1;
            }

            var paragraph = BidiParagraph.Create(text, (BidiDirection)item.ParagraphDirection);
            byte[] levels = new byte[text.Length];
            paragraph.GetLineLevels(0, text.Length, levels);
            byte[] resolved = [.. codePointAt.Keys.Select(start => levels[start])];
            int[] order = new int[text.Length];
            paragraph.ReorderLine(0, text.Length, order);
            int[] visual = [.. order.Where(codePointAt.ContainsKey).Select(unit => codePointAt[unit]).Where(i => !ExplicitLevels.IsRemovedByX9(UnicodeData.GetBidiClass(item.CodePoints[i])))];
            yield return paragraph.ParagraphLevel == item.ParagraphLevel && LevelsMatch(item.Levels, resolved) && visual.SequenceEqual(item.VisualOrder)
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"line {item.Line}: paragraph level {paragraph.ParagraphLevel}, levels {string.Join(' ', resolved)}, order {string.Join(' ', visual)}");
        }
    }

    // UAX #14 and UAX #29.
    private static IEnumerable<string?> Breaks(IEnumerable<string> lines, Func<string, List<int>> find)
    {
        foreach (BreakTestCase item in UcdTestFileReader.ReadBreakTest(lines))
        {
            List<int> actual = find(item.Text);
            yield return actual.SequenceEqual(item.Boundaries) ? null : $"line {item.Line}: expected [{string.Join(", ", item.Boundaries)}], got [{string.Join(", ", actual)}]: {item.Comment}";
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
        foreach (NormalizationTestCase item in UcdTestFileReader.ReadNormalizationTest(lines))
        {
            IReadOnlyList<string> columns = item.Columns;
            string? failure = null;
            foreach ((UnicodeNormalizationForm form, int[] expected) in invariants)
            {
                for (int i = 0; i < columns.Count; i++)
                {
                    if (Normalizer.Normalize(columns[i], form) != columns[expected[i]])
                    {
                        failure ??= $"line {item.Line}: {form} of column {i + 1} is not column {expected[i] + 1}";
                    }
                }
            }

            yield return failure;
        }
    }

    // UTS #51: each sequence is one emoji segment. Fully qualified ones and components are also one grapheme cluster and shown as emoji.
    private static IEnumerable<string?> EmojiSequences(IEnumerable<string> lines)
    {
        foreach (EmojiTestCase item in UcdTestFileReader.ReadEmojiTest(lines))
        {
            string text = item.Text;
            bool isWhole = item.Status is EmojiTestStatus.FullyQualified or EmojiTestStatus.Component;
            var segments = new EmojiSequenceEnumerator(text);
            bool passes = segments.MoveNext()
                && segments.Start == 0
                && segments.Length == text.Length
                && segments.Kind != EmojiSequenceKind.None
                && (!isWhole || (segments.Presentation == EmojiPresentation.Emoji && GraphemeBoundaries(text).Count == 2))
                && !segments.MoveNext();
            yield return passes ? null : $"line {item.Line}: {item.Comment}";
        }
    }

    // A character that rule X9 removes has no expected level.
    private static bool LevelsMatch(IReadOnlyList<int?> expected, byte[] levels)
    {
        return expected.Count == levels.Length && expected.Zip(levels).All(static pair => pair.First is null || pair.First == pair.Second);
    }
}
