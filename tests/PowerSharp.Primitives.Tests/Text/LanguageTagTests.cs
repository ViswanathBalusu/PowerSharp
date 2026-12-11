// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Text;

/// <summary>
/// The well-formedness check as the text model uses it (T11.09.01, FR-TXT-210): the example tags of RFC 5646 appendix A, the 26
/// grandfathered tags of section 2.2.8 and the boundaries of each part of the grammar. The general syntax tests are in
/// <c>Values/LanguageTagTests.cs</c> (T04.05.08, FR-CORE-286).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-210")]
public sealed class LanguageTagTests
{
    // RFC 5646 appendix A, "Examples of Language Tags (Informative)": the valid tags.
    [TestMethod]
    [DataRow("de")]
    [DataRow("fr")]
    [DataRow("ja")]
    [DataRow("i-enochian")]
    [DataRow("zh-Hant")]
    [DataRow("zh-Hans")]
    [DataRow("sr-Cyrl")]
    [DataRow("sr-Latn")]
    [DataRow("zh-cmn-Hans-CN")]
    [DataRow("cmn-Hans-CN")]
    [DataRow("zh-yue-HK")]
    [DataRow("yue-HK")]
    [DataRow("zh-Hans-CN")]
    [DataRow("sr-Latn-RS")]
    [DataRow("sl-rozaj")]
    [DataRow("sl-rozaj-biske")]
    [DataRow("sl-nedis")]
    [DataRow("de-CH-1901")]
    [DataRow("sl-IT-nedis")]
    [DataRow("hy-Latn-IT-arevela")]
    [DataRow("de-DE")]
    [DataRow("en-US")]
    [DataRow("es-419")]
    [DataRow("de-CH-x-phonebk")]
    [DataRow("az-Arab-x-AZE-derbend")]
    [DataRow("x-whatever")]
    [DataRow("qaa-Qaaa-QM-x-southern")]
    [DataRow("de-Qaaa")]
    [DataRow("sr-Latn-QM")]
    [DataRow("sr-Qaaa-RS")]
    [DataRow("en-US-u-islamcal")]
    [DataRow("zh-CN-a-myext-x-private")]
    [DataRow("en-a-myext-b-another")]
    public void IsWellFormed_AppendixAValidExamples_AreAccepted(string tag)
    {
        Assert.IsTrue(LanguageTag.IsWellFormed(tag), tag);
    }

    // RFC 5646 appendix A, "Some Invalid Tags". The first two break the syntax; the third repeats a singleton, which makes it invalid
    // by section 2.2.5 but leaves it well-formed, and the registry is not consulted here.
    [TestMethod]
    [DataRow("de-419-DE")]
    [DataRow("a-DE")]
    public void IsWellFormed_AppendixAIllFormedExamples_AreRejected(string tag)
    {
        Assert.IsFalse(LanguageTag.IsWellFormed(tag), tag);
    }

    [TestMethod]
    public void IsWellFormed_AppendixARepeatedSingleton_IsInvalidButWellFormed()
    {
        Assert.IsTrue(LanguageTag.IsWellFormed("ar-a-aaa-b-bbb-a-ccc"));
    }

    // RFC 5646 section 2.2.8: the 17 irregular and the 9 regular grandfathered tags, in the case of the registry and in other case.
    [TestMethod]
    [DataRow("en-GB-oed")]
    [DataRow("i-ami")]
    [DataRow("i-bnn")]
    [DataRow("i-default")]
    [DataRow("i-enochian")]
    [DataRow("i-hak")]
    [DataRow("i-klingon")]
    [DataRow("i-lux")]
    [DataRow("i-mingo")]
    [DataRow("i-navajo")]
    [DataRow("i-pwn")]
    [DataRow("i-tao")]
    [DataRow("i-tay")]
    [DataRow("i-tsu")]
    [DataRow("sgn-BE-FR")]
    [DataRow("sgn-BE-NL")]
    [DataRow("sgn-CH-DE")]
    [DataRow("art-lojban")]
    [DataRow("cel-gaulish")]
    [DataRow("no-bok")]
    [DataRow("no-nyn")]
    [DataRow("zh-guoyu")]
    [DataRow("zh-hakka")]
    [DataRow("zh-min")]
    [DataRow("zh-min-nan")]
    [DataRow("zh-xiang")]
    public void IsWellFormed_GrandfatheredTags_AreAcceptedInAnyCase(string tag)
    {
        Assert.IsTrue(LanguageTag.IsWellFormed(tag), tag);
        Assert.IsTrue(LanguageTag.IsWellFormed(tag.ToUpperInvariant()), tag.ToUpperInvariant());
        Assert.IsTrue(LanguageTag.IsWellFormed(tag.ToLowerInvariant()), tag.ToLowerInvariant());
    }

    [TestMethod]
    [DataRow("i-unknown")]
    [DataRow("i-klingon-x")]
    [DataRow("i-klingon-us")]
    [DataRow("en-GB-oed-x")]
    [DataRow("en-GB-oe")]
    [DataRow("sgn-BE-DE")]
    public void IsWellFormed_NearMissesOfGrandfatheredTags_AreRejected(string tag)
    {
        Assert.IsFalse(LanguageTag.IsWellFormed(tag), tag);
    }

