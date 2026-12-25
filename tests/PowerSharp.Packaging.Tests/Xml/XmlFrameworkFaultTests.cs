// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>
/// Tests that a framework exception raised inside the framework XML reader while it reads a damaged part (an <see cref="ArgumentException"/>
/// from its encoding switch, a <see cref="DecoderFallbackException"/>) reaches the consumer as the <see cref="XmlException"/> of malformed
/// XML, as the safe reader stack promises (spec 06 section 6.15, FR-PKG-441), found by the <c>mce</c> fuzz target.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-441")]
public sealed class XmlFrameworkFaultTests
{
    private const string PartName = "/ppt/slides/slide1.xml";

    // The input of the mce fuzz target at seed 3 (1,018 bytes): a very long XML declaration with the encoding ISO-8859-1, whose version value
    // holds the same word hundreds of times, followed by a small document with bytes that are invalid in UTF-8. The framework reader failed on it
    // with ArgumentOutOfRangeException ("count" is -24) from Buffer.BlockCopy in XmlTextReaderImpl.SwitchEncoding.
    private static readonly byte[] s_fuzzFinding = Convert.FromBase64String(
        "PD94bWwgdmVyc2lvbj0iMS4wgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAg" +
        "Y29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAg" +
        "Y29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAg" +
        "Y29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY28gY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNv" +
        "bYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNv" +
        "bYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNv" +
        "bYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNv" +
        "bYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNv" +
        "bYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNv" +
        "bYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNv" +
        "bYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNvbYAgY29tgCBjb22AIGNv" +
        "bYAgY29tgCBjb22AIGNvbYAgY29tgCBjb20iIGVuY29kaW5nPSJJU08tODg1OS0xIj8+PHJvb3Q+PHBsYWluPiAAAQAALTFlMzA5" +
        "IjIxNjAwMDAwIiBhPSIxIjl0ZXh0PCEtLcCAIGNvbW1lbnQgLS0+PCFbQ0RBVEFbeCA8IHldXT48P3htbC1zdHlsZXNoZWV0IGhy" +
        "ZWY9ImEuY3NzIiB0eXBlPSJ0ZXh0L2NzcyI/PjwvcGxhaW4+PC9yb290Pg==");

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static void ReadToEnd(XmlReader reader)
    {
        while (reader.Read())
        {
            _ = reader.NodeType;
        }
    }

