// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Tests of <see cref="MessageText"/> (T05.01.01, FR-DIA-006, FR-DIA-007, FR-DIA-114).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-007")]
public sealed class MessageTextTests
{
    private const string Ellipsis = "\u2026";

    private static string Chars(params int[] codeUnits)
    {
        return new string([.. codeUnits.Select(unit => (char)unit)]);
    }

    [TestMethod]
    public void Sanitize_ShortPlainText_ReturnsTheSameInstance()
    {
        string value = "p:sp attribute name";

        string result = MessageText.Sanitize(value);

        Assert.AreSame(value, result);
    }

    [TestMethod]
    public void Sanitize_NullOrEmpty_ReturnsEmpty()
    {
        Assert.AreEqual(string.Empty, MessageText.Sanitize((string?)null));
        Assert.AreEqual(string.Empty, MessageText.Sanitize(string.Empty));
        Assert.AreEqual(string.Empty, MessageText.Sanitize(ReadOnlySpan<char>.Empty));
    }

    [TestMethod]
    public void Sanitize_ExactlyMaxLength_IsKeptWithoutEllipsis()
    {
        string value = new('x', MessageText.MaxValueLength);

        Assert.AreEqual(value, MessageText.Sanitize(value));
    }

    [TestMethod]
    public void Sanitize_OneCharacterOverTheLimit_KeepsFirst64CharactersAndAppendsAnEllipsis()
    {
        string value = new string('a', 64) + "b";

        string result = MessageText.Sanitize(value);

        Assert.AreEqual(new string('a', 64) + Ellipsis, result);
        Assert.AreEqual(MessageText.MaxValueLength + 1, result.Length);
    }

    [TestMethod]
    public void Sanitize_VeryLongText_IsCutToTheLimit()
    {
        string value = new('z', 100_000);

        string result = MessageText.Sanitize(value.AsSpan());

        Assert.AreEqual(new string('z', 64) + Ellipsis, result);
    }

    [TestMethod]
    public void Sanitize_CutThroughASurrogatePair_DropsTheWholePair()
    {
        string pair = "\U0001F600";
        string value = new string('a', 63) + pair + "tail";

        string result = MessageText.Sanitize(value);

        Assert.AreEqual(new string('a', 63) + Ellipsis, result);
    }

    [TestMethod]
    public void Sanitize_SurrogatePairBeforeTheLimit_IsKept()
    {
        string pair = "\U0001F600";
        string value = new string('a', 62) + pair + "tail";

        string result = MessageText.Sanitize(value);

        Assert.AreEqual(new string('a', 62) + pair + Ellipsis, result);
    }

    [TestMethod]
    public void Sanitize_RightToLeftOverride_IsEscapedAsU202E()
    {
        string value = "invoice" + Chars(0x202E) + "gpj.exe";

        string result = MessageText.Sanitize(value);

        Assert.AreEqual("invoice\\u202Egpj.exe", result);
    }

    [TestMethod]
    [DataRow(0x061C, "\\u061C")]
    [DataRow(0x200E, "\\u200E")]
    [DataRow(0x200F, "\\u200F")]
    [DataRow(0x202A, "\\u202A")]
    [DataRow(0x202B, "\\u202B")]
    [DataRow(0x202C, "\\u202C")]
    [DataRow(0x202D, "\\u202D")]
    [DataRow(0x202E, "\\u202E")]
    [DataRow(0x2066, "\\u2066")]
    [DataRow(0x2067, "\\u2067")]
    [DataRow(0x2068, "\\u2068")]
    [DataRow(0x2069, "\\u2069")]
    [DataRow(0x2028, "\\u2028")]
    [DataRow(0x2029, "\\u2029")]
    public void Sanitize_EveryBidiControlAndLineSeparator_IsEscaped(int codeUnit, string expected)
    {
        string result = MessageText.Sanitize("a" + Chars(codeUnit) + "b");

        Assert.AreEqual("a" + expected + "b", result);
    }

