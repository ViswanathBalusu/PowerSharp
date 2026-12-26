// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.Conformance.Web;
using PowerSharp.Export.Web;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Accessibility;

/// <summary>The checker over the accessible deck and the corpus, and over pages with one fault each (T35.13.02).</summary>
[TestClass]
[Requirement("NFR-NFR-212")]
public sealed class HtmlAccessibilityCheckerTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(WebCorpus.Exports), typeof(WebCorpus))]
    public void TheAccessibleDeck_HasNoFinding(string export)
    {
        using Presentation deck = AccessibleDeck.Create();
        Dictionary<string, string> files = WebCorpus.Export(deck, export);
        foreach ((string name, string page) in WebCorpus.PagesOf(files))
        {
            List<HtmlAccessibilityFinding> findings = HtmlAccessibilityChecker.Check(page, HtmlAccessibilityChecker.FilesOf(files, name));
            Assert.IsEmpty(findings, export + " " + name + "\n" + string.Join('\n', findings));
        }

        // The page has what the checker looks at.
        string all = string.Concat(files.Values);
        foreach (string part in (string[])["<h1", "<h2", "scope=\"col\"", "seen from the harbor", "Costs fell", "lang=\"de", "Say hello first."])
        {
            Assert.Contains(part, all, export);
        }
    }

    // A deck of the corpus can lack a title or a language, and the export has to make up for it. It cannot make up a header row or a description; those faults are the deck's, and lint reports them.
    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [DynamicData(nameof(WebCorpus.Exports), typeof(WebCorpus))]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void TheCorpus_HasNoFindingOfTheExport(string export)
    {
        var findings = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int pages = 0;
        int ofDecks = 0;
        foreach ((string id, Presentation deck) in WebCorpus.Load(TestContext.CancellationToken))
        {
            Dictionary<string, string> files = WebCorpus.Export(deck, export);
            foreach ((string name, string page) in WebCorpus.PagesOf(files))
            {
                pages++;
                foreach (HtmlAccessibilityFinding finding in HtmlAccessibilityChecker.Check(page, HtmlAccessibilityChecker.FilesOf(files, name)))
                {
                    if (IsOfTheDeck(deck, finding))
                    {
                        ofDecks++;
                        continue;
                    }

                    _ = findings.TryAdd(id + " " + finding.Criterion, name + ": " + finding.Message);
                }
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{pages} pages, {ofDecks} faults of the decks."));
        Assert.IsGreaterThan(0, pages);
        Assert.IsEmpty(findings, string.Join('\n', findings.Take(40).Select(static finding => finding.Key + " " + finding.Value)));
    }

    // Only what the model says counts: a table whose named header row and column have no text, and a picture whose description, or name where it has none, is that of a file.
    private static bool IsOfTheDeck(Presentation deck, HtmlAccessibilityFinding finding)
    {
        if (finding.Node is not { } node || !ElementRef.TryParse(node["data-ref"] ?? node.Ancestors().FirstOrDefault(static outer => outer.Name == "figure")?["data-ref"], out ElementRef? reference))
        {
            return false;
        }

        return reference.Resolve(deck).Node switch
        {
            Table table => !table.Rows.SelectMany(static row => row.Cells).Any(cell =>
                ((table.Options.FirstRow && cell.RowIndex == 0) || (table.Options.FirstColumn && cell.ColumnIndex == 0)) && !string.IsNullOrWhiteSpace(cell.TextBody?.GetPlainText())),
            Shape shape => node["alt"] is { Length: > 0 } alt && (alt == shape.AltText || alt == shape.AltTextTitle || alt == shape.Name),
            _ => false,
        };
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("<h1>a</h1><h2>b</h2><h3>c</h3><h2>d</h2><img src=\"a.png\" alt=\"\"><img src=\"a.png\" alt=\"A house\">", "")]
    [DataRow("<h1>a</h1><table><tr><th scope=\"col\">b</th></tr><tr><td>c</td></tr></table><table role=\"presentation\"><tr><td>c</td></tr></table>", "")]
    [DataRow("<h1>a</h1><p class=\"dim gone\">b</p><p class=\"note\">c</p><svg role=\"img\" aria-label=\"x\"><text fill=\"#eee\">d</text></svg>", "")]
    [DataRow("<h1>a</h1><img src=\"a.png\">", "1.1.1")]
    [DataRow("<h1>a</h1><img src=\"a.png\" alt=\"IMG_01.PNG\">", "1.1.1")]
    [DataRow("<h1>a</h1><svg><path d=\"M0 0\"/></svg>", "1.1.1")]
    [DataRow("<h1>a</h1><a href=\"#\"></a>", "1.1.1")]
    [DataRow("<h1>a</h1><button type=\"button\"><svg aria-hidden=\"true\"></svg></button>", "1.1.1")]
    [DataRow("<p>a</p>", "1.3.1")]
    [DataRow("<h2>a</h2>", "1.3.1")]
    [DataRow("<h1>a</h1><h3>b</h3>", "1.3.1")]
    [DataRow("<h1> </h1>", "2.4.6")]
    [DataRow("<h1>a</h1><table><tr><td>b</td></tr></table>", "1.3.1")]
    [DataRow("<h1>a</h1><table><tr><th>b</th></tr></table>", "1.3.1")]
    [DataRow("<h1>a</h1><p class=\"dim\">b</p>", "1.4.3")]
    [DataRow("<h1>a</h1><div class=\"box\"><p><b>b</b></p></div>", "1.4.3")]
    [DataRow("<h1>a</h1><p class=\"night\">b</p>", "1.4.3")]
    [DataRow("<h1>a</h1><p style=\"color:#aaa\">b</p>", "1.4.3")]
    [DataRow("<h1>a</h1><p lang=\"english language\">b</p>", "3.1.2")]
    public void TheChecker_FindsTheFault(string body, string expected)
    {
        const string Style = """
            /* .dim{color:#fff} */
            :root{--text:#222;--back:#fff}
            body{color:var(--text);background:var(--back)}
            .dim{color:#999}.dim.gone{color:#333}
            .box>p{background:#777}
            p.note,.x:hover{color:var(--none,#444)}
            @media (prefers-color-scheme:dark){.night{background:#333}}
            @media print{p{color:#fff}}
            """;
        string page = "<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>x</title><style>" + Style + "</style></head><body>" + body + "</body></html>";

        string[] criteria = [.. HtmlAccessibilityChecker.Check(page).Select(static finding => finding.Criterion).Distinct()];

        Assert.AreEqual(expected, string.Join(' ', criteria), string.Join('\n', HtmlAccessibilityChecker.Check(page)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("<html>")]
    [DataRow("<html lang=\"\">")]
    [DataRow("<html lang=\"e\">")]
    public void TheChecker_FindsAPageWithoutLanguage(string start)
    {
        Assert.AreEqual("3.1.1", HtmlAccessibilityChecker.Check("<!DOCTYPE html>\n" + start + "<head><title>x</title></head><body><h1>a</h1></body></html>").Single().Criterion);
    }

    // The options that change the page keep it accessible.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(HtmlSemanticLayer.Visible, false)]
    [DataRow(HtmlSemanticLayer.Visible, true)]
    [DataRow(HtmlSemanticLayer.VisuallyHidden, true)]
    public void Options_KeepTheDeckAccessible(HtmlSemanticLayer layer, bool isOneFile)
    {
        using Presentation deck = AccessibleDeck.Create();
        var options = new HtmlExportOptions { SemanticLayer = layer, Rendering = WebCorpus.Rendering };
        var files = new Dictionary<string, string>();
        if (isOneFile)
        {
            using var page = new MemoryStream();
            _ = deck.SaveAsHtml(page, options);
            files["index.html"] = Encoding.UTF8.GetString(page.ToArray());
        }
        else
        {
            var output = new MemoryExportOutput();
            _ = deck.SaveAsHtml(output, options);
            files = output.Files.ToDictionary(static file => file.Key, static file => Encoding.UTF8.GetString(file.Value.Span));
        }

        List<HtmlAccessibilityFinding> findings = HtmlAccessibilityChecker.Check(files["index.html"], HtmlAccessibilityChecker.FilesOf(files, "index.html"));

        Assert.IsEmpty(findings, string.Join('\n', findings));
    }
}
