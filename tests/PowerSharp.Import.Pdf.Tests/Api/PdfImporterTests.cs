// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Graphics.Backends;
using PowerSharp.Import.Pdf.Tests.Conversion;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Tests.Security;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Api;

/// <summary>Tests of the entry points of <see cref="PdfImporter"/> (T31.19.04): every overload, failures that change nothing, and the information of the document.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-009")]
[Requirement("FR-IMP-280")]
public sealed class PdfImporterTests
{
    private const string Red = "1 0 0 rg 10 10 20 20 re f";
    private const string Two = "0 g 10 10 20 20 re f 1 0 0 rg 50 10 20 20 re f";
    private const string Info = "<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><r:Description xmlns:d='http://purl.org/dc/elements/1.1/' xmlns:p='http://ns.adobe.com/pdf/1.3/'"
        + " xmlns:x='http://ns.adobe.com/xap/1.0/' d:title='T' d:creator='A' d:description='S' p:Keywords='k1, k2' x:CreateDate='2020-01-02T03:04:05+01:00' x:ModifyDate='2021-01-02T03:04:05Z'/></r:RDF>";

    private static byte[] WithInfo(params string[] contents)
    {
        return PdfPagesFile.Create("/Metadata 3 0 R", [.. contents.Select(static content => (content, string.Empty))], ("<< /Type /Metadata >>", Encoding.UTF8.GetBytes(Info)));
    }

    private static string Counts(PdfImportResult result)
    {
        return string.Join(' ', result.Slides.Select(static slide => slide.Shapes.Shapes.Count));
    }

