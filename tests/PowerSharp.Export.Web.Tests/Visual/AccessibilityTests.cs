// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Export.Svg.Tests.Visual;
using PowerSharp.Export.Web.Tests.Html5;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>
/// Every layout of the deck of corpus/accessibility, checked by axe-core with the rules of WCAG 2.2 A and AA in Chromium, Firefox and WebKit (T30.11.04). The deck has no fault of its own, so
/// each finding is one of the export. The script of axe comes over the protocol of the browser and not from the page, whose policy stays as it is.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-WEB-038")]
[Requirement("TR-WEB-004")]
public sealed class AccessibilityTests
{
    private const string Check = """
        axe.run(document, { runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] }).then(result => JSON.stringify([
          result.passes.map(p => p.id).join(' '),
          ...result.violations.map(v => v.id + ' at ' + v.nodes.map(n => n.target.join(' ') + ' (' + n.failureSummary + ')').join(', '))]))
        """;

    public required TestContext TestContext { get; set; }

    private static (string Name, HtmlExportOptions Options)[] Layouts =>
    [
        .. from layout in Enum.GetValues<HtmlLayout>()
           from layer in (HtmlSemanticLayer[])[HtmlSemanticLayer.VisuallyHidden, HtmlSemanticLayer.Visible]
           select (layout + " " + layer, new HtmlExportOptions { Layout = layout, SemanticLayer = layer, Notes = new HtmlNotesOptions(HtmlSidePlacement.Aside, HtmlSidePlacement.Below) }),
    ];

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task EveryLayout_HasNoFindingOfAxe(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        string axe = await OpenedExport.ReadAxeAsync(ct);
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);
        using Presentation deck = AccessibleDeck.Create();
        var failures = new List<string>();
        foreach ((string name, HtmlExportOptions options) in Layouts)
        {
            using var export = OpenedExport.Write(output => deck.SaveAsHtml(output, options with { Rendering = HtmlDeck.Hermetic() }));
            foreach (string page in export.Pages)
            {
                await CheckAsync(browser, axe, export.AddressOf(page), name + " " + page, failures, ct);
            }
        }

