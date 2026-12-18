// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Enhancements;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization;

/// <summary>
/// The XLIFF reader (T40.19.04, FR-ENH-404, FR-ENH-407): documents that other tools return (prefixes, attribute order, notes, metadata,
/// unknown modules, several files, nested groups), the inline codes of the standard, DTDs and entities, the limits on units and nesting,
/// malformed documents, and reading what the writer wrote. XML is written in the tests by hand from the XLIFF 2.1 core specification;
/// the round trip compares with the inline model of the mapper, not with anything the reader makes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-404")]
[Requirement("FR-ENH-407")]
public sealed class XliffReaderTests
{
    private const string Ns = "urn:oasis:names:tc:xliff:document:2.0";
    private const string Head = "<xliff xmlns='" + Ns + "' version='2.1' srcLang='en' trgLang='de'>";
    private const string FileOpen = Head + "<file id='f'>";
    private const string FileClose = "</file></xliff>";
    private const string SourceOpen = FileOpen + "<unit id='u'><segment><source>";
    private const string SourceClose = "</source></segment></unit>" + FileClose;

    private static readonly Guid s_seed = new("8d3f60a1-2b74-4c19-95e8-d07a1c6b3f52");

    // ------------------------------------------------------------------ helpers

    private static (XliffDocument Document, CollectingDiagnosticsSink Sink) Read(string xml, XliffLimits? limits = null)
    {
        return Read(Encoding.UTF8.GetBytes(xml), limits);
    }

    private static (XliffDocument Document, CollectingDiagnosticsSink Sink) Read(byte[] bytes, XliffLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(bytes);
        XliffDocument document = XliffReader.Read(stream, limits ?? XliffLimits.Default, scope);
        scope.Complete();
        return (document, sink);
    }

