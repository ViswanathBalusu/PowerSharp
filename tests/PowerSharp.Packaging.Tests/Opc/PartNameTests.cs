// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The syntax, the canonical form and the equivalence of part names (T06.02.01, FR-PKG-100 to FR-PKG-103, FR-PKG-110, NFR-PKG-008, TR-PKG-006).
/// The expected values are written out from ECMA-376-2:2021 clause 9.1.1 and RFC 3986 and 3987, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-100")]
[Requirement("FR-PKG-101")]
[Requirement("FR-PKG-102")]
[Requirement("FR-PKG-103")]
[Requirement("FR-PKG-110")]
public sealed class PartNameTests
{
    // The ASCII characters of an RFC 3986 pchar except '%': unreserved and sub-delims, ':' and '@'. Written out character by character.
    private const string Unreserved = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~";

    private const string AllowedAscii = Unreserved + "!$&'()*+,;=:@";

    // The ranges of the RFC 3987 production ucschar for the Basic Multilingual Plane, written out from the RFC.
    private static readonly (int First, int Last)[] s_bmpUcsRanges = [(0xA0, 0xD7FF), (0xF900, 0xFDCF), (0xFDF0, 0xFFEF)];

    private static readonly string[] s_unsorted = ["/b.xml", "/A.xml", "/a/b.xml", "/a.xml", "/B/a", "/a1", "/A0"];

    private static readonly string[] s_sorted = ["/A.xml", "/a.xml", "/a/b.xml", "/A0", "/a1", "/b.xml", "/B/a"];

    private static readonly string[] s_hashed = ["/a", "/ppt/slides/slide1.xml", "/PPT/Slides/SLIDE1.XML", "/caf\u00E9", "/_rels/.rels", "/A/B"];