        using var show = OpenedExport.Write(output => deck.SaveAsHtml5(
            output, new Html5ExportOptions { Rendering = HtmlDeck.Hermetic(), Notes = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.Below, true) }));
        for (int slide = 1; slide <= deck.Slides.Count; slide++)
        {
            await CheckAsync(browser, axe, show.AddressOf(show.Pages.Single()) + "#slide=" + slide.ToString(CultureInfo.InvariantCulture), "Html5 slide " + slide, failures, ct);
        }

        Assert.IsEmpty(failures, engine + "\n" + string.Join('\n', failures));
    }

    // The gate must be able to fail: a page with one fault for each thing that the export could get wrong.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task APageWithFaults_HasFindings(BrowserEngine engine)
    {
        const string Page = """
            <!DOCTYPE html><html><head><meta charset="utf-8"><title></title></head><body>
            <img src="data:," width="9" height="9"><a href="#x"></a><button></button><p style="color:#aaa;background:#fff">pale</p>
            </body></html>
            """;
        CancellationToken ct = TestContext.CancellationToken;
        string axe = await OpenedExport.ReadAxeAsync(ct);
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);
        using var export = OpenedExport.Write(new Dictionary<string, byte[]> { ["page.html"] = Encoding.UTF8.GetBytes(Page) });
        var failures = new List<string>();

        await CheckAsync(browser, axe, export.AddressOf("page.html"), "page", failures, ct, passes: false);

        foreach (string rule in (string[])["html-has-lang", "document-title", "image-alt", "link-name", "button-name", "color-contrast"])
        {
            Assert.IsTrue(failures.Any(failure => failure.Contains(": " + rule + " ", StringComparison.Ordinal)), rule + " is not in\n" + string.Join('\n', failures));
        }
    }

    // TR-WEB-004: a person with a keyboard goes through every slide, and a screen reader hears each one once.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task Keys_WalkEverySlide_AndEachIsAnnounced(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);

        // What the live region says is kept, because it says the next thing at once.
        await browser.PreloadAsync(
            """
            window.heard = [];
            document.addEventListener('DOMContentLoaded', () => {
              for (const region of document.querySelectorAll('[aria-live]')) {
                new MutationObserver(() => { if (region.textContent) { heard.push(region.getAttribute('aria-live') + ': ' + region.textContent); } }).observe(region, { childList: true, characterData: true, subtree: true });
              }
            });
            """, ct);
        using Presentation deck = AccessibleDeck.Create();
        using var slides = OpenedExport.Write(output => deck.SaveAsHtml(output, new HtmlExportOptions { Layout = HtmlLayout.SlideShow, Rendering = HtmlDeck.Hermetic() }));
        using var player = OpenedExport.Write(output => deck.SaveAsHtml5(output, new Html5ExportOptions { Rendering = HtmlDeck.Hermetic() }));
        foreach ((string name, OpenedExport export) in ((string, OpenedExport)[])[("SlideShow", slides), ("Html5", player)])
        {
            await browser.GoAsync(export.AddressOf("index.html"), 1280, 800, ct);
            Assert.AreEqual("1", await ShownAsync(browser, ct), name);
            for (int slide = 2; slide <= deck.Slides.Count; slide++)
            {
                await PressAsync(browser, "ArrowRight", ct);
                Assert.AreEqual(slide.ToString(CultureInfo.InvariantCulture), await ShownAsync(browser, ct), name);
            }

            await PressAsync(browser, "Home", ct);
            Assert.AreEqual("1", await ShownAsync(browser, ct), name);
            await PressAsync(browser, "End", ct);
            await PressAsync(browser, "ArrowLeft", ct);
            Assert.AreEqual("3", await ShownAsync(browser, ct), name);

            string[] heard = OpenedExport.Texts(await browser.AskAsync("JSON.stringify(heard)", ct));
            string[] expected = ["Figures", "Costs of the regions", "4", "Results of the quarter", "4", "Costs of the regions"];
            Assert.HasCount(expected.Length, heard, name + "\n" + string.Join('\n', heard));
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.StartsWith("polite: ", heard[i], name);
                Assert.Contains(expected[i], heard[i], name);
            }
        }
    }

    // The key that goes to the next control, pressed as a keyboard does. Only the protocol of Chromium is spoken that far.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task Tab_GoesThroughEachSlideInItsOrder()
    {
        const string Focus = """
            (e => e === document.body ? 'body' : (e.closest('.ps-slide')?.querySelector('h2,h3')?.textContent ?? '') + '|' + (e.ariaLabel || e.textContent.trim()) + (getComputedStyle(e).outlineStyle === 'none' && !e.closest('.ps-hidden') ? '!' : '')
              + (getComputedStyle(e).display === 'none' || !e.getClientRects().length ? ' out of sight' : ''))(document.activeElement)
            """;
        CancellationToken ct = TestContext.CancellationToken;
        using Presentation deck = AccessibleDeck.Create();
        using var output = new MemoryStream();
        _ = deck.SaveAsHtml(output, new HtmlExportOptions { Layout = HtmlLayout.SlideShow, Rendering = HtmlDeck.Hermetic() });
        await using BrowserPage page = await BrowserPage.OpenAsync(Encoding.UTF8.GetString(output.ToArray()), ct, width: 1280, height: 800, hasClock: false);
        for (int slide = 0; slide < deck.Slides.Count; slide++)
        {
            _ = await page.EvalAsync("document.activeElement.blur();document.body.focus()", ct);
            var seen = new List<string>();
            for (int i = 0; i < 40; i++)
            {
                await page.KeyAsync("Tab", ct);
                string at = await page.EvalAsync(Focus, ct);
                if (at == "body" || (seen.Count > 0 && at == seen[0]))
                {
                    break;
                }

                seen.Add(at);
            }

            TestContext.WriteLine((slide + 1) + ": " + string.Join(", ", seen));
            Assert.IsTrue(seen.All(static item => !item.EndsWith('!') && !item.EndsWith("out of sight", StringComparison.Ordinal)), string.Join(", ", seen));
            int previous = seen.FindIndex(static item => item.Contains("Previous", StringComparison.Ordinal));
            int next = seen.FindIndex(static item => item.Contains("Next", StringComparison.Ordinal));
            Assert.IsInRange(0, next - 1, previous, string.Join(", ", seen));

            // Only the slide that shows has controls in it.
            string title = ((string[])["Results of the quarter", "Figures", "Costs of the regions", "Slide 4"])[slide];
            Assert.IsTrue(seen.Where(static item => !item.StartsWith('|')).All(item => item.StartsWith(title, StringComparison.Ordinal)), string.Join(", ", seen));
            Assert.AreEqual(slide == 0, seen.Any(static item => item.Contains("the whole report", StringComparison.Ordinal)), string.Join(", ", seen));
            await page.KeyAsync("ArrowRight", ct);
        }
    }

    private static async Task<string> ShownAsync(BrowserRenderer browser, CancellationToken ct)
    {
        return await browser.AskAsync(
            "(async () => { await new Promise(done => setTimeout(done, 50)); const slides = [...document.querySelectorAll('.ps-slide')]; return slides.map((s, i) => getComputedStyle(s).display === 'none' ? '' : String(i + 1)).join(''); })()", ct);
    }

    private static async Task PressAsync(BrowserRenderer browser, string key, CancellationToken ct)
    {
        _ = await browser.AskAsync("(async () => { document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: '" + key + "', bubbles: true, cancelable: true })); return ''; })()", ct);
    }

    private async Task CheckAsync(BrowserRenderer browser, string axe, string address, string name, List<string> failures, CancellationToken ct, bool passes = true)
    {
        await browser.GoAsync("about:blank", 1280, 800, ct);
        await browser.GoAsync(address, 1280, 800, ct);
        _ = await browser.AskAsync("(async () => { " + axe + "\n; return typeof window.axe; })()", ct);
        string[] report = OpenedExport.Texts(await browser.AskAsync(Check, ct));
        failures.AddRange(report.Skip(1).Select(finding => name + ": " + finding));
        TestContext.WriteLine(name + ": passed " + report[0]);
        if (passes)
        {
            // Nothing was found because something was looked at.
            CollectionAssert.IsSubsetOf((string[])["html-has-lang", "document-title"], report[0].Split(' '), name);
        }
    }
}