    [TestMethod]
    public async Task EveryOverload_ImportsTheSame()
    {
        byte[] file = PdfPagesFile.Create(Red, Two, string.Empty);
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".pdf");
        await File.WriteAllBytesAsync(path, file).ConfigureAwait(false);
        try
        {
            Func<Presentation, ValueTask<PdfImportResult>>[] imports =
            [
                target => new(PdfImporter.ImportPages(target, new MemoryStream(file))),
                target => new(PdfImporter.ImportPages(target, new ForwardStream(file))),
                target => new(PdfImporter.ImportPages(target, path)),
                target => new(PdfImporter.ImportPages(target, file.AsMemory())),
                target => PdfImporter.ImportPagesAsync(target, new MemoryStream(file)),
                target => PdfImporter.ImportPagesAsync(target, new ForwardStream(file)),
            ];
            foreach (Func<Presentation, ValueTask<PdfImportResult>> import in imports)
            {
                using var presentation = Presentation.Create();
                PdfImportResult result = await import(presentation).ConfigureAwait(false);
                Assert.AreEqual("1 2 0", Counts(result));
                CollectionAssert.AreEqual(presentation.Slides.ToArray(), result.Slides.ToArray());
                Assert.AreEqual((Length.FromPoints(200), Length.FromPoints(100)), (presentation.SlideSize.Width, presentation.SlideSize.Height));
                Assert.AreEqual("page:1 page:2 page:3", string.Join(' ', result.Report.Units.Select(static unit => unit.Unit)));
                Assert.AreEqual("1 2 0", string.Join(' ', result.Report.Units.Select(static unit => unit.Shapes)));
                Assert.AreEqual(ImportSourceKind.Pdf, result.Report.Source);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-270")]
    [Requirement("FR-IMP-271")]
    [Requirement("FR-IMP-272")]
    public void TheOptions_ChooseThePagesTheirPlaceAndTheSize()
    {
        using var presentation = Presentation.Create();
        SlideSize size = presentation.SlideSize;
        Slide existing = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        byte[] file = WithInfo(Red, Two, string.Empty);
        PdfImportResult result = PdfImporter.ImportPages(presentation, file, new PdfImportOptions { Pages = PageSelection.Parse("3,2,2,1"), InsertAt = 0 });
        Assert.AreEqual("0 2 2 1", Counts(result));
        Assert.AreEqual("page:3 page:2 page:2 page:1", string.Join(' ', result.Report.Units.Select(static unit => unit.Unit)));
        Assert.AreSame(existing, presentation.Slides[4]);
        Assert.AreEqual(size, presentation.SlideSize);
        Assert.IsNull(presentation.Properties.Core.Title, "A presentation with slides keeps its information.");

        _ = PdfImporter.ImportPages(presentation, file, new PdfImportOptions { ResizeSlides = true });
        Assert.AreEqual(Length.FromPoints(200), presentation.SlideSize.Width);
    }

    [TestMethod]
    [Requirement("FR-IMP-003")]
    public void ACancelledImport_ChangesNothing()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        using var cancellation = new CancellationTokenSource();
        int drawn = 0;
        var options = new PdfImportOptions
        {
            Mode = PdfImportMode.Picture,
            Rasterizer = blobs => new Rasterizer(ListRun.CreateRasterizer(blobs), () =>
            {
                if (++drawn == 2)
                {
                    cancellation.Cancel();
                }
            }),
        };
        _ = Assert.Throws<OperationCanceledException>(
            () => PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Red, Red, Red, Red), options, cancellation.Token));
        Assert.HasCount(1, presentation.Slides);
        Assert.AreEqual(2, drawn);
    }

    [TestMethod]
    [Requirement("FR-IMP-003")]
    public void Progress_CountsPagesAndEndsAtOne()
    {
        using var presentation = Presentation.Create();
        var progress = new Recorder();
        _ = PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Red, Red, Red), new PdfImportOptions { Progress = progress });
        ProgressInfo last = progress.Seen[^1];
        Assert.AreEqual((ProgressPhase.Importing, 1.0, 3L, (long?)3, ProgressUnit.Pages), (last.Phase, last.Fraction, last.Completed, last.Total, last.Unit));
    }

    [TestMethod]
    [Requirement("FR-IMP-003")]
    public async Task ACancelledToken_StopsTheAsynchronousImport()
    {
        using var presentation = Presentation.Create();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await PdfImporter.ImportPagesAsync(presentation, new MemoryStream(PdfPagesFile.Create(Red)), null, new CancellationToken(true)).ConfigureAwait(false)).ConfigureAwait(false);
        Assert.IsEmpty(presentation.Slides);
    }

    [TestMethod]
    [Requirement("FR-IMP-085")]
    [Requirement("FR-IMP-271")]
    public void WhatIsRefused_IsRefusedBeforeThePresentationChanges()
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;
        byte[] file = PdfPagesFile.Create(Red);
        _ = Assert.ThrowsExactly<ArgumentException>(() => PdfImporter.ImportPages(presentation, file, new PdfImportOptions { Pages = PageSelection.Parse("2") }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfImporter.ImportPages(presentation, file, new PdfImportOptions { InsertAt = 1 }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfImporter.ImportPages(presentation, file, new PdfImportOptions { MaxShapesPerSlide = 0 }));
        _ = Assert.ThrowsExactly<UnsupportedFormatException>(() => PdfImporter.ImportPages(presentation, new byte[50]));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => PdfImporter.ImportPages(presentation, file, new PdfImportOptions { Limits = PdfImportLimits.Default with { MaxFileBytes = 100 } }));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => PdfImporter.ImportPages(presentation, new ForwardStream(file), new PdfImportOptions { Limits = PdfImportLimits.Default with { MaxFileBytes = 100 } }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PdfImporter.ImportPages(null!, file));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PdfImporter.ImportPages(presentation, (Stream)null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => PdfImporter.ImportPages(presentation, string.Empty));

        using var wrong = SecretValue.FromChars("wrong");
        byte[] encrypted = Encrypted(EncryptionVector.R2.Dictionary, EncryptionVector.R2.Cipher);
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => PdfImporter.ImportPages(presentation, encrypted));
        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => PdfImporter.ImportPages(presentation, encrypted, new PdfImportOptions { Password = wrong }));
        PowerSharpException denied = Assert.ThrowsExactly<PowerSharpException>(() => PdfImporter.ImportPages(presentation, Encrypted()));
        Assert.AreEqual("PS3118", denied.Code.Value);
        Assert.AreEqual(version, presentation.Version);
    }

    // Only the information is encrypted: the page has no content.
    private static byte[] Encrypted()
    {
        (string encryption, string cipher) = EmptyPasswordFile.Create("owner");
        return Encrypted(encryption, cipher);
    }

    private static byte[] Encrypted(string encryption, string cipher)
    {
        return Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj << /Pages 2 0 R >> endobj 2 0 obj << /Kids [3 0 R] /MediaBox [0 0 200 100] >> endobj 3 0 obj << /Type /Page >> endobj "
            + $"7 2 obj << /Title <{cipher}> >> endobj trailer << /Root 1 0 R /Info 7 2 R /Encrypt {encryption} /ID [<{EncryptionVector.FileId}>] >>");
    }

    [TestMethod]
    [Requirement("FR-IMP-087")]
    [Requirement("FR-IMP-088")]
    public void ThePassword_OpensTheFile()
    {
        using var presentation = Presentation.Create();
        using var password = SecretValue.FromChars("owner");
        PdfImportResult result = PdfImporter.ImportPages(presentation, Encrypted(), new PdfImportOptions { Password = password });
        Assert.IsEmpty(result.Report.OverriddenPermissions);
        Assert.AreEqual(EncryptionVector.Text, presentation.Properties.Core.Title);

        const int CopyBit = 1 << 4;
        bool mayCopy = (EncryptionVector.Permissions & CopyBit) != 0;
        result = PdfImporter.ImportPages(presentation, Encrypted(), new PdfImportOptions { Permissions = PdfPermissionPolicy.Ignore });
        Assert.AreEqual(mayCopy ? string.Empty : "copy", string.Join(' ', result.Report.OverriddenPermissions));
    }

    [TestMethod]
    [Requirement("FR-IMP-107")]
    [Requirement("SR-IMP-022")]
    public void CreatePresentation_HasTheSizeAndTheInformationOfTheFile()
    {
        using Presentation created = PdfImporter.CreatePresentation(new MemoryStream(WithInfo(Red, Two)), new PdfImportOptions { ResizeSlides = false });
        using var file = new MemoryStream();
        created.Save(file, DocumentFormat.Pptx);
        file.Position = 0;
        using var loaded = Presentation.Load(file);
        Assert.HasCount(2, loaded.Slides);
        Assert.AreEqual(Length.FromPoints(200), loaded.SlideSize.Width);
        CoreProperties core = loaded.Properties.Core;
        Assert.AreEqual(("T", "A", "S", "k1, k2"), (core.Title, core.Creator, core.Subject, core.Keywords));
        Assert.AreEqual(new DateTimeOffset(2020, 1, 2, 2, 4, 5, TimeSpan.Zero), core.Created);
        Assert.AreEqual(new DateTimeOffset(2021, 1, 2, 3, 4, 5, TimeSpan.Zero), core.Modified);

        using Presentation without = PdfImporter.CreatePresentation(new MemoryStream(WithInfo(Red)), new PdfImportOptions { ImportDocumentInfo = false });
        Assert.IsNull(without.Properties.Core.Title);
    }

    [TestMethod]
    [Requirement("FR-IMP-005")]
    public void TheSameFile_MakesTheSamePresentation()
    {
        byte[] first = Save();
        CollectionAssert.AreEqual(first, Save());

        static byte[] Save()
        {
            using Presentation created = PdfImporter.CreatePresentation(new MemoryStream(PdfPagesFile.Create(Red, Two)), new PdfImportOptions { Rasterizer = ListRun.CreateRasterizer, RecordProvenance = true });
            using var file = new MemoryStream();
            created.Save(file, DocumentFormat.Pptx);
            return file.ToArray();
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-007")]
    public void Provenance_IsRecordedOnRequestOnly()
    {
        byte[] file = PdfPagesFile.Create(Red, Two);
        using var presentation = Presentation.Create();
        Slide plain = PdfImporter.ImportPages(presentation, file).Slides[1];
        Slide recorded = PdfImporter.ImportPages(presentation, file, new PdfImportOptions { RecordProvenance = true }).Slides[1];
        Assert.IsFalse(ProvenanceTags.HasAny(plain.CustomData));
        foreach (CustomData data in recorded.Shapes.Shapes.Select(static shape => shape.CustomData).Prepend(recorded.CustomData))
        {
            Assert.IsTrue(ProvenanceTags.TryRead(data, out ImportProvenance? provenance));
            Assert.AreEqual((ImportSourceKind.Pdf, 2), (provenance.Kind, provenance.Page));
            Assert.AreEqual(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(file)), provenance.SourceSha256);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-002")]
    public void AnImport_IsOneStepOfUndo()
    {
        using var presentation = Presentation.Create(new CreateOptions { EnableHistory = true });
        _ = PdfImporter.ImportPages(presentation, PdfPagesFile.Create(Red, Two));
        _ = presentation.History!.Undo();
        Assert.IsEmpty(presentation.Slides);
    }

    [TestMethod]
    [Requirement("FR-IMP-004")]
    [Requirement("FR-IMP-006")]
    public void Diagnostics_AreCountedForEachPage()
    {
        var sink = new CollectingDiagnosticsSink();
        using var presentation = Presentation.Create();
        byte[] file = PdfPagesFile.Create(
            string.Empty,
            [(Red, "/Annots [<< /Subtype /Link /Rect [0 0 9 9] /Dest [12 0 R /Fit] >>]"), (Red, "/Annots [<< /Subtype /Link /Rect [0 0 9 9] /A << /S /Launch >> >>]")]);
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, file, new PdfImportOptions { Pages = PageSelection.Parse("1,1"), Diagnostics = DiagnosticsOptions.Default with { Sink = sink } });
        Assert.AreEqual(2, result.Report.DiagnosticCounts["PS3115"]);
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS3115"));
        Assert.AreEqual(ImportReport.FromJson(result.Report.ToJson()).ToJson(), result.Report.ToJson());
        Assert.AreEqual(1, PdfImporter.ImportPages(presentation, file, new PdfImportOptions { Pages = PageSelection.Parse("2") }).Report.DiagnosticCounts["PS3121"]);
    }

    private sealed class Recorder : IProgress<ProgressInfo>
    {
        public List<ProgressInfo> Seen { get; } = [];

        public void Report(ProgressInfo value)
        {
            Seen.Add(value);
        }
    }

    private sealed class Rasterizer(IRasterIslandRenderer inner, Action draw) : IRasterIslandRenderer
    {
        public RasterIsland Render(IslandRequest request, CancellationToken cancellationToken)
        {
            RasterIsland island = inner.Render(request, cancellationToken);
            draw();
            return island;
        }
    }

    // A stream that cannot seek and gives a few bytes at a time.
    private sealed class ForwardStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;

        public override int Read(byte[] buffer, int offset, int count)
        {
            return base.Read(buffer, offset, Math.Min(count, 100));
        }
    }
}
