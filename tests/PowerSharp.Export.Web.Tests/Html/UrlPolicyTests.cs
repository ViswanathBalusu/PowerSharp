// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html;

/// <summary>
/// Tests of the URL policy (T30.01.03, FR-WEB-005, FR-WEB-006, FR-WEB-112): the schemes that pass, the schemes and <c>data:</c> URLs that are dropped
/// with <c>PS3002</c>, the tricks that hide a scheme from a filter (case, white space, controls, entity references), and the attributes of new-tab
/// links. The expected verdicts are written out by hand from the rules of the spec and of the URL standard; no test derives them from the code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-005")]
public sealed class UrlPolicyTests
{
    private static readonly DiagnosticCode s_ps3002 = DiagnosticCode.Parse("PS3002");

    private static (DiagnosticsReporter Reporter, CollectingDiagnosticsSink Sink) NewReporter()
    {
        var sink = new CollectingDiagnosticsSink();
        return (new DiagnosticsReporter(sink), sink);
    }

    // ------------------------------------------------------------------ what passes

    [TestMethod]
    [DataRow("http://example.com/a?b=1#c", "Http")]
    [DataRow("HTTP://EXAMPLE.COM/", "Http")]
    [DataRow("https://example.com", "Https")]
    [DataRow("HtTpS://example.com", "Https")]
    [DataRow("mailto:someone@example.com?subject=a%20b", "Mailto")]
    [DataRow("MAILTO:someone@example.com", "Mailto")]
    [DataRow("tel:+15551234567", "Tel")]
    [DataRow("Tel:123", "Tel")]
    [DataRow("ftp://files.example.com/a.zip", "Ftp")]
    [DataRow("FTP://files.example.com/", "Ftp")]
    [DataRow("#slide-3", "Fragment")]
    [DataRow("#", "Fragment")]
    [DataRow("slide-3.html", "Relative")]
    [DataRow("slide-3.html#top", "Relative")]
    [DataRow("../images/a%20b.png", "Relative")]
    [DataRow("./a.html", "Relative")]
    [DataRow("/absolute/path", "Relative")]
    [DataRow("?q=1", "Relative")]
    [DataRow("javascript", "Relative")]
    [DataRow("//cdn.example.com/x.css", "NetworkPath")]
    public void Link_ThatIsAllowed_Passes(string url, string kind)
    {
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);

