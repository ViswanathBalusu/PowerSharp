// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Ai;
using PowerSharp.Charts;
using PowerSharp.Conversion;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Formatting;
using PowerSharp.Integration.Tests.Reliability;
using PowerSharp.Mcp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Accessibility;

/// <summary>
/// Accessibility is on without asking for it (T35.13.04): the tools for agents and the MCP server run the rules for alternative texts, reading order, table headers, link texts, languages and
/// contrast, their findings reach the conformance report, and the exports write structure, alternative texts and languages.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class DefaultsTests
{
    private static readonly string[] s_rules = ["PSL3810", "PSL3811", "PSL3812", "PSL3813", "PSL3814", "PSL3823"];

    /// <summary>The criteria of WCAG that the rules answer.</summary>
    private static readonly string[] s_criteria = ["1.1.1", "1.3.1", "1.3.2", "1.4.3", "2.4.4", "3.1.2"];

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(60);

    [TestMethod]
    [Requirement("NFR-NFR-214")]
    public void Rules_AreEnabledByDefault()
    {
        // The registry of the tools: the rules of the core and those that need the layout.
        LintRuleRegistry registry = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule()).Build();
        foreach (string code in s_rules)
        {
            Assert.IsTrue(registry.TryGetRule(code, out LintRuleDescriptor? rule), code);
            Assert.IsTrue(rule.EnabledByDefault, code);
        }
    }

    [TestMethod]
    [Timeout(60_000)]
    [Requirement("NFR-NFR-214")]
    public async Task AiTools_FindTheProblems_AndReportThem()
    {
        using var session = new PresentationSession();
        using var file = new MemoryStream(Problems());
        _ = await session.OpenAsync(file, "problems");
        IReadOnlyList<AIFunction> tools = PowerSharpTools.Create(new ToolsetOptions { Session = session, IncludeReportTools = true });

        CheckLint(await CallAsync("lint_presentation"));
        CheckReport(await CallAsync("check_accessibility"));

        async Task<JsonElement> CallAsync(string name)
        {
            object? result = await tools.Single(tool => tool.Name == name).InvokeAsync([]);
            return JsonElement.Parse(result as string ?? ((AIContent[])result!).OfType<TextContent>().Single().Text);
        }
    }

    [TestMethod]
    [Timeout(120_000)]
    [Requirement("NFR-NFR-214")]
    public async Task McpServer_FindsTheProblems_AndReportsThem()
    {
        using var folder = new TestTempDirectory();
        _ = folder.WriteAllBytes("problems.pptx", Problems());
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        var input = new Pipe();
        var output = new Pipe();
        using var reader = new StreamReader(output.Reader.AsStream(), Encoding.UTF8);
        Task run = server.RunAsync(input.Reader.AsStream(), output.Writer.AsStream());
        int id = 0;

        _ = await CallAsync("open_presentation", """{"path":"problems.pptx"}""");
        CheckLint(await CallAsync("lint_presentation", "{}"));
        CheckReport(await CallAsync("check_accessibility", "{}"));

        await input.Writer.CompleteAsync();
        await run.WaitAsync(s_patience);

        async Task<JsonElement> CallAsync(string name, string arguments)
        {
            string number = (++id).ToString(CultureInfo.InvariantCulture);
            string line = "{\"jsonrpc\":\"2.0\",\"id\":" + number + ",\"method\":\"tools/call\",\"params\":{\"name\":\"" + name + "\",\"arguments\":" + arguments
                + ",\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientInfo\":{\"name\":\"test\",\"version\":\"1\"},\"io.modelcontextprotocol/clientCapabilities\":{}}}}\n";
            _ = await input.Writer.WriteAsync(Encoding.UTF8.GetBytes(line));
            while (true)
            {
                var message = JsonElement.Parse(await reader.ReadLineAsync().WaitAsync(s_patience) ?? throw new InvalidOperationException("The server ended."));
                if (message.TryGetProperty("id", out JsonElement of) && of.ToString() == number && message.TryGetProperty("result", out JsonElement result))
                {
                    Assert.IsTrue(result.TryGetProperty("structuredContent", out JsonElement content), result.ToString());
                    return content;
                }

                Assert.IsFalse(message.TryGetProperty("error", out _), message.ToString());
            }
        }
    }

    [TestMethod]
    [Requirement("NFR-NFR-215")]
    public void PdfExport_WritesTagsAlternativeTextsAndLanguages()
    {
        using Presentation deck = Described();
        using var output = new MemoryStream();

        // The structure does not depend on how the objects are packed, which only makes them readable here.
        _ = deck.SaveAsPdf(output, new PdfExportOptions { Rendering = ReliabilityDecks.Render(), Compression = new PdfCompressionOptions { ObjectStreams = false } });

        string text = Encoding.Latin1.GetString(output.ToArray());
        Assert.IsTrue(new PdfExportOptions().Accessibility.Tagged);
        foreach (string expected in (string[])["/StructTreeRoot", "/Alt", "/Lang", "/Marked true"])
        {
            Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), expected + " is not in the file.");
        }
    }

    [TestMethod]
    [Requirement("NFR-NFR-215")]
    [DataRow(ExportFormat.Html)]
    [DataRow(ExportFormat.Html5)]
    public void HtmlExports_WriteStructureAlternativeTextsAndLanguages(ExportFormat format)
    {
        using Presentation deck = Described();
        using var output = new MemoryStream();

        _ = Converter.Convert(deck, output, format, new ConvertOptions { Rendering = ReliabilityDecks.Render() });

        string text = Encoding.UTF8.GetString(output.ToArray());
        foreach (string expected in (string[])["<html lang=", "A star that stands for success", "lang=\"fr-FR\"", "Bonjour"])
        {
            Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), expected + " is not in the page.");
        }
    }

    [TestMethod]
    [Requirement("NFR-NFR-215")]
    public void SvgExport_WritesNamesAndRoles()
    {
        using Presentation deck = Described();
        using var output = new MemoryStream();

        _ = deck.Slides[0].SaveAsSvg(output, new SvgExportOptions { Rendering = ReliabilityDecks.Render() });

        string text = Encoding.UTF8.GetString(output.ToArray());
        Assert.IsTrue(text.Contains("role=", StringComparison.Ordinal));
        Assert.IsTrue(text.Contains("A star that stands for success", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("NFR-NFR-215")]
    public void PresentationFiles_KeepTheMetadata()
    {
        using Presentation deck = Described();
        foreach (DocumentFormat format in (DocumentFormat[])[DocumentFormat.Pptx, DocumentFormat.Ppt, DocumentFormat.Odp])
        {
            using var stream = new MemoryStream();
            deck.Save(stream, format);
            stream.Position = 0;
            using var again = Presentation.Load(stream);

            Shape star = again.Slides[0].Shapes.Shapes[^1];
            Assert.AreEqual("A star that stands for success", star.AltText, format.ToString());
            var text = (AutoShape)again.Slides[0].Shapes.Shapes[^2];
            Assert.AreEqual("fr-FR", text.TextBody!.Paragraphs[0].Runs.First().GetEffective().Language, format.ToString());
        }
    }

    private static void CheckLint(JsonElement report)
    {
        string[] codes = [.. report.GetProperty("findings").EnumerateArray().Select(static finding => finding.GetProperty("ruleId").GetString()!).Distinct()];
        foreach (string code in s_rules)
        {
            CollectionAssert.Contains(codes, code, "Found: " + string.Join(' ', codes));
        }
    }

    private static void CheckReport(JsonElement report)
    {
        var criteria = report.GetProperty("criteria").EnumerateArray().ToDictionary(static item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
        foreach (string id in s_criteria)
        {
            Assert.IsTrue(criteria.TryGetValue(id, out JsonElement criterion), id);
            Assert.IsTrue(criterion.GetProperty("findings").GetArrayLength() > 0, id + " has no finding: " + criterion);
        }
    }

    // A deck with one problem for each rule.
    private static byte[] Problems()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        ShapeCollection shapes = slide.Shapes.Shapes;
        _ = shapes.AddChart(ChartType.ClusteredColumn, Box(400, 40, 250, 140));
        _ = shapes.AddTextBox(Box(40, 440, 300, 40), "This stands at the bottom and is read first.");
        _ = shapes.AddTextBox(Box(40, 40, 300, 40), "This stands at the top and is read last.");
        Table table = shapes.AddTable(3, 2, Box(40, 200, 300, 90));
        table.Options = table.Options with { FirstRow = false, FirstColumn = false };
        for (int cell = 0; cell < 6; cell++)
        {
            table.SetText(cell / 2, cell % 2, "Cell");
        }

        AutoShape link = shapes.AddTextBox(Box(400, 200, 200, 40), "click here");
        link.TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.org/report");
        AutoShape languages = shapes.AddTextBox(Box(400, 260, 250, 80), "Bonjour le monde\nGuten Tag\nNo language here");
        languages.TextBody!.Paragraphs[0].Runs.First().Properties.Language = "fr-FR";
        languages.TextBody.Paragraphs[1].Runs.First().Properties.Language = "de-DE";
        AutoShape pale = shapes.AddTextBox(Box(400, 360, 250, 40), "Hard to read");
        pale.TextBody!.Paragraphs[0].Runs.First().Properties.Fill = Fill.Solid(ColorSpec.FromHex("EEEEEE"));
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private static Presentation Described()
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        AutoShape text = slide.Shapes.Shapes.AddTextBox(Box(40, 40, 300, 40), "Bonjour");
        text.TextBody!.Paragraphs[0].Runs.First().Properties.Language = "fr-FR";
        slide.Shapes.Shapes.AddAutoShape(PresetShape.Star5, Box(40, 120, 60, 60)).AltText = "A star that stands for success";
        return deck;
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }
}
