// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Tests of <see cref="DiagnosticCode"/> (T05.01.01, FR-DIA-002, spec 05 section 3.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-002")]
public sealed class DiagnosticCodeTests
{
    [TestMethod]
    [DataRow("PS0411", DiagnosticCodeKind.Diagnostic, 4, 11)]
    [DataRow("PS0101", DiagnosticCodeKind.Diagnostic, 1, 1)]
    [DataRow("PS9999", DiagnosticCodeKind.Diagnostic, 99, 99)]
    [DataRow("PS4001", DiagnosticCodeKind.Diagnostic, 40, 1)]
    [DataRow("PSA0401", DiagnosticCodeKind.OperationError, 4, 1)]
    [DataRow("PSA3806", DiagnosticCodeKind.OperationError, 38, 6)]
    [DataRow("PSA4114", DiagnosticCodeKind.OperationError, 41, 14)]
    [DataRow("PSL3801", DiagnosticCodeKind.LintRule, 38, 1)]
    [DataRow("PSL0603", DiagnosticCodeKind.LintRule, 6, 3)]
    [DataRow("PSL9910", DiagnosticCodeKind.LintRule, 99, 10)]
    public void Parse_ValidCode_ExposesKindBlockAndNumber(string text, DiagnosticCodeKind kind, int block, int number)
    {
        var code = DiagnosticCode.Parse(text);

        Assert.AreEqual(text, code.Value);
        Assert.AreEqual(kind, code.Kind);
        Assert.AreEqual(block, code.Block);
        Assert.AreEqual(number, code.Number);
        Assert.IsFalse(code.IsDefault);
        Assert.AreEqual(text, code.ToString());
    }

    [TestMethod]
    [DataRow("PS0400", DisplayName = "xx = 00 is never used")]
    [DataRow("PS0000", DisplayName = "block 00 number 00")]
    [DataRow("PSA0500", DisplayName = "operation error with xx = 00")]
    [DataRow("PSL3800", DisplayName = "lint rule with xx = 00")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("PS", DisplayName = "prefix only")]
    [DataRow("PS041", DisplayName = "three digits")]
    [DataRow("PS04111", DisplayName = "five digits")]
    [DataRow("PSA041", DisplayName = "PSA with three digits")]
    [DataRow("PSA04011", DisplayName = "PSA with five digits")]
    [DataRow("ps0411", DisplayName = "lowercase")]
    [DataRow("Ps0411", DisplayName = "mixed case")]
    [DataRow("PSX0411", DisplayName = "unknown kind letter")]
    [DataRow("PSAA0411", DisplayName = "two kind letters")]
    [DataRow("PSa0411", DisplayName = "lowercase kind letter")]
    [DataRow("P0411", DisplayName = "one prefix letter")]
    [DataRow("XX0411", DisplayName = "wrong prefix")]
    [DataRow("PS04A1", DisplayName = "letter among the digits")]
    [DataRow("PS 411", DisplayName = "space among the digits")]
    [DataRow(" PS0411", DisplayName = "leading space")]
    [DataRow("PS0411 ", DisplayName = "trailing space")]
    [DataRow("PS-411", DisplayName = "sign instead of digit")]
    [DataRow("PS+411", DisplayName = "plus sign instead of digit")]
    [DataRow("PS0411\n", DisplayName = "trailing newline")]
    [DataRow("PS04١١", DisplayName = "Arabic-Indic digits are not ASCII")]
    [DataRow("PS０４１１", DisplayName = "full-width digits are not ASCII")]
    public void TryParse_InvalidCode_ReturnsFalseAndDefault(string text)
    {
        bool parsed = DiagnosticCode.TryParse(text, out DiagnosticCode code);

        Assert.IsFalse(parsed);
        Assert.IsTrue(code.IsDefault);
        Assert.AreEqual(default, code);
    }

    [TestMethod]
    public void Parse_PS0400_ThrowsFormatExceptionThatNamesTheText()
    {
        FormatException exception = Assert.Throws<FormatException>(() => DiagnosticCode.Parse("PS0400"));

        Assert.Contains("PS0400", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Parse_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => DiagnosticCode.Parse((string)null!));
    }

