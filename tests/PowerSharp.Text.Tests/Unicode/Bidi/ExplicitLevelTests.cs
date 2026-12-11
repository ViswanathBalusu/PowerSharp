// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;
using PowerSharp.UnicodeGen;

namespace PowerSharp.Text.Tests.Unicode.Bidi;

/// <summary>
/// The paragraph level (P2, P3) and the explicit levels and isolating run sequences (BD9, X1 to X10) of UAX #9 (T12.03.01):
/// base-direction modes, embeddings, overrides, nested isolates, the depth limit of 125 with its overflow counters, run-level
/// right-to-left flags as RLE embeddings, and the parts of BidiTest.txt and BidiCharacterTest.txt that the explicit rules decide.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-102")]
public sealed class ExplicitLevelTests
{
    private const string Rle = "\u202B";
    private const string Pdf = "\u202C";
    private const string Rli = "\u2067";
    private const string Lri = "\u2066";
    private const string Pdi = "\u2069";
    private const string Alef = "\u05D0";

    // Base-direction modes (FR-LYT-103).
    [TestMethod]
    [Requirement("FR-LYT-103")]
    [DataRow("abc", BidiDirection.LeftToRight, 0)]
    [DataRow(Alef, BidiDirection.LeftToRight, 0)]
    [DataRow("abc", BidiDirection.RightToLeft, 1)]
    [DataRow("", BidiDirection.RightToLeft, 1)]
    [DataRow("", BidiDirection.Auto, 0)]
    [DataRow("abc", BidiDirection.Auto, 0)]
    [DataRow(Alef + "bc", BidiDirection.Auto, 1)]
    [DataRow("12 \u0627", BidiDirection.Auto, 1)]
    [DataRow("123 !?", BidiDirection.Auto, 0)]
    [DataRow(Rli + Alef + Pdi + "a", BidiDirection.Auto, 0)]
    [DataRow(Lri + "abc" + Pdi + Alef, BidiDirection.Auto, 1)]
    [DataRow(Rli + Rli + Pdi + "a" + Pdi + Alef, BidiDirection.Auto, 1)]
    [DataRow(Rli + Alef, BidiDirection.Auto, 0)]
    [DataRow(Pdi + Alef, BidiDirection.Auto, 1)]
    [DataRow(Rle + "a" + Pdf, BidiDirection.Auto, 0)]
    [DataRow("\u202E" + "a", BidiDirection.Auto, 0)]
    [DataRow("\u2029" + Alef, BidiDirection.Auto, 0)]
    [DataRow("\uD802\uDC00", BidiDirection.Auto, 1)]
    public void Create_BaseDirection_GivesTheParagraphLevel(string text, BidiDirection direction, int expected)
    {
        Assert.AreEqual(expected, BidiParagraph.Create(text, direction).ParagraphLevel);
    }

