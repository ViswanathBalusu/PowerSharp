// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Layouts;

/// <summary>The page with all slides (T30.02.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DocumentLayoutTests
{
    [TestMethod]
    [Requirement("FR-WEB-020")]
    [Requirement("FR-WEB-024")]
    [DataRow(false)]
    [DataRow(true)]
    public void Page_IsTheGoldenOne(bool hasSections)
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        deck.Properties.Core.Title = "Report";
        if (hasSections)
        {
            _ = deck.Sections.Add("Start", deck.Slides[0]);
        }

        string markup = HtmlDeck.Markup(HtmlDeck.Export(deck)).Replace(PowerSharp.Export.Web.Html.HtmlDocumentHeader.GeneratorContent(), "[generator]", StringComparison.Ordinal);

        // The order of spec 30 section 6.1: head, skip link, header, list of slides, main with a section for each slide, fonts.
        string head = """
            <!DOCTYPE html>
            <html lang="en-US">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="generator" content="[generator]">
            <title>Report</title>
            <link href="data:," rel="icon">
            [style]
            </head>
            <body class="ps-document">
            <a class="ps-skip" href="#main">Skip to slides</a>
            <header class="ps-header"><h1>Report</h1></header>
            <nav class="ps-nav" aria-label="Slides"><ol>
            <li><a href="#slide-1">Slide 1</a></li>
            <li><a href="#slide-2">Slide 2</a></li>
            </ol></nav>
            <main id="main" tabindex="-1">

            """;
        string Slide(int number, string level, string letter)
        {
            return $"""
                <section id="slide-{number}" class="ps-slide" aria-labelledby="slide-{number}-title" data-ref="slide:{255 + number}">
                <{level} id="slide-{number}-title">Slide {number}</{level}>
                <div class="ps-slide-box" style="aspect-ratio:1280/720"><div class="ps-visual" aria-hidden="true">[svg]</div></div>
                <div class="ps-text ps-hidden">
                <p data-ref="slide:{255 + number}/shape:4/text/para:0">{letter}</p>
                </div>
                </section>

                """;
        }

        const string Tail = """
            </main>
            [style]
            </body>
            </html>

            """;
        string slides = hasSections
            ? "<section class=\"ps-section\" aria-labelledby=\"section-1\"><h2 id=\"section-1\">Start</h2>\n" + Slide(1, "h3", "A") + Slide(2, "h3", "B") + "</section>\n"
            : Slide(1, "h2", "A") + Slide(2, "h2", "B");

        Assert.AreEqual((head + slides + Tail).ReplaceLineEndings("\n"), markup);
    }

    [TestMethod]
    [Requirement("FR-WEB-020")]
    [Requirement("FR-WEB-023")]
    public void Page_HasLandmarks_AndTheSkipLinkComesFirst()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        deck.Properties.Core.Title = "Report";

        string markup = HtmlDeck.Markup(HtmlDeck.Export(deck));

        Assert.Contains("<body class=\"ps-document\">\n<a class=\"ps-skip\" href=\"#main\">Skip to slides</a>\n<header class=\"ps-header\"><h1>Report</h1></header>\n", markup);
        Assert.Contains("<nav class=\"ps-nav\" aria-label=\"Slides\"><ol>\n<li><a href=\"#slide-1\">Slide 1</a></li>\n<li><a href=\"#slide-2\">Slide 2</a></li>\n</ol></nav>\n<main id=\"main\" tabindex=\"-1\">\n<section id=\"slide-1\"", markup);
        Assert.Contains("aria-labelledby=\"slide-1-title\" data-ref=\"slide:256\">\n<h2 id=\"slide-1-title\">Slide 1</h2>\n", markup);
    }

    [TestMethod]
    [Requirement("FR-WEB-024")]
    public void Sections_AreHeadingsAboveTheirSlides()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"], ["C"]);
        _ = deck.Sections.Add("First & only", deck.Slides[0]);
        _ = deck.Sections.Add("Second", deck.Slides[2]);

        string markup = HtmlDeck.Markup(HtmlDeck.Export(deck));

        Assert.Contains("<section class=\"ps-section\" aria-labelledby=\"section-1\"><h2 id=\"section-1\">First &amp; only</h2>\n<section id=\"slide-1\"", markup);
        Assert.Contains("</section>\n</section>\n<section class=\"ps-section\" aria-labelledby=\"section-3\"><h2 id=\"section-3\">Second</h2>\n<section id=\"slide-3\"", markup);
        Assert.Contains("<h3 id=\"slide-2-title\">", markup);
        Assert.AreEqual(5, markup.Split("</section>").Length - 1);
    }

    [TestMethod]
    public void WordsOfTheExport_AreMarkedAsEnglishOnPagesInOtherLanguages()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        deck.Properties.Core.Language = "de-DE";

        string page = HtmlDeck.Export(deck);

        Assert.Contains("<html lang=\"de-DE\">", page);
        Assert.Contains("<a class=\"ps-skip\" href=\"#main\" lang=\"en\">", page);
    }
}

