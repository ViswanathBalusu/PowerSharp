// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Encoding;

/// <summary>
/// Tests of <see cref="EncodingSniffer"/> and <see cref="EncodingLabels"/> (T31.24.01, FR-IMP-340, FR-IMP-341). The expected characters come from the indexes of the
/// WHATWG Encoding Standard and from the decoder algorithms written in it, not from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-340")]
[Requirement("FR-IMP-341")]
public sealed class EncodingSnifferTests
{
    private const string Fffd = "\uFFFD";

    private static byte[] Latin1(string text)
    {
        return System.Text.Encoding.Latin1.GetBytes(text);
    }

    private static byte[] Join(params byte[][] parts)
    {
        return parts.SelectMany(static part => part).ToArray();
    }

    private static byte[] Bytes(params int[] values)
    {
        return values.Select(static v => (byte)v).ToArray();
    }

    private static (HtmlDecodeResult Result, int Fallbacks) Decode(byte[] bytes, string? fallback = null, HtmlImportLimits? limits = null)
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var guard = new LimitGuard(reporter, CancellationToken.None);
        var aggregator = new ImportDiagnosticAggregator(reporter, "html");
        HtmlDecodeResult result = EncodingSniffer.Decode(bytes, fallback, limits ?? HtmlImportLimits.Default, guard, aggregator);
        return (result, aggregator.GetCount(DiagnosticDescriptors.HtmlEncodingFallback.Code));
    }

    [TestMethod]
    public void Bom_Utf8_IsSkippedAndBeatsADeclaration()
    {
        byte[] input = Join(Bytes(0xEF, 0xBB, 0xBF), Latin1("<meta charset=windows-1251>"), Bytes(0xD0, 0x96));

        (HtmlDecodeResult result, int fallbacks) = Decode(input);

        Assert.AreEqual("<meta charset=windows-1251>\u0416", result.Text);
        Assert.AreEqual(WhatwgEncoding.Utf8, result.Kind);
        Assert.AreEqual(EncodingSource.Bom, result.Source);
        Assert.AreEqual(0, fallbacks);
    }

    [TestMethod]
    public void Bom_Utf16LittleEndian_DecodesTheRest()
    {
        (HtmlDecodeResult result, _) = Decode(Bytes(0xFF, 0xFE, 0x61, 0x00, 0x42, 0x30));

        Assert.AreEqual("a\u3042", result.Text);
        Assert.AreEqual(WhatwgEncoding.Utf16LE, result.Kind);
        Assert.AreEqual(EncodingSource.Bom, result.Source);
    }

    [TestMethod]
    public void Bom_Utf16BigEndian_DecodesTheRest()
    {
        (HtmlDecodeResult result, _) = Decode(Bytes(0xFE, 0xFF, 0x00, 0x61, 0x30, 0x42));

        Assert.AreEqual("a\u3042", result.Text);
        Assert.AreEqual(WhatwgEncoding.Utf16BE, result.Kind);
        Assert.AreEqual(EncodingSource.Bom, result.Source);
    }

    [TestMethod]
    public void Bom_ReadBom_RecognizesExactlyTheThreeMarks()
    {
        Assert.IsTrue(EncodingSniffer.TryReadBom(Bytes(0xEF, 0xBB, 0xBF), out WhatwgEncoding utf8, out int utf8Length));
        Assert.AreEqual((WhatwgEncoding.Utf8, 3), (utf8, utf8Length));
        Assert.IsTrue(EncodingSniffer.TryReadBom(Bytes(0xFE, 0xFF), out WhatwgEncoding be, out int beLength));
        Assert.AreEqual((WhatwgEncoding.Utf16BE, 2), (be, beLength));
        Assert.IsTrue(EncodingSniffer.TryReadBom(Bytes(0xFF, 0xFE, 0x00, 0x00), out WhatwgEncoding le, out int leLength));
        Assert.AreEqual((WhatwgEncoding.Utf16LE, 2), (le, leLength), "a UTF-32LE mark reads as UTF-16LE, as in the standard");

        Assert.IsFalse(EncodingSniffer.TryReadBom(Bytes(0xEF, 0xBB), out _, out _));
        Assert.IsFalse(EncodingSniffer.TryReadBom(Bytes(0xFE), out _, out _));
        Assert.IsFalse(EncodingSniffer.TryReadBom([], out _, out _));
        Assert.IsFalse(EncodingSniffer.TryReadBom(Bytes(0x3C, 0x68), out _, out _));
    }

    [TestMethod]
    public void Bom_Truncated_IsNotAMarkAndDecodesAsInvalidUtf8()
    {
        (HtmlDecodeResult result, _) = Decode(Bytes(0xEF, 0xBB));

        Assert.AreEqual(Fffd, result.Text);
        Assert.AreEqual(EncodingSource.Fallback, result.Source);
    }

    [TestMethod]
    public void Meta_CharsetAttribute_SelectsTheEncoding()
    {
        // 0xC0 is U+0410 in windows-1251 and 0xC1 is U+0430 in KOI8-R (their indexes).
        (HtmlDecodeResult first, _) = Decode(Join(Latin1("<!DOCTYPE html><html><head><meta charset=windows-1251></head>"), Bytes(0xC0)));
        (HtmlDecodeResult second, _) = Decode(Join(Latin1("<META CHARSET=\"KOI8-R\">"), Bytes(0xC1)));
        (HtmlDecodeResult third, _) = Decode(Join(Latin1("<meta charset = 'koi8-r' />"), Bytes(0xC1)));

        Assert.AreEqual("<!DOCTYPE html><html><head><meta charset=windows-1251></head>\u0410", first.Text);
        Assert.AreEqual((WhatwgEncoding.Windows1251, EncodingSource.Prescan), (first.Kind, first.Source));
        Assert.AreEqual("<META CHARSET=\"KOI8-R\">\u0430", second.Text);
        Assert.AreEqual(WhatwgEncoding.Koi8R, second.Kind);
        Assert.AreEqual("<meta charset = 'koi8-r' />\u0430", third.Text);
    }

    [TestMethod]
    public void Meta_SlashAndSpacesBetweenTheNameAndTheAttribute_AreAccepted()
    {
        (HtmlDecodeResult slash, _) = Decode(Join(Latin1("<meta/charset=windows-1251>"), Bytes(0xC0)));
        (HtmlDecodeResult tabs, _) = Decode(Join(Latin1("<meta\t\r\n charset\n=\n windows-1251 >"), Bytes(0xC0)));

        Assert.AreEqual(WhatwgEncoding.Windows1251, slash.Kind);
        Assert.EndsWith("\u0410", slash.Text, StringComparison.Ordinal);
        Assert.AreEqual(WhatwgEncoding.Windows1251, tabs.Kind);
    }

    [TestMethod]
    public void Meta_HttpEquivContentType_SelectsTheEncodingOfTheContentAttribute()
    {
        // 0x82 0xA0 is U+3042 in Shift_JIS.
        (HtmlDecodeResult result, _) = Decode(Join(Latin1("<meta http-equiv=\"Content-Type\" content=\"text/html; charset=Shift_JIS\">"), Bytes(0x82, 0xA0)));

        Assert.EndsWith("\u3042", result.Text, StringComparison.Ordinal);
        Assert.AreEqual((WhatwgEncoding.ShiftJis, EncodingSource.Prescan), (result.Kind, result.Source));
    }

    [TestMethod]
    public void Meta_ContentWithoutThePragma_IsIgnored()
    {
        (HtmlDecodeResult noPragma, int noPragmaFallbacks) = Decode(Join(Latin1("<meta content=\"text/html; charset=windows-1251\">"), Bytes(0xC3, 0xA9)));
        (HtmlDecodeResult refresh, _) = Decode(Join(Latin1("<meta http-equiv=refresh content=\"0; charset=windows-1251\">"), Bytes(0xC3, 0xA9)));

        Assert.EndsWith("\u00E9", noPragma.Text, StringComparison.Ordinal);
        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Fallback), (noPragma.Kind, noPragma.Source));
        Assert.AreEqual(0, noPragmaFallbacks);
        Assert.EndsWith("\u00E9", refresh.Text, StringComparison.Ordinal);
        Assert.AreEqual(WhatwgEncoding.Utf8, refresh.Kind);
    }

    [TestMethod]
    public void Meta_ContentValueForms_FollowTheExtractionAlgorithm()
    {
        (string Content, EncodingSniffer.MetaExtract Expect, string? Label)[] rows =
        [
            ("text/html; charset=windows-1251", EncodingSniffer.MetaExtract.Found, "windows-1251"),
            ("text/html;CHARSET=windows-1251;x=y", EncodingSniffer.MetaExtract.Found, "windows-1251"),
            ("text/html; charset = windows-1251", EncodingSniffer.MetaExtract.Found, "windows-1251"),
            ("text/html; charset=\"koi8-r\"", EncodingSniffer.MetaExtract.Found, "koi8-r"),
            ("text/html; charset='koi8-r'", EncodingSniffer.MetaExtract.Found, "koi8-r"),
            ("text/html; charset=\"koi8-r", EncodingSniffer.MetaExtract.Nothing, null),
            ("text/html; charset=", EncodingSniffer.MetaExtract.Nothing, null),
            ("text/html; charset", EncodingSniffer.MetaExtract.Nothing, null),
            ("text/html", EncodingSniffer.MetaExtract.Nothing, null),
            ("charsets=koi8-r; charset=windows-1251", EncodingSniffer.MetaExtract.Found, "windows-1251"),
            ("charset koi8-r; charset=windows-1250", EncodingSniffer.MetaExtract.Found, "windows-1250"),
            ("text/html; charset=nonsense", EncodingSniffer.MetaExtract.Unknown, null),
            ("text/html; charset=\"\"", EncodingSniffer.MetaExtract.Unknown, null),
            ("text/html; charset=utf-8 ; charset=koi8-r", EncodingSniffer.MetaExtract.Found, "utf-8"),
        ];

        foreach ((string content, EncodingSniffer.MetaExtract expect, string? label) in rows)
        {
            EncodingSniffer.MetaExtract actual = EncodingSniffer.ExtractCharsetFromContent(content, out WhatwgEncoding encoding);

            Assert.AreEqual(expect, actual, content);
            if (label is not null)
            {
                Assert.IsTrue(EncodingLabels.TryGetEncoding(label, out WhatwgEncoding expected), label);
                Assert.AreEqual(expected, encoding, content);
            }
        }
    }

    [TestMethod]
    public void Meta_DuplicateAttribute_TheFirstOneWins()
    {
        (HtmlDecodeResult result, _) = Decode(Join(Latin1("<meta charset=windows-1251 charset=koi8-r>"), Bytes(0xC0)));

        Assert.AreEqual(WhatwgEncoding.Windows1251, result.Kind);
    }

    [TestMethod]
    public void Meta_CharsetAttributeAfterContent_NeedsNoPragma()
    {
        (HtmlDecodeResult result, _) = Decode(Join(Latin1("<meta content=\"charset=koi8-r\" charset=windows-1251>"), Bytes(0xC0)));

        // The charset attribute sets charset and clears the pragma requirement even after content set it.
        Assert.AreEqual(WhatwgEncoding.Windows1251, result.Kind);
    }

    [TestMethod]
    public void Meta_UnknownLabel_FallsBackWithPS3133()
    {
        (HtmlDecodeResult plain, int plainCount) = Decode(Join(Latin1("<meta charset=\"bogus-enc\">"), Bytes(0xC3, 0xA9)));
        (HtmlDecodeResult named, int namedCount) = Decode(Join(Latin1("<meta charset=\"bogus-enc\">"), Bytes(0xE9)), "windows-1252");

        Assert.EndsWith("\u00E9", plain.Text, StringComparison.Ordinal);
        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Fallback), (plain.Kind, plain.Source));
        Assert.AreEqual(1, plainCount);
        Assert.EndsWith("\u00E9", named.Text, StringComparison.Ordinal);
        Assert.AreEqual(WhatwgEncoding.Windows1252, named.Kind);
        Assert.AreEqual(1, namedCount);
    }

    [TestMethod]
    public void Meta_UnknownLabelFollowedByAKnownOne_UsesTheKnownOneWithoutADiagnostic()
    {
        (HtmlDecodeResult result, int count) = Decode(Join(Latin1("<meta charset=bogus><meta charset=windows-1251>"), Bytes(0xC0)));

        Assert.AreEqual(WhatwgEncoding.Windows1251, result.Kind);
        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void Meta_EncodingWithoutDotNetDecoder_FallsBackWithPS3133()
    {
        foreach (string label in new[] { "iso-8859-10", "latin6", "iso-8859-14", "iso-8859-16" })
        {
            (HtmlDecodeResult result, int count) = Decode(Join(Latin1("<meta charset=" + label + ">"), Bytes(0xC3, 0xA9)));

            Assert.EndsWith("\u00E9", result.Text, StringComparison.Ordinal);
            Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Fallback), (result.Kind, result.Source), label);
            Assert.AreEqual(1, count, label);
        }
    }

    [TestMethod]
    public void Meta_Utf16Label_ReadsAsUtf8AndXUserDefinedAsWindows1252()
    {
        (HtmlDecodeResult utf16, _) = Decode(Join(Latin1("<meta charset=utf-16le>"), Bytes(0xC3, 0xA9)));
        (HtmlDecodeResult utf16be, _) = Decode(Join(Latin1("<meta charset=\"UTF-16BE\">"), Bytes(0xC3, 0xA9)));
        (HtmlDecodeResult userDefined, _) = Decode(Join(Latin1("<meta charset=x-user-defined>"), Bytes(0xE9, 0x80)));

        Assert.EndsWith("\u00E9", utf16.Text, StringComparison.Ordinal);
        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Prescan), (utf16.Kind, utf16.Source));
        Assert.AreEqual(WhatwgEncoding.Utf8, utf16be.Kind);
        Assert.EndsWith("\u00E9\u20AC", userDefined.Text, StringComparison.Ordinal);
        Assert.AreEqual(WhatwgEncoding.Windows1252, userDefined.Kind);
    }

    [TestMethod]
    public void Meta_ReplacementLabel_DecodesToOneReplacementCharacter()
    {
        (HtmlDecodeResult result, int count) = Decode(Join(Latin1("<meta charset=iso-2022-kr>"), Latin1("<p>hello</p>")));
        (HtmlDecodeResult empty, _) = Decode([], "hz-gb-2312");

        Assert.AreEqual(Fffd, result.Text);
        Assert.AreEqual((WhatwgEncoding.Replacement, EncodingSource.Prescan), (result.Kind, result.Source));
        Assert.AreEqual(0, count);
        Assert.AreEqual(string.Empty, empty.Text);
    }

    [TestMethod]
    public void Prescan_StopsAfter1024Bytes()
    {
        string meta = "<meta charset=windows-1251>";
        byte[] atEnd = Join(Latin1(new string(' ', 1024 - meta.Length)), Latin1(meta), Bytes(0xC0));
        byte[] pastEnd = Join(Latin1(new string(' ', 1025 - meta.Length)), Latin1(meta), Bytes(0xC0));

        (HtmlDecodeResult found, _) = Decode(atEnd);
        (HtmlDecodeResult missed, _) = Decode(pastEnd);

        Assert.AreEqual((WhatwgEncoding.Windows1251, EncodingSource.Prescan), (found.Kind, found.Source));
        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Fallback), (missed.Kind, missed.Source));
        Assert.EndsWith(Fffd, missed.Text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Prescan_TagThatEndsPastTheWindow_IsNotUsed()
    {
        // The window ends inside the attribute value, so the prescan runs out of bytes and no encoding is declared.
        byte[] input = Join(Latin1(new string(' ', 1020)), Latin1("<meta charset=windows-1251>"), Bytes(0xC0));

        Assert.IsFalse(EncodingSniffer.TryPrescan(input, out _, out bool unknown));
        Assert.IsFalse(unknown);
    }

    [TestMethod]
    public void Prescan_Comments_AreSkipped()
    {
        (HtmlDecodeResult commented, _) = Decode(Join(Latin1("<!-- <meta charset=windows-1251> --><meta charset=koi8-r>"), Bytes(0xC1)));
        (HtmlDecodeResult shortComment, _) = Decode(Join(Latin1("<!--><meta charset=koi8-r>"), Bytes(0xC1)));
        (HtmlDecodeResult onlyComment, _) = Decode(Join(Latin1("<!-- <meta charset=windows-1251>"), Bytes(0xC3, 0xA9)));

        Assert.AreEqual(WhatwgEncoding.Koi8R, commented.Kind);
        Assert.AreEqual(WhatwgEncoding.Koi8R, shortComment.Kind);
        Assert.AreEqual(WhatwgEncoding.Utf8, onlyComment.Kind, "an unterminated comment hides the rest of the window");
        Assert.EndsWith("\u00E9", onlyComment.Text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Prescan_MetaInsideAnAttributeValueOrAnEndTag_IsNotAMeta()
    {
        (HtmlDecodeResult inAttribute, _) = Decode(Join(Latin1("<a title=\"<meta charset=koi8-r>\">"), Bytes(0xC3, 0xA9)));
        (HtmlDecodeResult inEndTag, _) = Decode(Join(Latin1("</p x=\"<meta charset=koi8-r>\">"), Bytes(0xC3, 0xA9)));
        (HtmlDecodeResult afterBogus, _) = Decode(Join(Latin1("<?php echo 1 ?><!doctype x></x><meta charset=koi8-r>"), Bytes(0xC1)));

        Assert.AreEqual(WhatwgEncoding.Utf8, inAttribute.Kind);
        Assert.AreEqual(WhatwgEncoding.Utf8, inEndTag.Kind);
        Assert.AreEqual(WhatwgEncoding.Koi8R, afterBogus.Kind);
    }

    [TestMethod]
    public void Prescan_XmlDeclaration_SelectsTheEncodingWhenNoMetaIsFound()
    {
        (HtmlDecodeResult result, _) = Decode(Join(Latin1("<?xml version=\"1.0\" encoding=\"windows-1251\"?><html></html>"), Bytes(0xC0)));
        (HtmlDecodeResult utf16, _) = Decode(Join(Latin1("<?xml version='1.0' encoding = 'UTF-16'?><p>"), Bytes(0xC3, 0xA9)));
        (HtmlDecodeResult spaced, int count) = Decode(Join(Latin1("<?xml version=\"1.0\" encoding=\"windows 1251\"?>"), Bytes(0xC3, 0xA9)));
        (HtmlDecodeResult metaWins, _) = Decode(Join(Latin1("<?xml version=\"1.0\" encoding=\"windows-1251\"?><meta charset=koi8-r>"), Bytes(0xC1)));

        Assert.EndsWith("\u0410", result.Text, StringComparison.Ordinal);
        Assert.AreEqual((WhatwgEncoding.Windows1251, EncodingSource.Prescan), (result.Kind, result.Source));
        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Prescan), (utf16.Kind, utf16.Source));
        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Fallback), (spaced.Kind, spaced.Source));
        Assert.AreEqual(0, count, "a label with a space is a failure of the XML step, which is not a declared label");
        Assert.EndsWith("\u0430", metaWins.Text, StringComparison.Ordinal);
        Assert.AreEqual(WhatwgEncoding.Koi8R, metaWins.Kind);
    }

    [TestMethod]
    public void Prescan_XmlDeclarationWithAnUnknownLabel_FallsBackWithPS3133()
    {
        (HtmlDecodeResult result, int count) = Decode(Join(Latin1("<?xml version=\"1.0\" encoding=\"nonsense\"?>"), Bytes(0xC3, 0xA9)));

        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Fallback), (result.Kind, result.Source));
        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void Prescan_Utf16XmlDeclarationWithoutAMark_IsDecodedAsUtf16()
    {
        const string Xml = "<?xml version=\"1.0\"?><p>\u3042</p>";

        (HtmlDecodeResult little, _) = Decode(new UnicodeEncoding(false, false).GetBytes(Xml));
        (HtmlDecodeResult big, _) = Decode(new UnicodeEncoding(true, false).GetBytes(Xml));

        Assert.AreEqual(Xml, little.Text);
        Assert.AreEqual((WhatwgEncoding.Utf16LE, EncodingSource.Prescan), (little.Kind, little.Source));
        Assert.AreEqual(Xml, big.Text);
        Assert.AreEqual(WhatwgEncoding.Utf16BE, big.Kind);
    }

    [TestMethod]
    public void Fallback_Default_IsUtf8WithoutADiagnostic()
    {
        (HtmlDecodeResult result, int count) = Decode(Bytes(0x61, 0xC3, 0xA9));

        Assert.AreEqual("a\u00E9", result.Text);
        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Fallback), (result.Kind, result.Source));
        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void Fallback_Label_IsResolvedThroughTheTable()
    {
        (HtmlDecodeResult latin1, int latin1Count) = Decode(Bytes(0xE9), "latin1");
        (HtmlDecodeResult padded, _) = Decode(Bytes(0xC0), " \tWINDOWS-1251\r\n");
        (HtmlDecodeResult utf16, _) = Decode(Bytes(0x61, 0x00, 0x42, 0x30), "UTF-16LE");

        Assert.AreEqual("\u00E9", latin1.Text);
        Assert.AreEqual((WhatwgEncoding.Windows1252, EncodingSource.Fallback), (latin1.Kind, latin1.Source));
        Assert.AreEqual(0, latin1Count);
        Assert.AreEqual("\u0410", padded.Text);
        Assert.AreEqual("a\u3042", utf16.Text);
    }

    [TestMethod]
    public void Fallback_UnknownOrUndecodableLabel_ReadsUtf8WithPS3133()
    {
        foreach (string label in new[] { "klingon", string.Empty, "iso-8859-16", "utf\u00E9" })
        {
            (HtmlDecodeResult result, int count) = Decode(Bytes(0xC3, 0xA9), label);

            Assert.AreEqual("\u00E9", result.Text, label);
            Assert.AreEqual(WhatwgEncoding.Utf8, result.Kind, label);
            Assert.AreEqual(1, count, label);
        }
    }

    [TestMethod]
    public void Decode_InvalidUtf8_BecomesOneReplacementPerMaximalSubpart()
    {
        // The UTF-8 decoder of the Encoding Standard: C0 is never a lead byte, a lone continuation is an error, a truncated sequence is one error
        // when the next byte is not a continuation, F0 needs 90..BF next, ED needs 80..9F next, and F4 needs 80..8F next.
        (byte[] Input, string Expected)[] rows =
        [
            (Bytes(0x41, 0xC0, 0xAF, 0x42), "A" + Fffd + Fffd + "B"),
            (Bytes(0xE2, 0x82, 0x41), Fffd + "A"),
            (Bytes(0xE2, 0x82), Fffd),
            (Bytes(0xF0, 0x80, 0x80, 0x80), Fffd + Fffd + Fffd + Fffd),
            (Bytes(0xED, 0xA0, 0x80), Fffd + Fffd + Fffd),
            (Bytes(0xF4, 0x90, 0x80, 0x80), Fffd + Fffd + Fffd + Fffd),
            (Bytes(0xFF, 0xFF), Fffd + Fffd),
            (Bytes(0xF0, 0x9F, 0x98, 0x80), "\U0001F600"),
        ];

        foreach ((byte[] input, string expected) in rows)
        {
            (HtmlDecodeResult result, _) = Decode(input);

            Assert.AreEqual(expected, result.Text, Convert.ToHexString(input));
        }
    }

    [TestMethod]
    public void Decode_InvalidUtf16_BecomesReplacementCharacters()
    {
        (HtmlDecodeResult loneHigh, _) = Decode(Bytes(0xFF, 0xFE, 0x00, 0xD8, 0x41, 0x00));
        (HtmlDecodeResult loneLow, _) = Decode(Bytes(0xFE, 0xFF, 0xDC, 0x00, 0x00, 0x41));
        (HtmlDecodeResult oddByte, _) = Decode(Bytes(0xFF, 0xFE, 0x41, 0x00, 0x42));
        (HtmlDecodeResult pair, _) = Decode(Bytes(0xFE, 0xFF, 0xD8, 0x3D, 0xDE, 0x00));

        Assert.AreEqual(Fffd + "A", loneHigh.Text);
        Assert.AreEqual(Fffd + "A", loneLow.Text);
        Assert.AreEqual("A" + Fffd, oddByte.Text);
        Assert.AreEqual("\U0001F600", pair.Text);
    }

    [TestMethod]
    public void Decode_RemovesNulCharacters()
    {
        (HtmlDecodeResult utf8, _) = Decode(Bytes(0x61, 0x00, 0x62, 0x00));
        (HtmlDecodeResult utf16, _) = Decode(Bytes(0xFF, 0xFE, 0x00, 0x00, 0x61, 0x00, 0x00, 0x00));
        (HtmlDecodeResult legacy, _) = Decode(Bytes(0x00, 0xE9, 0x00), "windows-1252");
        (HtmlDecodeResult onlyNul, _) = Decode(Bytes(0x00, 0x00));

        Assert.AreEqual("ab", utf8.Text);
        Assert.AreEqual("a", utf16.Text);
        Assert.AreEqual("\u00E9", legacy.Text);
        Assert.AreEqual(string.Empty, onlyNul.Text);
    }

    [TestMethod]
    public void Decode_Empty_IsEmptyUtf8()
    {
        (HtmlDecodeResult result, int count) = Decode([]);

        Assert.AreEqual(string.Empty, result.Text);
        Assert.AreEqual((WhatwgEncoding.Utf8, EncodingSource.Fallback), (result.Kind, result.Source));
        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void Decode_LegacyEncodings_UseTheIndexesOfTheStandard()
    {
        // Label, input bytes, expected text: a distinctive entry of the index of each encoding.
        (string Label, byte[] Input, string Expected)[] rows =
        [
            ("ibm866", Bytes(0x80, 0xF1), "\u0410\u0451"),
            ("iso-8859-2", Bytes(0xA1), "\u0104"),
            ("iso-8859-3", Bytes(0xA1), "\u0126"),
            ("iso-8859-4", Bytes(0xA1), "\u0104"),
            ("iso-8859-5", Bytes(0xA1), "\u0401"),
            ("iso-8859-6", Bytes(0xC1), "\u0621"),
            ("iso-8859-7", Bytes(0xC1), "\u0391"),
            ("iso-8859-8", Bytes(0xE0), "\u05D0"),
            ("iso-8859-8-i", Bytes(0xE0), "\u05D0"),
            ("iso-8859-13", Bytes(0xC0), "\u0104"),
            ("iso-8859-15", Bytes(0xA4), "\u20AC"),
            ("koi8-r", Bytes(0xC1), "\u0430"),
            ("koi8-u", Bytes(0xA4), "\u0454"),
            ("macintosh", Bytes(0x80), "\u00C4"),
            ("windows-874", Bytes(0xA1), "\u0E01"),
            ("windows-1250", Bytes(0x8A), "\u0160"),
            ("windows-1251", Bytes(0xC0), "\u0410"),
            ("windows-1252", Bytes(0x80, 0x81, 0x9F, 0xE9), "\u20AC\u0081\u0178\u00E9"),
            ("windows-1253", Bytes(0xC1), "\u0391"),
            ("windows-1254", Bytes(0xD0), "\u011E"),
            ("windows-1255", Bytes(0xE0), "\u05D0"),
            ("windows-1256", Bytes(0xC7), "\u0627"),
            ("windows-1257", Bytes(0xC0), "\u0104"),
            ("windows-1258", Bytes(0xC3), "\u0102"),
            ("x-mac-cyrillic", Bytes(0x80), "\u0410"),
            ("gbk", Bytes(0xB0, 0xA1), "\u554A"),
            ("gb18030", Bytes(0xB0, 0xA1), "\u554A"),
            ("big5", Bytes(0xA4, 0x40), "\u4E00"),
            ("euc-jp", Bytes(0xA4, 0xA2), "\u3042"),
            ("iso-2022-jp", Bytes(0x1B, 0x24, 0x42, 0x24, 0x22, 0x1B, 0x28, 0x42, 0x41), "\u3042A"),
            ("shift_jis", Bytes(0x82, 0xA0, 0xB1), "\u3042\uFF71"),
            ("euc-kr", Bytes(0xB0, 0xA1), "\uAC00"),
            ("x-user-defined", Bytes(0xE9), "\u00E9"),
        ];

        foreach ((string label, byte[] input, string expected) in rows)
        {
            (HtmlDecodeResult result, int count) = Decode(input, label);

            Assert.AreEqual(expected, result.Text, label);
            Assert.AreEqual(EncodingSource.Fallback, result.Source, label);
            Assert.AreEqual(0, count, label);
        }
    }

    [TestMethod]
    public void Decode_UnassignedByteOfASingleByteEncoding_IsAReplacementCharacter()
    {
        // The indexes of the standard have no entry for these bytes, which a .NET code page maps to a private-use character.
        (string Label, int Byte)[] rows =
        [
            ("windows-1253", 0xAA),
            ("windows-1253", 0xD2),
            ("windows-1255", 0xD9),
            ("windows-1257", 0xA1),
            ("windows-874", 0xDB),
            ("iso-8859-3", 0xA5),
            ("iso-8859-6", 0xA1),
            ("iso-8859-7", 0xAE),
            ("iso-8859-8", 0xBF),
        ];

        foreach ((string label, int value) in rows)
        {
            (HtmlDecodeResult result, _) = Decode(Bytes(0x41, value, 0x42), label);

            Assert.AreEqual("A" + Fffd + "B", result.Text, label + " " + value.ToString("X2", CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Decode_Macintosh_KeepsTheAppleLogo()
    {
        // The index of macintosh maps 0xF0 to U+F8FF.
        (HtmlDecodeResult result, _) = Decode(Bytes(0xF0), "macintosh");

        Assert.AreEqual("\uF8FF", result.Text);
    }

    [TestMethod]
    public void Decode_Windows1252_MapsTheC1BytesToControlCharacters()
    {
        (HtmlDecodeResult result, _) = Decode(Bytes(0x8D, 0x41), "windows-1252");

        Assert.AreEqual("\u008DA", result.Text);
    }

    [TestMethod]
    public void Decode_MoreCharactersThanMaxInputChars_Throws()
    {
        var limits = new HtmlImportLimits { MaxInputChars = 5 };
        byte[] ok = Latin1("abcde");
        byte[] multibyte = Bytes(0xC3, 0xA9, 0xC3, 0xA9, 0xC3, 0xA9, 0xC3, 0xA9, 0xC3, 0xA9);
        byte[] tooLong = Latin1("abcdef");

        Assert.AreEqual("abcde", Decode(ok, null, limits).Result.Text);
        Assert.AreEqual(5, Decode(multibyte, null, limits).Result.Text.Length, "the limit counts characters, not bytes");
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Decode(tooLong, null, limits));

        Assert.AreEqual("HtmlImportLimits.MaxInputChars", exception.LimitId.Name);
        Assert.AreEqual(5, exception.ConfiguredValue);
        Assert.AreEqual(6, exception.ObservedValue);
    }

    [TestMethod]
    public void Decode_WithoutADiagnosticsAggregator_StillFallsBack()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        HtmlDecodeResult result = EncodingSniffer.Decode(Latin1("<meta charset=nonsense>caf\u00E9"), "klingon", HtmlImportLimits.Default, guard);

        Assert.AreEqual(WhatwgEncoding.Utf8, result.Kind);
    }

    [TestMethod]
    public void Decode_NullArguments_Throw()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        Assert.ThrowsExactly<ArgumentNullException>(() => EncodingSniffer.Decode([], null, null!, guard));
        Assert.ThrowsExactly<ArgumentNullException>(() => EncodingSniffer.Decode([], null, HtmlImportLimits.Default, null!));
    }

    [TestMethod]
    public void Labels_TableOfTheStandard_ResolvesToTheStandardNames()
    {
        // Samples from encodings.json of the Encoding Standard: at least one label per encoding and the aliases that are easy to get wrong.
        (string Label, string Name)[] rows =
        [
            ("unicode-1-1-utf-8", "UTF-8"), ("utf8", "UTF-8"), ("x-unicode20utf8", "UTF-8"), ("cp866", "IBM866"), ("l2", "ISO-8859-2"), ("latin3", "ISO-8859-3"),
            ("l4", "ISO-8859-4"), ("cyrillic", "ISO-8859-5"), ("asmo-708", "ISO-8859-6"), ("greek8", "ISO-8859-7"), ("visual", "ISO-8859-8"), ("logical", "ISO-8859-8-I"),
            ("l6", "ISO-8859-10"), ("iso885913", "ISO-8859-13"), ("iso8859-14", "ISO-8859-14"), ("l9", "ISO-8859-15"), ("iso-8859-16", "ISO-8859-16"), ("koi", "KOI8-R"),
            ("koi8-ru", "KOI8-U"), ("x-mac-roman", "macintosh"), ("tis-620", "windows-874"), ("iso-8859-11", "windows-874"), ("x-cp1250", "windows-1250"),
            ("cp1251", "windows-1251"), ("ascii", "windows-1252"), ("us-ascii", "windows-1252"), ("iso-8859-1", "windows-1252"), ("latin1", "windows-1252"),
            ("l1", "windows-1252"), ("cp1253", "windows-1253"), ("iso-8859-9", "windows-1254"), ("latin5", "windows-1254"), ("cp1255", "windows-1255"),
            ("windows-1256", "windows-1256"), ("cp1257", "windows-1257"), ("x-cp1258", "windows-1258"), ("x-mac-ukrainian", "x-mac-cyrillic"), ("gb2312", "GBK"),
            ("x-gbk", "GBK"), ("gb18030", "gb18030"), ("big5-hkscs", "Big5"), ("x-x-big5", "Big5"), ("x-euc-jp", "EUC-JP"), ("csiso2022jp", "ISO-2022-JP"),
            ("sjis", "Shift_JIS"), ("windows-31j", "Shift_JIS"), ("ms_kanji", "Shift_JIS"), ("windows-949", "EUC-KR"), ("korean", "EUC-KR"), ("hz-gb-2312", "replacement"),
            ("iso-2022-kr", "replacement"), ("replacement", "replacement"), ("unicodefffe", "UTF-16BE"), ("utf-16be", "UTF-16BE"), ("unicode", "UTF-16LE"),
            ("ucs-2", "UTF-16LE"), ("utf-16", "UTF-16LE"), ("x-user-defined", "x-user-defined"),
        ];

        foreach ((string label, string name) in rows)
        {
            Assert.IsTrue(EncodingLabels.TryGetEncoding(label, out WhatwgEncoding encoding), label);
            Assert.AreEqual(name, EncodingLabels.GetName(encoding), label);
        }
    }

    [TestMethod]
    public void Labels_Matching_IgnoresAsciiCaseAndSurroundingAsciiWhitespaceOnly()
    {
        Assert.IsTrue(EncodingLabels.TryGetEncoding("\t\n\f\r UTF-8 \t", out WhatwgEncoding trimmed));
        Assert.AreEqual(WhatwgEncoding.Utf8, trimmed);
        Assert.IsTrue(EncodingLabels.TryGetEncoding("Shift_JIS", out WhatwgEncoding shift));
        Assert.AreEqual(WhatwgEncoding.ShiftJis, shift);
        Assert.IsTrue(EncodingLabels.TryGetEncoding("ISO_8859-1:1987", out WhatwgEncoding colon));
        Assert.AreEqual(WhatwgEncoding.Windows1252, colon);

        Assert.IsFalse(EncodingLabels.TryGetEncoding(string.Empty, out _));
        Assert.IsFalse(EncodingLabels.TryGetEncoding("   ", out _));
        Assert.IsFalse(EncodingLabels.TryGetEncoding("utf 8", out _));
        Assert.IsFalse(EncodingLabels.TryGetEncoding("utf-8\u00A0", out _), "a no-break space is not ASCII white space");
        Assert.IsFalse(EncodingLabels.TryGetEncoding("\u212Aoi8-r", out _), "the Kelvin sign does not fold to k");
        Assert.IsFalse(EncodingLabels.TryGetEncoding("\u0131so-8859-1", out _), "dotless i does not fold to i");
        Assert.IsFalse(EncodingLabels.TryGetEncoding("\u017Fjis", out _), "long s does not fold to s");
        Assert.IsFalse(EncodingLabels.TryGetEncoding("utf-8" + new string('x', 40), out _));
        Assert.IsFalse(EncodingLabels.TryGetEncoding("windows-1251x", out _));
        Assert.IsFalse(EncodingLabels.TryGetEncoding("utf-", out _));
    }

    [TestMethod]
    public void Labels_EveryEncoding_HasADistinctNameThatIsItsOwnLabel()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (WhatwgEncoding encoding in Enum.GetValues<WhatwgEncoding>())
        {
            string name = EncodingLabels.GetName(encoding);

            Assert.IsTrue(names.Add(name), name);
            Assert.IsTrue(EncodingLabels.TryGetEncoding(name, out WhatwgEncoding roundTrip), name);
            Assert.AreEqual(encoding, roundTrip, name);
        }

        Assert.HasCount(40, names);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EncodingLabels.GetName((WhatwgEncoding)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EncodingLabels.CreateDecoder((WhatwgEncoding)99));
    }

    [TestMethod]
    public void Labels_Decoders_ExistForEveryEncodingExceptTheOnesWithoutADotNetTable()
    {
        WhatwgEncoding[] without = [WhatwgEncoding.Replacement, WhatwgEncoding.Iso8859_10, WhatwgEncoding.Iso8859_14, WhatwgEncoding.Iso8859_16];

        foreach (WhatwgEncoding encoding in Enum.GetValues<WhatwgEncoding>())
        {
            System.Text.Encoding? decoder = EncodingLabels.CreateDecoder(encoding);

            Assert.AreEqual(without.Contains(encoding), decoder is null, encoding.ToString());
        }
    }
}
