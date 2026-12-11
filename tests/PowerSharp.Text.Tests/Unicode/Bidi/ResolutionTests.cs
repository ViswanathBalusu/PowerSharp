// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;
using PowerSharp.UnicodeGen;

namespace PowerSharp.Text.Tests.Unicode.Bidi;

/// <summary>
/// The resolution of UAX #9 after the explicit levels (T12.03.02): the weak types W1 to W7, the paired brackets of BD16 and N0
/// with canonical equivalents, the neutral and isolate types N1 and N2 and the implicit levels I1 and I2, applied per isolating
/// run sequence. The conformance files, with the library's rules L1 and L2, are run by <see cref="BidiConformanceTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-102")]
public sealed class ResolutionTests
{
    private const string Alef = "א";
    private const string Bet = "ב";
    private const string Rle = "‫";
    private const string Pdf = "‬";

    public TestContext TestContext { get; set; } = null!;

    // Weak types, in the notation of BidiTest.txt: classes, paragraph level, resolved levels before L1.
    [TestMethod]
    [DataRow("AL EN", 0, "1 2", DisplayName = "W2: EN after AL is AN")]
    [DataRow("AL ON EN", 0, "1 1 2", DisplayName = "W2: the AL is found across a neutral")]
    [DataRow("AL NSM EN", 0, "1 1 2", DisplayName = "W1: NSM takes AL; W3: AL is R")]
    [DataRow("NSM", 1, "1", DisplayName = "W1: NSM at the start takes sos")]
    [DataRow("R EN ES EN", 0, "1 2 2 2", DisplayName = "W4: ES between EN")]
    [DataRow("R EN ES ES EN", 0, "1 2 1 1 2", DisplayName = "W4: only a single ES")]
    [DataRow("AN CS AN", 0, "2 2 2", DisplayName = "W4: CS between AN")]
    [DataRow("AN ES AN", 0, "2 1 2", DisplayName = "W4: ES between AN is not changed")]
    [DataRow("AN CS EN", 1, "2 1 2", DisplayName = "W4: CS between different numbers is not changed")]
    [DataRow("ET ET EN", 1, "2 2 2", DisplayName = "W5: terminators before EN")]
    [DataRow("EN ET ET", 1, "2 2 2", DisplayName = "W5: terminators after EN")]
    [DataRow("AN ET EN", 1, "2 2 2", DisplayName = "W5: terminator between AN and EN")]
    [DataRow("AN ET", 1, "2 1", DisplayName = "W6: a lone terminator is ON")]
    [DataRow("L ET EN", 1, "2 2 2", DisplayName = "W7: EN and its terminator after L are L")]
    [DataRow("EN", 0, "0", DisplayName = "W7: EN after sos L is L")]
    [DataRow("R ET ES EN", 0, "1 1 1 2", DisplayName = "W4 to W6: ES after a lone ET stays neutral")]
    public void Resolve_WeakTypes_GiveTheLevels(string classes, int paragraphLevel, string expected)
    {
        Assert.AreEqual(expected, ResolveClasses(classes, (byte)paragraphLevel));
    }

    [TestMethod]
    [DataRow("R WS R", 0, "1 1 1", DisplayName = "N1: between R and R")]
    [DataRow("L WS R", 0, "0 0 1", DisplayName = "N2: between L and R, embedding direction")]
    [DataRow("R WS L", 1, "1 1 2", DisplayName = "N2: embedding direction R")]
    [DataRow("R WS EN", 0, "1 1 2", DisplayName = "N1: EN counts as R")]
    [DataRow("AN ON R", 0, "2 1 1", DisplayName = "N1: AN counts as R")]
    [DataRow("R ON", 0, "1 0", DisplayName = "N1: eos is L")]
    [DataRow("ON R", 1, "1 1", DisplayName = "N1: sos is R")]
    [DataRow("R RLI L PDI R", 0, "1 1 2 1 1", DisplayName = "N1: isolate initiator and PDI are neutral")]
    [DataRow("R B S WS", 0, "1 0 0 0", DisplayName = "N1: separators and white space are neutral")]
    public void Resolve_Neutrals_TakeTheSurroundingDirection(string classes, int paragraphLevel, string expected)
    {
        Assert.AreEqual(expected, ResolveClasses(classes, (byte)paragraphLevel));
    }

    [TestMethod]
    [DataRow("L R AN EN", 0, "0 1 2 2", DisplayName = "I1: even level")]
    [DataRow("L R AN EN", 1, "2 1 2 2", DisplayName = "I2: odd level")]
    [DataRow("RLE L R EN PDF", 0, "x 2 1 2 x", DisplayName = "I2 inside an embedding")]
    public void Resolve_ImplicitLevels_RaiseByType(string classes, int paragraphLevel, string expected)
    {
        Assert.AreEqual(expected, ResolveClasses(classes, (byte)paragraphLevel));
    }

