// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Tokenizer;

/// <summary>
/// Tests of the character reference states of <see cref="HtmlTokenizer"/> and of <see cref="CharacterReferences"/> (T31.24.02, FR-IMP-343, FR-IMP-344): the
/// longest-match rule of 13.2.5.78, the attribute-value rule, the ambiguous ampersand, and every replacement of the numeric character reference end state. The
/// expected characters come from the named character reference table and the numeric replacement table of the WHATWG HTML Living Standard.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-343")]
[Requirement("FR-IMP-344")]
public sealed class CharacterReferenceTests
{
    private static (string Text, string Errors) Text(string input)
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var errors = new List<HtmlParseErrorEntry>();
        var tokenizer = new HtmlTokenizer(input, HtmlImportLimits.Default, guard, errors);
        var text = new StringBuilder();
        for (HtmlToken token = tokenizer.Next(); token.Kind != HtmlTokenKind.EndOfFile; token = tokenizer.Next())
        {
            Assert.AreEqual(HtmlTokenKind.Character, token.Kind);
            text.Append(token.Data);
        }

        return (text.ToString(), string.Join(",", errors.Select(static e => e.Error.ToString())));
    }

    private static (string Value, string Errors) AttributeValue(string tag)
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var errors = new List<HtmlParseErrorEntry>();
        var tokenizer = new HtmlTokenizer(tag, HtmlImportLimits.Default, guard, errors);
        HtmlToken token = tokenizer.Next();
        Assert.AreEqual(HtmlTokenKind.StartTag, token.Kind);
        return (token.Attributes.Single().Value, string.Join(",", errors.Select(static e => e.Error.ToString())));
    }

    // ------------------------------------------------------------------ named references in text

    [TestMethod]
    [DataRow("&amp;&lt;&gt;&quot;&apos;", "&<>\"'", "")]
    [DataRow("a&nbsp;b", "a\u00A0b", "")]
    [DataRow("&ampx", "&x", "MissingSemicolonAfterCharacterReference")]
    [DataRow("&AMP", "&", "MissingSemicolonAfterCharacterReference")]
    [DataRow("&notit;", "\u00ACit;", "MissingSemicolonAfterCharacterReference")]
    [DataRow("&notin;", "\u2209", "")]
    [DataRow("&notin", "\u00ACin", "MissingSemicolonAfterCharacterReference")]
    [DataRow("&NotEqualTilde;", "\u2242\u0338", "")]
    [DataRow("&CounterClockwiseContourIntegral;", "\u2233", "")]
    [DataRow("&fjlig;", "fj", "")]
    [DataRow("&Afr;", "\U0001D504", "")]
    [DataRow("&xyz;", "&xyz;", "UnknownNamedCharacterReference")]
    [DataRow("&xyz", "&xyz", "")]
    [DataRow("&xyz=", "&xyz=", "")]
    [DataRow("&;", "&;", "")]
    [DataRow("& b", "& b", "")]
    [DataRow("&", "&", "")]
    [DataRow("&&amp;", "&&", "")]
    [DataRow("&Amp;", "&Amp;", "UnknownNamedCharacterReference")]
    [DataRow("&aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa;", "&aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa;", "UnknownNamedCharacterReference")]
    public void Named_InText(string input, string expected, string errors)
    {
        (string text, string actualErrors) = Text(input);

        Assert.AreEqual(expected, text);
        Assert.AreEqual(errors, actualErrors);
    }

    [TestMethod]
    public void Named_InRcdata_IsResolved()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new HtmlTokenizer("<title>&lt;&copy</title>", HtmlImportLimits.Default, guard);

        Assert.AreEqual("title", tokenizer.Next().Name);
        Assert.AreEqual("<\u00A9", tokenizer.Next().Data);
    }

    // ------------------------------------------------------------------ named references in attribute values (FR-IMP-343)

    [TestMethod]
    [DataRow("<a href=\"?a=1&amp;b=2&copy=3&copyx&copy;\">", "?a=1&b=2&copy=3&copyx\u00A9", "")]
    [DataRow("<a title=\"&copy \">", "\u00A9 ", "MissingSemicolonAfterCharacterReference")]
    [DataRow("<a title='&copy.'>", "\u00A9.", "MissingSemicolonAfterCharacterReference")]
    [DataRow("<a title=&copy>", "\u00A9", "MissingSemicolonAfterCharacterReference")]
    [DataRow("<a title=&lt;c>", "<c", "")]
    [DataRow("<a title=\"&notit;\">", "&notit;", "")]
    [DataRow("<a title=\"&xyz;\">", "&xyz;", "UnknownNamedCharacterReference")]
    [DataRow("<a title=\"&xyz\">", "&xyz", "")]
    [DataRow("<a title='&#65;&#x42'>", "AB", "MissingSemicolonAfterCharacterReference")]
    [DataRow("<a title=\"&\">", "&", "")]
    public void Named_InAttributeValues(string tag, string expected, string errors)
    {
        (string value, string actualErrors) = AttributeValue(tag);

        Assert.AreEqual(expected, value);
        Assert.AreEqual(errors, actualErrors);
    }

    // ------------------------------------------------------------------ numeric references

    [TestMethod]
    [DataRow("&#65;", "A", "")]
    [DataRow("&#x41;", "A", "")]
    [DataRow("&#X61;", "a", "")]
    [DataRow("&#x4a;&#x4A;", "JJ", "")]
    [DataRow("&#65", "A", "MissingSemicolonAfterCharacterReference")]
    [DataRow("&#65x", "Ax", "MissingSemicolonAfterCharacterReference")]
    [DataRow("&#65\r\nx", "A\nx", "MissingSemicolonAfterCharacterReference")]
    [DataRow("&#x1F600;", "\U0001F600", "")]
    [DataRow("&#9;&#10;&#32;", "\t\n ", "")]
    [DataRow("&#0;", "\uFFFD", "NullCharacterReference")]
    [DataRow("&#xD800;", "\uFFFD", "SurrogateCharacterReference")]
    [DataRow("&#xDFFF;", "\uFFFD", "SurrogateCharacterReference")]
    [DataRow("&#x110000;", "\uFFFD", "CharacterReferenceOutsideUnicodeRange")]
    [DataRow("&#99999999999999999999999;", "\uFFFD", "CharacterReferenceOutsideUnicodeRange")]
    [DataRow("&#xFFFFFFFFFFFFFFFFF;", "\uFFFD", "CharacterReferenceOutsideUnicodeRange")]
    [DataRow("&#x10FFFF;", "\U0010FFFF", "NoncharacterCharacterReference")]
    [DataRow("&#xFDD0;", "\uFDD0", "NoncharacterCharacterReference")]
    [DataRow("&#xFFFE;", "\uFFFE", "NoncharacterCharacterReference")]
    [DataRow("&#13;", "\r", "ControlCharacterReference")]
    [DataRow("&#1;", "\u0001", "ControlCharacterReference")]
    [DataRow("&#x7F;", "\u007F", "ControlCharacterReference")]
    [DataRow("&#x81;", "\u0081", "ControlCharacterReference")]
    [DataRow("&#xA0;", "\u00A0", "")]
    [DataRow("&#", "&#", "AbsenceOfDigitsInNumericCharacterReference")]
    [DataRow("&#;", "&#;", "AbsenceOfDigitsInNumericCharacterReference")]
    [DataRow("&#x", "&#x", "AbsenceOfDigitsInNumericCharacterReference")]
    [DataRow("&#xg;", "&#xg;", "AbsenceOfDigitsInNumericCharacterReference")]
    [DataRow("&#X;", "&#X;", "AbsenceOfDigitsInNumericCharacterReference")]
    [DataRow("&#a;", "&#a;", "AbsenceOfDigitsInNumericCharacterReference")]
    public void Numeric_InText(string input, string expected, string errors)
    {
        (string text, string actualErrors) = Text(input);

        Assert.AreEqual(expected, text);
        Assert.AreEqual(errors, actualErrors);
    }

    // The table of 13.2.5.84: the numbers 0x80 to 0x9F that map to windows-1252 characters.
    [TestMethod]
    [DataRow(0x80, 0x20AC)]
    [DataRow(0x82, 0x201A)]
    [DataRow(0x83, 0x0192)]
    [DataRow(0x84, 0x201E)]
    [DataRow(0x85, 0x2026)]
    [DataRow(0x86, 0x2020)]
    [DataRow(0x87, 0x2021)]
    [DataRow(0x88, 0x02C6)]
    [DataRow(0x89, 0x2030)]
    [DataRow(0x8A, 0x0160)]
    [DataRow(0x8B, 0x2039)]
    [DataRow(0x8C, 0x0152)]
    [DataRow(0x8E, 0x017D)]
    [DataRow(0x91, 0x2018)]
    [DataRow(0x92, 0x2019)]
    [DataRow(0x93, 0x201C)]
    [DataRow(0x94, 0x201D)]
    [DataRow(0x95, 0x2022)]
    [DataRow(0x96, 0x2013)]
    [DataRow(0x97, 0x2014)]
    [DataRow(0x98, 0x02DC)]
    [DataRow(0x99, 0x2122)]
    [DataRow(0x9A, 0x0161)]
    [DataRow(0x9B, 0x203A)]
    [DataRow(0x9C, 0x0153)]
    [DataRow(0x9E, 0x017E)]
    [DataRow(0x9F, 0x0178)]
    public void Numeric_C1Numbers_MapThroughTheWindows1252Table(int number, int expected)
    {
        (string text, string errors) = Text("&#" + number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";");

        Assert.AreEqual(((char)expected).ToString(), text);
        Assert.AreEqual("ControlCharacterReference", errors);
    }

    [TestMethod]
    public void Numeric_C1NumbersWithoutARow_StayAsTheyAre()
    {
        foreach (int number in new[] { 0x81, 0x8D, 0x8F, 0x90, 0x9D })
        {
            Assert.AreEqual(number, CharacterReferences.ResolveNumeric(number, out HtmlParseError error));
            Assert.AreEqual(HtmlParseError.ControlCharacterReference, error);
        }
    }

    [TestMethod]
    public void ResolveNumeric_OrdinaryCharacters_HaveNoError()
    {
        foreach (int number in new[] { 0x09, 0x0A, 0x0C, 0x20, 0x41, 0xA0, 0xFFFD, 0x1F600 })
        {
            Assert.AreEqual(number, CharacterReferences.ResolveNumeric(number, out HtmlParseError error));
            Assert.AreEqual(HtmlParseError.None, error);
        }
    }

    [TestMethod]
    public void ResolveNumeric_Noncharacters_OfEveryPlane()
    {
        for (int plane = 0; plane <= 0x10; plane++)
        {
            int last = (plane << 16) | 0xFFFF;
            Assert.IsTrue(CharacterReferences.IsNoncharacter(last));
            Assert.IsTrue(CharacterReferences.IsNoncharacter(last - 1));
            Assert.IsFalse(CharacterReferences.IsNoncharacter(last - 2));
        }

        Assert.IsTrue(CharacterReferences.IsNoncharacter(0xFDD0));
        Assert.IsTrue(CharacterReferences.IsNoncharacter(0xFDEF));
        Assert.IsFalse(CharacterReferences.IsNoncharacter(0xFDCF));
        Assert.IsFalse(CharacterReferences.IsNoncharacter(0xFDF0));
    }

    // ------------------------------------------------------------------ the table

    [TestMethod]
    public void Table_HasEveryNameOfTheStandard()
    {
        Assert.AreEqual(2231, NamedEntities.Count);
        Assert.AreEqual(32, NamedEntities.MaxNameLength);
        int withSemicolon = 0;
        for (int i = 0; i < NamedEntities.Count; i++)
        {
            if (NamedEntities.GetName(i).EndsWith(';'))
            {
                withSemicolon++;
            }
        }

        Assert.AreEqual(2125, withSemicolon);
    }

    [TestMethod]
    public void TryMatchNamed_PrefersTheLongestName()
    {
        Assert.IsTrue(CharacterReferences.TryMatchNamed("notin;x", out int length, out ReadOnlySpan<char> value));
        Assert.AreEqual(6, length);
        Assert.AreEqual("\u2209", value.ToString());

        Assert.IsTrue(CharacterReferences.TryMatchNamed("notinx", out length, out value));
        Assert.AreEqual(3, length);
        Assert.AreEqual("\u00AC", value.ToString());

        Assert.IsTrue(CharacterReferences.TryMatchNamed("lt", out length, out value));
        Assert.AreEqual(2, length);
        Assert.AreEqual("<", value.ToString());

        Assert.IsFalse(CharacterReferences.TryMatchNamed("qq;", out length, out _));
        Assert.AreEqual(0, length);
        Assert.IsFalse(CharacterReferences.TryMatchNamed(string.Empty, out _, out _));
    }
}
