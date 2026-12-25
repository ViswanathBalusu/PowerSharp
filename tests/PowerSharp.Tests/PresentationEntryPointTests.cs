// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats;

namespace PowerSharp.Tests;

/// <summary>
/// Tests of the entry points of <see cref="Presentation"/> and of the format table they route through (T01.09.02,
/// IR-ARC-007): <c>Create</c>, <c>Load</c>, <c>LoadAsync</c>, <c>Inspect</c>, <c>Save</c>, <c>SaveAsync</c> and disposal.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-007")]
public sealed class PresentationEntryPointTests
{
    private static readonly DocumentFormat[] s_formats =
    [
        DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm, DocumentFormat.Potx,
        DocumentFormat.Potm, DocumentFormat.PptxFlatXml, DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot,
        DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp,
    ];

    // ---- Create ----

    [TestMethod]
    public void Create_WithoutOptions_ReturnsUnmodifiedPresentation()
    {
        using var presentation = Presentation.Create();

        Assert.AreEqual(0L, presentation.Version);
        Assert.IsFalse(presentation.IsDisposed);
    }

    [TestMethod]
    public void Create_WithIdSeed_KeepsTheSeed()
    {
        var seed = new Guid("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");

        using var presentation = Presentation.Create(new CreateOptions { IdSeed = seed });

        Assert.AreEqual(seed, presentation.Ids.Seed);
    }

    [TestMethod]
    public void Create_WithFixedClock_DerivesTheSameSeedEveryTime()
    {
        var options = new CreateOptions { TimeProvider = new TestClock() };

        using var first = Presentation.Create(options);
        using var second = Presentation.Create(options);

        Assert.AreEqual(DeterministicIds.SeedFromCreateTime(options.TimeProvider), first.Ids.Seed);
        Assert.AreEqual(first.Ids.Seed, second.Ids.Seed);
        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    public void Create_InvalidOptions_ThrowsArgumentExceptionNamingTheMember()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => Presentation.Create(new CreateOptions { TimeProvider = null! }));

