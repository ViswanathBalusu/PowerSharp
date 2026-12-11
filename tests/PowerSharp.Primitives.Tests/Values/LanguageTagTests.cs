// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LanguageTagTests
{
    private const string NonCanonicalValue = "PS0412";

    [TestMethod]
    [Requirement("FR-CORE-286")]
    [DataRow("en")]
    [DataRow("EN")]
    [DataRow("en-US")]
    [DataRow("en-us")]
    [DataRow("de-DE")]
    [DataRow("zh-Hant-TW")]
    [DataRow("zh-Hans")]
    [DataRow("zh-cmn-Hans-CN")]
    [DataRow("zh-yue")]
    [DataRow("es-419")]
    [DataRow("sl-rozaj")]
    [DataRow("sl-rozaj-biske")]
    [DataRow("de-1996")]
    [DataRow("de-CH-1901")]
    [DataRow("en-a-bbb-x-a-ccc")]
    [DataRow("de-DE-u-co-phonebk")]
    [DataRow("en-u-ca-gregory-x-private")]
    [DataRow("ja-JP-u-ca-japanese")]
    [DataRow("x-whatever")]
    [DataRow("X-WHATEVER")]
    [DataRow("en-x-a")]
    [DataRow("qaa-Qaaa-QM-x-southern")]
    [DataRow("fil")]
    [DataRow("ast")]
    [DataRow("zxx")]
    [DataRow("sgn-BE-FR")]
    [DataRow("sgn-ase")]
    [DataRow("i-klingon")]
    [DataRow("I-KLINGON")]
    [DataRow("en-GB-oed")]
    [DataRow("EN-gb-OED")]
    [DataRow("art-lojban")]
    [DataRow("zh-min-nan")]
    [DataRow("no-bok")]
    [DataRow("abcdefgh")]
    [DataRow("abcd")]
    [DataRow("ab-abcdefgh")]
    public void IsWellFormed_Syntax_IsAccepted(string tag)
    {
        Assert.IsTrue(LanguageTag.IsWellFormed(tag), tag);
    }

    [TestMethod]
    [Requirement("FR-CORE-286")]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("e")]
    [DataRow("en_US")]
    [DataRow("en-")]
    [DataRow("-en")]
    [DataRow("en--US")]
    [DataRow(" en-US")]
    [DataRow("en-US ")]
    [DataRow("en US")]
    [DataRow("0409")]
    [DataRow("1033")]
    [DataRow("0x0409")]
    [DataRow("123")]
    [DataRow("en-US-US")]
    [DataRow("en-Latn-Latn")]
    [DataRow("en-US-Latn")]
    [DataRow("abcdefghi")]
    [DataRow("en-abcdefghi")]
    [DataRow("en-a")]
    [DataRow("en-a-b")]
    [DataRow("en-a-x-b")]
    [DataRow("en-x")]
    [DataRow("en-x-")]
    [DataRow("x")]
    [DataRow("x-")]
    [DataRow("x-abcdefghi")]
    [DataRow("a-bb")]
    [DataRow("en-abc-def-ghi-jkl")]
    [DataRow("abcd-abc")]
    [DataRow("abcde-abc")]
    [DataRow("en-1")]
    [DataRow("en-12")]
    [DataRow("en-1234567890")]
    [DataRow("en-é")]
    [DataRow("еn")]
    [DataRow("en-٠١٢")]
    [DataRow("i-unknown")]
    [DataRow("i")]
    [DataRow("sgn-BE-DE")]
    [DataRow("en*")]
    public void IsWellFormed_Violations_AreRejected(string tag)
    {
        Assert.IsFalse(LanguageTag.IsWellFormed(tag), tag);
    }

    [TestMethod]
    [Requirement("FR-CORE-286")]
    public void IsWellFormed_DoesNotConsultTheRegistry()
    {
        Assert.IsTrue(LanguageTag.IsWellFormed("xx-YY"));
        Assert.IsTrue(LanguageTag.IsWellFormed("qq-Zzzz-ZZ-abcde"));

        // Duplicate variants and singletons make a tag invalid, not ill-formed.
        Assert.IsTrue(LanguageTag.IsWellFormed("de-1996-1996"));
        Assert.IsTrue(LanguageTag.IsWellFormed("en-a-bb-a-cc"));
    }

    [TestMethod]
    [Requirement("FR-CORE-286")]
    public void IsWellFormed_UnderTurkishCulture_IsCultureInvariant()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            Assert.IsTrue(LanguageTag.IsWellFormed("I-KLINGON"));
            Assert.IsTrue(LanguageTag.IsWellFormed("TR-TR"));
            Assert.IsFalse(LanguageTag.IsWellFormed("İ-klingon"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-286")]
    [DataRow("en-US")]
    [DataRow("EN-us")]
    [DataRow("zh-Hant-TW")]
    [DataRow("x-private")]
    [DataRow("i-klingon")]
    public void ParseLanguage_WellFormed_IsOkAndVerbatim(string text)
    {
        ValueParseResult<string> result = OoxmlValues.ParseLanguage(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.IsNull(result.DiagnosticCode);
        Assert.AreEqual(text, result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-286")]
    [DataRow("0409")]
    [DataRow("en_US")]
    [DataRow(" en-US")]
    [DataRow("en-US\n")]
    [DataRow("English_US")]
    [DataRow(" ")]
    [DataRow("еn")]
    public void ParseLanguage_IllFormed_IsKeptVerbatimAsNonCanonical(string text)
    {
        ValueParseResult<string> result = OoxmlValues.ParseLanguage(text);

        Assert.AreEqual(ValueParseStatus.NonCanonical, result.Status, text);
        Assert.AreEqual(NonCanonicalValue, result.DiagnosticCode, text);
        Assert.AreEqual(text, result.Value);
        Assert.IsTrue(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-286")]
    [Requirement("FR-CORE-240")]
    public void ParseLanguage_EmptyText_IsEmpty()
    {
        ValueParseResult<string> result = OoxmlValues.ParseLanguage(ReadOnlySpan<char>.Empty);

        Assert.AreEqual(ValueParseStatus.Empty, result.Status);
        Assert.IsNull(result.DiagnosticCode);
        Assert.IsFalse(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-286")]
    public void IsWellFormed_RandomText_NeverThrowsAndAgreesWithParseLanguage()
    {
        const string Alphabet = "abxXzZ019-_ é";
        Random random = TestRandom.Create();
        char[] buffer = new char[20];

        for (int sample = 0; sample < 50_000; sample++)
        {
            int length = random.Next(0, buffer.Length);
            for (int i = 0; i < length; i++)
            {
                buffer[i] = Alphabet[random.Next(Alphabet.Length)];
            }

            ReadOnlySpan<char> text = buffer.AsSpan(0, length);
            ValueParseResult<string> result = OoxmlValues.ParseLanguage(text);

            if (length == 0)
            {
                Assert.AreEqual(ValueParseStatus.Empty, result.Status);
            }
            else
            {
                Assert.AreEqual(LanguageTag.IsWellFormed(text) ? ValueParseStatus.Ok : ValueParseStatus.NonCanonical, result.Status, text.ToString());
            }
        }
    }
}
