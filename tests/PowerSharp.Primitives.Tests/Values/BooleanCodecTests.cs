// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

/// <summary>The boolean codecs: <c>xsd:boolean</c>, <c>ST_OnOff</c> and the VML true/false types (T04.05.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BooleanCodecTests
{
    private const string InvalidBoolean = "PS0414";
    private const string NonCanonicalValue = "PS0412";

    // ---- xsd:boolean ---------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-232")]
    [DataRow("true", true)]
    [DataRow("false", false)]
    [DataRow("1", true)]
    [DataRow("0", false)]
    public void ParseBoolean_AcceptedTokens_AreOk(string text, bool expected)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseBoolean(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(expected, result.Value);
        Assert.IsNull(result.DiagnosticCode);
        Assert.IsTrue(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-232")]
    [DataRow(" true", true)]
    [DataRow("false ", false)]
    [DataRow("\t1\r\n", true)]
    [DataRow("\n\n 0 \n", false)]
    public void ParseBoolean_SurroundingXmlWhitespace_IsIgnored(string text, bool expected)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseBoolean(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(expected, result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-232")]
    [DataRow("TRUE")]
    [DataRow("True")]
    [DataRow("tRue")]
    [DataRow("FALSE")]
    [DataRow("False")]
    [DataRow("yes")]
    [DataRow("no")]
    [DataRow("Y")]
    [DataRow("N")]
    [DataRow("on")]
    [DataRow("off")]
    [DataRow("t")]
    [DataRow("f")]
    [DataRow("tru")]
    [DataRow("truee")]
    [DataRow("2")]
    [DataRow("-1")]
    [DataRow("+1")]
    [DataRow("01")]
    [DataRow("00")]
    [DataRow("1.0")]
    [DataRow("0x1")]
    [DataRow("true false")]
    [DataRow("1 0")]
    [DataRow("t rue")]
    [DataRow("-")]
    [DataRow("١")]
    [DataRow("１")]
    [DataRow(" 1")]
    [DataRow("1 ")]
    [DataRow("\0")]
    public void ParseBoolean_AnythingElse_IsInvalidWithPs0414(string text)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseBoolean(text);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidBoolean, result.DiagnosticCode, text);
        Assert.IsFalse(result.Value, text);
        Assert.IsFalse(result.HasValue, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t\r\n ")]
    public void ParseBoolean_EmptyText_IsEmptyWithoutCode(string text)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseBoolean(text);

        Assert.AreEqual(ValueParseStatus.Empty, result.Status);
        Assert.IsNull(result.DiagnosticCode);
        Assert.IsFalse(result.HasValue);
    }

    // ---- ST_OnOff ------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-233")]
    [DataRow("true", true)]
    [DataRow("false", false)]
    [DataRow("1", true)]
    [DataRow("0", false)]
    [DataRow(" 1 ", true)]
    public void ParseOnOff_BooleanTokens_AreOkInBothSyntaxes(string text, bool expected)
    {
        foreach (OoxmlValueSyntax syntax in new[] { OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict })
        {
            ValueParseResult<bool> result = OoxmlValues.ParseOnOff(text, syntax);

            Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
            Assert.AreEqual(expected, result.Value, text);
            Assert.IsNull(result.DiagnosticCode, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-233")]
    [DataRow("on", true)]
    [DataRow("off", false)]
    [DataRow("\ton\n", true)]
    public void ParseOnOff_OnAndOffInTransitional_AreOk(string text, bool expected)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseOnOff(text, OoxmlValueSyntax.Transitional);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(expected, result.Value);
        Assert.IsNull(result.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-233")]
    [DataRow("on", true)]
    [DataRow("off", false)]
    [DataRow(" off ", false)]
    public void ParseOnOff_OnAndOffInStrict_AreNonCanonicalWithPs0412(string text, bool expected)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseOnOff(text, OoxmlValueSyntax.Strict);

        Assert.AreEqual(ValueParseStatus.NonCanonical, result.Status);
        Assert.AreEqual(expected, result.Value);
        Assert.AreEqual(NonCanonicalValue, result.DiagnosticCode);
        Assert.IsTrue(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-233")]
    [DataRow("On")]
    [DataRow("ON")]
    [DataRow("Off")]
    [DataRow("OFF")]
    [DataRow("TRUE")]
    [DataRow("True")]
    [DataRow("yes")]
    [DataRow("no")]
    [DataRow("o")]
    [DataRow("of")]
    [DataRow("onn")]
    [DataRow("on off")]
    [DataRow("o n")]
    [DataRow("t")]
    [DataRow("2")]
    [DataRow(" on")]
    public void ParseOnOff_AnythingElse_IsInvalidWithPs0414(string text)
    {
        foreach (OoxmlValueSyntax syntax in new[] { OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict })
        {
            ValueParseResult<bool> result = OoxmlValues.ParseOnOff(text, syntax);

            Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
            Assert.AreEqual(InvalidBoolean, result.DiagnosticCode, text);
            Assert.IsFalse(result.HasValue, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow("  ")]
    public void ParseOnOff_EmptyText_IsEmpty(string text)
    {
        foreach (OoxmlValueSyntax syntax in new[] { OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict })
        {
            ValueParseResult<bool> result = OoxmlValues.ParseOnOff(text, syntax);

            Assert.AreEqual(ValueParseStatus.Empty, result.Status);
            Assert.IsNull(result.DiagnosticCode);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-233")]
    public void ParseOnOff_UndefinedSyntax_IsAProgrammingError()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.ParseOnOff("1", (OoxmlValueSyntax)7));
    }

    // ---- VML ST_TrueFalse and ST_TrueFalseBlank --------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-234")]
    [DataRow("t", true)]
    [DataRow("true", true)]
    [DataRow("f", false)]
    [DataRow("false", false)]
    [DataRow(" t ", true)]
    [DataRow("\tfalse\r\n", false)]
    public void ParseVmlTrueFalse_CanonicalTokens_AreOk(string text, bool expected)
    {
        foreach (bool allowBlank in new[] { false, true })
        {
            ValueParseResult<bool?> result = OoxmlValues.ParseVmlTrueFalse(text, allowBlank);

            Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
            Assert.AreEqual((bool?)expected, result.Value, text);
            Assert.IsNull(result.DiagnosticCode, text);
            Assert.IsTrue(result.HasValue, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-234")]
    [DataRow("True", true)]
    [DataRow("False", false)]
    [DataRow(" True ", true)]
    public void ParseVmlTrueFalse_CapitalizedForms_AreNonCanonicalWithPs0412(string text, bool expected)
    {
        foreach (bool allowBlank in new[] { false, true })
        {
            ValueParseResult<bool?> result = OoxmlValues.ParseVmlTrueFalse(text, allowBlank);

            Assert.AreEqual(ValueParseStatus.NonCanonical, result.Status, text);
            Assert.AreEqual((bool?)expected, result.Value, text);
            Assert.AreEqual(NonCanonicalValue, result.DiagnosticCode, text);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-234")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t\r\n")]
    public void ParseVmlTrueFalse_BlankWhenAllowed_IsOkWithNullValue(string text)
    {
        ValueParseResult<bool?> result = OoxmlValues.ParseVmlTrueFalse(text, allowBlank: true);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.IsNull(result.Value);
        Assert.IsNull(result.DiagnosticCode);
        Assert.IsTrue(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-234")]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow("   ")]
    public void ParseVmlTrueFalse_BlankWhenNotAllowed_IsEmpty(string text)
    {
        ValueParseResult<bool?> result = OoxmlValues.ParseVmlTrueFalse(text, allowBlank: false);

        Assert.AreEqual(ValueParseStatus.Empty, result.Status);
        Assert.IsNull(result.Value);
        Assert.IsNull(result.DiagnosticCode);
        Assert.IsFalse(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-234")]
    [DataRow("TRUE")]
    [DataRow("FALSE")]
    [DataRow("T")]
    [DataRow("F")]
    [DataRow("1")]
    [DataRow("0")]
    [DataRow("yes")]
    [DataRow("on")]
    [DataRow("tt")]
    [DataRow("t f")]
    [DataRow("tr ue")]
    [DataRow(" t")]
    public void ParseVmlTrueFalse_AnythingElse_IsInvalidWithPs0414(string text)
    {
        foreach (bool allowBlank in new[] { false, true })
        {
            ValueParseResult<bool?> result = OoxmlValues.ParseVmlTrueFalse(text, allowBlank);

            Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
            Assert.AreEqual(InvalidBoolean, result.DiagnosticCode, text);
            Assert.IsNull(result.Value, text);
            Assert.IsFalse(result.HasValue, text);
        }
    }

    // ---- No exceptions on document input ----------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-231")]
    public void BooleanCodecs_AnyShortTextOverASmallAlphabet_NeverThrow()
    {
        // Every string of up to four characters over the characters that occur in the tokens, whitespace and a few others.
        const string Alphabet = "tTrueflsoFn01 \t-١";
        char[] buffer = new char[4];
        long checkedCount = 0;
        for (int length = 0; length <= 4; length++)
        {
            long combinations = (long)Math.Pow(Alphabet.Length, length);
            for (long n = 0; n < combinations; n++)
            {
                long rest = n;
                for (int i = 0; i < length; i++)
                {
                    buffer[i] = Alphabet[(int)(rest % Alphabet.Length)];
                    rest /= Alphabet.Length;
                }

                ReadOnlySpan<char> text = buffer.AsSpan(0, length);
                ValueParseResult<bool> plain = OoxmlValues.ParseBoolean(text);
                ValueParseResult<bool> onOff = OoxmlValues.ParseOnOff(text, OoxmlValueSyntax.Strict);
                ValueParseResult<bool?> vml = OoxmlValues.ParseVmlTrueFalse(text, allowBlank: true);

                // A plain boolean is always an on/off value, and an invalid result never carries a value.
                if (plain.Status == ValueParseStatus.Ok)
                {
                    Assert.AreEqual(ValueParseStatus.Ok, onOff.Status);
                    Assert.AreEqual(plain.Value, onOff.Value);
                }

                if (vml.Status == ValueParseStatus.Invalid)
                {
                    Assert.IsNull(vml.Value);
                }

                checkedCount++;
            }
        }

        Assert.IsTrue(checkedCount > 80_000, checkedCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
