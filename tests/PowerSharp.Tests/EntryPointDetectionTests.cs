// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests;

/// <summary>Tests of content detection and the load options at the public load entry points (T07.29.01; FR-DOM-300, FR-PKG-401).</summary>
[TestClass]
[Requirement("FR-PKG-401")]
public sealed class EntryPointDetectionTests
{
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("deck.pptx", false)]
    [DataRow("deck", false)]
    [DataRow("deck.bin", false)]
    [DataRow("deck.odp", true)]
    [DataRow("deck.ppt", true)]
    public void Load_Path_DetectsTheFormatFromTheContent(string name, bool wrongHint)
    {
        using var folder = new TemporaryFolder();
        string path = folder.Write(name, MinimalPptx.Transitional());
        var sink = new RecordingDiagnosticsSink();

        using var presentation = Presentation.Load(path, Options(sink));

        Assert.AreEqual(DocumentFormat.Pptx, presentation.SourceFormat);
        Assert.AreEqual(wrongHint ? 1 : 0, sink.With("PS0719").Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_StreamWithAWrongFormatOption_LoadsTheContentAndReportsIt()
    {
        var sink = new RecordingDiagnosticsSink();
        using var stream = new MemoryStream(MinimalPptx.Transitional());

        using var presentation = Presentation.Load(stream, Options(sink) with { Format = DocumentFormat.Odp });

        Assert.AreEqual(DocumentFormat.Pptx, presentation.SourceFormat);
        Assert.AreEqual(1, sink.With("PS0719").Count);
        Assert.IsTrue(stream.CanRead, "The caller's stream is not disposed.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(SourceAccess.KeepOpen)]
    [DataRow(SourceAccess.CopyToTemp)]
    [DataRow(SourceAccess.LoadIntoMemory)]
    public async Task Load_StreamThatCannotSeek_IsDetectedSynchronouslyAndAsynchronously(SourceAccess access)
    {
        byte[] deck = MinimalPptx.Transitional();
        using var first = new ForwardOnlyStream(deck, synchronous: true);
        using var second = new ForwardOnlyStream(deck, synchronous: false);
        var options = new LoadOptions { SourceAccess = access };

        using var loaded = Presentation.Load(first, options);
        using Presentation loadedAsync = await Presentation.LoadAsync(second, options);

        Assert.AreEqual(1, loaded.Slides.Count);
        Assert.AreEqual(1, loadedAsync.Slides.Count);
        Assert.AreEqual(DocumentFormat.Pptx, loadedAsync.SourceFormat);
        Assert.IsTrue(first.CanRead && second.CanRead, "The caller's streams are not disposed.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(SourceAccess.KeepOpen, true)]
    [DataRow(SourceAccess.CopyToTemp, false)]
    [DataRow(SourceAccess.LoadIntoMemory, false)]
    public void Load_Path_HoldsTheFileAsSourceAccessSaysAndReleasesItOnDisposal(SourceAccess access, bool held)
    {
        using var folder = new TemporaryFolder();
        string path = folder.Write("deck.pptx", MinimalPptx.Transitional());

        var presentation = Presentation.Load(path, new LoadOptions { SourceAccess = access });
        bool heldWhileOpen = IsHeld(path);
        presentation.Dispose();

        Assert.AreEqual(held, heldWhileOpen);
        Assert.IsFalse(IsHeld(path));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_StrictRepair_Throws()
    {
        RepairFixture fixture = RepairFixtureCatalog.Fixtures.First(static f => f.RepairFailure is null && f.StrictFailure is not null);
        using var stream = new MemoryStream(fixture.Build());

        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(
            () => Presentation.Load(stream, new LoadOptions { Repair = RepairPolicy.Strict }));

        Assert.AreEqual(fixture.StrictFailure, thrown.Code.Value);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_WarningOfALaterEdit_ReachesTheSinkOfTheLoad()
    {
        var sink = new RecordingDiagnosticsSink();
        using var stream = new MemoryStream(MinimalPptx.Transitional());
        using var presentation = Presentation.Load(stream, Options(sink));
        sink.Clear();

        presentation.EditDiagnostics!.Report(new Diagnostic { Code = DiagnosticCode.Parse("PS0102"), Severity = DiagnosticSeverity.Warning, Category = DiagnosticCategory.Compatibility, Message = "x" });

        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("")]
    [DataRow("just some text, no presentation")]
    [DataRow("%PDF-1.7\n")]
    public void Load_ContentThatIsNoPresentation_Throws(string content)
    {
        var sink = new RecordingDiagnosticsSink();
        using var stream = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(content));

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Load(stream, Options(sink)));

        Assert.AreEqual(1, sink.With(thrown.Code.Value).Count);
    }

    private static LoadOptions Options(RecordingDiagnosticsSink sink)
    {
        return new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } };
    }

    private static bool IsHeld(string path)
    {
        try
        {
            using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private sealed class TemporaryFolder : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ps-detect-");

        public string Write(string name, byte[] content)
        {
            string path = Path.Combine(_folder.FullName, name);
            File.WriteAllBytes(path, content);
            return path;
        }

        public void Dispose()
        {
            _folder.Delete(recursive: true);
        }
    }

    private sealed class ForwardOnlyStream(byte[] content, bool synchronous) : Stream
    {
        private readonly MemoryStream _content = new(content, writable: false);

        public override bool CanRead => _content.CanRead;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return synchronous ? _content.Read(buffer, offset, count) : throw new InvalidOperationException("Synchronous reads are not allowed.");
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            // Half of what is asked for, so that the prefix arrives in several reads.
            return ValueTask.FromResult(_content.Read(buffer.Span[..Math.Max(1, buffer.Length / 2)]));
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            _content.Dispose();
            base.Dispose(disposing);
        }
    }
}
