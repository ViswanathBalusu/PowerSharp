// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XmlWhitespaceTests
{
    [TestMethod]
    [Requirement("FR-CORE-230")]
    public void IsWhitespace_OnlyTheFourXmlCharacters()
    {
        for (int c = 0; c <= 0xFFFF; c++)
        {
            bool expected = c == 0x20 || c == 0x09 || c == 0x0D || c == 0x0A;
            Assert.AreEqual(expected, XmlWhitespace.IsWhitespace((char)c), $"U+{c:X4}");
            if (c <= 0xFF)
            {
                Assert.AreEqual(expected, XmlWhitespace.IsWhitespace((byte)c), $"0x{c:X2}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [DataRow("", "")]
    [DataRow(" ", "")]
    [DataRow(" \t\r\n ", "")]
    [DataRow("a", "a")]
    [DataRow(" a", "a")]
    [DataRow("a ", "a")]
    [DataRow("\r\n\ta b \t", "a b")]
    [DataRow("a  \t b", "a  \t b")]
    [DataRow(" a ", " a ")]
    [DataRow(" a ", " a ")]
    [DataRow("\u000Ba\u000C", "\u000Ba\u000C")]
    public void Trim_RemovesLeadingAndTrailingXmlWhitespaceOnly(string text, string expected)
    {
        Assert.AreEqual(expected, XmlWhitespace.Trim(text.AsSpan()).ToString());

        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        Assert.AreEqual(expected, Encoding.UTF8.GetString(XmlWhitespace.Trim(utf8)));
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [DataRow("", "")]
    [DataRow("   ", "")]
    [DataRow("a", "a")]
    [DataRow("a b", "a b")]
    [DataRow("a  b", "a b")]
    [DataRow("a\tb", "a b")]
    [DataRow("a\r\nb", "a b")]
    [DataRow("  a \t\r\n b  c\n", "a b c")]
    [DataRow("\n\n", "")]
    [DataRow("a  b", "a  b")]
    [DataRow("ä  €\n\U0001F600", "ä € \U0001F600")]
    public void TryCollapse_RunsBecomeOneSpaceAndEndsAreRemoved(string text, string expected)
    {
        Span<char> chars = stackalloc char[64];
        Assert.IsTrue(XmlWhitespace.TryCollapse(text, chars, out int written));
        Assert.AreEqual(expected, chars.Slice(0, written).ToString());
        Assert.AreEqual(expected.Length, XmlWhitespace.CollapsedLength(text));

        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        Span<byte> bytes = stackalloc byte[128];
        Assert.IsTrue(XmlWhitespace.TryCollapse(utf8, bytes, out int byteCount));
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, byteCount)));
        Assert.AreEqual(Encoding.UTF8.GetByteCount(expected), XmlWhitespace.CollapsedLength(utf8));
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    public void TryCollapse_DestinationTooSmall_WritesNothing()
    {
        Span<char> chars = stackalloc char[4];
        chars.Fill('#');
        Assert.IsFalse(XmlWhitespace.TryCollapse("a  b c", chars, out int written));
        Assert.AreEqual(0, written);
        Assert.AreEqual("####", chars.ToString());

        Span<byte> bytes = stackalloc byte[4];
        bytes.Fill((byte)'#');
        Assert.IsFalse(XmlWhitespace.TryCollapse("a  b c"u8, bytes, out int byteCount));
        Assert.AreEqual(0, byteCount);
        Assert.AreEqual("####", Encoding.ASCII.GetString(bytes));

        Span<char> exact = stackalloc char[5];
        Assert.IsTrue(XmlWhitespace.TryCollapse("a  b c", exact, out written));
        Assert.AreEqual(5, written);
        Assert.AreEqual("a b c", exact.ToString());
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    public void ContainsWhitespace_FindsXmlWhitespaceOnly()
    {
        Assert.IsFalse(XmlWhitespace.ContainsWhitespace("12 34".AsSpan()));
        Assert.IsFalse(XmlWhitespace.ContainsWhitespace(""));
        Assert.IsTrue(XmlWhitespace.ContainsWhitespace("12 34"));
        Assert.IsTrue(XmlWhitespace.ContainsWhitespace("12\t34"));
        Assert.IsTrue(XmlWhitespace.ContainsWhitespace("12\r"));
        Assert.IsFalse(XmlWhitespace.ContainsWhitespace(Encoding.UTF8.GetBytes("12 34")));
        Assert.IsTrue(XmlWhitespace.ContainsWhitespace("12\n34"u8));
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    public void Collapse_Utf8AndUtf16_AgreeOnRandomText()
    {
        Random random = TestRandom.Create();
        string[] pieces = [" ", "\t", "\r", "\n", "a", "bc", "ä", "€", "\U0001F600", " ", "1"];
        for (int round = 0; round < 5_000; round++)
        {
            StringBuilder builder = new();
            int count = random.Next(0, 30);
            for (int i = 0; i < count; i++)
            {
                builder.Append(pieces[random.Next(pieces.Length)]);
            }

            string text = builder.ToString();
            char[] chars = new char[text.Length + 1];
            Assert.IsTrue(XmlWhitespace.TryCollapse(text, chars, out int written));

            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            byte[] bytes = new byte[utf8.Length + 1];
            Assert.IsTrue(XmlWhitespace.TryCollapse(utf8, bytes, out int byteCount));

            Assert.AreEqual(new string(chars, 0, written), Encoding.UTF8.GetString(bytes, 0, byteCount), text);
            string collapsed = new(chars, 0, written);
            Assert.AreEqual(collapsed, XmlWhitespace.Trim(collapsed).ToString());
            Assert.IsFalse(collapsed.Contains("  ", StringComparison.Ordinal));
        }
    }
}
