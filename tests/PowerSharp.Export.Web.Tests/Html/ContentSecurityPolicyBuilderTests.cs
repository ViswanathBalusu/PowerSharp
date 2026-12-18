// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html;

/// <summary>
/// Tests of the content security policy builder (T30.01.05, FR-WEB-007, IR-WEB-005, FR-WEB-002): the hash of every inline script and style is checked
/// against the bytes that were written to a stream (the test cuts the element content out of the bytes and hashes it with its own code), the string
/// has a fixed shape and does not depend on the order of the calls, the threads or the culture. The known hashes were computed independently of the
/// library (SHA-256 of the UTF-8 text, Base64) and are written out below.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-007")]
[Requirement("IR-WEB-005")]
public sealed class ContentSecurityPolicyBuilderTests
{
    // SHA-256 of "abc", of "", of "alert('Hello, world.');" (the example of the CSP documentation), of "body{margin:0}" and of "left:10%;top:5%".
    private const string HashAbc = "'sha256-ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0='";
    private const string HashEmpty = "'sha256-47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU='";
    private const string HashAlert = "'sha256-qznLcsROx4GACP2dm0UCKCzCG+HiZ1guq6ZZDob/Tng='";
    private const string HashBody = "'sha256-IAdwN3biDCQ3brrgp1m8kBEsPQYyqfREKOEfeoREopc='";
    private const string HashLeft = "'sha256-HKYvwvv/Pg6LqFhDQI51wEFwJgh39hfmHHVZlTUJjE4='";

    // Cuts the bytes between the first "<tag...>" and the following "</tag>" out of a page, the way a browser takes the content of a raw text element.
    private static byte[] ElementContent(byte[] page, string tag, int occurrence = 0)
    {
        byte[] open = Encoding.ASCII.GetBytes("<" + tag);
        byte[] close = Encoding.ASCII.GetBytes("</" + tag + ">");
        int from = 0;
        for (int n = 0; n <= occurrence; n++)
        {
            int start = IndexOf(page, open, from);
            Assert.IsGreaterThanOrEqualTo(0, start, "No <" + tag + "> element " + n);
            int gt = Array.IndexOf(page, (byte)'>', start);
            int end = IndexOf(page, close, gt);
            Assert.IsGreaterThanOrEqualTo(0, end, "No </" + tag + ">");
            if (n == occurrence)
            {
                return page[(gt + 1)..end];
            }

            from = end + close.Length;
        }

        throw new InvalidOperationException();
    }

    private static int IndexOf(byte[] data, byte[] pattern, int from)
    {
        return data.AsSpan(from).IndexOf(pattern) is int i and >= 0 ? from + i : -1;
    }

    private static string IndependentHash(byte[] bytes)
    {
        return "'sha256-" + Convert.ToBase64String(SHA256.HashData(bytes)) + "'";
    }

    private static byte[] WritePage(Action<HtmlWriter> body)
    {
        using var stream = new MemoryStream();
        using (var writer = new HtmlWriter(stream))
        {
            body(writer);
        }

        return stream.ToArray();
    }

    // ------------------------------------------------------------------ hashes

    [TestMethod]
    public void HashSource_OfKnownTexts_MatchesTheIndependentlyComputedHash()
    {
        Assert.AreEqual(HashAbc, ContentSecurityPolicyBuilder.HashSource("abc"));
        Assert.AreEqual(HashEmpty, ContentSecurityPolicyBuilder.HashSource(string.Empty));
        Assert.AreEqual(HashAlert, ContentSecurityPolicyBuilder.HashSource("alert('Hello, world.');"));
        Assert.AreEqual(HashBody, ContentSecurityPolicyBuilder.HashSource("body{margin:0}"));
    }

    [TestMethod]
    public void HashSource_HashesTheUtf8BytesOfTheText()
    {
        // "é" is C3 A9, a CJK character E6 97 A5 and a character outside the BMP F0 9F 98 80; a hash of UTF-16 or of Latin-1 would differ.
        string text = "var s = '\u00E9\u65E5\U0001F600';";
        byte[] bytes = [.. "var s = '"u8, 0xC3, 0xA9, 0xE6, 0x97, 0xA5, 0xF0, 0x9F, 0x98, 0x80, .. "';"u8];

        Assert.AreEqual(IndependentHash(bytes), ContentSecurityPolicyBuilder.HashSource(text));
    }

