// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Export.Web.Html;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html;

/// <summary>
/// Tests of the escaping of every context of spec 30 section 6.4 (T30.01.02, FR-WEB-004): the same corpus of hostile inputs goes through each
/// context and each context keeps its own promise (nothing that can open a tag, leave an attribute or a string, or end a script) and gives the text back
/// when it is decoded the way a browser decodes it. The decoders and the expected strings below are written out here and share no code with the
/// escaper.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-004")]
public sealed class HtmlEscaperTests
{
    private const char Replacement = '\uFFFD';

    // The classic payloads, written so that each one tries to leave the context that it is placed in.
    private static readonly string[] s_payloads =
    [
        "<script>alert(1)</script>",
        "</script><script>alert(1)</script>",
        "</SCRIPT >",
        "</style><script>alert(1)</script>",
        "<!--",
        "-->",
        "<!-- <script>",
        "<![CDATA[x]]>",
        "<img src=x onerror=alert(1)>",
        "<svg/onload=alert(1)>",
        "\" onmouseover=\"alert(1)",
        "' onmouseover='alert(1)",
        "\"><script>alert(1)</script>",
        "'><script>alert(1)</script>",
        "&lt;script&gt;",
        "&#60;script&#62;",
        "&amp;amp;",
        "javascript:alert(1)",
        "JaVaScRiPt:alert(1)",
        "java\tscript:alert(1)",
        "java\nscript:alert(1)",
        "java\rscript:alert(1)",
        "\u0001javascript:alert(1)",
        " javascript:alert(1)",
        "\u00A0javascript:alert(1)",
        "jav&#x61;script:alert(1)",
        "jav&#97;script:alert(1)",
        "vbscript:msgbox(1)",
        "data:text/html,<script>alert(1)</script>",
        "\\\"; alert(1); //",
        "');alert(1);//",
        "}</style><script>alert(1)</script>",
        "url(javascript:alert(1))",
        "expression(alert(1))",
        "\u2028\u2029",
        "a\0b",
        "\0",
        "\uD800",
        "\uDC00",
        "x\uD800y",
        "\uD800\uD800",
        "\uDC00\uD800",
        "\uFFFE\uFFFF\uFDD0",
        "\u0085\u007F\u009F",
        "\u200Etext\u202E",
        "\uD83D\uDE00 emoji",
        "caf\u00E9 \u65E5\u672C\u8A9E",
        "",
        "%",
        "%%41%4",
        "a b",
    ];

    private static readonly string[] s_obfuscatedSchemes =
    [
        "java\tscript:alert(1)",
        "java\nscript:alert(1)",
        "java\rscript:alert(1)",
        "\u0001javascript:alert(1)",
        "\u001Fjavascript:alert(1)",
        " javascript:alert(1)",
        "\tjavascript:alert(1)",
        "\njavascript:alert(1)",
        "jav&#x61;script:alert(1)",
        "jav&#97;script:alert(1)",
        "java\u0000script:alert(1)",
    ];

    private static List<string> RandomTexts(int seed, int count)
    {
        char[] pool = "ab <>&\"'\\/`%\t\r\n\0\u0001\u007F\u0085\u00A0\u00E9\u2028\u2029\uFFFE\uFFFF\uFDD0\uD800\uDC00\uD83D\uDE00-_;:()".ToCharArray();
        var random = new Random(seed);
        var texts = new List<string>();
        for (int i = 0; i < count; i++)
        {
            var sb = new StringBuilder();
            int length = random.Next(0, 24);
            for (int k = 0; k < length; k++)
            {
                sb.Append(pool[random.Next(pool.Length)]);
            }

            texts.Add(sb.ToString());
        }

        return texts;
    }

    // What an HTML parser makes of text: only the four entities that the escaper writes, and CR and CRLF as LF.
    private static string DecodeEntities(string html)
    {
        return html.Replace("&lt;", "<", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&quot;", "\"", StringComparison.Ordinal).Replace("&amp;", "&", StringComparison.Ordinal);
    }

