// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;
using PowerSharp.UnicodeGen;

namespace PowerSharp.Text.Tests.Unicode;

/// <summary>
/// Compares every property of the full set of chapter 12 section 6.3 for every code point with the parsed UCD (T12.07.04,
/// FR-LYT-101): the compiled lookups of <see cref="UnicodeData"/> against the files of eng/unicode/17.0.0, read by the parsers of
/// tools/UnicodeGen (compiled into this project as source files, like tests/PowerSharp.Tools.Tests does). The expected values
/// come from the parsed UCD maps and not from the generated tries.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
[Requirement("FR-LYT-101")]
public sealed class UnicodeDataTests
{
    private const int CodeSpace = 0x110000;

    private static UcdDataSet? s_data;

    private static UcdDataSet Data => s_data ??= LoadCommittedUcd();

    [TestMethod]
    public void UnicodeVersion_IsTheVersionOfThePinnedUcd()
    {
        Assert.AreEqual(Version.Parse(Data.Version), UnicodeData.UnicodeVersion);
        Assert.AreEqual(new Version(17, 0, 0), UnicodeData.UnicodeVersion);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void GeneralProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertEnum("General_Category", UnicodeData.GetGeneralCategory);
        AssertEnum("East_Asian_Width", UnicodeData.GetEastAsianWidth);
        AssertBinary("Default_Ignorable_Code_Point", UnicodeData.IsDefaultIgnorableCodePoint);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EmojiProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertBinary("Extended_Pictographic", UnicodeData.IsExtendedPictographic);
        AssertBinary("Emoji", UnicodeData.IsEmoji);
        AssertBinary("Emoji_Presentation", UnicodeData.IsEmojiPresentation);
        AssertBinary("Emoji_Modifier", UnicodeData.IsEmojiModifier);
        AssertBinary("Emoji_Modifier_Base", UnicodeData.IsEmojiModifierBase);
        AssertBinary("Emoji_Component", UnicodeData.IsEmojiComponent);
        AssertBinary("Regional_Indicator", UnicodeData.IsRegionalIndicator);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void BidiProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertEnum("Bidi_Class", UnicodeData.GetBidiClass);
        AssertBinary("Bidi_Mirrored", UnicodeData.IsBidiMirrored);

        List<string> mismatches = [];
        for (int codePoint = 0; codePoint < CodeSpace && mismatches.Count < 10; codePoint++)
        {
            UcdBidiPairedBracketType expectedType = UcdBidiPairedBracketType.None;
            bool hasPair = Data.BidiBrackets.TryGetValue(codePoint, out BidiBracket? bracket);
            if (hasPair)
            {
                expectedType = bracket!.Type == 'o' ? UcdBidiPairedBracketType.Open : UcdBidiPairedBracketType.Close;
            }

            bool foundPair = UnicodeData.TryGetBidiPairedBracket(codePoint, out int pair);
            bool hasGlyph = Data.BidiMirroringGlyphs.TryGetValue(codePoint, out int glyph);
            bool foundGlyph = UnicodeData.TryGetBidiMirroringGlyph(codePoint, out int mirrored);
            if (UnicodeData.GetBidiPairedBracketType(codePoint) != expectedType
                || foundPair != hasPair || (hasPair && pair != bracket!.Pair)
                || foundGlyph != hasGlyph || (hasGlyph && mirrored != glyph))
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4}"));
            }
        }

        Assert.IsEmpty(mismatches, "bracket type, pair or mirroring glyph differs: " + string.Join(", ", mismatches));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void LineBreakAndSegmentationProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertEnum("Line_Break", UnicodeData.GetLineBreak);
        AssertEnum("Grapheme_Cluster_Break", UnicodeData.GetGraphemeClusterBreak);
        AssertEnum("Word_Break", UnicodeData.GetWordBreak);
        AssertEnum("InCB", UnicodeData.GetIndicConjunctBreak);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ScriptAndVerticalProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertEnum("Script", UnicodeData.GetScript);
        AssertEnum("Vertical_Orientation", UnicodeData.GetVerticalOrientation);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ScriptExtensions_MatchTheUcdForEveryCodePoint()
    {
        RangeMap<string> scripts = Data.Properties["Script"];
        List<string> mismatches = [];
        long covered = 0;
        foreach (RangeEntry<string> entry in Data.Properties["Script_Extensions"].Entries)
        {
            covered += entry.Last - entry.First + 1;
            for (int codePoint = entry.First; codePoint <= entry.Last && mismatches.Count < 10; codePoint++)
            {
                string[] wanted = entry.Value == "<script>"
                    ? [scripts.TryGetValue(codePoint, out string? own) ? own : "?"]
                    : [.. entry.Value.Split(' ').Select(code => Data.Aliases.TryGetLongName("sc", code, out string? name) ? name : "?")];
                UcdScript[] expected = [.. wanted.Select(w => Enum.Parse<UcdScript>(UnicodeTableGenerator.ToIdentifier(w)))];
                if (!UnicodeData.GetScriptExtensions(codePoint).SequenceEqual(expected))
                {
                    mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4}: {string.Join(" ", UnicodeData.GetScriptExtensions(codePoint).ToArray())} instead of {string.Join(" ", wanted)}"));
                }
            }
        }

        Assert.AreEqual(CodeSpace, covered, "Script_Extensions covers the code space");
        Assert.IsEmpty(mismatches, string.Join("; ", mismatches));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void JoiningProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertEnum("Joining_Type", UnicodeData.GetJoiningType);
        AssertEnum("Joining_Group", UnicodeData.GetJoiningGroup);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void NormalizationProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertBinary("Full_Composition_Exclusion", UnicodeData.IsFullCompositionExclusion);
        AssertEnum("Hangul_Syllable_Type", UnicodeData.GetHangulSyllableType);

        long covered = 0;
        List<string> mismatches = [];
        foreach (RangeEntry<int> entry in Data.UnicodeData.CombiningClass.Entries)
        {
            covered += entry.Last - entry.First + 1;
            for (int codePoint = entry.First; codePoint <= entry.Last && mismatches.Count < 10; codePoint++)
            {
                if (UnicodeData.GetCanonicalCombiningClass(codePoint) != entry.Value)
                {
                    mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} is {UnicodeData.GetCanonicalCombiningClass(codePoint)}, not {entry.Value}"));
                }
            }
        }

        Assert.AreEqual(CodeSpace, covered);
        Assert.IsEmpty(mismatches, string.Join("; ", mismatches));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void IndicProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertEnum("Indic_Syllabic_Category", UnicodeData.GetIndicSyllabicCategory);
        AssertEnum("Indic_Positional_Category", UnicodeData.GetIndicPositionalCategory);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void UseCategory_IsDerivedFromTheUnicodePropertiesForEveryCodePoint()
    {
        HashSet<string> seen = [];
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            string expected = UnicodeTableGenerator.DeriveUseCategory(
                codePoint,
                ShortName("gc", Data.Properties["General_Category"], codePoint),
                ShortName("sc", Data.Properties["Script"], codePoint),
                ShortName("jt", Data.Properties["Joining_Type"], codePoint),
                Data.Properties["Indic_Syllabic_Category"].TryGetValue(codePoint, out string? syllabic) ? syllabic : "?",
                Data.Properties["Indic_Positional_Category"].TryGetValue(codePoint, out string? positional) ? positional : "?");
            string actual = UnicodeData.GetUseCategory(codePoint).ToString();
            if (actual != UnicodeTableGenerator.ToIdentifier(expected))
            {
                Assert.Fail($"U+{codePoint:X4} is {actual}, not {expected}");
            }

            seen.Add(actual);
        }

        Assert.IsGreaterThan(30, seen.Count);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void UseCategory_KnownCharacters_HaveTheCategoriesOfTheSpecification()
    {
        Assert.AreEqual(UcdUseCategory.Base, UnicodeData.GetUseCategory(0x0915), "DEVANAGARI LETTER KA");
        Assert.AreEqual(UcdUseCategory.Halant, UnicodeData.GetUseCategory(0x094D), "DEVANAGARI SIGN VIRAMA");
        Assert.AreEqual(UcdUseCategory.VowelPre, UnicodeData.GetUseCategory(0x093F), "DEVANAGARI VOWEL SIGN I");
        Assert.AreEqual(UcdUseCategory.Zwj, UnicodeData.GetUseCategory(0x200D));
        Assert.AreEqual(UcdUseCategory.Zwnj, UnicodeData.GetUseCategory(0x200C));
        Assert.AreEqual(UcdUseCategory.Cgj, UnicodeData.GetUseCategory(0x034F));
        Assert.AreEqual(UcdUseCategory.WordJoiner, UnicodeData.GetUseCategory(0x2060));
        Assert.AreEqual(UcdUseCategory.BaseInd, UnicodeData.GetUseCategory('A'), "a letter that no Indic property describes is a generic base");
        Assert.AreEqual(UcdUseCategory.Other, UnicodeData.GetUseCategory(' '));
        Assert.AreEqual(UcdUseCategory.Base, UnicodeData.GetUseCategory('1'), "Indic_Syllabic_Category Number");
        Assert.AreEqual(UcdUseCategory.Reserved, UnicodeData.GetUseCategory(0x50000));
        Assert.AreEqual(UcdUseCategory.VariationSelector, UnicodeData.GetUseCategory(0xFE00));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void DecompositionMappings_MatchUnicodeDataForEveryCodePoint()
    {
        List<string> mismatches = [];
        int canonical = 0;
        for (int codePoint = 0; codePoint < CodeSpace && mismatches.Count < 10; codePoint++)
        {
            bool expected = Data.UnicodeData.Decompositions.TryGetValue(codePoint, out UnicodeDecomposition? decomposition);
            bool found = UnicodeData.TryGetDecomposition(codePoint, out ReadOnlySpan<int> mapping);
            UcdDecompositionType type = UnicodeData.GetDecompositionType(codePoint);
            if (found != expected || (expected && !mapping.SequenceEqual(decomposition!.CodePoints.ToArray())))
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} mapping differs"));
                continue;
            }

            string expectedType = expected ? (Data.Aliases.TryGetLongName("dt", decomposition!.Tag ?? "Canonical", out string? name) ? name : "?") : "None";
            if (type.ToString() != UnicodeTableGenerator.ToIdentifier(expectedType))
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} has the decomposition type {type}, not {expectedType}"));
                continue;
            }

            bool isCanonical = expected && decomposition!.Tag is null;
            bool foundCanonical = UnicodeData.TryGetCanonicalDecomposition(codePoint, out ReadOnlySpan<int> canonicalMapping);
            if (foundCanonical != isCanonical || (isCanonical && !canonicalMapping.SequenceEqual(decomposition!.CodePoints.ToArray())))
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} canonical mapping differs"));
            }

            canonical += isCanonical ? 1 : 0;
        }

        Assert.IsEmpty(mismatches, string.Join("; ", mismatches));
        Assert.IsGreaterThan(2000, canonical);
        Assert.IsTrue(UnicodeData.TryGetCanonicalDecomposition(0x00C5, out ReadOnlySpan<int> angstrom));
        Assert.IsTrue(angstrom.SequenceEqual([0x0041, 0x030A]));
        Assert.IsFalse(UnicodeData.TryGetCanonicalDecomposition(0xAC00, out _), "Hangul syllables decompose algorithmically");
        Assert.IsTrue(UnicodeData.TryGetDecomposition(0x00A0, out ReadOnlySpan<int> noBreakSpace));
        Assert.IsTrue(noBreakSpace.SequenceEqual([0x0020]));
        Assert.IsFalse(UnicodeData.TryGetCanonicalDecomposition(0x00A0, out _), "U+00A0 has a compatibility mapping only");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void FullCaseMappings_MatchUnicodeDataAndSpecialCasingForEveryCodePoint()
    {
        var special = Data.SpecialCasing.Where(e => e.Condition is null).ToDictionary(e => e.CodePoint);
        UnicodeDataTable simple = Data.UnicodeData;
        UcdCaseKind[] kinds = [UcdCaseKind.Lowercase, UcdCaseKind.Titlecase, UcdCaseKind.Uppercase];
        List<string> mismatches = [];
        int multiCharacter = 0;
        for (int codePoint = 0; codePoint < CodeSpace && mismatches.Count < 10; codePoint++)
        {
            special.TryGetValue(codePoint, out SpecialCasingEntry? entry);
            foreach (UcdCaseKind kind in kinds)
            {
                int[] expected = kind switch
                {
                    UcdCaseKind.Lowercase => Expected(codePoint, entry?.Lower, simple.SimpleLowercase),
                    UcdCaseKind.Titlecase => Expected(codePoint, entry?.Title, simple.SimpleTitlecase),
                    _ => Expected(codePoint, entry?.Upper, simple.SimpleUppercase),
                };
                bool found = UnicodeData.TryGetFullCaseMapping(codePoint, kind, out ReadOnlySpan<int> mapping);
                if (found != (expected.Length > 0) || !mapping.SequenceEqual(expected))
                {
                    mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} {kind}"));
                }

                multiCharacter += expected.Length > 1 ? 1 : 0;
            }
        }

        Assert.IsEmpty(mismatches, string.Join("; ", mismatches));
        Assert.IsGreaterThan(100, multiCharacter);

        Assert.IsTrue(UnicodeData.TryGetFullCaseMapping(0x00DF, UcdCaseKind.Uppercase, out ReadOnlySpan<int> sharpS));
        Assert.IsTrue(sharpS.SequenceEqual([0x0053, 0x0053]));
        Assert.IsTrue(UnicodeData.TryGetFullCaseMapping('a', UcdCaseKind.Uppercase, out ReadOnlySpan<int> upper));
        Assert.IsTrue(upper.SequenceEqual([0x0041]));
        Assert.IsFalse(UnicodeData.TryGetFullCaseMapping('1', UcdCaseKind.Uppercase, out _));

        static int[] Expected(int codePoint, IReadOnlyList<int>? specialMapping, SortedDictionary<int, int> simpleMapping)
        {
            if (specialMapping is not null)
            {
                return specialMapping.Count == 1 && specialMapping[0] == codePoint ? [] : [.. specialMapping];
            }

            return simpleMapping.TryGetValue(codePoint, out int mapped) && mapped != codePoint ? [mapped] : [];
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ConditionalCaseMappings_MatchSpecialCasingEntryForEntry()
    {
        List<SpecialCasingEntry> expected = [.. Data.SpecialCasing.Where(e => e.Condition is not null).OrderBy(e => e.CodePoint)];
        Assert.AreEqual(expected.Count, UnicodeData.ConditionalCasingCount);
        for (int index = 0; index < expected.Count; index++)
        {
            SpecialCasingEntry entry = expected[index];
            string language = "Any";
            string context = "None";
            foreach (string token in entry.Condition!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.All(c => c is >= 'a' and <= 'z'))
                {
                    language = char.ToUpperInvariant(token[0]) + token[1..];
                }
                else
                {
                    context = UnicodeTableGenerator.ToIdentifier(token);
                }
            }

            Assert.AreEqual(language, UnicodeData.GetConditionalCasingLanguage(index).ToString(), entry.Condition);
            Assert.AreEqual(context, UnicodeData.GetConditionalCasingContext(index).ToString(), entry.Condition);
            Assert.IsTrue(UnicodeData.GetConditionalCasingMapping(index, UcdCaseKind.Lowercase).SequenceEqual(entry.Lower.ToArray()), $"U+{entry.CodePoint:X4} lower");
            Assert.IsTrue(UnicodeData.GetConditionalCasingMapping(index, UcdCaseKind.Titlecase).SequenceEqual(entry.Title.ToArray()), $"U+{entry.CodePoint:X4} title");
            Assert.IsTrue(UnicodeData.GetConditionalCasingMapping(index, UcdCaseKind.Uppercase).SequenceEqual(entry.Upper.ToArray()), $"U+{entry.CodePoint:X4} upper");
        }

        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            int first = expected.FindIndex(e => e.CodePoint == codePoint);
            int count = expected.Count(e => e.CodePoint == codePoint);
            bool found = UnicodeData.TryGetConditionalCasing(codePoint, out int actualFirst, out int actualCount);
            if (found != (count > 0) || (found && (actualFirst != first || actualCount != count)))
            {
                Assert.Fail($"U+{codePoint:X4}: entries {actualFirst}+{actualCount}, expected {first}+{count}");
            }
        }

        Assert.IsGreaterThanOrEqualTo(15, expected.Count);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void CaseProperties_MatchTheUcdForEveryCodePoint()
    {
        AssertBinary("Cased", UnicodeData.IsCased);
        AssertBinary("Case_Ignorable", UnicodeData.IsCaseIgnorable);
        AssertBinary("Soft_Dotted", UnicodeData.IsSoftDotted);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EmojiZwjSequences_MatchTheUcdFileInLexicographicOrder()
    {
        List<int[]> expected = [.. Data.EmojiZwjSequences.Select(s => s.CodePoints.ToArray()).OrderBy(s => s, new SequenceComparer())];
        Assert.AreEqual(expected.Count, UnicodeData.EmojiZwjSequenceCount);
        Assert.IsGreaterThan(1000, expected.Count);
        for (int index = 0; index < expected.Count; index++)
        {
            int[] sequence = expected[index];
            Assert.IsTrue(UnicodeData.GetEmojiZwjSequence(index).SequenceEqual(sequence), $"sequence {index}");
            Assert.IsTrue(UnicodeData.IsEmojiZwjSequence(sequence), $"sequence {index} is a sequence");
            for (int length = 1; length <= sequence.Length; length++)
            {
                Assert.IsTrue(UnicodeData.IsEmojiZwjSequencePrefix(sequence.AsSpan(0, length)), $"sequence {index}, prefix of {length}");
            }

            Assert.IsFalse(UnicodeData.IsEmojiZwjSequence([.. sequence, 0x41]), $"sequence {index} followed by A");
            Assert.IsFalse(UnicodeData.IsEmojiZwjSequencePrefix([.. sequence, 0x41]), $"sequence {index} followed by A is no prefix");
        }

        Assert.IsFalse(UnicodeData.IsEmojiZwjSequence([]));
        Assert.IsFalse(UnicodeData.IsEmojiZwjSequence([0x41]));
        Assert.IsTrue(UnicodeData.IsEmojiZwjSequence([0x1F468, 0x200D, 0x1F469, 0x200D, 0x1F467, 0x200D, 0x1F466]), "family: man, woman, girl, boy");
        Assert.IsTrue(UnicodeData.IsEmojiZwjSequencePrefix([0x1F468, 0x200D]));
        Assert.IsFalse(UnicodeData.IsEmojiZwjSequence([0x1F468, 0x200D]));
    }

    [TestMethod]
    public void Lookups_NotACodePoint_Throw()
    {
        foreach (int codePoint in new[] { -1, 0x110000, int.MaxValue, int.MinValue })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.GetGeneralCategory(codePoint));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.GetScript(codePoint));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.GetBidiClass(codePoint));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.GetUseCategory(codePoint));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.IsCased(codePoint));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.TryGetDecomposition(codePoint, out _));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.TryGetCanonicalDecomposition(codePoint, out _));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.TryGetFullCaseMapping(codePoint, UcdCaseKind.Lowercase, out _));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.GetScriptExtensions(codePoint));
        }
    }

    [TestMethod]
    [Requirement("NFR-LYT-011")]
    public void Tables_StayWithinTheSizeBudget()
    {
        Assert.IsLessThanOrEqualTo(600 * 1024, UnicodeTables.TableBytes);
    }

    private static void AssertEnum<TEnum>(string property, Func<int, TEnum> lookup)
        where TEnum : struct, Enum
    {
        long covered = 0;
        List<string> mismatches = [];
        foreach (RangeEntry<string> entry in Data.Properties[property].Entries)
        {
            covered += entry.Last - entry.First + 1;
            TEnum expected = Enum.Parse<TEnum>(UnicodeTableGenerator.ToIdentifier(entry.Value));
            for (int codePoint = entry.First; codePoint <= entry.Last && mismatches.Count < 10; codePoint++)
            {
                TEnum actual = lookup(codePoint);
                if (!EqualityComparer<TEnum>.Default.Equals(actual, expected))
                {
                    mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} is {actual}, not {expected}"));
                }
            }
        }

        Assert.AreEqual(CodeSpace, covered, $"{property}: the source map must cover the code space");
        Assert.IsEmpty(mismatches, $"{property}: {string.Join("; ", mismatches)}");
    }

    private static void AssertBinary(string property, Func<int, bool> lookup)
    {
        bool[] expected = new bool[CodeSpace];
        foreach (RangeEntry<string> entry in Data.Properties[property].Entries.Where(e => e.Value == UcdParsers.Yes))
        {
            expected.AsSpan(entry.First, entry.Last - entry.First + 1).Fill(true);
        }

        List<string> mismatches = [];
        for (int codePoint = 0; codePoint < CodeSpace && mismatches.Count < 10; codePoint++)
        {
            if (lookup(codePoint) != expected[codePoint])
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} should be {expected[codePoint]}"));
            }
        }

        Assert.IsEmpty(mismatches, $"{property}: {string.Join("; ", mismatches)}");
        Assert.IsTrue(expected.Any(e => e), $"{property} has code points");
    }

    private static string ShortName(string key, RangeMap<string> map, int codePoint)
    {
        string longName = map.TryGetValue(codePoint, out string? value) ? value : "?";
        return Data.Aliases.Find(key, longName)?.Names[0] ?? longName;
    }

    private static UcdDataSet LoadCommittedUcd()
    {
        string directory = Path.Combine(RepositoryRoot(), "eng", "unicode");
        var manifest = UcdManifest.Parse(File.ReadAllText(Path.Combine(directory, "versions.json"), Encoding.UTF8));
        return UcdDataSet.Load(Path.Combine(directory, manifest.Current), manifest.Find(manifest.Current)!);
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

    private sealed class SequenceComparer : IComparer<int[]>
    {
        public int Compare(int[]? x, int[]? y)
        {
            return x.AsSpan().SequenceCompareTo(y.AsSpan());
        }
    }
}
