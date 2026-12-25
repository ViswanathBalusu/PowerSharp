// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Export;

/// <summary>The members of a request that have the name of their format do what they say (spec 28 section 12, spec 29 section 12, spec 27 section 12.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExportFormatOptionsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("FR-XPS-111")]
    [Requirement("FR-XPS-113")]
    [DataRow("", "a.xps", "application/vnd.ms-xpsdocument")]
    [DataRow("", "a.oxps", "application/oxps")]
    [DataRow(""", "xps":{"variant":"oxps"}""", "a.oxps", "application/oxps")]
    public async Task Xps_HasTheVariantOfTheRequestOrOfTheExtension(string options, string target, string mediaType)
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        var host = new ExportHost();
        JsonElement result = await RunAsync(presentation, "{\"format\":\"xps\"" + options + ",\"output\":{\"target\":\"" + target + "\"}}", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
        Assert.AreEqual(mediaType, result.GetProperty("output").GetProperty("mediaType").GetString());
        Assert.AreEqual(mediaType, host.Opened.Single());
        using var package = new ZipArchive(new MemoryStream(host.Files[target]));
        using var reader = new StreamReader(package.Entries.Single(static entry => entry.FullName.EndsWith(".fdseq", StringComparison.OrdinalIgnoreCase)).Open());
        Assert.AreEqual(mediaType == "application/oxps", (await reader.ReadToEndAsync(TestContext.CancellationToken)).Contains("schemas.openxps.org", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-XPS-113")]
    public async Task Xps_InAZipFile_HasTheNameOfItsVariant()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        var host = new ExportHost();
        _ = await RunAsync(presentation, """{"format":"xps","xps":{"variant":"oxps"},"output":{"target":"a.zip"}}""", host);
        Assert.AreEqual("presentation.oxps", Entries(host, "a.zip").Single().Key);
    }

    [TestMethod]
    [Requirement("FR-SVG-154")]
    public async Task Svg_InAZipFile_HasTheNamesOfTheRequest_AndOnePictureOrFontForAll()
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        var host = new ExportHost();
        JsonElement result = await RunAsync(presentation, """{"format":"svg","svg":{"text":"text","fonts":"link","fileNamePattern":"p{0}.svg"},"output":{"target":"a.zip"}}""", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
        Dictionary<string, string> files = Entries(host, "a.zip");
        Assert.IsTrue(files.ContainsKey("p1.svg") && files.ContainsKey("p2.svg"), string.Join(", ", files.Keys));
        Assert.AreEqual(2, result.GetProperty("pageCount").GetInt32());
        ExportHost.Error(await RunAsync(presentation, """{"format":"svg","slides":"1","svg":{"fonts":"link"},"output":{"target":"a.svg"}}""", host), "PSA2903", "/output/target");
    }

    [TestMethod]
    [Requirement("FR-SVG-151")]
    [DataRow("svg")]
    [DataRow("emf")]
    public async Task Shapes_AreFilesOfTheirOwn(string format)
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        string[] refs = [.. presentation.Slides.Select(static slide => ElementRef.Of(slide.Shapes.Shapes[0]).ToString())];
        string[] names = [.. presentation.Slides.Select(slide => FormattableString.Invariant($"shape-{slide.Id}-{slide.Shapes.Shapes[0].Id}.{format}"))];
        var host = new ExportHost();
        JsonElement result = await RunAsync(
            presentation, "{\"format\":\"" + format + "\",\"" + format + "\":{\"shapes\":[\"" + string.Join("\",\"", refs) + "\"]},\"output\":{\"target\":\"a.zip\"}}", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
        Assert.AreEqual(2, result.GetProperty("pageCount").GetInt32());
        CollectionAssert.AreEquivalent(names, Entries(host, "a.zip").Keys);

        // One shape is one file, and does not need a ZIP file, whatever the number of slides.
        result = await RunAsync(presentation, "{\"format\":\"" + format + "\",\"" + format + "\":{\"shapes\":[\"" + refs[0] + "\"]},\"output\":{\"target\":\"a." + format + "\"}}", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
        Assert.IsGreaterThan(0, host.Files["a." + format].Length);
    }

    [TestMethod]
    [Requirement("FR-SVG-152")]
    public async Task ShapeAttributes_AreOnTheShape()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        string shape = ElementRef.Of(presentation.Slides[0].Shapes.Shapes[0]).ToString();
        var host = new ExportHost();
        JsonElement result = await RunAsync(
            presentation,
            "{\"format\":\"svg\",\"svg\":{\"shapeAttributes\":[{\"ref\":\"" + shape + "\",\"id\":\"hero\",\"classes\":[\"big\",\"blue\"],\"data\":{\"kind\":\"a<b\"},\"ariaLabel\":\"The text\"}]},\"output\":{\"target\":\"a.svg\"}}",
            host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
        string svg = Encoding.UTF8.GetString(host.Files["a.svg"]);
        foreach (string expected in new[] { "id=\"hero\"", "class=\"big blue\"", "data-kind=\"a&lt;b\"", "aria-label=\"The text\"" })
        {
            Assert.Contains(expected, svg);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-482")]
    public async Task ImagesOfPng_HaveTheSizeOfTheRequest()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        var host = new ExportHost();
        JsonElement result = await RunAsync(presentation, """{"format":"png","png":{"width":320},"output":{"target":"a.png"}}""", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());

        // The width is the first member of the header chunk.
        byte[] png = host.Files["a.png"];
        Assert.AreEqual(320, (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]);
        result = await RunAsync(presentation, """{"format":"tiff","tiff":{"compression":"lzw","raster":{"dpi":48}},"output":{"target":"a.tiff"}}""", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
        result = await RunAsync(presentation, """{"format":"jpeg","jpeg":{"jpegQuality":20,"format":"jpeg"},"output":{"target":"a.jpg"}}""", host);
        Assert.IsFalse(result.TryGetProperty("error", out _), result.ToString());
    }

    [TestMethod]
    [Requirement("FR-PDF-493")]
    [DataRow("""{"format":"pdf","xps":{},"output":{"target":"a"}}""", "PSA3805", "/xps")]
    [DataRow("""{"format":"xps","xps":{"variant":"xps"},"output":{"target":"a.oxps"}}""", "PSA2801", "/xps/variant")]
    [DataRow("""{"format":"xps","xps":{"images":{"jpegQuality":0}},"output":{"target":"a.xps"}}""", "PSA3806", "/xps/images/jpegQuality")]
    [DataRow("""{"format":"svg","svg":{"shapes":["slide:1/shape:1"]},"output":{"target":"a.zip"}}""", "PSA2901", "/svg/shapes/0")]
    [DataRow("""{"format":"svg","svg":{"onclick":"x()"},"output":{"target":"a.zip"}}""", "PSA2904", "/svg/onclick")]
    [DataRow("""{"format":"emf","emf":{"shapes":["nonsense"]},"output":{"target":"a.zip"}}""", "PSA2901", "/emf/shapes/0")]
    [DataRow("""{"format":"png","png":{"width":0},"output":{"target":"a.zip"}}""", "PSA2501", "/png/width")]
    [DataRow("""{"format":"png","png":{"format":"jpeg"},"output":{"target":"a.zip"}}""", "PSA3805", "/png/format")]
    [DataRow("""{"format":"png","png":{"tiffCompression":"lzw"},"output":{"target":"a.zip"}}""", "PSA2503", "/png/tiffCompression")]
    [DataRow("""{"format":"png","png":{"background":"color"},"output":{"target":"a.zip"}}""", "PSA2504", "/png/backgroundColor")]
    [DataRow("""{"format":"jpeg","jpeg":{"jpegQuality":101},"output":{"target":"a.zip"}}""", "PSA3806", "/jpeg/jpegQuality")]
    [DataRow("""{"format":"tiff","tiff":{"raster":{"dpi":-1}},"output":{"target":"a.tiff"}}""", "PSA2501", "/tiff/raster/dpi")]
    [DataRow("""{"format":"tiff","tiff":{"render":{"includeHiddenSlides":true}},"output":{"target":"a.tiff"}}""", "PSA3805", "/tiff/render/includeHiddenSlides")]
    [DataRow("""{"format":"html","html":{"title":"x"},"output":{"target":"a.html"}}""", "PSA3805", "/html")]
    public async Task WrongOptions_AreRefusedWithTheirPlace_AndWriteNothing(string request, string code, string place)
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        var host = new ExportHost();
        ExportHost.Error(await RunAsync(presentation, request, host), code, place);
        Assert.IsEmpty(host.Files);
        Assert.IsEmpty(host.Opened);
    }

    private Task<JsonElement> RunAsync(Presentation presentation, string request, ExportHost host)
    {
        return ExportHost.RunAsync(presentation, request, host.Services, TestContext.CancellationToken);
    }

    private static Dictionary<string, string> Entries(ExportHost host, string target)
    {
        using var zip = new ZipArchive(new MemoryStream(host.Files[target]));
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.Latin1);
            files.Add(entry.FullName, reader.ReadToEnd());
        }

        return files;
    }
}
