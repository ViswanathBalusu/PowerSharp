// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Hooks;

/// <summary>The hooks and their builder (S30.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HtmlHooksTests
{
    private static HtmlExportOptions With(Action<IHtmlBuilder> write)
    {
        return new HtmlExportOptions { Hooks = new HtmlHooks(SlideEnd: (_, html) => write(html)) };
    }

    // What the hook at the end of the first slide wrote.
    private static string Write(Action<IHtmlBuilder> write, out WebExportResult result)
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        string markup = HtmlDeck.Markup(HtmlDeck.Export(deck, With(write), out result));
        int start = markup.IndexOf("</p>\n</div>\n", StringComparison.Ordinal) + "</p>\n</div>\n".Length;
        return markup[start..markup.IndexOf("</section>", start, StringComparison.Ordinal)];
    }

    [TestMethod]
    [Requirement("FR-WEB-100")]
    public void Hooks_AreCalledOnceInTheOrderOfThePage()
    {
        using Presentation deck = HtmlDeck.Create(["A", "B"], ["C"]);
        var calls = new List<string>();
        Action<HtmlHookContext, IHtmlBuilder> Note(string name)
        {
            return (context, html) =>
            {
                calls.Add(name + context.SlideIndex + (context.Shape is null ? string.Empty : "/" + ((Shapes.AutoShape)context.Shape).TextBody!.Paragraphs[0].Text));
                _ = html.StartElement("i").Attribute("class", name).EndElement();
            };
        }

        string page = HtmlDeck.Markup(HtmlDeck.Export(deck, new HtmlExportOptions { Hooks = new HtmlHooks(Note("ds"), Note("de"), Note("ss"), Note("se"), Note("hs"), Note("he")) }));

        Assert.AreEqual("ds-1,ss0,hs0/A,he0/A,hs0/B,he0/B,se0,ss1,hs1/C,he1/C,se1,de-1", string.Join(',', calls));
        Assert.Contains("Skip to slides</a>\n<i class=\"ds\"></i><header", page);
        Assert.Contains("<i class=\"de\"></i>", page[page.IndexOf("</main>", StringComparison.Ordinal)..]);
        int text = page.IndexOf("<div class=\"ps-text", StringComparison.Ordinal);
        Assert.IsLessThan(page.IndexOf("<h2", StringComparison.Ordinal), page.IndexOf("class=\"ss\"", StringComparison.Ordinal));
        Assert.IsGreaterThan(text, page.IndexOf("class=\"hs\"", StringComparison.Ordinal));
        Assert.IsGreaterThan(text, page.IndexOf("class=\"se\"", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-WEB-100")]
    public void DocumentHooks_AreCalledOnEachPage_AndNotForAFragment()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        var calls = new List<int>();
        var options = new HtmlExportOptions { Layout = HtmlLayout.SlidePerFile, Hooks = new HtmlHooks(DocumentStart: (context, _) => calls.Add(context.SlideIndex)) };

        _ = HtmlDeck.ExportFiles(deck, options);
        int pages = calls.Count;
        _ = deck.Slides[0].ToHtml(options with { Rendering = HtmlDeck.Hermetic() });

        Assert.AreEqual("-1,0,1", string.Join(',', calls));
        Assert.AreEqual(3, pages);
    }

    [TestMethod]
    [Requirement("FR-WEB-104")]
    public void Context_HasTheNeighborsAndTheSizeInTheUnitOfThePicture()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"], ["C"]);
        var seen = new List<HtmlHookContext>();
        SlideSize size = deck.SlideSize;

        _ = HtmlDeck.Export(deck, new HtmlExportOptions
        {
            SlideImages = SlideImageFormat.Svg(SvgExportOptions.Default with { Size = new SvgSizing(SvgUnit.Inch) }),
            Hooks = new HtmlHooks(SlideStart: (context, _) => seen.Add(context)),
        });

        Assert.AreEqual("-1 0 1,0 1 2,1 2 -1", string.Join(',', seen.Select(static context => $"{context.PreviousSlideIndex} {context.SlideIndex} {context.NextSlideIndex}")));
        Assert.AreSame(deck.Slides[1], seen[1].Slide);
        Assert.AreEqual("slide:" + deck.Slides[1].Id, seen[1].Ref!.ToString());
        Assert.AreEqual(SvgUnit.Inch, seen[0].SlideImageUnit);
        Assert.AreEqual("in", seen[0].SlideImageUnitCode);
        Assert.AreEqual(size.Width.ToPoints() / 72d, seen[0].SlideImageSize.Width, 0.001);
    }

    [TestMethod]
    [Requirement("FR-WEB-105")]
    public void AHookThatThrows_EndsTheExport()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        var options = new HtmlExportOptions { Hooks = new HtmlHooks(ShapeStart: static (_, _) => throw new FormatException("secret")) };

        WebExportException exception = Assert.ThrowsExactly<WebExportException>(() => HtmlDeck.Export(deck, options));

        Assert.AreEqual("PS3005", exception.Code.ToString());
        Assert.IsInstanceOfType<FormatException>(exception.InnerException);
        Assert.DoesNotContain("secret", exception.Message);
        Assert.AreEqual("slide:" + deck.Slides[0].Id + "/shape:" + HtmlDeck.Shape(deck, 0, 0).Id, exception.Ref!.ToString());
    }

    [TestMethod]
    public void AHookThatChangesThePresentation_EndsTheExport()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        var options = new HtmlExportOptions { Hooks = new HtmlHooks(SlideStart: (_, _) => deck.Slides[0].Hidden = true) };

        Assert.AreEqual("PS3001", Assert.ThrowsExactly<WebExportException>(() => HtmlDeck.Export(deck, options)).Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-WEB-101")]
    public void Builder_EscapesTextAndValues()
    {
        string html = Write(static html => html.StartElement("p").Attribute("title", "\"<&").Text("<script>&").EndElement(), out _);

        Assert.AreEqual("<p title=\"&quot;&lt;&amp;\">&lt;script&gt;&amp;</p>", html);
    }

    [TestMethod]
    [Requirement("FR-WEB-101")]
    [DataRow("script")]
    [DataRow("iframe")]
    [DataRow("object")]
    [DataRow("embed")]
    [DataRow("base")]
    [DataRow("form")]
    [DataRow("meta")]
    [DataRow("SCRIPT")]
    [DataRow("a b")]
    [DataRow("1a")]
    [DataRow("")]
    public void Builder_RefusesElements(string name)
    {
        Exception? inner = Assert.ThrowsExactly<WebExportException>(() => Write(html => html.StartElement(name), out _)).InnerException;

        Assert.IsInstanceOfType<ArgumentException>(inner);
    }

    [TestMethod]
    [Requirement("FR-WEB-101")]
    [DataRow("onclick")]
    [DataRow("onload")]
    [DataRow("ONCLICK")]
    [DataRow("a=b")]
    [DataRow("srcdoc")]
    public void Builder_RefusesAttributes(string name)
    {
        Exception? inner = Assert.ThrowsExactly<WebExportException>(() => Write(html => html.StartElement("p").Attribute(name, "x"), out _)).InnerException;

        Assert.IsInstanceOfType<ArgumentException>(inner);
    }

    [TestMethod]
    [Requirement("FR-WEB-101")]
    [DataRow("a", "href", "javascript:alert(1)")]
    [DataRow("a", "href", " java\nscript:alert(1)")]
    [DataRow("a", "ping", "vbscript:x")]
    [DataRow("img", "src", "data:text/html,x")]
    [DataRow("img", "srcset", "a.png 1x, javascript:x 2x")]
    [DataRow("video", "poster", "javascript:x")]
    [DataRow("q", "cite", "javascript:x")]
    [DataRow("button", "formaction", "javascript:x")]
    [DataRow("a", "xlink:href", "javascript:x")]
    public void Builder_LeavesOutDangerousAddresses(string element, string attribute, string url)
    {
        string html = Write(html => html.StartElement(element).Attribute(attribute, url).EndElement(), out WebExportResult result);

        Assert.DoesNotContain(attribute + "=", html);
        Assert.HasCount(1, result.Summary.Diagnostics.Where(static item => item.Code.ToString() == "PS3002"));
    }

    [TestMethod]
    [Requirement("FR-WEB-101")]
    public void Builder_AllowsItsOwnPicturesAndStyles_AndNoUnsafeStyle()
    {
        string html = Write(
            static html => html.StartElement("img").Attribute("src", "https://example.com/a.png").Attribute("style", "color:red").EndElement()
                .StartElement("b").Attribute("style", "background:url(https://example.com/b.png)").EndElement(),
            out WebExportResult result);

        Assert.AreEqual("<img src=\"https://example.com/a.png\" style=\"color:red\"><b></b>", html);
        Assert.Contains("img-src data: https://example.com;", result.ContentSecurityPolicy);
        HtmlDeck.AssertAllowed(html, result.ContentSecurityPolicy);
        Assert.HasCount(1, result.Summary.Diagnostics.Where(static item => item.Code.ToString() == "PS3003"));
    }

    [TestMethod]
    [Requirement("FR-WEB-102")]
    public void Builder_ClosesWhatIsOpen_AndNothingElse()
    {
        string html = Write(static html => html.StartElement("p").StartElement("b").Text("x"), out WebExportResult result);
        Exception? inner = Assert.ThrowsExactly<WebExportException>(() => Write(static html => html.StartElement("p").EndElement().EndElement(), out _)).InnerException;

        Assert.AreEqual("<p><b>x</b></p>", html);
        Diagnostic diagnostic = result.Summary.Diagnostics.Single(static item => item.Code.ToString() == "PS3004");
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.IsInstanceOfType<InvalidOperationException>(inner);
    }

    [TestMethod]
    [Requirement("FR-WEB-103")]
    public void TrustedHtml_IsWrittenAsItIsAndCounted()
    {
        string html = Write(static html => html.TrustedHtml("<hr>").TrustedHtml("&copy;"), out WebExportResult result);
        _ = Write(static html => html.Text("x"), out WebExportResult none);

        Assert.AreEqual("<hr>&copy;", html);
        Assert.AreEqual(2, result.TrustedHtmlFragments);
        Assert.AreEqual(0, none.TrustedHtmlFragments);
    }

    [TestMethod]
    public void Builder_DoesNotOutliveItsHook()
    {
        IHtmlBuilder? kept = null;
        _ = Write(html => kept = html, out _);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept!.Text("x"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept!.TrustedHtml("x"));
    }

    [TestMethod]
    [Requirement("FR-WEB-101")]
    [DataRow("<script>alert(1)</script>")]
    [DataRow("</style></svg></script><img src=x onerror=alert(1)>")]
    [DataRow("\" onmouseover=\"alert(1)")]
    [DataRow("' onfocus=alert(1) autofocus x='")]
    [DataRow("` onclick=alert(1)")]
    [DataRow("<!--<![CDATA[]]>-->")]
    [DataRow("&lt;script&gt; &#60; &amp")]
    [DataRow("javascript:alert(1)")]
    [DataRow("a\u0000b\u0001c\u000Bd\u001Be\u007Ff")]
    [DataRow("\uD800 and \uDC00 and \uFFFE\uFFFF")]
    [DataRow("\u2028\u2029\u202Eevil\uFEFF")]
    public void Builder_KeepsAnAttackText(string attack)
    {
        string written = Write(html => html.StartElement("p").Attribute("title", attack).Attribute("data-note", attack).Text(attack).EndElement(), out _);

        // Exactly one element, whose values have no quote and no angle bracket, and whose content has no angle bracket.
        System.Text.RegularExpressions.Match element = System.Text.RegularExpressions.Regex.Match(written, "\\A<p data-note=\"([^\"<>]*)\" title=\"([^\"<>]*)\">([^<>]*)</p>");
        if (!element.Success)
        {
            element = System.Text.RegularExpressions.Regex.Match(written, "\\A<p title=\"([^\"<>]*)\" data-note=\"([^\"<>]*)\">([^<>]*)</p>");
        }

        Assert.IsTrue(element.Success, written);

        // A character that a page must not hold is left out or replaced; everything else comes back as it was.
        Assert.IsFalse(written.Any(static character => char.IsControl(character) && character is not ('\n' or '\t' or '\r')), "control characters");
        Assert.AreEqual(Kept(attack), System.Net.WebUtility.HtmlDecode(element.Groups[1].Value).Replace("\uFFFD", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual(Kept(attack), System.Net.WebUtility.HtmlDecode(element.Groups[3].Value).Replace("\uFFFD", string.Empty, StringComparison.Ordinal));
    }

    // HTML Standard 13.2.3.5: controls, lone surrogates and noncharacters are errors in a document.
    private static string Kept(string text)
    {
        var kept = new System.Text.StringBuilder();
        foreach (System.Text.Rune rune in text.EnumerateRunes())
        {
            bool isError = rune.Value == 0xFFFD || (rune.Value & 0xFFFE) == 0xFFFE || (System.Text.Rune.IsControl(rune) && rune.Value is not (0x09 or 0x0A or 0x0D));
            if (!isError)
            {
                _ = kept.Append(rune.ToString());
            }
        }

        return kept.ToString();
    }
}