    [TestMethod]
    public void Read_TheFuzzFindingOfTheMceTarget_EndsInAnXmlExceptionAndNeverAFrameworkException()
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream(s_fuzzFinding, writable: false);
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);

        XmlException exception = Assert.ThrowsExactly<XmlException>(() => ReadToEnd(reader));

        Assert.IsNotNull(exception.InnerException);
    }

    // The framework reader accepts the prefix xmlns, and the framework writer that ReadOuterXml copies with does not (found by the inkml fuzz target).
    [TestMethod]
    [DataRow("<xmlns:x/>")]
    [DataRow("<a><xmlns:x>text</xmlns:x></a>")]
    [DataRow("<a xmlns:p=\"http://www.w3.org/2000/xmlns/\"/>")]
    public void ReadOuterXml_OfAReservedName_EndsInAnXmlException(string element)
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<root>" + element + "</root>"), writable: false);
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);

        _ = Assert.ThrowsExactly<XmlException>(() =>
        {
            _ = reader.Read();
            _ = reader.Read();
            _ = reader.ReadOuterXml();
        });
    }

    [TestMethod]
    public void ReadOuterXml_OfAnOrdinaryElement_IsTheElement()
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream("<root><a b=\"1\"><c/></a><d/></root>"u8.ToArray(), writable: false);
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);
        _ = reader.Read();
        _ = reader.Read();

        Assert.AreEqual("<a b=\"1\"><c /></a>", reader.ReadOuterXml());
        Assert.AreEqual("d", reader.LocalName);
    }

    [TestMethod]
    public void Read_TheFuzzFindingOfTheMceTarget_ThroughTheMarkupCompatibilityReader_EndsInAnXmlException()
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream(s_fuzzFinding, writable: false);
        using var reader = new MceXmlReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName), scope, PartName);

        _ = Assert.ThrowsExactly<XmlException>(() => ReadToEnd(reader));
    }

    [TestMethod]
    public void Read_AnArgumentExceptionFromTheFrameworkReader_IsAnXmlExceptionWithTheCauseAndThePartName()
    {
        using OperationScope scope = NewScope();
        using var stream = new FaultingStream(LongDocument(), 1100, static () => new ArgumentOutOfRangeException("count", -24, "count is negative."));
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);

        XmlException exception = Assert.ThrowsExactly<XmlException>(() => ReadToEnd(reader));

        Assert.IsInstanceOfType<ArgumentOutOfRangeException>(exception.InnerException);
        Assert.Contains(PartName, exception.Message, StringComparison.Ordinal);
        Assert.Contains("ArgumentOutOfRangeException", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Read_ADecoderFallbackExceptionFromTheFrameworkReader_IsAnXmlException()
    {
        using OperationScope scope = NewScope();
        using var stream = new FaultingStream(LongDocument(), 1100, static () => new DecoderFallbackException("Unable to translate bytes."));
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);

        XmlException exception = Assert.ThrowsExactly<XmlException>(() => ReadToEnd(reader));

        Assert.IsInstanceOfType<DecoderFallbackException>(exception.InnerException);
    }

    [TestMethod]
    public void Read_AnXmlExceptionOfTheFrameworkReader_PassesAsItIs()
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<a><b></a>"), writable: false);
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);

        XmlException exception = Assert.ThrowsExactly<XmlException>(() => ReadToEnd(reader));

        Assert.IsNull(exception.InnerException);
    }

    [TestMethod]
    public void Read_AnExceptionThatIsNotAFrameworkReaderFault_IsNotTakenForADamagedPart()
    {
        using OperationScope scope = NewScope();
        using var stream = new FaultingStream(LongDocument(), 1100, static () => new InvalidOperationException("a defect of the stream"));
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReadToEnd(reader));
    }

    [TestMethod]
    public void ReadValueChunk_AFaultOfTheFrameworkReader_IsAnXmlException()
    {
        using OperationScope scope = NewScope();
        using var stream = new FaultingStream(LongDocument(), 1100, static () => new ArgumentOutOfRangeException("count", -1, "count is negative."));
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);
        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.Text, reader.NodeType);
        char[] buffer = new char[64];

        _ = Assert.ThrowsExactly<XmlException>(() =>
        {
            while (reader.ReadValueChunk(buffer, 0, buffer.Length) > 0)
            {
            }
        });
    }

    [TestMethod]
    public void ReadValueChunk_BadArgumentsOfTheCaller_StayAnArgumentException()
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<a>text</a>"), writable: false);
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName);
        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.ReadValueChunk(new char[4], 0, 9));
    }

    private static byte[] LongDocument()
    {
        return Encoding.UTF8.GetBytes("<root>" + new string('x', 3000) + "</root>");
    }

    // A stream over a document that raises the fault when the reader asks for bytes after the first part of it, the way the framework's
    // decoder or buffer arithmetic fails in the middle of a damaged part.
    private sealed class FaultingStream : Stream
    {
        private readonly byte[] _bytes;
        private readonly int _faultAt;
        private readonly Func<Exception> _fault;
        private int _position;

        public FaultingStream(byte[] bytes, int faultAt, Func<Exception> fault)
        {
            _bytes = bytes;
            _faultAt = faultAt;
            _fault = fault;
        }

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
            if (_position >= _faultAt)
            {
                throw _fault();
            }

            int n = Math.Min(Math.Min(count, _faultAt - _position), _bytes.Length - _position);
            Array.Copy(_bytes, _position, buffer, offset, n);
            _position += n;
            return n;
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
    }
}
