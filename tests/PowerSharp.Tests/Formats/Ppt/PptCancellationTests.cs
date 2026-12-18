// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of the cancellation points of the PPT reader and of the ZIP payload limits (T22.24.03, FR-PPT-433, FR-PPT-434): the record
/// reader looks at the signals once per 1,000 records, the persist object store once per persist object, and the ZIP payloads of the
/// format are opened by the OPC reader under the limits of the operation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-433")]
[Requirement("FR-PPT-434")]
public sealed class PptCancellationTests
{
    private const int Records = 5000;
    private const int ReactionBudgetMilliseconds = 50;

    private static ReadOnlySequence<byte> Atoms(int count)
    {
        var b = new SyntheticPpt.StreamBuilder();
        _ = b.Atoms(count);
        return new ReadOnlySequence<byte>(b.ToArray());
    }

    // ---- records ----

    [TestMethod]
    public void RecordWalk_CanceledAtRecord1500_StopsAtTheNextThousandWithinTheBudget()
    {
        using var cancellation = new CancellationTokenSource();
        using OperationScope scope = SyntheticPpt.Scope(out _, cancellation: cancellation.Token);
        var reader = new RecordReader(Atoms(Records), scope.Diagnostics, null, null, scope.CreateCheckpoint(RecordReader.CancellationInterval));
        Warm();

        int seen = 0;
        long canceledAt = 0;
        long stoppedAt = 0;
        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            foreach (RecordEntry record in reader.Root())
            {
                _ = record;
                seen++;
                if (seen == 1500)
                {
                    cancellation.Cancel();
                    canceledAt = Stopwatch.GetTimestamp();
                }
            }
        });
        stoppedAt = Stopwatch.GetTimestamp();

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsGreaterThanOrEqualTo(1500, seen);
        Assert.IsLessThan(1500 + RecordReader.CancellationInterval, seen, "the look happens at the 2,000th record at the latest");
        Assert.IsLessThan(ReactionBudgetMilliseconds, Stopwatch.GetElapsedTime(canceledAt, stoppedAt).TotalMilliseconds);
    }

    [TestMethod]
    public void RecordWalk_NotCanceled_ReadsEveryRecord()
    {
        using var cancellation = new CancellationTokenSource();
        using OperationScope scope = SyntheticPpt.Scope(out _, cancellation: cancellation.Token);
        var reader = new RecordReader(Atoms(Records), scope.Diagnostics, null, null, scope.CreateCheckpoint(RecordReader.CancellationInterval));

        int seen = 0;
        foreach (RecordEntry record in reader.Root())
        {
            _ = record;
            seen++;
        }

        Assert.AreEqual(Records, seen);
    }

    [TestMethod]
    public void RecordWalk_CanceledBeforeTheFirstRecord_StopsAtTheThousandth()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using OperationScope scope = SyntheticPpt.Scope(out _, cancellation: cancellation.Token);
        var reader = new RecordReader(Atoms(Records), scope.Diagnostics, null, null, scope.CreateCheckpoint(RecordReader.CancellationInterval));

        int seen = 0;
        _ = Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            foreach (RecordEntry record in reader.Root())
            {
                _ = record;
                seen++;
            }
        });

        Assert.AreEqual(RecordReader.CancellationInterval - 1, seen);
    }

    [TestMethod]
    public void RecordReader_WithoutACheckpoint_NeverLooksAtAnything()
    {
        var reader = new RecordReader(Atoms(Records), new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        int seen = 0;
        foreach (RecordEntry record in reader.Root())
        {
            _ = record;
            seen++;
        }

        Assert.AreEqual(Records, seen);
    }

    // ---- persist objects ----

    [TestMethod]
    public void PersistObjectStore_CanceledAfterOpen_StopsAtTheNextPersistObject()
    {
        SyntheticPpt.Document document = SyntheticPpt.Presentation(slides: 3);
        byte[] file = SyntheticPpt.Cfb(document.Stream, SyntheticPpt.CurrentUser(document.EditOffset));
        using var stream = new MemoryStream(file);
        using var cancellation = new CancellationTokenSource();
        using OperationScope scope = SyntheticPpt.Scope(out _, cancellation: cancellation.Token);
        var reader = PptReader.Open(stream, "deck.ppt", new PptLoadOptions(), scope);
        Assert.AreEqual(PersistLookupStatus.Found, reader.Store.TryGet(1, PersistObjectRecordKind.Document, out _));
        Warm();

        cancellation.Cancel();
        long start = Stopwatch.GetTimestamp();
        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(
            () => reader.Store.TryGet(2, PersistObjectRecordKind.Slide, out _));
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsLessThan(ReactionBudgetMilliseconds, elapsed.TotalMilliseconds);
    }

    [TestMethod]
    public void PptReaderOpen_CanceledBeforeTheLoad_ThrowsAndLeavesTheSourceOpen()
    {
        SyntheticPpt.Document document = SyntheticPpt.Presentation(slides: 3);
        byte[] file = SyntheticPpt.Cfb(document.Stream, SyntheticPpt.CurrentUser(document.EditOffset));
        using var stream = new MemoryStream(file);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using OperationScope scope = SyntheticPpt.Scope(out _, cancellation: cancellation.Token);

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => PptReader.Open(stream, "deck.ppt", new PptLoadOptions(), scope));

        Assert.IsTrue(stream.CanRead, "the source belongs to the caller");
    }

    // ---- ZIP payloads ----

    [TestMethod]
    public void OpenZipPayload_ReadsASmallPackageThroughTheOpcReader()
    {
        byte[] payload = Zip(("[Content_Types].xml", ContentTypes), ("data/a.xml", "<a/>"));
        using OperationScope scope = SyntheticPpt.Scope(out _);

        OpcPackage package = PptReader.OpenZipPayload(payload, scope);

        Assert.IsNotNull(package);
    }

    [TestMethod]
    public void OpenZipPayload_MoreEntriesThanTheLimit_ThrowsTheLimitOfTheOperation()
    {
        byte[] payload = Zip(("[Content_Types].xml", ContentTypes), ("data/a.xml", "<a/>"), ("data/b.xml", "<b/>"), ("data/c.xml", "<c/>"));
        ResourceLimits limits = ResourceLimits.Server with { MaxPackageEntries = 2 };
        using OperationScope scope = SyntheticPpt.Scope(out _, limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => PptReader.OpenZipPayload(payload, scope));

        Assert.AreEqual(LimitIds.MaxPackageEntries, exception.LimitId);
    }

    [TestMethod]
    public void OpenZipPayload_EntryLargerThanTheLimit_ThrowsTheLimitOfTheOperation()
    {
        byte[] payload = Zip(("[Content_Types].xml", ContentTypes), ("data/big.xml", new string('x', 100_000)));
        ResourceLimits limits = ResourceLimits.Server with { MaxEntryUncompressedBytes = 10_000 };
        using OperationScope scope = SyntheticPpt.Scope(out _, limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            OpcPackage package = PptReader.OpenZipPayload(payload, scope);
            foreach (OpcPart part in package.Parts)
            {
                using Stream content = part.OpenRead();
                content.CopyTo(Stream.Null);
            }
        });

        Assert.AreEqual(LimitIds.MaxEntryUncompressedBytes, exception.LimitId);
    }

    private const string ContentTypes =
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>";

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string content) in entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                using Stream stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        return output.ToArray();
    }

    // A walk of its own, so that the first run of the code under test does not pay for the JIT inside the time that is measured.
    private static void Warm()
    {
        using OperationScope scope = SyntheticPpt.Scope(out _);
        var reader = new RecordReader(Atoms(2100), scope.Diagnostics, null, null, scope.CreateCheckpoint(RecordReader.CancellationInterval));
        foreach (RecordEntry record in reader.Root())
        {
            _ = record;
        }

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            _ = cancellation.Token.IsCancellationRequested;
            cancellation.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException)
        {
            // The throw path is compiled now.
        }
    }
}