    [TestMethod]
    [DataRow("/a", "/a")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/slides/slide1.xml")]
    [DataRow("/ppt/presentation.xml", "/ppt/presentation.xml")]
    [DataRow("/_rels/.rels", "/_rels/.rels")]
    [DataRow("/ppt/slides/_rels/slide1.xml.rels", "/ppt/slides/_rels/slide1.xml.rels")]
    [DataRow("/docProps/core.xml", "/docProps/core.xml")]
    [DataRow("/a.b.c/d.e", "/a.b.c/d.e")]
    [DataRow("/.hidden", "/.hidden")]
    [DataRow("/a/..b", "/a/..b")]
    [DataRow("/a/b..c", "/a/b..c")]
    [DataRow("/a-b_c~d", "/a-b_c~d")]
    [DataRow("/a!$&'()*+,;=:@b", "/a!$&'()*+,;=:@b")]
    [DataRow("/a:b/c@d", "/a:b/c@d")]
    [DataRow("/UPPER/Lower/MiXed.XML", "/UPPER/Lower/MiXed.XML")]
    [DataRow("/a%20b.xml", "/a%20b.xml")]
    [DataRow("/a%3Fb%23c", "/a%3Fb%23c")]
    [DataRow("/%00", "/%00")]
    [DataRow("/%C3%A9", "/%C3%A9")]
    [DataRow("/%FF", "/%FF")]
    [DataRow("/caf%c3%a9", "/caf%C3%A9")]
    [DataRow("/caf%C3%a9", "/caf%C3%A9")]
    [DataRow("/a%3fb%3Fc", "/a%3Fb%3Fc")]
    [DataRow("/caf\u00E9", "/caf%C3%A9")]
    [DataRow("/\u00DF", "/%C3%9F")]
    [DataRow("/\u00A0", "/%C2%A0")]
    [DataRow("/\u20AC", "/%E2%82%AC")]
    [DataRow("/\u65E5\u672C\u8A9E.xml", "/%E6%97%A5%E6%9C%AC%E8%AA%9E.xml")]
    [DataRow("/\uFF41", "/%EF%BD%81")]
    [DataRow("/\uD83D\uDE00.png", "/%F0%9F%98%80.png")]
    [DataRow("/ppt/media/\u00E9\u00E8/img.png", "/ppt/media/%C3%A9%C3%A8/img.png")]
    [DataRow("/x/\u00E9%c3%a9", "/x/%C3%A9%C3%A9")]
    public void Parse_ValidName_ReturnsTheCanonicalForm(string text, string canonical)
    {
        var name = PartName.Parse(text);

        Assert.AreEqual(canonical, name.Value);
        Assert.AreEqual(canonical, name.ToString());

        Assert.IsTrue(PartName.TryParse(text, out PartName fromString, out PartNameError stringError));
        Assert.AreEqual(PartNameError.None, stringError);
        Assert.AreEqual(canonical, fromString.Value);

        Assert.IsTrue(PartName.TryParse(text.AsSpan(), out PartName fromSpan, out PartNameError spanError));
        Assert.AreEqual(PartNameError.None, spanError);
        Assert.AreEqual(canonical, fromSpan.Value);
    }

    [TestMethod]
    [DataRow("", PartNameError.Empty)]
    [DataRow("a", PartNameError.MissingLeadingSlash)]
    [DataRow("a/b.xml", PartNameError.MissingLeadingSlash)]
    [DataRow("\\a", PartNameError.MissingLeadingSlash)]
    [DataRow("ppt/slides/slide1.xml", PartNameError.MissingLeadingSlash)]
    [DataRow("/", PartNameError.TrailingSlash)]
    [DataRow("/a/", PartNameError.TrailingSlash)]
    [DataRow("/ppt/slides/", PartNameError.TrailingSlash)]
    [DataRow("//", PartNameError.EmptySegment)]
    [DataRow("//a", PartNameError.EmptySegment)]
    [DataRow("/a//b", PartNameError.EmptySegment)]
    [DataRow("/a//", PartNameError.EmptySegment)]
    [DataRow("/.", PartNameError.SegmentEndsWithDot)]
    [DataRow("/..", PartNameError.SegmentEndsWithDot)]
    [DataRow("/a/./b", PartNameError.SegmentEndsWithDot)]
    [DataRow("/a/../b", PartNameError.SegmentEndsWithDot)]
    [DataRow("/a.", PartNameError.SegmentEndsWithDot)]
    [DataRow("/a./b", PartNameError.SegmentEndsWithDot)]
    [DataRow("/a/b.xml.", PartNameError.SegmentEndsWithDot)]
    [DataRow("/a/b..", PartNameError.SegmentEndsWithDot)]
    [DataRow("/a b", PartNameError.InvalidCharacter)]
    [DataRow("/ ", PartNameError.InvalidCharacter)]
    [DataRow("/a\\b", PartNameError.InvalidCharacter)]
    [DataRow("/C:\\x", PartNameError.InvalidCharacter)]
    [DataRow("/a?b", PartNameError.InvalidCharacter)]
    [DataRow("/a#b", PartNameError.InvalidCharacter)]
    [DataRow("/[Content_Types].xml", PartNameError.InvalidCharacter)]
    [DataRow("/a]", PartNameError.InvalidCharacter)]
    [DataRow("/a\"b", PartNameError.InvalidCharacter)]
    [DataRow("/a<b>", PartNameError.InvalidCharacter)]
    [DataRow("/a|b", PartNameError.InvalidCharacter)]
    [DataRow("/a^b", PartNameError.InvalidCharacter)]
    [DataRow("/a{b}", PartNameError.InvalidCharacter)]
    [DataRow("/a`b", PartNameError.InvalidCharacter)]
    [DataRow("/a\0", PartNameError.InvalidCharacter)]
    [DataRow("/a\nb", PartNameError.InvalidCharacter)]
    [DataRow("/a\tb", PartNameError.InvalidCharacter)]
    [DataRow("/a\u007Fb", PartNameError.InvalidCharacter)]
    [DataRow("/\u0080", PartNameError.InvalidCharacter)]
    [DataRow("/\u009F", PartNameError.InvalidCharacter)]
    [DataRow("/\uE000", PartNameError.InvalidCharacter)]
    [DataRow("/\uF8FF", PartNameError.InvalidCharacter)]
    [DataRow("/\uFDD0", PartNameError.InvalidCharacter)]
    [DataRow("/\uFFFE", PartNameError.InvalidCharacter)]
    [DataRow("/\uFFFF", PartNameError.InvalidCharacter)]
    [DataRow("/\uD800", PartNameError.InvalidCharacter)]
    [DataRow("/\uDC00", PartNameError.InvalidCharacter)]
    [DataRow("/\uD800a", PartNameError.InvalidCharacter)]
    [DataRow("/\uDC00\uD800", PartNameError.InvalidCharacter)]
    [DataRow("/\uDBFF\uDFFF", PartNameError.InvalidCharacter)]
    [DataRow("/%", PartNameError.InvalidPercentEncoding)]
    [DataRow("/a%", PartNameError.InvalidPercentEncoding)]
    [DataRow("/a%4", PartNameError.InvalidPercentEncoding)]
    [DataRow("/%G0", PartNameError.InvalidPercentEncoding)]
    [DataRow("/%0G", PartNameError.InvalidPercentEncoding)]
    [DataRow("/a%zz", PartNameError.InvalidPercentEncoding)]
    [DataRow("/%%41", PartNameError.InvalidPercentEncoding)]
    [DataRow("/%2F", PartNameError.EncodedSeparator)]
    [DataRow("/a%2fb", PartNameError.EncodedSeparator)]
    [DataRow("/a%5Cb", PartNameError.EncodedSeparator)]
    [DataRow("/a%5cb", PartNameError.EncodedSeparator)]
    [DataRow("/%41", PartNameError.EncodedUnreservedCharacter)]
    [DataRow("/%7a", PartNameError.EncodedUnreservedCharacter)]
    [DataRow("/%30", PartNameError.EncodedUnreservedCharacter)]
    [DataRow("/%2D", PartNameError.EncodedUnreservedCharacter)]
    [DataRow("/%2e", PartNameError.EncodedUnreservedCharacter)]
    [DataRow("/a/%2E%2E/b", PartNameError.EncodedUnreservedCharacter)]
    [DataRow("/%5F", PartNameError.EncodedUnreservedCharacter)]
    [DataRow("/a%7Eb", PartNameError.EncodedUnreservedCharacter)]
    public void TryParse_InvalidName_ReportsTheRuleThatItBreaks(string text, PartNameError expected)
    {
        Assert.IsFalse(PartName.TryParse(text, out PartName fromString, out PartNameError stringError));
        Assert.AreEqual(expected, stringError, "string overload");
        Assert.AreEqual(default, fromString);

        Assert.IsFalse(PartName.TryParse(text.AsSpan(), out PartName fromSpan, out PartNameError spanError));
        Assert.AreEqual(expected, spanError, "span overload");
        Assert.AreEqual(default, fromSpan);

        Assert.ThrowsExactly<FormatException>(() => PartName.Parse(text));
    }

    [TestMethod]
    public void Parse_Null_Throws_AndTryParseReportsEmpty()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PartName.Parse(null!));