    [TestMethod]
    public void Create_UndefinedDirection_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BidiParagraph.Create("a", (BidiDirection)3));
    }

    [TestMethod]
    [DataRow("a" + Rle + "b" + Pdf + "c", BidiDirection.LeftToRight, new byte[] { 0, 0, 2, 2, 0 })]
    [DataRow("a\u202Ab" + Pdf + "c", BidiDirection.RightToLeft, new byte[] { 2, 2, 2, 2, 2 })]
    [DataRow("a" + Rle + Rle + "b" + Pdf + "c" + Pdf + "d", BidiDirection.LeftToRight, new byte[] { 0, 0, 0, 4, 4, 2, 2, 0 })]
    [DataRow("a" + Rli + "b" + Lri + "c" + Pdi + "d" + Pdi + "e", BidiDirection.LeftToRight, new byte[] { 0, 0, 2, 2, 2, 2, 2, 0, 0 })]
    [DataRow("a" + Rli + "\uD83D\uDE00" + Pdi, BidiDirection.LeftToRight, new byte[] { 0, 0, 1, 1, 0 })]
    [DataRow(Rle + "a\u2029b", BidiDirection.LeftToRight, new byte[] { 0, 2, 0, 0 })]
    public void Create_ExplicitFormattingCharacters_GiveTheResolvedLevels(string text, BidiDirection direction, byte[] expected)
    {
        CollectionAssert.AreEqual(expected, BidiParagraph.Create(text, direction).Levels.ToArray());
    }

    [TestMethod]
    public void Create_UnpairedSurrogate_IsTreatedAsReplacementCharacter()
    {
        // Built at run time: attribute data cannot hold an unpaired surrogate.
        string high = new((char)0xD800, 1);
        string low = new((char)0xDC00, 1);

        var auto = BidiParagraph.Create(high + "!" + low + Alef, BidiDirection.Auto);
        var rightToLeft = BidiParagraph.Create("a" + high + "b" + low + Alef, BidiDirection.RightToLeft);

        Assert.AreEqual(1, auto.ParagraphLevel);
        CollectionAssert.AreEqual(new byte[] { 2, 2, 2, 1, 1 }, rightToLeft.Levels.ToArray());
    }

    // Rules X1 to X8 on classes, in the notation of BidiTest.txt.
    [TestMethod]
    [DataRow("RLE L PDF L", 0, "0 1 0 0")]
    [DataRow("LRE R PDF R", 1, "1 2 1 1")]
    [DataRow("RLE BN L PDF", 0, "0 1 1 0")]
    [DataRow("PDI L PDF L", 1, "1 1 1 1")]
    [DataRow("RLI PDF L PDI L", 0, "0 1 1 0 0")]
    [DataRow("RLI LRE L PDI L", 0, "0 1 2 0 0")]
    [DataRow("RLE L B L", 0, "0 1 0 0")]
    [DataRow("RLI L B PDI L", 0, "0 1 0 0 0")]
    [DataRow("LRI R PDI", 1, "1 2 1")]
    [DataRow("RLI L PDI", 1, "1 3 1")]
    public void ResolveLevels_EmbeddingsAndIsolates_GiveTheExplicitLevels(string classes, int paragraphLevel, string expected)
    {
        Assert.AreEqual(expected, FormatLevels(Resolve(classes, (byte)paragraphLevel).Levels));
    }

    [TestMethod]
    [DataRow("RLO L EN ON PDF L", 0, "RLO R R R PDF L")]
    [DataRow("LRO R AL AN PDF R", 0, "LRO L L L PDF R")]
    [DataRow("RLO L RLI L PDI L PDF", 0, "RLO R R L R R PDF")]
    [DataRow("LRO FSI R PDI BN", 1, "LRO L R L BN")]
    [DataRow("RLO RLE L PDF L PDF L", 0, "RLO RLE L PDF R PDF L")]
    public void ResolveLevels_Overrides_ResetTheTypes(string classes, int paragraphLevel, string expected)
    {
        Assert.AreEqual(expected, FormatClasses(Resolve(classes, (byte)paragraphLevel).Types));
    }

    [TestMethod]
    public void ResolveLevels_OverrideAroundAnIsolate_SkipsItsContent()
    {
        Explicit result = Resolve("RLO L RLI L PDI L PDF", 0);

        Assert.AreEqual("0 1 1 3 1 1 0", FormatLevels(result.Levels));
    }

    [TestMethod]
    [DataRow("FSI R L PDI L", 0, "0 1 1 0 0")]
    [DataRow("FSI L R PDI L", 0, "0 2 2 0 0")]
    [DataRow("FSI L R PDI L", 1, "1 2 2 1 1")]
    [DataRow("FSI ON EN PDI", 1, "1 2 2 1")]
    [DataRow("FSI RLI R PDI L PDI", 0, "0 2 3 2 2 0")]
    [DataRow("FSI ON R", 0, "0 1 1")]
    [DataRow("FSI ON B R", 0, "0 2 0 0")]
    [DataRow("FSI RLE L PDF R PDI", 0, "0 2 3 2 2 0")]
    public void ResolveLevels_FirstStrongIsolate_TakesTheDirectionOfItsContent(string classes, int paragraphLevel, string expected)
    {
        Assert.AreEqual(expected, FormatLevels(Resolve(classes, (byte)paragraphLevel).Levels));
    }

    [TestMethod]
    public void MatchIsolates_NestedIsolates_MatchInnermostFirst()
    {
        UcdBidiClass[] classes = Parse("L RLI L LRI L PDI L PDI L PDI FSI L");
        int[] matches = new int[classes.Length];

        ExplicitLevels.MatchIsolates(classes, matches);

        CollectionAssert.AreEqual(new[] { -1, 7, -1, 5, -1, 3, -1, 1, -1, -1, -1, -1 }, matches);
    }

    [TestMethod]
    public void MatchIsolates_ParagraphSeparator_EndsOpenIsolates()
    {
        UcdBidiClass[] classes = Parse("RLI LRI B PDI RLI PDI");
        int[] matches = new int[classes.Length];

        ExplicitLevels.MatchIsolates(classes, matches);

        CollectionAssert.AreEqual(new[] { -1, -1, -1, -1, 5, 4 }, matches);
    }

    [TestMethod]
    public void ResolveLevels_NestedIsolates_ReturnToTheOuterLevels()
    {
        Explicit result = Resolve("L RLI L LRI L RLI R PDI L PDI L PDI L", 0);

        Assert.AreEqual("0 0 1 1 2 2 3 2 2 1 1 0 0", FormatLevels(result.Levels));
        Assert.IsFalse(result.Overflow);
    }

    // The depth limit of 125 and the overflow counters (BD2, X1 to X7).
    [TestMethod]
    public void ResolveLevels_DepthOf125_IsReachedWithoutOverflow()
    {
        Explicit result = Resolve(Alternating(125) + " L", 0);

        Assert.AreEqual(125, result.Levels[^1]);
        Assert.IsFalse(result.Overflow);
    }

    [TestMethod]
    public void ResolveLevels_EmbeddingsAbove125_AreCountedAndPoppedFirst()
    {
        Explicit result = Resolve(Alternating(125) + " LRE RLE LRO L PDF PDF PDF L PDF L", 0);

        Assert.AreEqual("125 125 125 125 125 125 125 125 124 124", FormatLevels(result.Levels.AsSpan()[^10..]));
        Assert.IsTrue(result.Overflow);
    }

    [TestMethod]
    public void ResolveLevels_RightToLeftEmbeddingsOnly_StopAtTheLastOddLevel()
    {
        // RLE from level 0 gives 1, 3, 5 ... 125 after 63 pushes; the 64th would need 127.
        Explicit result = Resolve(Repeat("RLE", 64) + " L PDF L PDF L", 0);

        Assert.AreEqual("125 125 125 123 123", FormatLevels(result.Levels.AsSpan()[^5..]));
        Assert.IsTrue(result.Overflow);
    }

    [TestMethod]
    public void ResolveLevels_IsolateAbove125_IgnoresEmbeddingsAndPdfsUntilItsPdi()
    {
        // The overflow RLI does not push; inside it the RLE is not counted and the PDF does nothing; its PDI ends the
        // overflow isolate, so the last PDF pops a real entry.
        Explicit result = Resolve(Alternating(125) + " RLI RLE L PDF PDI PDF L", 0);

        Assert.AreEqual("125 125 125 125 125 124 124", FormatLevels(result.Levels.AsSpan()[^7..]));
        Assert.IsTrue(result.Overflow);
    }

    [TestMethod]
    public void ResolveLevels_PdiOfAValidIsolate_ResetsTheEmbeddingOverflow()
    {
        // RLE (1) RLI (3), then embeddings up to 125 and five more that overflow. The PDI pops back to the RLE's entry and
        // clears the overflow count, so the PDF after it pops the RLE.
        Explicit result = Resolve("RLE RLI " + Alternating(122, startWithLeftToRight: true) + " LRE RLE LRE RLE LRE L PDI L PDF L", 0);

        Assert.AreEqual("125 1 1 0 0", FormatLevels(result.Levels.AsSpan()[^5..]));
        Assert.IsTrue(result.Overflow);
    }

    [TestMethod]
    public void Create_DeepNesting_DoesNotRecurseOrFail()
    {
        string text = new string('\u2067', 10_000) + Alef + new string('\u2069', 10_000) + "a";

        var paragraph = BidiParagraph.Create(text, BidiDirection.LeftToRight);

        Assert.AreEqual(125, paragraph.Levels[10_000]);
        Assert.AreEqual(0, paragraph.Levels[^2]);
        Assert.AreEqual(0, paragraph.Levels[^1]);
        Assert.IsTrue(paragraph.EmbeddingOverflow);
    }

    // Rule X10: level runs, isolating run sequences, sos and eos.
    [TestMethod]
    public void GetIsolatingRunSequences_NestedIsolates_JoinTheRunsTheyConnect()
    {
        Sequences result = GetSequences("L RLI L LRI L PDI L PDI L", 0);

        Assert.AreEqual("0[0 1 7 8]L-L 1[2 3 5 6]R-R 2[4]L-L", result.ToString());
    }

    [TestMethod]
    [DataRow("R RLE L PDF R", 0, "0[0]L-R 1[2]R-R 0[4]R-L")]
    [DataRow("L RLI R", 0, "0[0 1]L-L 1[2]R-R")]
    [DataRow("L", 1, "1[0]R-R")]
    [DataRow("RLI BN PDI", 0, "0[0 2]L-L")]
    [DataRow("RLE PDF", 0, "")]
    [DataRow("L LRE R PDF RLE L PDF", 1, "1[0]R-L 2[2]L-R 3[5]R-R")]
    [DataRow("RLI L PDI LRI R PDI", 1, "1[0 2 3 5]R-R 3[1]R-R 2[4]L-L")]
    [DataRow("L PDI R", 0, "0[0 1 2]L-L")]
    public void GetIsolatingRunSequences_GivesTheSequencesAndTheirSosAndEos(string classes, int paragraphLevel, string expected)
    {
        Assert.AreEqual(expected, GetSequences(classes, (byte)paragraphLevel).ToString());
    }

    // Run-level right-to-left flags enter as RLE embeddings (FR-LYT-105).
    [TestMethod]
    [Requirement("FR-LYT-105")]
    [DataRow(BidiDirection.LeftToRight)]
    [DataRow(BidiDirection.RightToLeft)]
    [DataRow(BidiDirection.Auto)]
    public void Create_RightToLeftRun_IsAnRleEmbedding(BidiDirection direction)
    {
        var flagged = BidiParagraph.Create("abc def" + Rli + "g" + Pdi, direction, [new BidiEmbeddingRun(4, 3), new BidiEmbeddingRun(7, 2)]);
        var enclosed = BidiParagraph.Create("abc " + Rle + "def" + Pdf + Rle + Rli + "g" + Pdf + Pdi, direction);
        byte[] expected = enclosed.Levels.ToArray();

        CollectionAssert.AreEqual(new[] { expected[0], expected[1], expected[2], expected[3], expected[5], expected[6], expected[7], expected[10], expected[11], expected[13] }, flagged.Levels.ToArray());
        Assert.AreEqual(enclosed.ParagraphLevel, flagged.ParagraphLevel);
    }

    [TestMethod]
    [Requirement("FR-LYT-105")]
    public void Create_AdjacentRightToLeftRuns_AreSeparateEmbeddings()
    {
        var paragraph = BidiParagraph.Create("ab" + Rle + "c", BidiDirection.LeftToRight, [new BidiEmbeddingRun(0, 2), new BidiEmbeddingRun(2, 2)]);

        // The second run's own RLE nests in its virtual embedding: c is at explicit level 3 (resolved 4), and the virtual PDF of the
        // second run pops it. The removed RLE takes the level of the b before it.
        CollectionAssert.AreEqual(new byte[] { 2, 2, 2, 4 }, paragraph.Levels.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-105")]
    public void Create_RightToLeftRunBoundaryInsideASurrogatePair_MovesToTheEndOfThePair()
    {
        var paragraph = BidiParagraph.Create("\uD802\uDC00a", BidiDirection.LeftToRight, [new BidiEmbeddingRun(1, 2)]);

        CollectionAssert.AreEqual(new byte[] { 1, 1, 2 }, paragraph.Levels.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-105")]
    [DataRow(-1, 1)]
    [DataRow(0, -1)]
    [DataRow(2, 2)]
    [DataRow(4, 0)]
    public void Create_RightToLeftRunOutsideTheText_Throws(int start, int length)
    {
        Assert.ThrowsExactly<ArgumentException>(() => BidiParagraph.Create("abc", BidiDirection.LeftToRight, [new BidiEmbeddingRun(start, length)]));
    }

    [TestMethod]
    [Requirement("FR-LYT-105")]
    public void Create_OverlappingRightToLeftRuns_Throw()
    {
        Assert.ThrowsExactly<ArgumentException>(() => BidiParagraph.Create("abcd", BidiDirection.LeftToRight, [new BidiEmbeddingRun(0, 2), new BidiEmbeddingRun(1, 2)]));
    }

    // The parts of the conformance files that the explicit rules decide. The resolved levels are checked in ResolutionTests.
    [TestMethod]
    [Requirement("FR-LYT-104")]
    public void BidiCharacterTest_ParagraphLevels_MatchEveryLine()
    {
        int lines = 0;
        List<string> failures = [];
        foreach (string line in File.ReadLines(Path.Combine(UcdDirectory(), "BidiCharacterTest.txt"), Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split(';');
            int[] codePoints = ParseCodePoints(fields[0]);
            string text = ToText(codePoints, out _);
            var direction = (BidiDirection)int.Parse(fields[1], CultureInfo.InvariantCulture);
            var paragraph = BidiParagraph.Create(text, direction);
            lines++;

            if (paragraph.ParagraphLevel != int.Parse(fields[2], CultureInfo.InvariantCulture))
            {
                failures.Add($"{line}: paragraph level {paragraph.ParagraphLevel}");
                continue;
            }

            string[] resolved = fields[3].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            UcdBidiClass[] classes = Array.ConvertAll(codePoints, UnicodeData.GetBidiClass);
            int[] matches = new int[classes.Length];
            var types = new UcdBidiClass[classes.Length];
            byte[] explicitLevels = new byte[classes.Length];
            ExplicitLevels.MatchIsolates(classes, matches);
            ExplicitLevels.ResolveLevels(classes, matches, paragraph.ParagraphLevel, types, explicitLevels);
            string? failure = CheckResolvedLevels(classes, explicitLevels, paragraph.ParagraphLevel, resolved);
            if (failure is not null)
            {
                failures.Add($"{line}: {failure}");
            }
        }

        Assert.IsGreaterThan(90_000, lines);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-LYT-104")]
    public void BidiTest_ExplicitLevels_BoundTheResolvedLevels()
    {
        int cases = 0;
        string[] resolved = [];
        List<string> failures = [];
        foreach (string line in File.ReadLines(Path.Combine(UcdDirectory(), "BidiTest.txt"), Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line.StartsWith("@Levels:", StringComparison.Ordinal))
            {
                resolved = line["@Levels:".Length..].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                continue;
            }

            if (line[0] == '@')
            {
                continue;
            }

            string[] fields = line.Split(';');
            UcdBidiClass[] classes = Parse(fields[0]);
            int bits = int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var types = new UcdBidiClass[classes.Length];
            byte[] levels = new byte[classes.Length];
            int[] matches = new int[classes.Length];
            ExplicitLevels.MatchIsolates(classes, matches);
            for (int bit = 0; bit < 3; bit++)
            {
                if ((bits & (1 << bit)) == 0)
                {
                    continue;
                }

                byte paragraphLevel = bit switch
                {
                    0 => ExplicitLevels.GetFirstStrongLevel(classes, matches, 0, classes.Length),
                    1 => 0,
                    _ => 1,
                };
                ExplicitLevels.ResolveLevels(classes, matches, paragraphLevel, types, levels);
                cases++;
                string? failure = CheckResolvedLevels(classes, levels, paragraphLevel, resolved);
                if (failure is not null && failures.Count < 10)
                {
                    failures.Add($"{line} (paragraph bit {1 << bit}): {failure}");
                }
            }
        }

        Assert.IsGreaterThan(700_000, cases);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    /// <summary>
    /// Checks what the explicit levels decide of the resolved levels of a conformance line: the characters that X9 removes are
    /// exactly those without a level; a paragraph separator is at the paragraph level; rules I1 and I2 raise a level by at most 2;
    /// and only rule L1 lowers one, for separators, white space and isolate formatting characters.
    /// </summary>
    private static string? CheckResolvedLevels(UcdBidiClass[] classes, byte[] explicitLevels, int paragraphLevel, string[] resolved)
    {
        if (resolved.Length != classes.Length)
        {
            return $"{resolved.Length} levels for {classes.Length} characters";
        }

        for (int i = 0; i < classes.Length; i++)
        {
            UcdBidiClass bidiClass = classes[i];
            if (ExplicitLevels.IsRemovedByX9(bidiClass) != (resolved[i] == "x"))
            {
                return $"removal of character {i}";
            }

            if (resolved[i] == "x")
            {
                continue;
            }

            int level = int.Parse(resolved[i], CultureInfo.InvariantCulture);
            int explicitLevel = explicitLevels[i];
            bool lowerableByL1 = bidiClass is UcdBidiClass.SegmentSeparator or UcdBidiClass.WhiteSpace or UcdBidiClass.ParagraphSeparator
                || ExplicitLevels.IsIsolateInitiator(bidiClass) || bidiClass == UcdBidiClass.PopDirectionalIsolate;
            if (level > explicitLevel + 2 || (!lowerableByL1 && level < explicitLevel)
                || (bidiClass == UcdBidiClass.ParagraphSeparator && explicitLevel != paragraphLevel))
            {
                return $"character {i} has explicit level {explicitLevel} and resolved level {level}";
            }
        }

        return null;
    }

    private static Explicit Resolve(string classes, byte paragraphLevel)
    {
        UcdBidiClass[] parsed = Parse(classes);
        int[] matches = new int[parsed.Length];
        var types = new UcdBidiClass[parsed.Length];
        byte[] levels = new byte[parsed.Length];
        ExplicitLevels.MatchIsolates(parsed, matches);
        bool overflow = ExplicitLevels.ResolveLevels(parsed, matches, paragraphLevel, types, levels);
        return new Explicit(types, levels, overflow);
    }

    private static Sequences GetSequences(string classes, byte paragraphLevel)
    {
        UcdBidiClass[] parsed = Parse(classes);
        Explicit result = Resolve(classes, paragraphLevel);
        int[] matches = new int[parsed.Length];
        ExplicitLevels.MatchIsolates(parsed, matches);
        int[] indices = new int[parsed.Length];
        var sequences = new IsolatingRunSequence[parsed.Length];
        int count = ExplicitLevels.GetIsolatingRunSequences(parsed, matches, result.Levels, paragraphLevel, indices, sequences);
        return new Sequences(indices, sequences[..count]);
    }

    private static string Alternating(int count, bool startWithLeftToRight = false)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(((i & 1) == 0) != startWithLeftToRight ? "RLE " : "LRE ");
        }

        return builder.ToString().TrimEnd();
    }

    private static string Repeat(string token, int count)
    {
        return string.Join(' ', Enumerable.Repeat(token, count));
    }

    private static UcdBidiClass[] Parse(string classes)
    {
        string[] tokens = classes.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        return Array.ConvertAll(tokens, ParseClass);
    }

    private static UcdBidiClass ParseClass(string token)
    {
        return token switch
        {
            "L" => UcdBidiClass.LeftToRight,
            "R" => UcdBidiClass.RightToLeft,
            "AL" => UcdBidiClass.ArabicLetter,
            "EN" => UcdBidiClass.EuropeanNumber,
            "ES" => UcdBidiClass.EuropeanSeparator,
            "ET" => UcdBidiClass.EuropeanTerminator,
            "AN" => UcdBidiClass.ArabicNumber,
            "CS" => UcdBidiClass.CommonSeparator,
            "NSM" => UcdBidiClass.NonspacingMark,
            "BN" => UcdBidiClass.BoundaryNeutral,
            "B" => UcdBidiClass.ParagraphSeparator,
            "S" => UcdBidiClass.SegmentSeparator,
            "WS" => UcdBidiClass.WhiteSpace,
            "ON" => UcdBidiClass.OtherNeutral,
            "LRE" => UcdBidiClass.LeftToRightEmbedding,
            "LRO" => UcdBidiClass.LeftToRightOverride,
            "RLE" => UcdBidiClass.RightToLeftEmbedding,
            "RLO" => UcdBidiClass.RightToLeftOverride,
            "PDF" => UcdBidiClass.PopDirectionalFormat,
            "LRI" => UcdBidiClass.LeftToRightIsolate,
            "RLI" => UcdBidiClass.RightToLeftIsolate,
            "FSI" => UcdBidiClass.FirstStrongIsolate,
            "PDI" => UcdBidiClass.PopDirectionalIsolate,
            _ => throw new FormatException("Unknown bidi class " + token),
        };
    }

    private static string FormatClass(UcdBidiClass bidiClass)
    {
        return bidiClass switch
        {
            UcdBidiClass.LeftToRight => "L",
            UcdBidiClass.RightToLeft => "R",
            UcdBidiClass.LeftToRightEmbedding => "LRE",
            UcdBidiClass.LeftToRightOverride => "LRO",
            UcdBidiClass.RightToLeftEmbedding => "RLE",
            UcdBidiClass.RightToLeftOverride => "RLO",
            UcdBidiClass.PopDirectionalFormat => "PDF",
            UcdBidiClass.BoundaryNeutral => "BN",
            UcdBidiClass.FirstStrongIsolate => "FSI",
            UcdBidiClass.PopDirectionalIsolate => "PDI",
            _ => bidiClass.ToString(),
        };
    }

    private static string FormatClasses(UcdBidiClass[] classes)
    {
        return string.Join(' ', classes.Select(FormatClass));
    }

    private static string FormatLevels(ReadOnlySpan<byte> levels)
    {
        return string.Join(' ', levels.ToArray().Select(level => level.ToString(CultureInfo.InvariantCulture)));
    }

    private static int[] ParseCodePoints(string field)
    {
        string[] tokens = field.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Array.ConvertAll(tokens, token => int.Parse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    private static string ToText(int[] codePoints, out int[] offsets)
    {
        var builder = new StringBuilder();
        offsets = new int[codePoints.Length];
        for (int i = 0; i < codePoints.Length; i++)
        {
            offsets[i] = builder.Length;
            builder.Append(char.ConvertFromUtf32(codePoints[i]));
        }

        return builder.ToString();
    }

    private static string UcdDirectory()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
        string unicode = Path.Combine(root, "eng", "unicode");
        var manifest = UcdManifest.Parse(File.ReadAllText(Path.Combine(unicode, "versions.json"), Encoding.UTF8));
        return Path.Combine(unicode, manifest.Current);
    }

    private sealed record Explicit(UcdBidiClass[] Types, byte[] Levels, bool Overflow);

    private sealed record Sequences(int[] Indices, IsolatingRunSequence[] Items)
    {
        public override string ToString()
        {
            return string.Join(' ', Items.Select(sequence =>
                $"{sequence.Level.ToString(CultureInfo.InvariantCulture)}[{string.Join(' ', Indices.Skip(sequence.Start).Take(sequence.Length))}]"
                + $"{FormatClass(sequence.StartOfSequence)}-{FormatClass(sequence.EndOfSequence)}"));
        }
    }
}
