// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode;

/// <summary>
/// UAX #15 normalization (T12.03.08, FR-LYT-112, FR-LYT-117): every line of the committed <c>NormalizationTest.txt</c> of
/// eng/unicode/17.0.0 with its five invariants for NFC, NFD, NFKC and NFKD, the "not listed means unchanged" rule of Part 1 for
/// every code point, and cases for the Hangul algorithm, the buffer API and hostile text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-112")]
[Requirement("FR-LYT-117")]
public sealed class NormalizationConformanceTests
{
    private const string UcdDirectory = "17.0.0";
    private const int NormalizationTestLines = 20034;
    private const int Part1Lines = 17086;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void NormalizationTest_PassesEveryLineForAllFourForms()
    {
        List<string> failures = [];
        int lines = 0;
        foreach ((int lineNumber, string[] c, _) in ReadNormalizationTest())
        {
            lines++;

            // c2 == toNFC(c1) == toNFC(c2) == toNFC(c3); c4 == toNFC(c4) == toNFC(c5)
            Check(failures, lineNumber, "NFC", c[1], c[0], c[1], c[2]);
            Check(failures, lineNumber, "NFC", c[3], c[3], c[4]);

            // c3 == toNFD(c1) == toNFD(c2) == toNFD(c3); c5 == toNFD(c4) == toNFD(c5)
            Check(failures, lineNumber, "NFD", c[2], c[0], c[1], c[2]);
            Check(failures, lineNumber, "NFD", c[4], c[3], c[4]);

            // c4 == toNFKC(c1) == ... == toNFKC(c5); c5 == toNFKD(c1) == ... == toNFKD(c5)
            Check(failures, lineNumber, "NFKC", c[3], c[0], c[1], c[2], c[3], c[4]);
            Check(failures, lineNumber, "NFKD", c[4], c[0], c[1], c[2], c[3], c[4]);
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(20)));
        Assert.AreEqual(NormalizationTestLines, lines);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void NormalizationTest_IsNormalizedAgreesWithTheInvariants()
    {
        foreach ((int lineNumber, string[] c, _) in ReadNormalizationTest())
        {
            // The outputs are normalized in their form (the fixed points of the algorithm).
            Assert.IsTrue(Normalizer.IsNormalized(c[1], UnicodeNormalizationForm.Nfc), $"line {lineNumber}: c2 is NFC");
            Assert.IsTrue(Normalizer.IsNormalized(c[2], UnicodeNormalizationForm.Nfd), $"line {lineNumber}: c3 is NFD");
            Assert.IsTrue(Normalizer.IsNormalized(c[3], UnicodeNormalizationForm.Nfkc), $"line {lineNumber}: c4 is NFKC");
            Assert.IsTrue(Normalizer.IsNormalized(c[4], UnicodeNormalizationForm.Nfkd), $"line {lineNumber}: c5 is NFKD");
            Assert.AreEqual(c[0] == c[2], Normalizer.IsNormalized(c[0], UnicodeNormalizationForm.Nfd), $"line {lineNumber}: c1 is NFD");
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void NormalizationTest_Part1_CodePointsNotListedAreUnchangedByEveryForm()
    {
        HashSet<int> listed = [];
        int part1 = 0;
        foreach ((_, string[] c, int part) in ReadNormalizationTest())
        {
            if (part == 1)
            {
                part1++;
                listed.Add(char.ConvertToUtf32(c[0], 0));
            }
        }

        Assert.AreEqual(Part1Lines, part1);
        Assert.HasCount(Part1Lines, listed);

        List<string> failures = [];
        int unlisted = 0;
        for (int codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (listed.Contains(codePoint))
            {
                continue;
            }

            unlisted++;
            string text = codePoint is >= 0xD800 and <= 0xDFFF ? ((char)codePoint).ToString() : char.ConvertFromUtf32(codePoint);
            foreach (UnicodeNormalizationForm form in Enum.GetValues<UnicodeNormalizationForm>())
            {
                if (Normalizer.Normalize(text, form) != text)
                {
                    failures.Add($"U+{codePoint:X4} changes in {form}");
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(20)));
        Assert.AreEqual(0x110000 - Part1Lines, unlisted);
    }

    [TestMethod]
    public void Normalize_AlreadyNormalizedText_ReturnsTheSameInstance()
    {
        string ascii = new('a', 100);
        string latin = "caf\U000000E9 na\U000000EFve";
        foreach (UnicodeNormalizationForm form in Enum.GetValues<UnicodeNormalizationForm>())
        {
            Assert.AreSame(ascii, Normalizer.Normalize(ascii, form));
        }

        Assert.AreSame(latin, Normalizer.Normalize(latin, UnicodeNormalizationForm.Nfc));
        Assert.AreNotSame(latin, Normalizer.Normalize(latin, UnicodeNormalizationForm.Nfd));
        Assert.AreSame(string.Empty, Normalizer.Normalize(string.Empty, UnicodeNormalizationForm.Nfc));
        string hangul = "\U0000D55C\U0000AE00";
        Assert.AreSame(hangul, Normalizer.Normalize(hangul, UnicodeNormalizationForm.Nfc));
    }

    [TestMethod]
    public void Normalize_CommonCases_FollowTheStandard()
    {
        Assert.AreEqual("\U000000E9", Normalizer.Normalize("e\U00000301", UnicodeNormalizationForm.Nfc));
        Assert.AreEqual("e\U00000301", Normalizer.Normalize("\U000000E9", UnicodeNormalizationForm.Nfd));
        Assert.AreEqual("\U00001E69", Normalizer.Normalize("s\U00000323\U00000307", UnicodeNormalizationForm.Nfc), "marks are ordered, then composed");
        Assert.AreEqual("\U00001E69", Normalizer.Normalize("s\U00000307\U00000323", UnicodeNormalizationForm.Nfc));
        Assert.AreEqual("s\U00000323\U00000307", Normalizer.Normalize("\U00001E69", UnicodeNormalizationForm.Nfd));
        Assert.AreEqual("\U000003A9", Normalizer.Normalize("\U00002126", UnicodeNormalizationForm.Nfc), "singleton");
        Assert.AreEqual("fi", Normalizer.Normalize("\U0000FB01", UnicodeNormalizationForm.Nfkc));
        Assert.AreEqual("\U0000FB01", Normalizer.Normalize("\U0000FB01", UnicodeNormalizationForm.Nfc));
        Assert.AreEqual("1/4", Normalizer.Normalize("\U000000BC", UnicodeNormalizationForm.Nfkd).Replace('\U00002044', '/'));
        Assert.AreEqual(" ", Normalizer.Normalize("\U000000A0", UnicodeNormalizationForm.Nfkc));
        Assert.AreEqual("\U00000915\U0000093C", Normalizer.Normalize("\U00000958", UnicodeNormalizationForm.Nfc), "U+0958 is excluded from composition");
        Assert.AreEqual("\U0001D157\U0001D165", Normalizer.Normalize("\U0001D15E", UnicodeNormalizationForm.Nfc), "musical symbol half note decomposes and is excluded from composition");
    }

    [TestMethod]
    public void Normalize_Hangul_UsesTheAlgorithm()
    {
        Assert.AreEqual("\U00001112\U00001161\U000011AB", Normalizer.Normalize("\U0000D55C", UnicodeNormalizationForm.Nfd));
        Assert.AreEqual("\U0000D55C", Normalizer.Normalize("\U00001112\U00001161\U000011AB", UnicodeNormalizationForm.Nfc));
        Assert.AreEqual("\U0000AC00", Normalizer.Normalize("\U00001100\U00001161", UnicodeNormalizationForm.Nfc), "LV syllable");
        Assert.AreEqual("\U0000AC01", Normalizer.Normalize("\U0000AC00\U000011A8", UnicodeNormalizationForm.Nfc), "LV syllable and a trailing consonant");
        Assert.AreEqual("\U0000AC01\U000011A8", Normalizer.Normalize("\U0000AC01\U000011A8", UnicodeNormalizationForm.Nfc), "LVT and a trailing consonant do not combine");
        Assert.AreEqual("\U00001100\U000011A8", Normalizer.Normalize("\U00001100\U000011A8", UnicodeNormalizationForm.Nfc), "L and T do not combine");
        Assert.AreEqual("\U0000D7A3", Normalizer.Normalize("\U00001112\U00001175\U000011C2", UnicodeNormalizationForm.Nfc), "the last syllable");
        for (int syllable = 0xAC00; syllable <= 0xD7A3; syllable++)
        {
            string text = ((char)syllable).ToString();
            string decomposed = Normalizer.Normalize(text, UnicodeNormalizationForm.Nfd);
            Assert.AreEqual(text, Normalizer.Normalize(decomposed, UnicodeNormalizationForm.Nfc), $"U+{syllable:X4}");
            Assert.AreEqual(decomposed, Normalizer.Normalize(text, UnicodeNormalizationForm.Nfkd), $"U+{syllable:X4}");
        }
    }

    [TestMethod]
    public void Normalize_UnpairedSurrogates_AreKeptUnchanged()
    {
        const string Text = "a\uD800e\U00000301\uDC00\uDBFF";
        Assert.AreEqual("a\uD800\U000000E9\uDC00\uDBFF", Normalizer.Normalize(Text, UnicodeNormalizationForm.Nfc));
        Assert.AreEqual("a\uD800e\U00000301\uDC00\uDBFF", Normalizer.Normalize(Text, UnicodeNormalizationForm.Nfd));
        Assert.IsTrue(Normalizer.IsNormalized("\uD800", UnicodeNormalizationForm.Nfc));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Default)]
    public void Normalize_LongRunOfCombiningMarks_IsSortedStablyInLinearTime()
    {
        // 200,000 marks of two combining classes: U+0301 (230) and U+0316 (220), alternating.
        const int Pairs = 100_000;
        StringBuilder builder = new("a");
        for (int i = 0; i < Pairs; i++)
        {
            builder.Append('\U00000301').Append('\U00000316');
        }

        string result = Normalizer.Normalize(builder.ToString(), UnicodeNormalizationForm.Nfd);

        Assert.AreEqual(1 + (2 * Pairs), result.Length);
        Assert.AreEqual('a', result[0]);
        Assert.AreEqual(string.Concat(Enumerable.Repeat("\U00000316", Pairs)), result.Substring(1, Pairs));
        Assert.AreEqual(string.Concat(Enumerable.Repeat("\U00000301", Pairs)), result[(1 + Pairs)..]);

        // The shorter runs use the insertion sort; equal classes keep their order (stable).
        Assert.AreEqual("a\U00000320\U00000316\U00000302\U00000301", Normalizer.Normalize("a\U00000302\U00000301\U00000320\U00000316", UnicodeNormalizationForm.Nfd));
        Assert.AreEqual("a\U00000301\U00000302", Normalizer.Normalize("a\U00000301\U00000302", UnicodeNormalizationForm.Nfd));
        Assert.AreEqual("a\U00000302\U00000301", Normalizer.Normalize("a\U00000302\U00000301", UnicodeNormalizationForm.Nfd));
    }

    [TestMethod]
    public void Normalize_MaximalExpansion_StaysLinear()
    {
        // U+FDFA decomposes to 18 characters under NFKD.
        string text = string.Concat(Enumerable.Repeat("\U0000FDFA", 1000));
        string result = Normalizer.Normalize(text, UnicodeNormalizationForm.Nfkd);
        Assert.AreEqual(18_000, result.Length);
        Assert.AreEqual(text, Normalizer.Normalize(text, UnicodeNormalizationForm.Nfc));
    }

    [TestMethod]
    public void TryNormalize_WritesTheResultOrReportsThatItDoesNotFit()
    {
        Span<char> buffer = stackalloc char[8];

        Assert.IsTrue(Normalizer.TryNormalize("e\U00000301x", UnicodeNormalizationForm.Nfc, buffer, out int written));
        Assert.AreEqual("\U000000E9x", new string(buffer[..written]));

        Assert.IsTrue(Normalizer.TryNormalize("\U000000E9x", UnicodeNormalizationForm.Nfd, buffer, out written));
        Assert.AreEqual("e\U00000301x", new string(buffer[..written]));

        Assert.IsFalse(Normalizer.TryNormalize("\U000000E9\U000000E9\U000000E9\U000000E9\U000000E9", UnicodeNormalizationForm.Nfd, buffer, out written), "10 characters do not fit 8");
        Assert.AreEqual(0, written);

        Assert.IsTrue(Normalizer.TryNormalize("abc", UnicodeNormalizationForm.Nfc, buffer, out written));
        Assert.AreEqual("abc", new string(buffer[..written]));
        Assert.IsFalse(Normalizer.TryNormalize(new string('a', 9), UnicodeNormalizationForm.Nfc, buffer, out written));
        Assert.IsTrue(Normalizer.TryNormalize(string.Empty, UnicodeNormalizationForm.Nfd, [], out written));
        Assert.AreEqual(0, written);
    }

    [TestMethod]
    public void IsNormalized_ClassifiesText()
    {
        Assert.IsTrue(Normalizer.IsNormalized("abc", UnicodeNormalizationForm.Nfd));
        Assert.IsTrue(Normalizer.IsNormalized("\U000000E9", UnicodeNormalizationForm.Nfc));
        Assert.IsFalse(Normalizer.IsNormalized("\U000000E9", UnicodeNormalizationForm.Nfd));
        Assert.IsFalse(Normalizer.IsNormalized("e\U00000301", UnicodeNormalizationForm.Nfc));
        Assert.IsTrue(Normalizer.IsNormalized("e\U00000301", UnicodeNormalizationForm.Nfd));
        Assert.IsTrue(Normalizer.IsNormalized("\U0000FB01", UnicodeNormalizationForm.Nfc));
        Assert.IsFalse(Normalizer.IsNormalized("\U0000FB01", UnicodeNormalizationForm.Nfkc));
        Assert.IsFalse(Normalizer.IsNormalized("\U000000A0", UnicodeNormalizationForm.Nfkd));
        Assert.IsTrue(Normalizer.IsNormalized(default, UnicodeNormalizationForm.Nfkd));
    }

    [TestMethod]
    public void Arguments_AreValidated()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Normalizer.Normalize(null!, UnicodeNormalizationForm.Nfc));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Normalizer.Normalize("a", (UnicodeNormalizationForm)4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Normalizer.IsNormalized("a", (UnicodeNormalizationForm)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Normalizer.TryNormalize("a", (UnicodeNormalizationForm)7, new char[4], out _));
    }

    [TestMethod]
    public void TryCompose_ComposesPrimaryCompositesOnly()
    {
        Assert.IsTrue(Normalizer.TryCompose('e', 0x0301, out int composite));
        Assert.AreEqual(0x00E9, composite);
        Assert.IsTrue(Normalizer.TryCompose(0x1100, 0x1161, out composite));
        Assert.AreEqual(0xAC00, composite);
        Assert.IsTrue(Normalizer.TryCompose(0xAC00, 0x11A8, out composite));
        Assert.AreEqual(0xAC01, composite);
        Assert.IsFalse(Normalizer.TryCompose(0xAC01, 0x11A8, out _));
        Assert.IsFalse(Normalizer.TryCompose('e', 'e', out _));
        Assert.IsFalse(Normalizer.TryCompose(0x0915, 0x093C, out _), "U+0958 is a composition exclusion");
        Assert.IsFalse(Normalizer.TryCompose(0x0301, 0x0301, out _));
        Assert.IsFalse(Normalizer.TryCompose(0x1D157, 0x1D165, out _), "U+1D15E is a composition exclusion");
    }

    [TestMethod]
    public void AppendDecomposition_ExpandsFullyAndHonoursTheCompatibilityFlag()
    {
        List<int> output = [];

        Normalizer.AppendDecomposition(0x1E69, compatibility: false, output);
        AssertCodePoints(output, ['s', 0x0323, 0x0307]);

        output.Clear();
        Normalizer.AppendDecomposition(0xFB01, compatibility: false, output);
        AssertCodePoints(output, [0xFB01]);

        output.Clear();
        Normalizer.AppendDecomposition(0xFB01, compatibility: true, output);
        AssertCodePoints(output, ['f', 'i']);

        output.Clear();
        Normalizer.AppendDecomposition(0xD55C, compatibility: false, output);
        AssertCodePoints(output, [0x1112, 0x1161, 0x11AB]);

        output.Clear();
        Normalizer.AppendDecomposition('x', compatibility: true, output);
        AssertCodePoints(output, ['x']);
    }

    private static void AssertCodePoints(List<int> actual, ReadOnlySpan<int> expected)
    {
        Assert.IsTrue(actual.ToArray().AsSpan().SequenceEqual(expected), string.Join(" ", actual.Select(c => c.ToString("X4", CultureInfo.InvariantCulture))));
    }

    private static void Check(List<string> failures, int lineNumber, string form, string expected, params string[] inputs)
    {
        foreach (string input in inputs)
        {
            string actual = Normalize(input, form);
            if (actual != expected)
            {
                failures.Add($"line {lineNumber}: {form}({Hex(input)}) = {Hex(actual)}, expected {Hex(expected)}");
            }
        }
    }

    private static string Normalize(string text, string form)
    {
        return Normalizer.Normalize(text, form switch
        {
            "NFC" => UnicodeNormalizationForm.Nfc,
            "NFD" => UnicodeNormalizationForm.Nfd,
            "NFKC" => UnicodeNormalizationForm.Nfkc,
            _ => UnicodeNormalizationForm.Nfkd,
        });
    }

    private static string Hex(string text)
    {
        StringBuilder builder = new();
        for (int i = 0; i < text.Length; i++)
        {
            int codePoint = char.IsSurrogatePair(text, i) ? char.ConvertToUtf32(text, i++) : text[i];
            builder.Append(builder.Length == 0 ? string.Empty : " ").Append(codePoint.ToString("X4", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    /// <summary>Reads the lines of NormalizationTest.txt: the line number, the five fields and the part.</summary>
    private static IEnumerable<(int LineNumber, string[] Fields, int Part)> ReadNormalizationTest()
    {
        int part = 0;
        int lineNumber = 0;
        foreach (string line in File.ReadLines(UcdFile("NormalizationTest.txt")))
        {
            lineNumber++;
            if (line.StartsWith("@Part", StringComparison.Ordinal))
            {
                part = line[5] - '0';
                continue;
            }

            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split(';');
            string[] columns = new string[5];
            for (int i = 0; i < 5; i++)
            {
                columns[i] = string.Concat(fields[i].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(
                    t => char.ConvertFromUtf32(int.Parse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))));
            }

            yield return (lineNumber, columns, part);
        }
    }

    private static string UcdFile(string name)
    {
        return Path.Combine(RepositoryRoot(), "eng", "unicode", UcdDirectory, name);
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }
}
