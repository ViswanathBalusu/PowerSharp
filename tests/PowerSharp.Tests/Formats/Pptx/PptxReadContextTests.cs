// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the streaming XML read context of spec 21 section 4.2 (<see cref="PptxReadContext"/>, <see cref="PptxPartReader"/>,
/// <see cref="PptxNameTable"/> and <see cref="ElementPath"/>, T21.01.04): the secure reader and the limits of chapters 05 and 06, one shared name
/// table, Strict to Transitional names, markup compatibility, element paths in diagnostics and cancellation. The documents are written by hand and
/// the expected names, paths, lines and counts are worked out from them, not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-006")]
[Requirement("FR-PPTX-023")]
[Requirement("FR-PPTX-024")]
[Requirement("FR-PPTX-025")]
[Requirement("FR-PPTX-026")]
[Requirement("FR-PPTX-031")]
public sealed class PptxReadContextTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PStrict = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string RStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";

    // Lines 1 to 10: the third p:sp of the shape tree is on line 6 and starts at column 8 (six spaces, '<' at column 7, the name at column 8).
    private const string ShapeTree =
        "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\">\n"
        + "  <p:cSld>\n"
        + "    <p:spTree>\n"
        + "      <p:sp/>\n"
        + "      <p:sp/>\n"
        + "      <p:sp id=\"7\"/>\n"
        + "      <p:sp id=\"8\"/>\n"
        + "    </p:spTree>\n"
        + "  </p:cSld>\n"
        + "</p:sld>";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static MemoryStream Utf8(string xml)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(xml));
    }

    private static (OperationScope Scope, RecordingDiagnosticsSink Sink) NewScope(ResourceLimits? limits = null, CancellationToken cancellation = default)
    {
        var sink = new RecordingDiagnosticsSink();
        return (new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancellation), sink);
    }

    // Reads every node and returns the element path at each element start, in document order.
    private static List<string> ElementPaths(PptxPartReader reader)
    {
        var paths = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                paths.Add(reader.Path.ToString());
            }
        }

        return paths;
    }

    private static void ReadToEnd(PptxPartReader reader)
    {
        while (reader.Read())
        {
        }
    }

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string Wide(int elements)
    {
        var builder = new StringBuilder("<p:sld xmlns:p=\"" + P + "\">");
        for (int i = 0; i < elements; i++)
        {
            builder.Append("<p:x/>");
        }

        return builder.Append("</p:sld>").ToString();
    }

    private sealed class RecordingSink : IMcePreservationSink
    {
        public List<string> Ignored { get; } = [];

        public List<AlternateContentRecord> Blocks { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Ignored.Add(rawXml);
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Blocks.Add(record);
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
        }
    }

    // ---- secure reader: DTD, depth and size limits ------------------------------------------------------------------------------------

    [TestMethod]
    public void DocumentTypeDeclaration_IsRejected()
    {
        // A DTD with an external entity: it is an XML error at the first read, so the entity is never declared or fetched.
        string xml = "<!DOCTYPE p:sld [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><p:sld xmlns:p=\"" + P + "\">&xxe;</p:sld>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            Assert.ThrowsExactly<XmlException>(() => ReadToEnd(reader));
        }
    }

    [TestMethod]
    public void InternalEntityDeclaration_IsRejected()
    {
        // An expansion bomb needs a DTD to declare its entities; the declaration itself is refused.
        string xml = "<!DOCTYPE lolz [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">]><lolz>&b;</lolz>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            Assert.ThrowsExactly<XmlException>(() => ReadToEnd(reader));
        }
    }

    [TestMethod]
    public void PartLongerThanTheLimit_FailsWithPs0511NamingThePart()
    {
        // 600 elements of 6 characters are over 3,600 bytes; the limit is 1,000.
        string xml = Wide(600);
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope(ResourceLimits.Server with { MaxXmlPartBytes = 1000 });
        using (scope)
        {
            var context = new PptxReadContext(scope);
            // The limit is checked on the first bytes that are read, which is when the stack is built.
            Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
            {
                using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);
                ReadToEnd(reader);
            });

            Assert.Contains("PS0511", sink.Codes);
            Assert.AreEqual(SlidePart, sink.Diagnostics.First(static d => d.Code.Value == "PS0511").Location?.PartName);
        }
    }

    [TestMethod]
    public void ElementDeeperThanTheLimit_FailsWithPs0511AndNamesThePart()
    {
        // The limit is 3 levels; <d> is the fourth.
        string xml = "<p:a xmlns:p=\"" + P + "\"><p:b><p:c><p:d/></p:c></p:b></p:a>";
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope(ResourceLimits.Server with { MaxXmlDepth = 3 });
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadToEnd(reader));

            Assert.Contains("PS0511", sink.Codes);
            Assert.AreEqual(SlidePart, sink.Diagnostics.First(static d => d.Code.Value == "PS0511").Location?.PartName);
        }
    }

    [TestMethod]
    public void ElementAtTheDepthLimit_IsRead()
    {
        string xml = "<p:a xmlns:p=\"" + P + "\"><p:b><p:c/></p:b></p:a>";
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope(ResourceLimits.Server with { MaxXmlDepth = 3 });
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            AssertSequence(ElementPaths(reader), "p:a", "p:a/p:b", "p:a/p:b/p:c");
            Assert.IsEmpty(sink.Codes);
        }
    }

    // ---- names: shared table, atomized, translated -----------------------------------------------------------------------------------

    [TestMethod]
    public void Names_AreTheInstancesOfTheSharedTable_AndCompareByReference()
    {
        // The document writes the PresentationML namespace with the prefix q; the names are those of the shared table all the same.
        string xml = "<q:sld xmlns:q=\"" + P + "\"><q:cSld><q:spTree/></q:cSld></q:sld>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            Assert.AreSame(context.Names.Table, reader.NameTable);
            Assert.IsTrue(reader.Read());
            Assert.AreSame(PptxNames.Sld, reader.LocalName);
            Assert.AreSame(PptxNames.PresentationMl, reader.NamespaceURI);
            Assert.IsTrue(reader.Read());
            Assert.AreSame(PptxNames.CSld, reader.LocalName);
            Assert.IsTrue(reader.Read());
            Assert.AreSame(PptxNames.SpTree, reader.LocalName);
            Assert.AreEqual("q", reader.Prefix);
            Assert.IsTrue(context.Names.IsAtomized(reader.Prefix));
        }
    }

    [TestMethod]
    public void Names_AreTheSameInstancesInEveryPartOfTheLoad()
    {
        // A name that no constant covers is atomized once: two parts, two readers, one instance.
        string first = "<q:sld xmlns:q=\"" + P + "\"><q:vendorThing/></q:sld>";
        string second = "<q:notes xmlns:q=\"" + P + "\"><q:vendorThing/></q:notes>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            string? fromFirst = null;
            string? fromSecond = null;
            using (PptxPartReader reader = context.OpenStream(Utf8(first), SlidePart, ownsStream: true))
            {
                reader.Read();
                reader.Read();
                fromFirst = reader.LocalName;
            }

            using (PptxPartReader reader = context.OpenStream(Utf8(second), "/ppt/notesSlides/notesSlide1.xml", ownsStream: true))
            {
                reader.Read();
                Assert.AreSame(PptxNames.Notes, reader.LocalName);
                reader.Read();
                fromSecond = reader.LocalName;
            }

            Assert.AreEqual("vendorThing", fromFirst);
            Assert.AreSame(fromFirst, fromSecond);
            Assert.IsTrue(context.Names.IsAtomized(fromFirst));
            Assert.AreSame(fromFirst, context.Names.Atomize(new string("vendorThing".AsSpan())));
        }
    }

    [TestMethod]
    public void AdditionalNames_AreAddedToTheTableBeforeAnyPartIsRead()
    {
        string xml = "<p:sld xmlns:p=\"" + P + "\"><p:fancy/></p:sld>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var names = new PptxNameTable(["fancy"]);
            string expected = names.Atomize("fancy");
            var context = new PptxReadContext(scope, names);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);
            reader.Read();
            reader.Read();

            Assert.AreSame(expected, reader.LocalName);
        }
    }

    [TestMethod]
    public void StrictNamespaces_ReachTheMapperAsTransitionalNames()
    {
        // Strict elements and an attribute in the Strict relationships namespace, written with the usual prefixes.
        string xml =
            "<p:sld xmlns:p=\"" + PStrict + "\" xmlns:a=\"" + AStrict + "\" xmlns:r=\"" + RStrict + "\">"
            + "<p:cSld><p:spTree><p:pic><a:blip r:embed=\"rId2\"/></p:pic></p:spTree></p:cSld></p:sld>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            var seen = new List<string>();
            string? embedNamespace = null;
            string? embedValue = null;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                seen.Add(reader.NamespaceURI + "|" + reader.LocalName);
                if (reader.LocalName == "blip" && reader.MoveToAttribute("embed", R))
                {
                    embedNamespace = reader.NamespaceURI;
                    embedValue = reader.Value;
                    reader.MoveToElement();
                }
            }

            AssertSequence(seen, P + "|sld", P + "|cSld", P + "|spTree", P + "|pic", A + "|blip");
            Assert.AreEqual(R, embedNamespace);
            Assert.AreSame(PptxNames.Relationships, embedNamespace);
            Assert.AreEqual("rId2", embedValue);
        }
    }

    [TestMethod]
    public void StrictAndTransitionalDocuments_GiveTheSamePaths()
    {
        string strict = ShapeTree.Replace(P, PStrict, StringComparison.Ordinal).Replace(A, AStrict, StringComparison.Ordinal).Replace(R, RStrict, StringComparison.Ordinal);
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            List<string> transitional;
            List<string> translated;
            using (PptxPartReader reader = context.OpenStream(Utf8(ShapeTree), SlidePart, ownsStream: true))
            {
                transitional = ElementPaths(reader);
            }

            using (PptxPartReader reader = context.OpenStream(Utf8(strict), SlidePart, ownsStream: true))
            {
                translated = ElementPaths(reader);
            }

            CollectionAssert.AreEqual(transitional, translated);
            Assert.HasCount(7, translated);
        }
    }

    // ---- markup compatibility ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void MarkupCompatibility_SelectsTheBranch_RecordsTheBlocksAndLeavesOutIgnorableContent()
    {
        // a16 is understood: its choice is taken. zz is ignorable and not understood: the second block falls back to p:d, and zz:x is left out.
        string xml =
            "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\" xmlns:zz=\"urn:zz\" mc:Ignorable=\"zz\">"
            + "<mc:AlternateContent><mc:Choice Requires=\"a16\"><p:a/></mc:Choice><mc:Fallback><p:b/></mc:Fallback></mc:AlternateContent>"
            + "<mc:AlternateContent><mc:Choice Requires=\"zz\"><p:c/></mc:Choice><mc:Fallback><p:d/></mc:Fallback></mc:AlternateContent>"
            + "<zz:x/>"
            + "</p:sld>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            var sink = new RecordingSink();
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, sink, ownsStream: true);

            // The processed view shows the chosen branches in place of the blocks, so the paths do too.
            AssertSequence(ElementPaths(reader), "p:sld", "p:sld/p:a", "p:sld/p:d");

            Assert.HasCount(2, sink.Blocks);
            Assert.AreEqual(0, sink.Blocks[0].SelectedChoice);
            Assert.AreEqual(-1, sink.Blocks[1].SelectedChoice);
            Assert.HasCount(1, sink.Ignored);
            Assert.StartsWith("<zz:x", sink.Ignored[0], StringComparison.Ordinal);
            AssertSequence(reader.Mce.PartContext.Ignorable.Select(static pair => pair.Key).ToArray(), "zz");
        }
    }

    // ---- element paths -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ElementPath_IsTheOpenElements_WithPositionsAmongSiblingsOfTheSameName()
    {
        string xml =
            "<p:sld xmlns:p=\"" + P + "\"><p:cSld><p:spTree>"
            + "<p:sp/><p:grpSp><p:sp/><p:sp/></p:grpSp><p:sp/><p:sp/>"
            + "</p:spTree></p:cSld></p:sld>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            // The first element of a name has no index; the position counts the siblings of that name, grouped or not.
            AssertSequence(ElementPaths(reader),
                    "p:sld",
                    "p:sld/p:cSld",
                    "p:sld/p:cSld/p:spTree",
                    "p:sld/p:cSld/p:spTree/p:sp",
                    "p:sld/p:cSld/p:spTree/p:grpSp",
                    "p:sld/p:cSld/p:spTree/p:grpSp/p:sp",
                    "p:sld/p:cSld/p:spTree/p:grpSp/p:sp[2]",
                    "p:sld/p:cSld/p:spTree/p:sp[2]",
                    "p:sld/p:cSld/p:spTree/p:sp[3]");
        }
    }

    [TestMethod]
    public void ElementPath_UsesTheConventionalPrefix_NotTheOneTheDocumentChose()
    {
        // q is PresentationML, d is DrawingML, the vendor namespace keeps its prefix, and an element in no namespace has none.
        string xml =
            "<q:sld xmlns:q=\"" + P + "\" xmlns:d=\"" + A + "\" xmlns:v=\"urn:vendor\" xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\">"
            + "<d:ext/><v:thing/><p14:creationId/><plain xmlns=\"\"/></q:sld>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            AssertSequence(ElementPaths(reader), "p:sld", "p:sld/a:ext", "p:sld/v:thing", "p:sld/p14:creationId", "p:sld/plain");
        }
    }

    [TestMethod]
    public void ElementPath_StaysOnAnElementUntilTheNextRead_AndLeavesWhenItEnds()
    {
        string xml = "<p:sld xmlns:p=\"" + P + "\"><p:cSld><p:spTree/>text<!--c--></p:cSld></p:sld>";
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);
            var seen = new List<string>();
            while (reader.Read())
            {
                seen.Add(reader.NodeType + " " + reader.Path);
            }

            // An end tag is still inside its element, an empty element ends with itself, and text and comments belong to the element that holds them.
            AssertSequence(seen,
                    "Element p:sld",
                    "Element p:sld/p:cSld",
                    "Element p:sld/p:cSld/p:spTree",
                    "Text p:sld/p:cSld",
                    "Comment p:sld/p:cSld",
                    "EndElement p:sld/p:cSld",
                    "EndElement p:sld");
            Assert.AreEqual(0, reader.Path.Depth);
        }
    }

    [TestMethod]
    public void Report_CarriesPartLineColumnAndElementPath()
    {
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(ShapeTree), SlidePart, ownsStream: true);
            int shapes = 0;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "sp" && ++shapes == 3)
                {
                    reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
                    break;
                }
            }

            Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
            Assert.AreEqual("PS2108", diagnostic.Code.Value);
            Assert.IsNotNull(diagnostic.Location);
            Assert.AreEqual(SlidePart, diagnostic.Location.PartName);
            Assert.AreEqual(6, diagnostic.Location.Line);
            Assert.AreEqual(8, diagnostic.Location.Column);
            Assert.AreEqual("p:sld/p:cSld/p:spTree/p:sp[3]", diagnostic.Location.XmlPath);
        }
    }

    [TestMethod]
    public void Report_OnAnAttribute_AddsTheAttributeToThePath()
    {
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(ShapeTree), SlidePart, ownsStream: true);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.GetAttribute("id") == "8")
                {
                    Assert.IsTrue(reader.MoveToAttribute("id"));
                    reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
                    break;
                }
            }

            Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
            Assert.AreEqual("p:sld/p:cSld/p:spTree/p:sp[4]/@id", diagnostic.Location?.XmlPath);
            Assert.AreEqual(7, diagnostic.Location?.Line);
        }
    }

    [TestMethod]
    public void CurrentLocation_NamesTheAttributeThatTheCallerGives()
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(ShapeTree), SlidePart, ownsStream: true);
            reader.Read();
            reader.Read();
            reader.Read();

            Assert.AreEqual("p:sld/p:cSld/@val", reader.CurrentLocation("val").XmlPath);
            Assert.AreEqual("p:sld/p:cSld", reader.CurrentLocation().XmlPath);
        }
    }

    [TestMethod]
    public void CurrentLocation_BeforeTheFirstNode_HasNoPath()
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(ShapeTree), SlidePart, ownsStream: true);

            DiagnosticLocation location = reader.CurrentLocation();

            Assert.AreEqual(SlidePart, location.PartName);
            Assert.IsNull(location.XmlPath);
        }
    }

    // ---- cancellation -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Cancellation_IsCheckedEvery4096Nodes()
    {
        Assert.AreEqual(4096, PptxReadContext.CancellationInterval);
    }

    [TestMethod]
    public void CancelledToken_StopsTheStackWithinTheInterval()
    {
        // The wrapped readers look more often than the interval; the stack as a whole stops at once and well within 4,096 nodes.
        string xml = Wide(10_000);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        (OperationScope scope, _) = NewScope(cancellation: cancellation.Token);
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(() => ReadToEnd(reader));

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            Assert.IsLessThanOrEqualTo(PptxReadContext.CancellationInterval, reader.NodesRead);
        }
    }

    [TestMethod]
    public void TokenCancelledWhileReading_StopsWithinTheInterval()
    {
        string xml = Wide(20_000);
        using var cancellation = new CancellationTokenSource();
        (OperationScope scope, _) = NewScope(cancellation: cancellation.Token);
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);
            long cancelledAt = -1;

            Assert.ThrowsExactly<OperationCanceledException>(() =>
            {
                while (reader.Read())
                {
                    if (reader.NodesRead == 100)
                    {
                        cancelledAt = reader.NodesRead;
                        cancellation.Cancel();
                    }
                }
            });

            Assert.AreEqual(100, cancelledAt);
            Assert.IsLessThan(20_000, reader.NodesRead);
            Assert.IsLessThanOrEqualTo(cancelledAt + PptxReadContext.CancellationInterval, reader.NodesRead);
        }
    }

    [TestMethod]
    public void PartReaderItself_ChecksTheTokenOnEvery4096thRead()
    {
        // Over a bare framework reader, which checks nothing, the part reader's own check is the only one. The token was cancelled before the first
        // read; the 4,096th call of Read looks at it and throws, after 4,095 nodes.
        string xml = Wide(10_000);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        (OperationScope scope, _) = NewScope(cancellation: cancellation.Token);
        using (scope)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            var mce = new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), new MceOptions(), sink: null, scope, SlidePart);
            using var reader = new PptxPartReader(mce, new PptxNameTable(), scope, SlidePart, ownedStream: null, PptxReadContext.CancellationInterval);

            Assert.ThrowsExactly<OperationCanceledException>(() => ReadToEnd(reader));

            Assert.AreEqual(PptxReadContext.CancellationInterval - 1, reader.NodesRead);
        }
    }

    [TestMethod]
    public void UncancelledOperation_ReadsAWholePartOfManyNodes()
    {
        string xml = Wide(20_000);
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(Utf8(xml), SlidePart, ownsStream: true);

            ReadToEnd(reader);

            // Start tag and end tag of the root, and one node for each of the 20,000 empty elements.
            Assert.AreEqual(20_002, reader.NodesRead);
            Assert.IsEmpty(sink.Codes);
        }
    }

    // ---- parts and streams ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void OpenPart_ReadsThePartOfAPackage()
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n" + ShapeTree;
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", "<p:presentation xmlns:p=\"" + P + "\"/>"));
        builder.AddPart(new BuilderPart(SlidePart, "application/vnd.openxmlformats-officedocument.presentationml.slide+xml", xml));
        using var source = new MemoryStream(builder.Build());
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        using (var package = OpcPackage.Open(source, PackageReadOptions.Default, scope))
        {
            var context = new PptxReadContext(scope);
            OpcPart part = package.GetPart(PartName.Parse(SlidePart))!;
            using PptxPartReader reader = context.OpenPart(part);

            Assert.AreEqual(SlidePart, reader.PartName);
            Assert.HasCount(7, ElementPaths(reader));
            Assert.IsEmpty(sink.Codes);
        }
    }

    [TestMethod]
    public void OpenPart_PartsOfAnyLength_ReadAsTheSameBytesDoThroughOpenStream_AndShareTheNames()
    {
        // The part reader tells the length of the part to the XML reader, which sizes its buffers to a short part: a tiny part, a part just under and just
        // over the 4,096 bytes of the default buffers and a long one read as the same bytes read from a stream, and every one atomizes its names in the table.
        string Slide(int shapes)
        {
            var builder = new StringBuilder("<p:sld xmlns:p=\"" + P + "\"><p:cSld><p:spTree>");
            for (int i = 0; i < shapes; i++)
            {
                builder.Append("<p:sp id=\"").Append(i).Append("\"><p:vendorThing/></p:sp>");
            }

            return builder.Append("</p:spTree></p:cSld></p:sld>").ToString();
        }

        int[] shapeCounts = [0, 10, 90, 120, 400];
        string[] documents = [.. shapeCounts.Select(Slide)];
        Assert.IsTrue(Encoding.UTF8.GetByteCount(documents[2]) < 4096, "The third part is under the default buffer size.");
        Assert.IsTrue(Encoding.UTF8.GetByteCount(documents[3]) > 4096, "The fourth part is over the default buffer size.");
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", "<p:presentation xmlns:p=\"" + P + "\"/>"));
        for (int i = 0; i < documents.Length; i++)
        {
            builder.AddPart(new BuilderPart(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/ppt/slides/slide{i + 1}.xml"), "application/vnd.openxmlformats-officedocument.presentationml.slide+xml", documents[i]));
        }

        using var source = new MemoryStream(builder.Build());
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        using (var package = OpcPackage.Open(source, PackageReadOptions.Default, scope))
        {
            var context = new PptxReadContext(scope);
            string? vendor = null;
            for (int i = 0; i < documents.Length; i++)
            {
                OpcPart part = package.GetPart(PartName.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/ppt/slides/slide{i + 1}.xml")))!;
                List<string> viaStream;
                using (PptxPartReader reader = context.OpenStream(Utf8(documents[i]), part.Name.Value, ownsStream: true))
                {
                    viaStream = ElementPaths(reader);
                }

                using PptxPartReader viaPart = context.OpenPart(part);
                Assert.AreEqual((long)Encoding.UTF8.GetByteCount(documents[i]), part.Length);
                string? first = null;
                var paths = new List<string>();
                while (viaPart.Read())
                {
                    if (viaPart.NodeType == XmlNodeType.Element)
                    {
                        paths.Add(viaPart.Path.ToString());
                        if (viaPart.LocalName == "vendorThing")
                        {
                            first ??= viaPart.LocalName;
                        }
                    }
                }

                CollectionAssert.AreEqual(viaStream, paths);
                Assert.HasCount(3 + (2 * shapeCounts[i]), paths);
                if (first is not null)
                {
                    vendor ??= first;
                    Assert.AreSame(vendor, first);
                    Assert.IsTrue(context.Names.IsAtomized(first));
                }
            }

            Assert.IsEmpty(sink.Codes);
        }
    }
    [TestMethod]
    public void OwnedStream_IsDisposedWithTheReader_AndABorrowedStreamIsNot()
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);
            MemoryStream owned = Utf8(ShapeTree);
            MemoryStream borrowed = Utf8(ShapeTree);
            using (PptxPartReader reader = context.OpenStream(owned, SlidePart, ownsStream: true))
            {
                ReadToEnd(reader);
            }

            using (PptxPartReader reader = context.OpenStream(borrowed, SlidePart, ownsStream: false))
            {
                ReadToEnd(reader);
            }

            Assert.IsFalse(owned.CanRead);
            Assert.IsTrue(borrowed.CanRead);
            borrowed.Dispose();
        }
    }

    [TestMethod]
    public void Arguments_ThatAreNull_Throw()
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            var context = new PptxReadContext(scope);

            Assert.ThrowsExactly<ArgumentNullException>(() => new PptxReadContext(null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => context.OpenPart(null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => context.OpenStream(null!, SlidePart));
            Assert.ThrowsExactly<ArgumentNullException>(() => context.OpenStream(new MemoryStream(), null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => new PptxNameTable().Atomize(null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => new ElementPath().Push(null!, "a", string.Empty));
        }
    }

    // ---- the name table ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NameTable_HoldsTheConstantsAsTheirOwnInstances()
    {
        var names = new PptxNameTable();

        foreach (string name in (string[])[PptxNames.PresentationMl, PptxNames.DrawingMl, PptxNames.Relationships, PptxNames.MarkupCompatibility, PptxNames.Sld, PptxNames.SpTree, PptxNames.ModifyVerifier, PptxNames.Fallback])
        {
            Assert.AreSame(name, names.Atomize(new string(name.AsSpan())), name);
            Assert.IsTrue(names.IsAtomized(name), name);
        }

        Assert.IsFalse(names.IsAtomized(new string("sld".AsSpan())));
        Assert.IsFalse(names.IsAtomized(null));
        Assert.AreSame(string.Empty, names.Atomize(string.Empty));
    }

    [TestMethod]
    public void NameTable_GivesTheConventionalPrefixes()
    {
        Assert.AreEqual("p", PptxNameTable.GetCanonicalPrefix(P));
        Assert.AreEqual("a", PptxNameTable.GetCanonicalPrefix(A));
        Assert.AreEqual("r", PptxNameTable.GetCanonicalPrefix(R));
        Assert.AreEqual("mc", PptxNameTable.GetCanonicalPrefix(Mc));
        Assert.AreEqual("a16", PptxNameTable.GetCanonicalPrefix(A16));
        Assert.AreEqual("p14", PptxNameTable.GetCanonicalPrefix("http://schemas.microsoft.com/office/powerpoint/2010/main"));
        Assert.AreEqual("p15", PptxNameTable.GetCanonicalPrefix("http://schemas.microsoft.com/office/powerpoint/2012/main"));
        Assert.AreEqual("p188", PptxNameTable.GetCanonicalPrefix("http://schemas.microsoft.com/office/powerpoint/2018/8/main"));
        Assert.AreEqual("a14", PptxNameTable.GetCanonicalPrefix("http://schemas.microsoft.com/office/drawing/2010/main"));
        Assert.AreEqual("thm15", PptxNameTable.GetCanonicalPrefix("http://schemas.microsoft.com/office/thememl/2012/main"));
        Assert.AreEqual("xml", PptxNameTable.GetCanonicalPrefix("http://www.w3.org/XML/1998/namespace"));
        Assert.IsNull(PptxNameTable.GetCanonicalPrefix("urn:vendor"));
        Assert.IsNull(PptxNameTable.GetCanonicalPrefix(PStrict), "Strict namespaces are translated before a path is built.");
    }

    // ---- ElementPath on its own -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ElementPath_Standalone_PushPopAndIndex()
    {
        var path = new ElementPath();
        Assert.AreEqual(string.Empty, path.ToString());
        Assert.IsNull(path.LocalName);
        Assert.AreEqual(0, path.Index);

        path.Push("urn:x", "root", "x");
        path.Push("urn:x", "item", "x");
        path.Pop();
        path.Push("urn:x", "item", "x");
        path.Pop();
        path.Push("urn:y", "item", "y");
        path.Pop();
        path.Push("urn:x", "item", "x");

        // The same name in the same namespace counts: items 1, 2 and 3; the one in another namespace is the first of its name.
        Assert.AreEqual("x:root/x:item[3]", path.ToString());
        Assert.AreEqual("item", path.LocalName);
        Assert.AreEqual("urn:x", path.NamespaceUri);
        Assert.AreEqual(3, path.Index);

        path.Clear();
        Assert.AreEqual(0, path.Depth);
        Assert.AreEqual(string.Empty, path.ToString());
        path.Pop();
        Assert.AreEqual(0, path.Depth);
    }

    [TestMethod]
    public void ElementPath_ForgetsTheChildrenOfAnElementThatClosed()
    {
        var path = new ElementPath();
        path.Push(string.Empty, "r", string.Empty);
        path.Push(string.Empty, "a", string.Empty);
        path.Push(string.Empty, "c", string.Empty);
        path.Pop();
        path.Push(string.Empty, "c", string.Empty);
        path.Pop();
        path.Pop();

        // A new <a> is the second a of r, and its first c is the first c of that a.
        path.Push(string.Empty, "a", string.Empty);
        path.Push(string.Empty, "c", string.Empty);

        Assert.AreEqual("r/a[2]/c", path.ToString());
    }

    [TestMethod]
    public void ElementPath_CountsSiblingsOfManyDistinctNames()
    {
        var path = new ElementPath();
        path.Push(string.Empty, "root", string.Empty);

        // Twenty distinct names are more than the short list holds; each is counted all the same, and each comes back with its own count.
        for (int round = 1; round <= 3; round++)
        {
            for (int name = 0; name < 20; name++)
            {
                path.Push(string.Empty, "n" + name, string.Empty);
                Assert.AreEqual(round, path.Index, "n" + name + " round " + round);
                path.Pop();
            }
        }

        path.Push(string.Empty, "n13", string.Empty);
        Assert.AreEqual("root/n13[4]", path.ToString());
    }

    [TestMethod]
    public void ElementPath_StopsCountingNewNamesBeyondTheBound_ButKeepsCountingTheTrackedOnes()
    {
        var path = new ElementPath();
        path.Push(string.Empty, "root", string.Empty);
        for (int name = 0; name < ElementPath.MaxTrackedNames + 10; name++)
        {
            path.Push(string.Empty, "n" + name, string.Empty);
            path.Pop();
        }

        path.Push(string.Empty, "n0", string.Empty);
        Assert.AreEqual(2, path.Index, "A tracked name goes on counting.");
        path.Pop();

        path.Push(string.Empty, "n" + (ElementPath.MaxTrackedNames + 5), string.Empty);
        Assert.AreEqual(1, path.Index, "A name beyond the bound is shown without an index.");
        Assert.AreEqual("root/n" + (ElementPath.MaxTrackedNames + 5), path.ToString());
    }

    [TestMethod]
    public void ElementPath_GrowsWithTheDepth()
    {
        var path = new ElementPath();
        var expected = new StringBuilder();
        for (int depth = 0; depth < 100; depth++)
        {
            path.Push("urn:x", "e" + depth, "x");
            expected.Append(depth == 0 ? string.Empty : "/").Append("x:e").Append(depth);
        }

        Assert.AreEqual(100, path.Depth);
        Assert.AreEqual(expected.ToString(), path.ToString());
    }
}