/// <summary>The page that shows one slide at a time (T30.02.03). The keyboard is tested in a browser.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideShowLayoutTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Requirement("FR-WEB-021")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Keys_MoveThroughTheSlides_InABrowser()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"], ["C"]);
        string page = HtmlDeck.Export(deck, new HtmlExportOptions { Layout = HtmlLayout.SlideShow });
        const string Script = """
            <script>
            const seen = [];
            const note = () => seen.push(document.querySelector('.ps-position').textContent + ' ' + [...document.querySelectorAll('.ps-slide')].filter(s => s.offsetParent !== null).map(s => s.id).join(','));
            note();
            for (const key of ['ArrowRight', 'PageDown', 'ArrowRight', 'ArrowLeft', 'End', 'Home', 'PageUp']) {
                dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
                note();
            }
            dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', ctrlKey: true }));
            note();
            document.querySelector('.ps-next').click();
            note();
            document.documentElement.dataset.result = seen.join('|') + '|' + document.querySelector('.ps-status').textContent;
            </script>
            """;

        string result = HtmlDeck.RunInBrowser(page.Replace("</body>", Script + "</body>", StringComparison.Ordinal), TestContext.CancellationToken);

        Assert.AreEqual(
            "1 / 3 slide-1|2 / 3 slide-2|3 / 3 slide-3|3 / 3 slide-3|2 / 3 slide-2|3 / 3 slide-3|1 / 3 slide-1|1 / 3 slide-1|1 / 3 slide-1|2 / 3 slide-2|2 of 3: Slide 2",
            result);
    }

    [TestMethod]
    [Requirement("FR-WEB-021")]
    public void Page_IsACarousel_WhoseControlsWaitForTheScript()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        deck.Properties.Core.Title = "Report";

        string page = HtmlDeck.Export(deck, new HtmlExportOptions { Layout = HtmlLayout.SlideShow }, out WebExportResult result);

        Assert.Contains("<div class=\"ps-show\" aria-label=\"Report\" aria-roledescription=\"carousel\" role=\"region\">", page);
        Assert.Contains("<div class=\"ps-controls\" hidden>", page);
        Assert.Contains("aria-label=\"Previous slide\"", page);
        Assert.Contains("aria-live=\"polite\"", page);
        Assert.Contains("aria-label=\"2 of 2: Slide 2\" aria-roledescription=\"slide\" data-ref=\"slide:257\" role=\"group\"", page);
        Assert.AreEqual(1, page.Split("<script>").Length - 1);
        HtmlDeck.AssertAllowed(page, result.ContentSecurityPolicy);
    }

    [TestMethod]
    public void WithFiles_TheScriptIsOne()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, new HtmlExportOptions { Layout = HtmlLayout.SlideShow });

        string script = files.Keys.Single(static name => name.EndsWith(".js", StringComparison.Ordinal));
        Assert.Contains("<script src=\"" + script + "\"></script>", files["index.html"]);
        Assert.Contains("script-src 'self'", result.ContentSecurityPolicy);
    }
}

/// <summary>A page for each slide (T30.02.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlidePerFileLayoutTests
{
    [TestMethod]
    [Requirement("FR-WEB-022")]
    public void Pages_AreLinkedInOrder()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"], ["C"]);
        HtmlDeck.Shape(deck, 0, 0).ClickAction = Hyperlink.ToSlide(deck.Slides[2]);

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, new HtmlExportOptions { Layout = HtmlLayout.SlidePerFile });

        Assert.AreEqual("index.html,slide-1.html,slide-2.html,slide-3.html", string.Join(",", result.Files.Where(static file => file.EndsWith(".html", StringComparison.Ordinal))));
        Assert.Contains("<li><a href=\"slide-2.html\">Slide 2</a></li>", files["index.html"]);
        Assert.DoesNotContain("class=\"ps-slide\"", files["index.html"]);
        Assert.Contains("<li><a href=\"slide-1.html\">First</a></li><li><a href=\"slide-1.html\" rel=\"prev\">Previous</a></li><li><a href=\"slide-3.html\" rel=\"next\">Next</a></li><li><a href=\"index.html\">All slides</a></li>", files["slide-2.html"]);
        Assert.DoesNotContain("rel=\"prev\"", files["slide-1.html"]);
        Assert.DoesNotContain("rel=\"next\"", files["slide-3.html"]);
        Assert.Contains("<a href=\"slide-3.html\">A</a>", HtmlDeck.Text(files["slide-1.html"]));
        foreach (string name in new[] { "index.html", "slide-1.html", "slide-3.html" })
        {
            HtmlDeck.AssertAllowed(files[name], result.ContentSecurityPolicy);
        }
    }
}