    [TestMethod]
    [DataRow(0x00, "\\u0000")]
    [DataRow(0x07, "\\u0007")]
    [DataRow(0x09, "\\u0009")]
    [DataRow(0x0A, "\\u000A")]
    [DataRow(0x0D, "\\u000D")]
    [DataRow(0x1B, "\\u001B")]
    [DataRow(0x1F, "\\u001F")]
    [DataRow(0x7F, "\\u007F")]
    [DataRow(0x80, "\\u0080")]
    [DataRow(0x85, "\\u0085")]
    [DataRow(0x9F, "\\u009F")]
    public void Sanitize_ControlCharactersIncludingTabAndLineBreaks_AreEscaped(int codeUnit, string expected)
    {
        string result = MessageText.Sanitize("a" + Chars(codeUnit) + "b");

        Assert.AreEqual("a" + expected + "b", result);
    }

    [TestMethod]
    [DataRow(0x20)]
    [DataRow(0x7E)]
    [DataRow(0xA0)]
    [DataRow(0xE9)]
    [DataRow(0x3042)]
    [DataRow(0x202F)]
    [DataRow(0x200B)]
    [DataRow(0xFEFF)]
    public void Sanitize_OrdinaryAndFormatCharactersThatAreNotEscaped_PassThrough(int codeUnit)
    {
        string value = "a" + Chars(codeUnit) + "b";

        Assert.AreEqual(value, MessageText.Sanitize(value));
    }

    [TestMethod]
    public void Sanitize_Backslash_IsNotEscaped()
    {
        string value = "C:\\decks\\q3.pptx";

        Assert.AreEqual(value, MessageText.Sanitize(value));
    }

    [TestMethod]
    public void Sanitize_UnpairedSurrogates_AreEscapedAndPairsAreKept()
    {
        string pair = "\U0001F600";

        Assert.AreEqual("a\\uD83Db", MessageText.Sanitize("a" + Chars(0xD83D) + "b"));
        Assert.AreEqual("a\\uDE00b", MessageText.Sanitize("a" + Chars(0xDE00) + "b"));
        Assert.AreEqual("a" + pair + "b", MessageText.Sanitize("a" + pair + "b"));
        Assert.AreEqual("a\\uD83D", MessageText.Sanitize("a" + Chars(0xD83D)));
    }

    [TestMethod]
    public void Sanitize_TruncationHappensBeforeEscaping_SoTheResultCanExceed64Characters()
    {
        string value = new string('\u0001', 64) + "tail";

        string result = MessageText.Sanitize(value);

        Assert.AreEqual(string.Concat(Enumerable.Repeat("\\u0001", 64)) + Ellipsis, result);
    }

    [TestMethod]
    public void Sanitize_ResultOfSanitizingASanitizedShortValue_IsStable()
    {
        string once = MessageText.Sanitize("a" + Chars(0x202E) + "b");

        Assert.AreEqual("a\\u202Eb", once);
        Assert.AreEqual(once, MessageText.Sanitize(once));
    }

    [TestMethod]
    public void Escape_DoesNotTruncate()
    {
        string value = new string('a', 200) + Chars(0x202E);

        string result = MessageText.Escape(value);

        Assert.AreEqual(new string('a', 200) + "\\u202E", result);
    }

    [TestMethod]
    public void Truncate_DoesNotEscape()
    {
        string value = Chars(0x202E) + new string('a', 70);

        string result = MessageText.Truncate(value);

        Assert.AreEqual(Chars(0x202E) + new string('a', 63) + Ellipsis, result);
        Assert.AreEqual(string.Empty, MessageText.Truncate(null));
        Assert.AreEqual("short", MessageText.Truncate("short"));
    }

    [TestMethod]
    public void Invariant_Numbers_FormatWithoutHostCultureSeparators()
    {
        Assert.AreEqual("1234567", MessageText.Invariant(1_234_567));
        Assert.AreEqual("-5", MessageText.Invariant(-5));
        Assert.AreEqual("1.5", MessageText.Invariant(1.5));
        Assert.AreEqual("0.1", MessageText.Invariant(0.1));
        Assert.AreEqual("9223372036854775807", MessageText.Invariant(long.MaxValue));
    }

    [TestMethod]
    public void Invariant_NullValue_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => MessageText.Invariant<IFormattable>(null!));
    }

    [TestMethod]
    public void Constants_MatchTheSpec()
    {
        Assert.AreEqual(64, MessageText.MaxValueLength);
        Assert.AreEqual("\u2026", MessageText.Ellipsis);
    }
}
