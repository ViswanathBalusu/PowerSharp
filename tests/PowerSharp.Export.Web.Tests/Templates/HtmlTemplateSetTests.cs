// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Templates;

/// <summary>The templates of the static pages (T30.14.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-207")]
public sealed class HtmlTemplateSetTests
{
    private const string Hostile = "\"><script>alert('1')</script> {{title}} &amp; {{{styles}}}";

    private static readonly string[] s_kinds = ["plain", "sections", "hostile", "hooks"];

    public static IEnumerable<object[]> Cases =>
        from layout in Enum.GetValues<HtmlLayout>()
        from kind in s_kinds
        select new object[] { layout, kind };

    private static Presentation Deck(string kind)
    {
        string text = kind == "hostile" ? Hostile : "Text";
        Presentation deck = HtmlDeck.Create([text], ["B"], ["C"], ["D"]);
        deck.Properties.Core.Title = kind == "hostile" ? Hostile : "Report";
        if (kind != "plain")
        {
            deck.Properties.Core.Subject = "About " + text;
            deck.Properties.Core.Language = "de-DE";
            _ = deck.Sections.Add(kind == "hostile" ? Hostile : "First & only", deck.Slides[0]);
            _ = deck.Sections.Add(" ", deck.Slides[1]);
            _ = deck.Sections.Add("Last", deck.Slides[3]);
        }

        return deck;
    }

    private static HtmlExportOptions Options(HtmlLayout layout, string kind)
    {
        var options = new HtmlExportOptions { Layout = layout, Rendering = HtmlDeck.Hermetic() };
        return kind != "hooks" ? options : options with
        {
            Css = ".mine{color:red}",
            SlideEmbedding = HtmlSlideEmbedding.External,
            ResourcePolicy = static resource => new HtmlResourceDecision(
                resource.Kind is WebResourceKind.Stylesheet or WebResourceKind.Script ? HtmlResourceDecisionKind.Link : HtmlResourceDecisionKind.Default),
            Hooks = new HtmlHooks
            {
                DocumentStart = static (context, html) => html.Text("start " + context.SlideIndex + "\n"),
                DocumentEnd = static (context, html) => html.Text("end " + context.SlideIndex),
                SlideStart = static (context, html) => html.Text("slide " + context.SlideIndex),
            },
        };
    }

    private static Dictionary<string, string> Files(Presentation deck, HtmlExportOptions options, out WebExportResult result)
    {
        var output = new MemoryExportOutput();
        result = deck.SaveAsHtml(output, options);
        return output.Files.ToDictionary(static file => file.Key, static file => Convert.ToBase64String(file.Value.Span));
    }

    private static Dictionary<string, string> DirectFiles(Presentation deck, HtmlExportOptions options, out WebExportResult result)
    {
        var output = new MemoryExportOutput();
        result = HtmlExporter.Run(
            deck,
            output,
            null,
            options,
            session =>
            {
                switch (options.Layout)
                {
                    case HtmlLayout.SlidePerFile:
                        SlidePerFileLayoutWriter.Write(session, CancellationToken.None);
                        break;
                    case HtmlLayout.SlideShow:
                        DirectParts.WriteFile(session, "index.html", writer => SlideShowLayoutWriter.Write(writer, session, "index.html", CancellationToken.None), CancellationToken.None);
                        break;
                    default:
                        DirectParts.WriteFile(session, "index.html", writer => DocumentLayoutWriter.Write(writer, session, "index.html", CancellationToken.None), CancellationToken.None);
                        break;
                }

                session.Fonts.WriteFiles(CancellationToken.None);
                return session.Complete();
            },
            CancellationToken.None);
        return output.Files.ToDictionary(static file => file.Key, static file => Convert.ToBase64String(file.Value.Span));
    }

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void TheTemplates_WriteTheBytesOfTheDirectWriters(HtmlLayout layout, string kind)
    {
        using Presentation deck = Deck(kind);
        HtmlExportOptions options = Options(layout, kind);

        Dictionary<string, string> actual = Files(deck, options, out WebExportResult result);
        Dictionary<string, string> expected = DirectFiles(deck, options, out WebExportResult direct);

        CollectionAssert.AreEqual(direct.Files.ToArray(), result.Files.ToArray());
        foreach ((string path, string content) in expected)
        {
            Assert.AreEqual(Encoding.UTF8.GetString(Convert.FromBase64String(content)), Encoding.UTF8.GetString(Convert.FromBase64String(actual[path])), path);
            Assert.AreEqual(content, actual[path], path);
        }

        Assert.HasCount(expected.Count, actual);
        Assert.AreEqual(direct.ContentSecurityPolicy, result.ContentSecurityPolicy);
        Assert.AreEqual(direct.Summary.BytesWritten, result.Summary.BytesWritten);
    }