    // The text that the escaper promises to give back: line ends normalized, everything HTML forbids replaced by U+FFFD.
    private static string Expected(string text)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                sb.Append('\n');
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
            }
            else if (c is '\t' or '\n' || (c >= ' ' && c < '\u007F') || (c >= '\u00A0' && !char.IsSurrogate(c) && !IsNoncharacter(c)))
            {
                sb.Append(c);
            }
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) && !IsNoncharacter(char.ConvertToUtf32(c, text[i + 1])))
            {
                sb.Append(c).Append(text[i + 1]);
                i++;
            }
            else
            {
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                }

                sb.Append(Replacement);
            }
        }

        return sb.ToString();
    }

    private static bool IsNoncharacter(int scalar)
    {
        return (scalar >= 0xFDD0 && scalar <= 0xFDEF) || (scalar % 0x10000) >= 0xFFFE;
    }

    // What a browser reads as the scheme of a URL (WHATWG URL, scheme start state), or null for a relative reference: leading and trailing
    // C0 controls and spaces are stripped, tabs and line ends are removed anywhere, and the scheme is letters, digits, + - . before a colon.
    private static string? BrowserScheme(string url)
    {
        string trimmed = url.Trim([.. Enumerable.Range(0, 0x21).Select(static i => (char)i)]);
        string text = new([.. trimmed.Where(static c => c is not ('\t' or '\n' or '\r'))]);
        if (text.Length == 0 || !char.IsAsciiLetter(text[0]))
        {
            return null;
        }

        for (int i = 1; i < text.Length; i++)
        {
            if (text[i] == ':')
            {
                return text[..i].ToLowerInvariant();
            }

            if (!(char.IsAsciiLetterOrDigit(text[i]) || text[i] is '+' or '-' or '.'))
            {
                return null;
            }
        }

        return null;
    }

    // ------------------------------------------------------------------ HTML text

    [TestMethod]
    public void EscapeText_AmpersandAndAngleBrackets_AreEntities_AndQuotesAreNot()
    {
        Assert.AreEqual("a &amp; b &lt; c &gt; d \"q\" 'x'", HtmlEscaper.EscapeText("a & b < c > d \"q\" 'x'"));
    }

    [TestMethod]
    [DataRow("</script><script>alert(1)</script>", "&lt;/script&gt;&lt;script&gt;alert(1)&lt;/script&gt;")]
    [DataRow("<!-- x -->", "&lt;!-- x --&gt;")]
    [DataRow("<img src=x onerror=alert(1)>", "&lt;img src=x onerror=alert(1)&gt;")]
    [DataRow("&lt;", "&amp;lt;")]
    [DataRow("&#60;", "&amp;#60;")]
    [DataRow("<![CDATA[x]]>", "&lt;![CDATA[x]]&gt;")]
    public void EscapeText_HostileMarkup_IsNeutralized(string input, string expected)
    {
        Assert.AreEqual(expected, HtmlEscaper.EscapeText(input));
    }

    [TestMethod]
    public void EscapeText_NullAndEmpty_AreEmpty()
    {
        Assert.AreEqual(string.Empty, HtmlEscaper.EscapeText(null));
        Assert.AreEqual(string.Empty, HtmlEscaper.EscapeText(string.Empty));
    }

    [TestMethod]
    public void EscapeText_NulAndOtherControls_BecomeTheReplacementCharacter()
    {
        Assert.AreEqual("a\uFFFDb", HtmlEscaper.EscapeText("a\0b"));
        Assert.AreEqual("\uFFFD\uFFFD\uFFFD\uFFFD\uFFFD", HtmlEscaper.EscapeText("\u0001\u001F\u007F\u0085\u009F"));
        Assert.AreEqual("a\tb\nc", HtmlEscaper.EscapeText("a\tb\nc"), "Tab and line feed are allowed.");
        Assert.AreEqual("\uFFFD", HtmlEscaper.EscapeText("\u000C"), "Form feed is replaced; the writer never needs it.");
    }

    [TestMethod]
    public void EscapeText_CarriageReturn_BecomesLineFeedWithoutDoubling()
    {
        Assert.AreEqual("a\nb", HtmlEscaper.EscapeText("a\rb"));
        Assert.AreEqual("a\nb", HtmlEscaper.EscapeText("a\r\nb"));
        Assert.AreEqual("a\n\nb", HtmlEscaper.EscapeText("a\n\rb"), "LF CR is two line ends.");
        Assert.AreEqual("\n\n", HtmlEscaper.EscapeText("\r\r"));
    }

    [TestMethod]
    public void EscapeText_LoneSurrogate_BecomesTheReplacementCharacter()
    {
        // Not a DataRow: attribute arguments are stored as UTF-8 and cannot hold a lone surrogate.
        Assert.AreEqual("\uFFFD", HtmlEscaper.EscapeText("\uD800"));
        Assert.AreEqual("\uFFFD", HtmlEscaper.EscapeText("\uDC00"));
        Assert.AreEqual("x\uFFFD", HtmlEscaper.EscapeText("x\uD800"));
        Assert.AreEqual("\uFFFDx", HtmlEscaper.EscapeText("\uD800x"));
        Assert.AreEqual("\uFFFD\uFFFD", HtmlEscaper.EscapeText("\uD800\uD800"));
        Assert.AreEqual("\uFFFD\uFFFD", HtmlEscaper.EscapeText("\uDC00\uD800"));
        Assert.AreEqual("\uFFFD\uD83D\uDE00", HtmlEscaper.EscapeText("\uD83D\uD83D\uDE00"), "A lone high surrogate before a pair does not break the pair.");
    }

    [TestMethod]
    public void EscapeUrl_LoneSurrogate_BecomesTheEscapedReplacementCharacter()
    {
        Assert.AreEqual("%EF%BF%BD", HtmlEscaper.EscapeUrl("\uD800"));
        Assert.AreEqual("x%EF%BF%BDy", HtmlEscaper.EscapeUrl("x\uDC00y"));
        Assert.AreEqual("%EF%BF%BD%F0%9F%98%80", HtmlEscaper.EscapeUrl("\uD83D\uD83D\uDE00"));
    }

    [TestMethod]
    public void EscapeCssString_LoneSurrogate_IsTheEscapedReplacementCharacter()
    {
        Assert.AreEqual("\\fffd ", HtmlEscaper.EscapeCssString("\uD800"));
        Assert.AreEqual("a\\fffd b", HtmlEscaper.EscapeCssString("a\uDC00b"));
    }

    [TestMethod]
    public void JsonString_LoneSurrogate_IsTheEscapedReplacementCharacter()
    {
        Assert.AreEqual("\"\\ufffd\"", HtmlEscaper.JsonString("\uD800"));
        Assert.AreEqual("\"a\\ufffdb\"", HtmlEscaper.JsonString("a\uDC00b"));
        Assert.AreEqual("\"\\ufffd\uD83D\uDE00\"", HtmlEscaper.JsonString("\uD83D\uD83D\uDE00"));
    }

    [TestMethod]
    public void EscapeText_ValidPairAndNonAsciiText_AreKept_AndNoncharactersAreNot()
    {
        Assert.AreEqual("\uD83D\uDE00 caf\u00E9 \u65E5\u672C\u8A9E \u00A0 \u2028\u2029", HtmlEscaper.EscapeText("\uD83D\uDE00 caf\u00E9 \u65E5\u672C\u8A9E \u00A0 \u2028\u2029"));
        Assert.AreEqual("\uFFFD\uFFFD\uFFFD\uFFFD", HtmlEscaper.EscapeText("\uFFFE\uFFFF\uFDD0\uFDEF"));
        Assert.AreEqual("\uFFFD", HtmlEscaper.EscapeText("\uD87F\uDFFE"), "U+1FFFE is a noncharacter.");
        Assert.AreEqual("\uFFFD", HtmlEscaper.EscapeText("\uDBFF\uDFFF"), "U+10FFFF is a noncharacter.");
        Assert.AreEqual("\uD800\uDC00", HtmlEscaper.EscapeText("\uD800\uDC00"), "U+10000 is a character.");
    }

    [TestMethod]
    public void EscapeText_EveryPayload_LeavesNothingThatOpensATagAndDecodesToTheText()
    {
        foreach (string payload in s_payloads.Concat(RandomTexts(7, 400)))
        {
            string output = HtmlEscaper.EscapeText(payload);

            AssertAbsent('<', output, payload);
            AssertAbsent('>', output, payload);
            Assert.AreEqual(Expected(payload), DecodeEntities(output), "Round trip of: " + payload);
        }
    }

    // ------------------------------------------------------------------ attribute values

    [TestMethod]
    public void EscapeAttribute_QuoteAmpersandAndAngleBrackets_AreEntities_AndApostropheIsNot()
    {
        Assert.AreEqual("&quot;a&quot; &amp; &lt;b&gt; 'c'", HtmlEscaper.EscapeAttribute("\"a\" & <b> 'c'"));
    }

    [TestMethod]
    [DataRow("\" onmouseover=\"alert(1)", "&quot; onmouseover=&quot;alert(1)")]
    [DataRow("\"><script>alert(1)</script>", "&quot;&gt;&lt;script&gt;alert(1)&lt;/script&gt;")]
    [DataRow("&quot;", "&amp;quot;")]
    public void EscapeAttribute_BreakoutAttempts_StayInsideTheValue(string input, string expected)
    {
        Assert.AreEqual(expected, HtmlEscaper.EscapeAttribute(input));
    }

    [TestMethod]
    public void EscapeAttribute_EveryPayload_CannotLeaveTheDoubleQuotes()
    {
        foreach (string payload in s_payloads.Concat(RandomTexts(11, 400)))
        {
            string element = "<a title=\"" + HtmlEscaper.EscapeAttribute(payload) + "\">";

            Assert.AreEqual(2, element.Count(static c => c == '"'), "Only the two delimiters may be quotes: " + payload);
            Assert.AreEqual(1, element.Count(static c => c == '<'), payload);
            Assert.AreEqual(1, element.Count(static c => c == '>'), payload);
            string value = element["<a title=\"".Length..^2];
            Assert.AreEqual(Expected(payload), DecodeEntities(value), "Round trip of: " + payload);
        }
    }

    [TestMethod]
    public void EscapeAttribute_NullAndEmpty_AreEmpty()
    {
        Assert.AreEqual(string.Empty, HtmlEscaper.EscapeAttribute(null));
        Assert.AreEqual(string.Empty, HtmlEscaper.EscapeAttribute(string.Empty));
    }

    // ------------------------------------------------------------------ URLs

    [TestMethod]
    [DataRow("https://example.com/a b?x=1&y=2#frag", "https://example.com/a%20b?x=1&amp;y=2#frag")]
    [DataRow("http://[::1]:8080/p?q=a+b,c;d=e@f", "http://[::1]:8080/p?q=a+b,c;d=e@f")]
    [DataRow("mailto:a@b.c?subject=Hi there", "mailto:a@b.c?subject=Hi%20there")]
    [DataRow("../images/a.png", "../images/a.png")]
    [DataRow("#section-2", "#section-2")]
    [DataRow("a'b(c)d*e!f$g", "a'b(c)d*e!f$g")]
    [DataRow("a\"b<c>d\\e`f{g}h|i^j", "a%22b%3Cc%3Ed%5Ce%60f%7Bg%7Dh%7Ci%5Ej")]
    public void EscapeUrl_EncodesWhatIsOutsideTheUriCharacterSet(string input, string expected)
    {
        Assert.AreEqual(expected, HtmlEscaper.EscapeUrl(input));
    }

    [TestMethod]
    [DataRow("caf\u00E9", "caf%C3%A9")]
    [DataRow("\u20AC", "%E2%82%AC")]
    [DataRow("\uD83D\uDE00", "%F0%9F%98%80")]
    [DataRow("\0", "%00")]
    [DataRow("\u0001\u007F", "%01%7F")]
    [DataRow("\t\r\n", "%09%0D%0A")]
    [DataRow("\uFFFE", "%EF%BF%BD")]
    [DataRow("\u2028", "%E2%80%A8")]
    public void EscapeUrl_NonAsciiAndControls_BecomeUtf8PercentEscapes(string input, string expected)
    {
        Assert.AreEqual(expected, HtmlEscaper.EscapeUrl(input));
    }

    [TestMethod]
    [DataRow("100%", "100%25")]
    [DataRow("%41", "%41")]
    [DataRow("%4", "%254")]
    [DataRow("%zz", "%25zz")]
    [DataRow("%%41", "%25%41")]
    [DataRow("a%e2%82%acb", "a%e2%82%acb")]
    [DataRow("%", "%25")]
    public void EscapeUrl_PercentSign_StaysOnlyWhenItStartsAValidEscape(string input, string expected)
    {
        Assert.AreEqual(expected, HtmlEscaper.EscapeUrl(input));
    }

    [TestMethod]
    public void EscapeUrl_SchemeTricksThatBrowsersIgnore_NoLongerReadAsAScheme()
    {
        foreach (string payload in s_obfuscatedSchemes)
        {
            string output = DecodeEntities(HtmlEscaper.EscapeUrl(payload));

            Assert.IsNull(BrowserScheme(output), "A browser must read a relative reference, not a scheme: " + payload + " -> " + output);
        }
    }

    [TestMethod]
    public void EscapeUrl_PlainScheme_IsNotDecidedHere_TheUrlPolicyDoes()
    {
        // The escaper only encodes. A URL that reads as a scheme before and after is the URL policy's to refuse (T30.01.03, FR-WEB-005).
        Assert.AreEqual("javascript:alert(1)", HtmlEscaper.EscapeUrl("javascript:alert(1)"));
        Assert.AreEqual("javascript", BrowserScheme(HtmlEscaper.EscapeUrl("JaVaScRiPt:alert(1)")));
    }

    [TestMethod]
    public void EscapeUrl_EveryPayload_HoldsOnlyUriCharactersAndAmpersandEntities()
    {
        foreach (string payload in s_payloads.Concat(RandomTexts(13, 400)))
        {
            string output = HtmlEscaper.EscapeUrl(payload);

            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(output, @"^([A-Za-z0-9\-._~:/?#\[\]@!$'()*+,;=%]|&amp;)*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant),
                "Unexpected character in: " + output + " (from " + payload + ")");
        }
    }

    [TestMethod]
    public void EncodePathSegment_EverythingButUnreservedIsEscaped()
    {
        Assert.AreEqual("a%20b%2Fc%25d%20%C3%A9", HtmlEscaper.EncodePathSegment("a b/c%d \u00E9"));
        Assert.AreEqual("AZaz09-._~", HtmlEscaper.EncodePathSegment("AZaz09-._~"));
        Assert.AreEqual("%3F%23%26%3D%3A%40%2B", HtmlEscaper.EncodePathSegment("?#&=:@+"));
        Assert.AreEqual("%F0%9F%98%80%EF%BF%BD", HtmlEscaper.EncodePathSegment("\uD83D\uDE00\uD800"));
        Assert.AreEqual(string.Empty, HtmlEscaper.EncodePathSegment(null));
    }

    // ------------------------------------------------------------------ CSS

    [TestMethod]
    [DataRow("Segoe UI", "Segoe\\20 UI")]
    [DataRow("a\"b", "a\\22 b")]
    [DataRow("a'b", "a\\27 b")]
    [DataRow("a\\b", "a\\5c b")]
    [DataRow("a\nb", "a\\a b")]
    [DataRow("a\rb", "a\\d b")]
    [DataRow("a\u2028b", "a\\2028 b")]
    [DataRow("a\0b", "a\\fffd b")]
    [DataRow("a-b_c9", "a-b_c9")]
    [DataRow("caf\u00E9 \u65E5\u672C", "caf\u00E9\\20 \u65E5\u672C")]
    [DataRow("e\u0301", "e\\301 ")]
    [DataRow("\uD83D\uDE00", "\\1f600 ")]
    [DataRow("\uFFFF", "\\fffd ")]
    [DataRow("", "")]
    public void EscapeCssString_EscapesEverythingButLettersAndDigits(string input, string expected)
    {
        Assert.AreEqual(expected, HtmlEscaper.EscapeCssString(input));
    }

    [TestMethod]
    public void CssString_AddsDoubleQuotes_AndNullIsTheEmptyString()
    {
        Assert.AreEqual("\"Segoe\\20 UI\"", HtmlEscaper.CssString("Segoe UI"));
        Assert.AreEqual("\"\"", HtmlEscaper.CssString(null));
    }

    [TestMethod]
    [DataRow("1abc", "\\31 abc")]
    [DataRow("-1a", "-\\31 a")]
    [DataRow("--x", "--x")]
    [DataRow("-", "\\-")]
    [DataRow("-a", "-a")]
    [DataRow("a1", "a1")]
    [DataRow("a-1", "a-1")]
    [DataRow("my class", "my\\20 class")]
    [DataRow("9", "\\39 ")]
    public void EscapeCssIdentifier_ProtectsTheStartOfTheIdentifier(string input, string expected)
    {
        Assert.AreEqual(expected, HtmlEscaper.EscapeCssIdentifier(input));
    }

    [TestMethod]
    public void EscapeCssString_EveryPayload_CannotLeaveTheStringOrTheDeclaration()
    {
        foreach (string payload in s_payloads.Concat(RandomTexts(17, 400)))
        {
            string output = HtmlEscaper.EscapeCssString(payload);

            foreach (char c in output)
            {
                Assert.IsTrue(
                    char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '\\' or ' ' || (c >= '\u00A0' && char.IsLetterOrDigit(c)) || char.IsSurrogate(c),
                    "Unexpected character U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + " in: " + output + " (from " + payload + ")");
            }

            Assert.AreEqual(ExpectedCss(payload), DecodeCss(output), "Round trip of: " + payload);
        }
    }

    // Escaping keeps every character, except that NUL, surrogates without a partner and noncharacters read as U+FFFD (CSS Syntax 3 section 4.3.7).
    private static string ExpectedCss(string text)
    {
        var sb = new StringBuilder();
        foreach (char c in ReplaceLoneSurrogates(text))
        {
            sb.Append(c == '\0' || c is '\uFFFE' or '\uFFFF' || (c >= '\uFDD0' && c <= '\uFDEF') ? Replacement : c);
        }

        return sb.ToString();
    }

    // CSS Syntax 3 section 4.3.7: backslash, one to six hex digits, one optional white space; NUL, surrogates and out-of-range values are U+FFFD;
    // any other character after a backslash stands for itself.
    private static string DecodeCss(string css)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < css.Length; i++)
        {
            if (css[i] != '\\')
            {
                sb.Append(css[i]);
                continue;
            }

            int digits = 0;
            int value = 0;
            while (digits < 6 && i + 1 + digits < css.Length && char.IsAsciiHexDigit(css[i + 1 + digits]))
            {
                value = (value * 16) + Convert.ToInt32(css[i + 1 + digits].ToString(), 16);
                digits++;
            }

            if (digits == 0)
            {
                sb.Append(css[i + 1]);
                i++;
                continue;
            }

            i += digits;
            if (i + 1 < css.Length && css[i + 1] == ' ')
            {
                i++;
            }

            bool invalid = value == 0 || value > 0x10FFFF || (value >= 0xD800 && value <= 0xDFFF);
            sb.Append(invalid ? "\uFFFD" : char.ConvertFromUtf32(value));
        }

        return sb.ToString();
    }

    // ------------------------------------------------------------------ JSON in a script element

    [TestMethod]
    [DataRow("</script>", "\"\\u003c/script\\u003e\"")]
    [DataRow("<!--", "\"\\u003c!--\"")]
    [DataRow("-->", "\"--\\u003e\"")]
    [DataRow("a&b", "\"a\\u0026b\"")]
    [DataRow("\u2028", "\"\\u2028\"")]
    [DataRow("\u2029", "\"\\u2029\"")]
    [DataRow("say \"hi\" \\ done", "\"say \\\"hi\\\" \\\\ done\"")]
    [DataRow("\b\f\n\r\t", "\"\\b\\f\\n\\r\\t\"")]
    [DataRow("\0\u0001\u001F", "\"\\u0000\\u0001\\u001f\"")]
    [DataRow("\u007F\u0085\u009F", "\"\\u007f\\u0085\\u009f\"")]
    [DataRow("\uFFFF\uFDD0", "\"\\uffff\\ufdd0\"")]
    [DataRow("\uD87F\uDFFE", "\"\\ud87f\\udffe\"")]
    [DataRow("caf\u00E9 \u65E5 \uD83D\uDE00", "\"caf\u00E9 \u65E5 \uD83D\uDE00\"")]
    [DataRow("", "\"\"")]
    public void JsonString_HostileAndSpecialCharacters_AreEscapedAsStated(string input, string expected)
    {
        Assert.AreEqual(expected, HtmlEscaper.JsonString(input));
    }

    [TestMethod]
    public void JsonString_Null_IsTheEmptyString()
    {
        Assert.AreEqual("\"\"", HtmlEscaper.JsonString(null));
    }

    [TestMethod]
    public void JsonString_EveryPayload_ParsesBackAndCannotEndTheScript()
    {
        foreach (string payload in s_payloads.Concat(RandomTexts(19, 400)))
        {
            string output = HtmlEscaper.JsonString(payload);

            AssertAbsent('<', output, payload);
            AssertAbsent('>', output, payload);
            AssertAbsent('&', output, payload);
            AssertAbsent('\u2028', output, payload);
            AssertAbsent('\u2029', output, payload);
            Assert.IsFalse(output.Any(static c => c < ' ' || (c >= '\u007F' && c < '\u00A0')), "No control character may remain: " + payload);

            string expected = ReplaceLoneSurrogates(payload);
            using var document = JsonDocument.Parse(output);
            Assert.AreEqual(expected, document.RootElement.GetString(), "Round trip of: " + payload);
        }
    }

    private static void AssertAbsent(char c, string output, string context)
    {
        Assert.IsFalse(output.Contains(c, StringComparison.Ordinal), "U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + " in the output of: " + context);
    }

    private static string ReplaceLoneSurrogates(string text)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                sb.Append(text[i]).Append(text[i + 1]);
                i++;
            }
            else
            {
                sb.Append(char.IsSurrogate(text[i]) ? Replacement : text[i]);
            }
        }

        return sb.ToString();
    }

    [TestMethod]
    public void HardenJson_FiveCharactersInsideStrings_BecomeUnicodeEscapes_AndTheValueIsUnchanged()
    {
        const string Json = "{\"a\":\"</script><!--&\u2028\u2029\",\"b\":[1,true,null],\"c\":{\"d\":\"x>y\"}}";

        string output = HtmlEscaper.HardenJson(Json);

        Assert.AreEqual("{\"a\":\"\\u003c/script\\u003e\\u003c!--\\u0026\\u2028\\u2029\",\"b\":[1,true,null],\"c\":{\"d\":\"x\\u003ey\"}}", output);
        using var before = JsonDocument.Parse(Json);
        using var after = JsonDocument.Parse(output);
        Assert.AreEqual(before.RootElement.GetProperty("a").GetString(), after.RootElement.GetProperty("a").GetString());
        Assert.AreEqual("x>y", after.RootElement.GetProperty("c").GetProperty("d").GetString());
    }

    [TestMethod]
    public void HardenJson_NothingToEscape_ReturnsTheSameText()
    {
        const string Json = "{\"a\":[1,2,3],\"b\":\"caf\u00E9\"}";

        Assert.AreSame(Json, HtmlEscaper.HardenJson(Json));
        Assert.AreEqual(string.Empty, HtmlEscaper.HardenJson(null));
    }

    [TestMethod]
    public void HardenJsonUtf8_MatchesTheTextForm_AndKeepsOtherSequences()
    {
        string json = "{\"a\":\"</script><!--&\u2028\u2029 \u2027 \u00E2\",\"b\":\"\uD83D\uDE00\"}";

        byte[] hardened = HtmlEscaper.HardenJsonUtf8(Encoding.UTF8.GetBytes(json));

        Assert.AreEqual(HtmlEscaper.HardenJson(json), Encoding.UTF8.GetString(hardened));
        Assert.IsFalse(hardened.Contains((byte)'<'));
        Assert.IsFalse(hardened.Contains((byte)'>'));
        Assert.IsFalse(hardened.Contains((byte)'&'));
    }

    [TestMethod]
    public void HardenJsonUtf8_TruncatedOrDifferentSequences_AreLeftAlone()
    {
        byte[] truncated = [0x22, 0xE2, 0x80];
        byte[] other = [0xE2, 0x80, 0xA7, 0xE2, 0x80, 0xAA];

        CollectionAssert.AreEqual(truncated, HtmlEscaper.HardenJsonUtf8(truncated));
        CollectionAssert.AreEqual(other, HtmlEscaper.HardenJsonUtf8(other));
        Assert.AreEqual(0, HtmlEscaper.HardenJsonUtf8([]).Length);
    }
}