    private static (T Exception, CollectingDiagnosticsSink Sink) Fails<T>(string xml, XliffLimits? limits = null)
        where T : PowerSharpException
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        T exception = Assert.Throws<T>(() => XliffReader.Read(stream, limits ?? XliffLimits.Default, scope));
        return (exception, sink);
    }

    private static CorruptDocumentException Malformed(string xml)
    {
        (CorruptDocumentException exception, CollectingDiagnosticsSink sink) = Fails<CorruptDocumentException>(xml);
        Assert.AreEqual("PSA4008", exception.Code.Value);
        Assert.IsTrue(
            sink.Diagnostics.Any(static d => d.Code.Value == "PSA4008" && d.Severity == DiagnosticSeverity.Error),
            "The failure is reported before it is thrown.");
        return exception;
    }

    private static XliffReadContent OnlySource(string xml)
    {
        XliffDocument document = Read(xml).Document;
        return document.Units.Single().Segments.Single().Source;
    }

    private static XliffReadCode Code(XliffReadNode node)
    {
        return Assert.IsInstanceOfType<XliffReadCode>(node);
    }

    private static string Text(XliffReadNode node)
    {
        return Assert.IsInstanceOfType<XliffReadText>(node).Text;
    }

    private static string Nested(int depth, string element = "pc")
    {
        var builder = new StringBuilder();
        for (int i = 0; i < depth; i++)
        {
            _ = builder.Append(CultureInfo.InvariantCulture, $"<{element} id='{i + 1}'>");
        }

        _ = builder.Append("core");
        for (int i = depth - 1; i >= 0; i--)
        {
            _ = builder.Append(CultureInfo.InvariantCulture, $"</{element}>");
        }

        return builder.ToString();
    }

    // ------------------------------------------------------------------ valid documents

    [TestMethod]
    public void Read_FileInTheShapeOfTheWriter_GivesUnitsDataAndCodes()
    {
        const string XliffText = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"
            + "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en-US\" trgLang=\"de-DE\">"
            + "<file id=\"f1\" xml:space=\"preserve\"><group id=\"s256\" type=\"ps:slide\">"
            + "<unit id=\"s256-sh4-p0\"><segment><source>Agenda</source></segment></unit>"
            + "<unit id=\"s256-sh4-p1\"><originalData><data id=\"d1\">rPr;b=1</data><data id=\"d2\">fld;type=slidenum;text=3</data></originalData>"
            + "<segment><source>Hello <pc id=\"1\" type=\"fmt\" subType=\"xlf:b\" dataRefStart=\"d1\">bold</pc> &amp; &lt;x&gt;"
            + "<ph id=\"2\" type=\"fmt\" subType=\"xlf:lb\" canDelete=\"no\" disp=\"line break\" />end"
            + "<ph id=\"3\" type=\"other\" subType=\"ps:slide-number\" canCopy=\"no\" canDelete=\"no\" dataRef=\"d2\" equiv=\"3\" disp=\"slide number\" />"
            + "</source></segment></unit></group></file></xliff>";

        (XliffDocument document, CollectingDiagnosticsSink sink) = Read(XliffText);

        Assert.AreEqual("2.1", document.Version);
        Assert.AreEqual("en-US", document.SourceLanguage);
        Assert.AreEqual("de-DE", document.TargetLanguage);
        Assert.AreEqual("f1", document.Files.Single().Id);
        Assert.IsNull(document.Files.Single().Original);
        Assert.AreEqual(2, document.Units.Count);
        Assert.AreEqual(0, sink.Diagnostics.Count, "A clean document reports nothing.");

        XliffReadUnit first = document.Units[0];
        Assert.AreEqual("s256-sh4-p0", first.Id);
        Assert.AreEqual("s256", first.Group!.Id);
        Assert.AreEqual("ps:slide", first.Group.Type);
        Assert.IsNull(first.Group.Parent);
        Assert.AreSame(document.Files[0], first.File);
        XliffReadSegment onlySegment = first.Segments.Single();
        Assert.IsFalse(onlySegment.IsIgnorable);
        Assert.IsNull(onlySegment.Target);
        Assert.AreEqual("Agenda", onlySegment.Source.ToPlainText());
        Assert.AreEqual(0, first.Data.Count);

        XliffReadUnit second = document.Units[1];
        Assert.AreEqual("rPr;b=1", second.FindData("d1")!.Value);
        Assert.AreEqual("fld;type=slidenum;text=3", second.FindData("d2")!.Value);
        Assert.IsNull(second.FindData("d3"));
        IReadOnlyList<XliffReadNode> nodes = second.Segments.Single().Source.Nodes;
        Assert.AreEqual(6, nodes.Count);
        Assert.AreEqual("Hello ", Text(nodes[0]));
        XliffReadCode bold = Code(nodes[1]);
        Assert.AreEqual(XliffReadCodeKind.Paired, bold.Kind);
        Assert.AreEqual("1", bold.Id);
        Assert.AreEqual("fmt", bold.Type);
        Assert.AreEqual("xlf:b", bold.SubType);
        Assert.AreEqual("d1", bold.DataRef);
        Assert.IsTrue(bold.CanCopy && bold.CanDelete);
        Assert.AreEqual(XliffReorder.Yes, bold.CanReorder);
        Assert.AreEqual("bold", Text(bold.Children.Single()));
        Assert.AreEqual(" & <x>", Text(nodes[2]));
        XliffReadCode lineBreak = Code(nodes[3]);
        Assert.AreEqual(XliffReadCodeKind.Placeholder, lineBreak.Kind);
        Assert.AreEqual("xlf:lb", lineBreak.SubType);
        Assert.IsFalse(lineBreak.CanDelete);
        Assert.IsTrue(lineBreak.CanCopy);
        Assert.AreEqual("line break", lineBreak.Display);
        Assert.IsNull(lineBreak.DataRef);
        Assert.AreEqual("end", Text(nodes[4]));
        XliffReadCode field = Code(nodes[5]);
        Assert.AreEqual("d2", field.DataRef);
        Assert.AreEqual("3", field.EquivalentText);
        Assert.IsFalse(field.CanCopy);
        Assert.IsFalse(field.CanDelete);
        Assert.AreEqual("Hello bold & <x>end", second.Segments.Single().Source.ToPlainText());
    }

    [TestMethod]
    public void Read_FileFromAnotherTool_AcceptsPrefixesOrderNotesMetadataAndUnknownModules()
    {
        const string XliffText = """
            <?xml version='1.0' encoding='utf-8'?>
            <!-- exported by some tool -->
            <?acme-pi some data?>
            <x:xliff version='2.0' srcLang='en' trgLang='fr' xmlns:x='urn:oasis:names:tc:xliff:document:2.0'
                     xmlns:mda='urn:oasis:names:tc:xliff:metadata:2.0' xmlns:fs='urn:oasis:names:tc:xliff:fs:2.0'
                     xmlns:acme='http://example.com/acme'>
              <x:file original='deck.pptx' id='a'>
                <x:skeleton href='deck.skl'/>
                <x:notes><x:note id='n1'>A note on the file</x:note></x:notes>
                <mda:metadata><mda:metaGroup category='c'><mda:meta type='t'>v</mda:meta></mda:metaGroup></mda:metadata>
                <acme:extra><x:unit id='decoy'><x:segment><x:source>Decoy</x:source></x:segment></x:unit></acme:extra>
                <x:group name='outer' id='g1' type='ps:slide' acme:flag='1'>
                  <x:notes><x:note>note</x:note></x:notes>
                  <x:group id='g2' translate='no'>
                    <x:unit type='ps:x' id='u1' name='first' fs:fs='b'>
                      <x:notes><x:note>on the unit</x:note></x:notes>
                      <mda:metadata/>
                      <x:originalData>
                        <x:data id='d1'>&lt;b&gt;</x:data>
                        <x:data id='d2'><x:cp hex='0001'/>x</x:data>
                      </x:originalData>
                      <x:segment id='1' state='translated' subState='acme:x' canResegment='no'>
                        <x:source xml:lang='en'>Hello <x:pc dispEnd='&lt;/b&gt;' id='1' canReorder='firstNo' dataRefEnd='d2' dataRefStart='d1' type='fmt' equivStart='[' equivEnd=']'>big <x:mrk id='m1' type='term' ref='http://example.com/t' value='v' translate='no'>world</x:mrk></x:pc>!<x:sc id='2' dataRef='d1' canCopy='no'/>tail<x:ec startRef='2' dataRef='d2'/><x:sm id='3' type='comment' value='n1'/>annot<x:em startRef='3'/></x:source>
                        <x:target xml:lang='fr'>Bonjour <x:pc id='1' dataRefStart='d1' dataRefEnd='d2'>grand <x:mrk id='m1' type='term'>monde</x:mrk></x:pc> !</x:target>
                      </x:segment>
                      <x:ignorable><x:source> </x:source></x:ignorable>
                      <x:segment><x:source>Second</x:source></x:segment>
                    </x:unit>
                  </x:group>
                  <x:unit id='u2'><x:segment><x:source/></x:segment></x:unit>
                </x:group>
              </x:file>
              <x:file id='b'>
                <x:unit id='u1'><x:segment><x:source>Same ID, other file</x:source></x:segment></x:unit>
              </x:file>
            </x:xliff>
            """;

        (XliffDocument document, CollectingDiagnosticsSink sink) = Read(XliffText);

        Assert.AreEqual("2.0", document.Version);
        Assert.AreEqual("fr", document.TargetLanguage);
        Assert.AreEqual(2, document.Files.Count);
        Assert.AreEqual("a", document.Files[0].Id);
        Assert.AreEqual("deck.pptx", document.Files[0].Original);
        Assert.AreEqual("b", document.Files[1].Id);
        Assert.AreEqual(0, sink.Diagnostics.Count);
        Assert.AreEqual("u1,u2,u1", string.Join(',', document.Units.Select(static u => u.Id)), "The unit of the unknown module is not a unit.");
        Assert.AreSame(document.Files[1], document.Units[2].File);

        XliffReadUnit first = document.Units[0];
        Assert.AreEqual("first", first.Name);
        Assert.AreEqual("ps:x", first.Type);
        Assert.AreEqual("g2", first.Group!.Id);
        Assert.AreEqual("g1", first.Group.Parent!.Id);
        Assert.AreEqual("outer", first.Group.Parent.Name);
        Assert.IsNull(first.Group.Parent.Parent);
        Assert.IsFalse(first.Translatable, "translate='no' on the group is inherited.");
        Assert.IsTrue(document.Units[1].Translatable, "translate='no' on a group reaches only the units inside it.");
        Assert.IsTrue(document.Units[2].Translatable);
        Assert.AreEqual("<b>", first.FindData("d1")!.Value);
        Assert.AreEqual("\u0001x", first.FindData("d2")!.Value, "A cp element is the character it names.");

        Assert.AreEqual(3, first.Segments.Count);
        XliffReadSegment segment = first.Segments[0];
        Assert.AreEqual("1", segment.Id);
        Assert.AreEqual("translated", segment.State);
        Assert.AreEqual("acme:x", segment.SubState);
        Assert.AreEqual("en", segment.Source.Language);
        Assert.IsTrue(first.Segments[1].IsIgnorable);
        Assert.AreEqual(" ", first.Segments[1].Source.ToPlainText());
        Assert.AreEqual("Second", first.Segments[2].Source.ToPlainText());

        IReadOnlyList<XliffReadNode> nodes = segment.Source.Nodes;
        Assert.AreEqual(9, nodes.Count);
        Assert.AreEqual("Hello ", Text(nodes[0]));
        XliffReadCode pair = Code(nodes[1]);
        Assert.AreEqual(XliffReadCodeKind.Paired, pair.Kind);
        Assert.AreEqual(XliffReorder.FirstNo, pair.CanReorder);
        Assert.AreEqual("d1", pair.DataRef);
        Assert.AreEqual("d2", pair.DataRefEnd);
        Assert.AreEqual("<\u002Fb>", pair.DisplayEnd);
        Assert.AreEqual("[", pair.EquivalentText);
        Assert.AreEqual("]", pair.EquivalentTextEnd);
        Assert.AreEqual(2, pair.Children.Count);
        Assert.AreEqual("big ", Text(pair.Children[0]));
        XliffReadCode marker = Code(pair.Children[1]);
        Assert.AreEqual(XliffReadCodeKind.Marker, marker.Kind);
        Assert.AreEqual("m1", marker.Id);
        Assert.AreEqual("term", marker.Type);
        Assert.AreEqual("http://example.com/t", marker.Reference);
        Assert.AreEqual("v", marker.Value);
        Assert.AreEqual(false, marker.Translate);
        Assert.AreEqual("world", Text(marker.Children.Single()));
        Assert.AreEqual("!", Text(nodes[2]));
        XliffReadCode start = Code(nodes[3]);
        Assert.AreEqual(XliffReadCodeKind.Start, start.Kind);
        Assert.AreEqual("2", start.Id);
        Assert.AreEqual("d1", start.DataRef);
        Assert.IsFalse(start.CanCopy);
        Assert.IsFalse(start.IsIsolated);
        Assert.AreEqual("tail", Text(nodes[4]));
        XliffReadCode end = Code(nodes[5]);
        Assert.AreEqual(XliffReadCodeKind.End, end.Kind);
        Assert.IsNull(end.Id);
        Assert.AreEqual("2", end.StartRef);
        Assert.AreEqual("d2", end.DataRef);
        XliffReadCode markerStart = Code(nodes[6]);
        Assert.AreEqual(XliffReadCodeKind.MarkerStart, markerStart.Kind);
        Assert.AreEqual("3", markerStart.Id);
        Assert.AreEqual("comment", markerStart.Type);
        Assert.AreEqual("n1", markerStart.Value);
        Assert.IsNull(markerStart.Translate);
        Assert.AreEqual("annot", Text(nodes[7]));
        XliffReadCode markerEnd = Code(nodes[8]);
        Assert.AreEqual(XliffReadCodeKind.MarkerEnd, markerEnd.Kind);
        Assert.AreEqual("3", markerEnd.StartRef);

        XliffReadContent target = segment.Target!;
        Assert.AreEqual("fr", target.Language);
        Assert.AreEqual("Bonjour grand monde !", target.ToPlainText());
        Assert.AreEqual(3, target.Nodes.Count);
        Assert.AreEqual("d2", Code(target.Nodes[1]).DataRefEnd);

        Assert.AreEqual(0, document.Units[1].Segments.Single().Source.Nodes.Count, "An empty source has no nodes.");
    }

    [TestMethod]
    public void Read_InlineEndMarkersAndIsolatedCodes_KeepTheirReferences()
    {
        XliffReadContent source = OnlySource(
            SourceOpen
            + "<sm id='1'/>a<sc id='2' isolated='yes'/>b<ec id='3' isolated='yes' canReorder='no'/>c<em startRef='1'/>"
            + SourceClose);

        IReadOnlyList<XliffReadNode> nodes = source.Nodes;
        Assert.AreEqual(7, nodes.Count);
        Assert.AreEqual(XliffReadCodeKind.MarkerStart, Code(nodes[0]).Kind);
        Assert.IsTrue(Code(nodes[2]).IsIsolated);
        XliffReadCode end = Code(nodes[4]);
        Assert.AreEqual("3", end.Id);
        Assert.IsTrue(end.IsIsolated);
        Assert.AreEqual(XliffReorder.No, end.CanReorder);
        XliffReadCode markerEnd = Code(nodes[6]);
        Assert.AreEqual(XliffReadCodeKind.MarkerEnd, markerEnd.Kind);
        Assert.IsNull(markerEnd.Id);
        Assert.AreEqual("1", markerEnd.StartRef);
    }

    [TestMethod]
    public void Read_CodePointsAndCharacterData_JoinAdjacentText()
    {
        XliffReadContent source = OnlySource(SourceOpen + "a<cp hex='0001'/>b<![CDATA[<c>]]><cp hex='1F600'/>&#x263A;&amp;" + SourceClose);

        XliffReadNode node = source.Nodes.Single();
        Assert.AreEqual("a\u0001b<c>\U0001F600\u263A&", Text(node));
    }

    [TestMethod]
    public void Read_WhiteSpace_IsContentInsideSourceAndNothingBetweenElements()
    {
        XliffDocument document = Read(
            Head + "\n  <file id='f'>\n    <unit id='u'>\n      <segment>\n        <source>  two  spaces\n and a line  </source>\n      </segment>\n    </unit>\n  </file>\n" + "</xliff>").Document;

        XliffReadNode node = document.Units.Single().Segments.Single().Source.Nodes.Single();
        Assert.AreEqual("  two  spaces\n and a line  ", Text(node));
    }

    [TestMethod]
    public void Read_WhiteSpaceOnlySource_IsOneTextNode()
    {
        XliffReadContent source = OnlySource(SourceOpen + " \t " + SourceClose);

        Assert.AreEqual(" \t ", Text(source.Nodes.Single()));
    }

    [TestMethod]
    public void Read_DefaultsOfTheFlags_AreThoseOfTheStandard()
    {
        XliffReadCode code = Code(OnlySource(SourceOpen + "<ph id='1'/>" + SourceClose).Nodes.Single());

        Assert.IsTrue(code.CanCopy);
        Assert.IsTrue(code.CanDelete);
        Assert.AreEqual(XliffReorder.Yes, code.CanReorder);
        Assert.IsFalse(code.IsIsolated);
        Assert.IsNull(code.Type);
        Assert.IsNull(code.SubType);
        Assert.IsNull(code.CopyOf);
        Assert.IsNull(code.EquivalentText);
    }

    [TestMethod]
    public void Read_CopyOfAndPlaceholderContent_AreKept()
    {
        XliffReadContent source = OnlySource(SourceOpen + "<ph id='1' type='fmt'/><ph id='2' copyOf='1'></ph>" + SourceClose);

        Assert.AreEqual("1", Code(source.Nodes[1]).CopyOf);
    }

    [TestMethod]
    public void Read_UnitsWithoutSegments_AreUnits()
    {
        XliffDocument document = Read(FileOpen + "<unit id='a'/><unit id='b'><originalData/></unit>" + FileClose).Document;

        Assert.AreEqual(2, document.Units.Count);
        Assert.AreEqual(0, document.Units[0].Segments.Count);
        Assert.AreEqual(0, document.Units[1].Data.Count);
    }

    [TestMethod]
    public void Read_FileWithoutUnits_IsAccepted()
    {
        XliffDocument document = Read(Head + "<file id='f'/><file id='g'></file></xliff>").Document;

        Assert.AreEqual(2, document.Files.Count);
        Assert.AreEqual(0, document.Units.Count);
    }

    [TestMethod]
    public void Read_FileTranslateNo_IsInheritedByItsUnitsAndGroupsMayOverrideIt()
    {
        XliffDocument document = Read(
            Head + "<file id='f' translate='no'><unit id='a'/><group id='g' translate='yes'><unit id='b'/></group><unit id='c'/></file></xliff>").Document;

        Assert.AreEqual("False,True,False", string.Join(',', document.Units.Select(static u => u.Translatable)));
    }

    [TestMethod]
    public void Read_Utf16Document_IsRead()
    {
        string xml = "<?xml version='1.0' encoding='utf-16'?>" + SourceOpen + "Gr\u00FC\u00DFe" + SourceClose;
        byte[] bytes = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)];

        XliffDocument document = Read(bytes).Document;

        Assert.AreEqual("Gr\u00FC\u00DFe", document.Units.Single().Segments.Single().Source.ToPlainText());
    }

    [TestMethod]
    public void Read_LeavesTheStreamOpenAndStartsWhereItIs()
    {
        byte[] bytes = [0xFF, .. Encoding.UTF8.GetBytes(SourceOpen + "x" + SourceClose)];
        using var stream = new MemoryStream(bytes);
        stream.Position = 1;
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));

        XliffDocument document = XliffReader.Read(stream, XliffLimits.Default, scope);

        Assert.AreEqual(1, document.Units.Count);
        Assert.IsTrue(stream.CanRead, "The caller's stream is not closed.");
    }

    // ------------------------------------------------------------------ DTDs and entities (FR-ENH-404)

    [TestMethod]
    [DataRow("<!DOCTYPE xliff [<!ENTITY a 'x'>]>", "", DisplayName = "internal subset")]
    [DataRow("<!DOCTYPE xliff SYSTEM 'http://localhost:9/xliff.dtd'>", "", DisplayName = "external DTD")]
    [DataRow("<!DOCTYPE xliff PUBLIC '-//x//y//EN' 'http://localhost:9/xliff.dtd'>", "", DisplayName = "public DTD")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY xxe SYSTEM 'file:///C:/Windows/win.ini'>]>", "&xxe;", DisplayName = "external entity")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY xxe SYSTEM 'http://localhost:9/secret'>]>", "&xxe;", DisplayName = "external entity by URL")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY % p SYSTEM 'http://localhost:9/p.dtd'> %p;]>", "", DisplayName = "external parameter entity")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY a 'aaaaaaaaaa'><!ENTITY b '&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;'><!ENTITY c '&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;'>]>", "&c;", DisplayName = "entity expansion")]
    public void Read_DtdOrEntity_IsRejectedWithPsa4008(string doctype, string content)
    {
        string xml = "<?xml version='1.0'?>" + doctype + SourceOpen + content + SourceClose;

        CorruptDocumentException exception = Malformed(xml);

        StringAssert.Contains(exception.Message, "DTD");
    }

    [TestMethod]
    public void Read_ReferenceToAnUndeclaredEntity_IsRejectedWithPsa4008()
    {
        _ = Malformed(SourceOpen + "a&nbsp;b" + SourceClose);
    }

    [TestMethod]
    public void Read_Dtd_IsReportedWithTheFrameworkErrorAsCause()
    {
        string xml = "<?xml version='1.0'?>\n<!DOCTYPE xliff [<!ENTITY a 'x'>]>\n" + SourceOpen + SourceClose;

        (CorruptDocumentException exception, CollectingDiagnosticsSink sink) = Fails<CorruptDocumentException>(xml);

        Diagnostic diagnostic = sink.Diagnostics.Single(static d => d.Code.Value == "PSA4008");
        Assert.AreEqual(DiagnosticCategory.SourceCorruption, diagnostic.Category);
        Assert.AreEqual(exception.Message, diagnostic.Message);
        Assert.IsInstanceOfType<System.Xml.XmlException>(exception.InnerException);
    }

    [TestMethod]
    public void Read_MalformedXml_NamesTheLineAndColumn()
    {
        string xml = "<?xml version='1.0'?>\n<xliff xmlns='" + Ns + "' version='2.1' srcLang='en'>\n  <file id='f'>\n</xliff>";

        (CorruptDocumentException exception, CollectingDiagnosticsSink sink) = Fails<CorruptDocumentException>(xml);

        Diagnostic diagnostic = sink.Diagnostics.Single(static d => d.Code.Value == "PSA4008");
        Assert.AreEqual(4, diagnostic.Location!.Line);
        Assert.IsGreaterThan(0, diagnostic.Location.Column!.Value);
        StringAssert.Contains(exception.Message, "line 4");
    }

    [TestMethod]
    public void Read_StructureError_NamesTheLine()
    {
        string xml = "<?xml version='1.0'?>\n<xliff xmlns='" + Ns + "' version='2.1' srcLang='en'>\n<file id='f'>\n<unit/>\n</file></xliff>";

        CorruptDocumentException exception = Malformed(xml);

        StringAssert.Contains(exception.Message, "unit element has no id attribute");
        StringAssert.Contains(exception.Message, "line 4");
    }

    // ------------------------------------------------------------------ the limits (FR-ENH-407)

    [TestMethod]
    public void Limits_DefaultsAreTheSpecifiedOnes()
    {
        Assert.AreEqual(200_000, XliffLimits.Default.MaxUnits);
        Assert.AreEqual(32, XliffLimits.Default.MaxInlineNestingDepth);
        var fromEnhancement = XliffLimits.From(new EnhancementLimits { MaxXliffUnits = 7, MaxXliffInlineNestingDepth = 3 });
        Assert.AreEqual(7, fromEnhancement.MaxUnits);
        Assert.AreEqual(3, fromEnhancement.MaxInlineNestingDepth);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new XliffLimits(0, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new XliffLimits(1, 0));
        _ = Assert.Throws<ArgumentNullException>(() => XliffLimits.From(null!));
    }

    [TestMethod]
    public void Nesting_AtTheLimitPassesAndBeyondItFailsWithPs0511()
    {
        var limits = new XliffLimits(100, 3);

        XliffDocument ok = Read(SourceOpen + Nested(3) + SourceClose, limits).Document;
        (ResourceLimitExceededException exception, CollectingDiagnosticsSink sink) = Fails<ResourceLimitExceededException>(SourceOpen + Nested(4) + SourceClose, limits);

        Assert.AreEqual(1, ok.Units.Count);
        Assert.AreEqual("MaxXliffInlineNestingDepth", exception.LimitId.Name);
        Assert.AreEqual(3, exception.ConfiguredValue);
        Assert.AreEqual(4, exception.ObservedValue);
        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS0511"), "The limit is reported before it is thrown.");
    }

    [TestMethod]
    public void Nesting_DefaultLimitIs32()
    {
        XliffReadContent source = OnlySource(SourceOpen + Nested(32) + SourceClose);
        (ResourceLimitExceededException exception, _) = Fails<ResourceLimitExceededException>(SourceOpen + Nested(33) + SourceClose);

        int depth = 0;
        for (XliffReadNode node = source.Nodes.Single(); node is XliffReadCode code && code.Children.Count > 0; node = code.Children[0])
        {
            depth++;
        }

        Assert.AreEqual(32, depth, "Thirty-two paired codes are nested; the innermost holds the text.");
        Assert.AreEqual(32, exception.ConfiguredValue);
        Assert.AreEqual(33, exception.ObservedValue);
    }

    [TestMethod]
    public void Nesting_MarkersAndPairedCodesCountTogether()
    {
        var limits = new XliffLimits(100, 2);

        _ = Read(SourceOpen + "<pc id='1'><mrk id='2'>x</mrk></pc>" + SourceClose, limits);
        (ResourceLimitExceededException exception, _) = Fails<ResourceLimitExceededException>(SourceOpen + "<mrk id='1'><pc id='2'><mrk id='3'>x</mrk></pc></mrk>" + SourceClose, limits);

        Assert.AreEqual(3, exception.ObservedValue);
    }

    [TestMethod]
    public void Nesting_IsCheckedBeforeTheExcessIsRead()
    {
        // The document is cut off inside the fourth level: the limit is what fails, not the XML.
        (ResourceLimitExceededException exception, _) = Fails<ResourceLimitExceededException>(SourceOpen + "<pc id='1'><pc id='2'><pc id='3'><pc id='4'>", new XliffLimits(100, 3));

        Assert.AreEqual(4, exception.ObservedValue);
    }

    [TestMethod]
    public void Nesting_EmptyPairedCodesCountToo()
    {
        (ResourceLimitExceededException exception, _) = Fails<ResourceLimitExceededException>(SourceOpen + "<pc id='1'><pc id='2'/></pc>" + SourceClose, new XliffLimits(100, 1));

        Assert.AreEqual(2, exception.ObservedValue);
    }

    [TestMethod]
    public void Units_AtTheLimitPassAndBeyondItFailWithPs0511()
    {
        var limits = new XliffLimits(3, 32);

        XliffDocument ok = Read(FileOpen + "<unit id='1'/><unit id='2'/><unit id='3'/>" + FileClose, limits).Document;
        (ResourceLimitExceededException exception, CollectingDiagnosticsSink sink) = Fails<ResourceLimitExceededException>(
            FileOpen + "<unit id='1'/><unit id='2'/><group id='g'><unit id='3'/><unit id='4'/></group>" + FileClose,
            limits);

        Assert.AreEqual(3, ok.Units.Count);
        Assert.AreEqual("MaxXliffUnits", exception.LimitId.Name);
        Assert.AreEqual(3, exception.ConfiguredValue);
        Assert.AreEqual(4, exception.ObservedValue);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS0511"));
    }

    [TestMethod]
    public void Units_AreCountedAcrossFiles()
    {
        (ResourceLimitExceededException exception, _) = Fails<ResourceLimitExceededException>(
            Head + "<file id='a'><unit id='1'/><unit id='2'/></file><file id='b'><unit id='1'/></file></xliff>",
            new XliffLimits(2, 32));

        Assert.AreEqual(3, exception.ObservedValue);
    }

    [TestMethod]
    public void Units_DefaultLimitIs200000()
    {
        var builder = new StringBuilder(FileOpen);
        for (int i = 0; i <= 200_000; i++)
        {
            _ = builder.Append("<unit id='").Append(i.ToString(CultureInfo.InvariantCulture)).Append("'/>");
        }

        _ = builder.Append(FileClose);

        (ResourceLimitExceededException exception, _) = Fails<ResourceLimitExceededException>(builder.ToString());

        Assert.AreEqual("MaxXliffUnits", exception.LimitId.Name);
        Assert.AreEqual(200_000, exception.ConfiguredValue);
        Assert.AreEqual(200_001, exception.ObservedValue);
    }

    // ------------------------------------------------------------------ malformed documents

    [TestMethod]
    [DataRow("", DisplayName = "empty")]
    [DataRow("not xml at all", DisplayName = "text")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.1' srcLang='en'><file id='f'>", DisplayName = "truncated")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.1' srcLang='en'><file id='f'></xliff>", DisplayName = "mismatched tags")]
    [DataRow("<doc xmlns='" + Ns + "' version='2.1' srcLang='en'><file id='f'/></doc>", DisplayName = "wrong root")]
    [DataRow("<xliff xmlns='urn:oasis:names:tc:xliff:document:1.2' version='1.2'><file original='a' source-language='en' datatype='x'/></xliff>", DisplayName = "XLIFF 1.2")]
    [DataRow("<xliff version='2.1' srcLang='en'><file id='f'/></xliff>", DisplayName = "no namespace")]
    [DataRow("<xliff xmlns='" + Ns + "' srcLang='en'><file id='f'/></xliff>", DisplayName = "no version")]
    [DataRow("<xliff xmlns='" + Ns + "' version='1.2' srcLang='en'><file id='f'/></xliff>", DisplayName = "version 1.2")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.x' srcLang='en'><file id='f'/></xliff>", DisplayName = "version 2.x")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.1'><file id='f'/></xliff>", DisplayName = "no srcLang")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.1' srcLang=''><file id='f'/></xliff>", DisplayName = "empty srcLang")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.1' srcLang='en'/>", DisplayName = "no file, empty root")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.1' srcLang='en'></xliff>", DisplayName = "no file")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.1' srcLang='en'><unit id='u'/></xliff>", DisplayName = "unit outside a file")]
    [DataRow("<xliff xmlns='" + Ns + "' version='2.1' srcLang='en'>text<file id='f'/></xliff>", DisplayName = "text in the root")]
    [DataRow(Head + "<file><unit id='u'/></file></xliff>", DisplayName = "file without id")]
    [DataRow(Head + "<file id='f'>text</file></xliff>", DisplayName = "text in a file")]
    [DataRow(Head + "<file id='f'><source/></file></xliff>", DisplayName = "source in a file")]
    [DataRow(Head + "<file id='f'><file id='g'/></file></xliff>", DisplayName = "file in a file")]
    [DataRow(Head + "<file id='f'><group><unit id='u'/></group></file></xliff>", DisplayName = "group without id")]
    [DataRow(Head + "<file id='f'><unit/></file></xliff>", DisplayName = "unit without id")]
    [DataRow(Head + "<file id='f'><unit id='u'/><unit id='u'/></file></xliff>", DisplayName = "duplicate unit")]
    [DataRow(Head + "<file id='f'><unit id='u'/><group id='g'><unit id='u'/></group></file></xliff>", DisplayName = "duplicate unit in a group")]
    [DataRow(Head + "<file id='f'><unit id='u'>text</unit></file></xliff>", DisplayName = "text in a unit")]
    [DataRow(Head + "<file id='f'><unit id='u'><foo/></unit></file></xliff>", DisplayName = "unknown element in a unit")]
    [DataRow(Head + "<file id='f'><unit id='u'><segment/></unit></file></xliff>", DisplayName = "segment without source")]
    [DataRow(Head + "<file id='f'><unit id='u'><segment><target>x</target></segment></unit></file></xliff>", DisplayName = "segment with a target only")]
    [DataRow(Head + "<file id='f'><unit id='u'><ignorable/></unit></file></xliff>", DisplayName = "ignorable without source")]
    [DataRow(Head + "<file id='f'><unit id='u'><segment><source/><source/></segment></unit></file></xliff>", DisplayName = "two sources")]
    [DataRow(Head + "<file id='f'><unit id='u'><segment><source/><target/><target/></segment></unit></file></xliff>", DisplayName = "two targets")]
    [DataRow(Head + "<file id='f'><unit id='u'><segment><source/><x/></segment></unit></file></xliff>", DisplayName = "unknown element in a segment")]
    [DataRow(Head + "<file id='f'><unit id='u'><segment>text<source/></segment></unit></file></xliff>", DisplayName = "text in a segment")]
    [DataRow(SourceOpen + "<b>x</b>" + SourceClose, DisplayName = "unknown inline element")]
    [DataRow(SourceOpen + "<x:b xmlns:x='http://example.com/x'>x</x:b>" + SourceClose, DisplayName = "foreign element in a source")]
    [DataRow(SourceOpen + "<ph/>" + SourceClose, DisplayName = "ph without id")]
    [DataRow(SourceOpen + "<pc>x</pc>" + SourceClose, DisplayName = "pc without id")]
    [DataRow(SourceOpen + "<sc/>" + SourceClose, DisplayName = "sc without id")]
    [DataRow(SourceOpen + "<ec/>" + SourceClose, DisplayName = "ec without id and startRef")]
    [DataRow(SourceOpen + "<mrk>x</mrk>" + SourceClose, DisplayName = "mrk without id")]
    [DataRow(SourceOpen + "<sm/>" + SourceClose, DisplayName = "sm without id")]
    [DataRow(SourceOpen + "<em/>" + SourceClose, DisplayName = "em without startRef")]
    [DataRow(SourceOpen + "<ph id='1' canCopy='maybe'/>" + SourceClose, DisplayName = "flag that is not yes or no")]
    [DataRow(SourceOpen + "<ph id='1' canReorder='sometimes'/>" + SourceClose, DisplayName = "canReorder out of range")]
    [DataRow(SourceOpen + "<sc id='1' isolated='true'/>" + SourceClose, DisplayName = "isolated that is not yes or no")]
    [DataRow(SourceOpen + "<mrk id='1' translate='perhaps'>x</mrk>" + SourceClose, DisplayName = "translate that is not yes or no")]
    [DataRow(SourceOpen + "<cp/>" + SourceClose, DisplayName = "cp without hex")]
    [DataRow(SourceOpen + "<cp hex='zz'/>" + SourceClose, DisplayName = "cp with a bad hex")]
    [DataRow(SourceOpen + "<cp hex='D800'/>" + SourceClose, DisplayName = "cp naming a surrogate")]
    [DataRow(SourceOpen + "<cp hex='110000'/>" + SourceClose, DisplayName = "cp beyond Unicode")]
    [DataRow(SourceOpen + "<cp hex='-1'/>" + SourceClose, DisplayName = "cp with a sign")]
    [DataRow(SourceOpen + "<cp hex='00000041'/>" + SourceClose, DisplayName = "cp with too many digits")]
    [DataRow(SourceOpen + "a\u0001b" + SourceClose, DisplayName = "forbidden character")]
    [DataRow(Head + "<file id='f' translate='no?'/></xliff>", DisplayName = "file translate out of range")]
    [DataRow(Head + "<file id='f'><unit id='u'><originalData><data>x</data></originalData></unit></file></xliff>", DisplayName = "data without id")]
    [DataRow(Head + "<file id='f'><unit id='u'><originalData><data id='d'/><data id='d'/></originalData></unit></file></xliff>", DisplayName = "duplicate data")]
    [DataRow(Head + "<file id='f'><unit id='u'><originalData><x/></originalData></unit></file></xliff>", DisplayName = "unknown element in originalData")]
    [DataRow(Head + "<file id='f'><unit id='u'><originalData><data id='d'><b/></data></originalData></unit></file></xliff>", DisplayName = "element in data")]
    public void Read_Malformed_FailsWithPsa4008(string xml)
    {
        _ = Malformed(xml);
    }

    [TestMethod]
    public void Read_ForbiddenCharacter_ReportsTheReaderAndTheFormatFailure()
    {
        (CorruptDocumentException exception, CollectingDiagnosticsSink sink) = Fails<CorruptDocumentException>(SourceOpen + "a\u0001b" + SourceClose);

        Assert.AreEqual("PSA4008", exception.Code.Value);
        StringAssert.Contains(exception.Message, "cp");
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PSA4008"));
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        using var stream = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));

        _ = Assert.Throws<ArgumentNullException>(() => XliffReader.Read(null!, XliffLimits.Default, scope));
        _ = Assert.Throws<ArgumentNullException>(() => XliffReader.Read(stream, null!, scope));
        _ = Assert.Throws<ArgumentNullException>(() => XliffReader.Read(stream, XliffLimits.Default, null!));
    }

    // ------------------------------------------------------------------ reading what the writer wrote

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide AddSlide(Presentation presentation, uint id)
    {
        var slide = new Slide(presentation) { PageId = id };
        Assert.IsTrue(presentation.PageIds.TryReserve(PageKind.Slide, id), "The test gives each slide of a deck its own ID.");
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static TextShape AddText(SlideBase page, params string[] paragraphs)
    {
        var shape = new TextShape();
        page.Shapes.Shapes.Add(shape);
        TextBody body = shape.EnsureTextBody();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
            if (paragraphs[i].Length > 0)
            {
                _ = paragraph.AppendRun(paragraphs[i]);
            }
        }

        return shape;
    }

    // Formatting, a link around formatting, a line break, a field, a control character, a tab, a comment and alternative text.
    private static Presentation BuildDeck()
    {
        Presentation deck = NewPresentation();
        Slide one = AddSlide(deck, 256);
        TextShape first = AddText(one, string.Empty, string.Empty, "Plain only");
        _ = first.TextBody!.Paragraphs[0].AppendRun("Agenda", new RunProperties { Language = "en-US" });
        Paragraph body = first.TextBody.Paragraphs[1];
        _ = body.AppendRun("Hello ");
        _ = body.AppendRun("bold", new RunProperties { Bold = true });
        _ = body.AppendRun(" & <x>\tand a tab ");
        _ = body.AppendLineBreak();
        _ = body.AppendRun("see ");
        var link = Hyperlink.ToUrl("https://example.com/a?b=1&c=2");
        _ = body.AppendRun("the ", new RunProperties { ClickHyperlink = link });
        _ = body.AppendRun("docs", new RunProperties { ClickHyperlink = link, Italic = true });
        TextField field = body.AppendField(FieldType.SlideNumber);
        field.CachedText = "3";

        Slide two = AddSlide(deck, 257);
        TextShape second = AddText(two, "Revenue");
        second.AltTextTitle = "Chart";
        second.AltText = "A chart\u0001of revenue";
        CommentAuthor author = deck.CommentAuthors.Add("Ada", "A");
        _ = two.Comments.Add(author, "Please check");
        return deck;
    }

    private static byte[] Export(Presentation deck, XliffOptions options)
    {
        using var stream = new MemoryStream();
        deck.ExportXliff(stream, options);
        return stream.ToArray();
    }

    // Adjacent text nodes are one text node in the reader's model.
    private static List<InlineNode> Merged(IReadOnlyList<InlineNode> nodes)
    {
        var merged = new List<InlineNode>();
        foreach (InlineNode node in nodes)
        {
            if (node is InlineText text && merged.Count > 0 && merged[^1] is InlineText previous)
            {
                merged[^1] = new InlineText(previous.Text + text.Text);
            }
            else
            {
                merged.Add(node);
            }
        }

        return merged;
    }

    private static void AssertSame(IReadOnlyList<InlineNode> expectedNodes, IReadOnlyList<XliffReadNode> actual, string where)
    {
        List<InlineNode> expected = Merged(expectedNodes);
        Assert.AreEqual(expected.Count, actual.Count, where + ": node count");
        for (int i = 0; i < expected.Count; i++)
        {
            string at = where + "/" + i.ToString(CultureInfo.InvariantCulture);
            if (expected[i] is InlineText text)
            {
                Assert.AreEqual(text.Text, Text(actual[i]), at);
                continue;
            }

            var code = (InlineCode)expected[i];
            XliffReadCode read = Code(actual[i]);
            Assert.AreEqual(code.IsPlaceholder ? XliffReadCodeKind.Placeholder : XliffReadCodeKind.Paired, read.Kind, at + " kind");
            Assert.AreEqual(code.Id, read.Id, at + " id");
            Assert.AreEqual(code.Type, read.Type, at + " type");
            Assert.AreEqual(code.SubType, read.SubType, at + " subType");
            Assert.AreEqual(code.DataRef, read.DataRef, at + " data reference");
            Assert.AreEqual(code.CanCopy, read.CanCopy, at + " canCopy");
            Assert.AreEqual(code.CanDelete, read.CanDelete, at + " canDelete");
            Assert.AreEqual(code.CanReorder ? XliffReorder.Yes : XliffReorder.No, read.CanReorder, at + " canReorder");
            Assert.AreEqual(code.EquivalentText, read.EquivalentText, at + " equiv");
            Assert.AreEqual(code.Display, read.Display, at + " disp");
            AssertSame(code.Children, read.Children, at);
        }
    }

    private static void AssertRoundTrip(Presentation deck, XliffOptions options)
    {
        byte[] bytes = Export(deck, options);

        XliffDocument document = Read(bytes).Document;

        XliffSegmentation segmentation = XliffSegmenter.Segment(deck, options);
        XliffUnit[] expectedUnits = [.. segmentation.EnumerateUnits()];
        Assert.IsGreaterThan(0, expectedUnits.Length);
        Assert.AreEqual(expectedUnits.Length, document.Units.Count);
        for (int i = 0; i < expectedUnits.Length; i++)
        {
            XliffUnit expected = expectedUnits[i];
            XliffReadUnit actual = document.Units[i];
            Assert.AreEqual(expected.Id, actual.Id);
            InlineCodedText content = InlineCodeMapper.Map(expected, options);
            XliffReadSegment segment = actual.Segments.Single();
            Assert.IsNull(segment.Target, "The export has no targets.");
            AssertSame(content.Nodes, segment.Source.Nodes, expected.Id);
            Assert.AreEqual(content.ToPlainText(), segment.Source.ToPlainText(), expected.Id);
            Assert.AreEqual(content.Data.Count, actual.Data.Count, expected.Id + ": data count");
            for (int d = 0; d < content.Data.Count; d++)
            {
                Assert.AreEqual(content.Data[d].Id, actual.Data[d].Id);
                Assert.AreEqual(content.Data[d].Value, actual.Data[d].Value, expected.Id + "/" + content.Data[d].Id);
            }
        }
    }

    [TestMethod]
    public void RoundTrip_ParagraphUnits_GiveTheUnitsTheMapperMade()
    {
        AssertRoundTrip(BuildDeck(), XliffOptions.Default);
    }

    [TestMethod]
    public void RoundTrip_ShapeUnits_GiveTheUnitsTheMapperMade()
    {
        Presentation deck = BuildDeck();
        Slide three = AddSlide(deck, 258);
        _ = AddText(three, "One", string.Empty, "Two");

        AssertRoundTrip(deck, new XliffOptions { Granularity = XliffGranularity.Shape, TargetLanguage = "de" });
    }

    [TestMethod]
    public void RoundTrip_LanguagesGroupsAndSpecialCharacters()
    {
        Presentation deck = BuildDeck();

        XliffDocument document = Read(Export(deck, new XliffOptions { TargetLanguage = "de-DE" })).Document;

        Assert.AreEqual("en-US", document.SourceLanguage);
        Assert.AreEqual("de-DE", document.TargetLanguage);
        Assert.AreEqual("f1", document.Files.Single().Id);
        Assert.AreEqual(
            "s256:ps:slide,s256:ps:slide,s256:ps:slide,s257:ps:slide,s257-comments:ps:comments,s257-alt:ps:alt-text,s257-alt:ps:alt-text",
            string.Join(',', document.Units.Select(static u => u.Group!.Id + ":" + u.Group.Type)));
        Assert.AreEqual("s257", document.Units[4].Group!.Parent!.Id);
        Assert.AreEqual("A chart\u0001of revenue", document.Units[6].Segments.Single().Source.ToPlainText(), "The control character came back through cp.");
        Assert.IsTrue(document.Units[1].Segments.Single().Source.ToPlainText().Contains('\t'));
    }

    [TestMethod]
    public void RoundTrip_ExportOfTheReadUnitsIsStable()
    {
        Presentation deck = BuildDeck();
        byte[] first = Export(deck, XliffOptions.Default);
        byte[] second = Export(deck, XliffOptions.Default);

        XliffDocument one = Read(first).Document;
        XliffDocument two = Read(second).Document;

        CollectionAssert.AreEqual(one.Units.Select(static u => u.Id).ToArray(), two.Units.Select(static u => u.Id).ToArray());
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
