// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>
/// Tests of what the safe readers of one load share (<see cref="SafeXmlReaderResources"/>, and the part length that
/// <see cref="SafeXml.CreateReader(Stream, SafeXmlReaderOptions, OperationScope, string?, SafeXmlReaderResources?, long?)"/> takes): the shared name table, the
/// settings that follow the options and the limits, buffers that are sized to a short part and given back to the pool, and above all that a reader with
/// resources and a length reads, reports and fails exactly as a reader without them (T21.13.04, NFR-PPTX-005, FR-PKG-440 to FR-PKG-445).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-PPTX-005")]
[Requirement("FR-PKG-440")]
[Requirement("FR-PKG-442")]
[Requirement("FR-PKG-444")]
public sealed class SafeXmlReaderResourcesTests
{
    private const string PartName = "/ppt/slides/slide1.xml";

    private const string SmallDocument =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
        + "<p:sld xmlns:p=\"urn:p\" xmlns:a=\"urn:a\">\n  <p:cSld name=\"x\"><a:t>text &amp; more</a:t><a:t/></p:cSld>\n</p:sld>";

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    // A document of many elements, longer than the 4,096 bytes of the default buffers of the framework reader.
    private static string LargeDocument()
    {
        var builder = new StringBuilder("<?xml version=\"1.0\"?><r xmlns=\"urn:r\">");
        for (int i = 0; i < 400; i++)
        {
            builder.Append(string.Create(CultureInfo.InvariantCulture, $"<item id=\"{i}\" kind=\"k{i % 7}\">value {i}</item>\n"));
        }

        return builder.Append("</r>").ToString();
    }

    // Every node with its type, name, value, depth and position, and the attributes of each element.
    private static string Trace(XmlReader reader)
    {
        var builder = new StringBuilder();
        var info = (IXmlLineInfo)reader;
        while (reader.Read())
        {
            builder.Append(reader.NodeType).Append(':').Append(reader.Name).Append('@').Append(reader.NamespaceURI).Append('#').Append(reader.Depth)
                .Append('(').Append(info.LineNumber).Append(',').Append(info.LinePosition).Append(')');
            if (reader.HasValue)
            {
                builder.Append('=').Append(reader.Value);
            }

            if (reader.NodeType == XmlNodeType.Element)
            {
                for (int i = 0; i < reader.AttributeCount; i++)
                {
                    builder.Append('[').Append(reader.GetAttribute(i)).Append(']');
                }
            }

            builder.Append('|');
        }

        return builder.ToString();
    }

