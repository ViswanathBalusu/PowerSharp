// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.FileStructure;

/// <summary>Tests of <see cref="ObjectStreamReader"/> (T31.03.05): the header, <c>/Extends</c>, streams that are not allowed, the limit of <c>/N</c> and the cache.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-045")]
[Requirement("FR-IMP-503")]
public sealed class ObjectStreamReaderTests
{
    private const int First = 100;

    // Object streams at 1, 2, ... and objects from 100 on whose entry is index 0 of stream 1, unless an entry says something else.
    private static PdfObjectStore Store(PdfOpenContext context, ObjectStreamReader reader, params (string Entries, string Data)[] streams)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var locator = new Locator(streams.Length);
        for (int i = 0; i < streams.Length; i++)
        {
            locator.Offsets[i] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj << {streams[i].Entries} /Length {streams[i].Data.Length} >> stream\n{streams[i].Data}\nendstream endobj\n");
        }

        return new PdfObjectStore(Encoding.Latin1.GetBytes(text.ToString()), locator, context.Guard, context.Limits, context.Names, reader, cacheCapacity: 1);
    }

    private static string Read(PdfObjectStore store, int number)
    {
        return PdfOpenContext.Text(store.Resolve(new PdfReference(number, 0)));
    }

    [TestMethod]
    public void Objects_AreFoundByIndexAndByNumber()
    {
        var context = new PdfOpenContext();
        PdfObjectStore store = Store(context, new ObjectStreamReader(), ("/Type /ObjStm /N 3 /First 20", "100 0 101 3 102 8    12 (ab) << /A [1 2] >>"));

        Assert.AreEqual("12", Read(store, 100));
        Assert.AreEqual(0, context.Count("PS3104"));

        // Their entries have the index 0, which is object 100.
        Assert.AreEqual("<6162>", Read(store, 101));
        Assert.AreEqual("<</A [1 2]>>", Read(store, 102));
        Assert.AreEqual(2, context.Count("PS3104"));
        Assert.AreEqual(0, context.Count("PS3103"));
        Assert.AreEqual("null", Read(store, 103));
        Assert.AreEqual(1, context.Count("PS3103"));
    }

    [TestMethod]
    public void Extends_IsFollowedAndEnds()
    {
        var context = new PdfOpenContext();
        PdfObjectStore store = Store(
            context,
            new ObjectStreamReader(),
            ("/Type /ObjStm /N 1 /First 6 /Extends 2 0 R", "100 0 1"),
            ("/Type /ObjStm /N 1 /First 6 /Extends 3 0 R", "101 0 2"),
            ("/Type /ObjStm /N 1 /First 6 /Extends 1 0 R", "102 0 3"));

        Assert.AreEqual("3", Read(store, 102));
        Assert.AreEqual("2", Read(store, 101));
        Assert.AreEqual("null", Read(store, 103), "The chain is a loop.");
        Assert.AreEqual(1, context.Count("PS3103"));
    }

    [TestMethod]
    public void AVeryLongChain_IsCut()
    {
        var context = new PdfOpenContext();
        (string, string)[] streams = [.. Enumerable.Range(0, ObjectStreamReader.MaxExtends + 1)
            .Select(i => (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First 6 /Extends {i + 2} 0 R"), string.Create(CultureInfo.InvariantCulture, $"{First + i} 0 {i}")))];
        PdfObjectStore store = Store(context, new ObjectStreamReader(), streams);

        Assert.AreEqual("63", Read(store, First + ObjectStreamReader.MaxExtends - 1));
        Assert.AreEqual("null", Read(store, First + ObjectStreamReader.MaxExtends));
    }

    [TestMethod]
    public void Streams_AreRejected()
    {
        var context = new PdfOpenContext();
        PdfObjectStore store = Store(context, new ObjectStreamReader(), ("/Type /ObjStm /N 1 /First 6", "100 0 << /Length 1 >> stream\nx\nendstream"));

        Assert.AreEqual("null", Read(store, 100));
        Assert.AreEqual(1, context.Count("PS3103"));
    }

    [TestMethod]
    [DataRow("/Type /ObjStm /First 6", "100 0 1")]
    [DataRow("/Type /ObjStm /N -1 /First 6", "100 0 1")]
    [DataRow("/Type /ObjStm /N 1", "100 0 1")]
    [DataRow("/Type /ObjStm /N 1 /First -6", "100 0 1")]
    [DataRow("/Type /ObjStm /N 1 /First 60", "100 0 1")]
    [DataRow("/Type /ObjStm /N 1 /First 2147483648", "100 0 1")]
    [DataRow("/Type /ObjStm /N 1 /First 6", "100 9 1")]
    [DataRow("/Type /ObjStm /N 1 /First 7", "100 -1 1")]
    [DataRow("/Type /ObjStm /N 1 /First 6", "(100) 0 1")]
    [DataRow("/Type /Other /N 1 /First 6", "100 0 1")]
    [DataRow("/Type /ObjStm /N 1 /First 6 /Filter /Unknown", "100 0 1")]
    public void Damage_ReadsAsNull(string entries, string data)
    {
        var context = new PdfOpenContext();
        Assert.AreEqual("null", Read(Store(context, new ObjectStreamReader(), (entries, data)), 100));
        Assert.AreEqual(1, context.Count("PS3103"));
    }

    [TestMethod]
    public void AHeaderThatEndsEarly_KeepsWhatIsThere()
    {
        var context = new PdfOpenContext();
        PdfObjectStore store = Store(context, new ObjectStreamReader(), ("/Type /ObjStm /N 2147483647 /First 6", "100 0 1"));

        Assert.AreEqual("1", Read(store, 100));
        Assert.AreEqual(1, context.Count("PS3104"));
        Assert.AreEqual(1, context.Count("PS3119"));
    }

    [TestMethod]
    public void MoreObjectsThanTheLimit_AreIgnored()
    {
        var context = new PdfOpenContext(new PdfImportLimits { MaxObjectStreamObjects = 2 });
        PdfObjectStore store = Store(context, new ObjectStreamReader(), ("/Type /ObjStm /N 3 /First 18", "100 0 101 2 102 4 1 2 3"));

        Assert.AreEqual("2", Read(store, 101));
        Assert.AreEqual("null", Read(store, 102));
        Assert.AreEqual(1, context.Count("PS3119"));
    }

    [TestMethod]
    public void DecodedStreams_AreKeptWithinTheLimit()
    {
        (string, string)[] streams =
        [
            ("/Type /ObjStm /N 1 /First 6 /Extends 2 0 R", "100 0 1"),
            ("/Type /ObjStm /N 1 /First 6", "101 0 2"),
        ];
        var context = new PdfOpenContext();
        var large = new ObjectStreamReader();
        PdfObjectStore store = Store(context, large, streams);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual("1", Read(store, 100));
            Assert.AreEqual("2", Read(store, 101));
        }

        Assert.AreEqual(2, large.DecodeCount);
        Assert.AreEqual(2, large.CachedCount);

        // One stream fits: the first read needs both, and each later one what the read before replaced.
        var small = new ObjectStreamReader(cacheBytes: 20);
        store = Store(context, small, streams);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual("2", Read(store, 101));
            Assert.AreEqual("1", Read(store, 100));
        }

        Assert.AreEqual(7, small.DecodeCount);
        Assert.AreEqual(1, small.CachedCount);
        small.Clear();
        Assert.AreEqual(0, small.CachedCount);
    }

    private sealed class Locator(int streams) : IPdfObjectLocator
    {
        public long[] Offsets { get; } = new long[streams];

        public int Size => 1000;

        public PdfXrefEntry GetEntry(int objectNumber)
        {
            return objectNumber <= streams ? PdfXrefEntry.InUse(Offsets[objectNumber - 1], 0) : PdfXrefEntry.Compressed(1, 0);
        }
    }
}