    [TestMethod]
    public void Resolve_IsolateContent_IsResolvedAsItsOwnSequence()
    {
        // The content of the isolate does not see the R around it: its EN follows sos L of the LRI's level 2 and becomes L.
        Assert.AreEqual("1 1 2 1 1", ResolveClasses("R LRI EN PDI R", 0));
    }

    [TestMethod]
    public void Resolve_LevelOfMaxDepthPlusOne_IsReached()
    {
        string classes = string.Join(' ', Enumerable.Repeat("RLE LRE", 62)) + " RLE L";

        string[] levels = ResolveClasses(classes, 0).Split(' ');

        Assert.AreEqual("126", levels[^1]);
    }

    // Paired brackets (BD16, N0) on text.
    [TestMethod]
    public void Create_UaxExample_ResolvesBothBracketPairs()
    {
        // The first example of N0 in UAX #9: "AB(CD[&ef]!)gh" in a right-to-left paragraph, upper case being R.
        string text = Alef + Bet + "(" + Alef + Bet + "[&ef]!)gh";

        CollectionAssert.AreEqual(new byte[] { 1, 1, 1, 1, 1, 1, 1, 2, 2, 1, 1, 1, 2, 2 }, Levels(text, BidiDirection.RightToLeft));
    }

    [TestMethod]
    [DataRow(Alef + "(" + Bet + ")c", new byte[] { 1, 1, 1, 1, 0 }, DisplayName = "N0 c1: opposite direction inside and before")]
    [DataRow("a(" + Bet + ")c", new byte[] { 0, 0, 1, 0, 0 }, DisplayName = "N0 c2: opposite direction inside only")]
    [DataRow(Alef + "(b" + Bet + ")c", new byte[] { 1, 0, 0, 1, 0, 0 }, DisplayName = "N0 b: embedding direction inside")]
    [DataRow(Alef + "( )c", new byte[] { 1, 0, 0, 0, 0 }, DisplayName = "N0 d: no strong type inside")]
    [DataRow(Alef + "(" + Bet + "]c", new byte[] { 1, 1, 1, 0, 0 }, DisplayName = "BD16: different brackets do not pair")]
    [DataRow(Alef + "[(" + Bet + "])c", new byte[] { 1, 1, 1, 1, 1, 0, 0 }, DisplayName = "BD16: a closer pops the brackets opened after its opener")]
    [DataRow(Alef + "(" + Bet + ")́c", new byte[] { 1, 1, 1, 1, 1, 0 }, DisplayName = "N0: an NSM after a bracket takes its direction")]
    [DataRow(Alef + "(1)c", new byte[] { 1, 1, 2, 1, 0 }, DisplayName = "N0: EN counts as R")]
    public void Create_BracketPairs_GetOneDirection(string text, byte[] expected)
    {
        CollectionAssert.AreEqual(expected, Levels(text, BidiDirection.LeftToRight));
    }

    [TestMethod]
    [DataRow("〈", "〉", DisplayName = "U+2329 with U+3009")]
    [DataRow("〈", "〉", DisplayName = "U+3008 with U+232A")]
    [DataRow("〈", "〉", DisplayName = "U+2329 with U+232A")]
    public void Create_CanonicallyEquivalentBrackets_Pair(string open, string close)
    {
        CollectionAssert.AreEqual(new byte[] { 1, 1, 1, 1, 0 }, Levels(Alef + open + Bet + close + "c", BidiDirection.LeftToRight));
    }