    [TestMethod]
    public void Parse_TextWithBidiOverride_ThrowsWithAnEscapedMessage()
    {
        string text = "PS" + (char)0x202E + "041";

        FormatException exception = Assert.Throws<FormatException>(() => DiagnosticCode.Parse(text));

        Assert.DoesNotContain(((char)0x202E).ToString(), exception.Message, StringComparison.Ordinal);
        Assert.Contains("\\u202E", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void TryParse_Span_SlicesOfALongerTextParse()
    {
        ReadOnlySpan<char> text = "see PSL3823 for details";

        Assert.IsTrue(DiagnosticCode.TryParse(text.Slice(4, 7), out DiagnosticCode code));
        Assert.AreEqual("PSL3823", code.Value);
        Assert.IsFalse(DiagnosticCode.TryParse(text.Slice(4, 8), out _));
    }

    [TestMethod]
    public void Parse_SpanParsableInterface_AcceptsStringsAndSpansAndIgnoresTheProvider()
    {
        Assert.AreEqual(DiagnosticCode.Parse("PS0411"), DiagnosticCode.Parse("PS0411", CultureInfo.InvariantCulture));
        Assert.AreEqual(DiagnosticCode.Parse("PSA0501"), DiagnosticCode.Parse("PSA0501".AsSpan(), null));
        Assert.IsTrue(DiagnosticCode.TryParse("PSL0501", null, out DiagnosticCode fromString));
        Assert.IsTrue(DiagnosticCode.TryParse("PSL0501".AsSpan(), null, out DiagnosticCode fromSpan));
        Assert.AreEqual(fromString, fromSpan);
        Assert.IsFalse(DiagnosticCode.TryParse((string?)null, null, out _));
        Assert.Throws<ArgumentNullException>(() => DiagnosticCode.Parse((string)null!, null));
        Assert.Throws<FormatException>(() => DiagnosticCode.Parse("PS0400".AsSpan(), null));
    }

    [TestMethod]
    public void Equality_SameTextParsedTwice_IsEqualWithTheSameHashCode()
    {
        var first = DiagnosticCode.Parse("PS0411");
        var second = DiagnosticCode.Parse("PS0411".ToString());

        Assert.AreEqual(first, second);
        Assert.IsTrue(first == second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreNotEqual(first, DiagnosticCode.Parse("PS0412"));
        Assert.AreNotEqual(DiagnosticCode.Parse("PS0411"), DiagnosticCode.Parse("PSA0411"));
    }

    [TestMethod]
    public void Default_HasNoValueAndZeroParts()
    {
        DiagnosticCode code = default;

        Assert.IsTrue(code.IsDefault);
        Assert.AreEqual(string.Empty, code.Value);
        Assert.AreEqual(0, code.Block);
        Assert.AreEqual(0, code.Number);
        Assert.AreEqual(DiagnosticCodeKind.Diagnostic, code.Kind);
        Assert.AreEqual(string.Empty, code.ToString());
    }

    [TestMethod]
    public void CompareTo_Codes_OrderPsThenPsaThenPslByBlockAndNumber()
    {
        string[] expected = ["PS0101", "PS0411", "PS0502", "PS1001", "PS9901", "PSA0401", "PSA3806", "PSL0501", "PSL3801"];
        DiagnosticCode[] shuffled = [.. expected.Reverse().Select(DiagnosticCode.Parse)];

        Array.Sort(shuffled);

        CollectionAssert.AreEqual(expected, shuffled.Select(code => code.Value).ToArray());
    }

    [TestMethod]
    public void Operators_Codes_AgreeWithCompareTo()
    {
        var low = DiagnosticCode.Parse("PS0411");
        var high = DiagnosticCode.Parse("PSA0401");
        var lowCopy = DiagnosticCode.Parse("PS0411");
        var highCopy = DiagnosticCode.Parse("PSA0401");

        Assert.IsTrue(low < high);
        Assert.IsTrue(low <= high);
        Assert.IsTrue(low <= lowCopy);
        Assert.IsTrue(high > low);
        Assert.IsTrue(high >= low);
        Assert.IsTrue(high >= highCopy);
        Assert.IsFalse(low > high);
        Assert.IsFalse(high < low);
        Assert.AreEqual(0, low.CompareTo(lowCopy));
    }
}
