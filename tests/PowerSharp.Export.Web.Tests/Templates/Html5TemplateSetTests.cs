// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Html5;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Export.Web.Tests.Html5;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Templates;

/// <summary>T30.14.02: the page of the HTML5 export comes from templates.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-207")]
public sealed class Html5TemplateSetTests
{
    private const string Hostile = "\"></script><script>alert('1')</script> {{title}} &amp; {{{styles}}}";

    [TestMethod]
    [DataRow("plain", true, false, false)]
    [DataRow("plain", false, false, true)]
    [DataRow("german", true, true, false)]
    [DataRow("german", true, true, true)]
    [DataRow("hostile", true, true, false)]
    [DataRow("hostile", false, true, true)]
    public void TheTemplates_WriteTheBytesOfTheDirectWriter(string kind, bool controls, bool panel, bool isLinked)
    {
        using Presentation deck = Deck(kind);
        Html5ExportOptions options = Options(controls, panel) with { Resources = isLinked ? HtmlResourceMode.Link : HtmlResourceMode.Embed };
        var output = new MemoryExportOutput();
        WebExportResult result = deck.SaveAsHtml5(output, options);
        string actual = Encoding.UTF8.GetString(output.Files["index.html"].Span);

        string expected = string.Empty;
        WebExportResult direct = Html5PageWriter.Run(
            deck,
            isLinked ? new MemoryExportOutput() : null,
            null,
            options,
            (session, player) =>
            {
                expected = Encoding.UTF8.GetString(DirectHtml5Writer.WritePage(session, player, options, CancellationToken.None));
                return session.Complete();
            },
            CancellationToken.None);

        Assert.AreEqual(expected, actual);
        Assert.AreEqual(direct.ContentSecurityPolicy, result.ContentSecurityPolicy);
        Assert.AreEqual(controls, actual.Contains("class=\"ps-bar\"", StringComparison.Ordinal));
        Assert.AreEqual(panel, actual.Contains("class=\"ps-panel\"", StringComparison.Ordinal));
        Assert.Contains("<noscript><style>", actual);
    }

    [TestMethod]
    public void OneReplacedTemplate_ChangesOnlyItsPart()
    {
        using Presentation deck = Deck("german");
        string before = Html5Deck.Export(deck, Options(true, true));
        string header = before[before.IndexOf("<header", StringComparison.Ordinal)..(before.IndexOf("</header>", StringComparison.Ordinal) + 9)];

        string after = Html5Deck.Export(deck, Options(true, true) with { Templates = Html5TemplateSet.Default.With(Html5TemplateSet.Header, "<header>{{title}}, {{slideCount}}</header>") });

        Assert.AreEqual(before.Replace(header, "<header>Bericht, 2</header>", StringComparison.Ordinal), after);
        Assert.AreEqual(before, Html5Deck.Export(deck, Options(true, true)));
    }

    [TestMethod]
    public void AReplacedPage_ReadsTheModel_AndEscapesTheDeck()
    {
        using Presentation deck = Deck("hostile");
        Html5TemplateSet templates = Html5TemplateSet.Default
            .With(Html5TemplateSet.Page, "<title>{{title}}</title>{{#each slides}}{{> row}}{{/each}}<script type=\"application/json\">{{json timeline}}</script>{{#if controls}}1{{/if}}{{#if panel}}2{{/if}}")
            .With("row", "<p title=\"{{title}}\">{{number}} {{ref}} {{href}}</p>\n");

        string page = Html5Deck.Export(deck, Options(true, false) with { Templates = templates });

        Assert.StartsWith("<title>\"&gt;&lt;/script&gt;&lt;script&gt;alert('1')&lt;/script&gt; {{title}} &amp;amp; {{{styles}}}</title><p title=\"Slide 1\">1 slide:256 #slide-1</p>\n<p ", page);
        Assert.EndsWith("</script>1", page);
        Assert.AreEqual(1, page.Split("<script").Length - 1);
    }

    [TestMethod]
    public void EveryKey_HasATemplate_AndCanBeSetToItsOwnText()
    {
        using Presentation deck = Deck("german");
        Html5TemplateSet templates = Html5TemplateSet.Default;
        foreach (string key in Html5TemplateSet.Keys)
        {
            string text = templates.GetText(key);
            Assert.DoesNotContain("\r", text);
            templates = templates.With(key, text);
        }

        Assert.AreEqual(Html5Deck.Export(deck, Options(true, true)), Html5Deck.Export(deck, Options(true, true) with { Templates = templates }));
    }

    [TestMethod]
    public void AWrongTemplateOrKey_IsRefused_AndNoPageIsWritten()
    {
        WebTemplateException exception = Assert.ThrowsExactly<WebTemplateException>(static () => Html5TemplateSet.Default.With(Html5TemplateSet.Head, "<p>\n{{#if x}}"));
        Assert.AreEqual(("PS3015", Html5TemplateSet.Head, 2), (exception.Code.ToString(), exception.TemplateKey, exception.Line));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => Html5TemplateSet.Default.GetText("html-head"));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => Html5TemplateSet.Default.With("", "x"));
        Assert.AreEqual("Templates", Assert.ThrowsExactly<ArgumentException>(static () => new Html5ExportOptions { Templates = null! }.Validate()).ParamName);

        using Presentation deck = Deck("plain");
        using var output = new MemoryStream();
        exception = Assert.ThrowsExactly<WebTemplateException>(
            () => deck.SaveAsHtml5(output, Options(true, true) with { Templates = Html5TemplateSet.Default.With(Html5TemplateSet.Foot, "{{> none}}") }));
        Assert.AreEqual("PS3014", exception.Code.ToString());
        Assert.AreEqual(0, output.Length);
    }

    private static Html5ExportOptions Options(bool controls, bool panel)
    {
        return new Html5ExportOptions
        {
            Player = new Html5PlayerOptions { Controls = controls },
            Notes = new HtmlNotesOptions { Notes = panel ? HtmlSidePlacement.Below : HtmlSidePlacement.None },
            Rendering = HtmlDeck.Hermetic(),
        };
    }

    // Two slides; the shapes of the first one fade in and out.
    private static Presentation Deck(string kind)
    {
        Presentation deck = Html5Deck.Create(2, 1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.s_fadeOut);
        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Push);
        deck.Properties.Core.Title = kind == "hostile" ? Hostile : "Bericht";
        if (kind != "plain")
        {
            deck.Properties.Core.Subject = kind == "hostile" ? Hostile : "Zahlen";
            deck.Properties.Core.Language = "de-DE";
            deck.Slides[0].Shapes.Shapes[0].Name = kind == "hostile" ? Hostile : "Kasten";
        }

        return deck;
    }
}