    [TestMethod]
    public void GetBracket_EveryBracketWithACanonicalDecomposition_IsMapped()
    {
        // BD16 compares brackets by their canonical equivalents; the mapping in PairedBrackets must cover every bracket of
        // BidiBrackets.txt whose UnicodeData.txt entry has a canonical (untagged) decomposition.
        Dictionary<int, int> decompositions = [];
        foreach (string line in File.ReadLines(Path.Combine(UcdDirectory(), "UnicodeData.txt"), Encoding.UTF8))
        {
            string[] fields = line.Split(';');
            if (fields[5].Length > 0 && fields[5][0] != '<' && !fields[5].Contains(' ', StringComparison.Ordinal))
            {
                decompositions[int.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture)] = int.Parse(fields[5], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
        }

        int brackets = 0;
        foreach (string line in File.ReadLines(Path.Combine(UcdDirectory(), "BidiBrackets.txt"), Encoding.UTF8))
        {
            string data = line.Split('#')[0].Trim();
            if (data.Length == 0)
            {
                continue;
            }

            string[] fields = data.Split(';', StringSplitOptions.TrimEntries);
            int codePoint = int.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int pair = int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int opening = fields[2] == "o" ? codePoint : pair;
            int canonical = decompositions.GetValueOrDefault(opening, opening);
            brackets++;

            Assert.AreEqual(fields[2] == "o" ? canonical : -canonical, PairedBrackets.GetBracket(codePoint), line);
        }

        Assert.IsGreaterThan(120, brackets);
        Assert.AreEqual(0, PairedBrackets.GetBracket('a'));
    }

    [TestMethod]
    [DataRow(63, 1, DisplayName = "63 open brackets pair")]
    [DataRow(64, 0, DisplayName = "the 64th open bracket stops BD16")]
    public void Create_BracketStack_HoldsAtMost63(int openBrackets, int expectedLevel)
    {
        string text = Alef + new string('(', openBrackets) + Bet + ")c";

        Assert.AreEqual(expectedLevel, Levels(text, BidiDirection.LeftToRight)[^2]);
    }

    [TestMethod]
    public void Create_BracketUnderAnOverride_IsNotPaired()
    {
        // The opening bracket is ON, the closing one is R under the RLO: they do not pair, and the closer stays R at level 1
        // where a pair with L inside and before it would have become L.
        CollectionAssert.AreEqual(new byte[] { 0, 2, 2, 2, 2, 2, 1, 1 }, Levels(Rle + "c(b" + Pdf + "‮)" + Pdf, BidiDirection.LeftToRight));
    }

    [TestMethod]
    [DataRow("a" + Rle + "b" + Pdf + "c", new byte[] { 0, 0, 2, 2, 0 }, DisplayName = "embedding")]
    [DataRow(Rle + "a", new byte[] { 0, 2 }, DisplayName = "at the start")]
    [DataRow(Alef + "­" + Alef, new byte[] { 1, 1, 1 }, DisplayName = "BN between R")]
    public void Create_CharactersRemovedByX9_TakeTheLevelBefore(string text, byte[] expected)
    {
        CollectionAssert.AreEqual(expected, Levels(text, BidiDirection.LeftToRight));
    }

    [TestMethod]
    public void Create_Numbers_InRightToLeftParagraph()
    {
        // "abc 123 def" in Hebrew letters, right to left: the numbers are at level 2, the spaces at 1.
        CollectionAssert.AreEqual(new byte[] { 1, 1, 2, 2, 2, 1, 1 }, Levels(Alef + " 123 " + Bet, BidiDirection.RightToLeft));
    }

    [TestMethod]
    public void Create_LongText_IsLinear()
    {
        // 150,000 characters of alternating brackets, numbers and neutrals resolve without recursion or quadratic work.
        string text = string.Concat(Enumerable.Repeat(Alef + "(1, b) [" + Bet + "] ", 12_500));

        byte[] levels = Levels(text, BidiDirection.Auto);

        Assert.HasCount(text.Length, levels);
        Assert.AreEqual(1, levels[0]);
    }

    private static string FormatLevels(ReadOnlySpan<UcdBidiClass> classes, ReadOnlySpan<byte> levels)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < levels.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(' ');
            }

            if (ExplicitLevels.IsRemovedByX9(classes[i]))
            {
                builder.Append('x');
            }
            else
            {
                builder.Append(levels[i].ToString(CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>Resolves a paragraph given in classes up to rule I2, without L1, and formats the levels with x for removed characters.</summary>
    private static string ResolveClasses(string classes, byte paragraphLevel)
    {
        UcdBidiClass[] parsed = ParseClasses(classes);
        int[] matches = new int[parsed.Length];
        var types = new UcdBidiClass[parsed.Length];
        byte[] levels = new byte[parsed.Length];
        ExplicitLevels.MatchIsolates(parsed, matches);
        ExplicitLevels.ResolveLevels(parsed, matches, paragraphLevel, types, levels);
        ImplicitLevels.Resolve(parsed, [], matches, paragraphLevel, types, levels);
        return FormatLevels(parsed, levels);
    }

    private static byte[] Levels(string text, BidiDirection direction)
    {
        return BidiParagraph.Create(text, direction).Levels.ToArray();
    }

    internal static UcdBidiClass[] ParseClasses(string classes)
    {
        string[] tokens = classes.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        return Array.ConvertAll(tokens, token => token switch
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
        });
    }

    internal static string UcdDirectory()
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
}