        Assert.IsFalse(PartName.TryParse((string?)null, out PartName name, out PartNameError error));
        Assert.AreEqual(PartNameError.Empty, error);
        Assert.AreEqual(default, name);
    }

    [TestMethod]
    public void TryParse_EveryAsciiCharacterInTheMiddleOfASegment_IsValidExactlyWhenItIsAPathCharacterOrASlash()
    {
        for (char c = '\0'; c < 0x80; c++)
        {
            string text = "/a" + c + "b";
            bool expected = AllowedAscii.Contains(c, StringComparison.Ordinal) || c == '/';

            Assert.AreEqual(expected, PartName.TryParse(text, out PartName name, out _), $"U+{(int)c:X4}");
            if (expected)
            {
                Assert.AreEqual(text, name.Value);
            }
        }
    }

    [TestMethod]
    public void TryParse_EveryBasicMultilingualPlaneCharacter_IsValidExactlyInTheRanges_OfRfc3987_AndIsEncodedAsUtf8()
    {
        for (int unit = 0x80; unit <= 0xFFFF; unit++)
        {
            if (unit is >= 0xD800 and <= 0xDFFF)
            {
                continue;
            }

            string text = "/a" + (char)unit + "b";
            bool expected = s_bmpUcsRanges.Any(range => unit >= range.First && unit <= range.Last);

            Assert.AreEqual(expected, PartName.TryParse(text, out PartName name, out _), $"U+{unit:X4}");
            if (expected)
            {
                // The framework's UTF-8 encoder is the independent source of the bytes.
                StringBuilder encoded = new("/a");
                foreach (byte b in Encoding.UTF8.GetBytes(((char)unit).ToString()))
                {
                    encoded.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
                }

                Assert.AreEqual(encoded.Append('b').ToString(), name.Value, $"U+{unit:X4}");
            }
        }
    }

    [TestMethod]
    [DataRow(0x10000, true)]
    [DataRow(0x1FFFD, true)]
    [DataRow(0x1FFFE, false)]
    [DataRow(0x1FFFF, false)]
    [DataRow(0x20000, true)]
    [DataRow(0x2FFFD, true)]
    [DataRow(0x2FFFE, false)]
    [DataRow(0x30000, true)]
    [DataRow(0x4FFFD, true)]
    [DataRow(0x5FFFF, false)]
    [DataRow(0x9FFFD, true)]
    [DataRow(0xAFFFE, false)]
    [DataRow(0xB0000, true)]
    [DataRow(0xCFFFD, true)]
    [DataRow(0xD0000, true)]
    [DataRow(0xDFFFD, true)]
    [DataRow(0xDFFFE, false)]
    [DataRow(0xDFFFF, false)]
    [DataRow(0xE0000, false)]
    [DataRow(0xE0FFF, false)]
    [DataRow(0xE1000, true)]
    [DataRow(0xEFFFD, true)]
    [DataRow(0xEFFFE, false)]
    [DataRow(0xF0000, false)]
    [DataRow(0xFFFFD, false)]
    [DataRow(0x100000, false)]
    [DataRow(0x10FFFD, false)]
    [DataRow(0x10FFFF, false)]
    public void TryParse_SupplementaryCharacter_IsValidExactlyInTheRanges_OfRfc3987(int codePoint, bool expected)
    {
        string text = "/" + char.ConvertFromUtf32(codePoint);

        Assert.AreEqual(expected, PartName.TryParse(text, out PartName name, out _), $"U+{codePoint:X}");
        if (expected)
        {
            StringBuilder encoded = new("/");
            foreach (byte b in Encoding.UTF8.GetBytes(char.ConvertFromUtf32(codePoint)))
            {
                encoded.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }

            Assert.AreEqual(encoded.ToString(), name.Value);
        }
    }

    [TestMethod]
    public void TryParse_EveryPercentEncodedOctet_IsRejectedExactlyForSeparatorsAndUnreservedCharacters()
    {
        for (int octet = 0; octet <= 0xFF; octet++)
        {
            foreach (string digits in new[] { octet.ToString("X2", CultureInfo.InvariantCulture), octet.ToString("x2", CultureInfo.InvariantCulture) })
            {
                string text = "/a%" + digits + "b";
                bool separator = octet is 0x2F or 0x5C;
                bool unreserved = octet < 0x80 && Unreserved.Contains((char)octet, StringComparison.Ordinal);
                bool expected = !separator && !unreserved;

                Assert.AreEqual(expected, PartName.TryParse(text, out PartName name, out PartNameError error), text);
                if (expected)
                {
                    Assert.AreEqual("/a%" + octet.ToString("X2", CultureInfo.InvariantCulture) + "b", name.Value, text);
                }
                else
                {
                    Assert.AreEqual(separator ? PartNameError.EncodedSeparator : PartNameError.EncodedUnreservedCharacter, error, text);
                }
            }
        }
    }

    [TestMethod]
    public void TryParse_LengthLimit_IsOnTheCanonicalForm()
    {
        Assert.IsTrue(PartName.TryParse("/" + new string('a', 1023), out PartName longest, out _));
        Assert.AreEqual(1024, longest.Value.Length);

        Assert.IsFalse(PartName.TryParse("/" + new string('a', 1024), out _, out PartNameError error));
        Assert.AreEqual(PartNameError.TooLong, error);

        // Each of these 170 characters becomes six; 1 + 6 * 170 + 3 is 1024, and one more character is 1025.
        string accents = new('\u00E9', 170);
        Assert.IsTrue(PartName.TryParse("/" + accents + "aaa", out PartName canonicalLongest, out _));
        Assert.AreEqual(1024, canonicalLongest.Value.Length);
        Assert.IsFalse(PartName.TryParse("/" + accents + "aaaa", out _, out error));
        Assert.AreEqual(PartNameError.TooLong, error);

        // 400 characters are fewer than 1,025 but their canonical form is 2,401.
        Assert.IsFalse(PartName.TryParse("/" + new string('\u00E9', 400), out _, out error));
        Assert.AreEqual(PartNameError.TooLong, error);

        // A supplementary character is two UTF-16 units and twelve characters.
        Assert.IsTrue(PartName.TryParse("/" + string.Concat(Enumerable.Repeat("\uD83D\uDE00", 85)) + "aaa", out canonicalLongest, out _));
        Assert.AreEqual(1 + (85 * 12) + 3, canonicalLongest.Value.Length);
        Assert.IsFalse(PartName.TryParse("/" + string.Concat(Enumerable.Repeat("\uD83D\uDE00", 86)), out _, out error));
        Assert.AreEqual(PartNameError.TooLong, error);
    }

    [TestMethod]
    public void TryParse_VeryLongInput_IsTooLongWithoutBeingRead()
    {
        // The text is invalid in several places; the length is the first problem that is reported and it needs no scan.
        string text = "a" + new string('\\', 1_000_000);

        Assert.IsFalse(PartName.TryParse(text, out _, out PartNameError error));
        Assert.AreEqual(PartNameError.TooLong, error);
        Assert.IsFalse(PartName.TryParse(text.AsSpan(), out _, out error));
        Assert.AreEqual(PartNameError.TooLong, error);
    }

    [TestMethod]
    [DataRow("/\\//", PartNameError.InvalidCharacter)]
    [DataRow("/a b//", PartNameError.InvalidCharacter)]
    [DataRow("/a//b c", PartNameError.EmptySegment)]
    [DataRow("/a./%", PartNameError.SegmentEndsWithDot)]
    [DataRow("/%2F.", PartNameError.EncodedSeparator)]
    [DataRow("/%zz%2F", PartNameError.InvalidPercentEncoding)]
    [DataRow("/\u00E9 ", PartNameError.InvalidCharacter)]
    [DataRow("/a.//", PartNameError.SegmentEndsWithDot)]
    public void TryParse_SeveralProblems_ReportsTheFirstFromTheLeft(string text, PartNameError expected)
    {
        Assert.IsFalse(PartName.TryParse(text, out _, out PartNameError error));
        Assert.AreEqual(expected, error);
    }

    [TestMethod]
    public void Parse_AlreadyCanonicalString_IsNotCopied()
    {
        string text = new("/ppt/slides/slide1.xml".AsSpan());

        var name = PartName.Parse(text);

        Assert.AreSame(text, name.Value);
    }

    [TestMethod]
    public void Parse_NonCanonicalString_IsRewrittenAndTheInputIsLeftAlone()
    {
        string text = "/caf\u00E9/%c3%a9";

        var name = PartName.Parse(text);

        Assert.AreEqual("/caf%C3%A9/%C3%A9", name.Value);
        Assert.AreEqual("/caf\u00E9/%c3%a9", text);
    }

    [TestMethod]
    public void Parse_CanonicalForm_IsItsOwnCanonicalForm()
    {
        string[] texts = ["/a%C3%A9", "/\u00E9", "/%c3%a9/\uD83D\uDE00", "/x/Y.Z"];
        foreach (string text in texts)
        {
            var once = PartName.Parse(text);
            var twice = PartName.Parse(once.Value);

            Assert.AreEqual(once.Value, twice.Value, text);
            Assert.AreSame(once.Value, twice.Value, text);
        }
    }

    [TestMethod]
    [DataRow("/ppt/slides/slide1.xml", "/PPT/Slides/SLIDE1.XML")]
    [DataRow("/ppt/slides/slide1.xml", "/Ppt/slides/Slide1.xml")]
    [DataRow("/a", "/A")]
    [DataRow("/_rels/.rels", "/_RELS/.RELS")]
    [DataRow("/caf%C3%A9", "/CAF%c3%a9")]
    [DataRow("/caf%C3%A9", "/caf%c3%A9")]
    [DataRow("/caf\u00E9", "/caf%C3%A9")]
    [DataRow("/caf\u00E9", "/CAF%c3%a9")]
    [DataRow("/\u65E5\u672C", "/%e6%97%a5%E6%9C%AC")]
    [DataRow("/\uD83D\uDE00", "/%f0%9f%98%80")]
    [DataRow("/a%20b", "/A%20B")]
    public void Equals_NamesThatDifferInTheCaseOfAsciiLettersOrHexDigits_AreTheSamePart(string first, string second)
    {
        var a = PartName.Parse(first);
        var b = PartName.Parse(second);

        Assert.AreEqual(a, b);
        Assert.IsTrue(a.Equals(b));
        Assert.IsTrue(a == b);
        Assert.IsFalse(a != b);
        Assert.IsTrue(a.Equals((object)b));
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreEqual(0, a.CompareTo(b));
        Assert.AreEqual(0, b.CompareTo(a));
    }

    [TestMethod]
    [DataRow("/a", "/b")]
    [DataRow("/a", "/a/b")]
    [DataRow("/a/b", "/a.b")]
    [DataRow("/a", "/a%20")]
    [DataRow("/caf\u00E9", "/caf\u00C9")]
    [DataRow("/caf\u00E9", "/cafe")]
    [DataRow("/\u00E9", "/\u00E8")]
    [DataRow("/a_b", "/a-b")]
    [DataRow("/a%3F", "/a%3E")]
    public void Equals_DifferentNames_AreDifferentParts(string first, string second)
    {
        var a = PartName.Parse(first);
        var b = PartName.Parse(second);

        Assert.AreNotEqual(a, b);
        Assert.IsFalse(a == b);
        Assert.IsTrue(a != b);
        Assert.AreNotEqual(0, a.CompareTo(b));
        Assert.AreEqual(Math.Sign(a.CompareTo(b)), -Math.Sign(b.CompareTo(a)));
    }

    [TestMethod]
    public void Equals_ObjectOfAnotherTypeOrNull_IsFalse()
    {
        var name = PartName.Parse("/a");

        Assert.IsFalse(name.Equals("/a"));
        Assert.IsFalse(name.Equals(null));
    }

    [TestMethod]
    public void Default_IsTheEmptyStringAndEqualsOnlyItself()
    {
        PartName none = default;

        Assert.AreEqual(string.Empty, none.Value);
        Assert.AreEqual(string.Empty, none.ToString());
        Assert.AreEqual(string.Empty, none.Extension);
        Assert.AreEqual(default, none);
        Assert.AreNotEqual(PartName.Parse("/a"), none);
        Assert.AreEqual(none.GetHashCode(), default(PartName).GetHashCode());
        Assert.IsLessThan(0, none.CompareTo(PartName.Parse("/a")));
    }

    [TestMethod]
    public void CompareTo_SortsByCanonicalFormIgnoringAsciiCase()
    {
        PartName[] names = [.. s_unsorted.Select(PartName.Parse)];

        string[] sorted = [.. names.Order().Select(static n => n.Value)];

        // The upper-cased forms in ordinal order: '.' (0x2E) < '/' (0x2F) < '0' (0x30) < '1' < 'A'. The two spellings of /A.XML keep their input order.
        CollectionAssert.AreEqual(s_sorted, sorted);
        Assert.AreEqual(0, names[1].CompareTo(names[3]));
    }

    [TestMethod]
    public void HashCode_IsTheFnv1aOfTheLowercasedCanonicalForm_SoItIsTheSameInEveryProcess()
    {
        // The reference routine is checked against the published FNV-1a (32 bit) test vectors first.
        Assert.AreEqual(0x811C9DC5u, Fnv1a(string.Empty));
        Assert.AreEqual(0xE40C292Cu, Fnv1a("a"));
        Assert.AreEqual(0xBF9CF968u, Fnv1a("foobar"));

        foreach (string text in s_hashed)
        {
            var name = PartName.Parse(text);

            Assert.AreEqual(unchecked((int)Fnv1a(name.Value.ToLowerInvariant())), name.GetHashCode(), text);
        }

        static uint Fnv1a(string ascii)
        {
            uint hash = 0x811C9DC5;
            foreach (byte b in Encoding.ASCII.GetBytes(ascii))
            {
                hash = unchecked((hash ^ b) * 0x01000193);
            }

            return hash;
        }
    }
    [TestMethod]
    public void Dictionary_LooksUpNamesIgnoringCase_AndKeepsTheFirstSpelling()
    {
        Dictionary<PartName, int> parts = new()
        {
            [PartName.Parse("/PPT/Slides/Slide1.xml")] = 1,
            [PartName.Parse("/caf\u00E9.xml")] = 2,
        };

        Assert.AreEqual(1, parts[PartName.Parse("/ppt/slides/slide1.xml")]);
        Assert.AreEqual(2, parts[PartName.Parse("/CAF%c3%a9.XML")]);
        Assert.IsFalse(parts.ContainsKey(PartName.Parse("/ppt/slides/slide2.xml")));
        Assert.IsFalse(parts.TryAdd(PartName.Parse("/ppt/SLIDES/slide1.xml"), 3));
        Assert.AreEqual("/PPT/Slides/Slide1.xml", parts.Keys.First().Value);
    }

    [TestMethod]
    [DataRow("/a.xml", "xml")]
    [DataRow("/a.XML", "xml")]
    [DataRow("/a.XmL", "xml")]
    [DataRow("/ppt/slides/slide1.xml", "xml")]
    [DataRow("/ppt/media/image1.JPeG", "jpeg")]
    [DataRow("/a.tar.gz", "gz")]
    [DataRow("/_rels/.rels", "rels")]
    [DataRow("/ppt/_rels/presentation.xml.rels", "rels")]
    [DataRow("/a", "")]
    [DataRow("/a.b/c", "")]
    [DataRow("/a.b/c.d", "d")]
    [DataRow("/.hidden", "hidden")]
    [DataRow("/a/b..c", "c")]
    [DataRow("/caf\u00E9.xml", "xml")]
    public void Extension_IsTheLowercaseTextAfterTheLastDotOfTheLastSegment(string text, string expected)
    {
        Assert.AreEqual(expected, PartName.Parse(text).Extension);
    }

    [TestMethod]
    public void EqualsHashCodeAndCompareTo_OnAsciiNames_DoNotAllocate()
    {
        var a = PartName.Parse("/ppt/slides/slide1.xml");
        var b = PartName.Parse("/PPT/SLIDES/SLIDE1.XML");
        var c = PartName.Parse("/ppt/slides/slide2.xml");
        int sink = 0;

        // Warm up so that the JIT and the first-use costs are not counted.
        for (int i = 0; i < 10; i++)
        {
            sink += Compare(a, b, c);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            sink += Compare(a, b, c);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.AreNotEqual(int.MinValue, sink);

        static int Compare(PartName x, PartName y, PartName z)
        {
            return (x.Equals(y) ? 1 : 0) + (x.Equals(z) ? 1 : 0) + (x == y ? 1 : 0) + x.GetHashCode() + y.GetHashCode() + x.CompareTo(y) + x.CompareTo(z);
        }
    }

    [TestMethod]
    public void Parse_CanonicalAsciiString_DoesNotAllocate()
    {
        string text = "/ppt/slides/slide1.xml";
        var warm = PartName.Parse(text);
        _ = PartName.TryParse(text, out _, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        PartName name = default;
        for (int i = 0; i < 1000; i++)
        {
            name = PartName.Parse(text);
            _ = PartName.TryParse(text, out name, out _);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(warm, name);
    }
}
