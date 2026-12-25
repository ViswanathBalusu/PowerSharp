// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Export.Svg.Tests.Visual;

/// <summary>
/// Exported slides inside a page, checked by axe-core in Chromium, Firefox and WebKit, and the names that a screen reader gets (T29.16.03, TR-SVG-006). axe-core is a development package of
/// apps/web, whose lock file pins it (spec 02 section 2.4); the tests read its script from there and are inconclusive when nobody installed it. <c>POWERSHARP_AXE</c> names another copy.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SVG-006")]
[Requirement("FR-SVG-083")]
[Requirement("FR-SVG-084")]
public sealed class SvgAccessibilityTests
{
    private const string AxeVariable = "POWERSHARP_AXE";
    private const string Title = "Quarterly report & outlook";
    private const string LinkTip = "Opens the report";
    private const string Ornament = "Ornament that nobody has to hear";

    // Runs every rule that is on by default, those for good practice too, and asks axe for the name of each element that has a role.
    private const string Check = """
        (async () => {
          const result = await axe.run(document);
          axe.setup(document);
          const names = [...document.querySelectorAll("svg, svg [role], svg a")]
            .map(e => ({ role: e.getAttribute("role") ?? e.localName, name: axe.commons.text.accessibleText(e), hidden: e.closest("[aria-hidden=true]") !== null }));
          axe.teardown();
          return JSON.stringify({
            violations: result.violations.map(v => v.id + " at " + v.nodes.map(n => n.target.join(" ") + " (" + n.failureSummary + ")").join(", ")),
            passes: result.passes.map(p => p.id),
            names
          });
        })()
        """;

    public required TestContext TestContext { get; set; }

    private static (string Name, SvgExportOptions Options)[] Variants =>
    [
        ("svg11", SvgExportOptions.Default),
        ("svg2", SvgExportOptions.Default with { Profile = SvgProfile.Svg2 }),
        ("outlines", SvgExportOptions.Default with { Text = SvgTextMode.Outlines }),
    ];

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task Fixtures_HaveNoFindingOfAxe_AndTheExpectedNames(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        (string program, string axe) = Require(engine);
        using Presentation deck = Fixture();
        using var folder = new TestTempDirectory();
        File.Copy(axe, Path.Combine(folder.Path, "axe.js"));
        await using BrowserRenderer browser = await BrowserRenderer.StartAsync(engine, program, ct);
        foreach ((string name, SvgExportOptions options) in Variants)
        {
            // Both slides in one page: their IDs must not meet, so each has a prefix of its own.
            string page = Path.Combine(folder.Path, name + ".html");
            await File.WriteAllTextAsync(page, Page([.. deck.Slides.Select((slide, i) => Export(slide, options with { IdPrefix = "s" + (i + 1) + "-" }))]), ct);

            JsonNode report = JsonNode.Parse(await browser.EvaluateAsync(page, Check, ct))!;

            string what = engine + " " + name;
            Assert.AreEqual(string.Empty, string.Join('\n', Texts(report["violations"]!)), what);
            string[] passes = Texts(report["passes"]!);
            // axe takes a[href] for a link; in SVG 1.1, which has xlink:href, the role says it, and another rule reads its name.
            foreach (string rule in (string[])["svg-img-alt", "aria-roles", "aria-valid-attr-value", options.Profile == SvgProfile.Svg2 ? "link-name" : "aria-command-name"])
            {
                CollectionAssert.Contains(passes, rule, what + ": the rule looked at nothing.");
            }

            var names = report["names"]!.AsArray().Where(static node => !node!["hidden"]!.GetValue<bool>()).Select(static node => (Role: node!["role"]!.GetValue<string>(), Name: node["name"]!.GetValue<string>())).ToList();
            TestContext.WriteLine(what + ": " + string.Join("; ", names));
            foreach ((string Role, string Name) expected in Expected())
            {
                CollectionAssert.Contains(names, expected, what);
            }

            if (engine == BrowserEngine.Chromium)
            {
                // What the browser itself tells assistive technology.
                IReadOnlyList<(string Role, string Name)> tree = await browser.ReadAccessibilityTreeAsync(ct);
                TestContext.WriteLine(what + ", tree: " + string.Join("; ", tree.Where(static node => node.Name.Length > 0)));
                foreach ((_, string expected) in Expected())
                {
                    Assert.IsTrue(tree.Any(node => node.Name == expected), what + ": the tree has no " + expected);
                }

                Assert.IsTrue(tree.Any(static node => node.Role == "link" && node.Name == LinkTip), what + ": the tree has no link with the screen tip as its name.");
                Assert.IsFalse(tree.Any(static node => node.Name.Contains("Ornament", StringComparison.Ordinal)), what + ": a decorative shape is read.");
            }
        }
    }