    private static string Codes(CollectingDiagnosticsSink sink)
    {
        return string.Join(",", sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value));
    }

    private static string TraceOf(byte[] bytes, SafeXmlReaderResources? resources, long? length, CollectingDiagnosticsSink sink, ResourceLimits? limits = null, SafeXmlReaderOptions? options = null)
    {
        using OperationScope scope = NewScope(sink, limits);
        using var input = new MemoryStream(bytes);
        using XmlReader reader = SafeXml.CreateReader(input, options ?? SafeXmlReaderOptions.Default, scope, PartName, resources, length);
        return Trace(reader);
    }

    // ---- the same reading, with or without resources and a length --------------------------------------------------------------------------

    [TestMethod]
    [DataRow(-1L)]
    [DataRow(0L)]
    [DataRow(1L)]
    [DataRow(10L)]
    [DataRow(120L)]
    [DataRow(4095L)]
    [DataRow(4096L)]
    [DataRow(1_000_000L)]
    public void CreateReader_AnyLength_ReadsWhatAReaderWithoutResourcesReads(long length)
    {
        foreach (string xml in new[] { SmallDocument, LargeDocument() })
        {
            byte[] bytes = Encoding.UTF8.GetBytes(xml);
            var plainSink = new CollectingDiagnosticsSink();
            var sharedSink = new CollectingDiagnosticsSink();

            string expected = TraceOf(bytes, null, null, plainSink);
            string actual = TraceOf(bytes, new SafeXmlReaderResources(), length < 0 ? null : length, sharedSink);

            Assert.AreEqual(expected, actual);
            Assert.AreEqual(Codes(plainSink), Codes(sharedSink));
            Assert.IsTrue(expected.Length > 100);
        }
    }

    [TestMethod]
    public void CreateReader_ExactLength_ReadsAPartOfOneByteAndOfZeroBytes()
    {
        var sink = new CollectingDiagnosticsSink();

        Assert.AreEqual("Element:a@#0(1,2)|", TraceOf("<a/>"u8.ToArray(), new SafeXmlReaderResources(), 4, sink));
        Assert.ThrowsExactly<XmlException>(() => TraceOf([], new SafeXmlReaderResources(), 0, sink));
        Assert.ThrowsExactly<XmlException>(() => TraceOf("<"u8.ToArray(), new SafeXmlReaderResources(), 1, sink));
    }

    [TestMethod]
    public void CreateReader_TheWholePartIsRead_WhenTheLengthIsLessThanTheRealOne()
    {
        // A declared size that proves wrong (a damaged archive says 20 bytes) only sizes the buffers; the part is read to its end.
        byte[] bytes = Encoding.UTF8.GetBytes(LargeDocument());

        string expected = TraceOf(bytes, null, null, new CollectingDiagnosticsSink());
        string actual = TraceOf(bytes, new SafeXmlReaderResources(), 20, new CollectingDiagnosticsSink());

        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void CreateReader_AMalformedPart_FailsWithTheSameXmlException()
    {
        byte[] bytes = "<a><b></a>"u8.ToArray();

        XmlException plain = Assert.ThrowsExactly<XmlException>(() => TraceOf(bytes, null, null, new CollectingDiagnosticsSink()));
        XmlException shared = Assert.ThrowsExactly<XmlException>(() => TraceOf(bytes, new SafeXmlReaderResources(), 10, new CollectingDiagnosticsSink()));

        Assert.AreEqual(plain.Message, shared.Message);
        Assert.AreEqual(plain.LineNumber, shared.LineNumber);
        Assert.AreEqual(plain.LinePosition, shared.LinePosition);
    }

    // ---- encodings --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void CreateReader_AnotherEncoding_IsDecodedAndReportedWithALength()
    {
        // windows-1252: the byte 0xE9 is an e with an acute accent; PS0690 reports the encoding.
        byte[] bytes = [.. "<?xml version=\"1.0\" encoding=\"windows-1252\"?><a>caf"u8, 0xE9, .. "</a>"u8];
        var plainSink = new CollectingDiagnosticsSink();
        var sharedSink = new CollectingDiagnosticsSink();

        string expected = TraceOf(bytes, null, null, plainSink);
        string actual = TraceOf(bytes, new SafeXmlReaderResources(), bytes.Length, sharedSink);

        Assert.AreEqual(expected, actual);
        StringAssert.Contains(actual, "=caf\u00E9|");
        Assert.AreEqual("PS0690", Codes(plainSink));
        Assert.AreEqual("PS0690", Codes(sharedSink));
    }

    [TestMethod]
    public void CreateReader_Xml11_IsReadAsXml10AndReportedWithALength()
    {
        byte[] bytes = "<?xml version=\"1.1\"?><a>x</a>"u8.ToArray();
        var sink = new CollectingDiagnosticsSink();

        string actual = TraceOf(bytes, new SafeXmlReaderResources(), bytes.Length, sink);

        Assert.AreEqual(TraceOf(bytes, null, null, new CollectingDiagnosticsSink()), actual);
        Assert.AreEqual("PS0691", Codes(sink));
    }

    [TestMethod]
    public void CreateReader_Utf16WithAByteOrderMark_IsReadWithALength()
    {
        byte[] bytes = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?><a b=\"c\">text</a>")];

        string expected = TraceOf(bytes, null, null, new CollectingDiagnosticsSink());
        string actual = TraceOf(bytes, new SafeXmlReaderResources(), bytes.Length, new CollectingDiagnosticsSink());

        Assert.AreEqual(expected, actual);
        StringAssert.Contains(actual, "=text|");
    }

    // ---- limits and recovery ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void CreateReader_AShortLength_DoesNotLiftTheByteLimit()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(LargeDocument());
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = 300 };
        var plainSink = new CollectingDiagnosticsSink();
        var sharedSink = new CollectingDiagnosticsSink();

        ResourceLimitExceededException plain = Assert.ThrowsExactly<ResourceLimitExceededException>(() => TraceOf(bytes, null, null, plainSink, limits));
        ResourceLimitExceededException shared = Assert.ThrowsExactly<ResourceLimitExceededException>(() => TraceOf(bytes, new SafeXmlReaderResources(), 10, sharedSink, limits));

        Assert.AreEqual(plain.Code, shared.Code);
        Assert.AreEqual("PS0511", shared.Code.Value);
        Assert.AreEqual(Codes(plainSink), Codes(sharedSink));
    }

    [TestMethod]
    public void CreateReader_AForbiddenCharacter_IsRecoveredAsWithoutResources()
    {
        // A control character in the text: the part is read again with it replaced by U+FFFD and PS0692 counts it.
        byte[] bytes = [.. "<a><b>one"u8, 0x01, .. "two</b></a>"u8];
        var plainSink = new CollectingDiagnosticsSink();
        var sharedSink = new CollectingDiagnosticsSink();

        string expected = TraceOf(bytes, null, null, plainSink);
        string actual = TraceOf(bytes, new SafeXmlReaderResources(), bytes.Length, sharedSink);

        Assert.AreEqual(expected, actual);
        StringAssert.Contains(actual, "one\uFFFDtwo");
        Assert.AreEqual("PS0692", Codes(sharedSink));
        Assert.AreEqual(Codes(plainSink), Codes(sharedSink));
    }

    // ---- the name table and the settings ---------------------------------------------------------------------------------------------

    [TestMethod]
    public void CreateReader_ReadersOfOneLoad_ShareTheNameTable()
    {
        var resources = new SafeXmlReaderResources();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var first = new MemoryStream("<root><vendorThing/></root>"u8.ToArray());
        using var second = new MemoryStream("<root><vendorThing/></root>"u8.ToArray());

        string? fromFirst;
        string? fromSecond;
        using (XmlReader reader = SafeXml.CreateReader(first, SafeXmlReaderOptions.Default, scope, PartName, resources, 27))
        {
            Assert.AreSame(resources.NameTable, reader.NameTable);
            reader.Read();
            reader.Read();
            fromFirst = reader.LocalName;
        }

        using (XmlReader reader = SafeXml.CreateReader(second, SafeXmlReaderOptions.Default, scope, PartName, resources, 27))
        {
            reader.Read();
            reader.Read();
            fromSecond = reader.LocalName;
        }

        Assert.AreEqual("vendorThing", fromFirst);
        Assert.AreSame(fromFirst, fromSecond);
        Assert.AreSame(fromFirst, resources.NameTable.Get("vendorThing"));
    }

    [TestMethod]
    public void CreateReader_AReaderWithoutResources_HasANameTableOfItsOwn()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var first = new MemoryStream("<root/>"u8.ToArray());
        using var second = new MemoryStream("<root/>"u8.ToArray());

        using XmlReader one = SafeXml.CreateReader(first, SafeXmlReaderOptions.Default, scope, PartName, null, null);
        using XmlReader two = SafeXml.CreateReader(second, SafeXmlReaderOptions.Default, scope, PartName, null, null);

        Assert.AreNotSame(one.NameTable, two.NameTable);
    }

    [TestMethod]
    public void Resources_GivenANameTable_UseIt()
    {
        var table = new NameTable();
        string atom = table.Add("sld");
        var resources = new SafeXmlReaderResources(table);
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var input = new MemoryStream("<sld/>"u8.ToArray());

        using XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, PartName, resources, null);
        reader.Read();

        Assert.AreSame(table, resources.NameTable);
        Assert.AreSame(atom, reader.LocalName);
    }

    [TestMethod]
    public void CreateReader_TheSettingsFollowTheLimitsAndTheOptionsOfEachReader()
    {
        // One resources object serves readers of different limits and DTD policies one after the other; the cached settings are never stale.
        var resources = new SafeXmlReaderResources();
        const string WithDoctype = "<!DOCTYPE a><a/>";

        foreach (long maxBytes in new long[] { 12_345, 54_321, 12_345 })
        {
            using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), ResourceLimits.Server with { MaxXmlPartBytes = maxBytes });
            using var input = new MemoryStream("<a/>"u8.ToArray());
            using XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, PartName, resources, 4);

            Assert.AreEqual(maxBytes, reader.Settings!.MaxCharactersInDocument);
            Assert.AreEqual(DtdProcessing.Prohibit, reader.Settings.DtdProcessing);
        }

        foreach (XmlDtdPolicy policy in new[] { XmlDtdPolicy.Ignore, XmlDtdPolicy.Prohibit, XmlDtdPolicy.Ignore })
        {
            using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(WithDoctype));
            using XmlReader reader = SafeXml.CreateReader(input, new SafeXmlReaderOptions(policy), scope, PartName, resources, input.Length);

            if (policy == XmlDtdPolicy.Ignore)
            {
                Assert.AreEqual(XmlNodeType.Element, reader.MoveToContent());
                Assert.AreEqual("a", reader.LocalName);
            }
            else
            {
                Assert.ThrowsExactly<XmlException>(() => reader.Read());
            }
        }
    }

    // ---- buffers ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void CreateReader_ReadersOpenAtTheSameTime_KeepTheirOwnPrefixBuffers()
    {
        // The prefix of every reader is read in a buffer of the pool; readers that are open together must not hand out the same buffer.
        var resources = new SafeXmlReaderResources();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        var inputs = new List<MemoryStream>();
        var readers = new List<XmlReader>();
        for (int i = 0; i < 6; i++)
        {
            var input = new MemoryStream(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<part{i}><child{i}>text {i}</child{i}></part{i}>")));
            inputs.Add(input);
            readers.Add(SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, PartName, resources, input.Length));
        }

        try
        {
            // Every reader moves one node at a time, in turn: element, element, text, end element, end element.
            XmlNodeType[] types = [XmlNodeType.Element, XmlNodeType.Element, XmlNodeType.Text, XmlNodeType.EndElement, XmlNodeType.EndElement];
            for (int step = 0; step < types.Length; step++)
            {
                for (int i = 0; i < readers.Count; i++)
                {
                    Assert.IsTrue(readers[i].Read());
                    Assert.AreEqual(types[step], readers[i].NodeType);
                    string expected = step switch
                    {
                        0 or 4 => $"part{i}",
                        2 => $"text {i}",
                        _ => $"child{i}",
                    };
                    Assert.AreEqual(expected, step == 2 ? readers[i].Value : readers[i].Name);
                }
            }
        }
        finally
        {
            foreach (XmlReader reader in readers)
            {
                reader.Dispose();
            }

            foreach (MemoryStream input in inputs)
            {
                input.Dispose();
            }
        }
    }
    [TestMethod]
    public void CreateReader_ClosedAndDisposedReaders_GiveTheBufferBackOnceAndLeaveTheInputOpen()
    {
        var resources = new SafeXmlReaderResources();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(SmallDocument));

        XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, PartName, resources, input.Length);
        reader.Read();
        reader.Close();
        reader.Close();
        reader.Dispose();
        reader.Dispose();

        // A reader that was never read is disposed as well.
        using var other = new MemoryStream(Encoding.UTF8.GetBytes(SmallDocument));
        SafeXml.CreateReader(other, SafeXmlReaderOptions.Default, scope, PartName, resources, other.Length).Dispose();

        Assert.IsTrue(input.CanRead);
        Assert.IsTrue(other.CanRead);
    }

    [TestMethod]
    public void CreateReader_ThePartLength_SizesTheBuffersOfAShortPart()
    {
        // The framework reader allocates a byte buffer and a character buffer of 4,096 for a stream whose length it does not know (12 KB); with the
        // length of a part of 300 bytes it allocates 3 to 4 KB less than that for each of them. The difference is not a limit of the library but proof
        // that the length reaches the framework reader, which reads the part because of its comment.
        byte[] bytes = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!-- c --><Relationships xmlns=\"urn:r\"><Relationship Id=\"rId1\" Type=\"urn:t\" Target=\"a.xml\"/><Relationship Id=\"rId2\" Type=\"urn:t\" Target=\"b.xml\"/></Relationships>");
        var resources = new SafeXmlReaderResources();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        long Allocated(long? length)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
            {
                using var input = new UnseekableStream(bytes);
                using XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, PartName, resources, length);
                while (reader.Read())
                {
                }
            }

            return (GC.GetAllocatedBytesForCurrentThread() - before) / 20;
        }

        _ = Allocated(null);
        _ = Allocated(bytes.Length);
        long withoutLength = Allocated(null);
        long withLength = Allocated(bytes.Length);

        Assert.IsTrue(withLength + 6000 < withoutLength, string.Create(CultureInfo.InvariantCulture, $"With the length {withLength} bytes, without it {withoutLength}."));
    }

    // A stream that can seek tells its length.
    private sealed class UnseekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
