// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Ai.Export;
using PowerSharp.Charts;
using PowerSharp.Conversion.Export;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Export;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-480")]
[Requirement("FR-PDF-491")]
public sealed class ExportOperationsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("FR-PDF-484")]
    [DataRow("pdf", "a.pdf", 2)]
    [DataRow("xps", "a.xps", 2)]
    [DataRow("tiff", "a.tiff", 2)]
    [DataRow("gif", "a.gif", 2)]
    [DataRow("html", "a.html", 2)]
    [DataRow("html5", "a.html", 2)]
    [DataRow("markdown", "a.md", 2)]
    [DataRow("svg", "a.zip", 2)]
    [DataRow("emf", "a.zip", 2)]
    [DataRow("png", "a.zip", 2)]
    [DataRow("jpeg", "a.zip", 2)]
    [DataRow("xaml", "a.zip", 2)]
    public async Task EveryFormat_GoesToTheTargetOfTheHost_AndTheDeckStays(string format, string target, int pages)
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        long version = presentation.Version;
        var host = new ExportHost();
        JsonElement result = await RunAsync(presentation, "{\"format\":\"" + format + "\",\"output\":{\"target\":\"" + target + "\"}}", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
        Assert.IsTrue(result.GetProperty("written").GetBoolean());
        Assert.AreEqual(pages, result.GetProperty("pageCount").GetInt32());
        byte[] file = host.Files.Single().Value;
        Assert.AreEqual(file.Length, result.GetProperty("bytesWritten").GetInt64());
        JsonElement output = result.GetProperty("output");
        Assert.AreEqual(Convert.ToHexStringLower(SHA256.HashData(file)), output.GetProperty("sha256").GetString());
        Assert.AreEqual(target, output.GetProperty("target").GetString());
        Assert.AreEqual(host.Opened.Single(), output.GetProperty("mediaType").GetString());
        Assert.AreEqual("https://host.test/files/1", output.GetProperty("link").GetString());
        Assert.AreEqual(1, host.Disposed);
        Assert.AreEqual(version, presentation.Version);
        if (target.EndsWith(".zip", StringComparison.Ordinal))
        {
            using var zip = new ZipArchive(new MemoryStream(file));
            Assert.IsGreaterThanOrEqualTo(2, zip.Entries.Count);
            Assert.IsTrue(zip.Entries.All(static entry => entry.FullName.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '/')), "The names are made here.");
        }
    }

    [TestMethod]
    public async Task Frames_GoIntoAZipFile()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        var host = new ExportHost();
        JsonElement result = await RunAsync(presentation, """{"format":"frames","output":{"target":"a.zip"}}""", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
        using var zip = new ZipArchive(new MemoryStream(host.Files["a.zip"]));
        Assert.IsGreaterThan(1, zip.Entries.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-491")]
    public async Task Pdf_IsTheFileThatTheConverterWrites()
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        var host = new ExportHost();
        _ = await RunAsync(presentation, """{"format":"pdf","output":{"target":"a.pdf"}}""", host);
        using var stream = new MemoryStream();
        _ = Converter.Convert(presentation, stream, ExportFormat.Pdf);
        CollectionAssert.AreEqual(stream.ToArray(), host.Files["a.pdf"]);
    }

    [TestMethod]
    [Requirement("FR-PDF-481")]
    [Requirement("FR-PDF-482")]
    [DataRow("""{"output":{"target":"a"}}""", "PSA3805", "/format")]
    [DataRow("""[]""", "PSA3805", "")]
    [DataRow("""{"format":"docx","output":{"target":"a"}}""", "PSA2701", "/format")]
    [DataRow("""{"format":"swf","output":{"target":"a"}}""", "PSA3701", "/format")]
    [DataRow("""{"format":"pdf","colour":1,"output":{"target":"a"}}""", "PSA3805", "/colour")]
    [DataRow("""{"format":"pdf","slides":"7","output":{"target":"a"}}""", "PSA2702", "/slides")]
    [DataRow("""{"format":"pdf","slides":"x","output":{"target":"a"}}""", "PSA2702", "/slides")]
    [DataRow("""{"format":"pdf","slides":["slide:99999"],"output":{"target":"a"}}""", "PSA2702", "/slides/0")]
    [DataRow("""{"format":"pdf","slides":[],"output":{"target":"a"}}""", "PSA2702", "/slides")]
    [DataRow("""{"format":"pdf","slides":3,"output":{"target":"a"}}""", "PSA3805", "/slides")]
    [DataRow("""{"format":"png","layout":{"kind":"handout"},"output":{"target":"a.zip"}}""", "PSA3805", "/layout/kind")]
    [DataRow("""{"format":"png","layout":{"comments":{"position":"right"}},"output":{"target":"a.zip"}}""", "PSA3805", "/layout/comments/position")]
    [DataRow("""{"format":"html","slideFrame":true,"output":{"target":"a"}}""", "PSA3805", "/slideFrame")]
    [DataRow("""{"format":"pdf","charts":{"patterns":true},"output":{"target":"a"}}""", "PSA3805", "/charts/patterns")]
    [DataRow("""{"format":"pdf","charts":{"dataTable":"sometimes"},"output":{"target":"a"}}""", "PSA3805", "/charts/dataTable")]
    [DataRow("""{"format":"png","pdf":{},"output":{"target":"a.zip"}}""", "PSA3805", "/pdf")]
    [DataRow("""{"format":"pdf","pdf":{"compliance":"pdfa-9z"},"output":{"target":"a"}}""", "PSA3805", "/pdf/compliance")]
    [DataRow("""{"format":"pdf","pdf":{"compliance":"pdfa-1b","encryption":{"userPasswordRef":"vault:board"}},"output":{"target":"a"}}""", "PSA2703", "/pdf/encryption")]
    [DataRow("""{"format":"pdf","pdf":{"signature":{"certificateRef":"x"}},"output":{"target":"a"}}""", "PSA2710", "/pdf/signature/certificateRef")]
    [DataRow("""{"format":"pdf"}""", "PSA2704", "/output")]
    [DataRow("""{"format":"pdf","output":{"target":"/etc/a"}}""", "PSA2704", "/output/target")]
    [DataRow("""{"format":"pdf","output":{"target":" "}}""", "PSA2704", "/output/target")]
    [DataRow("""{"format":"png","output":{"target":"a.png"}}""", "PSA2704", "/output/target")]
    [DataRow("""{"format":"frames","output":{"target":"a.png"}}""", "PSA2704", "/output/target")]
    [DataRow("""{"format":"svg","output":{"target":"a.svg"}}""", "PSA2903", "/output/target")]
    [DataRow("""{"format":"emf","output":{"target":"a.emf"}}""", "PSA2903", "/output/target")]
    [DataRow("""{"format":"pdf","ifMatchVersion":999999,"output":{"target":"a"}}""", "PSA3801", "/ifMatchVersion")]
    [DataRow("""{"format":"pdf","pdf":{"images":{"jpegQuality":900}},"output":{"target":"a"}}""", "PSA3806", "/pdf/images/jpegQuality")]
    public async Task WrongRequest_IsRefusedWithItsPlace_AndWritesNothing(string request, string code, string place)
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        var host = new ExportHost();
        JsonElement error = ExportHost.Error(await RunAsync(presentation, request, host), code, place);
        Assert.IsGreaterThan(0, error.GetProperty("message").GetString()!.Length);
        Assert.IsEmpty(host.Files);
        Assert.IsEmpty(host.Opened);
    }

    [TestMethod]
    public async Task UnknownFormat_ListsTheOnesThatThereAre()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        JsonElement error = ExportHost.Error(await RunAsync(presentation, """{"format":"docx"}""", new ExportHost()), "PSA2701", "/format");
        CollectionAssert.AreEqual(ExportFormatCatalog.Names.ToArray(), error.GetProperty("expected").EnumerateArray().Select(static item => item.GetString()).ToArray());
    }

    [TestMethod]
    public async Task HiddenSlides_AreLeftOut_AndAloneAreAnErrorWithAHint()
    {
        using Presentation presentation = FormatDispatchTests.Deck(3);
        presentation.Slides[1].Hidden = true;
        var host = new ExportHost();
        Assert.AreEqual(2, (await RunAsync(presentation, """{"format":"pdf","output":{"target":"a"}}""", host)).GetProperty("pageCount").GetInt32());
        JsonElement error = ExportHost.Error(await RunAsync(presentation, """{"format":"pdf","slides":"2","output":{"target":"b"}}""", host), "PSA2702", "/slides");
        StringAssert.Contains(error.GetProperty("hint").GetString(), "includeHidden");
        Assert.AreEqual(1, (await RunAsync(presentation, """{"format":"pdf","slides":"2","includeHidden":true,"output":{"target":"c"}}""", host)).GetProperty("pageCount").GetInt32());
    }

    [TestMethod]
    public async Task Refs_SelectTheSlides_InTheirOrder()
    {
        using Presentation presentation = FormatDispatchTests.Deck(3);
        string last = PowerSharp.AgentInterface.ElementRef.Of(presentation.Slides[2]).ToString();
        string first = PowerSharp.AgentInterface.ElementRef.Of(presentation.Slides[0]).ToString();
        var host = new ExportHost();
        _ = await RunAsync(presentation, "{\"format\":\"markdown\",\"slides\":[\"" + last + "\",\"" + first + "\"],\"output\":{\"target\":\"a.md\"}}", host);
        string text = Encoding.UTF8.GetString(host.Files["a.md"]);
        Assert.IsGreaterThanOrEqualTo(0, text.IndexOf("text of slide 3", StringComparison.Ordinal), text);
        Assert.IsGreaterThan(text.IndexOf("text of slide 3", StringComparison.Ordinal), text.IndexOf("text of slide 1", StringComparison.Ordinal), text);
        Assert.DoesNotContain("text of slide 2", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-485")]
    public async Task DryRun_ChecksAndCounts_AndWritesNothing()
    {
        using Presentation presentation = FormatDispatchTests.Deck(5);
        var host = new ExportHost();
        JsonElement result = await RunAsync(
            presentation, """{"format":"pdf","dryRun":true,"layout":{"kind":"handout","handout":{"slidesPerPage":2}},"pdf":{"compliance":"pdfa-2b"},"output":{"target":"a.pdf"}}""", host);
        Assert.IsFalse(result.GetProperty("written").GetBoolean(), result.ToString());
        Assert.AreEqual(3, result.GetProperty("pageCount").GetInt32());
        Assert.AreEqual(0, result.GetProperty("bytesWritten").GetInt64());
        Assert.AreEqual("a.pdf", result.GetProperty("output").GetProperty("target").GetString());
        Assert.IsEmpty(host.Opened);
        ExportHost.Error(await RunAsync(presentation, """{"format":"pdf","dryRun":true,"output":{"target":"/a.pdf"}}""", host), "PSA2704", "/output/target");
    }

    [TestMethod]
    public async Task AccessibleFile_WithoutLanguageTitleOrAlternativeTexts_IsRefusedBeforeItIsWritten()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        var host = new ExportHost();
        JsonElement error = (await RunAsync(presentation, """{"format":"pdf","pdf":{"compliance":"pdfua-1"},"output":{"target":"a.pdf"}}""", host)).GetProperty("error");
        Assert.AreEqual("PSA2706", error.GetProperty("code").GetString(), error.ToString());
        Assert.IsGreaterThan(0, error.GetProperty("hint").GetString()!.Length);
        Assert.IsEmpty(host.Opened);
    }

    [TestMethod]
    public async Task Limits_OfTheHost_EndTheExport_AndKeepNothing()
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        var host = new ExportHost();
        ExportHost.Error(
            await ExportHost.RunAsync(presentation, """{"format":"pdf","output":{"target":"a.pdf"}}""", host.Services with { MaxOutputBytes = 100 }, TestContext.CancellationToken), "PSA2709", "");
        ExportHost.Error(
            await ExportHost.RunAsync(presentation, """{"format":"png","output":{"target":"a.zip"}}""", host.Services with { MaxOutputBytes = 100 }, TestContext.CancellationToken), "PSA2709", "");
        ExportHost.Error(
            await ExportHost.RunAsync(presentation, """{"format":"pdf","output":{"target":"a.pdf"}}""", host.Services with { MaxDuration = TimeSpan.FromTicks(1) }, TestContext.CancellationToken), "PSA2709", "");
        Assert.IsEmpty(host.Files);
        Assert.AreEqual(3, host.Disposed);
    }

    [TestMethod]
    public async Task Cancelled_ByTheCaller_Throws()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        var host = new ExportHost();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => ExportHost.RunAsync(presentation, """{"format":"pdf","output":{"target":"a"}}""", host.Services, new CancellationToken(canceled: true)));
        Assert.IsEmpty(host.Files);
    }

    [TestMethod]
    public async Task Progress_RisesToTheEnd()
    {
        using Presentation presentation = FormatDispatchTests.Deck(3);
        var reports = new Reports();
        _ = await ExportHost.RunAsync(presentation, """{"format":"pdf","output":{"target":"a"}}""", new ExportHost().Services with { Progress = reports }, TestContext.CancellationToken);
        Assert.IsGreaterThanOrEqualTo(3, reports.Values.Count);
        CollectionAssert.AreEqual(reports.Values.Order().ToArray(), reports.Values);
        Assert.AreEqual(1, reports.Values[^1]);
    }

    [TestMethod]
    [Requirement("FR-PDF-487")]
    public void Formats_AreAllDescribed()
    {
        JsonElement formats = ExportOperations.Default.DescribeFormats().GetProperty("formats");
        CollectionAssert.AreEqual(
            (string[])["pdf", "xps", "svg", "emf", "png", "jpeg", "tiff", "gif", "html", "html5", "markdown", "xaml", "frames"],
            formats.EnumerateArray().Select(static item => item.GetProperty("format").GetString()).ToArray());
        foreach (JsonElement format in formats.EnumerateArray())
        {
            Assert.IsTrue(format.GetProperty("available").GetBoolean());
            Assert.StartsWith(".", format.GetProperty("extension").GetString()!);
            Assert.StartsWith("PowerSharp", format.GetProperty("package").GetString()!);
            Assert.IsGreaterThan(0, format.GetProperty("layouts").GetArrayLength());
        }

    }

    [TestMethod]
    [Requirement("FR-PDF-487")]
    public async Task Compliance_ListsWhatIsWritten_AndNothingElse()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        string?[] listed = [.. ExportOperations.Default.DescribeFormats().GetProperty("formats")[0].GetProperty("compliance").EnumerateArray().Select(static item => item.GetString())];
        foreach (string token in new[]
        {
            "pdf-1.4", "pdf-1.5", "pdf-1.6", "pdf-1.7", "pdf-2.0", "pdfa-1a", "pdfa-1b", "pdfa-2a", "pdfa-2b", "pdfa-2u", "pdfa-3a", "pdfa-3b", "pdfa-3u", "pdfa-4", "pdfa-4f", "pdfa-4e", "pdfua-1", "pdfua-2",
            "wtpdf-accessibility", "wtpdf-reuse", "pdfa-1b+pdfua-2",
        })
        {
            JsonElement result = await RunAsync(presentation, "{\"format\":\"pdf\",\"dryRun\":true,\"pdf\":{\"compliance\":\"" + token + "\"}}", new ExportHost());
            bool conflicts = result.TryGetProperty("error", out JsonElement error) && error.GetProperty("code").ValueEquals("PSA2703");
            Assert.AreEqual(listed.Contains(token), !conflicts, token + ": " + result);
        }
    }

    // The options go to the pages of every format that draws charts; Markdown writes a chart as a table.
    [TestMethod]
    [Requirement("FR-CHR-205")]
    [Requirement("FR-CHR-207")]
    [DataRow("pdf", "a.pdf")]
    [DataRow("xps", "a.xps")]
    [DataRow("tiff", "a.tiff")]
    [DataRow("gif", "a.gif")]
    [DataRow("html", "a.html")]
    [DataRow("html5", "a.html")]
    [DataRow("svg", "a.svg")]
    [DataRow("emf", "a.emf")]
    [DataRow("png", "a.png")]
    [DataRow("jpeg", "a.jpg")]
    [DataRow("xaml", "a.zip")]
    [DataRow("frames", "a.zip")]
    public async Task Charts_AreDrawnAsTheRequestSays(string format, string target)
    {
        using Presentation presentation = ChartDeck();
        byte[] usual = await FileAsync(string.Empty);

        CollectionAssert.AreEqual(usual, await FileAsync("\"charts\":{\"colorVisionSafe\":false},"));
        CollectionAssert.AreNotEqual(usual, await FileAsync("\"charts\":{\"colorVisionSafe\":true},"));

        async Task<byte[]> FileAsync(string charts)
        {
            var host = new ExportHost();
            JsonElement result = await RunAsync(presentation, "{\"format\":\"" + format + "\"," + charts + "\"output\":{\"target\":\"" + target + "\"}}", host);
            Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
            return host.Files.Single().Value;
        }
    }

    [TestMethod]
    [Requirement("FR-CHR-196")]
    public async Task Charts_DataTable_IsInTheTagsOfAPdf_UnlessItIsOff()
    {
        using Presentation presentation = ChartDeck();

        Assert.IsGreaterThan(0, await TablesAsync("auto"));
        Assert.IsGreaterThan(0, await TablesAsync("always"));
        Assert.AreEqual(0, await TablesAsync("off"));

        async Task<int> TablesAsync(string mode)
        {
            var host = new ExportHost();
            JsonElement result = await RunAsync(
                presentation,
                "{\"format\":\"pdf\",\"charts\":{\"dataTable\":\"" + mode + "\"},\"pdf\":{\"compliance\":\"pdfa-1a\",\"metadata\":{\"language\":\"en-US\"}},\"output\":{\"target\":\"a.pdf\"}}",
                host);
            Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());

            // A file of PDF 1.4 has no object streams, so its structure elements are plain text.
            return Encoding.Latin1.GetString(host.Files.Single().Value).Split("/S/Table").Length - 1;
        }
    }

    private static Presentation ChartDeck()
    {
        Presentation presentation = FormatDispatchTests.Deck(1);
        var bounds = new Rect2D(Length.FromPoints(100), Length.FromPoints(100), Length.FromPoints(400), Length.FromPoints(250));
        ChartFrame frame = presentation.Slides[0].Shapes.Shapes.AddChart(
            ChartType.ClusteredColumn, bounds, new NewChartData(["a", "b"], [new NewChartSeries("North", [1, 2]), new NewChartSeries("South", [3, 4])]));
        frame.AltText = "Sales of two regions";
        return presentation;
    }

    private Task<JsonElement> RunAsync(Presentation presentation, string request, ExportHost host)
    {
        return ExportHost.RunAsync(presentation, request, host.Services, TestContext.CancellationToken);
    }

    private sealed class Reports : IProgress<ProgressInfo>
    {
        internal List<double> Values { get; } = [];

        public void Report(ProgressInfo value)
        {
            Values.Add(value.Fraction);
        }
    }
}