    [TestMethod]
    public void OneReplacedTemplate_ChangesOnlyItsPart()
    {
        using Presentation deck = Deck("sections");
        HtmlExportOptions options = Options(HtmlLayout.Document, "sections");
        string before = HtmlDeck.Export(deck, options);
        string header = before[before.IndexOf("<header", StringComparison.Ordinal)..(before.IndexOf("</header>", StringComparison.Ordinal) + 9)];

        string after = HtmlDeck.Export(deck, options with { Templates = HtmlTemplateSet.Default.With(HtmlTemplateSet.Header, "<header>{{deckTitle}}, {{slideCount}}</header>") });

        Assert.AreEqual(before.Replace(header, "<header>Report, 4</header>", StringComparison.Ordinal), after);
        Assert.AreEqual(before, HtmlDeck.Export(deck, options));
    }

    [TestMethod]
    public void AReplacedPage_ReadsTheModel_AndEscapesTheDeck()
    {
        using Presentation deck = Deck("hostile");
        HtmlTemplateSet templates = HtmlTemplateSet.Default
            .With(HtmlTemplateSet.Document, "<title>{{title}}</title>{{#each groups}}<h1 title=\"{{name}}\" id=\"{{id}}\">{{name}}</h1>{{#each slides}}{{> row}}{{/each}}{{/each}}")
            .With("row", "<p>{{number}} {{ref}} <a href=\"{{href}}\">{{title}}</a></p>\n");

        string page = HtmlDeck.Export(deck, Options(HtmlLayout.Document, "hostile") with { Templates = templates });

        const string Escaped = "&lt;script&gt;alert('1')&lt;/script&gt; {{title}} &amp;amp; {{{styles}}}";
        Assert.StartsWith("<title>\"&gt;" + Escaped + "</title><h1 title=\"&quot;&gt;" + Escaped + "\" id=\"section-1\">\"&gt;" + Escaped + "</h1><p>1 slide:256 <a href=\"#slide-1\">Slide 1</a></p>\n", page);
        Assert.Contains("<h1 title=\"Untitled section\" id=\"section-2\">Untitled section</h1><p>2 slide:257 <a href=\"#slide-2\">Slide 2</a></p>\n<p>3 ", page);
        Assert.DoesNotContain("<script", page);
    }

    [TestMethod]
    public void EveryKey_HasATemplate_AndCanBeSetToItsOwnText()
    {
        using Presentation deck = Deck("sections");
        HtmlTemplateSet templates = HtmlTemplateSet.Default;
        foreach (string key in HtmlTemplateSet.Keys)
        {
            string text = templates.GetText(key);
            Assert.DoesNotContain("\r", text);
            templates = templates.With(key, text);
        }

        foreach (HtmlLayout layout in Enum.GetValues<HtmlLayout>())
        {
            HtmlExportOptions options = Options(layout, "sections");
            CollectionAssert.AreEquivalent(Files(deck, options, out _), Files(deck, options with { Templates = templates }, out _));
        }
    }

    [TestMethod]
    public void AWrongTemplateOrKey_IsRefused()
    {
        WebTemplateException exception = Assert.ThrowsExactly<WebTemplateException>(static () => HtmlTemplateSet.Default.With(HtmlTemplateSet.Head, "<p>\n{{#if x}}"));

        Assert.AreEqual("PS3015", exception.Code.ToString());
        Assert.AreEqual(HtmlTemplateSet.Head, exception.TemplateKey);
        Assert.AreEqual(2, exception.Line);
        _ = Assert.ThrowsExactly<ArgumentException>(static () => HtmlTemplateSet.Default.GetText("html-none"));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => HtmlTemplateSet.Default.With("", "x"));
        Assert.AreEqual("Templates", Assert.ThrowsExactly<ArgumentException>(static () => new HtmlExportOptions { Templates = null! }.Validate()).ParamName);
    }

    [TestMethod]
    public void AMissingPartial_EndsTheExport_WithoutAPage()
    {
        using Presentation deck = Deck("plain");
        var output = new MemoryExportOutput();

        WebTemplateException exception = Assert.ThrowsExactly<WebTemplateException>(
            () => deck.SaveAsHtml(output, Options(HtmlLayout.Document, "plain") with { Templates = HtmlTemplateSet.Default.With(HtmlTemplateSet.Foot, "{{> none}}") }));

        Assert.AreEqual("PS3014", exception.Code.ToString());
        Assert.IsFalse(output.Files.ContainsKey("index.html"));
    }
}
