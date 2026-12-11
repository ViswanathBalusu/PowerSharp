// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;
using PowerSharp.UnicodeGen;

namespace PowerSharp.Text.Tests.Unicode;

/// <summary>
/// Full case mapping and case folding (T12.03.08, FR-LYT-114): every code point against the parsed UnicodeData.txt,
/// SpecialCasing.txt and CaseFolding.txt of eng/unicode/17.0.0 (read independently of the generated tables), and the context and
/// language conditions of the Unicode Standard section 3.13: Final_Sigma, After_Soft_Dotted, More_Above, After_I and Not_Before_Dot
/// with the Turkish, Azerbaijani and Lithuanian tailorings. The source uses <c>\U</c> escapes so that the combining marks stay visible.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-114")]
public sealed class CaseMappingTests
{
    private const string UcdDirectory = "17.0.0";

    private static UcdDataSet? s_data;

    private static UcdDataSet Data => s_data ??= LoadCommittedUcd();

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [TestCategory(TestCategories.Slow)]
    public void Fold_MatchesCaseFoldingTxtForEveryCodePoint()
    {
        Dictionary<int, string> full = [];
        Dictionary<int, string> turkic = [];
        foreach (string line in File.ReadLines(UcdFile("CaseFolding.txt")))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split(';');
            int codePoint = int.Parse(fields[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            string status = fields[1].Trim();
            string mapping = ToText(fields[2]);
            if (status is "C" or "F")
            {
                Assert.IsTrue(full.TryAdd(codePoint, mapping), $"U+{codePoint:X4} twice");
            }
            else if (status == "T")
            {
                turkic.Add(codePoint, mapping);
            }
        }

        Assert.AreEqual(1585, full.Count);
        Assert.AreEqual(2, turkic.Count);

        List<string> failures = [];
        for (int codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            string text = CodePointText(codePoint);
            string expected = full.GetValueOrDefault(codePoint, text);
            string expectedTurkic = turkic.GetValueOrDefault(codePoint, expected);
            if (CaseMapping.Fold(text) != expected)
            {
                failures.Add($"Fold U+{codePoint:X4}");
            }

            if (CaseMapping.Fold(text, UcdCasingLanguage.Tr) != expectedTurkic || CaseMapping.Fold(text, UcdCasingLanguage.Az) != expectedTurkic)
            {
                failures.Add($"Fold tr U+{codePoint:X4}");
            }

            if (CaseMapping.Fold(text, UcdCasingLanguage.Lt) != expected)
            {
                failures.Add($"Fold lt U+{codePoint:X4}");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(20)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [TestCategory(TestCategories.Slow)]
    public void ContextFreeMappings_MatchUnicodeDataAndSpecialCasingForEveryCodePoint()
    {
        var special = Data.SpecialCasing.Where(e => e.Condition is null).ToDictionary(e => e.CodePoint);
        UnicodeDataTable simple = Data.UnicodeData;

        List<string> failures = [];
        for (int codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            string text = CodePointText(codePoint);
            special.TryGetValue(codePoint, out SpecialCasingEntry? entry);
            string lower = Expected(codePoint, entry?.Lower, simple.SimpleLowercase);
            string upper = Expected(codePoint, entry?.Upper, simple.SimpleUppercase);
            string title = Expected(codePoint, entry?.Title, simple.SimpleTitlecase);
            if (CaseMapping.ToLower(text) != lower)
            {
                failures.Add($"lower U+{codePoint:X4}");
            }

            if (CaseMapping.ToUpper(text) != upper)
            {
                failures.Add($"upper U+{codePoint:X4}");
            }

            string expectedTitle = UnicodeData.IsCased(codePoint) ? title : lower;
            if (CaseMapping.ToTitle(text) != expectedTitle)
            {
                failures.Add($"title U+{codePoint:X4}");
            }

            // The other languages do not change a code point that has no conditional entry for them.
            if (!UnicodeData.TryGetConditionalCasing(codePoint, out _, out _))
            {
                if (CaseMapping.ToLower(text, UcdCasingLanguage.Tr) != lower || CaseMapping.ToUpper(text, UcdCasingLanguage.Lt) != upper)
                {
                    failures.Add($"language U+{codePoint:X4}");
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(20)));

        static string Expected(int codePoint, IReadOnlyList<int>? specialMapping, SortedDictionary<int, int> simpleMapping)
        {
            if (specialMapping is not null)
            {
                return string.Concat(specialMapping.Select(char.ConvertFromUtf32));
            }

            return CodePointText(simpleMapping.TryGetValue(codePoint, out int mapped) ? mapped : codePoint);
        }
    }

    [TestMethod]
    public void Unconditional_FullMappings_GrowOrShrinkTheText()
    {
        Assert.AreEqual("SS", CaseMapping.ToUpper("\U000000DF"));
        Assert.AreEqual("Ss", CaseMapping.ToTitle("\U000000DF"));
        Assert.AreEqual("\U000000DF", CaseMapping.ToLower("\U000000DF"));
        Assert.AreEqual("FFI", CaseMapping.ToUpper("\U0000FB03"));
        Assert.AreEqual("Ffi", CaseMapping.ToTitle("\U0000FB03"));
        Assert.AreEqual("\U000002BCN", CaseMapping.ToUpper("\U00000149"));
        Assert.AreEqual("\U00000399\U00000308\U00000301", CaseMapping.ToUpper("\U00000390"));
        Assert.AreEqual("J\U0000030C", CaseMapping.ToUpper("\U000001F0"));
        Assert.AreEqual("\U000000DF", CaseMapping.ToLower("\U00001E9E"), "capital sharp s lowers to sharp s");
        Assert.AreEqual("i\U00000307", CaseMapping.ToLower("\U00000130"));
        Assert.AreEqual("\U000001C5", CaseMapping.ToTitle("\U000001C6"));
        Assert.AreEqual("\U000001C4", CaseMapping.ToUpper("\U000001C5"));
        Assert.AreEqual("\U000001C6", CaseMapping.ToLower("\U000001C5"));
        Assert.AreEqual("STRASSE", CaseMapping.ToUpper("Stra\U000000DFe"));
        Assert.AreEqual("\U00010400", CaseMapping.ToUpper("\U00010428"), "supplementary plane");
        Assert.AreEqual("\U00010428", CaseMapping.ToLower("\U00010400"));
    }

    [TestMethod]
    public void Ascii_MapsWithoutChangingOtherCharacters()
    {
        Assert.AreEqual("HELLO, WORLD 123", CaseMapping.ToUpper("Hello, World 123"));
        Assert.AreEqual("hello, world 123", CaseMapping.ToLower("Hello, World 123"));
        Assert.AreEqual("Hello world", CaseMapping.ToTitle("hELLO WORLD"));
        Assert.AreEqual("123Abc", CaseMapping.ToTitle("123abc"));
        Assert.AreEqual("hello, world", CaseMapping.Fold("HeLLo, WORLD"));
        Assert.AreEqual(string.Empty, CaseMapping.ToUpper(string.Empty));
    }

    [TestMethod]
    public void Unchanged_TextIsReturnedAsTheSameInstance()
    {
        string upper = "ABC 123";
        string lower = "abc \U000000DF";
        Assert.AreSame(upper, CaseMapping.ToUpper(upper));
        Assert.AreSame(lower, CaseMapping.ToLower(lower));
        Assert.AreNotSame(upper, CaseMapping.ToLower(upper));
        Assert.AreEqual("abc 123", CaseMapping.ToLower(upper.AsSpan()));
        Assert.AreEqual("ABC SS", CaseMapping.ToUpper(lower.AsSpan()));
    }

    [TestMethod]
    public void FinalSigma_IsAtTheEndOfAWordAfterACasedLetter()
    {
        const string Alpha = "\U00000391";
        const string Sigma = "\U000003A3";
        const string SmallAlpha = "\U000003B1";
        const string SmallSigma = "\U000003C3";
        const string FinalSigma = "\U000003C2";

        Assert.AreEqual(SmallAlpha + FinalSigma, CaseMapping.ToLower(Alpha + Sigma));
        Assert.AreEqual(SmallAlpha + SmallSigma + SmallAlpha, CaseMapping.ToLower(Alpha + Sigma + Alpha));
        Assert.AreEqual(SmallSigma, CaseMapping.ToLower(Sigma), "no cased letter before");
        Assert.AreEqual(SmallAlpha + " " + SmallSigma, CaseMapping.ToLower(Alpha + " " + Sigma), "a space is not case-ignorable");
        Assert.AreEqual(SmallAlpha + "." + FinalSigma, CaseMapping.ToLower(Alpha + "." + Sigma), "the full stop is case-ignorable");
        Assert.AreEqual(SmallAlpha + FinalSigma + ".", CaseMapping.ToLower(Alpha + Sigma + "."));
        Assert.AreEqual(SmallAlpha + SmallSigma + ".\U000003B1", CaseMapping.ToLower(Alpha + Sigma + ".\U00000391"), "a cased letter follows the case-ignorable full stop");
        Assert.AreEqual(SmallAlpha + "\U00000301" + FinalSigma, CaseMapping.ToLower(Alpha + "\U00000301" + Sigma), "a combining mark is case-ignorable");
        Assert.AreEqual(SmallAlpha + FinalSigma + "\U00000301 ", CaseMapping.ToLower(Alpha + Sigma + "\U00000301 "));
        Assert.AreEqual(SmallAlpha + SmallSigma + "\U00000301\U000003B1", CaseMapping.ToLower(Alpha + Sigma + "\U00000301\U00000391"));
        Assert.AreEqual(Sigma, CaseMapping.ToUpper(FinalSigma), "upper case of the final sigma is capital sigma");
        Assert.AreEqual("\U00000391\U000003A3", CaseMapping.ToUpper(SmallAlpha + FinalSigma));
        Assert.AreEqual("\U00010428" + FinalSigma, CaseMapping.ToLower("\U00010400" + Sigma));
        Assert.AreEqual("k" + FinalSigma, CaseMapping.ToLower("\U0000212A" + Sigma), "KELVIN SIGN is cased");
    }

    [TestMethod]
    public void Turkish_AndAzerbaijani_MapTheDottedAndDotlessI()
    {
        foreach (UcdCasingLanguage language in new[] { UcdCasingLanguage.Tr, UcdCasingLanguage.Az })
        {
            Assert.AreEqual("\U00000131", CaseMapping.ToLower("I", language));
            Assert.AreEqual("i", CaseMapping.ToLower("\U00000130", language));
            Assert.AreEqual("\U00000130", CaseMapping.ToUpper("i", language));
            Assert.AreEqual("I", CaseMapping.ToUpper("\U00000131", language));
            Assert.AreEqual("\U00000130", CaseMapping.ToTitle("i", language));
            Assert.AreEqual("i", CaseMapping.ToLower("I\U00000307", language), "After_I removes the dot and Before_Dot keeps the i dotted");
            Assert.AreEqual("i\U00000316", CaseMapping.ToLower("I\U00000316\U00000307", language), "a mark of another class between I and the dot");
            Assert.AreEqual("\U00000131\U00000301\U00000307", CaseMapping.ToLower("I\U00000301\U00000307", language), "class 230 between: the dot is not Before_Dot and not After_I");
            Assert.AreEqual("\U00000131a\U00000307", CaseMapping.ToLower("Ia\U00000307", language));
            Assert.AreEqual("\U00000307", CaseMapping.ToLower("\U00000307", language), "no I before");
            Assert.AreEqual("\U00000130STANBUL", CaseMapping.ToUpper("istanbul", language));
            Assert.AreEqual("\U00000131stanbul", CaseMapping.ToLower("ISTANBUL", language));
        }

        // Without a language the dotted capital I decomposes in lower case and the dot above stays.
        Assert.AreEqual("i", CaseMapping.ToLower("I"));
        Assert.AreEqual("i\U00000307", CaseMapping.ToLower("\U00000130"));
        Assert.AreEqual("i\U00000307", CaseMapping.ToLower("I\U00000307"));
        Assert.AreEqual("I", CaseMapping.ToUpper("\U00000131"));
        Assert.AreEqual("I", CaseMapping.ToUpper("i"));
    }

    [TestMethod]
    public void Lithuanian_KeepsTheDotOfLowerCaseIUnderAnAccent()
    {
        // More_Above: lower case adds U+0307 when an accent of class 230 follows.
        Assert.AreEqual("i\U00000307\U00000301", CaseMapping.ToLower("I\U00000301", UcdCasingLanguage.Lt));
        Assert.AreEqual("i\U00000301", CaseMapping.ToLower("I\U00000301"));
        Assert.AreEqual("j\U00000307\U00000301", CaseMapping.ToLower("J\U00000301", UcdCasingLanguage.Lt));
        Assert.AreEqual("\U0000012F\U00000307\U00000301", CaseMapping.ToLower("\U0000012E\U00000301", UcdCasingLanguage.Lt));
        Assert.AreEqual("i\U00000307\U00000316\U00000301", CaseMapping.ToLower("I\U00000316\U00000301", UcdCasingLanguage.Lt), "a class 220 mark does not stop the search");
        Assert.AreEqual("ia\U00000301", CaseMapping.ToLower("Ia\U00000301", UcdCasingLanguage.Lt), "a starter stops it");
        Assert.AreEqual("i", CaseMapping.ToLower("I", UcdCasingLanguage.Lt));

        // The precomposed letters always lower with the dot.
        Assert.AreEqual("i\U00000307\U00000300", CaseMapping.ToLower("\U000000CC", UcdCasingLanguage.Lt));
        Assert.AreEqual("i\U00000307\U00000301", CaseMapping.ToLower("\U000000CD", UcdCasingLanguage.Lt));
        Assert.AreEqual("i\U00000307\U00000303", CaseMapping.ToLower("\U00000128", UcdCasingLanguage.Lt));
        Assert.AreEqual("\U000000EC", CaseMapping.ToLower("\U000000CC"));

        // After_Soft_Dotted: upper and title case drop the dot above.
        Assert.AreEqual("I", CaseMapping.ToUpper("i\U00000307", UcdCasingLanguage.Lt));
        Assert.AreEqual("J", CaseMapping.ToUpper("j\U00000307", UcdCasingLanguage.Lt));
        Assert.AreEqual("I\U00000307", CaseMapping.ToUpper("i\U00000307"));
        Assert.AreEqual("I\U00000316", CaseMapping.ToUpper("i\U00000316\U00000307", UcdCasingLanguage.Lt));
        Assert.AreEqual("I\U00000301\U00000307", CaseMapping.ToUpper("i\U00000301\U00000307", UcdCasingLanguage.Lt), "a class 230 mark between");
        Assert.AreEqual("A\U00000307", CaseMapping.ToUpper("a\U00000307", UcdCasingLanguage.Lt), "a is not soft dotted");
        Assert.AreEqual("\U00000307", CaseMapping.ToLower("\U00000307", UcdCasingLanguage.Lt));
        Assert.AreEqual("i\U00000307", CaseMapping.ToLower("i\U00000307", UcdCasingLanguage.Lt));
    }

    [TestMethod]
    public void Fold_UsesTheFullFoldingAndTheTurkicLines()
    {
        Assert.AreEqual("ss", CaseMapping.Fold("\U000000DF"));
        Assert.AreEqual("ss", CaseMapping.Fold("\U00001E9E"));
        Assert.AreEqual("ffi", CaseMapping.Fold("\U0000FB03"));
        Assert.AreEqual("\U000003C3 \U000003C3", CaseMapping.Fold("\U000003A3 \U000003C2"));
        Assert.AreEqual("\U000001C6", CaseMapping.Fold("\U000001C5"));
        Assert.AreEqual("i\U00000307", CaseMapping.Fold("\U00000130"));
        Assert.AreEqual("i", CaseMapping.Fold("\U00000130", UcdCasingLanguage.Tr));
        Assert.AreEqual("\U00000131", CaseMapping.Fold("I", UcdCasingLanguage.Az));
        Assert.AreEqual("i", CaseMapping.Fold("I", UcdCasingLanguage.Lt));
        Assert.AreEqual(CaseMapping.Fold("STRASSE"), CaseMapping.Fold("Stra\U000000DFe"));
        Assert.AreEqual("\U00010428", CaseMapping.Fold("\U00010400"));
    }

    [TestMethod]
    public void UnpairedSurrogates_AreKeptUnchanged()
    {
        string high = ((char)0xD800).ToString();
        string low = ((char)0xDC00).ToString();
        Assert.AreEqual("A" + high + "B" + low, CaseMapping.ToUpper("a" + high + "b" + low));
        Assert.AreEqual("a" + low + high, CaseMapping.ToLower("A" + low + high));
        Assert.AreEqual("a" + low + high, CaseMapping.Fold("A" + low + high));
    }

    [TestMethod]
    public void GetLanguage_ReadsThePrimarySubtag()
    {
        Assert.AreEqual(UcdCasingLanguage.Tr, CaseMapping.GetLanguage("tr"));
        Assert.AreEqual(UcdCasingLanguage.Tr, CaseMapping.GetLanguage("tr-TR"));
        Assert.AreEqual(UcdCasingLanguage.Tr, CaseMapping.GetLanguage("TR_tr"));
        Assert.AreEqual(UcdCasingLanguage.Az, CaseMapping.GetLanguage("az-Latn-AZ"));
        Assert.AreEqual(UcdCasingLanguage.Lt, CaseMapping.GetLanguage("lt-LT"));
        Assert.AreEqual(UcdCasingLanguage.Any, CaseMapping.GetLanguage("en-US"));
        Assert.AreEqual(UcdCasingLanguage.Any, CaseMapping.GetLanguage("tra"));
        Assert.AreEqual(UcdCasingLanguage.Any, CaseMapping.GetLanguage("t"));
        Assert.AreEqual(UcdCasingLanguage.Any, CaseMapping.GetLanguage(string.Empty));
        Assert.AreEqual(UcdCasingLanguage.Any, CaseMapping.GetLanguage("-tr"));
    }

    [TestMethod]
    public void Arguments_AreValidated()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CaseMapping.ToUpper((string)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CaseMapping.ToLower((string)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CaseMapping.ToTitle(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CaseMapping.Fold(null!));
    }

    private static string CodePointText(int codePoint)
    {
        return codePoint is >= 0xD800 and <= 0xDFFF ? ((char)codePoint).ToString() : char.ConvertFromUtf32(codePoint);
    }

    private static string ToText(string hexCodePoints)
    {
        return string.Concat(hexCodePoints.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(
            t => char.ConvertFromUtf32(int.Parse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))));
    }

    private static string UcdFile(string name)
    {
        return Path.Combine(RepositoryRoot(), "eng", "unicode", UcdDirectory, name);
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
}