    [TestMethod]
    public void HashSource_OfALoneSurrogate_HashesTheReplacementCharacterTheWriterWrites()
    {
        byte[] page = WritePage(w => _ = w.StartElement("script").RawText("var a = '\uD800';").EndElement());

        string expected = IndependentHash(ElementContent(page, "script"));
        var builder = new ContentSecurityPolicyBuilder();
        _ = builder.AddInlineScript("var a = '\uD800';");

        Assert.AreEqual("default-src 'none'; script-src " + expected, builder.Build());
        CollectionAssert.AreEqual("var a = '\uFFFD';"u8.ToArray(), ElementContent(page, "script"));
    }

    // ------------------------------------------------------------------ hash against the written bytes

    [TestMethod]
    public void WriteInlineScript_AndStyle_HashExactlyTheBytesThatWereWritten()
    {
        string[] scripts =
        [
            "alert('Hello, world.');",
            "var a = 1;\nvar b = '\u00E9\u65E5\U0001F600';\n",
            "x = \"</scrip\" + \"t>\";",
            "if (a < b && c > d) { e(); }",
            string.Empty,
            "  \n\t leading and trailing  \n  ",
        ];
        string[] styles =
        [
            "body{margin:0}",
            ".a::after{content:\"\\201C\"}\n.b{color:red}\n",
            "@media (max-width:600px){.c{display:none}}",
            string.Empty,
        ];

        var builder = new ContentSecurityPolicyBuilder();
        byte[] page = WritePage(w =>
        {
            _ = w.StartElement("head");
            foreach (string style in styles)
            {
                _ = builder.WriteInlineStyle(w, style);
            }

            _ = w.EndElement().StartElement("body");
            foreach (string script in scripts)
            {
                _ = builder.WriteInlineScript(w, script);
            }

            _ = w.EndAllElements();
        });

        var expectedStyles = new List<string>();
        for (int i = 0; i < styles.Length; i++)
        {
            byte[] content = ElementContent(page, "style", i);
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(styles[i]), content, "style " + i);
            expectedStyles.Add(IndependentHash(content));
        }

