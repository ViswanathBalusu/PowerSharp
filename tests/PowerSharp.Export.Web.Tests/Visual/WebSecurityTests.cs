// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Charts;
using PowerSharp.Export.Svg.Tests.Visual;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>
/// The script injection corpus of corpus/security/web-xss in every place of a deck that has a text or an address, exported in every format that a browser opens as a page, in Chromium, Firefox
/// and WebKit (T30.27.05). A script of the test runs before the page and keeps dialogs, errors, messages of the console and violations of the policy.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-WEB-013")]
public sealed class WebSecurityTests
{
    private const string Listener = """
        (() => {
          const found = [];
          Object.defineProperty(window, 'foundByTest', { value: found });
          for (const name of ['alert', 'confirm', 'prompt', 'print', 'open']) { window[name] = (...args) => { found.push(name + ': ' + args.join(' ')); return null; }; }
          for (const name of ['error', 'warn']) { console[name] = (...args) => { found.push('console.' + name + ': ' + args.join(' ')); }; }
          document.addEventListener('securitypolicyviolation', event => found.push('policy: ' + event.violatedDirective + ' ' + event.blockedURI + ' line ' + event.lineNumber), true);
          window.addEventListener('error', event => found.push('error: ' + (event.message || event.target.outerHTML)), true);
          window.addEventListener('unhandledrejection', event => found.push('rejection: ' + event.reason));
        })();
        """;

    // Sends what inline handlers wait for, follows the addresses that run something, and looks for what could run. The scripts of the page are counted by the test.
    private const string Provoke = """
        (async () => {
          const found = window.foundByTest;
          if (!found) { return JSON.stringify(['The listener is not there.']); }
          for (const element of document.querySelectorAll('*')) {
            for (const attribute of element.attributes) {
              if (/^on/i.test(attribute.name)) { found.push('handler: ' + attribute.name + ' of ' + element.localName); }
              if (attribute.localName === 'srcdoc') { found.push('srcdoc'); }
              if (['href', 'src', 'action', 'formaction', 'data', 'poster', 'xlink:href'].includes(attribute.name) && attribute.value !== '') {
                let address;
                try { address = new URL(attribute.value, document.baseURI); } catch { continue; }
                const isPicture = address.protocol === 'data:' && (element.localName === 'img' || element.localName === 'image' || element.localName === 'source' || element.localName === 'link' || element.localName === 'audio' || element.localName === 'video');
                if (!['http:', 'https:', 'mailto:', 'tel:', 'file:'].includes(address.protocol) && !isPicture) { found.push('address: ' + attribute.name + '=' + attribute.value); }
              }
            }
            if (['iframe', 'object', 'embed', 'base', 'form', 'applet', 'frame', 'portal', 'foreignObject'].includes(element.localName)) { found.push('element: ' + element.localName); }
            if (element.localName === 'meta' && /^refresh$/i.test(element.httpEquiv)) { found.push('refresh'); }
          }
          for (const element of document.querySelectorAll('body *, svg *')) {
            for (const type of ['mouseover', 'mouseenter', 'focus', 'load', 'error', 'toggle', 'animationstart', 'begin', 'pointerdown', 'keydown']) {
              if (typeof element['on' + type] === 'function') { found.push('handler: on' + type); }
            }
          }
          await new Promise(done => setTimeout(done, 100));
          return JSON.stringify(found);
        })()
        """;

    private const string Marker = "xss";

    public required TestContext TestContext { get; set; }

    private static (string Id, string Value)[] Texts => ReadPayloads("texts");

    private static (string Id, string Value)[] Urls => ReadPayloads("urls");

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task NoExport_RunsAPayload(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);
        await browser.PreloadAsync(Listener, ct);
        using Presentation deck = CreateDeck();
        var failures = new List<string>();
        int opened = 0;
        foreach ((string name, Func<OpenedExport> write) in Exports(deck))
        {
            using OpenedExport export = write();
            string[] files = [.. export.Files.Where(static file => Path.GetExtension(file) is ".html" or ".svg")];
            Assert.IsNotEmpty(files, name);

            // The texts are in the pages: a page that left them out would show nothing.
            Assert.IsTrue(export.Pages.Any(page => File.ReadAllText(new Uri(export.AddressOf(page)).LocalPath).Contains(Marker, StringComparison.Ordinal)), name + " has no payload.");
            foreach (string file in files)
            {
                await browser.GoAsync("about:blank", 1280, 800, ct);
                await browser.GoAsync(export.AddressOf(file), 1280, 800, ct);
                failures.AddRange(OpenedExport.Texts(await browser.AskAsync(Provoke, ct)).Distinct().Select(found => name + " " + file + ": " + found));
                opened++;
            }
        }