        Assert.AreEqual(UrlVerdict.Allowed, check.Verdict, url);
        Assert.AreEqual(kind, check.Kind.ToString(), url);
        Assert.AreEqual(url, check.Url);
        Assert.AreEqual(url, UrlPolicy.Filter(url, UrlUse.Link, reporter: null));
    }

    [TestMethod]
    [DataRow("a/b:c")]
    [DataRow("page.html?u=javascript:alert(1)")]
    [DataRow("page.html#javascript:alert(1)")]
    [DataRow("./javascript:alert(1)")]
    [DataRow("a&b:c")]
    [DataRow("1x:y")]
    [DataRow(":x")]
    [DataRow("-x:y")]
    [DataRow("x%3Aalert(1)")]
    [DataRow("javascript\\:alert(1)")]
    [DataRow("java\u200Bscript:alert(1)")]
    [DataRow("jav\u00E9script:alert(1)")]
    public void Link_WhoseColonIsNotAfterAScheme_IsARelativeReferenceAndPasses(string url)
    {
        // A browser reads none of these as a scheme (a character before the colon that a scheme cannot hold, or a delimiter before it), so they are
        // relative references; written through the URL attribute they stay relative.
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);

        Assert.AreEqual(UrlVerdict.Allowed, check.Verdict, url);
        Assert.AreEqual(UrlKind.Relative, check.Kind, url);
    }

    [TestMethod]
    [DataRow("\\\\evil.example.com/x")]
    [DataRow("/\\evil.example.com/x")]
    [DataRow("\\/evil.example.com/x")]
    [DataRow("/\t/evil.example.com/x")]
    [DataRow("\n//evil.example.com/x")]
    public void Link_ThatABrowserReadsAsNetworkPath_IsKnownAsExternal(string url)
    {
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);

        Assert.AreEqual(UrlVerdict.Allowed, check.Verdict);
        Assert.AreEqual(UrlKind.NetworkPath, check.Kind);
        Assert.IsTrue(check.IsExternal);
    }

    [TestMethod]
    public void Link_WithWhiteSpaceAndControlsAroundIt_IsTrimmedLikeABrowserDoes()
    {
        Assert.AreEqual("http://example.com/", UrlPolicy.Check("  \t\r\n http://example.com/ \u0001 \n", UrlUse.Link).Url);
        Assert.AreEqual("#a", UrlPolicy.Check("\u0000 #a\u001F", UrlUse.Link).Url);
        Assert.AreEqual("a b.html", UrlPolicy.Check(" a b.html ", UrlUse.Link).Url);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t\r\n")]
    [DataRow("\u0000\u0001\u001F")]
    public void NoUrl_IsEmptyAndIsNotReported(string? url)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = NewReporter();

        UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);
        string? filtered = UrlPolicy.Filter(url, UrlUse.Resource, reporter);

        Assert.AreEqual(UrlVerdict.Empty, check.Verdict);
        Assert.IsFalse(check.IsAllowed);
        Assert.IsNull(check.Url);
        Assert.IsNull(filtered);
        Assert.AreEqual(0, sink.Count);
    }

    // ------------------------------------------------------------------ what is dropped

    [TestMethod]
    [DataRow("javascript:alert(1)")]
    [DataRow("JAVASCRIPT:alert(1)")]
    [DataRow("JaVaScRiPt:alert(1)")]
    [DataRow("jAvAsCrIpT:alert(1)")]
    [DataRow("vbscript:msgbox(1)")]
    [DataRow("VBScript:x")]
    [DataRow("livescript:x")]
    [DataRow("mocha:x")]
    [DataRow("file:///etc/passwd")]
    [DataRow("blob:https://example.com/0f8e7f8e")]
    [DataRow("about:blank")]
    [DataRow("view-source:https://example.com/")]
    [DataRow("jar:https://example.com/a.jar!/x")]
    [DataRow("ms-its:x.chm::/a.htm")]
    [DataRow("ws://example.com/socket")]
    [DataRow("wss://example.com/socket")]
    [DataRow("chrome://settings")]
    [DataRow("x-unknown-scheme:payload")]
    [DataRow("a:b")]
    [DataRow("h:x")]
    [DataRow("http2:x")]
    [DataRow("ahttp:x")]
    [DataRow("httpx://example.com")]
    [DataRow("telx:1")]
    public void Link_WithAnySchemeThatIsNotOnTheList_IsDropped(string url)
    {
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);

        Assert.AreEqual(UrlVerdict.ForbiddenScheme, check.Verdict, url);
        Assert.IsNull(check.Url);
        Assert.IsNull(UrlPolicy.Filter(url, UrlUse.Resource, reporter: null));
    }

    [TestMethod]
    [DataRow(" javascript:alert(1)")]
    [DataRow("\tjavascript:alert(1)")]
    [DataRow("\n\r javascript:alert(1)")]
    [DataRow("\u0000javascript:alert(1)")]
    [DataRow("\u0001javascript:alert(1)")]
    [DataRow("\u001F\u0020javascript:alert(1)")]
    [DataRow("java\tscript:alert(1)")]
    [DataRow("java\nscript:alert(1)")]
    [DataRow("java\rscript:alert(1)")]
    [DataRow("java\r\nscript:alert(1)")]
    [DataRow("java\u0000script:alert(1)")]
    [DataRow("java\u0001script:alert(1)")]
    [DataRow("java\u001Fscript:alert(1)")]
    [DataRow("java\u007Fscript:alert(1)")]
    [DataRow("java\u0080script:alert(1)")]
    [DataRow("java\u009Fscript:alert(1)")]
    [DataRow("java\u00A0script:alert(1)")]
    [DataRow("java\u2028script:alert(1)")]
    [DataRow("java\u3000script:alert(1)")]
    [DataRow("j a v a s c r i p t:alert(1)")]
    [DataRow("javascript\t:alert(1)")]
    [DataRow("javascript :alert(1)")]
    [DataRow("javascript\u0000:alert(1)")]
    [DataRow("\tj\ta\tv\ta\ts\tc\tr\ti\tp\tt:alert(1)")]
    [DataRow("JAVA\tSCRIPT:alert(1)")]
    [DataRow("vb\tscript:x")]
    [DataRow("da\tta:image/png,x")]
    public void Link_WithASchemeHiddenByWhiteSpaceOrControls_IsDropped(string url)
    {
        // Browsers ignore white space and controls at the start and tab, line feed and carriage return anywhere; older ones ignored more.
        // The policy drops every URL whose scheme part has any of them, so no browser can read a scheme that the filter did not see.
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);

        Assert.AreEqual(UrlVerdict.ForbiddenScheme, check.Verdict, url);
    }

    [TestMethod]
    [DataRow("ht\ttp://example.com/")]
    [DataRow("mail\nto:a@b.c")]
    [DataRow("h t t p s://example.com")]
    public void Link_WithAnAllowedSchemeHiddenByWhiteSpace_IsDroppedToo(string url)
    {
        Assert.AreEqual(UrlVerdict.ForbiddenScheme, UrlPolicy.Check(url, UrlUse.Link).Verdict, url);
    }

    [TestMethod]
    [DataRow("&#106;avascript:alert(1)")]
    [DataRow("&#106avascript:alert(1)")]
    [DataRow("&#x6A;avascript:alert(1)")]
    [DataRow("&#x6a;avascript:alert(1)")]
    [DataRow("&#X6A;avascript:alert(1)")]
    [DataRow("&#0000106;avascript:alert(1)")]
    [DataRow("&#x000006A;avascript:alert(1)")]
    [DataRow("&#106;&#97;&#118;&#97;&#115;&#99;&#114;&#105;&#112;&#116;:alert(1)")]
    [DataRow("javascript&colon;alert(1)")]
    [DataRow("javascript&#58;alert(1)")]
    [DataRow("javascript&#x3A;alert(1)")]
    [DataRow("javascript&#x3a alert(1)")]
    [DataRow("java&Tab;script:alert(1)")]
    [DataRow("java&NewLine;script:alert(1)")]
    [DataRow("java&#9;script:alert(1)")]
    [DataRow("java&#x09;script:alert(1)")]
    [DataRow("java&#10;script:alert(1)")]
    [DataRow("java&#13;script:alert(1)")]
    [DataRow("&#32;javascript:alert(1)")]
    [DataRow("&Tab;javascript:alert(1)")]
    [DataRow("&amp;#106;avascript:alert(1)")]
    [DataRow("&amp;amp;#x6A;avascript:alert(1)")]
    [DataRow("javascript&amp;colon;alert(1)")]
    [DataRow("vbscript&colon;x")]
    [DataRow("&#118;bscript:x")]
    [DataRow("&#100;ata:text/html,<script>alert(1)</script>")]
    public void Link_WithAnEntityEncodedForbiddenScheme_IsDropped(string url)
    {
        // The URL is written with its ampersand escaped, so a browser reads these as relative references. The policy still drops them, because a
        // consumer that decoded the text once more (a template, a Markdown renderer) would read a scheme.
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);

        Assert.AreNotEqual(UrlVerdict.Allowed, check.Verdict, url);
        Assert.IsNull(check.Url);
    }

    [TestMethod]
    public void Link_WithAnEntityEncodedForbiddenScheme_IsDroppedWhateverFollowsAfterLongText()
    {
        string padding = new('a', 100_000);

        Assert.AreNotEqual(UrlVerdict.Allowed, UrlPolicy.Check("&#106;avascript:" + padding, UrlUse.Link).Verdict);
        Assert.AreNotEqual(UrlVerdict.Allowed, UrlPolicy.Check("javascript:" + padding, UrlUse.Link).Verdict);
        Assert.AreEqual(UrlVerdict.Allowed, UrlPolicy.Check("page.html?" + padding, UrlUse.Link).Verdict);
        Assert.AreEqual(UrlVerdict.Allowed, UrlPolicy.Check("https://example.com/" + padding, UrlUse.Link).Verdict);
    }

    [TestMethod]
    [DataRow("page.html?a=1&b=2")]
    [DataRow("page.html?a=1&amp;b=2")]
    [DataRow("page.html?a=1&copy;b=2")]
    [DataRow("page.html?a=1&lt;b:c")]
    [DataRow("https://example.com/?x=1&y=2")]
    [DataRow("mailto:a@b.c?subject=a&body=b")]
    [DataRow("a&#59;b")]
    [DataRow("&amp;")]
    [DataRow("&#")]
    [DataRow("&#x;")]
    [DataRow("&colon")]
    [DataRow("a&")]
    public void Link_WithEntitiesThatDoNotSpellAScheme_Passes(string url)
    {
        Assert.AreEqual(UrlVerdict.Allowed, UrlPolicy.Check(url, UrlUse.Link).Verdict, url);
    }

    [TestMethod]
    public void EverySchemeAndEveryHidingTrick_IsDropped_AndEveryAllowedSchemeWithAHarmlessVariation_Passes()
    {
        string[] forbidden = ["javascript", "vbscript", "file", "blob", "about", "livescript", "wasm", "x-custom"];
        string[] leading = ["", " ", "\t", "\n", "\r\n", "\u0000", "\u0001", "\u001F", "  \t\r\n"];
        string[] inside = ["", "\t", "\n", "\r", "\u0000", "\u0001", " ", "\u00A0"];
        int checkedCount = 0;
        foreach (string scheme in forbidden)
        {
            foreach (string lead in leading)
            {
                foreach (string hide in inside)
                {
                    foreach (string text in new[] { scheme, scheme.ToUpperInvariant(), char.ToUpperInvariant(scheme[0]) + scheme[1..] })
                    {
                        string url = lead + text.Insert(text.Length / 2, hide) + ":payload";
                        Assert.AreEqual(UrlVerdict.ForbiddenScheme, UrlPolicy.Check(url, UrlUse.Link).Verdict, Describe(url));
                        checkedCount++;
                    }
                }
            }
        }

        Assert.AreEqual(8 * 9 * 8 * 3, checkedCount);

        string[] allowed = ["http", "https", "mailto", "tel", "ftp"];
        foreach (string scheme in allowed)
        {
            foreach (string lead in leading)
            {
                foreach (string text in new[] { scheme, scheme.ToUpperInvariant(), char.ToUpperInvariant(scheme[0]) + scheme[1..] })
                {
                    string url = lead + text + ":x/y";
                    UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);
                    Assert.AreEqual(UrlVerdict.Allowed, check.Verdict, Describe(url));
                    Assert.AreEqual(text + ":x/y", check.Url, Describe(url));
                }
            }
        }
    }

    private static string Describe(string text)
    {
        var sb = new StringBuilder();
        foreach (char c in text)
        {
            _ = c is >= ' ' and < '\u007F' ? sb.Append(c) : sb.Append("\\u").Append(((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    // ------------------------------------------------------------------ data URLs

    [TestMethod]
    [DataRow("data:image/png;base64,iVBORw0KGgo=")]
    [DataRow("DATA:IMAGE/PNG;BASE64,iVBORw0KGgo=")]
    [DataRow("Data:Image/Jpeg;base64,/9j/4AAQ")]
    [DataRow("data:image/gif;base64,R0lGODlhAQABAAAAACw=")]
    [DataRow("data:image/webp;base64,UklGRg==")]
    [DataRow("data:image/avif;base64,AAAA")]
    [DataRow("data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=")]
    [DataRow("data:image/svg+xml;charset=utf-8,%3Csvg%20xmlns='http://www.w3.org/2000/svg'%3E%3C/svg%3E")]
    [DataRow("data:image/svg+xml,<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [DataRow("data:image/x-icon,AAAA")]
    [DataRow("data:font/woff2;base64,d09GMgABAAAA")]
    [DataRow("data:font/ttf;base64,AAEAAAAL")]
    [DataRow("data:font/otf;base64,T1RUTw==")]
    [DataRow("data:font/woff;base64,d09GRg==")]
    [DataRow("  data:image/png;base64,AAAA  ")]
    public void Resource_WithAnImageOrFontDataUrl_Passes(string url)
    {
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Resource);

        Assert.AreEqual(UrlVerdict.Allowed, check.Verdict, url);
        Assert.AreEqual(UrlKind.Data, check.Kind);
        Assert.AreEqual(url.Trim(), check.Url);
        Assert.IsFalse(check.IsExternal);
    }

    [TestMethod]
    [DataRow("data:text/html,<script>alert(1)</script>")]
    [DataRow("data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==")]
    [DataRow("DATA:TEXT/HTML,x")]
    [DataRow("data:application/javascript,alert(1)")]
    [DataRow("data:text/javascript,alert(1)")]
    [DataRow("data:application/xhtml+xml,<html/>")]
    [DataRow("data:application/xml,<a/>")]
    [DataRow("data:text/plain,hello")]
    [DataRow("data:application/pdf;base64,JVBERi0=")]
    [DataRow("data:application/octet-stream;base64,AAAA")]
    [DataRow("data:application/font-woff;base64,AAAA")]
    [DataRow("data:application/vnd.ms-fontobject;base64,AAAA")]
    [DataRow("data:video/mp4;base64,AAAA")]
    [DataRow("data:audio/mpeg;base64,AAAA")]
    [DataRow("data:,alert(1)")]
    [DataRow("data:;base64,AAAA")]
    [DataRow("data:alert(1)")]
    [DataRow("data:image/png;base64")]
    [DataRow("data:image/png")]
    [DataRow("data:")]
    [DataRow("data:image/;base64,AAAA")]
    [DataRow("data:image,AAAA")]
    [DataRow("data:image/png/x,AAAA")]
    [DataRow("data:imagex/png;base64,AAAA")]
    [DataRow("data:ximage/png;base64,AAAA")]
    [DataRow("data:font/,AAAA")]
    [DataRow("data: image/png;base64,AAAA")]
    [DataRow("data:image/png ;base64,AAAA")]
    [DataRow("data:image/png;base64 ,AAAA")]
    [DataRow("data:image/png;name=\"a,AAAA")]
    [DataRow("data:image/png;<x>,AAAA")]
    [DataRow("data:image/png;a b,AAAA")]
    [DataRow("data:image/png\t;base64,AAAA")]
    [DataRow("data:image/svg+xml\u0000,AAAA")]
    [DataRow("data:text/html;image/png,<script>alert(1)</script>")]
    public void Resource_WithAnyOtherDataUrl_IsDropped(string url)
    {
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Resource);

        Assert.AreEqual(UrlVerdict.ForbiddenData, check.Verdict, url);
        Assert.IsNull(check.Url);
    }

    [TestMethod]
    public void Resource_WithADataUrlWhoseHeaderIsTooLong_IsDropped()
    {
        string url = "data:image/png;" + new string('a', 300) + ",AAAA";

        Assert.AreEqual(UrlVerdict.ForbiddenData, UrlPolicy.Check(url, UrlUse.Resource).Verdict);
    }

    [TestMethod]
    [DataRow("data:image/png;base64,iVBORw0KGgo=")]
    [DataRow("data:font/woff2;base64,d09GMgABAAAA")]
    [DataRow("data:text/html,x")]
    public void Link_WithAnyDataUrl_IsDropped(string url)
    {
        // data: is for embedded resources only; a hyperlink to a data URL is never written.
        UrlCheck check = UrlPolicy.Check(url, UrlUse.Link);

        Assert.AreEqual(UrlVerdict.ForbiddenData, check.Verdict, url);
        Assert.IsNull(check.Url);
    }

    [TestMethod]
    public void Resource_WithALargeImageDataUrl_PassesWithoutReadingThePayload()
    {
        // 6 MB of payload with characters that would fail a header check if the payload were examined.
        string url = "data:image/png;base64," + new string('<', 6 * 1024 * 1024);
        var watch = Stopwatch.StartNew();

        UrlCheck check = UrlPolicy.Check(url, UrlUse.Resource);

        watch.Stop();
        Assert.AreEqual(UrlVerdict.Allowed, check.Verdict);
        Assert.AreEqual(url, check.Url);
        Assert.IsLessThan(5000, watch.ElapsedMilliseconds, "A scan of the payload would show here.");
    }

    [TestMethod]
    public void Resource_WithEveryOtherSchemeOfALink_FollowsTheSameRules()
    {
        Assert.AreEqual(UrlVerdict.Allowed, UrlPolicy.Check("images/a.png", UrlUse.Resource).Verdict);
        Assert.AreEqual(UrlVerdict.Allowed, UrlPolicy.Check("https://example.com/a.png", UrlUse.Resource).Verdict);
        Assert.AreEqual(UrlVerdict.ForbiddenScheme, UrlPolicy.Check("javascript:alert(1)", UrlUse.Resource).Verdict);
        Assert.AreEqual(UrlVerdict.ForbiddenScheme, UrlPolicy.Check("file:///a.png", UrlUse.Resource).Verdict);
        Assert.AreEqual(UrlVerdict.ForbiddenScheme, UrlPolicy.Check("blob:https://example.com/x", UrlUse.Resource).Verdict);
    }

    [TestMethod]
    public void Check_WithAnUndefinedUse_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UrlPolicy.Check("a", (UrlUse)7));
    }

    // ------------------------------------------------------------------ attributes

    [TestMethod]
    [DataRow("src", "Resource")]
    [DataRow("srcset", "Resource")]
    [DataRow("poster", "Resource")]
    [DataRow("data", "Resource")]
    [DataRow("href", "Link")]
    [DataRow("cite", "Link")]
    [DataRow("action", "Link")]
    [DataRow("formaction", "Link")]
    [DataRow("ping", "Link")]
    [DataRow("xlink:href", "Link")]
    public void UseOfAttribute_SeparatesResourcesFromLinks(string name, string use)
    {
        Assert.AreEqual(use, UrlPolicy.UseOfAttribute(name).ToString());
    }

    private static string WriteElement(Action<HtmlWriter> build)
    {
        var text = new StringWriter { NewLine = "\r\n" };
        using (var writer = new HtmlWriter(text))
        {
            build(writer);
        }

        return text.ToString();
    }

    [TestMethod]
    public void WriteUrlAttribute_WritesAnAllowedUrlPercentEncodedAndEscaped()
    {
        string html = WriteElement(w =>
        {
            _ = w.StartElement("img");
            Assert.IsTrue(UrlPolicy.WriteUrlAttribute(w, "src", " images/a b.png?x=1&y=2 ", reporter: null));
            _ = w.Attribute("alt", string.Empty).EndElement();
        });

        Assert.AreEqual("<img alt=\"\" src=\"images/a%20b.png?x=1&amp;y=2\">", html);
    }

    [TestMethod]
    public void WriteUrlAttribute_WithAForbiddenUrl_WritesNothingAndReportsPS3002()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = NewReporter();
        bool written = true;

        string html = WriteElement(w =>
        {
            _ = w.StartElement("img");
            written = UrlPolicy.WriteUrlAttribute(w, "src", "javascript:alert(1)", reporter, "slide[1]/shape[2]");
            _ = w.EndElement();
        });

        Assert.IsFalse(written);
        Assert.AreEqual("<img>", html);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(s_ps3002, sink.Diagnostics[0].Code);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
        Assert.AreEqual("slide[1]/shape[2]", sink.Diagnostics[0].ElementRef);
        Assert.DoesNotContain("alert", sink.Diagnostics[0].Message, "The URL is document text and stays out of the message.");
    }

    [TestMethod]
    public void WriteUrlAttribute_ForASourceChoosesTheResourceRules()
    {
        string html = WriteElement(w =>
        {
            _ = w.StartElement("img");
            Assert.IsTrue(UrlPolicy.WriteUrlAttribute(w, "src", "data:image/png;base64,AAAA", reporter: null));
            _ = w.EndElement();
            _ = w.StartElement("a");
            Assert.IsFalse(UrlPolicy.WriteUrlAttribute(w, "href", "data:image/png;base64,AAAA", reporter: null));
            _ = w.EndElement();
        });

        Assert.AreEqual("<img src=\"data:image/png;base64,AAAA\"><a></a>", html);
    }

    [TestMethod]
    public void WriteLink_WithoutTheOption_WritesOnlyTheHref()
    {
        string html = WriteElement(w =>
        {
            _ = w.StartElement("a");
            Assert.IsTrue(UrlPolicy.WriteLink(w, "https://example.com/x?a=1&b=2", openExternalInNewTab: false, reporter: null));
            _ = w.Text("t").EndElement();
        });

        Assert.AreEqual("<a href=\"https://example.com/x?a=1&amp;b=2\">t</a>", html);
    }

    [TestMethod]
    [Requirement("FR-WEB-006")]
    [DataRow("https://example.com/x?a=1&b=2", "https://example.com/x?a=1&amp;b=2")]
    [DataRow("http://example.com/", "http://example.com/")]
    [DataRow("HTTPS://EXAMPLE.COM/", "HTTPS://EXAMPLE.COM/")]
    [DataRow("ftp://files.example.com/a", "ftp://files.example.com/a")]
    [DataRow("//cdn.example.com/x", "//cdn.example.com/x")]
    [DataRow("  https://example.com/  ", "https://example.com/")]
    public void WriteLink_WithTheOption_GivesAnExternalLinkTargetAndRel(string url, string expectedHref)
    {
        string html = WriteElement(w =>
        {
            _ = w.StartElement("a");
            Assert.IsTrue(UrlPolicy.WriteLink(w, url, openExternalInNewTab: true, reporter: null));
            _ = w.Text("t").EndElement();
        });

        Assert.AreEqual("<a href=\"" + expectedHref + "\" rel=\"noopener noreferrer\" target=\"_blank\">t</a>", html);
    }

    [TestMethod]
    [Requirement("FR-WEB-006")]
    [DataRow("mailto:a@b.c")]
    [DataRow("tel:+1555")]
    [DataRow("#slide-2")]
    [DataRow("slide-2.html")]
    [DataRow("../a.html")]
    [DataRow("/a.html")]
    [DataRow("?q=1")]
    public void WriteLink_WithTheOption_LeavesLinksThatStayOnThePageAlone(string url)
    {
        string html = WriteElement(w =>
        {
            _ = w.StartElement("a");
            Assert.IsTrue(UrlPolicy.WriteLink(w, url, openExternalInNewTab: true, reporter: null));
            _ = w.Text("t").EndElement();
        });

        Assert.DoesNotContain("target", html);
        Assert.DoesNotContain("rel=", html);
        Assert.StartsWith("<a href=\"", html);
    }

    [TestMethod]
    public void WriteLink_WithAForbiddenUrl_WritesNoLinkAttributesAtAllAndReportsPS3002()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = NewReporter();
        bool written = true;

        string html = WriteElement(w =>
        {
            _ = w.StartElement("a");
            written = UrlPolicy.WriteLink(w, "JavaScript:alert(document.cookie)", openExternalInNewTab: true, reporter, "slide[3]/shape[1]/run[2]");
            _ = w.Text("t").EndElement();
        });

        Assert.IsFalse(written);
        Assert.AreEqual("<a>t</a>", html);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(s_ps3002, sink.Diagnostics[0].Code);
    }

    [TestMethod]
    public void WriteLink_WithoutAUrl_WritesNothingAndReportsNothing()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = NewReporter();

        string html = WriteElement(w =>
        {
            _ = w.StartElement("a");
            Assert.IsFalse(UrlPolicy.WriteLink(w, null, openExternalInNewTab: true, reporter));
            Assert.IsFalse(UrlPolicy.WriteLink(w, "  ", openExternalInNewTab: true, reporter));
            _ = w.EndElement();
        });

        Assert.AreEqual("<a></a>", html);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Filter_ReportsEachElementOnce_AndWorksWithoutAReporter()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = NewReporter();

        _ = UrlPolicy.Filter("javascript:a", UrlUse.Link, reporter, "slide[1]/shape[1]");
        _ = UrlPolicy.Filter("javascript:b", UrlUse.Link, reporter, "slide[1]/shape[2]");
        _ = UrlPolicy.Filter("vbscript:c", UrlUse.Link, reporter, "slide[1]/shape[2]");
        Assert.IsNull(UrlPolicy.Filter("javascript:d", UrlUse.Link, reporter: null));

        Assert.AreEqual(2, sink.Count);
        CollectionAssert.AreEquivalent(
            (string[])["slide[1]/shape[1]", "slide[1]/shape[2]"],
            sink.Diagnostics.Select(static d => d.ElementRef).ToArray());
    }

    // ------------------------------------------------------------------ the URLs of the resource registry (FR-WEB-112)

    [TestMethod]
    [Requirement("FR-WEB-112")]
    public void ResourceUrl_ThatReturnsAForbiddenUrl_IsDroppedByThePolicy()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = NewReporter();
        var registry = new WebResourceRegistry(output: null, "0.1.0", static (resource, page) => resource.Id == 1 ? "javascript:alert(1)" : "https://cdn.example.com/" + resource.SuggestedPath);
        WebResource evil = registry.Register(WebResourceKind.Picture, "image/png", new byte[] { 1, 2, 3 });
        WebResource good = registry.Register(WebResourceKind.Picture, "image/png", new byte[] { 4, 5, 6 });

        string? evilUrl = UrlPolicy.Filter(registry.GetUrl(evil, "index.html"), UrlUse.Resource, reporter);
        string? goodUrl = UrlPolicy.Filter(registry.GetUrl(good, "index.html"), UrlUse.Resource, reporter);

        Assert.IsNull(evilUrl);
        Assert.AreEqual("https://cdn.example.com/images/" + BlobId.Compute(new byte[] { 4, 5, 6 }).ToHexPrefix(12) + ".png", goodUrl);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-WEB-112")]
    public void TheDefaultRelativeUrlOfAResource_PassesThePolicyForAnyPagePath()
    {
        var registry = new WebResourceRegistry(output: null, "0.1.0");
        WebResource picture = registry.Register(WebResourceKind.Picture, "image/png", new byte[] { 9, 9, 9 }, semanticName: "a:b.png");
        WebResource slide = registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", new byte[] { 1 }, slideNumber: 4);

        foreach (string page in new[] { "index.html", "slides/slide-4.html", "a/b/c/page.html" })
        {
            foreach (WebResource resource in new[] { picture, slide })
            {
                UrlCheck check = UrlPolicy.Check(registry.GetUrl(resource, page), UrlUse.Resource);
                Assert.AreEqual(UrlVerdict.Allowed, check.Verdict, page + " " + resource.SuggestedPath);
                Assert.AreEqual(UrlKind.Relative, check.Kind);
            }
        }
    }

    [TestMethod]
    public void ADataUriOfTheRegistry_PassesAsAResourceAndNotAsALink()
    {
        var registry = new WebResourceRegistry(output: null, "0.1.0");
        WebResource picture = registry.Register(WebResourceKind.Picture, "image/png", new byte[] { 1, 2, 3, 4 });
        WebResource font = registry.Register(WebResourceKind.Font, "font/woff2", new byte[] { 5, 6, 7 }, semanticName: "Inter");

        Assert.AreEqual(UrlVerdict.Allowed, UrlPolicy.Check(registry.GetDataUri(picture), UrlUse.Resource).Verdict);
        Assert.AreEqual(UrlVerdict.Allowed, UrlPolicy.Check(registry.GetDataUri(font), UrlUse.Resource).Verdict);
        Assert.AreEqual(UrlVerdict.ForbiddenData, UrlPolicy.Check(registry.GetDataUri(picture), UrlUse.Link).Verdict);
    }
}
