// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.Formats;
using PowerSharp.Graphics.Backends;
using PowerSharp.Import.Pdf.Operations;
using PowerSharp.Import.Pdf.Tests.Conversion;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Tests.Security;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Operations;

/// <summary>Tests of <c>importPdfPages</c> (T31.28.01, FR-IMP-471, FR-IMP-476, FR-IMP-477, TR-IMP-018).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-470")]
[Requirement("FR-IMP-471")]
[Requirement("TR-IMP-018")]
public sealed class ImportPdfPagesOperationTests
{
    private const string Red = "1 0 0 rg 10 10 20 20 re f";
    private const string Two = "0 g 10 10 20 20 re f 1 0 0 rg 50 10 20 20 re f";

    private static readonly byte[] s_file = PdfPagesFile.Create(Red, Two, string.Empty);

    // The state is that of the saved file: a dry run fills caches of the model.
    private static OperationTestKit Kit { get; } = OperationTestKit.For(PdfImportOperationModule.Instance).WithSnapshot(Save);

    private static OperationTestKit DrawingKit { get; } = OperationTestKit.For(PdfImportOperationModule.Create(ListRun.CreateRasterizer)).WithSnapshot(Save);

    private static Presentation Deck()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11) });
        _ = presentation.Slides.Add(presentation.Layouts[0]);
        return presentation;
    }

    private static string Save(Presentation presentation)
    {
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        using var package = new ZipArchive(file, ZipArchiveMode.Read);
        return string.Join('\n', package.Entries.OrderBy(static entry => entry.FullName, StringComparer.Ordinal).Select(static entry =>
        {
            using Stream content = entry.Open();
            return entry.FullName + " " + Convert.ToHexString(SHA256.HashData(content));
        }));
    }

    private static ImportSourceJson Source(byte[] file)
    {
        return new ImportSourceJson { DataUri = "data:application/pdf;base64," + Convert.ToBase64String(file) };
    }

    // The slides without the identities that every presentation draws for itself.
    private static string Text(Presentation presentation)
    {
        return presentation.SlideSize + ": " + string.Join(" || ", presentation.Slides.Select(static slide =>
            slide.Layout!.Name + (ProvenanceTags.TryRead(slide.CustomData, out ImportProvenance? provenance) ? " page " + provenance.Page : string.Empty) + ": "
            + string.Join(" + ", slide.Shapes.Shapes.Select(static shape => shape.GetType().Name + " " + shape.GetSlideBounds(BoundsKind.Frame) + " " + (shape as AutoShape)?.TextBody?.GetPlainText()))));
    }

    private static byte[] Encrypted(string encryption)
    {
        return Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj << /Pages 2 0 R >> endobj 2 0 obj << /Kids [3 0 R] /MediaBox [0 0 200 100] >> endobj 3 0 obj << /Type /Page >> endobj "
            + $"trailer << /Root 1 0 R /Encrypt {encryption} /ID [<{EncryptionVector.FileId}>] >>");
    }

    [TestMethod]
    public void Slides_AreThoseOfTheTypedApi()
    {
        using Presentation typed = Deck();
        _ = PdfImporter.ImportPages(typed, s_file, new PdfImportOptions { RecordProvenance = true });
        using Presentation deck = Deck();
        OperationOutcome outcome = Kit.Apply(deck, new ImportPdfPagesOperation { Source = Source(s_file) }).Applied();
        Assert.AreEqual(Text(typed), Text(deck));
        Assert.AreEqual(string.Join(' ', deck.Slides.Skip(1).Select(static slide => ElementRef.Of(slide))), string.Join(' ', outcome.Result.Operations[0].Created));
        JsonElement report = outcome.Result.Operations[0].Data!.Value;
        Assert.AreEqual("pdf", report.GetProperty("source").GetString());
        Assert.AreEqual("page:1 page:2 page:3", string.Join(' ', report.GetProperty("units").EnumerateArray().Select(static unit => unit.GetProperty("unit").GetString())));
    }

    [TestMethod]
    public void EveryMember_HasItsOption()
    {
        using Presentation typed = Deck();
        SlideLayout layout = typed.Layouts[1];
        _ = PdfImporter.ImportPages(typed, s_file, new PdfImportOptions
        {
            Pages = PageSelection.Parse("2,1"),
            InsertAt = 0,
            Layout = layout,
            Fit = PageFit.Stretch,
            ResizeSlides = true,
            TextGrouping = TextGrouping.Lines,
            TextMode = PdfTextMode.Outlines,
            DetectTables = true,
            SemanticPlaceholders = true,
            Mode = PdfImportMode.Auto,
        });
        using Presentation deck = Deck();
        string reference = ElementRef.Of(deck.Layouts[1]).ToString();
        _ = Kit.ApplyJson(deck, $$"""
            { "ops": [ { "op": "importPdfPages", "source": { "dataUri": "{{Source(s_file).DataUri}}" }, "pages": "2,1", "mode": "auto", "position": 0, "layout": "{{reference}}", "fit": "stretch",
              "resizeSlides": true, "textGrouping": "lines", "textMode": "outlines", "detectTables": true, "semanticPlaceholders": true, "recordProvenance": false } ] }
            """).Applied();
        Assert.AreEqual(Text(typed), Text(deck));
        Assert.DoesNotContain(" page ", Text(deck));
    }

    [TestMethod]
    [DataRow(null, 3)]
    [DataRow("all", 3)]
    [DataRow("2-", 2)]
    [DataRow("1,1", 2)]
    public void Pages_AreSelected(string? pages, int count)
    {
        using Presentation deck = Deck();
        OperationOutcome outcome = Kit.Apply(deck, new ImportPdfPagesOperation { Source = Source(s_file), Pages = pages }).Applied();
        Assert.HasCount(count, outcome.Result.Operations[0].Created);
    }

    [TestMethod]
    public void PictureModes_NeedARasterizer()
    {
        using Presentation deck = Deck();
        foreach (PdfImportMode mode in new[] { PdfImportMode.Picture, PdfImportMode.PictureWithText })
        {
            _ = Kit.Apply(deck, new ImportPdfPagesOperation { Source = Source(s_file), Mode = mode }).Rejected().ModelUnchanged().Error("PSA3113").At("/ops/0/mode");
        }

        _ = DrawingKit.Apply(deck, new ImportPdfPagesOperation { Source = Source(s_file), Mode = PdfImportMode.Picture, Pages = "1" }).Applied();
        Assert.IsInstanceOfType<PictureFrame>(deck.Slides[^1].Shapes.Shapes.Single());
        _ = Kit.Apply(deck, new ImportPdfPagesOperation { Source = Source(s_file), Mode = PdfImportMode.Auto }).Applied();
    }

    [TestMethod]
    [Requirement("FR-IMP-476")]
    public void WrongValues_AreRefused()
    {
        using Presentation deck = Deck();
        byte[] many = PdfPagesFile.Create([.. Enumerable.Repeat(string.Empty, ImportPdfPagesOperations.MaxPages + 1)]);
        ImportSourceJson source = Source(s_file);
        (ImportPdfPagesOperation Operation, string Code, string Place)[] wrong =
        [
            (new() { Source = new ImportSourceJson { Path = "report.pdf" } }, "PSA3101", "source/path"),
            (new() { Source = new ImportSourceJson { Blob = "0123456789abcdef" } }, "PSA3101", "source/blob"),
            (new() { Source = new ImportSourceJson() }, "PSA3806", "source"),
            (new() { Source = Source("<p>no PDF</p>"u8.ToArray()) }, "PSA3102", "source"),
            (new() { Source = Source(Encrypted(EncryptionVector.R2.Dictionary)) }, "PSA3103", "source"),
            (new() { Source = Source(Encrypted(EmptyPasswordFile.Create("owner").Encryption)) }, "PSA3105", "mode"),
            (new() { Source = source, Pages = "one" }, "PSA3104", "pages"),
            (new() { Source = source, Pages = "3-1" }, "PSA3104", "pages"),
            (new() { Source = source, Pages = string.Empty }, "PSA3104", "pages"),
            (new() { Source = source, Pages = "4" }, "PSA3104", "pages"),
            (new() { Source = Source(many) }, "PSA3110", "pages"),
            (new() { Source = source, Position = 2 }, "PSA3806", "position"),
            (new() { Source = source, Position = -1 }, "PSA3806", "position"),
            (new() { Source = source, Layout = LayoutSelectorJson.FromRef("layout:4000000000") }, "PSA3803", "layout"),
        ];
        foreach ((ImportPdfPagesOperation operation, string code, string place) in wrong)
        {
            _ = Kit.Apply(deck, operation).Rejected().ModelUnchanged().Error(code).At("/ops/0/" + place);
        }

        // The limit is that of the pages that are selected, not of the file.
        _ = Kit.Apply(deck, new ImportPdfPagesOperation { Source = Source(many), Pages = "1-2" }).Applied();
    }

    [TestMethod]
    [Requirement("FR-IMP-476")]
    [DataRow(""" "mode": "raster" """)]
    [DataRow(""" "mode": 1 """)]
    [DataRow(""" "fit": "crop" """)]
    [DataRow(""" "textGrouping": "words" """)]
    [DataRow(""" "password": "secret" """)]
    [DataRow(""" "unknown": 1 """)]
    public void WrongJson_IsRefused(string member)
    {
        using Presentation deck = Deck();
        _ = Kit.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"importPdfPages\", \"source\": { \"dataUri\": \"" + Source(s_file).DataUri + "\" }, " + member + " } ] }").Rejected().ModelUnchanged();
    }

    [TestMethod]
    [Requirement("FR-IMP-477")]
    public void DryRuns_AndRollbacks()
    {
        using Presentation deck = Deck();
        var good = new ImportPdfPagesOperation { Source = Source(s_file) };
        _ = Kit.DryRunEqualsRealRun(Deck, good);
        _ = Kit.RollsBack(deck, good, new ImportPdfPagesOperation { Source = Source(s_file), Pages = "9" });
    }

    [TestMethod]
    public void TheExamplesOfTheDocumentation_Work()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "PowerSharp.slnx")))
        {
            root = root.Parent;
        }

        string[] parts = File.ReadAllText(Path.Combine(root!.FullName, "docs", "agents", "operations", "pdf-import.md")).Split("```json\n");
        Assert.HasCount(3, parts);
        foreach (string part in parts.Skip(1))
        {
            using Presentation deck = Deck();
            string operation = part[..part.IndexOf("```", StringComparison.Ordinal)].Replace("\"path\": \"report.pdf\"", "\"dataUri\": \"" + Source(s_file).DataUri + "\"", StringComparison.Ordinal);
            _ = Kit.ApplyJson(deck, "{ \"ops\": [ " + operation + " ] }").Applied();
        }
    }

    [TestMethod]
    public void TheModule_CanStandBesideTheCoreOperations()
    {
        OperationRegistry registry = new OperationRegistryBuilder().AddCore().Add(PdfImportOperationModule.Instance).Build();
        Assert.IsTrue(registry.TryGetDescriptor("importPdfPages", out _));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => PdfImportOperationModule.Create<IRasterIslandRenderer>(null!));
    }
}