        Assert.AreEqual("TimeProvider", thrown.ParamName);
    }

    [TestMethod]
    public void Ids_OfPresentationMadeWithoutService_AreSeededFromAnEmptyMainPart()
    {
        using var presentation = new Presentation();

        DeterministicIds first = presentation.Ids;
        DeterministicIds second = presentation.Ids;

        Assert.AreEqual(DeterministicIds.SeedFromMainPart([]), first.Seed);
        Assert.AreSame(first, second, "The service is created once.");
    }

    // ---- Load from a stream ----

    [TestMethod]
    public void Load_StreamWithFormat_RoutesToTheReaderOfTheFormat()
    {
        var pptx = new FakePresentationReader(DocumentFormat.Pptx);
        var odp = new FakePresentationReader(DocumentFormat.Odp);
        FormatTable table = Table([pptx, odp]);
        using MemoryStream stream = Utf8("odp bytes");
        var options = new LoadOptions { Format = DocumentFormat.Odp };

        using var presentation = Presentation.Load(stream, options, table);

        Assert.IsEmpty(pptx.Calls);
        Assert.HasCount(1, odp.Calls);
        Assert.AreSame(odp.LastResult, presentation);
        Assert.AreEqual(DocumentFormat.Odp, odp.Calls[0].Format);
        Assert.AreSame(options, odp.Calls[0].Options);
        Assert.AreEqual("odp bytes", odp.Calls[0].Content);
        Assert.IsFalse(odp.Calls[0].IsAsync);
        Assert.IsTrue(stream.CanRead, "Load does not close the caller's stream.");
    }

    [TestMethod]
    public void Load_StreamWithoutFormatOfUnknownContent_ThrowsUnsupportedFormat()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using MemoryStream stream = Utf8("x");

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Load(stream, null, Table([reader])));

        StringAssert.Contains(thrown.Message, "LoadOptions.Format", StringComparison.Ordinal);
        Assert.IsEmpty(reader.Calls);
    }

    [TestMethod]
    public void Load_StreamFormatWithoutReader_ThrowsUnsupportedFormat()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using MemoryStream stream = Utf8("x");

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Ppt }, Table([reader])));

        StringAssert.Contains(thrown.Message, "Ppt", StringComparison.Ordinal);
        Assert.IsEmpty(reader.Calls);
    }

    [TestMethod]
    public void Load_FirstReaderListingTheFormatWins()
    {
        var first = new FakePresentationReader(DocumentFormat.Pptx, DocumentFormat.Pptm);
        var second = new FakePresentationReader(DocumentFormat.Pptm);
        using MemoryStream stream = Utf8("x");

        using var presentation = Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Pptm }, Table([first, second]));

        Assert.HasCount(1, first.Calls);
        Assert.IsEmpty(second.Calls);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Unknown)]
    [DataRow((DocumentFormat)99)]
    public void Load_FormatOptionThatIsNotANativeFormat_ThrowsArgumentExceptionNamingFormat(DocumentFormat format)
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using MemoryStream stream = Utf8("x");

        ArgumentException thrown = Assert.Throws<ArgumentException>(() => Presentation.Load(stream, new LoadOptions { Format = format }, Table([reader])));

        Assert.AreEqual("Format", thrown.ParamName);
        Assert.IsEmpty(reader.Calls);
    }

    [TestMethod]
    public void Load_NullStream_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Presentation.Load((Stream)null!));
    }

    [TestMethod]
    public void Load_UnreadableStream_ThrowsArgumentException()
    {
        var closed = new MemoryStream();
        closed.Dispose();

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => Presentation.Load(closed, new LoadOptions { Format = DocumentFormat.Pptx }));

        Assert.AreEqual("stream", thrown.ParamName);
    }

    [TestMethod]
    public void Load_Memory_RoutesTheBytesOfTheSlice()
    {
        var reader = new FakePresentationReader(DocumentFormat.Fodp);
        byte[] bytes = Encoding.UTF8.GetBytes("--fodp--");

        using var presentation = Presentation.Load(bytes.AsMemory(2, 4), new LoadOptions { Format = DocumentFormat.Fodp }, Table([reader]));

        Assert.AreSame(reader.LastResult, presentation);
        Assert.AreEqual("fodp", reader.Calls[0].Content);
        Assert.AreEqual(DocumentFormat.Fodp, reader.Calls[0].Format);
    }

    // ---- Load from a path ----

    [TestMethod]
    [DataRow("deck.pptx", DocumentFormat.Pptx)]
    [DataRow("deck.PPTM", DocumentFormat.Pptm)]
    [DataRow("show.ppsx", DocumentFormat.Ppsx)]
    [DataRow("flat.xml", DocumentFormat.PptxFlatXml)]
    [DataRow("old.ppt", DocumentFormat.Ppt)]
    [DataRow("open.odp", DocumentFormat.Odp)]
    [DataRow("flat.fodp", DocumentFormat.Fodp)]
    public void Load_Path_TakesTheFormatFromTheExtension(string name, DocumentFormat expected)
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText(name, "content of " + name);
        var reader = new FakePresentationReader([.. Enum.GetValues<DocumentFormat>().Where(format => format != DocumentFormat.Unknown)]);

        using var presentation = Presentation.Load(path, null, Table([reader]));

        Assert.AreEqual(expected, reader.Calls[0].Format);
        Assert.AreEqual("content of " + name, reader.Calls[0].Content);
        File.Delete(path);
        Assert.IsFalse(File.Exists(path), "Load closes the file it opened.");
    }

    [TestMethod]
    public void Load_Path_FormatOptionTakesPrecedenceOverTheExtension()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText("deck.pptx", "x");
        var reader = new FakePresentationReader(DocumentFormat.Pptx, DocumentFormat.Potx);

        using var presentation = Presentation.Load(path, new LoadOptions { Format = DocumentFormat.Potx }, Table([reader]));

        Assert.AreEqual(DocumentFormat.Potx, reader.Calls[0].Format);
    }

    [TestMethod]
    [DataRow("notes.txt")]
    [DataRow("deck")]
    [DataRow("deck.pptx.bak")]
    public void Load_PathWithUnknownExtension_ThrowsUnsupportedFormat(string name)
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText(name, "x");
        var reader = new FakePresentationReader(DocumentFormat.Pptx);

        Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Load(path, null, Table([reader])));
        Assert.IsEmpty(reader.Calls);
    }

    [TestMethod]
    public void Load_MissingFile_ThrowsFileNotFound()
    {
        using var directory = new TestTempDirectory();
        var reader = new FakePresentationReader(DocumentFormat.Pptx);

        Assert.ThrowsExactly<FileNotFoundException>(() => Presentation.Load(directory.GetPath("missing.pptx"), null, Table([reader])));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void Load_NullOrEmptyPath_ThrowsArgumentException(string? path)
    {
        Assert.Throws<ArgumentException>(() => Presentation.Load(path!));
    }

    // ---- LoadAsync ----

    [TestMethod]
    public async Task LoadAsync_RoutesToReadAsync()
    {
        var reader = new FakePresentationReader(DocumentFormat.Otp);
        using MemoryStream stream = Utf8("template");
        var options = new LoadOptions { Format = DocumentFormat.Otp };

        using Presentation presentation = await Presentation.LoadAsync(stream, options, Table([reader]), CancellationToken.None);

        Assert.AreSame(reader.LastResult, presentation);
        Assert.IsTrue(reader.Calls[0].IsAsync);
        Assert.AreSame(options, reader.Calls[0].Options);
        Assert.AreEqual("template", reader.Calls[0].Content);
    }

    [TestMethod]
    public async Task LoadAsync_CancelledToken_ThrowsOperationCanceledWithoutReading()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using MemoryStream stream = Utf8("x");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await Presentation.LoadAsync(stream, new LoadOptions { Format = DocumentFormat.Pptx }, Table([reader]), cancellation.Token));
        Assert.IsEmpty(reader.Calls);
    }

    [TestMethod]
    public async Task LoadAsync_WithoutFormatOfUnknownContent_ThrowsUnsupportedFormat()
    {
        using MemoryStream stream = Utf8("x");

        await Assert.ThrowsExactlyAsync<UnsupportedFormatException>(async () => await Presentation.LoadAsync(stream));
    }

    // ---- Save to a stream ----

    [TestMethod]
    public void Save_Stream_RoutesToTheWriterOfTheFormat()
    {
        var pptx = new FakePresentationWriter(DocumentFormat.Pptx);
        var ppt = new FakePresentationWriter(DocumentFormat.Ppt);
        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();
        var options = new SaveOptions { UpdateModifiedTime = true };

        presentation.Save(stream, DocumentFormat.Ppt, options, Table(writers: [pptx, ppt]));

        Assert.IsEmpty(pptx.Calls);
        Assert.HasCount(1, ppt.Calls);
        Assert.AreSame(presentation, ppt.Calls[0].Presentation);
        Assert.AreSame(options, ppt.Calls[0].Options);
        Assert.IsFalse(ppt.Calls[0].IsAsync);
        Assert.AreEqual("fake:Ppt", Encoding.UTF8.GetString(stream.ToArray()));
        Assert.IsTrue(stream.CanWrite, "Save does not close the caller's stream.");
    }

    [TestMethod]
    public void Save_StreamWithoutOptions_PassesValidatedDefaults()
    {
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);
        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();

        presentation.Save(stream, DocumentFormat.Pptx, null, Table(writers: [writer]));

        Assert.AreEqual(new SaveOptions(), writer.Calls[0].Options);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Unknown)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow((DocumentFormat)99)]
    public void Save_StreamFormatWithoutWriter_ThrowsUnsupportedFormat(DocumentFormat format)
    {
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);
        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(stream, format, null, Table(writers: [writer])));
        Assert.AreEqual(0L, stream.Length);
    }

    [TestMethod]
    public void Save_UnwritableStream_ThrowsArgumentException()
    {
        using var presentation = Presentation.Create();
        using var readOnly = new MemoryStream([1, 2, 3], writable: false);

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(readOnly, DocumentFormat.Pptx));

        Assert.AreEqual("stream", thrown.ParamName);
    }

    [TestMethod]
    public void Save_InvalidOptions_ThrowsArgumentExceptionBeforeWriting()
    {
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);
        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();

        Assert.Throws<ArgumentException>(() => presentation.Save(stream, DocumentFormat.Pptx, new SaveOptions { TimeProvider = null! }, Table(writers: [writer])));
        Assert.IsEmpty(writer.Calls);
    }

    [TestMethod]
    public async Task SaveAsync_RoutesToWriteAsync()
    {
        var writer = new FakePresentationWriter(DocumentFormat.Ppsm);
        await using var presentation = Presentation.Create();
        using var stream = new MemoryStream();

        await presentation.SaveAsync(stream, DocumentFormat.Ppsm, null, Table(writers: [writer]), CancellationToken.None);

        Assert.IsTrue(writer.Calls[0].IsAsync);
        Assert.AreEqual("fake:Ppsm", Encoding.UTF8.GetString(stream.ToArray()));
    }

    [TestMethod]
    public async Task SaveAsync_CancelledToken_ThrowsOperationCanceledWithoutWriting()
    {
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);
        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await presentation.SaveAsync(stream, DocumentFormat.Pptx, null, Table(writers: [writer]), cancellation.Token));
        Assert.IsEmpty(writer.Calls);
    }

    // ---- Save to a path ----

    [TestMethod]
    [DataRow("out.pptx", DocumentFormat.Pptx)]
    [DataRow("out.POTX", DocumentFormat.Potx)]
    [DataRow("out.pps", DocumentFormat.Pps)]
    [DataRow("out.otp", DocumentFormat.Otp)]
    public void Save_Path_WritesTheFormatOfTheExtensionAndLeavesNoTemporaryFile(string name, DocumentFormat expected)
    {
        using var directory = new TestTempDirectory();
        var writer = new FakePresentationWriter([.. Enum.GetValues<DocumentFormat>().Where(format => format != DocumentFormat.Unknown)]);
        using var presentation = Presentation.Create();
        string path = directory.GetPath(name);

        presentation.Save(path, null, Table(writers: [writer]));

        Assert.AreEqual(expected, writer.Calls[0].Format);
        Assert.AreEqual("fake:" + expected, File.ReadAllText(path));
        CollectionAssert.AreEqual(new[] { name }, Directory.GetFiles(directory.Path).Select(file => Path.GetFileName(file)).ToArray());
    }

    [TestMethod]
    public void Save_Path_ReplacesAnExistingFile()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText("deck.pptx", "an older and longer document");
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);
        using var presentation = Presentation.Create();

        presentation.Save(path, null, Table(writers: [writer]));

        Assert.AreEqual("fake:Pptx", File.ReadAllText(path));
        Assert.HasCount(1, Directory.GetFiles(directory.Path));
    }

    [TestMethod]
    public void Save_PathWhenTheWriterFails_LeavesTheTargetUnchangedAndDeletesTheTemporaryFile()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText("deck.pptx", "original");
        using var presentation = new Presentation();

        // The PPTX writer refuses a presentation without a slide master (INV-DOM-3).
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(path));

        Assert.AreEqual("original", File.ReadAllText(path));
        Assert.HasCount(1, Directory.GetFiles(directory.Path));
    }

    [TestMethod]
    public void Save_PathWhenTheWriterFails_CreatesNoTarget()
    {
        using var directory = new TestTempDirectory();
        using var presentation = new Presentation();

        // The ODP writer refuses a presentation without a slide master, as the PPTX writer does.
        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(directory.GetPath("new.odp")));

        Assert.IsEmpty(Directory.GetFiles(directory.Path));
    }

    [TestMethod]
    [DataRow("deck.pdf")]
    [DataRow("deck")]
    public void Save_PathWithUnknownExtension_ThrowsUnsupportedFormatAndCreatesNothing(string name)
    {
        using var directory = new TestTempDirectory();
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);
        using var presentation = Presentation.Create();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(directory.GetPath(name), null, Table(writers: [writer])));

        Assert.IsEmpty(writer.Calls);
        Assert.IsEmpty(Directory.GetFiles(directory.Path));
    }

    [TestMethod]
    public void CreateTemporaryFor_SkipsNamesThatAreTaken()
    {
        using var directory = new TestTempDirectory();
        string target = directory.GetPath("deck.pptx");
        File.WriteAllText(target + ".~1.tmp", "taken");

        using FileStream temporary = Presentation.CreateTemporaryFor(target);

        Assert.AreEqual(target + ".~2.tmp", temporary.Name);
        Assert.AreEqual("taken", File.ReadAllText(target + ".~1.tmp"));
    }

    // The save that ends last wins. None may delete or write the temporary file of another one.
    [TestMethod]
    public void Save_ToOnePathFromManyThreads_LeavesAWholeFile()
    {
        using var directory = new TestTempDirectory();
        string target = directory.GetPath("deck.pptx");
        using var first = Presentation.Create();
        using var memory = new MemoryStream();
        first.Save(memory, DocumentFormat.Pptx);
        byte[] expected = memory.ToArray();

        _ = Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            using var presentation = Presentation.Load(expected);
            presentation.Save(target);
        });

        using var saved = Presentation.Load(target);
        Assert.HasCount(first.Slides.Count, saved.Slides);
        CollectionAssert.AreEqual(new[] { target }, Directory.GetFiles(directory.Path));
    }

    // ---- Built-in format table ----

    [TestMethod]
    public void BuiltIn_HasAReaderAndAWriterForEveryNativeFormatExceptPowerPoint95()
    {
        foreach (DocumentFormat format in s_formats)
        {
            Assert.IsNotNull(FormatTable.BuiltIn.GetReader(format), format.ToString());
            Assert.IsNotNull(FormatTable.BuiltIn.GetWriter(format), format.ToString());
        }

        DocumentFormat[] expected = [.. Enum.GetValues<DocumentFormat>().Where(format => format is not (DocumentFormat.Unknown or DocumentFormat.Ppt95))];
        CollectionAssert.AreEquivalent(expected, s_formats);
    }

    [TestMethod]
    public void BuiltIn_LoadOfEveryFormat_HasAReaderThatFindsTheFileCorrupt()
    {
        foreach (DocumentFormat format in s_formats)
        {
            using MemoryStream stream = Utf8("x");
            if (format is DocumentFormat.Pptx or DocumentFormat.Pptm or DocumentFormat.Ppsx or DocumentFormat.Ppsm or DocumentFormat.Potx or DocumentFormat.Potm or DocumentFormat.PptxFlatXml)
            {
                // The reader of the PPTX family exists (T21.22.01): it finds that the file is no package.
                _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(stream, new LoadOptions { Format = format }), format.ToString());
                continue;
            }

            if (format is DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot)
            {
                // The reader of the PPT family exists (S22.04): it finds that the file is no compound file.
                _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(stream, new LoadOptions { Format = format }), format.ToString());
                continue;
            }

            // The reader of the ODP family exists (S23.01): it finds that the file is neither a package nor XML.
            Assert.IsTrue(format is DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp, format.ToString());
            _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(stream, new LoadOptions { Format = format }), format.ToString());
        }
    }

    [TestMethod]
    public async Task BuiltIn_LoadAsync_HasAReaderThatFindsTheFileCorrupt()
    {
        using MemoryStream stream = Utf8("x");

        await Assert.ThrowsExactlyAsync<CorruptDocumentException>(
            async () => await Presentation.LoadAsync(stream, new LoadOptions { Format = DocumentFormat.Odp }));
    }

    [TestMethod]
    public async Task BuiltIn_SaveOfEveryFormat_RefusesAPresentationWithoutASlideMaster()
    {
        using var presentation = new Presentation();
        foreach (DocumentFormat format in s_formats)
        {
            using var stream = new MemoryStream();
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(stream, format), format.ToString());
            _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await presentation.SaveAsync(stream, format), format.ToString());
            Assert.AreEqual(0L, stream.Length);
        }
    }

    [TestMethod]
    public void BuiltIn_PowerPoint95_HasNoReaderOrWriter()
    {
        using MemoryStream stream = Utf8("x");
        using var presentation = Presentation.Create();
        using var output = new MemoryStream();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Ppt95 }));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(output, DocumentFormat.Ppt95));
    }

    [TestMethod]
    [DataRow("a.pptx", DocumentFormat.Pptx)]
    [DataRow("a.pptm", DocumentFormat.Pptm)]
    [DataRow("a.ppsx", DocumentFormat.Ppsx)]
    [DataRow("a.ppsm", DocumentFormat.Ppsm)]
    [DataRow("a.potx", DocumentFormat.Potx)]
    [DataRow("a.potm", DocumentFormat.Potm)]
    [DataRow("a.xml", DocumentFormat.PptxFlatXml)]
    [DataRow("a.ppt", DocumentFormat.Ppt)]
    [DataRow("a.pps", DocumentFormat.Pps)]
    [DataRow("a.pot", DocumentFormat.Pot)]
    [DataRow("a.odp", DocumentFormat.Odp)]
    [DataRow("a.otp", DocumentFormat.Otp)]
    [DataRow("a.fodp", DocumentFormat.Fodp)]
    [DataRow("dir.pptx/A.FoDp", DocumentFormat.Fodp)]
    [DataRow("a.pdf", DocumentFormat.Unknown)]
    [DataRow("a.pptx ", DocumentFormat.Unknown)]
    [DataRow("pptx", DocumentFormat.Unknown)]
    [DataRow("", DocumentFormat.Unknown)]
    public void FromExtension_MapsTheNativeExtensionsIgnoringCase(string path, DocumentFormat expected)
    {
        Assert.AreEqual(expected, FormatTable.FromExtension(path));
    }

    [TestMethod]
    public void Table_IsBuiltFromTheEntriesItIsGiven()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);

        FormatTable table = Table([reader], [writer]);

        Assert.AreSame(reader, table.GetReader(DocumentFormat.Pptx));
        Assert.AreSame(writer, table.GetWriter(DocumentFormat.Pptx));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => table.GetReader(DocumentFormat.Unknown));
    }

    // ---- Inspect ----

    [TestMethod]
    public void Inspect_Path_DetectsTheFormatFromTheContentAndClosesTheFile()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("template.potm", PowerSharp.Testing.Builders.MinimalPptx.Transitional());

        PresentationInfo info = Presentation.Inspect(path);

        Assert.AreEqual(DocumentFormat.Pptx, info.Format, "The content is a PPTX package, whatever the extension says.");
        File.Delete(path);
        Assert.IsFalse(File.Exists(path), "Inspect closes the file it opened.");
    }

    [TestMethod]
    public void Inspect_MissingFile_ThrowsFileNotFound()
    {
        using var directory = new TestTempDirectory();

        Assert.ThrowsExactly<FileNotFoundException>(() => Presentation.Inspect(directory.GetPath("missing.pptx")));
    }

    [TestMethod]
    public void Inspect_PathWithUnknownExtension_ThrowsUnsupportedFormat()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText("notes.txt", "x");

        Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Inspect(path, new InspectOptions()));
    }

    [TestMethod]
    public void Inspect_StreamThatIsNoPresentation_ThrowsUnsupportedFormat()
    {
        using MemoryStream stream = Utf8("x");

        Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Inspect(stream));
        Assert.ThrowsExactly<ArgumentNullException>(() => Presentation.Inspect((Stream)null!));
    }

    // ---- Disposal ----

    [TestMethod]
    public void Presentation_IsDisposableAndAsyncDisposable()
    {
        Assert.IsTrue(typeof(IDisposable).IsAssignableFrom(typeof(Presentation)));
        Assert.IsTrue(typeof(IAsyncDisposable).IsAssignableFrom(typeof(Presentation)));
    }

    [TestMethod]
    public void Dispose_IsIdempotentAndBlocksSaving()
    {
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);
        var presentation = Presentation.Create();

        presentation.Dispose();
        presentation.Dispose();

        Assert.IsTrue(presentation.IsDisposed);
        using var stream = new MemoryStream();
        Assert.ThrowsExactly<ObjectDisposedException>(() => presentation.Save(stream, DocumentFormat.Pptx, null, Table(writers: [writer])));
        Assert.IsEmpty(writer.Calls);
    }

    [TestMethod]
    public async Task DisposeAsync_DisposesThePresentation()
    {
        var presentation = Presentation.Create();

        await presentation.DisposeAsync();

        Assert.IsTrue(presentation.IsDisposed);
        using var stream = new MemoryStream();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await presentation.SaveAsync(stream, DocumentFormat.Pptx));
    }

    // ---- LoadOptions.Format ----

    [TestMethod]
    public void LoadOptions_Format_DefaultsToDetect()
    {
        Assert.IsNull(new LoadOptions().Format);
        new LoadOptions { Format = DocumentFormat.Ppsx }.Validate();
    }

    private static FormatTable Table(IPresentationReader[]? readers = null, IPresentationWriter[]? writers = null)
    {
        return new FormatTable(readers ?? [], writers ?? []);
    }

    private static MemoryStream Utf8(string text)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(text));
    }
}