    // Language: 2*3ALPHA ["-" extlang] / 4ALPHA / 5*8ALPHA; extlang = 3ALPHA *2("-" 3ALPHA).
    [TestMethod]
    [DataRow("en", true)]
    [DataRow("fil", true)]
    [DataRow("e", false)]
    [DataRow("1", false)]
    [DataRow("e1", false)]
    [DataRow("abcd", true)]
    [DataRow("abcde", true)]
    [DataRow("abcdefgh", true)]
    [DataRow("abcdefghi", false)]
    [DataRow("zh-cmn", true)]
    [DataRow("zh-cmn-yue", true)]
    [DataRow("zh-cmn-yue-wuu", true)]
    [DataRow("zh-cmn-yue-wuu-hak", false)]
    [DataRow("abcd-cmn", false)]
    [DataRow("abcde-cmn", false)]
    [DataRow("zh-cm", true)] // Two letters are a region.
    [DataRow("zh-c1n", false)]
    public void IsWellFormed_LanguageAndExtlang_FollowTheGrammar(string tag, bool expected)
    {
        Assert.AreEqual(expected, LanguageTag.IsWellFormed(tag), tag);
    }

    // Script = 4ALPHA; region = 2ALPHA / 3DIGIT; they come once each and in that order.
    [TestMethod]
    [DataRow("en-Latn", true)]
    [DataRow("en-Lat", true)] // Three letters are an extlang here.
    [DataRow("en-Latn-US", true)]
    [DataRow("en-Latn-419", true)]
    [DataRow("en-US-Latn", false)]
    [DataRow("en-Latn-Cyrl", false)]
    [DataRow("en-US-GB", false)]
    [DataRow("en-419-US", false)]
    [DataRow("en-4190", true)] // Four characters that start with a digit are a variant.
    [DataRow("en-41", false)]
    [DataRow("en-1", false)]
    [DataRow("en-L4tn", false)]
    public void IsWellFormed_ScriptAndRegion_FollowTheGrammar(string tag, bool expected)
    {
        Assert.AreEqual(expected, LanguageTag.IsWellFormed(tag), tag);
    }

    // Variant = 5*8alphanum / (DIGIT 3alphanum).
    [TestMethod]
    [DataRow("de-1996", true)]
    [DataRow("de-1abc", true)]
    [DataRow("de-a996", false)]
    [DataRow("de-abcde", true)]
    [DataRow("de-a1b2c3d4", true)]
    [DataRow("de-abcdefghi", false)]
    [DataRow("de-DE-1996", true)]
    [DataRow("de-Latn-DE-1996", true)]
    [DataRow("de-1996-1901", true)]
    [DataRow("de-1996-DE", false)]
    [DataRow("de-abcd", true)] // Four letters are a script.
    [DataRow("de-DE-abcd", false)]
    public void IsWellFormed_Variants_FollowTheGrammar(string tag, bool expected)
    {
        Assert.AreEqual(expected, LanguageTag.IsWellFormed(tag), tag);
    }

    // Extension = singleton 1*("-" (2*8alphanum)); privateuse = "x" 1*("-" (1*8alphanum)).
    [TestMethod]
    [DataRow("en-a-bb", true)]
    [DataRow("en-a-b", false)]
    [DataRow("en-a", false)]
    [DataRow("en-a-", false)]
    [DataRow("en-0-ab", true)]
    [DataRow("en-w-ab", true)]
    [DataRow("en-y-ab", true)]
    [DataRow("en-z-ab", true)]
    [DataRow("en-a-12345678", true)]
    [DataRow("en-a-123456789", false)]
    [DataRow("en-a-bb-cc-dd", true)]
    [DataRow("en-a-bb-c-dd", true)]
    [DataRow("en-a-bb-x-p", true)]
    [DataRow("en-a-bb-x-p-q-r", true)]
    [DataRow("en-a-bb-x", false)]
    [DataRow("en-x-a-bb-12345678", true)]
    [DataRow("en-x-a-123456789", false)]
    [DataRow("en-x-a-x-b", true)] // After x every subtag is private use, 'x' included.
    [DataRow("en-x-a-b-c-d", true)]
    [DataRow("x-a", true)]
    [DataRow("x-12345678", true)]
    [DataRow("x", false)]
    [DataRow("x-x", true)]
    [DataRow("x-a-", false)]
    [DataRow("X-A", true)]
    public void IsWellFormed_ExtensionsAndPrivateUse_FollowTheGrammar(string tag, bool expected)
    {
        Assert.AreEqual(expected, LanguageTag.IsWellFormed(tag), tag);
    }

    // Everything that is not ASCII letter, digit or hyphen, and the shapes of a malformed separator.
    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("-")]
    [DataRow("--")]
    [DataRow("-en")]
    [DataRow("en-")]
    [DataRow("en--US")]
    [DataRow("en_US")]
    [DataRow("en US")]
    [DataRow(" en")]
    [DataRow("en ")]
    [DataRow("en\n")]
    [DataRow("en\0")]
    [DataRow("en-US,de-DE")]
    [DataRow("en-US;q=0.8")]
    [DataRow("*")]
    [DataRow("0409")]
    [DataRow("0x0409")]
    [DataRow("1033")]
    [DataRow("ｅｎ")]
    [DataRow("en-😀")]
    [DataRow("en-\uD83D")]
    public void IsWellFormed_BadCharactersAndSeparators_AreRejected(string tag)
    {
        Assert.IsFalse(LanguageTag.IsWellFormed(tag), tag);
    }

    [TestMethod]
    public void IsWellFormed_Null_IsNotWellFormed()
    {
        Assert.IsFalse(LanguageTag.IsWellFormed(default(string)));
    }
}
