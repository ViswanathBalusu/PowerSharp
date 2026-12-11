// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>
/// Tests of <see cref="SafeXml.CreateReader(Stream, SafeXmlReaderOptions, OperationScope)"/> (T06.06.06): DTDs and entities, the XML
/// limits of the wrapping reader and the part byte limit, the encoding policy (PS0690, PS0691), whitespace and cancellation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-440")]
[Requirement("FR-PKG-441")]
[Requirement("FR-PKG-442")]
[Requirement("FR-PKG-443")]
[Requirement("FR-PKG-445")]
[Requirement("FR-PKG-523")]
public sealed class SafeXmlReaderTests
{
    private const string PartName = "/ppt/slides/slide1.xml";

    private static readonly string[] s_limitExceeded = ["PS0511"];

    private const string BillionLaughs =
        "<?xml version=\"1.0\"?>\n<!DOCTYPE lolz [\n<!ENTITY lol \"lol\">\n"
        + "<!ENTITY lol1 \"&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;\">\n"
        + "<!ENTITY lol2 \"&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;\">\n"
        + "<!ENTITY lol3 \"&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;\">\n"
        + "<!ENTITY lol4 \"&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;\">\n"
        + "<!ENTITY lol5 \"&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;\">\n"
        + "<!ENTITY lol6 \"&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;\">\n"
        + "<!ENTITY lol7 \"&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;\">\n"
        + "<!ENTITY lol8 \"&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;\">\n"
        + "<!ENTITY lol9 \"&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;\">\n"
        + "]>\n<lolz>&lol9;</lolz>";

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, ResourceLimits? limits = null, CancellationToken cancellation = default)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancellation);
    }

    private static MemoryStream Utf8(string xml)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(xml));
    }

    /// <summary>Reads every node and returns a compact trace of node types, names and values.</summary>
    private static string ReadAll(XmlReader reader)
    {
        var builder = new StringBuilder();
        while (reader.Read())
        {
            builder.Append(reader.NodeType).Append(':').Append(reader.Name);
            if (reader.HasValue)
            {
                builder.Append('=').Append(reader.Value);
            }

            builder.Append('|');
        }

        return builder.ToString();
    }

    private static string Read(Stream input, OperationScope scope, SafeXmlReaderOptions? options = null)
    {
        using XmlReader reader = SafeXml.CreateReader(input, options ?? SafeXmlReaderOptions.Default, scope, PartName);
        return ReadAll(reader);
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static ResourceLimitExceededException ReadExpectingLimit(string xml, ResourceLimits limits, CollectingDiagnosticsSink sink)
    {
        using OperationScope scope = NewScope(sink, limits);
        return Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(Utf8(xml), scope));
    }

    // ---- Arguments and settings ----

    [TestMethod]
    public void CreateReader_NullArguments_Throw()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentNullException>(() => SafeXml.CreateReader(null!, SafeXmlReaderOptions.Default, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => SafeXml.CreateReader(Utf8("<a/>"), null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => SafeXml.CreateReader(Utf8("<a/>"), SafeXmlReaderOptions.Default, null!));
    }

    [TestMethod]
    public void CreateReader_Settings_ProhibitDtdKeepWhitespaceAndBoundTheDocument()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = 12_345 };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);

        using XmlReader reader = SafeXml.CreateReader(Utf8("<a/>"), SafeXmlReaderOptions.Default, scope);
        XmlReaderSettings settings = reader.Settings!;

        Assert.AreEqual(DtdProcessing.Prohibit, settings.DtdProcessing);
        Assert.AreEqual(12_345L, settings.MaxCharactersInDocument);
        Assert.AreEqual(1L, settings.MaxCharactersFromEntities);
        Assert.IsTrue(settings.CheckCharacters);
        Assert.IsFalse(settings.IgnoreWhitespace);
        Assert.IsFalse(settings.IgnoreComments);
        Assert.IsFalse(settings.IgnoreProcessingInstructions);
        Assert.IsFalse(settings.CloseInput);
    }

    [TestMethod]
    public void CreateReader_IgnorePolicy_SetsDtdProcessingIgnore()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        using XmlReader reader = SafeXml.CreateReader(Utf8("<a/>"), new SafeXmlReaderOptions(XmlDtdPolicy.Ignore), scope);

        Assert.AreEqual(DtdProcessing.Ignore, reader.Settings!.DtdProcessing);
    }

    [TestMethod]
    public void Read_SimpleDocument_ReportsNodesWhitespaceCommentsAndInstructions()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(Utf8("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<a x=\"1\">\n  <b>t</b> <!--c--><?pi d?></a>"), scope);

        Assert.AreEqual(
            "XmlDeclaration:xml=version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"|Whitespace:=\n|Element:a|Whitespace:=\n  |Element:b|Text:=t|EndElement:b|Whitespace:= |Comment:=c|ProcessingInstruction:pi=d|EndElement:a|",
            trace);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Dispose_LeavesTheInputOpen()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        MemoryStream input = Utf8("<a/>");

        _ = Read(input, scope);

        Assert.IsTrue(input.CanRead);
    }

    [TestMethod]
    public void Read_NonSeekableInput_ReadsTheWholeDocument()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<a>" + new string('x', 5000) + "</a>";

        string trace = Read(new NonSeekableStream(Encoding.UTF8.GetBytes(xml)), scope);

        Assert.AreEqual("Element:a|Text:=" + new string('x', 5000) + "|EndElement:a|", trace);
    }

    // ---- DTDs and entities ----

    [TestMethod]
    public void Read_Doctype_IsRejected()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<XmlException>(() => Read(Utf8("<!DOCTYPE a [<!ELEMENT a ANY>]><a/>"), scope));
    }

    [TestMethod]
    public void Read_BillionLaughs_IsRejectedUnderBothPolicies()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<XmlException>(() => Read(Utf8(BillionLaughs), scope));
        Assert.ThrowsExactly<XmlException>(() => Read(Utf8(BillionLaughs), scope, new SafeXmlReaderOptions(XmlDtdPolicy.Ignore)));
    }

    [TestMethod]
    public void Read_ExternalEntity_IsNeverFetched()
    {
        using var temp = new TestTempDirectory();
        string canary = temp.WriteAllBytes("canary.txt", Encoding.UTF8.GetBytes("CANARY-SECRET"));
        string uri = new Uri(canary).AbsoluteUri;
        string xml = "<!DOCTYPE a [<!ENTITY xxe SYSTEM \"" + uri + "\">]><a>&xxe;</a>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        XmlException prohibited = Assert.ThrowsExactly<XmlException>(() => Read(Utf8(xml), scope));
        XmlException ignored = Assert.ThrowsExactly<XmlException>(() => Read(Utf8(xml), scope, new SafeXmlReaderOptions(XmlDtdPolicy.Ignore)));

        Assert.DoesNotContain("CANARY", prohibited.Message);
        Assert.DoesNotContain("CANARY", ignored.Message);
    }

    [TestMethod]
    public void Read_IgnorePolicy_SkipsAnExternalDoctypeWithoutFetchingIt()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Strict//EN\" \"http://127.0.0.1:9/never.dtd\"><html>t</html>";

        string trace = Read(Utf8(xml), scope, new SafeXmlReaderOptions(XmlDtdPolicy.Ignore));

        Assert.AreEqual("Element:html|Text:=t|EndElement:html|", trace);
    }

    [TestMethod]
    public void Read_PredefinedEntitiesAndCharacterReferences_AreNotCountedAsEntityExpansion()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string body = string.Concat(Enumerable.Repeat("&amp;&lt;&#x41;&#66;", 2000));

        string trace = Read(Utf8("<a v=\"&quot;&apos;\">" + body + "</a>"), scope);

        Assert.AreEqual("Element:a|Text:=" + string.Concat(Enumerable.Repeat("&<AB", 2000)) + "|EndElement:a|", trace);
    }

    // ---- Limits ----

    [TestMethod]
    public void Read_DepthAtTheLimit_Succeeds()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 4 };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);

        string trace = Read(Utf8("<a><b><c><d/></c></b></a>"), scope);

        Assert.StartsWith("Element:a|Element:b|Element:c|Element:d|", trace);
    }

    [TestMethod]
    public void Read_DeepNesting_FailsWithTheDepthLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 64 };
        string xml = string.Concat(Enumerable.Repeat("<e>", 10_000)) + string.Concat(Enumerable.Repeat("</e>", 10_000));

        ResourceLimitExceededException exception = ReadExpectingLimit(xml, limits, sink);

        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
        Assert.AreEqual(64L, exception.ConfiguredValue);
        Assert.AreEqual(65L, exception.ObservedValue);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        Assert.AreEqual(1, exception.Location?.Line);
        Assert.AreEqual((64 * 3) + 2, exception.Location?.Column);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Read_DepthLimit_AppliesInsideSkip()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        using XmlReader reader = SafeXml.CreateReader(Utf8("<a><b><c><d/></c></b></a>"), SafeXmlReaderOptions.Default, scope);

        Assert.IsTrue(reader.Read());
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(reader.Skip);

        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
    }

    [TestMethod]
    public void Read_TooManyAttributes_FailsWithTheAttributeLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlAttributesPerElement = 8 };
        string attributes = string.Concat(Enumerable.Range(0, 9).Select(static i => " a" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=\"v\""));

        ResourceLimitExceededException exception = ReadExpectingLimit("<r><e" + attributes + "/></r>", limits, sink);

        Assert.AreEqual(LimitIds.MaxXmlAttributesPerElement, exception.LimitId);
        Assert.AreEqual(9L, exception.ObservedValue);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Read_NamespaceDeclarations_CountAsAttributes()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlAttributesPerElement = 2 };

        ResourceLimitExceededException exception = ReadExpectingLimit(
            "<e xmlns=\"urn:d\" xmlns:p=\"urn:p\" p:a=\"1\"/>", limits, new CollectingDiagnosticsSink());

        Assert.AreEqual(LimitIds.MaxXmlAttributesPerElement, exception.LimitId);
    }

    [TestMethod]
    public void Read_AttributesAtTheLimit_LeaveTheReaderOnTheElement()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlAttributesPerElement = 2 };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        using XmlReader reader = SafeXml.CreateReader(Utf8("<e a=\"1\" b=\"2\">t</e>"), SafeXmlReaderOptions.Default, scope);

        Assert.IsTrue(reader.Read());

        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("e", reader.Name);
        Assert.AreEqual("2", reader.GetAttribute("b"));
        Assert.IsTrue(reader.MoveToFirstAttribute());
        Assert.AreEqual("a", reader.Name);
    }

    [TestMethod]
    public void Read_LongElementName_FailsWithTheNameLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlNameLength = 16 };
        string name = new('n', 17);

        ResourceLimitExceededException exception = ReadExpectingLimit("<" + name + "/>", limits, new CollectingDiagnosticsSink());

        Assert.AreEqual(LimitIds.MaxXmlNameLength, exception.LimitId);
        Assert.AreEqual(17L, exception.ObservedValue);
    }

    [TestMethod]
    public void Read_PrefixCountsTowardsTheNameLength()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlNameLength = 16 };
        string xml = "<pp:" + new string('n', 14) + " xmlns:pp=\"urn:p\"/>";

        ResourceLimitExceededException exception = ReadExpectingLimit(xml, limits, new CollectingDiagnosticsSink());

        Assert.AreEqual(17L, exception.ObservedValue);
    }

    [TestMethod]
    public void Read_LongAttributeName_FailsWithTheNameLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlNameLength = 16 };

        ResourceLimitExceededException exception = ReadExpectingLimit("<e " + new string('a', 40) + "=\"v\"/>", limits, new CollectingDiagnosticsSink());

        Assert.AreEqual(LimitIds.MaxXmlNameLength, exception.LimitId);
        Assert.AreEqual(40L, exception.ObservedValue);
    }

    [TestMethod]
    public void Read_LongProcessingInstructionTarget_FailsWithTheNameLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlNameLength = 16 };

        ResourceLimitExceededException exception = ReadExpectingLimit("<e><?" + new string('t', 20) + " x?></e>", limits, new CollectingDiagnosticsSink());

        Assert.AreEqual(LimitIds.MaxXmlNameLength, exception.LimitId);
    }

    [TestMethod]
    public void Read_HugeAttributeValue_FailsWithTheValueLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlAttributeValueLength = 1024 };

        ResourceLimitExceededException exception = ReadExpectingLimit("<e v=\"" + new string('v', 100_000) + "\"/>", limits, sink);

        Assert.AreEqual(LimitIds.MaxXmlAttributeValueLength, exception.LimitId);
        Assert.AreEqual(100_000L, exception.ObservedValue);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Read_AttributeValueAtTheLimit_Succeeds()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlAttributeValueLength = 1024 };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);

        string trace = Read(Utf8("<e v=\"" + new string('v', 1024) + "\"/>"), scope);

        Assert.AreEqual("Element:e|", trace);
    }

    [TestMethod]
    public void Read_PartLongerThanMaxXmlPartBytes_FailsWithThePartLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = 4096 };
        string xml = "<a>" + new string('x', 10_000) + "</a>";

        ResourceLimitExceededException exception = ReadExpectingLimit(xml, limits, sink);

        Assert.AreEqual(LimitIds.MaxXmlPartBytes, exception.LimitId);
        Assert.AreEqual(4096L, exception.ConfiguredValue);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Read_PartOfExactlyMaxXmlPartBytes_Succeeds()
    {
        string xml = "<a>" + new string('x', 93) + "</a>";
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = Encoding.UTF8.GetByteCount(xml) };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);

        string trace = Read(Utf8(xml), scope);

        Assert.AreEqual("Element:a|Text:=" + new string('x', 93) + "|EndElement:a|", trace);
    }

    // ---- Cancellation ----

    [TestMethod]
    public void Read_CancelledOperation_StopsWithin1024Nodes()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), cancellation: source.Token);
        string xml = "<a>" + string.Concat(Enumerable.Repeat("<b/>", 5000)) + "</a>";
        using XmlReader reader = SafeXml.CreateReader(Utf8(xml), SafeXmlReaderOptions.Default, scope);
        int nodes = 0;

        Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            while (reader.Read())
            {
                nodes++;
            }
        });

        Assert.AreEqual(1023, nodes);
    }

    // ---- Encodings ----

    [TestMethod]
    public void Read_Utf8WithBom_IsReadWithoutDiagnostics()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a>é€</a>")];

        string trace = Read(new MemoryStream(bytes), scope);

        Assert.Contains("Text:=é€|", trace);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_Utf16BigEndianWithBom_IsReadWithoutDiagnostics()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        var encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: true);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?><a>é€𝄞</a>")];

        string trace = Read(new MemoryStream(bytes), scope);

        Assert.Contains("Text:=é€𝄞|", trace);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_Utf16LittleEndianWithoutBom_IsRecognizedFromTheDeclaration()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = Encoding.Unicode.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?><a>é</a>");

        string trace = Read(new MemoryStream(bytes), scope);

        Assert.Contains("Text:=é|", trace);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_Windows1252Part_IsDecodedLenientlyAndReportsPS0690()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = [.. Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"windows-1252\"?><a>"), 0x80, 0xE9, 0x93, .. Encoding.ASCII.GetBytes("</a>")];

        string trace = Read(new MemoryStream(bytes), scope);

        Assert.Contains("Text:=€é“|", trace);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0690", diagnostic.Code.Value);
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void Read_Latin1Part_WithReportingOff_IsDecodedWithoutDiagnostics()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = [.. Encoding.ASCII.GetBytes("<?xml version='1.0' encoding='ISO-8859-1'?><a>"), 0xE9, .. Encoding.ASCII.GetBytes("</a>")];

        string trace = Read(new MemoryStream(bytes), scope, SafeXmlReaderOptions.Default with { ReportNonUtfEncoding = false });

        Assert.Contains("Text:=é|", trace);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_Utf16DeclaredOnUtf8Bytes_IsReadAsUtf8()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(Utf8("<?xml version=\"1.0\" encoding=\"utf-16\"?><a>é</a>"), scope);

        Assert.Contains("Text:=é|", trace);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_UnknownEncoding_FailsWithAnXmlError()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<XmlException>(() => Read(Utf8("<?xml version=\"1.0\" encoding=\"x-no-such-encoding\"?><a/>"), scope));
    }

    [TestMethod]
    public void Read_Xml11Document_ReportsPS0691AndIsReadAsXml10()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(Utf8("<?xml version=\"1.1\" encoding=\"UTF-8\"?><a>t</a>"), scope);

        Assert.Contains("Element:a|Text:=t|EndElement:a|", trace);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0691", diagnostic.Code.Value);
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void Read_Xml11DocumentInUtf16BigEndian_ReportsPS0691AndIsRead()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        var encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: true);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes("<?xml version='1.1'?><a>t</a>")];

        string trace = Read(new MemoryStream(bytes), scope);

        Assert.Contains("Element:a|Text:=t|", trace);
        Assert.AreEqual("PS0691", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void Read_ForbiddenCharacterWithRecoveryOff_FailsWithCorruptDocument()
    {
        // With recovery on, which is the default, the part is read again with the character replaced (InvalidCharacterRecoveryTests).
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        SafeXmlReaderOptions off = SafeXmlReaderOptions.Default with { RecoverInvalidCharacters = false };

        Assert.ThrowsExactly<CorruptDocumentException>(() => Read(Utf8("<a>&#x1;</a>"), scope, off));
        Assert.ThrowsExactly<CorruptDocumentException>(() => Read(Utf8("<a>\u0001</a>"), scope, off));
    }

    /// <summary>A read-only stream that cannot seek and returns at most 7 bytes per read.</summary>
    private sealed class NonSeekableStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.Read(buffer, offset, Math.Min(count, 7));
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
    }
}
