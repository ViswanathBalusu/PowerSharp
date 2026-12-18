// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using ZipBuilder = PowerSharp.Testing.Builders.ZipBuilder;
using ZipEntrySpec = PowerSharp.Testing.Builders.ZipEntrySpec;
using ZipLayout = PowerSharp.Testing.Builders.ZipLayout;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the registration of binary parts and of the lazy-part registry of spec 21 section 6.1 (<see cref="BinaryPartRegistrar"/> and
/// <see cref="LazyPartRegistry"/>, T21.01.06): that loading reads no payload byte, that a stored part becomes a package-range blob whose id is the SHA-256
/// digest of its content, that a compressed part is copied, and that a lazy part is parsed once on first access, also when threads race for it. Packages are
/// built with the independent <see cref="OpcBuilder"/>; the sizes, ids and orders are worked out from the bytes and the relationships written in each test.
/// The reads of the package file are counted by a stream that records every byte range that was read, so "no payload read" is checked on the file itself and
/// not only on the counters of the blob store.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-028")]
[Requirement("FR-PPTX-029")]
public sealed class LazyPartTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Msr2006 = "http://schemas.microsoft.com/office/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Ooxml = "application/vnd.openxmlformats-officedocument.";
    private const string ChartXml = "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"/>";

    private const string Image1 = "/ppt/media/image1.png";
    private const string Image2 = "/ppt/media/image2.png";
    private const string Audio1 = "/ppt/media/media1.mp3";
    private const string Ole1 = "/ppt/embeddings/oleObject1.bin";
    private const string Font1 = "/ppt/fonts/font1.fntdata";
    private const string Vba = "/ppt/vbaProject.bin";
    private const string Printer1 = "/ppt/printerSettings/printerSettings1.bin";
    private const string Workbook1 = "/ppt/embeddings/Microsoft_Excel_Sheet1.xlsx";
    private const string Chart1 = "/ppt/charts/chart1.xml";

    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // ---- FR-PPTX-028: registration reads nothing ----------------------------------------------------------------------------------------

    [TestMethod]
    public void Register_BinaryParts_ReadsNoPayloadByteAndStoresNothing()
    {
        // Eight binary parts and the chart (XML). Loading, building the graph, dispatching and registering must not read a byte of any payload.
        using Load load = new(Deck(), Payloads(), withRanges: true);
        PartGraph graph = load.BuildGraph();
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(graph, load.Scope);

        BinaryPartRegistrar registrar = load.NewRegistrar();
        ImmutableArray<RegisteredBinaryPart> registered = registrar.Register(dispatched);

        // The main part lists font1, vba and printer1; slide1 then lists image1, image2, audio1, ole1 and chart1; the chart lists the workbook.
        // Breadth first, so the binary parts of the main part come first. The chart and the slides are XML and are not registered.
        string[] names = [Font1, Vba, Printer1, Image1, Image2, Audio1, Ole1, Workbook1];
        CollectionAssert.AreEqual(names, registered.Select(static part => part.Name.Value).ToArray());
        PartKind[] kinds = [PartKind.EmbeddedFont, PartKind.VbaProject, PartKind.PrinterSettings, PartKind.Image, PartKind.Image, PartKind.Audio, PartKind.OleObject, PartKind.EmbeddedPackage];
        CollectionAssert.AreEqual(kinds, registered.Select(static part => part.Kind).ToArray());
        long[] lengths = [4000, 3000, 2000, 12_008, 12_008, 6000, 5000, 7000];
        CollectionAssert.AreEqual(lengths, registered.Select(static part => part.Length!.Value).ToArray());

        Assert.AreEqual(0L, load.Log.BytesIn(load.Watched), "No payload byte of the package file was read.");
        Assert.AreEqual(0L, load.Blobs.Metrics.TotalBytesRead);
        Assert.AreEqual(0, load.Blobs.Count, "Nothing is put in the store before an id is asked for.");
        Assert.AreEqual(0L, load.Blobs.MemoryBytes);
        Assert.AreEqual(0, registrar.ResolvedCount);
        Assert.IsTrue(registered.All(static part => !part.IsResolved && part.BlobId.IsDefault));
        Assert.IsTrue(registered.All(static part => part.Range is not null), "Every part of the package is stored as it is, so every part has a range.");
    }

    [TestMethod]
    public void Register_StoredParts_CarryTheRangeOfTheirBytesInThePackageFile()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        _ = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));

        Assert.IsTrue(registrar.TryGet(PartNameOf(Audio1), out RegisteredBinaryPart? audio));

        // The range is where the builder put the bytes of the entry "ppt/media/media1.mp3": its payload offset and length from the layout.
        Assert.AreEqual(load.RangeOf("ppt/media/media1.mp3"), audio!.Range);
        Assert.AreEqual(6000L, audio.Range!.Value.Length);
        Assert.AreEqual("audio/mpeg", audio.ContentType);
    }

    [TestMethod]
    public void Register_IsIdempotent_AndLeavesXmlAndUnknownPartsAlone()
    {
        // The unknown part is reached through a relationship that the part table does not list and has a content type that no row claims.
        OpcBuilder builder = Deck();
        BuilderPart main = builder.Parts.Single(static part => part.PartName == "/ppt/presentation.xml");
        main.AddRelationship("http://example.com/relationships/vendor", "vendor/blob.bin");
        builder.AddPart("/ppt/vendor/blob.bin", "application/vnd.example.blob", [1, 2, 3]);

        using Load load = new(builder, Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        Assert.IsTrue(dispatched.Any(static part => part.IsPreserved), "The vendor part is an unknown part.");

        BinaryPartRegistrar registrar = load.NewRegistrar();
        ImmutableArray<RegisteredBinaryPart> first = registrar.Register(dispatched);
        ImmutableArray<RegisteredBinaryPart> second = registrar.Register(dispatched);

        Assert.HasCount(8, first);
        Assert.HasCount(8, registrar.Parts);
        for (int i = 0; i < first.Length; i++)
        {
            Assert.AreSame(first[i], second[i]);
        }

        Assert.IsFalse(registrar.TryGet(PartNameOf(Chart1), out _), "The chart is an XML part.");
        Assert.IsFalse(registrar.TryGet(PartNameOf("/ppt/vendor/blob.bin"), out _), "An unknown part is kept as read by the preservation story, not registered here.");
    }

    // ---- FR-PPTX-028: the id and the backing ---------------------------------------------------------------------------------------------

    [TestMethod]
    public void GetBlobId_StoredPart_IsAPackageRangeBlobThatTakesNoMemory()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        _ = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));
        Assert.IsTrue(registrar.TryGet(PartNameOf(Ole1), out RegisteredBinaryPart? ole));

        BlobId id = registrar.GetBlobId(ole!);

        Assert.AreEqual(new BlobId(SHA256.HashData(OleBytes())), id);
        Assert.IsTrue(ole!.IsResolved);
        Assert.AreEqual(id, ole.BlobId);
        Assert.AreEqual(1, registrar.ResolvedCount);
        Assert.IsTrue(load.Blobs.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        Assert.AreEqual(0L, load.Blobs.MemoryBytes);
        Assert.AreEqual(0, load.Blobs.TemporaryFileCount);
        Assert.AreEqual(0L, load.Blobs.Metrics.TotalBytesRead, "Registering the blob did not read it through the store.");

        // The store reads the range from the package file when somebody opens the blob, and gives exactly the bytes of the part.
        IBlobSource source = load.Blobs.Get(id);
        Assert.AreEqual(5000L, source.Length);
        using (Stream content = source.OpenRead())
        {
            CollectionAssert.AreEqual(OleBytes(), ReadAll(content));
        }

        Assert.AreEqual(5000L, load.Blobs.Metrics.GetBytesRead(BlobBackingKind.PackageRange));
        Assert.AreEqual(5000L, load.Blobs.Metrics.TotalBytesRead);
    }

    [TestMethod]
    public void GetBlobId_AskedTwice_GivesTheSameIdAndRegistersOnce()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        _ = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));
        Assert.IsTrue(registrar.TryGet(PartNameOf(Font1), out RegisteredBinaryPart? font));

        BlobId first = registrar.GetBlobId(font!);
        BlobId second = registrar.GetBlobId(font!);

        Assert.AreEqual(first, second);
        Assert.AreEqual(new BlobId(SHA256.HashData(FontBytes())), first);
        Assert.AreEqual(1, load.Blobs.Count);
        Assert.AreEqual(1, registrar.ResolvedCount);
    }

    [TestMethod]
    public void GetBlobId_TwoPartsWithTheSameContent_ShareOneBlob()
    {
        // image1 and image2 hold the same bytes under different names.
        using Load load = new(Deck(), Payloads(), withRanges: true);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        _ = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));
        Assert.IsTrue(registrar.TryGet(PartNameOf(Image1), out RegisteredBinaryPart? image1));
        Assert.IsTrue(registrar.TryGet(PartNameOf(Image2), out RegisteredBinaryPart? image2));

        BlobId first = registrar.GetBlobId(image1!);
        BlobId second = registrar.GetBlobId(image2!);

        Assert.AreEqual(first, second);
        Assert.AreEqual(new BlobId(SHA256.HashData(ImageBytes())), first);
        Assert.AreEqual(1, load.Blobs.Count);
        Assert.AreEqual(2, registrar.ResolvedCount);
    }

    [TestMethod]
    public void GetBlobId_CompressedPart_IsCopiedIntoTheStore()
    {
        // A deflated item has no bytes of its own in the file, so it cannot be a range; the store keeps a copy within its memory budget.
        OpcBuilder builder = Deck();
        builder.ConfigureEntry = static spec =>
        {
            if (Encoding.UTF8.GetString(spec.NameBytes) == "ppt/media/image1.png")
            {
                spec.Method = ZipEntrySpec.MethodDeflate;
            }
        };

        using Load load = new(builder, Payloads(), withRanges: true);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        _ = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));
        Assert.IsTrue(registrar.TryGet(PartNameOf(Image1), out RegisteredBinaryPart? image));
        Assert.IsNull(image!.Range);

        BlobId id = registrar.GetBlobId(image);

        Assert.AreEqual(new BlobId(SHA256.HashData(ImageBytes())), id);
        Assert.IsTrue(load.Blobs.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.Memory, kind);
        Assert.AreEqual(12_008L, load.Blobs.MemoryBytes);
        using Stream content = load.Blobs.Get(id).OpenRead();
        CollectionAssert.AreEqual(ImageBytes(), ReadAll(content));
    }

    [TestMethod]
    public void GetBlobId_WithoutPackageRanges_CopiesIntoTheStore()
    {
        using Load load = new(Deck(), Payloads(), withRanges: false);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        _ = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));
        Assert.IsTrue(registrar.TryGet(PartNameOf(Vba), out RegisteredBinaryPart? vba));
        Assert.IsNull(vba!.Range);

        BlobId id = registrar.GetBlobId(vba);

        Assert.AreEqual(new BlobId(SHA256.HashData(VbaBytes())), id);
        Assert.IsTrue(load.Blobs.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.Memory, kind);
        Assert.AreEqual(3000L, load.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void GetBlobId_EmptyPart_HasTheDigestOfNoBytes()
    {
        OpcBuilder builder = Deck();
        builder.Parts.Single(static part => part.PartName == "/ppt/slides/slide1.xml").AddRelationship(Odr + "oleObject", "../embeddings/empty.bin");
        builder.AddPart("/ppt/embeddings/empty.bin", Ooxml + "oleObject", []);

        using Load load = new(builder, Payloads(), withRanges: true);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        _ = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));
        Assert.IsTrue(registrar.TryGet(PartNameOf("/ppt/embeddings/empty.bin"), out RegisteredBinaryPart? empty));

        BlobId id = registrar.GetBlobId(empty!);

        Assert.AreEqual(new BlobId(SHA256.HashData([])), id);
        Assert.AreEqual(0L, load.Blobs.Get(id).Length);
    }

    [TestMethod]
    public void GetBlobId_ConcurrentCallers_RegisterThePartOnce()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        _ = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));
        Assert.IsTrue(registrar.TryGet(PartNameOf(Audio1), out RegisteredBinaryPart? audio));

        const int Threads = 8;
        var results = new BlobId[Threads];
        var errors = new Exception?[Threads];
        using var barrier = new Barrier(Threads);
        var workers = new Thread[Threads];
        for (int i = 0; i < Threads; i++)
        {
            int index = i;
            workers[i] = new Thread(() =>
            {
                try
                {
                    barrier.SignalAndWait();
                    results[index] = registrar.GetBlobId(audio!);
                }
                catch (Exception exception)
                {
                    errors[index] = exception;
                }
            });
            workers[i].Start();
        }

        foreach (Thread worker in workers)
        {
            worker.Join();
        }

        BlobId expected = new(SHA256.HashData(AudioBytes()));
        for (int i = 0; i < Threads; i++)
        {
            Assert.IsNull(errors[i], errors[i]?.ToString());
            Assert.AreEqual(expected, results[i]);
        }

        Assert.AreEqual(1, registrar.ResolvedCount);
        Assert.AreEqual(1, load.Blobs.Count);
    }

    [TestMethod]
    public void GetBlobId_PartOfAnotherRegistrar_IsRejected()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        BinaryPartRegistrar other = load.NewRegistrar();
        RegisteredBinaryPart own = registrar.Register(dispatched)[0];
        _ = other.Register(dispatched);

        _ = Assert.ThrowsExactly<ArgumentException>(() => other.GetBlobId(own));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registrar.GetBlobId(null!));
    }

    [TestMethod]
    public void GetBlobId_CancelledOperation_ReadsNothing()
    {
        using var cancellation = new CancellationTokenSource();
        using Load load = new(Deck(), Payloads(), withRanges: true, cancellation.Token);
        BinaryPartRegistrar registrar = load.NewRegistrar();
        ImmutableArray<RegisteredBinaryPart> registered = registrar.Register(PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope));

        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => registrar.GetBlobId(registered[0]));
        Assert.IsFalse(registered[0].IsResolved);
        Assert.AreEqual(0L, load.Log.BytesIn(load.Watched));
    }

    // ---- FR-PPTX-029: lazy parts ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Attach_DoesNotParseOrRead_AndTheFirstAccessParsesOnce()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        int calls = 0;
        registry.Register(PartKind.Chart, context =>
        {
            Interlocked.Increment(ref calls);
            using Stream stream = context.OpenRead();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return new ParsedChart(context.Name.Value, reader.ReadToEnd());
        });

        ImmutableArray<LazyPart> attached = registry.AttachAll(dispatched);

        // Only the chart has a parser. Attaching read none of its bytes and ran no parser.
        Assert.HasCount(1, attached);
        LazyPart chart = attached[0];
        Assert.AreEqual(PartKind.Chart, chart.Kind);
        Assert.AreEqual(Chart1, chart.Name.Value);
        Assert.AreEqual(typeof(ParsedChart), chart.ValueType);
        Assert.AreEqual(0, calls);
        Assert.IsFalse(chart.IsParsed);
        Assert.IsFalse(chart.TryGetParsed(out object? early));
        Assert.IsNull(early);
        Assert.AreEqual(0, registry.ParsedCount);
        Assert.AreEqual(0L, load.Log.BytesIn(load.Watched));

        ParsedChart first = chart.Get<ParsedChart>();
        ParsedChart second = chart.Get<ParsedChart>();

        Assert.AreEqual(1, calls);
        Assert.AreSame(first, second);
        Assert.AreSame(first, chart.Value);
        Assert.AreEqual(new ParsedChart(Chart1, ChartXml), first);
        Assert.IsTrue(chart.IsParsed);
        Assert.IsTrue(chart.TryGetParsed(out object? parsed));
        Assert.AreSame(first, parsed);
        Assert.AreEqual(1, registry.ParsedCount);
        Assert.IsGreaterThan(0L, load.Log.BytesIn(load.Watched), "Parsing read the part.");
    }

    [TestMethod]
    public void Value_ConcurrentFirstAccess_ParsesOnce()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        int calls = 0;
        registry.Register(PartKind.Chart, context =>
        {
            Interlocked.Increment(ref calls);

            // Long enough for every thread to be waiting for the result when the first parse is still running.
            Thread.Sleep(50);
            return new ParsedChart(context.Name.Value, "parsed");
        });
        LazyPart chart = registry.AttachAll(dispatched).Single();

        const int Threads = 12;
        object?[] results = new object?[Threads];
        var errors = new Exception?[Threads];
        using var barrier = new Barrier(Threads);
        var workers = new Thread[Threads];
        for (int i = 0; i < Threads; i++)
        {
            int index = i;
            workers[i] = new Thread(() =>
            {
                try
                {
                    barrier.SignalAndWait();
                    results[index] = chart.Value;
                }
                catch (Exception exception)
                {
                    errors[index] = exception;
                }
            });
            workers[i].Start();
        }

        foreach (Thread worker in workers)
        {
            worker.Join();
        }

        Assert.AreEqual(1, calls, "The parser ran once.");
        for (int i = 0; i < Threads; i++)
        {
            Assert.IsNull(errors[i], errors[i]?.ToString());
            Assert.AreSame(results[0], results[i]);
        }

        Assert.AreEqual(1, registry.ParsedCount);
    }

    [TestMethod]
    public void Attach_KindWithoutParser_GivesNoHandle_AndAPartIsAttachedOnce()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        DispatchedPart chart = dispatched.Single(static part => part.Kind == PartKind.Chart);
        DispatchedPart slide = dispatched.Single(static part => part.Kind == PartKind.Slide);

        Assert.IsNull(registry.Attach(chart), "No parser is registered yet.");
        Assert.IsFalse(registry.IsRegistered(PartKind.Chart));

        registry.Register(PartKind.Chart, static context => new ParsedChart(context.Name.Value, string.Empty));
        Assert.IsTrue(registry.IsRegistered(PartKind.Chart));
        LazyPart? first = registry.Attach(chart);
        LazyPart? again = registry.Attach(chart);

        Assert.IsNotNull(first);
        Assert.AreSame(first, again);
        Assert.IsNull(registry.Attach(slide), "The slide has no lazy parser.");
        Assert.HasCount(1, registry.Parts);
        Assert.IsTrue(registry.TryGet(PartNameOf(Chart1), out LazyPart? found));
        Assert.AreSame(first, found);
        Assert.IsFalse(registry.TryGet(PartNameOf("/ppt/slides/slide1.xml"), out _));
    }

    [TestMethod]
    public void Register_TheSameKindTwice_IsRejected_AndArgumentsAreChecked()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        registry.Register(PartKind.Chart, static context => new ParsedChart(context.Name.Value, string.Empty));

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => registry.Register(PartKind.Chart, static context => new ParsedChart(context.Name.Value, string.Empty)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.Register<ParsedChart>(PartKind.ChartEx, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.Register(PartKind.Chart + 1000, static context => new ParsedChart(context.Name.Value, string.Empty)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new LazyPartRegistry(null!, load.Blobs));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new LazyPartRegistry(load.Scope, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.Attach(null!));
    }

    [TestMethod]
    public void Get_WithAnotherType_IsRejectedWithoutParsing()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        int calls = 0;
        registry.Register(PartKind.Chart, context =>
        {
            Interlocked.Increment(ref calls);
            return new ParsedChart(context.Name.Value, string.Empty);
        });
        LazyPart chart = registry.AttachAll(dispatched).Single();

        _ = Assert.ThrowsExactly<InvalidCastException>(() => chart.Get<string>());

        Assert.AreEqual(0, calls);
        Assert.IsFalse(chart.IsParsed);
        Assert.IsNotNull(chart.Get<object>(), "A base type of the value is accepted.");
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void Value_ParserThatFails_LeavesThePartUnparsedAndIsRunAgain()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        int calls = 0;
        registry.Register(PartKind.Chart, context =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                throw new InvalidDataException("first attempt");
            }

            return new ParsedChart(context.Name.Value, "second");
        });
        LazyPart chart = registry.AttachAll(dispatched).Single();

        _ = Assert.ThrowsExactly<InvalidDataException>(() => chart.Value);
        Assert.IsFalse(chart.IsParsed);
        Assert.AreEqual(0, registry.ParsedCount);

        Assert.AreEqual("second", chart.Get<ParsedChart>().Xml);
        Assert.AreEqual(2, calls);
        Assert.AreEqual(1, registry.ParsedCount);
    }

    [TestMethod]
    public void Value_ParserThatAsksForItsOwnValue_IsRejected_AndThatThatReturnsNothingToo()
    {
        using Load load = new(Deck(), Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        LazyPart? self = null;
        registry.Register(PartKind.Chart, context => new ParsedChart(context.Name.Value, self!.Get<ParsedChart>().Xml));
        registry.Register<object>(PartKind.DiagramData, static _ => null!);
        self = registry.Attach(dispatched.Single(static part => part.Kind == PartKind.Chart));

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => self!.Value);
        Assert.IsFalse(self!.IsParsed);
    }

    [TestMethod]
    public void Value_CancelledOperation_DoesNotRunTheParser()
    {
        using var cancellation = new CancellationTokenSource();
        using Load load = new(Deck(), Payloads(), withRanges: true, cancellation.Token);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        int calls = 0;
        registry.Register(PartKind.Chart, context =>
        {
            Interlocked.Increment(ref calls);
            return new ParsedChart(context.Name.Value, string.Empty);
        });
        LazyPart chart = registry.AttachAll(dispatched).Single();

        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => chart.Value);
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public void EmbeddedWorkbook_IsRegisteredAsABinaryPartAndParsedLazily()
    {
        // The embedded package is both: a binary part in the blob store and a lazy part that a chapter parses on first access (here: its first two bytes).
        using Load load = new(Deck(), Payloads(), withRanges: true);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(load.BuildGraph(), load.Scope);
        BinaryPartRegistrar binaries = load.NewRegistrar();
        _ = binaries.Register(dispatched);
        var registry = new LazyPartRegistry(load.Scope, load.Blobs);
        registry.Register(PartKind.EmbeddedPackage, context =>
        {
            using Stream stream = context.OpenRead();
            byte[] head = new byte[2];
            stream.ReadExactly(head);
            return new WorkbookHead(head[0], head[1]);
        });

        LazyPart workbook = registry.AttachAll(dispatched).Single();

        Assert.AreEqual(Workbook1, workbook.Name.Value);
        Assert.IsFalse(workbook.IsParsed);
        Assert.IsTrue(binaries.TryGet(workbook.Name, out RegisteredBinaryPart? registered));
        Assert.AreEqual(0L, load.Log.BytesIn(load.Watched));
        Assert.AreEqual(0, load.Blobs.Count);
        Assert.AreEqual(new WorkbookHead(WorkbookBytes()[0], WorkbookBytes()[1]), workbook.Get<WorkbookHead>());
        Assert.IsFalse(registered!.IsResolved, "Parsing the workbook did not put it in the blob store.");
    }

    [TestMethod]
    public void SpecifiedKinds_AreTheChartSmartArtAndWorkbookKindsOfThePartTable()
    {
        ImmutableArray<PartKind> kinds = LazyPartRegistry.SpecifiedKinds;

        CollectionAssert.AreEquivalent(
            new[]
            {
                PartKind.Chart,
                PartKind.ChartEx,
                PartKind.DiagramData,
                PartKind.DiagramLayout,
                PartKind.DiagramQuickStyle,
                PartKind.DiagramColors,
                PartKind.DiagramDrawing,
                PartKind.EmbeddedPackage,
            },
            kinds.ToArray());
        foreach (PartKind kind in kinds)
        {
            Assert.AreEqual(kind, PptxPartTable.Get(kind).Kind);
        }
    }

    // ---- fixtures -----------------------------------------------------------------------------------------------------------------------

    private sealed record ParsedChart(string Name, string Xml);

    private sealed record WorkbookHead(byte First, byte Second);

    private static PartName PartNameOf(string value)
    {
        Assert.IsTrue(PartName.TryParse(value, out PartName name, out _), value);
        return name;
    }

    // A PNG signature and a filler of 12,000 bytes: 12,008 bytes.
    private static byte[] ImageBytes()
    {
        return [.. s_pngSignature, .. Filler(12_000, 3)];
    }

    private static byte[] AudioBytes()
    {
        return Filler(6000, 5);
    }

    private static byte[] OleBytes()
    {
        return Filler(5000, 11);
    }

    private static byte[] FontBytes()
    {
        return Filler(4000, 13);
    }

    private static byte[] VbaBytes()
    {
        return Filler(3000, 17);
    }

    private static byte[] PrinterBytes()
    {
        return Filler(2000, 19);
    }

    private static byte[] WorkbookBytes()
    {
        return [0x50, 0x4B, .. Filler(6998, 23)];
    }

    // The bytes (index * step + seed) modulo 256: not constant and not periodic within a few bytes, so a read at a wrong offset gives other bytes.
    private static byte[] Filler(int length, int seed)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * 31) + (i / 251) + seed);
        }

        return bytes;
    }

    // The ZIP items whose payload the tests watch: the binary parts and the chart, by item name.
    private static string[] Payloads()
    {
        return
        [
            "ppt/fonts/font1.fntdata",
            "ppt/vbaProject.bin",
            "ppt/printerSettings/printerSettings1.bin",
            "ppt/media/image1.png",
            "ppt/media/image2.png",
            "ppt/media/media1.mp3",
            "ppt/embeddings/oleObject1.bin",
            "ppt/embeddings/Microsoft_Excel_Sheet1.xlsx",
            "ppt/charts/chart1.xml",
        ];
    }

    // presentation -> slide1, font1, vba, printer1; slide1 -> image1, image2, audio1, ole1, chart1; chart1 -> workbook.
    private static OpcBuilder Deck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        BuilderPart main = new("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation/>");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml");
        main.AddRelationship(Odr + "font", "fonts/font1.fntdata");
        main.AddRelationship(Msr2006 + "vbaProject", "vbaProject.bin");
        main.AddRelationship(Odr + "printerSettings", "printerSettings/printerSettings1.bin");
        BuilderPart slide = new("/ppt/slides/slide1.xml", Pml + "slide+xml", "<p:sld/>");
        slide.AddRelationship(Odr + "image", "../media/image1.png");
        slide.AddRelationship(Odr + "image", "../media/image2.png");
        slide.AddRelationship(Odr + "audio", "../media/media1.mp3");
        slide.AddRelationship(Odr + "oleObject", "../embeddings/oleObject1.bin");
        slide.AddRelationship(Odr + "chart", "../charts/chart1.xml");
        BuilderPart chart = new(Chart1, Ooxml + "drawingml.chart+xml", ChartXml);
        chart.AddRelationship(Odr + "package", "../embeddings/Microsoft_Excel_Sheet1.xlsx");

        builder.AddPart(main);
        builder.AddPart(slide);
        builder.AddPart(chart);
        builder.AddPart(Font1, "application/x-fontdata", FontBytes());
        builder.AddPart(Vba, "application/vnd.ms-office.vbaProject", VbaBytes());
        builder.AddPart(Printer1, Pml + "printerSettings", PrinterBytes());
        builder.AddPart(Image1, "image/png", ImageBytes());
        builder.AddPart(Image2, "image/png", ImageBytes());
        builder.AddPart(Audio1, "audio/mpeg", AudioBytes());
        builder.AddPart(Ole1, Ooxml + "oleObject", OleBytes());
        builder.AddPart(Workbook1, Ooxml + "spreadsheetml.sheet", WorkbookBytes());

        // The end-of-central-directory search reads the last 64 KiB of the file, so these watched payloads must lie before that window: an unreferenced
        // part of 80,000 bytes at the end of the archive (PS2113, information) moves the window out of them.
        builder.AddPart("/ppt/padding/padding.bin", "application/octet-stream", Filler(80_000, 29));
        return builder;
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Records every byte range that was read from the streams over the package bytes, so a test can ask how many bytes of a payload were read.</summary>
    private sealed class ReadLog
    {
        private readonly Lock _gate = new();
        private readonly List<(long Start, long End)> _reads = [];

        public void Add(long start, int count)
        {
            if (count > 0)
            {
                lock (_gate)
                {
                    _reads.Add((start, start + count));
                }
            }
        }

        // The sum, over every read, of the bytes that lie inside the ranges.
        public long BytesIn(IEnumerable<(long Offset, long Length)> ranges)
        {
            long total = 0;
            lock (_gate)
            {
                foreach ((long offset, long length) in ranges)
                {
                    foreach ((long start, long end) in _reads)
                    {
                        long overlap = Math.Min(end, offset + length) - Math.Max(start, offset);
                        if (overlap > 0)
                        {
                            total += overlap;
                        }
                    }
                }
            }

            return total;
        }
    }

    private sealed class LogStream : Stream
    {
        private readonly MemoryStream _inner;
        private readonly ReadLog _log;

        public LogStream(byte[] bytes, ReadLog log)
        {
            _inner = new MemoryStream(bytes, writable: false);
            _log = log;
        }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long start = _inner.Position;
            int read = _inner.Read(buffer, offset, count);
            _log.Add(start, read);
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            long start = _inner.Position;
            int read = _inner.Read(buffer);
            _log.Add(start, read);
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
        }

        public override void Flush()
        {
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
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>A package built in memory, opened over a counting stream, with the operation, the blob store and the ranges that a loader would have.</summary>
    private sealed class Load : IDisposable
    {
        private readonly byte[] _bytes;
        private readonly Dictionary<string, (long Offset, long Length)> _payloads = new(StringComparer.Ordinal);
        private readonly bool _withRanges;
        private ZipPackageReader? _zip;

        public Load(OpcBuilder builder, string[] watchedItems, bool withRanges, CancellationToken cancellation = default)
        {
            var zip = builder.ToZipBuilder();
            ZipLayout layout = zip.BuildLayout();
            _bytes = layout.ToArray();
            for (int i = 0; i < zip.Entries.Count; i++)
            {
                string name = Encoding.UTF8.GetString(zip.Entries[i].NameBytes);
                if (Array.IndexOf(watchedItems, name) >= 0)
                {
                    _payloads.Add(name, (layout.Entries[i].DataOffset, layout.Entries[i].DataLength));
                }
            }

            _withRanges = withRanges;
            Log = new ReadLog();
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
            Blobs = new BlobStore();
            Package = OpcPackage.Open(new LogStream(_bytes, Log), PackageReadOptions.Default, Scope);
        }

        public ReadLog Log { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public OpcPackage Package { get; }

        public IEnumerable<(long Offset, long Length)> Watched => _payloads.Values;

        public PartGraph BuildGraph()
        {
            return PartGraph.Build(Package, Scope);
        }

        // The range of the payload of an item as the independent builder laid it out.
        public PartRange RangeOf(string itemName)
        {
            (long offset, long length) = _payloads[itemName];
            return new PartRange(offset, length);
        }

        public BinaryPartRegistrar NewRegistrar()
        {
            PackagePartRanges? ranges = null;
            if (_withRanges)
            {
                _zip ??= ZipPackageReader.Open(new LogStream(_bytes, Log), Scope);
                ranges = PackagePartRanges.FromZip(_zip, () => new LogStream(_bytes, Log));
            }

            return new BinaryPartRegistrar(Blobs, Scope, ranges);
        }

        public void Dispose()
        {
            Package.Dispose();
            _zip?.Dispose();
            Blobs.Dispose();
            Scope.Dispose();
        }
    }
}
