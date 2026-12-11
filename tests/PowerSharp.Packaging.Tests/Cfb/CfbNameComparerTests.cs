// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>The name order of [MS-CFB] section 2.6.4 and the uppercase table behind it (T06.04.03, FR-PKG-336, spec 06 section 6.11).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-336")]
public sealed class CfbNameComparerTests
{
    private static readonly CfbNameComparer s_comparer = CfbNameComparer.Instance;

    [TestMethod]
    public void Compare_NamesOfDifferentLength_ShorterComesFirstWhateverTheLetters()
    {
        Assert.IsLessThan(0, s_comparer.Compare("z", "aa"));
        Assert.IsGreaterThan(0, s_comparer.Compare("aa", "z"));
        Assert.IsLessThan(0, s_comparer.Compare("ZZ", "aaa"));
        Assert.IsLessThan(0, s_comparer.Compare(string.Empty, "a"));
    }

    [TestMethod]
    public void Compare_NamesDifferingOnlyInCase_AreTheSameName()
    {
        Assert.AreEqual(0, s_comparer.Compare("Data", "DATA"));
        Assert.AreEqual(0, s_comparer.Compare("data", "DaTa"));
        Assert.AreEqual(0, s_comparer.Compare("ärger", "ÄRGER"));
        Assert.AreEqual(0, s_comparer.Compare("σα", "ΣΑ"));
        Assert.IsTrue(s_comparer.Equals("Workbook", "WORKBOOK"));
        Assert.AreEqual(s_comparer.GetHashCode("Workbook"), s_comparer.GetHashCode("WORKBOOK"));
    }

    [TestMethod]
    public void Compare_NamesOfTheSameLength_CompareTheUppercasedUnitsOrdinally()
    {
        // 'a' and 'B' are compared as 'A' and 'B'; the ordinal order of the mapped units puts '_' (0x5F) after the capitals.
        Assert.IsLessThan(0, s_comparer.Compare("a", "B"));
        Assert.IsGreaterThan(0, s_comparer.Compare("b", "A"));
        Assert.IsGreaterThan(0, s_comparer.Compare("_", "Z"));
        Assert.IsLessThan(0, s_comparer.Compare("Ab", "AC"));
    }

    [TestMethod]
    public void Compare_ControlCharacters_TakePartLikeAnyCharacter()
    {
        Assert.IsLessThan(0, s_comparer.Compare("\u0005SummaryInformation", "ASummaryInformation"));
        Assert.IsLessThan(0, s_comparer.Compare("\u0001Ole", "\u0005Ole"));
        Assert.AreEqual(0, s_comparer.Compare("\u0005Name", "\u0005NAME"));
    }

    [TestMethod]
    public void Compare_UsesTheSimpleMappingOfUnicode17()
    {
        // U+00B5 maps to U+039C, U+0131 (dotless i) to 'I', U+017F (long s) to 'S'; U+00DF has no simple uppercase mapping.
        Assert.AreEqual(0, s_comparer.Compare("µ", "Μ"));
        Assert.AreEqual(0, s_comparer.Compare("ı", "I"));
        Assert.AreEqual(0, s_comparer.Compare("ſ", "s"));
        Assert.AreNotEqual(0, s_comparer.Compare("ß", "SS"[..1]));
        Assert.AreEqual('ß', CfbNameComparer.ToUpper('ß'));
        // Characters added in recent Unicode versions: Georgian Mtavruli sets are the uppercase of the Mkhedruli letters (UCD 11).
        Assert.AreEqual('Ა', CfbNameComparer.ToUpper('ა'));
    }

    [TestMethod]
    public void Compare_SupplementaryCharacters_AreNotMappedAndCountTwice()
    {
        // Deseret small letter long I and its capital are two surrogate pairs; the pair is compared as two units that stay as they are.
        const string Small = "𐐨";
        const string Capital = "𐐀";
        Assert.AreNotEqual(0, s_comparer.Compare(Small, Capital));
        Assert.IsLessThan(0, s_comparer.Compare("a", Small));
        Assert.IsLessThan(0, s_comparer.Compare(Small, "abc"));
        Assert.AreEqual('\uD801', CfbNameComparer.ToUpper('\uD801'));
        Assert.AreEqual('\uDC28', CfbNameComparer.ToUpper('\uDC28'));
    }

    [TestMethod]
    public void Compare_Null_ComesBeforeEveryName()
    {
        Assert.AreEqual(0, s_comparer.Compare(null, null));
        Assert.IsLessThan(0, s_comparer.Compare(null, string.Empty));
        Assert.IsGreaterThan(0, s_comparer.Compare("a", null));
        Assert.IsFalse(s_comparer.Equals(null, "a"));
        Assert.AreEqual(0, s_comparer.GetHashCode(null));
    }

    [TestMethod]
    public void Compare_UnderTheTurkishCulture_StaysInvariant()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.AreEqual(0, s_comparer.Compare("i", "I"));
            Assert.AreEqual(0, s_comparer.Compare("title", "TITLE"));
            Assert.AreEqual(0, s_comparer.Compare("ı", "I"));
            Assert.AreNotEqual(0, s_comparer.Compare("ı", "İ"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void Compare_Order_IsTotalAndAntisymmetricOverASample()
    {
        string[] names = ["a", "A", "b", "aa", "AB", "ä", "Ä", "\u0005X", "", "zz", "𐐨", "ı"];
        foreach (string x in names)
        {
            foreach (string y in names)
            {
                Assert.AreEqual(-Math.Sign(s_comparer.Compare(y, x)), Math.Sign(s_comparer.Compare(x, y)), $"'{x}' and '{y}'");
            }
        }
    }

    [TestMethod]
    public void ToUpper_EveryCodeUnit_MatchesTheSimpleUppercaseMappingOfUnicodeData()
    {
        string path = Path.Combine(FindRepositoryRoot(), "eng", "unicode", "17.0.0", "UnicodeData.txt");
        char[] expected = new char[0x10000];
        for (int unit = 0; unit < expected.Length; unit++)
        {
            expected[unit] = (char)unit;
        }

        int mappings = 0;
        foreach (string line in File.ReadLines(path))
        {
            string[] fields = line.Split(';');
            int codePoint = int.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (fields[12].Length > 0 && codePoint <= 0xFFFF)
            {
                expected[codePoint] = (char)int.Parse(fields[12], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                mappings++;
            }
        }

        Assert.AreEqual(mappings, CfbUppercaseData.Sources.Length);
        Assert.AreEqual(CfbUppercaseData.Sources.Length, CfbUppercaseData.Uppercase.Length);
        Assert.AreEqual("17.0.0", CfbUppercaseData.UnicodeVersion);
        for (int unit = 0; unit < expected.Length; unit++)
        {
            Assert.AreEqual(expected[unit], CfbNameComparer.ToUpper((char)unit), $"U+{unit:X4}");
        }
    }

    [TestMethod]
    public void UppercaseData_Sources_AreAscendingForTheBinarySearch()
    {
        ReadOnlySpan<ushort> sources = CfbUppercaseData.Sources;
        for (int index = 1; index < sources.Length; index++)
        {
            Assert.IsGreaterThan(sources[index - 1], sources[index], $"entry {index}");
        }
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }
}
