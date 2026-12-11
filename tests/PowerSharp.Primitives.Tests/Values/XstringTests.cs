// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XstringTests
{
    [TestMethod]
    [Requirement("FR-CORE-285")]
    [DataRow("_x0041_", "A")]
    [DataRow("_x0061_", "a")]
    [DataRow("_x00e9_", "é")]
    [DataRow("_x00E9_", "é")]
    [DataRow("_x20AC_", "€")]
    [DataRow("_x20ac_", "€")]
    [DataRow("a_x0020_b", "a b")]
    [DataRow("_x0041__x0042_", "AB")]
    [DataRow("_x005F_", "_")]
    [DataRow("_x000D__x000A_", "\r\n")]
    [DataRow("_x0001_", "\u0001")]
    [DataRow("_x0000_", "\0")]
    [DataRow("_x001F_x", "\u001Fx")]
    [DataRow("_xFFFE__xFFFF_", "￾￿")]
    public void DecodeXstring_Escapes_BecomeTheirCodeUnit(string text, string expected)
    {
        ValueParseResult<string> result = OoxmlValues.DecodeXstring(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.IsNull(result.DiagnosticCode, text);
        Assert.AreEqual(expected, result.Value, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [DataRow("_x005F_x0041_", "_x0041_")]
    [DataRow("_x005F__x005F_", "__")]
    [DataRow("_x005F_x005F_", "_x005F_")]
    [DataRow("__x0041_", "_A")]
    [DataRow("___x0041_", "__A")]
    [DataRow("_x0041_x0042_", "Ax0042_")]
    public void DecodeXstring_IsASinglePass_NeverDecodesItsOwnOutput(string text, string expected)
    {
        Assert.AreEqual(expected, OoxmlValues.DecodeXstring(text).Value, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [DataRow("_x41_")]
    [DataRow("_x00G1_")]
    [DataRow("_x0041")]
    [DataRow("_x0041x")]
    [DataRow("_X0041_")]
    [DataRow("x0041_")]
    [DataRow("_0041_")]
    [DataRow("_x 041_")]
    [DataRow("_x00410_")]
    [DataRow("_x0041 _")]
    [DataRow("_xFFFFFFFF_")]
    [DataRow("_")]
    [DataRow("__")]
    [DataRow("_x")]
    [DataRow("_x00")]
    [DataRow("plain text with _ underscores_")]
    [DataRow("٠١")]
    [DataRow("_x٠١٢٣_")]
    public void DecodeXstring_NotAnEscape_StaysLiteralAndOk(string text)
    {
        ValueParseResult<string> result = OoxmlValues.DecodeXstring(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.IsNull(result.DiagnosticCode, text);
        Assert.AreEqual(text, result.Value, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    public void DecodeXstring_Surrogates_AreKeptAsDecoded()
    {
        Assert.AreEqual("\U0001F600", OoxmlValues.DecodeXstring("_xD83D__xDE00_").Value);
        Assert.AreEqual("\uD83D", OoxmlValues.DecodeXstring("_xD83D_").Value);
        Assert.AreEqual("\uDE00", OoxmlValues.DecodeXstring("_xDE00_").Value);
        Assert.AreEqual("\uDE00\uD83D", OoxmlValues.DecodeXstring("_xDE00__xD83D_").Value);
        Assert.AreEqual("\U0001F600", OoxmlValues.DecodeXstring("\U0001F600").Value);
        Assert.AreEqual("\uD83D\uD83D", OoxmlValues.DecodeXstring("\uD83D_xD83D_").Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [Requirement("FR-CORE-240")]
    public void DecodeXstring_EmptyText_IsAnOkEmptyString()
    {
        ValueParseResult<string> decoded = OoxmlValues.DecodeXstring(ReadOnlySpan<char>.Empty);

        Assert.AreEqual(ValueParseStatus.Ok, decoded.Status);
        Assert.AreEqual(string.Empty, decoded.Value);
        Assert.AreEqual(string.Empty, OoxmlValues.EncodeXstring(ReadOnlySpan<char>.Empty));
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    public void DecodeXstring_WhitespaceIsPreserved()
    {
        Assert.AreEqual("  a \t\r\n b  ", OoxmlValues.DecodeXstring("  a \t\r\n b  ").Value);
        Assert.AreEqual(" A ", OoxmlValues.DecodeXstring(" _x0041_ ").Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [DataRow("\u0000", "_x0000_")]
    [DataRow("\u0001", "_x0001_")]
    [DataRow("\u0008", "_x0008_")]
    [DataRow("\u000B", "_x000B_")]
    [DataRow("\u000C", "_x000C_")]
    [DataRow("\u000E", "_x000E_")]
    [DataRow("\u001F", "_x001F_")]
    [DataRow("￾", "_xFFFE_")]
    [DataRow("￿", "_xFFFF_")]
    [DataRow("a\u0001b", "a_x0001_b")]
    [DataRow("\u0001\u0002", "_x0001__x0002_")]
    public void EncodeXstring_CharactersXmlDoesNotAllow_AreEscapedWithUpperCaseHex(string text, string expected)
    {
        Assert.AreEqual(expected, OoxmlValues.EncodeXstring(text), text);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [DataRow("\t\n\r")]
    [DataRow("plain text")]
    [DataRow(" ")]
    [DataRow(" \u007F\u0080\u009F")]
    [DataRow("café € �  �")]
    [DataRow("\U0001F600")]
    [DataRow("\U0001F600\U0010FFFF\U00010000")]
    [DataRow("a_b_c")]
    [DataRow("_x")]
    [DataRow("_x00")]
    [DataRow("_x41_")]
    [DataRow("_xZZZZ_")]
    [DataRow("_X0041_")]
    [DataRow("x0041_")]
    public void EncodeXstring_AllowedText_IsUnchanged(string text)
    {
        Assert.AreEqual(text, OoxmlValues.EncodeXstring(text), text);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [DataRow("_x005F_", "_x005F_x005F_")]
    [DataRow("_x0041_", "_x005F_x0041_")]
    [DataRow("_x00e9_", "_x005F_x00e9_")]
    [DataRow("a_x0041_b", "a_x005F_x0041_b")]
    [DataRow("_x0041__x0042_", "_x005F_x0041__x005F_x0042_")]
    [DataRow("_x0041_x0041_", "_x005F_x0041_x005F_x0041_")]
    [DataRow("__x0041_", "__x005F_x0041_")]
    [DataRow("_x0041", "_x0041")]
    [DataRow("_x0041\u0001", "_x005F_x0041_x0001_")]
    [DataRow("_x0041\U0001F600", "_x0041\U0001F600")]
    [DataRow("_x0041\t", "_x0041\t")]
    [DataRow("\u0001x0041_", "_x0001_x0041_")]
    public void EncodeXstring_TextThatLooksLikeAnEscape_WritesTheUnderscoreAsX005F(string text, string expected)
    {
        string encoded = OoxmlValues.EncodeXstring(text);

        Assert.AreEqual(expected, encoded, text);
        Assert.AreEqual(text, OoxmlValues.DecodeXstring(encoded).Value, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    public void EncodeXstring_LoneSurrogateAtTheBoundaries_IsEscaped()
    {
        // Built in code: an attribute argument cannot hold a lone surrogate (it is stored as UTF-8).
        Assert.AreEqual("_xD800_", OoxmlValues.EncodeXstring(new string((char)0xD800, 1)));
        Assert.AreEqual("_xDBFF_", OoxmlValues.EncodeXstring(new string((char)0xDBFF, 1)));
        Assert.AreEqual("_xDC00_", OoxmlValues.EncodeXstring(new string((char)0xDC00, 1)));
        Assert.AreEqual("_xDFFF_", OoxmlValues.EncodeXstring(new string((char)0xDFFF, 1)));
        Assert.AreEqual("_x005F_x0041_xD800_", OoxmlValues.EncodeXstring("_x0041" + (char)0xD800));
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    public void EncodeXstring_SurrogatePairsStayAndLoneSurrogatesAreEscaped()
    {
        Assert.AreEqual("\U0001F600", OoxmlValues.EncodeXstring("\U0001F600"));
        Assert.AreEqual("_xD83D_a", OoxmlValues.EncodeXstring("\uD83Da"));
        Assert.AreEqual("a_xDE00_", OoxmlValues.EncodeXstring("a\uDE00"));
        Assert.AreEqual("_xDE00__xD83D_", OoxmlValues.EncodeXstring("\uDE00\uD83D"));
        Assert.AreEqual("_xD83D__xD83D_", OoxmlValues.EncodeXstring("\uD83D\uD83D"));
        Assert.AreEqual("\U0001F600_xDE00_", OoxmlValues.EncodeXstring("\U0001F600\uDE00"));
        Assert.AreEqual("_xD83D_", OoxmlValues.EncodeXstring("\uD83D"));
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [Requirement("SR-CORE-046")]
    public void EncodeXstring_LongText_UsesTheSameRules()
    {
        string text = string.Concat(Enumerable.Repeat("ab_x0041_\u0001\uD83D\U0001F600", 200));
        StringBuilder expected = new();
        for (int i = 0; i < 200; i++)
        {
            expected.Append("ab_x005F_x0041__x0001__xD83D_\U0001F600");
        }

        string encoded = OoxmlValues.EncodeXstring(text);

        Assert.AreEqual(expected.ToString(), encoded);
        Assert.AreEqual(text, OoxmlValues.DecodeXstring(encoded).Value);
        Assert.AreEqual(text, OoxmlValues.DecodeXstring(OoxmlValues.EncodeXstring(text)).Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    public void DecodeXstring_LongText_DecodesEveryEscape()
    {
        string escaped = string.Concat(Enumerable.Repeat("_x0041_b_x005F_", 300));
        string expected = string.Concat(Enumerable.Repeat("Ab_", 300));

        Assert.AreEqual(expected, OoxmlValues.DecodeXstring(escaped).Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [Requirement("SR-CORE-046")]
    public void EncodeXstring_RandomText_RoundTripsAndIsValidXml()
    {
        // An alphabet of the characters that matter: the escape pieces, hex digits of both cases, controls, surrogates.
        string[] pieces =
        [
            "_", "_", "_", "x", "x", "X", "0", "0", "4", "1", "A", "f", "F", "g", " ", "a", "\u0001", "\u001F", "\t", "\r", "\n", "￾", "￿",
            "\uD83D", "\uDE00", "\U0001F600", "é", "€", "_x0041_", "_x005F_", "_x0001_", "_xD83D_",
        ];
        Random random = TestRandom.Create();
        StringBuilder builder = new();

        for (int sample = 0; sample < 30_000; sample++)
        {
            builder.Clear();
            int count = random.Next(0, 24);
            for (int i = 0; i < count; i++)
            {
                builder.Append(pieces[random.Next(pieces.Length)]);
            }

            string text = builder.ToString();
            string encoded = OoxmlValues.EncodeXstring(text);

            Assert.AreEqual(text, OoxmlValues.DecodeXstring(encoded).Value, "round trip of: " + Describe(text));
            XmlConvert.VerifyXmlChars(encoded);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    [Requirement("SR-CORE-046")]
    public void EncodeXstring_EveryCodeUnitAlone_RoundTrips()
    {
        for (int unit = 0; unit <= char.MaxValue; unit++)
        {
            string text = ((char)unit).ToString();
            string encoded = OoxmlValues.EncodeXstring(text);

            Assert.AreEqual(text, OoxmlValues.DecodeXstring(encoded).Value, unit.ToString(CultureInfo.InvariantCulture));
            XmlConvert.VerifyXmlChars(encoded);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-285")]
    public void Xstring_UnderTurkishCulture_IsCultureInvariant()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            Assert.AreEqual("_x005F_x00ab_ İi_x0001_", OoxmlValues.EncodeXstring("_x00ab_ İi\u0001"));
            Assert.AreEqual("İi\u0001I", OoxmlValues.DecodeXstring("İi_x0001_I").Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static string Describe(string text)
    {
        StringBuilder builder = new();
        foreach (char c in text)
        {
            if (c < 0x20 || c > 0x7E)
            {
                builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}