    // The checker must be able to fail: the same page without the names, and one with a role that does not exist.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(" aria-label=\"Revenue by quarter\"", "", "svg-img-alt")]
    [DataRow("role=\"graphics-document\"", "role=\"slide\"", "aria-roles")]
    public async Task BrokenMarkup_IsFound(string old, string changed, string rule)
    {
        CancellationToken ct = TestContext.CancellationToken;
        (string program, string axe) = Require(BrowserEngine.Chromium);
        using Presentation deck = Fixture();
        using var folder = new TestTempDirectory();
        File.Copy(axe, Path.Combine(folder.Path, "axe.js"));
        string svg = Export(deck.Slides[0], SvgExportOptions.Default);
        Assert.Contains(old, svg);
        string page = Path.Combine(folder.Path, "page.html");
        await File.WriteAllTextAsync(page, Page([svg.Replace(old, changed, StringComparison.Ordinal)]), ct);
        await using BrowserRenderer browser = await BrowserRenderer.StartAsync(BrowserEngine.Chromium, program, ct);

        string[] violations = Texts(JsonNode.Parse(await browser.EvaluateAsync(page, Check, ct))!["violations"]!);

        Assert.IsTrue(violations.Any(violation => violation.StartsWith(rule + " ", StringComparison.Ordinal)), string.Join('\n', violations));
    }

    private static (string Role, string Name)[] Expected()
    {
        return
        [
            ("graphics-document", Title),
            ("graphics-document", "Slide 2"),
            ("img", "The office in the north, seen from the harbor"),
            ("img", "Revenue by quarter"),
            ("group", "Costs of the regions"),
            ("group", "Two \"related\" steps <1 & 2>"),
        ];
    }

    private static (string Program, string Axe) Require(BrowserEngine engine)
    {
        string? program = BrowserRenderer.Find(engine);
        string axe = Environment.GetEnvironmentVariable(AxeVariable) is { Length: > 0 } named
            ? named
            : Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "apps", "web", "node_modules", "axe-core", "axe.min.js");
        if (program is null)
        {
            Assert.Inconclusive($"{engine} is not installed. Set POWERSHARP_BROWSER to a program of this engine, or PLAYWRIGHT_BROWSERS_PATH to the browsers of Playwright.");
        }

        if (!File.Exists(axe))
        {
            Assert.Inconclusive("axe-core is not installed. Run npm ci --ignore-scripts in apps/web, or set " + AxeVariable + " to its axe.min.js.");
        }

        return (program!, axe);
    }

    private static string[] Texts(JsonNode array)
    {
        return [.. array.AsArray().Select(static item => item!.GetValue<string>())];
    }

    private static string Page(IReadOnlyList<string> slides)
    {
        var html = new StringBuilder("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>Slides</title><script src=\"axe.js\"></script></head><body><main><h1>Slides</h1>\n");
        foreach (string slide in slides)
        {
            // The declaration of an XML document has no place inside a page.
            _ = html.Append(slide, slide.IndexOf("<svg", StringComparison.Ordinal), slide.Length - slide.IndexOf("<svg", StringComparison.Ordinal)).Append('\n');
        }

        return html.Append("</main></body></html>\n").ToString();
    }

    private static string Export(Slide slide, SvgExportOptions options)
    {
        using var output = new MemoryStream();
        _ = slide.SaveAsSvg(output, options with { Rendering = options.Rendering with { Fonts = TestFonts.Options, Time = new TestClock() } });
        return Encoding.UTF8.GetString(output.ToArray());
    }

    /// <summary>A slide with a title and one shape of each kind that gets a role, a decorative one and a link; and a slide without a title.</summary>
    private static Presentation Fixture()
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.TitleOnly));
        slide.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder is not null).EnsureTextBody().SetText(Title);
        ShapeCollection shapes = slide.Shapes.Shapes;

        var pixels = new RgbaImage(8, 8);
        pixels.Pixels.AsSpan().Fill(0x80);
        PictureFrame picture = shapes.AddPicture(deck.Images.Add(TestPng.Write(pixels)).Reference, ExportDecks.Box(40, 150, 200, 120), PictureFit.Stretch);
        picture.AltText = "The office in the north, seen from the harbor";
        ChartFrame chart = shapes.AddChart(ChartType.ClusteredColumn, ExportDecks.Box(260, 150, 300, 200), new NewChartData(["Q1", "Q2"], [new NewChartSeries("North", [3, 4])]));
        chart.AltText = "Revenue by quarter";
        Table table = shapes.AddTable(2, 2, ExportDecks.Box(580, 150, 300, 100));
        table.Rows[0].Cells[0].EnsureTextBody().SetText("Region");
        table.Rows[1].Cells[0].EnsureTextBody().SetText("North");
        table.AltText = "Costs of the regions";
        AutoShape steps = shapes.AddAutoShape(PresetShape.Rectangle, ExportDecks.Box(40, 380, 300, 60));
        steps.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0xFF, 0xFF, 0xFF));
        steps.EnsureTextBody().SetText("Plan, then build");
        steps.AltTextTitle = "Two \"related\" steps <1 & 2>";

        AutoShape link = shapes.AddTextBox(ExportDecks.Box(360, 380, 300, 60), "Read ");
        link.TextBody!.Paragraphs[0].AppendRun("the whole report").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/report") with { Tooltip = LinkTip };
        AutoShape ornament = shapes.AddTextBox(ExportDecks.Box(680, 380, 240, 60), Ornament);
        ornament.IsDecorative = true;

        Slide untitled = deck.Slides.Add(deck.Layouts[^1]);
        untitled.Shapes.Shapes.Clear();
        _ = untitled.Shapes.Shapes.AddTextBox(ExportDecks.Box(60, 60, 600, 100), "A slide without a title");
        return deck;
    }
}
