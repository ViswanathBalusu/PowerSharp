// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode.LineBreaking;

/// <summary>
/// Runs every line of the committed <c>eng/unicode/17.0.0/LineBreakTest.txt</c> through <see cref="LineBreakEnumerator"/>
/// with default tailoring (T12.03.04, FR-LYT-106: 100 % required), and checks the parts of the enumerator's contract that the
/// conformance file does not show: mandatory breaks, the end of text, lone surrogates and allocation-free enumeration.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-106")]
public sealed class LineBreakConformanceTests
{
    private const string UnicodeVersion = "17.0.0";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void LineBreakTest_EveryLinePasses()
    {
        string path = Path.Combine(RepositoryRoot(), "eng", "unicode", UnicodeVersion, "LineBreakTest.txt");
        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
        int total = 0;
        int passed = 0;
        List<string> failures = [];
        List<int> actual = [];
        for (int number = 0; number < lines.Length; number++)
        {
            string line = lines[number];
            int hash = line.IndexOf('#', StringComparison.Ordinal);
            string data = (hash >= 0 ? line[..hash] : line).Trim();
            if (data.Length == 0)
            {
                continue;
            }

            total++;
            (string text, List<int> expected) = ParseCase(data);
            actual.Clear();
            var breaks = new LineBreakEnumerator(text);
            while (breaks.MoveNext())
            {
                actual.Add(breaks.Current);
            }

            if (actual.SequenceEqual(expected))
            {
                passed++;
            }
            else if (failures.Count < 20)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"line {number + 1}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]: {line}"));
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"LineBreakTest-{UnicodeVersion}: {passed} of {total} cases pass."));
        Assert.IsGreaterThan(19000, total, "LineBreakTest.txt has fewer cases than expected.");
        Assert.AreEqual(total, passed, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    public void EmptyText_HasNoOpportunity()
    {
        var breaks = new LineBreakEnumerator(ReadOnlySpan<char>.Empty);
        Assert.IsFalse(breaks.MoveNext());
        Assert.IsFalse(breaks.MoveNext());
    }

    [TestMethod]
    public void HardBreaks_AreMandatory()
    {
        (int Position, bool Mandatory)[] result = Collect("ab cd\r\nef\ngh\u2028i\u0085");
        (int, bool)[] expected = [(3, false), (7, true), (10, true), (13, true), (15, true)];
        CollectionAssert.AreEqual(expected, result);
    }

    [TestMethod]
    public void EndOfText_IsAnOpportunityThatIsNotMandatoryAfterOrdinaryText()
    {
        (int, bool)[] expected = [(5, false)];
        CollectionAssert.AreEqual(expected, Collect("hello"));
    }

    [TestMethod]
    public void SurrogatePairs_AreOneCodePoint_AndLoneSurrogatesAreAlphabetic()
    {
        // U+20000 (ID) twice: a break between them at index 2 and at the end; a lone surrogate is AL, so it joins letters (LB28).
        (int, bool)[] ideographs = [(2, false), (4, false)];
        CollectionAssert.AreEqual(ideographs, Collect("\uD840\uDC00\uD840\uDC00"));
        (int, bool)[] lone = [(3, false)];
        CollectionAssert.AreEqual(lone, Collect("a\uD800b"));
        (int, bool)[] loneLow = [(2, false), (3, false)];
        CollectionAssert.AreEqual(loneLow, Collect("\uDC00 b"));
    }

    [TestMethod]
    public void Foreach_GivesTheSameOpportunitiesAsMoveNext()
    {
        const string Text = "The quick (\u201Cbrown\u201D) fox\u2014jumps 12,345.67 $ over \u4E00\u4E8C\u3002";
        List<int> viaForeach = [];
        foreach (int position in new LineBreakEnumerator(Text))
        {
            viaForeach.Add(position);
        }

        int[] viaMoveNext = [.. Collect(Text).Select(item => item.Position)];
        CollectionAssert.AreEqual(viaMoveNext, viaForeach);
    }

    [TestMethod]
    public void Enumeration_DoesNotAllocate()
    {
        const string Text = "Lorem ipsum (dolor) sit-amet, \u201Cconsectetur\u201D 1,234.5% \u0E01\u0E32\u0E23 \u1B05\u1B44\u1B13 \U0001F1E6\U0001F1E8\U0001F1E9 \u4E00\u3001\u4E8C.\r\n";
        int count = CountBreaks(Text);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int again = CountBreaks(Text);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(count, again);
        Assert.AreEqual(0L, allocated);
    }

    private static int CountBreaks(string text)
    {
        int count = 0;
        var breaks = new LineBreakEnumerator(text);
        while (breaks.MoveNext())
        {
            count++;
        }

        return count;
    }

    private static (int Position, bool Mandatory)[] Collect(string text)
    {
        List<(int, bool)> result = [];
        var breaks = new LineBreakEnumerator(text);
        while (breaks.MoveNext())
        {
            result.Add((breaks.Current, breaks.IsMandatory));
        }

        return [.. result];
    }

    /// <summary>Parses a case ("x 0041 / 0020 x ..." with U+00D7 for x and U+00F7 for /) into the text and the UTF-16 indices of the U+00F7 marks.</summary>
    internal static (string Text, List<int> Breaks) ParseCase(string data)
    {
        StringBuilder text = new();
        List<int> breaks = [];
        foreach (string token in data.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (token == "\u00F7")
            {
                breaks.Add(text.Length);
            }
            else if (token != "\u00D7")
            {
                int codePoint = int.Parse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (codePoint < 0x10000)
                {
                    text.Append((char)codePoint);
                }
                else
                {
                    text.Append(char.ConvertFromUtf32(codePoint));
                }
            }
        }

        return (text.ToString(), breaks);
    }

    internal static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }
}
