// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Syntax;

/// <summary>
/// Tests of <see cref="PdfObjectStore"/> (T31.02.05, FR-IMP-028, FR-IMP-029, FR-IMP-031): lazy loading, the bounded cache, null resolution of references
/// that lead nowhere and cycle detection. The files are assembled from object texts by the tests, which record each object's offset as they append it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-028")]
[Requirement("FR-IMP-029")]
[Requirement("FR-IMP-031")]
public sealed class PdfObjectStoreTests
{
    private static readonly DiagnosticCode s_ps3102 = DiagnosticCode.Parse("PS3102", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3103 = DiagnosticCode.Parse("PS3103", CultureInfo.InvariantCulture);

    private ImportDiagnosticAggregator _aggregator = null!;
    private LimitGuard _guard = null!;

    [TestInitialize]
    public void Initialize()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        _aggregator = new ImportDiagnosticAggregator(reporter, "test");
        _guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = _aggregator };
    }

    private int Missing => _aggregator.GetCount(s_ps3103);

    private static PdfReference Ref(int objectNumber, int generation = 0)
    {
        return new PdfReference(objectNumber, generation);
    }

    private PdfObjectStore Store(TestFile file, int cacheCapacity = PdfObjectStore.DefaultCacheCapacity, PdfImportLimits? limits = null, IPdfObjectStreamSource? objectStreams = null)
    {
        return new PdfObjectStore(file.Bytes, file, _guard, limits, objectStreams: objectStreams, cacheCapacity: cacheCapacity);
    }

    // ------------------------------------------------------------------ lazy loading and the cache (FR-IMP-028)

    [TestMethod]
    public void Streams_KnowTheirReference()
    {
        // Forms that paint themselves are found by it, and images that are used again.
        PdfObjectStore store = Store(new TestFile().Add(1, "<< /Length 1 >>\nstream\nx\nendstream"));
        Assert.AreEqual(Ref(1), store.Resolve(Ref(1)).AsStream()!.Reference);
    }

    [TestMethod]
    public void Objects_AreParsedOnFirstReferenceOnly()
    {
        TestFile file = new TestFile()
            .Add(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .Add(2, "<< /Type /Pages /Count 0 >>")
            .Add(3, "(unused)");
        PdfObjectStore store = Store(file);

        Assert.AreEqual(0L, store.LoadCount);
        PdfDictionary catalog = store.Resolve(Ref(1)).AsDictionary()!;
        Assert.AreEqual(1L, store.LoadCount);
        Assert.IsFalse(store.IsCached(2, 0));

        // The reference inside the catalog stays a reference until it is resolved.
        Assert.AreEqual(Ref(2), catalog.Get("Pages"u8));
        PdfDictionary pages = store.Resolve(catalog.Get("Pages"u8)).AsDictionary()!;
        Assert.AreEqual(0L, pages.Get("Count"u8)!.AsInteger());
        Assert.AreEqual(2L, store.LoadCount);

        // A second reference is served from the cache, as the same object.
        Assert.AreSame(catalog, store.Resolve(Ref(1)));
        Assert.AreEqual(2L, store.LoadCount);
        Assert.AreEqual(2, store.CachedCount);
        Assert.IsFalse(store.IsCached(3, 0));
        Assert.AreEqual(0, Missing);
    }

    [TestMethod]
    public void Cache_EvictsTheLeastRecentlyUsedObject()
    {
        TestFile file = new TestFile().Add(1, "1").Add(2, "2").Add(3, "3");
        PdfObjectStore store = Store(file, cacheCapacity: 2);

        _ = store.Resolve(Ref(1));
        _ = store.Resolve(Ref(2));
        _ = store.Resolve(Ref(1));
        _ = store.Resolve(Ref(3));

        // 2 was used least recently when 3 came in.
        Assert.AreEqual(2, store.CachedCount);
        Assert.IsTrue(store.IsCached(1, 0));
        Assert.IsFalse(store.IsCached(2, 0));
        Assert.IsTrue(store.IsCached(3, 0));
        Assert.AreEqual(3L, store.LoadCount);

        // An evicted object is parsed again, with the same value.
        Assert.AreEqual(2L, store.Resolve(Ref(2)).AsInteger());
        Assert.AreEqual(4L, store.LoadCount);
        Assert.IsFalse(store.IsCached(1, 0));
    }

    [TestMethod]
    public void Resolve_PassesDirectValuesThrough()
    {
        PdfObjectStore store = Store(new TestFile().Add(1, "7"));
        var value = new PdfInteger(5);

        Assert.AreSame(value, store.Resolve(value));
        Assert.AreSame(PdfNull.Instance, store.Resolve((PdfObject?)null));
        Assert.AreEqual(7L, store.Resolve((PdfObject)Ref(1)).AsInteger());
        Assert.AreEqual(1L, store.LoadCount);
    }

    [TestMethod]
    public void MaxObjects_ThrowsWhenLoadsExceedIt()
    {
        TestFile file = new TestFile().Add(1, "1").Add(2, "2").Add(3, "3");
        PdfObjectStore store = Store(file, limits: new PdfImportLimits { MaxObjects = 2 });

        _ = store.Resolve(Ref(1));
        _ = store.Resolve(Ref(2));
        _ = store.Resolve(Ref(1));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => store.Resolve(Ref(3)));
        Assert.AreEqual("PdfImportLimits.MaxObjects", exception.LimitId.Name);
    }

    // ------------------------------------------------------------------ streams (FR-IMP-031)

    [TestMethod]
    public void Streams_KeepTheirDataAsARangeOfTheFile()
    {
        TestFile file = new TestFile()
            .Add(1, "<< /Length 2 0 R >>\nstream\nHello\nendstream")
            .Add(2, "5");
        PdfObjectStore store = Store(file);

        PdfStream stream = store.Resolve(Ref(1)).AsStream()!;

        // The data starts after "1 0 obj\n<< /Length 2 0 R >>\nstream\n" at the offset of object 1.
        long expectedOffset = file.OffsetOf(1) + "1 0 obj\n<< /Length 2 0 R >>\nstream\n".Length;
        Assert.AreEqual(expectedOffset, stream.DataOffset);
        Assert.AreEqual(5L, stream.DataLength);
        ReadOnlyMemory<byte> data = store.GetEncodedData(stream);
        CollectionAssert.AreEqual("Hello"u8.ToArray(), data.ToArray());
        Assert.IsTrue(store.Data.Span.Overlaps(data.Span), "The data is a range of the file, not a copy.");

        // The indirect length was loaded to parse the stream.
        Assert.AreEqual(2L, store.LoadCount);
        Assert.IsTrue(store.IsCached(2, 0));
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3102));
    }

    [TestMethod]
    public void GetEncodedData_CutsRangesToTheFile()
    {
        PdfObjectStore store = Store(new TestFile().Add(1, "1"));
        int length = store.Data.Length;

        Assert.AreEqual(0, store.GetEncodedData(new PdfStream(PdfDictionary.Empty, length + 10, 4)).Length);
        Assert.AreEqual(2, store.GetEncodedData(new PdfStream(PdfDictionary.Empty, length - 2, 100)).Length);
    }

    // ------------------------------------------------------------------ references that lead nowhere (FR-IMP-028)

    [TestMethod]
    public void FreeMissingAndOutOfRangeReferences_ResolveToNull()
    {
        TestFile file = new TestFile(size: 10).Add(1, "1").Free(2);
        PdfObjectStore store = Store(file);

        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(2)));
        Assert.AreEqual(1, Missing);
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(5)));
        Assert.AreEqual(2, Missing);
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(10)));
        Assert.AreEqual(3, Missing);
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(0)));
        Assert.AreEqual(4, Missing);
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(int.MaxValue)));
        Assert.AreEqual(5, Missing);
        Assert.AreEqual(0L, store.LoadCount);
    }

    [TestMethod]
    public void WrongGeneration_ResolvesToNull()
    {
        TestFile file = new TestFile().Add(1, "1", generation: 2);
        PdfObjectStore store = Store(file);

        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(1, 0)));
        Assert.AreEqual(1, Missing);
        Assert.AreEqual(1L, store.Resolve(Ref(1, 2)).AsInteger());
        Assert.AreEqual(1, Missing);
    }

    [TestMethod]
    public void OffsetBeyondTheFile_ResolvesToNull()
    {
        TestFile file = new TestFile().Add(1, "1");
        file.SetEntry(2, PdfXrefEntry.InUse(1_000_000, 0));
        PdfObjectStore store = Store(file);

        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(2)));
        Assert.AreEqual(1, Missing);
    }

    [TestMethod]
    public void OffsetOfAnotherObject_ResolvesToNullUnlessRelocated()
    {
        TestFile file = new TestFile().Add(1, "11").Add(2, "22");

        // Object 2's entry points at object 1.
        file.SetEntry(2, PdfXrefEntry.InUse(file.OffsetOf(1), 0));
        PdfObjectStore store = Store(file);
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(2)));
        Assert.AreEqual(1, Missing);

        // With a relocation the right object is read.
        file.Relocations[2] = PdfXrefEntry.InUse(file.OffsetOf(2), 0);
        PdfObjectStore relocating = Store(file);
        Assert.AreEqual(22L, relocating.Resolve(Ref(2)).AsInteger());
        Assert.AreEqual(1, Missing);
        Assert.AreEqual(2L, relocating.LoadCount);
    }

    [TestMethod]
    public void OffsetWithoutAnObject_ResolvesToNull()
    {
        TestFile file = new TestFile().Add(1, "<< /A 1 >>");
        file.SetEntry(2, PdfXrefEntry.InUse(file.OffsetOf(1) + 8, 0));
        PdfObjectStore store = Store(file);

        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(2)));
        Assert.AreEqual(1, Missing);
    }

    // ------------------------------------------------------------------ chains and cycles (FR-IMP-029)

    [TestMethod]
    public void ReferenceChains_AreFollowedToTheValue()
    {
        TestFile file = new TestFile().Add(1, "2 0 R").Add(2, "3 0 R").Add(3, "42");
        PdfObjectStore store = Store(file);

        Assert.AreEqual(42L, store.Resolve(Ref(1)).AsInteger());
        Assert.AreEqual(3L, store.LoadCount);
        Assert.AreEqual(0, Missing);
    }

    [TestMethod]
    public void LongReferenceChain_IsFollowedWithoutRecursion()
    {
        const int Count = 50_000;
        var file = new TestFile(size: Count + 1);
        for (int i = 1; i < Count; i++)
        {
            _ = file.Add(i, (i + 1).ToString(CultureInfo.InvariantCulture) + " 0 R");
        }

        _ = file.Add(Count, "(end)");
        PdfObjectStore store = Store(file, cacheCapacity: 16);

        PdfString end = store.Resolve(Ref(1)).AsString()!;
        CollectionAssert.AreEqual("end"u8.ToArray(), end.ToArray());
        Assert.AreEqual((long)Count, store.LoadCount);
        Assert.AreEqual(16, store.CachedCount);
    }

    [TestMethod]
    public void ReferenceCycles_ResolveToNull()
    {
        TestFile file = new TestFile().Add(1, "2 0 R").Add(2, "3 0 R").Add(3, "1 0 R").Add(4, "4 0 R");
        PdfObjectStore store = Store(file);

        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(1)));
        Assert.AreEqual(1, Missing);
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(2)));
        Assert.AreEqual(2, Missing);

        // An object that refers to itself.
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(4)));
        Assert.AreEqual(3, Missing);
    }

    [TestMethod]
    public void StreamWhoseLengthIsItself_IsReadByFindingEndstream()
    {
        TestFile file = new TestFile().Add(1, "<< /Length 1 0 R >>\nstream\nabc\nendstream");
        PdfObjectStore store = Store(file);

        PdfStream stream = store.Resolve(Ref(1)).AsStream()!;

        CollectionAssert.AreEqual("abc"u8.ToArray(), store.GetEncodedData(stream).ToArray());
        Assert.AreEqual(1, Missing);
        Assert.AreEqual(1, _aggregator.GetCount(s_ps3102));

        // The result depended on the cycle, so it is not cached: the next reference reads the object again.
        Assert.IsFalse(store.IsCached(1, 0));
        _ = store.Resolve(Ref(1));
        Assert.AreEqual(2L, store.LoadCount);
    }

    [TestMethod]
    public void StreamsWhoseLengthsReferToEachOther_AreReadByFindingEndstream()
    {
        TestFile file = new TestFile()
            .Add(1, "<< /Length 2 0 R >>\nstream\nfirst\nendstream")
            .Add(2, "<< /Length 1 0 R >>\nstream\nsecond!\nendstream");
        PdfObjectStore store = Store(file);

        PdfStream first = store.Resolve(Ref(1)).AsStream()!;
        PdfStream second = store.Resolve(Ref(2)).AsStream()!;

        CollectionAssert.AreEqual("first"u8.ToArray(), store.GetEncodedData(first).ToArray());
        CollectionAssert.AreEqual("second!"u8.ToArray(), store.GetEncodedData(second).ToArray());
        Assert.IsTrue(Missing >= 1);
    }

    [TestMethod]
    public void CachedValues_DoNotDependOnTheOrderOfResolution()
    {
        // Object 2's length is object 1, a stream whose length is object 2: from either side, the inner load meets the outer one.
        TestFile file = new TestFile()
            .Add(1, "<< /Length 2 0 R >>\nstream\nxy\nendstream")
            .Add(2, "<< /Length 1 0 R >>\nstream\nuvw\nendstream")
            .Add(3, "<< /Length 4 0 R >>\nstream\nok\nendstream")
            .Add(4, "2");
        PdfObjectStore forward = Store(file);
        PdfObjectStore backward = Store(file, cacheCapacity: 1);

        string[] one = [Describe(forward, 1), Describe(forward, 2), Describe(forward, 3)];
        string[] other = [Describe(backward, 3), Describe(backward, 2), Describe(backward, 1)];
        Array.Reverse(other);

        CollectionAssert.AreEqual(one, other);
        Assert.AreEqual("stream xy", one[0]);
        Assert.AreEqual("stream uvw", one[1]);
        Assert.AreEqual("stream ok", one[2]);
    }

    private static string Describe(PdfObjectStore store, int objectNumber)
    {
        PdfObject value = store.Resolve(Ref(objectNumber));
        return value is PdfStream stream ? "stream " + Encoding.Latin1.GetString(store.GetEncodedData(stream).Span) : value.ToString()!;
    }

    // ------------------------------------------------------------------ object streams

    [TestMethod]
    public void CompressedObjects_AreReadFromTheirObjectStream()
    {
        TestFile file = new TestFile().Add(5, "<< /Type /ObjStm /N 2 /First 0 /Length 3 >>\nstream\nabc\nendstream");
        file.SetEntry(6, PdfXrefEntry.Compressed(5, 0));
        file.SetEntry(7, PdfXrefEntry.Compressed(5, 1));
        var source = new FakeObjectStreams { [(5, 0)] = new PdfInteger(60), [(5, 1)] = new PdfInteger(70) };
        PdfObjectStore store = Store(file, objectStreams: source);

        Assert.AreEqual(60L, store.Resolve(Ref(6)).AsInteger());
        Assert.AreEqual(70L, store.Resolve(Ref(7)).AsInteger());
        Assert.AreEqual(60L, store.Resolve(Ref(6)).AsInteger());

        // The object stream was parsed once and each compressed object read once.
        Assert.AreEqual(3L, store.LoadCount);
        Assert.AreEqual(2, source.Calls.Count);
        Assert.AreEqual("abc", source.Data[0]);
        Assert.AreEqual((5, 0, 6), source.Calls[0]);
        Assert.AreEqual((5, 1, 7), source.Calls[1]);
        Assert.AreEqual(0, Missing);
    }

    [TestMethod]
    public void CompressedObjects_ResolveToNullWhenTheyCannotBeRead()
    {
        TestFile file = new TestFile(size: 20)
            .Add(5, "<< /Type /ObjStm /N 1 /First 0 /Length 1 >>\nstream\na\nendstream")
            .Add(9, "<< /NotAStream true >>");
        file.SetEntry(6, PdfXrefEntry.Compressed(5, 0));
        file.SetEntry(7, PdfXrefEntry.Compressed(9, 0));
        file.SetEntry(8, PdfXrefEntry.Compressed(6, 0));
        file.SetEntry(10, PdfXrefEntry.Compressed(5, 1));
        file.SetEntry(11, PdfXrefEntry.Compressed(11, 0));
        file.SetEntry(12, PdfXrefEntry.Compressed(30, 0));
        var source = new FakeObjectStreams
        {
            [(5, 0)] = new PdfInteger(1),
            [(5, 1)] = new PdfStream(PdfDictionary.Empty, 0, 0),
        };

        // Without a reader of object streams.
        Assert.AreSame(PdfNull.Instance, Store(file).Resolve(Ref(6)));
        Assert.AreEqual(1, Missing);

        PdfObjectStore store = Store(file, objectStreams: source);
        int missing = Missing;

        // A compressed object has generation 0.
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(6, 1)));
        Assert.AreEqual(++missing, Missing);

        // The container is not a stream; is itself compressed; is the object itself; is out of range.
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(7)));
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(8)));
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(11)));
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(12)));
        Assert.AreEqual(missing + 4, Missing);

        // A stream inside an object stream is rejected (FR-IMP-045).
        Assert.AreSame(PdfNull.Instance, store.Resolve(Ref(10)));
        Assert.AreEqual(missing + 5, Missing);

        // The source was only asked for the stream at index 1.
        Assert.AreEqual(1, source.Calls.Count);
        Assert.AreEqual(1L, store.Resolve(Ref(6)).AsInteger());
    }

    [TestMethod]
    public void NestedLoads_AreBounded()
    {
        // Each compressed object's reader resolves the next compressed object, as an /Extends chain or an indirect /N could: the nesting stops at the bound.
        const int Count = 100;
        TestFile file = new TestFile(size: Count + 2).Add(1, "<< /Length 0 >>\nstream\n\nendstream");
        for (int i = 2; i <= Count + 1; i++)
        {
            file.SetEntry(i, PdfXrefEntry.Compressed(1, i));
        }

        var source = new ChainingObjectStreams(Count + 1);
        PdfObjectStore store = Store(file, objectStreams: source);

        PdfObject value = store.Resolve(Ref(2));

        Assert.IsTrue(source.MaxDepth <= PdfObjectStore.MaxLoadNesting, "Depth " + source.MaxDepth.ToString(CultureInfo.InvariantCulture));
        Assert.IsTrue(value is PdfInteger);
        Assert.IsTrue(Missing >= 1);

        // Results that met the bound are not cached; the deepest object resolved on its own is.
        Assert.IsFalse(store.IsCached(2, 0));
        Assert.AreEqual((long)(Count + 1), store.Resolve(Ref(Count + 1)).AsInteger());
        Assert.IsTrue(store.IsCached(Count + 1, 0));
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void Constructor_RejectsInvalidArguments()
    {
        var file = new TestFile();
        Assert.ThrowsExactly<ArgumentNullException>(() => new PdfObjectStore(file.Bytes, null!, _guard));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PdfObjectStore(file.Bytes, file, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfObjectStore(file.Bytes, file, _guard, cacheCapacity: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfXrefEntry.InUse(-1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfXrefEntry.Compressed(1, -1));
        Assert.AreEqual(PdfXrefEntryKind.Free, PdfXrefEntry.Free.Kind);
    }

    /// <summary>A file built object by object, with the cross-reference entries recorded as the objects are appended.</summary>
    private sealed class TestFile(int size = 0) : IPdfObjectLocator
    {
        private readonly StringBuilder _text = new("%PDF-2.0\n");
        private readonly Dictionary<int, PdfXrefEntry> _entries = [];
        private readonly Dictionary<int, long> _offsets = [];
        private readonly int _size = size;
        private int _highest;
        private byte[]? _bytes;

        public Dictionary<int, PdfXrefEntry> Relocations { get; } = [];

        public int Size => Math.Max(_size, _highest + 1);

        public ReadOnlyMemory<byte> Bytes => _bytes ??= Encoding.Latin1.GetBytes(_text.ToString());

        public TestFile Add(int objectNumber, string body, int generation = 0)
        {
            long offset = _text.Length;
            _ = _text.Append(objectNumber.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(generation.ToString(CultureInfo.InvariantCulture))
                .Append(" obj\n").Append(body).Append("\nendobj\n");
            _offsets[objectNumber] = offset;
            _bytes = null;
            SetEntry(objectNumber, PdfXrefEntry.InUse(offset, generation));
            return this;
        }

        public TestFile Free(int objectNumber)
        {
            SetEntry(objectNumber, PdfXrefEntry.Free);
            return this;
        }

        public void SetEntry(int objectNumber, PdfXrefEntry entry)
        {
            _entries[objectNumber] = entry;
            _highest = Math.Max(_highest, objectNumber);
        }

        public long OffsetOf(int objectNumber)
        {
            return _offsets[objectNumber];
        }

        public PdfXrefEntry GetEntry(int objectNumber)
        {
            return _entries.GetValueOrDefault(objectNumber);
        }

        public bool TryRelocate(PdfReference reference, out PdfXrefEntry entry)
        {
            return Relocations.TryGetValue(reference.ObjectNumber, out entry);
        }
    }

    /// <summary>Object streams whose objects are given by the test, recording each request.</summary>
    private sealed class FakeObjectStreams : Dictionary<(int Container, int Index), PdfObject>, IPdfObjectStreamSource
    {
        public List<(int Container, int Index, int ObjectNumber)> Calls { get; } = [];

        public List<string> Data { get; } = [];

        public PdfObject? ReadObject(PdfObjectStore store, PdfStream container, int containerNumber, int index, int objectNumber)
        {
            Calls.Add((containerNumber, index, objectNumber));
            Data.Add(Encoding.Latin1.GetString(store.GetEncodedData(container).Span));
            return TryGetValue((containerNumber, index), out PdfObject? value) ? value : null;
        }
    }

    /// <summary>Object streams in which object N is read by resolving object N + 1 first; the last object is its own number.</summary>
    private sealed class ChainingObjectStreams(int last) : IPdfObjectStreamSource
    {
        private int _depth;

        public int MaxDepth { get; private set; }

        public PdfObject? ReadObject(PdfObjectStore store, PdfStream container, int containerNumber, int index, int objectNumber)
        {
            _depth++;
            MaxDepth = Math.Max(MaxDepth, _depth);
            try
            {
                if (objectNumber == last)
                {
                    return new PdfInteger(objectNumber);
                }

                PdfObject next = store.Resolve(new PdfReference(objectNumber + 1, 0));
                return next is PdfInteger ? next : new PdfInteger(-objectNumber);
            }
            finally
            {
                _depth--;
            }
        }
    }
}