        TestContext.WriteLine(engine + ": " + opened + " pages and pictures opened");
        Assert.IsEmpty(failures, engine + "\n" + string.Join('\n', failures.Take(40)));
    }

    // A test that cannot fail proves nothing: the same payloads in a page that writes them as they are, and one that has a policy against them.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task APageThatEscapesNothing_IsFound(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);
        await browser.PreloadAsync(Listener, ct);
        const string Policy = "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:\">";
        using var export = OpenedExport.Write(new Dictionary<string, byte[]>
        {
            ["script.html"] = Page(string.Empty, "<script>alert('xss')</script>"),
            ["handler.html"] = Page(string.Empty, "<img src=\"data:,\" onerror=\"alert('xss')\">"),
            ["address.html"] = Page(string.Empty, "<a href=\"javascript:alert('xss')\">x</a>"),
            ["policy.html"] = Page(Policy, "<script>alert('xss')</script>"),
            ["clean.html"] = Page(Policy, "<p>x</p>"),
        });

        Assert.Contains("alert: xss", await FindAsync("script.html"));
        string[] handler = await FindAsync("handler.html");
        Assert.Contains("alert: xss", handler);
        Assert.Contains("handler: onerror of img", handler);
        Assert.Contains("address: href=javascript:alert('xss')", await FindAsync("address.html"));
        string[] policy = await FindAsync("policy.html");
        Assert.DoesNotContain("alert: xss", policy);
        Assert.IsTrue(policy.Any(static found => found.StartsWith("policy: script-src", StringComparison.Ordinal)), string.Join('\n', policy));
        Assert.IsEmpty(await FindAsync("clean.html"));

        async Task<string[]> FindAsync(string file)
        {
            await browser.GoAsync(export.AddressOf(file), 1280, 800, ct);
            return OpenedExport.Texts(await browser.AskAsync(Provoke, ct));
        }

        static byte[] Page(string head, string body)
        {
            return Encoding.UTF8.GetBytes("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">" + head + "<title>x</title><link href=\"data:,\" rel=\"icon\"></head><body>" + body + "</body></html>");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Payloads_HaveIdsOfTheirOwn()
    {
        foreach ((string Id, string Value)[] payloads in ((string Id, string Value)[][])[Texts, Urls])
        {
            Assert.IsGreaterThan(10, payloads.Length);
            Assert.HasCount(payloads.Length, payloads.Select(static payload => payload.Id).Distinct().ToArray());
            Assert.HasCount(payloads.Length, payloads.Select(static payload => payload.Value).Distinct().ToArray());
        }
    }

    // Every format that a browser opens as a page. The scripts and styles of the exports are part of them, so their policies are tested too.
    private static IEnumerable<(string Name, Func<OpenedExport> Write)> Exports(Presentation deck)
    {
        var side = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.Below);
        foreach (HtmlLayout layout in Enum.GetValues<HtmlLayout>())
        {
            foreach (HtmlSemanticLayer layer in Enum.GetValues<HtmlSemanticLayer>())
            {
                // The pictures of one layer are files beside the page, which are opened too.
                yield return (layout + " " + layer, () => Html(new HtmlExportOptions
                {
                    Layout = layout,
                    SemanticLayer = layer,
                    SlideEmbedding = layer == HtmlSemanticLayer.None ? HtmlSlideEmbedding.External : HtmlSlideEmbedding.Inline,
                    Notes = side,
                }));
            }
        }

        // Each context of a template: a text, an attribute in both quotes, an address, a part of an address, a title and a text area.
        const string Header = """
            <header title="{{deckTitle}}" class='{{deckTitle}}'><h1>{{deckTitle}}</h1><a href="{{deckTitle}}">x</a><a href="https://example.com/?q={{deckTitle}}">y</a><textarea>{{deckTitle}}</textarea></header>
            """;
        yield return ("templates", () => Html(new HtmlExportOptions { Notes = side, Templates = HtmlTemplateSet.Default.With(HtmlTemplateSet.Header, Header) }));
        yield return ("Html5", () => OpenedExport.Write(output => deck.SaveAsHtml5(output, new Html5ExportOptions
        {
            Notes = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.Below, true),
            Rendering = HtmlDeck.Hermetic(),
        })));
        yield return ("Html5 visible", () => OpenedExport.Write(output => deck.SaveAsHtml5(output, new Html5ExportOptions
        {
            SemanticLayer = HtmlSemanticLayer.Visible,
            Resources = HtmlResourceMode.Link,
            Rendering = HtmlDeck.Hermetic(),
        })));
        yield return ("text", () => OpenedExport.Write(new Dictionary<string, byte[]>
        {
            ["text.html"] = Encoding.UTF8.GetBytes("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>x</title><link href=\"data:,\" rel=\"icon\"></head><body>"
                + string.Concat(deck.Slides.SelectMany(static slide => slide.Shapes.Shapes.OfType<AutoShape>()).Where(static shape => shape.TextBody is not null).Select(static shape => shape.TextBody!.ToHtml()))
                + "</body></html>"),
        }));

        OpenedExport Html(HtmlExportOptions options)
        {
            return OpenedExport.Write(output => deck.SaveAsHtml(output, options with { Rendering = HtmlDeck.Hermetic() }));
        }
    }

    // A slide for each text, which stands in every place that a page can show or name, and one with a link for each address.
    private static Presentation CreateDeck()
    {
        (string Id, string Value)[] texts = Texts;
        var deck = Presentation.Create();
        deck.Properties.Core.Title = string.Concat(texts.Select(static payload => payload.Value));
        deck.Properties.Core.Creator = deck.Properties.Core.Subject = deck.Properties.Core.Keywords = deck.Properties.Core.Title;
        byte[] picture = HtmlDeck.Png(4, 4);
        foreach ((string id, string value) in texts)
        {
            Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.TitleOnly));
            slide.Name = value;
            ShapeCollection shapes = slide.Shapes.Shapes;
            shapes.OfType<AutoShape>().First(static shape => shape.Placeholder is not null).EnsureTextBody().SetText(value + " " + id);
            AutoShape box = shapes.AddTextBox(HtmlDeck.Box(20, 100, 300, 60), value);
            box.Name = value;
            box.AltText = value;
            box.AltTextTitle = value;
            Run run = box.TextBody!.Paragraphs[0].Runs.First();
            run.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/?q=" + Uri.EscapeDataString(value)) with { Tooltip = value };
            PictureFrame frame = shapes.AddPicture(deck.Images.Add(picture).Reference, HtmlDeck.Box(340, 100, 40, 40), PictureFit.Stretch);
            frame.Name = value;
            frame.AltText = value;
            frame.ClickAction = Hyperlink.ToUrl("https://example.com/") with { Tooltip = value };
            ChartFrame chart = shapes.AddChart(ChartType.ClusteredColumn, HtmlDeck.Box(20, 200, 200, 120), new NewChartData([value], [new NewChartSeries(value, [1])]));
            chart.AltText = value;
            Table table = shapes.AddTable(2, 1, HtmlDeck.Box(240, 200, 200, 80));
            table.Options = table.Options with { FirstRow = true };
            table.Rows[0].Cells[0].EnsureTextBody().SetText(value);
            table.Rows[1].Cells[0].EnsureTextBody().SetText(value);
            slide.EnsureNotes().Text = value;
            _ = slide.Comments.Add(deck.CommentAuthors.Add(value, "A"), value);
            _ = deck.Sections.Add(value, slide);
        }

        Slide links = deck.Slides.Add(deck.Layouts[^1]);
        links.Shapes.Shapes.Clear();
        foreach (((string id, string url), int i) in Urls.Select(static (payload, i) => (payload, i)))
        {
            // What a file can say, although the library would refuse to write some of it.
            Hyperlink link;
            try
            {
                link = Hyperlink.ToUrl(url, allowUnsafeScheme: true);
            }
            catch (ArgumentException)
            {
                continue;
            }

            AutoShape box = links.Shapes.Shapes.AddTextBox(HtmlDeck.Box(20, 10 + (36 * i), 300, 30), id);
            box.TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = link;
            links.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, HtmlDeck.Box(340, 10 + (36 * i), 60, 30)).ClickAction = link;
        }

        Assert.IsGreaterThan(5, links.Shapes.Shapes.Count);
        return deck;
    }

    private static (string Id, string Value)[] ReadPayloads(string kind)
    {
        using Stream file = typeof(WebSecurityTests).Assembly.GetManifestResourceStream("web-xss/payloads.json")!;
        return [.. JsonNode.Parse(file, documentOptions: new JsonDocumentOptions())![kind]!.AsArray().Select(static item => (item!["id"]!.GetValue<string>(), item["value"]!.GetValue<string>()))];
    }
}
