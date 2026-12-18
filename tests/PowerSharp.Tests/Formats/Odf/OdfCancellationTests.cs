// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of the cancellation points of ODF reading (T23.23.03, FR-ODP-455, FR-DIA-190, FR-DIA-192): a load that is cancelled in the middle of a
/// part stops within a bounded number of nodes and within 50 ms, a subdocument and a page look at the token before they start, a long text node
/// is copied in pieces that count, and the exception carries the caller's token. The documents are built by hand. A stream that fires the
/// cancellation when a chosen number of bytes was read (and counts what is read after it) tells how far the reader got after the signal: the bound
/// is a size written in the test (the 1,024 nodes of the checkpoint interval of the XML reader at 18 bytes at most, plus what the readers read
/// ahead, with a wide margin), not a number taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-455")]
public sealed class OdfCancellationTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string OfficeUri = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string DrawUri = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private const string Namespaces =
        " xmlns:office=\"" + OfficeUri + "\""
        + " xmlns:draw=\"" + DrawUri + "\""
        + " xmlns:xlink=\"http://www.w3.org/1999/xlink\""
        + " xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\""
        + " xmlns:x=\"urn:vendor:x\"";

    // What may be read after the signal, in bytes: the nodes of the checkpoint interval (1,024) at 18 bytes at most per node in the documents
    // below, which is 18 KB, and the read-ahead of the XML reader and of the stream, which is 16 KB at most, rounded up with a wide margin.
    private const int MaxBytesAfterSignal = 128 * 1024;

    // The time from the signal to the exception that the story asks for.
    private const int MaxMillisecondsAfterSignal = 50;

    /// <summary>A read-only stream over bytes that cancels a source when the position passes a trigger, and counts the bytes read after that.</summary>
    private sealed class TriggerStream : Stream
    {
        private readonly MemoryStream _inner;
        private readonly CancellationTokenSource _source;
        private readonly long _trigger;

        public TriggerStream(byte[] data, CancellationTokenSource source, long trigger)
        {
            _inner = new MemoryStream(data, writable: false);
            _source = source;
            _trigger = trigger;
        }

        public bool Fired { get; private set; }

        public long BytesAfterSignal { get; private set; }

        public long SignalTimestamp { get; private set; }

        public override bool CanRead => true;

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
            return Count(_inner.Read(buffer, offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            return Count(_inner.Read(buffer));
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
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private int Count(int read)
        {
            if (Fired)
            {
                BytesAfterSignal += read;
            }
            else if (_inner.Position >= _trigger)
            {
                Fired = true;
                SignalTimestamp = Stopwatch.GetTimestamp();
                _source.Cancel();
            }

            return read;
        }
    }

    /// <summary>A sink that cancels a source when the first diagnostic with a code arrives and counts the diagnostics with that code after it.</summary>
    private sealed class CancelOnCodeSink : IDiagnosticsSink
    {
        private readonly CancellationTokenSource _source;
        private readonly string _code;

        public CancelOnCodeSink(CancellationTokenSource source, string code)
        {
            _source = source;
            _code = code;
        }

        public bool Fired { get; private set; }

        public int AfterSignal { get; private set; }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            if (diagnostic.Code.Value == _code)
            {
                if (Fired)
                {
                    AfterSignal++;
                }
                else
                {
                    Fired = true;
                    _source.Cancel();
                }
            }

            return DiagnosticAction.Continue;
        }
    }

    private static byte[] Utf8(string text)
    {
        return new UTF8Encoding(false).GetBytes(text);
    }

    private static string Flat(string children)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<office:document" + Namespaces + " office:version=\"1.3\" office:mimetype=\"" + Presentation + "\">" + children + "</office:document>";
    }

    private static string Body(string pageChildren)
    {
        return "<office:body><office:presentation><draw:page draw:name=\"p\">" + pageChildren + "</draw:page></office:presentation></office:body>";
    }

    private static string Repeat(string unit, int count)
    {
        var builder = new StringBuilder(unit.Length * count);
        for (int i = 0; i < count; i++)
        {
            _ = builder.Append(unit);
        }

        return builder.ToString();
    }

    // ------------------------------------------------------------------ the helpers

    [TestMethod]
    public void NodeInterval_OfTheXmlReader_IsWithinTheRequirement()
    {
        // FR-ODP-455 asks for a look at least once per 10,000 XML nodes. The reader of chapter 06, through which every ODF part is read, looks every
        // CancellationCheckpoint.DefaultInterval nodes (FR-DIA-191), which the tests below show at work on whole parts.
        Assert.IsGreaterThan(0, CancellationCheckpoint.DefaultInterval);
        Assert.IsLessThan(10_001, CancellationCheckpoint.DefaultInterval);
    }

    [TestMethod]
    public void CheckPage_And_CheckSubdocument_ThrowForACancelledTokenAndOnlyThen()
    {
        using var source = new CancellationTokenSource();
        using var holder = new ScopeHolder(source.Token);

        OdpReader.CheckPage(holder.Scope);
        OdpReader.CheckSubdocument(holder.Scope);
        source.Cancel();

        OperationCanceledException page = Assert.Throws<OperationCanceledException>(() => OdpReader.CheckPage(holder.Scope));
        OperationCanceledException subdocument = Assert.Throws<OperationCanceledException>(() => OdpReader.CheckSubdocument(holder.Scope));
        Assert.AreEqual(source.Token, page.CancellationToken);
        Assert.AreEqual(source.Token, subdocument.CancellationToken);
    }

    [TestMethod]
    public void CreateTextCheckpoint_LooksAtTheTokenEveryIntervalPieces()
    {
        using var source = new CancellationTokenSource();
        using var holder = new ScopeHolder(source.Token);
        CancellationCheckpoint pieces = OdpReader.CreateTextCheckpoint(holder.Scope);
        source.Cancel();

        // The signals are looked at on the 16th tick: nothing happens before, and the exception comes at it.
        for (int i = 1; i < OdpReader.TextCheckpointInterval; i++)
        {
            pieces.Tick();
        }

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => pieces.Tick());
        Assert.AreEqual(source.Token, exception.CancellationToken);
    }

    private sealed class ScopeHolder : IDisposable
    {
        public ScopeHolder(CancellationToken cancellation, IDiagnosticsSink? sink = null)
        {
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()), cancellation: cancellation);
        }

        public OperationScope Scope { get; }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // ------------------------------------------------------------------ the flat reader

    [TestMethod]
    public void FlatRead_WithoutCancellation_ReadsALargeDocument()
    {
        // The control of the tests below: the same kind of document reads to its end when nobody cancels.
        byte[] data = Utf8(Flat(Body(Repeat("<text:p>x</text:p>", 20_000))));
        using var blobs = new BlobStore();
        using var holder = new ScopeHolder(CancellationToken.None);
        using var source = new MemoryStream(data);

        FlatOdfDocument document = FlatOdfReader.Read(source, blobs, holder.Scope);

        Assert.IsNotNull(document.CoreParts.Single(static p => p.Name == "content.xml"));
    }

    [TestMethod]
    public void FlatRead_TokenCancelledBeforeTheRead_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        using var blobs = new BlobStore();
        using var holder = new ScopeHolder(source.Token);
        using var input = new MemoryStream(Utf8(Flat(Body(string.Empty))));

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => FlatOdfReader.Read(input, blobs, holder.Scope));

        Assert.AreEqual(source.Token, exception.CancellationToken);
    }

    [TestMethod]
    [Requirement("FR-DIA-192")]
    public void FlatRead_CancelledInTheMiddleOfALargePart_StopsWithin50Milliseconds()
    {
        // 150,000 empty paragraphs of 9 bytes and one node each: 1.35 MB. The signal comes after about 300 KB.
        byte[] data = Utf8(Flat(Body(Repeat("<text:p/>", 150_000))));
        using var cancellation = new CancellationTokenSource();
        using var stream = new TriggerStream(data, cancellation, 300_000);
        using var blobs = new BlobStore();
        using var holder = new ScopeHolder(cancellation.Token);

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => FlatOdfReader.Read(stream, blobs, holder.Scope));
        long arrived = Stopwatch.GetTimestamp();

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsTrue(stream.Fired);
        Assert.IsLessThan(MaxBytesAfterSignal + 1, stream.BytesAfterSignal, "The reader read far more than the checkpoint interval allows after the signal.");
        Assert.IsGreaterThan(300_000 + MaxBytesAfterSignal, data.Length, "The test document is too short to tell.");
        Assert.IsLessThan(MaxMillisecondsAfterSignal, (long)Stopwatch.GetElapsedTime(stream.SignalTimestamp, arrived).TotalMilliseconds, "The exception took 50 ms or more after the signal.");
    }

    [TestMethod]
    public void FlatRead_CancelledInsideOneHugeTextNode_StopsWithinThePiecesOfTheCheckpoint()
    {
        // One text node of 3 MB is one node for the XML reader, so only the loop that copies it in pieces can see the signal.
        byte[] data = Utf8(Flat(Body("<text:p>" + new string('a', 3_000_000) + "</text:p>")));
        using var cancellation = new CancellationTokenSource();
        using var stream = new TriggerStream(data, cancellation, 600_000);
        using var blobs = new BlobStore();
        using var holder = new ScopeHolder(cancellation.Token);

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => FlatOdfReader.Read(stream, blobs, holder.Scope));
        long arrived = Stopwatch.GetTimestamp();

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsTrue(stream.Fired);
        Assert.IsLessThan(MaxBytesAfterSignal + 1, stream.BytesAfterSignal, "The reader copied far more of the text than the checkpoint interval allows after the signal.");
        Assert.IsLessThan(MaxMillisecondsAfterSignal, (long)Stopwatch.GetElapsedTime(stream.SignalTimestamp, arrived).TotalMilliseconds, "The exception took 50 ms or more after the signal.");
    }

    [TestMethod]
    public void FlatRead_CancelledBeforeAnInlineSubdocument_StopsAtTheSubdocument()
    {
        // The invalid base64 data raises PS0410 and the sink cancels there. Everything after it is a handful of nodes, far below the
        // interval of the XML reader, so only the look before the subdocument can stop the read.
        const string Subdocument = "<office:document office:mimetype=\"application/vnd.oasis.opendocument.chart\" office:version=\"1.3\"><office:body><office:chart/></office:body></office:document>";
        string content = "<draw:frame><draw:image><office:binary-data>@@@@</office:binary-data></draw:image></draw:frame>"
            + "<draw:frame><draw:object>" + Subdocument + "</draw:object></draw:frame>";
        using var cancellation = new CancellationTokenSource();
        var sink = new CancelOnCodeSink(cancellation, "PS0410");
        using var blobs = new BlobStore();
        using var holder = new ScopeHolder(cancellation.Token, sink);
        using var input = new MemoryStream(Utf8(Flat(Body(content))));

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => FlatOdfReader.Read(input, blobs, holder.Scope));

        Assert.IsTrue(sink.Fired, "The invalid base64 data was not reported, so the cancellation was not fired by it.");
        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
    }

    [TestMethod]
    public void FlatRead_WhenNotCancelled_ReadsTheSubdocumentOfTheSameDocument()
    {
        // The control of the test above: without the cancellation the same document reads, and the subdocument is found.
        const string Subdocument = "<office:document office:mimetype=\"application/vnd.oasis.opendocument.chart\" office:version=\"1.3\"><office:body><office:chart/></office:body></office:document>";
        string content = "<draw:frame><draw:image><office:binary-data>@@@@</office:binary-data></draw:image></draw:frame>"
            + "<draw:frame><draw:object>" + Subdocument + "</draw:object></draw:frame>";
        using var blobs = new BlobStore();
        using var holder = new ScopeHolder(CancellationToken.None);
        using var input = new MemoryStream(Utf8(Flat(Body(content))));

        FlatOdfDocument document = FlatOdfReader.Read(input, blobs, holder.Scope);

        Assert.HasCount(1, document.Subdocuments);
    }

    [TestMethod]
    [DataRow("QUJD", DisplayName = "valid base64 followed by comments")]
    [DataRow("@@@@", DisplayName = "invalid base64 followed by comments")]
    public void FlatRead_CancelledInsideBinaryDataWithManyComments_StopsPromptly(string start)
    {
        // The binary data holds 100,000 comments, which are nodes that never reach the decoder as text: the loop that steps over them, or
        // that skips the rest of damaged data, reads them through the XML reader, which counts them like every other node.
        string content = "<draw:frame><draw:image><office:binary-data>" + start + Repeat("<!--c-->", 100_000) + "QUJD</office:binary-data></draw:image></draw:frame>";
        byte[] data = Utf8(Flat(Body(content)));
        using var cancellation = new CancellationTokenSource();
        using var stream = new TriggerStream(data, cancellation, 200_000);
        using var blobs = new BlobStore();
        using var holder = new ScopeHolder(cancellation.Token);

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => FlatOdfReader.Read(stream, blobs, holder.Scope));
        long arrived = Stopwatch.GetTimestamp();

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsTrue(stream.Fired);
        Assert.IsLessThan(MaxBytesAfterSignal + 1, stream.BytesAfterSignal, "The reader stepped over far more comments than the checkpoint interval allows after the signal.");
        Assert.IsLessThan(MaxMillisecondsAfterSignal, (long)Stopwatch.GetElapsedTime(stream.SignalTimestamp, arrived).TotalMilliseconds, "The exception took 50 ms or more after the signal.");
    }

    // ------------------------------------------------------------------ the manifest

    [TestMethod]
    public void ManifestParse_CancelledInTheMiddleOfALongManifest_StopsAfterAtMostTheInterval()
    {
        // Every entry has a size that is not a number: PS2308 for each. The sink cancels at the first, and counts the others.
        var manifest = new StringBuilder();
        _ = manifest.Append("<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" manifest:version=\"1.3\">\n");
        _ = manifest.Append(" <manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + Presentation + "\"/>\n");
        for (int i = 0; i < 20_000; i++)
        {
            _ = manifest.Append(" <manifest:file-entry manifest:full-path=\"Pictures/p").Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(".png\" manifest:media-type=\"image/png\" manifest:size=\"x\"/>\n");
        }

        _ = manifest.Append("</manifest:manifest>");
        var builder = new ZipBuilder();
        builder.Add("mimetype", Utf8(Presentation));
        builder.Add("META-INF/manifest.xml", Utf8(manifest.ToString()));
        using var cancellation = new CancellationTokenSource();
        var sink = new CancelOnCodeSink(cancellation, "PS2308");
        using var holder = new ScopeHolder(cancellation.Token, sink);
        using var archive = new MemoryStream(builder.Build(), writable: false);
        using var zip = ZipPackageReader.Open(archive, holder.Scope);

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => ManifestReader.Parse(zip, holder.Scope));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsTrue(sink.Fired);

        // Each entry is two nodes (the entry and the white space after it), so the reader stops within 512 entries; 1,024 is the bound that
        // the interval allows even when an entry were a single node.
        Assert.IsLessThan(1_025, sink.AfterSignal, "The reader went on through far more entries than the checkpoint interval allows after the signal.");
    }

    // ------------------------------------------------------------------ the capture of foreign content

    [TestMethod]
    public void CaptureElement_CancelledInTheMiddleOfAHugeForeignElement_StopsPromptly()
    {
        // A foreign element of 150,000 empty children (6 bytes each, 900 KB). The signal comes after about 300 KB.
        string xml = "<office:document-content xmlns:office=\"" + OfficeUri + "\" xmlns:x=\"urn:vendor:x\"><x:big>" + Repeat("<x:i/>", 150_000) + "</x:big></office:document-content>";
        byte[] data = Utf8(xml);
        using var cancellation = new CancellationTokenSource();
        using var stream = new TriggerStream(data, cancellation, 300_000);
        using var holder = new ScopeHolder(cancellation.Token);
        var capture = new OdfPreservationCapture(holder.Scope, readExtensions: true, "content.xml");
        var node = new TestNode("page");
        using XmlReader reader = OdfXmlReaderFactory.Create(stream, holder.Scope, "content.xml");
        while (reader.Read() && reader.LocalName != "big")
        {
        }

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => capture.CaptureElement(reader, node, PreservedAnchor.PartLevel));
        long arrived = Stopwatch.GetTimestamp();

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsTrue(stream.Fired);
        Assert.IsLessThan(MaxBytesAfterSignal + 1, stream.BytesAfterSignal, "The capture read far more than the checkpoint interval allows after the signal.");
        Assert.IsLessThan(MaxMillisecondsAfterSignal, (long)Stopwatch.GetElapsedTime(stream.SignalTimestamp, arrived).TotalMilliseconds, "The exception took 50 ms or more after the signal.");
        Assert.IsEmpty(node.Preserved, "A cancelled capture must not leave a half payload on the node.");
    }
}