        var expectedScripts = new List<string>();
        for (int i = 0; i < scripts.Length; i++)
        {
            byte[] content = ElementContent(page, "script", i);
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(scripts[i]), content, "script " + i);
            expectedScripts.Add(IndependentHash(content));
        }

        expectedStyles.Sort(StringComparer.Ordinal);
        expectedScripts.Sort(StringComparer.Ordinal);
        string expected = "default-src 'none'; style-src " + string.Join(' ', expectedStyles.Distinct()) + "; script-src " + string.Join(' ', expectedScripts.Distinct());
        Assert.AreEqual(expected, builder.Build());
        Assert.AreEqual(scripts.Distinct().Count(), builder.InlineScriptCount);
        Assert.AreEqual(styles.Distinct().Count(), builder.InlineStyleCount);
    }

    [TestMethod]
    public void WriteInlineScript_WithCarriageReturnsAndNul_HashesWhatTheBrowserSees()
    {
        // The HTML parser turns CR LF and CR into LF and NUL into U+FFFD before the script data reaches the hash, so the text is written like that.
        const string Source = "a();\r\nb();\rc();\u0000d();\n";
        const string Seen = "a();\nb();\nc();\uFFFDd();\n";
        var builder = new ContentSecurityPolicyBuilder();

        byte[] page = WritePage(w => _ = builder.WriteInlineScript(w, Source));

        byte[] content = ElementContent(page, "script");
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Seen), content);
        Assert.DoesNotContain((byte)'\r', content);
        Assert.DoesNotContain((byte)0, content);
        Assert.AreEqual("default-src 'none'; script-src " + IndependentHash(content), builder.Build());
        Assert.AreEqual(ContentSecurityPolicyBuilder.HashSource(Seen), builder.AddInlineScript(Source));
        Assert.AreEqual(1, builder.InlineScriptCount);
    }

    [TestMethod]
    public void NormalizeInlineText_ChangesOnlyCarriageReturnsAndNul()
    {
        const string Plain = "a\nb\t c";
        Assert.AreSame(Plain, ContentSecurityPolicyBuilder.NormalizeInlineText(Plain));
        Assert.AreEqual("\n\n\n", ContentSecurityPolicyBuilder.NormalizeInlineText("\r\r\n\n"));
        Assert.AreEqual("\n", ContentSecurityPolicyBuilder.NormalizeInlineText("\r"));
        Assert.AreEqual("\uFFFD\uFFFD", ContentSecurityPolicyBuilder.NormalizeInlineText("\0\0"));
        Assert.AreEqual(string.Empty, ContentSecurityPolicyBuilder.NormalizeInlineText(string.Empty));
    }

    [TestMethod]
    public void WriteInlineScript_WithAnId_WritesItAndHashesOnlyTheContent()
    {
        var builder = new ContentSecurityPolicyBuilder();

        byte[] page = WritePage(w => _ = builder.WriteInlineScript(w, "abc", "ps-player"));

        Assert.AreEqual("<script id=\"ps-player\">abc</script>", Encoding.UTF8.GetString(page));
        Assert.AreEqual("default-src 'none'; script-src " + HashAbc, builder.Build());
    }

    [TestMethod]
    public void WriteInlineScript_WithContentThatCouldEndTheElement_IsRefusedAndAddsNoHash()
    {
        var builder = new ContentSecurityPolicyBuilder();

        _ = Assert.ThrowsExactly<ArgumentException>(() => WritePage(w => _ = builder.WriteInlineScript(w, "a</script><img src=x onerror=alert(1)>")));
        _ = Assert.ThrowsExactly<ArgumentException>(() => WritePage(w => _ = builder.WriteInlineStyle(w, "</STYLE>")));
        _ = Assert.ThrowsExactly<ArgumentException>(() => WritePage(w => _ = builder.WriteInlineScript(w, "<!-- x")));

        Assert.AreEqual("default-src 'none'", builder.Build());
        Assert.AreEqual(0, builder.InlineScriptCount);
    }

    [TestMethod]
    public void AddInlineScript_AndStyle_HashTheTextAsGiven()
    {
        var builder = new ContentSecurityPolicyBuilder();

        Assert.AreEqual(HashAlert, builder.AddInlineScript("alert('Hello, world.');"));
        Assert.AreEqual(HashBody, builder.AddInlineStyle("body{margin:0}"));
        Assert.AreEqual("default-src 'none'; style-src " + HashBody + "; script-src " + HashAlert, builder.Build());
    }

    // ------------------------------------------------------------------ the string

    [TestMethod]
    public void Build_OfAnEmptyBuilder_IsDefaultSrcNone()
    {
        Assert.AreEqual("default-src 'none'", new ContentSecurityPolicyBuilder().Build());
    }

    [TestMethod]
    public void Build_WithEverySource_HasTheFixedShape()
    {
        var builder = new ContentSecurityPolicyBuilder();
        builder.Allow(CspDirective.Script, CspSource.Self);
        builder.Allow(CspDirective.Style, CspSource.Self);
        builder.Allow(CspDirective.Font, CspSource.Data);
        builder.Allow(CspDirective.Media, CspSource.Self);
        builder.Allow(CspDirective.Image, CspSource.Data);
        builder.Allow(CspDirective.Image, CspSource.Self);
        _ = builder.AddInlineStyle("abc");
        _ = builder.AddInlineScript("abc");
        _ = builder.AddInlineScript(string.Empty);

        string expected =
            "default-src 'none'; img-src 'self' data:; media-src 'self'; font-src data:; style-src 'self' " + HashAbc +
            "; script-src 'self' " + HashEmpty + " " + HashAbc;

        Assert.AreEqual(expected, builder.Build());
    }

    [TestMethod]
    public void Build_LeavesOutADirectiveWithoutSources_AndNeverEndsWithASeparator()
    {
        var builder = new ContentSecurityPolicyBuilder();
        builder.Allow(CspDirective.Media, CspSource.Self);

        string policy = builder.Build();

        Assert.AreEqual("default-src 'none'; media-src 'self'", policy);
        Assert.DoesNotContain("img-src", policy);
        Assert.DoesNotContain("script-src", policy);
        Assert.IsFalse(policy.EndsWith(';') || policy.EndsWith(' '));
    }

    [TestMethod]
    public void Build_SortsTheHashesInOrdinalOrder_WhateverTheOrderTheyWereAddedIn()
    {
        // Ordinal order of the first characters: '4' (0x34), 'H' (0x48), 'I' (0x49), 'q' (0x71), 'u' (0x75).
        string[] texts = ["abc", "alert('Hello, world.');", string.Empty, "body{margin:0}", "left:10%;top:5%"];
        const string Expected = "default-src 'none'; script-src " + HashEmpty + " " + HashLeft + " " + HashBody + " " + HashAlert + " " + HashAbc;
        var random = new Random(7);
        for (int run = 0; run < 20; run++)
        {
            string[] order = [.. texts.OrderBy(_ => random.Next())];
            var builder = new ContentSecurityPolicyBuilder();
            foreach (string text in order)
            {
                _ = builder.AddInlineScript(text);
                _ = builder.AddInlineScript(text);
            }

            Assert.AreEqual(Expected, builder.Build(), string.Join('|', order));
            Assert.AreEqual(5, builder.InlineScriptCount);
        }
    }

    [TestMethod]
    public void AddStyleAttribute_AddsTheHashAndUnsafeHashesToStyleSrcOnly()
    {
        var builder = new ContentSecurityPolicyBuilder();
        builder.Allow(CspDirective.Style, CspSource.Self);
        _ = builder.AddInlineScript("abc");

        Assert.AreEqual(HashLeft, builder.AddStyleAttribute("left:10%;top:5%"));
        _ = builder.AddInlineStyle("body{margin:0}");

        Assert.AreEqual(
            "default-src 'none'; style-src 'self' 'unsafe-hashes' " + HashLeft + " " + HashBody + "; script-src " + HashAbc,
            builder.Build());
        Assert.AreEqual(2, builder.InlineStyleCount);
    }

    [TestMethod]
    public void Merge_OfPagesWrittenApart_GivesTheStringOfOneBuilder_WhateverTheOrder()
    {
        ContentSecurityPolicyBuilder PageOne()
        {
            var b = new ContentSecurityPolicyBuilder();
            b.Allow(CspDirective.Image, CspSource.Self);
            _ = b.AddInlineScript("abc");
            _ = b.AddInlineStyle("body{margin:0}");
            return b;
        }

        ContentSecurityPolicyBuilder PageTwo()
        {
            var b = new ContentSecurityPolicyBuilder();
            b.Allow(CspDirective.Font, CspSource.Data);
            _ = b.AddInlineScript("alert('Hello, world.');");
            _ = b.AddInlineScript("abc");
            _ = b.AddStyleAttribute("left:10%;top:5%");
            return b;
        }

        var all = new ContentSecurityPolicyBuilder();
        all.Allow(CspDirective.Image, CspSource.Self);
        all.Allow(CspDirective.Font, CspSource.Data);
        _ = all.AddInlineScript("abc");
        _ = all.AddInlineScript("alert('Hello, world.');");
        _ = all.AddInlineStyle("body{margin:0}");
        _ = all.AddStyleAttribute("left:10%;top:5%");

        var forward = new ContentSecurityPolicyBuilder();
        forward.Merge(PageOne());
        forward.Merge(PageTwo());
        var backward = new ContentSecurityPolicyBuilder();
        backward.Merge(PageTwo());
        backward.Merge(PageOne());

        Assert.AreEqual(all.Build(), forward.Build());
        Assert.AreEqual(all.Build(), backward.Build());
        Assert.AreEqual(2, forward.InlineScriptCount);
        Assert.AreEqual(2, forward.InlineStyleCount);
        Assert.Contains("'unsafe-hashes'", forward.Build());
    }

    [TestMethod]
    public void Pages_WrittenOnManyThreadsInAnyOrder_GiveOneStringAndIdenticalBytes()
    {
        // FR-WEB-002: the same inputs give the same output for any degree of parallelism; each page has its own builder and the export merges them.
        string[] scripts = ["a();", "b();", "c();", "d();", "e();", "f();", "g();", "h();"];
        string Expected()
        {
            var one = new ContentSecurityPolicyBuilder();
            foreach (string script in scripts)
            {
                _ = one.AddInlineScript(script);
            }

            return one.Build();
        }

        string expected = Expected();
        for (int run = 0; run < 5; run++)
        {
            var pages = new ContentSecurityPolicyBuilder[scripts.Length];
            byte[][] bytes = new byte[scripts.Length][];
            _ = Parallel.For(0, scripts.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                var builder = new ContentSecurityPolicyBuilder();
                bytes[i] = WritePage(w => _ = builder.WriteInlineScript(w, scripts[i]));
                pages[i] = builder;
            });

            var merged = new ContentSecurityPolicyBuilder();
            foreach (ContentSecurityPolicyBuilder page in Enumerable.Reverse(pages))
            {
                merged.Merge(page);
            }

            Assert.AreEqual(expected, merged.Build());
            for (int i = 0; i < scripts.Length; i++)
            {
                Assert.AreEqual("<script>" + scripts[i] + "</script>", Encoding.UTF8.GetString(bytes[i]));
            }
        }
    }

    [TestMethod]
    public void Allow_WithAnUndefinedDirectiveOrSource_Throws()
    {
        var builder = new ContentSecurityPolicyBuilder();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.Allow((CspDirective)9, CspSource.Self));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.Allow(CspDirective.Image, (CspSource)9));
    }

    [TestMethod]
    public void NullArguments_AreRefused()
    {
        var builder = new ContentSecurityPolicyBuilder();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => builder.AddInlineScript(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => builder.AddInlineStyle(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => builder.AddStyleAttribute(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => builder.Merge(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ContentSecurityPolicyBuilder.HashSource(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ContentSecurityPolicyBuilder.NormalizeInlineText(null!));
    }

    // ------------------------------------------------------------------ determinism (FR-WEB-002)

    private static (byte[] Page, string Policy) BuildCompletePage()
    {
        var builder = new ContentSecurityPolicyBuilder();
        builder.Allow(CspDirective.Image, CspSource.Self);
        builder.Allow(CspDirective.Font, CspSource.Data);
        byte[] page = WritePage(w =>
        {
            _ = HtmlDocumentHeader.Write(w, "de-DE", "9.8.7");
            _ = builder.WriteInlineStyle(w, "body{margin:0;opacity:0.5;line-height:1.25}");
            _ = w.EndElement().NewLine().StartElement("body").NewLine();
            _ = w.StartElement("h1").Text("Zahlen 1.234,5 und -7").EndElement().NewLine();
            _ = builder.WriteInlineScript(w, "var n = 1234.5, d = new Date(0).getTime();\r\n");
            _ = w.EndAllElements();
        });

        return (page, builder.Build());
    }

    // A culture that is as unlike the invariant one as a clone of it can be made, so that even an invariant-globalization run catches a call that
    // formats a number or a date with the current culture.
    private static CultureInfo OddCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "~";
        culture.NumberFormat.PositiveSign = "!";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = "'";
        culture.NumberFormat.NativeDigits = ["\u0660", "\u0661", "\u0662", "\u0663", "\u0664", "\u0665", "\u0666", "\u0667", "\u0668", "\u0669"];
        culture.DateTimeFormat.DateSeparator = "#";
        culture.DateTimeFormat.TimeSeparator = "_";
        return culture;
    }

    [TestMethod]
    [Requirement("FR-WEB-002")]
    public void Page_AndPolicy_DoNotDependOnTheCultureOrOnWhenTheyAreWritten()
    {
        // The matrix of cultures runs with the InvariantGlobalizationOff configuration; the odd culture runs in every configuration.
        var cultures = new List<CultureInfo> { CultureInfo.InvariantCulture, OddCulture() };
        if (!TestGlobalization.IsInvariant)
        {
            foreach (string name in new[] { "tr-TR", "de-DE", "ar-SA", "ja-JP", "th-TH", "fa-IR", "hi-IN" })
            {
                cultures.Add(CultureInfo.GetCultureInfo(name));
            }
        }

        (byte[] firstPage, string firstPolicy) = BuildCompletePage();
        var differences = new List<string>();
        foreach (CultureInfo culture in cultures)
        {
            var thread = new Thread(() =>
            {
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;
                (byte[] page, string policy) = BuildCompletePage();
                Thread.Sleep(15);
                (byte[] later, string laterPolicy) = BuildCompletePage();
                if (!page.AsSpan().SequenceEqual(firstPage) || !later.AsSpan().SequenceEqual(firstPage) || policy != firstPolicy || laterPolicy != firstPolicy)
                {
                    lock (differences)
                    {
                        differences.Add("'" + culture.Name + "'");
                    }
                }
            });
            thread.Start();
            thread.Join();
        }

        Assert.IsEmpty(differences, "The output differs under " + string.Join(", ", differences));

        // And the bytes themselves are the ones written down by hand, so that "the same" cannot mean "the same wrong".
        string text = Encoding.UTF8.GetString(firstPage);
        Assert.StartsWith("<!DOCTYPE html>\n<html lang=\"de-DE\">\n<head>\n<meta charset=\"utf-8\">\n", text);
        Assert.Contains("<style>body{margin:0;opacity:0.5;line-height:1.25}</style>", text);
        Assert.Contains("<h1>Zahlen 1.234,5 und -7</h1>", text);
        Assert.Contains("<script>var n = 1234.5, d = new Date(0).getTime();\n</script>", text);
        Assert.Contains("content=\"PowerSharp 9.8.7\"", text);
        Assert.StartsWith("default-src 'none'; img-src 'self'; font-src data:; style-src 'sha256-", firstPolicy);
    }
}
