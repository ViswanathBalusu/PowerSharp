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
/// Tests of the recovery from characters that XML 1.0 forbids (T06.06.08, FR-PKG-444): the part is read again with the characters
/// replaced by U+FFFD and PS0692 reports the count; without recovery the part fails with <see cref="CorruptDocumentException"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-444")]
public sealed class InvalidCharacterRecoveryTests
{
    private const string PartName = "/ppt/slides/slide1.xml";

    private static readonly SafeXmlReaderOptions s_off = SafeXmlReaderOptions.Default with { RecoverInvalidCharacters = false };

    private static readonly string[] s_encodingAndReplaced = ["PS0690", "PS0692"];

    private static readonly string[] s_xml11AndReplaced = ["PS0691", "PS0692"];

    private static readonly string[] s_nodesBeforeTheFailure = ["Element:a", "Element:b", "Text:", "EndElement:b", "Element:c"];

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static MemoryStream Utf8(string xml)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(xml));
    }

    // UTF-16 little endian with a byte order mark, written unit by unit so that a lone surrogate survives.
    private static byte[] Utf16(string xml)
    {
        byte[] bytes = new byte[2 + (xml.Length * 2)];
        bytes[0] = 0xFF;
        bytes[1] = 0xFE;
        for (int i = 0; i < xml.Length; i++)
        {
            bytes[2 + (i * 2)] = (byte)xml[i];
            bytes[3 + (i * 2)] = (byte)(xml[i] >> 8);
        }

        return bytes;
    }

    /// <summary>Reads every node and returns a compact trace of node types, names, values and attributes.</summary>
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

            if (reader.NodeType == XmlNodeType.Element)
            {
                for (int i = 0; i < reader.AttributeCount; i++)
                {
                    reader.MoveToAttribute(i);
                    builder.Append(" @").Append(reader.Name).Append('=').Append(reader.Value);
                }

                _ = reader.MoveToElement();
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

    private static Diagnostic Replaced(CollectingDiagnosticsSink sink)
    {
        return sink.Diagnostics.Single(static diagnostic => diagnostic.Code.Value == "PS0692");
    }

    private static string CountOf(Diagnostic diagnostic)
    {
        return diagnostic.Arguments.Single(static argument => argument.Key == "count").Value;
    }

    // ------------------------------------------------------------------ recovery

    [TestMethod]
    public void Read_ControlCharacterInText_IsReplacedAndReported()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(Utf8("<a>x\u0001y</a>"), scope);

        Assert.AreEqual("Element:a|Text:=x�y|EndElement:a|", trace);
        Diagnostic diagnostic = Replaced(sink);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("1", CountOf(diagnostic));
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_ControlCharacterInAnAttribute_IsReplacedAndReported()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(Utf8("<a b=\"x\u0001y\" c=\"ok\"/>"), scope);

        Assert.AreEqual("Element:a @b=x�y @c=ok|", trace);
        Assert.AreEqual("1", CountOf(Replaced(sink)));
    }

    [TestMethod]
    public void Read_ControlCharacterInTextAndInAnAttribute_IsCountedOnceForThePart()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(Utf8("<a b=\"\u0001\u0002\">t\u0003u\u001F</a>"), scope);

        Assert.AreEqual("Element:a @b=��|Text:=t�u�|EndElement:a|", trace);
        Assert.AreEqual("4", CountOf(Replaced(sink)));
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Read_EveryForbiddenControlCharacter_IsReplacedAndTheAllowedOnesStay()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        var forbidden = new StringBuilder();
        for (char c = '\u0001'; c < ' '; c++)
        {
            if (c is not ('\t' or '\n' or '\r'))
            {
                forbidden.Append(c);
            }
        }

        string trace = Read(Utf8("<a>" + forbidden + "\t\u0085\u009F</a>"), scope);

        string expected = new string('�', forbidden.Length) + "\t\u0085\u009F";
        Assert.AreEqual("Element:a|Text:=" + expected + "|EndElement:a|", trace);
        Assert.AreEqual(forbidden.Length.ToString(CultureInfo.InvariantCulture), CountOf(Replaced(sink)));
    }

    [TestMethod]
    public void Read_NoncharactersFffeAndFfff_AreReplaced()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(new MemoryStream(Utf16("<a>x￾y￿z</a>")), scope);

        Assert.AreEqual("Element:a|Text:=x�y�z|EndElement:a|", trace);
        Assert.AreEqual("2", CountOf(Replaced(sink)));
    }

    [TestMethod]
    public void Read_UnpairedSurrogatesInUtf16_AreReadWithAReplacementCharacter()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(new MemoryStream(Utf16("<a>😀 \uD800 x \uDC00 y</a>")), scope);

        Assert.AreEqual("Element:a|Text:=😀 � x � y|EndElement:a|", trace);
    }

    [TestMethod]
    public void Read_NumericReferencesToForbiddenCharacters_AreReplacedAndValidOnesStay()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        string xml = "<a v=\"&#1;&#x2;\">&#1;&#x1;&#0;&#xD800;&#xFFFE;&#x110000;&#00000000000000000000001;|&#65;&#x42;&#x1F600;&#9;&amp;#1;&amp;|</a>";

        string trace = Read(Utf8(xml), scope);

        string expectedText = new string('�', 7) + "|AB\U0001F600\t&#1;&|";
        Assert.AreEqual("Element:a @v=��|Text:=" + expectedText + "|EndElement:a|", trace);
        Assert.AreEqual("9", CountOf(Replaced(sink)));
    }

    [TestMethod]
    public void Read_NodesBeforeTheFailure_AreNotRepeated()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(Utf8("<?xml version=\"1.0\"?><!--c--><a><b>ok</b> <c x=\"1\"/><d>\u0001</d><e/></a>"), scope);

        Assert.AreEqual(
            "XmlDeclaration:xml=version=\"1.0\"|Comment:=c|Element:a|Element:b|Text:=ok|EndElement:b|Whitespace:= |Element:c @x=1|Element:d|Text:=�|EndElement:d|Element:e|EndElement:a|",
            trace);
    }

    [TestMethod]
    public void Read_FailureAfterManyNodes_ResumesAtTheSameNode()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        string xml = "<a>" + string.Concat(Enumerable.Range(0, 3000).Select(static i => "<b n=\"" + i.ToString(CultureInfo.InvariantCulture) + "\"/>")) + "<c>\u0001</c><d/></a>";
        using XmlReader reader = SafeXml.CreateReader(Utf8(xml), SafeXmlReaderOptions.Default, scope, PartName);
        int elements = 0;
        string? last = null;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                elements++;
                last = reader.Name;
            }
        }

        Assert.AreEqual(3000 + 3, elements);
        Assert.AreEqual("d", last);
        Assert.AreEqual("1", CountOf(Replaced(sink)));
    }

    [TestMethod]
    public void Read_ForbiddenCharactersStraddlingTheBufferEdges_AreAllReplaced()
    {
        // Pad the text so that the lookahead of a reference and the pair of a surrogate fall on every buffer edge of the filter.
        for (int padding = 4060; padding <= 4160; padding++)
        {
            var sink = new CollectingDiagnosticsSink();
            using OperationScope scope = NewScope(sink);
            string pad = new('p', padding);

            string trace = Read(new MemoryStream(Utf16("<a>" + pad + "&#x1;😀\u0001&#65;&#00000000001;</a>")), scope);

            Assert.AreEqual("Element:a|Text:=" + pad + "�😀�A�|EndElement:a|", trace, "padding " + padding);
            Assert.AreEqual("3", CountOf(Replaced(sink)), "padding " + padding);
        }
    }

    [TestMethod]
    public void Read_ForbiddenCharacterLateInALargePart_IsReplacedAndCountedAtTheEnd()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        string body = string.Concat(Enumerable.Repeat("<p>" + new string('x', 200) + "</p>", 2000));
        string xml = "<a>" + body + "<q>\u0001</q>" + body + "<q>\u0002</q></a>";

        string trace = Read(Utf8(xml), scope);

        Assert.AreEqual(2, trace.Split('�').Length - 1);
        Assert.AreEqual("2", CountOf(Replaced(sink)));
    }

    [TestMethod]
    public void Read_RecoveredPart_CanBeReadAsContent()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using XmlReader reader = SafeXml.CreateReader(Utf8("<a><b>one\u0001</b><b>two</b></a>"), SafeXmlReaderOptions.Default, scope);

        reader.MoveToContent();
        reader.ReadStartElement("a");
        string first = reader.ReadElementContentAsString();
        string second = reader.ReadElementContentAsString();

        Assert.AreEqual("one�", first);
        Assert.AreEqual("two", second);
    }

    [TestMethod]
    public void Read_PartWithAByteOrderMark_DoesNotLeakItIntoTheText()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a>\u0001é</a>")];

        string trace = Read(new MemoryStream(bytes), scope);

        Assert.AreEqual("XmlDeclaration:xml=version=\"1.0\" encoding=\"UTF-8\"|Element:a|Text:=�é|EndElement:a|", trace);
    }

    [TestMethod]
    public void Read_Utf16BigEndianPart_IsRecovered()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        var encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: true);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?><a>é\u0001</a>")];

        string trace = Read(new MemoryStream(bytes), scope);

        Assert.Contains("Text:=é�|", trace);
        Assert.AreEqual("1", CountOf(Replaced(sink)));
    }

    [TestMethod]
    public void Read_DeclaredWindows1252Part_IsRecoveredAndPS0690IsReportedOnce()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = [.. Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"windows-1252\"?><a>"), 0x80, 0x01, 0xE9, .. Encoding.ASCII.GetBytes("</a>")];

        string trace = Read(new MemoryStream(bytes), scope);

        Assert.Contains("Text:=€�é|", trace);
        string[] codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        CollectionAssert.AreEquivalent(s_encodingAndReplaced, codes);
    }

    [TestMethod]
    public void Read_Xml11Part_ReportsPS0691OnceAndIsRecovered()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        string trace = Read(Utf8("<?xml version=\"1.1\"?><a>\u0001</a>"), scope);

        Assert.Contains("Text:=�|", trace);
        string[] codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        CollectionAssert.AreEquivalent(s_xml11AndReplaced, codes);
    }

    [TestMethod]
    public void Read_SeekableStreamAtAnOffset_IsReadAgainFromThatOffset()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = [.. new byte[5], .. Encoding.UTF8.GetBytes("<a>\u0001</a>")];
        using var stream = new MemoryStream(bytes);
        stream.Position = 5;

        string trace = Read(stream, scope);

        Assert.AreEqual("Element:a|Text:=�|EndElement:a|", trace);
        Assert.IsTrue(stream.CanRead, "the reader leaves the input open");
    }

    [TestMethod]
    public void Read_ValidPart_IsNotReadTwiceAndReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MemoryStream stream = Utf8("<a b=\"1\">text</a>");

        string trace = Read(stream, scope);

        Assert.AreEqual("Element:a @b=1|Text:=text|EndElement:a|", trace);
        Assert.IsEmpty(sink.Diagnostics);
        Assert.AreEqual(stream.Length, stream.Position);
    }

    [TestMethod]
    public void Read_RecoveredPart_StillEnforcesTheXmlLimits()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(sink, limits);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(Utf8("<a>\u0001<b><c><d/></c></b></a>"), scope));
    }

    [TestMethod]
    public void Read_DoctypeAndAForbiddenCharacter_IsADtdErrorNotARecovery()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<XmlException>(() => Read(Utf8("<!DOCTYPE a [<!ENTITY e \"x\">]><a>\u0001&e;</a>"), scope));
    }

    // ------------------------------------------------------------------ no recovery

    [TestMethod]
    public void Read_ControlCharacterInTextWithRecoveryOff_FailsWithCorruptDocument()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(Utf8("<a>\n x\u0001y</a>"), scope, s_off));

        Assert.AreEqual("PS0692", exception.Code.Value);
        Assert.AreEqual(PartName, exception.PartName);
        Assert.AreEqual(2, exception.Location?.Line);
        Assert.IsNotNull(exception.Location?.Column);
        Assert.IsInstanceOfType<XmlException>(exception.InnerException);
        Assert.Contains("forbids", exception.Reason);
        Diagnostic diagnostic = Replaced(sink);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void Read_ControlCharacterInAnAttributeWithRecoveryOff_FailsWithCorruptDocument()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(Utf8("<a b=\"x\u0001y\"/>"), scope, s_off));

        Assert.AreEqual(1, exception.Location?.Line);
    }

    [TestMethod]
    public void Read_NumericReferenceToAForbiddenCharacterWithRecoveryOff_FailsWithCorruptDocument()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(Utf8("<a>&#x1;</a>"), scope, s_off));
        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(Utf8("<a b=\"&#1;\"/>"), scope, s_off));
    }

    [TestMethod]
    public void Read_NodesBeforeTheFailureWithRecoveryOff_AreStillDelivered()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using XmlReader reader = SafeXml.CreateReader(Utf8("<a><b>ok</b><c>\u0001</c></a>"), s_off, scope, PartName);
        var names = new List<string>();

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() =>
        {
            while (reader.Read())
            {
                names.Add(reader.NodeType + ":" + reader.Name);
            }
        });

        CollectionAssert.AreEqual(s_nodesBeforeTheFailure, names);
    }

    [TestMethod]
    public void Read_ControlCharacterInAStreamThatCannotBeReadAgain_FailsWithCorruptDocument()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using Stream stream = TestStreams.NonSeekable(Utf8("<a>\u0001</a>"));

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(stream, scope));

        Assert.AreEqual(DiagnosticSeverity.Error, Replaced(sink).Severity);
    }

    [TestMethod]
    public void Read_CharacterThatCannotBePartOfAName_StaysAnXmlError()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        _ = Assert.ThrowsExactly<XmlException>(() => Read(Utf8("<a\u0001/>"), scope, s_off));
        _ = Assert.ThrowsExactly<XmlException>(() => Read(Utf8("<a\u0001/>"), scope));
    }

    [TestMethod]
    public void Read_OtherMalformedXml_StaysAnXmlError()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        _ = Assert.ThrowsExactly<XmlException>(() => Read(Utf8("<a><b></a>"), scope));
        _ = Assert.ThrowsExactly<XmlException>(() => Read(Utf8("<a>\u0001<b></a>"), scope));
    }

    [TestMethod]
    public void Read_ForbiddenCharacterWhenTheFrameworkCannotDecodeTheEncoding_FailsWithCorruptDocument()
    {
        // UTF-32 is decoded by the framework reader only; the recovery has no text to filter.
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        var encoding = new UTF32Encoding(bigEndian: false, byteOrderMark: true);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes("<a>\u0001</a>")];

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(new MemoryStream(bytes), scope));
    }

    [TestMethod]
    public void IsInvalidCharacterError_RecognizesTheFrameworkMessageOfAForbiddenCharacter()
    {
        Assert.IsTrue(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a>\u0001</a>")));
        Assert.IsTrue(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a b=\"\u0002\"/>")));
        Assert.IsTrue(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a>￾</a>")));
        Assert.IsTrue(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a>&#1;</a>")));
        Assert.IsTrue(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a>\uD800</a>")));
        Assert.IsFalse(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a\u0001/>")));
        Assert.IsFalse(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a><b></a>")));
        Assert.IsFalse(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<!DOCTYPE a><a/>")));
        Assert.IsFalse(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a>&unknown;</a>")));
        Assert.IsFalse(InvalidCharacterRecovery.IsInvalidCharacterError(Fail("<a")));
    }

    private static XmlException Fail(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        return Assert.ThrowsExactly<XmlException>(() =>
        {
            while (reader.Read())
            {
            }
        });
    }

    // ------------------------------------------------------------------ a part that is opened again

    [TestMethod]
    public void CreateReader_WithAnOpener_RecoversAPartThatCannotSeek()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        var opened = new List<TrackedStream>();
        byte[] bytes = Encoding.UTF8.GetBytes("<a><b>x\u0001</b></a>");

        string trace;
        using (XmlReader reader = SafeXml.CreateReader(
            () =>
            {
                var stream = new TrackedStream(bytes);
                opened.Add(stream);
                return stream;
            },
            SafeXmlReaderOptions.Default,
            scope,
            PartName))
        {
            trace = ReadAll(reader);
        }

        Assert.AreEqual("Element:a|Element:b|Text:=x�|EndElement:b|EndElement:a|", trace);
        Assert.HasCount(2, opened);
        Assert.IsTrue(opened.All(static stream => stream.IsDisposed), "the reader disposes every stream it opened");
        Assert.AreEqual("1", CountOf(Replaced(sink)));
    }

    // ------------------------------------------------------------------ the nodes after the recovery nest

    [TestMethod]
    [DataRow("<r><r><r></r></r>\u000C</r>", "Element:r@0|Element:r@1|Element:r@2|EndElement:r@2|EndElement:r@1|Text@1|EndElement:r@0|")]
    [DataRow("<r><r><r></r></r>&#xC;</r>", "Element:r@0|Element:r@1|Element:r@2|EndElement:r@2|EndElement:r@1|Text@1|EndElement:r@0|")]
    [DataRow("<r><q/><q/>\u000C</r>", "Element:r@0|Element:q@1|Element:q@1|Text@1|EndElement:r@0|")]
    [DataRow("<r></r>\n<!--\u000C-->", "Element:r@0|EndElement:r@0|Whitespace@0|Comment@0|")]
    public void Read_AfterTheRecovery_TheNodesNestAndNoNodeRepeats(string xml, string expected)
    {
        // Every node of the recovered part is delivered once: the nodes that the consumer has seen are not replayed and the node that failed is the
        // next one. Expected sequences are written out from the document, with the depth of each node.
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using XmlReader reader = SafeXml.CreateReader(Utf8(xml), SafeXmlReaderOptions.Default, scope, PartName);
        var trace = new StringBuilder();
        while (reader.Read())
        {
            trace.Append(reader.NodeType);
            if (reader.NodeType is XmlNodeType.Element or XmlNodeType.EndElement)
            {
                trace.Append(':').Append(reader.Name);
            }

            trace.Append('@').Append(reader.Depth).Append('|');
        }

        Assert.AreEqual(expected, trace.ToString());
    }

    [TestMethod]
    public void CreateReader_WithAnOpenerThatGivesOtherNodesTheSecondTime_FailsWithCorruptDocumentAndDoesNotContinueFromTheWrongPlace()
    {
        // The first read stands on <q/>, the second text is another document: the recovered reader would continue after the wrong node.
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        int opens = 0;
        using XmlReader reader = SafeXml.CreateReader(
            () => new MemoryStream(Encoding.UTF8.GetBytes(opens++ == 0 ? "<r><q/><q/>x\u0001y</r>" : "<r><s>x\u0001y</s></r>")),
            SafeXmlReaderOptions.Default,
            scope,
            PartName);
        var seen = new List<string>();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() =>
        {
            while (reader.Read())
            {
                seen.Add(reader.NodeType + ":" + reader.Name);
            }
        });

        CollectionAssert.AreEqual(s_nodesBeforeTheOtherDocument, seen);
        Assert.AreEqual("PS0692", exception.Code.Value);
        Assert.AreEqual(2, opens);
        Assert.AreEqual(PartName, exception.Location?.PartName);
    }

    private static readonly string[] s_nodesBeforeTheOtherDocument = ["Element:r", "Element:q", "Element:q"];

    [TestMethod]
    public void CreateReader_WithAnOpenerAndAValidPart_OpensOnceAndDisposesTheStream()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        var opened = new List<TrackedStream>();

        using (XmlReader reader = SafeXml.CreateReader(() => Track(opened, "<a/>"), SafeXmlReaderOptions.Default, scope, PartName))
        {
            Assert.AreEqual("Element:a|", ReadAll(reader));
            Assert.IsFalse(opened[0].IsDisposed);
        }

        Assert.HasCount(1, opened);
        Assert.IsTrue(opened[0].IsDisposed);
    }

    [TestMethod]
    public void CreateReader_WithAnOpenerAndRecoveryOff_FailsWithCorruptDocumentAndDisposesTheStream()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        var opened = new List<TrackedStream>();

        using (XmlReader reader = SafeXml.CreateReader(() => Track(opened, "<a>\u0001</a>"), s_off, scope, PartName))
        {
            _ = Assert.ThrowsExactly<CorruptDocumentException>(() => ReadAll(reader));
        }

        Assert.HasCount(1, opened);
        Assert.IsTrue(opened[0].IsDisposed);
    }

    [TestMethod]
    public void CreateReader_WithAnOpenerThatReturnsAnUnreadableStream_Throws()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        var closed = new MemoryStream();
        closed.Dispose();

        _ = Assert.ThrowsExactly<ArgumentException>(() => SafeXml.CreateReader(() => closed, SafeXmlReaderOptions.Default, scope, PartName));
        Assert.ThrowsExactly<ArgumentNullException>(() => SafeXml.CreateReader((Func<Stream>)null!, SafeXmlReaderOptions.Default, scope, PartName));
    }

    private static TrackedStream Track(List<TrackedStream> opened, string xml)
    {
        var stream = new TrackedStream(Encoding.UTF8.GetBytes(xml));
        opened.Add(stream);
        return stream;
    }

    /// <summary>A stream that cannot seek and records that it was disposed.</summary>
    private sealed class TrackedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public bool IsDisposed { get; private set; }

        public override bool CanSeek => false;

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
