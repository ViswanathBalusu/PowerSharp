// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Mce;

/// <summary>
/// Tests of <see cref="MceWriter"/> (T06.03.07): the <c>mc</c> declaration and <c>mc:Ignorable</c> of the root with ordered prefixes, a
/// block whose content did not change written byte for byte, an edited <c>mc:Choice</c> with the fallback kept, regenerated or dropped
/// (PS0654), an edited fallback that drops the choices, and new extension content. Expected texts are written by hand from ECMA-376-3:2015
/// and the requirement rows, not taken from the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-280")]
[Requirement("FR-PKG-281")]
[Requirement("FR-PKG-282")]
[Requirement("FR-PKG-283")]
[Requirement("FR-PKG-284")]
[Requirement("FR-PKG-285")]
public sealed class MceWriterTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A = "http://example.com/a";
    private const string B = "http://example.com/b";
    private const string C = "http://example.com/c";
    private const string D = "http://example.com/d";
    private const string V2 = "http://example.com/v2";
    private const string V3 = "http://example.com/v3";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string PartName = "/ppt/slides/slide1.xml";

    private const string Declarations = "xmlns:mc=\"" + Mc + "\" xmlns:v2=\"" + V2 + "\" xmlns:v3=\"" + V3 + "\"";

    // A block as the reader delivers it: v3 selected, a v2 choice, a fallback.
    private const string Block =
        "<mc:AlternateContent " + Declarations + ">"
        + "<mc:Choice Requires=\"v3\"><v3:c a=\"1\"/></mc:Choice>"
        + "<mc:Choice Requires=\"v2\"><v2:c a=\"1\"/></mc:Choice>"
        + "<mc:Fallback><c a=\"1\"/></mc:Fallback>"
        + "</mc:AlternateContent>";

    private static readonly KeyValuePair<string, string>[] s_context =
    [
        new("mc", Mc),
        new("v2", V2),
        new("v3", V3),
    ];

    private static readonly string[] s_oneDrop = ["PS0654"];
    private static readonly string[] s_twoDrops = ["PS0654", "PS0654"];

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
    }

    private static string Write(Action<XmlWriter> body)
    {
        using var output = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: false)))
        {
            body(writer);
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static AlternateContentRecord Record(string raw, int selected)
    {
        return new AlternateContentRecord(raw, selected, s_context);
    }

    private static Action<XmlWriter> Element(string prefix, string name, string namespaceUri, string value)
    {
        return writer =>
        {
            writer.WriteStartElement(prefix, name, namespaceUri);
            writer.WriteAttributeString("a", value);
            writer.WriteEndElement();
        };
    }

    // Reads a part with a reader that understands the given namespaces and returns what it delivered for the blocks and the context.
    private static (List<AlternateContentRecord> Records, List<string> Elements, McePartContext Context) Read(string xml, params string[] understood)
    {
        var sink = new CapturingSink();
        using OperationScope scope = NewScope();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var options = new MceOptions { Understood = UnderstoodNamespaces.Default.With(understood) };
        using var reader = new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), options, sink, scope, PartName);
        while (reader.Read())
        {
        }

        return (sink.Records, sink.Elements, reader.PartContext);
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return sink.Diagnostics.Select(static d => d.Code.Value).ToArray();
    }

    // ---- FR-PKG-281: unchanged blocks ----

    [TestMethod]
    public void UnchangedBlock_IsWrittenByteForByte()
    {
        string output = Write(w =>
        {
            w.WriteStartElement("root");
            MceWriter.WriteAlternateContent(w, Record(Block, 0));
            w.WriteEndElement();
        });

        Assert.AreEqual("<root>" + Block + "</root>", output);
    }

    [TestMethod]
    public void UnchangedBlock_KeepsEntitizedWhiteSpaceOfAttributeValuesAndTheInheritedXmlSpace()
    {
        const string RawBlock = "<mc:AlternateContent xmlns:mc=\"" + Mc + "\" xml:space=\"preserve\">"
            + "<mc:Choice Requires=\"mc\"><x t=\"a&#xA;b&#x9;c&#xD;\"> two  spaces </x></mc:Choice></mc:AlternateContent>";

        string output = Write(w =>
        {
            w.WriteStartElement("root");
            MceWriter.WriteAlternateContent(w, new AlternateContentRecord(RawBlock, 0, []));
            w.WriteEndElement();
        });

        Assert.AreEqual("<root>" + RawBlock + "</root>", output);
    }

    [TestMethod]
    public void BlockRead_IsWrittenAsTheReaderDeliveredIt_AndNestedContentOnceOnly()
    {
        // The reader delivers the ignored element of the selected branch on its own as well; writing the block writes it once.
        const string PartXml =
            "<r xmlns=\"" + A + "\" xmlns:mc=\"" + Mc + "\" xmlns:v3=\"" + V3 + "\" xmlns:x=\"" + B + "\" mc:Ignorable=\"x\" xml:space=\"preserve\">"
            + "<mc:AlternateContent><mc:Choice Requires=\"v3\"><k><x:note>n</x:note></k></mc:Choice><mc:Fallback><k/></mc:Fallback></mc:AlternateContent>"
            + "</r>";
        (List<AlternateContentRecord> records, List<string> elements, _) = Read(PartXml, V3);

        AlternateContentRecord record = records.Single();
        Assert.AreEqual(1, elements.Count, "The nested ignored element is delivered on its own too.");
        string output = Write(w =>
        {
            w.WriteStartElement("root");
            MceWriter.WriteAlternateContent(w, record);
            w.WriteEndElement();
        });

        Assert.AreEqual("<root>" + record.RawXml + "</root>", output);
        Assert.AreEqual(1, CountOf(output, "<x:note"));
        Assert.IsTrue(record.RawXml.Contains("xml:space=\"preserve\"", StringComparison.Ordinal));
        Assert.AreEqual(0, record.SelectedChoice);
    }

    // ---- FR-PKG-282: edited choice ----

    [TestMethod]
    public void EditedChoice_WithKeptFallback_WritesNewContentInTheSameChoice()
    {
        string output = Write(w =>
        {
            w.WriteStartElement("root");
            new MceWriter(NewScope()).WriteEditedAlternateContent(
                w, Record(Block, 0), AlternateContentWritePolicy.Keep, Element("v3", "c", V3, "2"));
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<root><mc:AlternateContent " + Declarations + ">"
            + "<mc:Choice Requires=\"v3\"><v3:c a=\"2\" /></mc:Choice>"
            + "<mc:Choice Requires=\"v2\"><v2:c a=\"1\" /></mc:Choice>"
            + "<mc:Fallback><c a=\"1\" /></mc:Fallback>"
            + "</mc:AlternateContent></root>",
            output);
    }

    [TestMethod]
    public void EditedChoice_Regenerate_WritesTheFallbackAgainAndDropsOtherChoices()
    {
        var sink = new CollectingDiagnosticsSink();
        string output = Write(w =>
        {
            w.WriteStartElement("root");
            new MceWriter(NewScope(sink), partName: PartName).WriteEditedAlternateContent(
                w, Record(Block, 0), AlternateContentWritePolicy.Regenerate, Element("v3", "c", V3, "2"), Element(string.Empty, "c", string.Empty, "2"));
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<root><mc:AlternateContent " + Declarations + ">"
            + "<mc:Choice Requires=\"v3\"><v3:c a=\"2\" /></mc:Choice>"
            + "<mc:Fallback><c a=\"2\" /></mc:Fallback>"
            + "</mc:AlternateContent></root>",
            output);
        CollectionAssert.AreEqual(s_oneDrop, Codes(sink));
        Assert.AreEqual(PartName, sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    public void EditedChoice_Drop_LeavesOutTheFallbackAndOtherChoicesWithOneReportEach()
    {
        var sink = new CollectingDiagnosticsSink();
        string output = Write(w =>
        {
            w.WriteStartElement("root");
            new MceWriter(NewScope(sink)).WriteEditedAlternateContent(
                w, Record(Block, 0), AlternateContentWritePolicy.Drop, Element("v3", "c", V3, "2"));
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<root><mc:AlternateContent " + Declarations + "><mc:Choice Requires=\"v3\"><v3:c a=\"2\" /></mc:Choice></mc:AlternateContent></root>",
            output);
        CollectionAssert.AreEqual(s_twoDrops, Codes(sink));
    }

    [TestMethod]
    public void EditedChoice_SecondChoiceSelected_KeepsTheFirstOnlyWhenKept()
    {
        string output = Write(w =>
        {
            w.WriteStartElement("root");
            new MceWriter(NewScope()).WriteEditedAlternateContent(
                w, Record(Block, 1), AlternateContentWritePolicy.Keep, Element("v2", "c", V2, "9"));
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<root><mc:AlternateContent " + Declarations + ">"
            + "<mc:Choice Requires=\"v3\"><v3:c a=\"1\" /></mc:Choice>"
            + "<mc:Choice Requires=\"v2\"><v2:c a=\"9\" /></mc:Choice>"
            + "<mc:Fallback><c a=\"1\" /></mc:Fallback></mc:AlternateContent></root>",
            output);
    }

    [TestMethod]
    public void EditedChoice_KeepsAttributesDeclarationsAndTextOfTheBlock()
    {
        const string RawBlock = "<mc:AlternateContent xmlns:mc=\"" + Mc + "\" xmlns:v3=\"" + V3 + "\"> "
            + "<mc:Choice Requires=\"v3\" xmlns:q=\"" + C + "\" q:k=\"1\"><v3:c/></mc:Choice><!--n--> "
            + "<mc:Fallback><c/></mc:Fallback></mc:AlternateContent>";

        string output = Write(w =>
        {
            w.WriteStartElement("root");
            new MceWriter(NewScope()).WriteEditedAlternateContent(
                w, new AlternateContentRecord(RawBlock, 0, []), AlternateContentWritePolicy.Keep, Element("v3", "c", V3, "2"));
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<root><mc:AlternateContent xmlns:mc=\"" + Mc + "\" xmlns:v3=\"" + V3 + "\"> "
            + "<mc:Choice Requires=\"v3\" xmlns:q=\"" + C + "\" q:k=\"1\"><v3:c a=\"2\" /></mc:Choice><!--n--> "
            + "<mc:Fallback><c /></mc:Fallback></mc:AlternateContent></root>",
            output);
    }

    [TestMethod]
    public void EditedChoice_WithTheMcPrefixDeclaredOnTheRoot_RepeatsNoDeclaration()
    {
        string output = Write(w =>
        {
            var declarations = new NamespaceDeclarations();
            declarations.Add("mc", Mc);
            declarations.Add("v2", V2);
            declarations.Add("v3", V3);
            w.WriteStartElement("root");
            declarations.WriteTo(w);
            new MceWriter(NewScope()).WriteEditedAlternateContent(
                w, Record(Block, 0), AlternateContentWritePolicy.Drop, Element("v3", "c", V3, "2"));
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<root " + Declarations + "><mc:AlternateContent><mc:Choice Requires=\"v3\"><v3:c a=\"2\" /></mc:Choice></mc:AlternateContent></root>",
            output);
    }

    // ---- FR-PKG-283: edited fallback ----

    [TestMethod]
    public void EditedFallback_DropsTheChoicesAndWritesTheContentWithoutTheBlock()
    {
        var sink = new CollectingDiagnosticsSink();
        string output = Write(w =>
        {
            w.WriteStartElement("root");
            new MceWriter(NewScope(sink)).WriteEditedAlternateContent(
                w, Record(Block, -1), AlternateContentWritePolicy.Keep, Element(string.Empty, "c", string.Empty, "2"));
            w.WriteEndElement();
        });

        Assert.AreEqual("<root><c a=\"2\" /></root>", output);
        CollectionAssert.AreEqual(s_twoDrops, Codes(sink));
        Assert.IsFalse(output.Contains("AlternateContent", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BlockWithNoSelection_IsWrittenAsItWasAndTheCallbacksAreNotCalled()
    {
        bool called = false;
        string output = Write(w =>
        {
            w.WriteStartElement("root");
            new MceWriter(NewScope()).WriteEditedAlternateContent(
                w, Record(Block, -2), AlternateContentWritePolicy.Drop, _ => called = true);
            w.WriteEndElement();
        });

        Assert.IsFalse(called);
        Assert.AreEqual("<root>" + Block + "</root>", output);
    }

    // ---- arguments ----

    [TestMethod]
    public void EditedBlock_RejectsRecordsAndArgumentsThatDoNotFit()
    {
        var mce = new MceWriter(NewScope());
        _ = Write(w =>
        {
            w.WriteStartElement("root");
            Assert.Throws<ArgumentException>(() => mce.WriteEditedAlternateContent(w, Record(Block, 2), AlternateContentWritePolicy.Keep, _ => { }));
            Assert.Throws<ArgumentException>(() => mce.WriteEditedAlternateContent(w, Record(Block, -3), AlternateContentWritePolicy.Keep, _ => { }));
            Assert.Throws<ArgumentException>(() => mce.WriteEditedAlternateContent(w, Record("<x/>", 0), AlternateContentWritePolicy.Keep, _ => { }));
            Assert.Throws<ArgumentException>(() => mce.WriteEditedAlternateContent(w, Record("<mc:AlternateContent xmlns:mc=\"" + Mc + "\">", 0), AlternateContentWritePolicy.Keep, _ => { }));
            Assert.Throws<ArgumentException>(() => mce.WriteEditedAlternateContent(w, Record(Block, 0), AlternateContentWritePolicy.Regenerate, _ => { }));
            Assert.Throws<ArgumentException>(() => mce.WriteEditedAlternateContent(w, Record(Block, 0), (AlternateContentWritePolicy)9, _ => { }));
            Assert.Throws<ArgumentException>(() => mce.WriteEditedAlternateContent(
                w, Record("<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice Requires=\"mc\"/></mc:AlternateContent>", -1), AlternateContentWritePolicy.Keep, _ => { }));
            Assert.Throws<ArgumentNullException>(() => mce.WriteEditedAlternateContent(w, Record(Block, 0), AlternateContentWritePolicy.Keep, null!));
            Assert.Throws<ArgumentNullException>(() => MceWriter.WriteAlternateContent(w, null!));
            w.WriteEndElement();
        });
    }

    // ---- FR-PKG-280: the root ----

    [TestMethod]
    public void Root_ListsIgnorablePrefixesInTheOrderReadThenNewOnesAlphabetically()
    {
        (_, _, McePartContext context) = Read(
            "<r xmlns:mc=\"" + Mc + "\" xmlns:a=\"" + A + "\" xmlns:b=\"" + B + "\" mc:Ignorable=\"b a\"/>");
        var mce = new MceWriter(NewScope(), context);
        mce.UseIgnorable("d", D);
        mce.UseIgnorable("a", A);
        mce.UseIgnorable("c", C);
        mce.UseIgnorable("b", B);
        mce.UseIgnorable("a", A);

        string output = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<r xmlns:a=\"" + A + "\" xmlns:b=\"" + B + "\" xmlns:c=\"" + C + "\" xmlns:d=\"" + D + "\" xmlns:mc=\"" + Mc + "\" mc:Ignorable=\"b a c d\" />",
            output);
        Assert.IsTrue(mce.IsRootWritten);
    }

    [TestMethod]
    public void Root_ListsOnlyThePrefixesThatContentUses()
    {
        (_, _, McePartContext context) = Read(
            "<r xmlns:mc=\"" + Mc + "\" xmlns:a=\"" + A + "\" xmlns:b=\"" + B + "\" mc:Ignorable=\"b a\"/>");
        var mce = new MceWriter(NewScope(), context);
        mce.UseIgnorable("a", A);

        string output = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            w.WriteEndElement();
        });

        Assert.AreEqual("<r xmlns:a=\"" + A + "\" xmlns:mc=\"" + Mc + "\" mc:Ignorable=\"a\" />", output);
    }

    [TestMethod]
    public void Root_FollowsTheOrderOfTheOwningChapterForDeclarations()
    {
        var mce = new MceWriter(NewScope());
        mce.UseIgnorable("p14", P14);
        mce.UseIgnorable("a14", A);

        string output = Write(w =>
        {
            var declarations = new NamespaceDeclarations(["p", "mc", "a14"]);
            declarations.Add("p", C);
            w.WriteStartElement("p", "sld", C);
            mce.WriteRootDeclarations(w, declarations);
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<p:sld xmlns:p=\"" + C + "\" xmlns:mc=\"" + Mc + "\" xmlns:a14=\"" + A + "\" xmlns:p14=\"" + P14 + "\" mc:Ignorable=\"a14 p14\" />",
            output);
    }

    [TestMethod]
    public void Root_WithNothingToWrite_DeclaresNoMcAndWritesNoAttribute()
    {
        var mce = new MceWriter(NewScope());

        string output = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            w.WriteEndElement();
        });

        Assert.AreEqual("<r />", output);
    }

    [TestMethod]
    public void Root_RequireMceNamespace_DeclaresMcAlone()
    {
        var mce = new MceWriter(NewScope());
        mce.RequireMceNamespace();

        string output = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            w.WriteEndElement();
        });

        Assert.AreEqual("<r xmlns:mc=\"" + Mc + "\" />", output);
    }

    [TestMethod]
    public void Root_PrefixBoundElsewhere_UsesTheNextFreeNumberedPrefix()
    {
        var mce = new MceWriter(NewScope());
        mce.UseIgnorable("a", A);

        string output = Write(w =>
        {
            var declarations = new NamespaceDeclarations();
            declarations.Add("a", B);
            declarations.Add("a1", C);
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, declarations);
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<r xmlns:a=\"" + B + "\" xmlns:a1=\"" + C + "\" xmlns:a2=\"" + A + "\" xmlns:mc=\"" + Mc + "\" mc:Ignorable=\"a2\" />",
            output);
    }

    [TestMethod]
    public void Root_NumberedPrefixesAreTheSameUnderACultureWithOtherNumberSymbols()
    {
        // A modified clone of the invariant culture needs no culture data, so this runs in the invariant-globalization configuration too.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "\u2212";
        culture.NumberFormat.PositiveSign = "\u2795";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            string invariant = WriteConflict();
            CultureInfo.CurrentCulture = culture;
            string cultured = WriteConflict();

            Assert.AreEqual(invariant, cultured);
            Assert.IsTrue(cultured.Contains("mc:Ignorable=\"a1\"", StringComparison.Ordinal));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    private static string WriteConflict()
    {
        var mce = new MceWriter(NewScope());
        mce.UseIgnorable("a", A);
        return Write(w =>
        {
            var declarations = new NamespaceDeclarations();
            declarations.Add("a", B);
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, declarations);
            w.WriteEndElement();
        });
    }
    [TestMethod]
    public void Root_WritesTheOtherAttributesWithTheirNamespacesDeclaredOnce()
    {
        var mce = new MceWriter(NewScope());
        mce.UseIgnorable("v", V2);
        mce.UseMustUnderstand("w", V3);
        mce.UseProcessContent("w:*", V3);
        mce.UseProcessContent("v:shape", V2);
        mce.UsePreserveElements("v:line", V2);
        mce.UsePreserveAttributes("v:dash", V2);
        mce.UsePreserveAttributes("plain", string.Empty);

        string output = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<r xmlns:mc=\"" + Mc + "\" xmlns:v=\"" + V2 + "\" xmlns:w=\"" + V3 + "\" mc:Ignorable=\"v\" mc:MustUnderstand=\"w\" "
            + "mc:ProcessContent=\"v:shape w:*\" mc:PreserveElements=\"v:line\" mc:PreserveAttributes=\"plain v:dash\" />",
            output);
    }

    [TestMethod]
    public void Root_NameInTheDefaultNamespace_IsWrittenWithoutPrefixWhenTheRootBindsIt_AndWithOneWhenNot()
    {
        var bound = new MceWriter(NewScope());
        bound.UsePreserveElements("shape", D);
        string same = Write(w =>
        {
            var declarations = new NamespaceDeclarations();
            declarations.Add(string.Empty, D);
            w.WriteStartElement(string.Empty, "r", D);
            bound.WriteRootDeclarations(w, declarations);
            w.WriteEndElement();
        });

        var other = new MceWriter(NewScope());
        other.UsePreserveElements("shape", D);
        string different = Write(w =>
        {
            var declarations = new NamespaceDeclarations();
            declarations.Add(string.Empty, C);
            w.WriteStartElement(string.Empty, "r", C);
            other.WriteRootDeclarations(w, declarations);
            w.WriteEndElement();
        });

        Assert.AreEqual("<r xmlns=\"" + D + "\" xmlns:mc=\"" + Mc + "\" mc:PreserveElements=\"shape\" />", same);
        Assert.AreEqual(
            "<r xmlns=\"" + C + "\" xmlns:mc=\"" + Mc + "\" xmlns:ns1=\"" + D + "\" mc:PreserveElements=\"ns1:shape\" />",
            different);
    }

    [TestMethod]
    public void Root_WithoutMustUnderstandUse_WritesNoMustUnderstandAnywhere()
    {
        var mce = new MceWriter(NewScope());
        mce.UseIgnorable("p14", P14);
        mce.RequireMceNamespace();

        string output = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            mce.WriteEditedAlternateContent(w, Record(Block, 0), AlternateContentWritePolicy.Regenerate, Element("v3", "c", V3, "2"), Element(string.Empty, "c", string.Empty, "2"));
            MceWriter.WriteNewAlternateContent(w, "p14", P14, Element("p14", "x", P14, "1"), Element(string.Empty, "x", string.Empty, "1"));
            mce.WriteIgnorable(w, P14, Element("p14", "y", P14, "1"));
            w.WriteEndElement();
        });

        Assert.DoesNotContain("MustUnderstand", output, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Use_RejectsWhatIsNotAPrefixOrAName_AndAnythingAfterTheRoot()
    {
        var mce = new MceWriter(NewScope());

        Assert.Throws<ArgumentException>(() => mce.UseIgnorable("a:b", A));
        Assert.Throws<ArgumentException>(() => mce.UseIgnorable(string.Empty, A));
        Assert.Throws<ArgumentException>(() => mce.UseIgnorable("a", string.Empty));
        Assert.Throws<ArgumentException>(() => mce.UseIgnorable("xmlns", A));
        Assert.Throws<ArgumentException>(() => mce.UseIgnorable("xml", A));
        Assert.Throws<ArgumentException>(() => mce.UseProcessContent("a:b:c", A));
        Assert.Throws<ArgumentException>(() => mce.UseProcessContent("a:b", string.Empty));
        Assert.Throws<ArgumentNullException>(() => mce.UseIgnorable(null!, A));
        Assert.Throws<ArgumentNullException>(() => _ = new MceWriter(null!));

        _ = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            w.WriteEndElement();
        });
        Assert.Throws<InvalidOperationException>(() => mce.UseIgnorable("a", A));
        Assert.Throws<InvalidOperationException>(() => mce.RequireMceNamespace());
    }

    // ---- FR-PKG-285: new content ----

    [TestMethod]
    public void NewAlternateContent_WithFallback_WrapsInChoiceRequiringThePrefix()
    {
        var mce = new MceWriter(NewScope());
        mce.RequireMceNamespace();

        string output = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            MceWriter.WriteNewAlternateContent(w, "p14", P14, Element("p14", "x", P14, "1"), Element(string.Empty, "x", string.Empty, "1"));
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<r xmlns:mc=\"" + Mc + "\"><mc:AlternateContent><mc:Choice xmlns:p14=\"" + P14 + "\" Requires=\"p14\"><p14:x a=\"1\" /></mc:Choice>"
            + "<mc:Fallback><x a=\"1\" /></mc:Fallback></mc:AlternateContent></r>",
            output);
    }

    [TestMethod]
    public void NewAlternateContent_WithoutFallback_AndPrefixDeclaredOnTheRoot_DeclaresNothingAgain()
    {
        var mce = new MceWriter(NewScope());
        mce.RequireMceNamespace();

        string output = Write(w =>
        {
            var declarations = new NamespaceDeclarations();
            declarations.Add("p14", P14);
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, declarations);
            MceWriter.WriteNewAlternateContent(w, "p14", P14, Element("p14", "x", P14, "1"));
            w.WriteEndElement();
        });

        Assert.AreEqual(
            "<r xmlns:mc=\"" + Mc + "\" xmlns:p14=\"" + P14 + "\"><mc:AlternateContent><mc:Choice Requires=\"p14\"><p14:x a=\"1\" /></mc:Choice></mc:AlternateContent></r>",
            output);
    }

    [TestMethod]
    public void NewAlternateContent_ReadBack_SelectsByWhatTheReaderUnderstands()
    {
        var mce = new MceWriter(NewScope());
        mce.RequireMceNamespace();
        string part = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            MceWriter.WriteNewAlternateContent(w, "p14", P14, Element("p14", "x", P14, "1"), Element(string.Empty, "f", string.Empty, "1"));
            w.WriteEndElement();
        });

        Assert.AreEqual("r p14:x", ProcessedNames(part, P14));
        Assert.AreEqual("r f", ProcessedNames(part));
    }

    [TestMethod]
    public void NewIgnorableContent_ReadBack_IsLeftOutByAReaderThatDoesNotUnderstandIt()
    {
        var mce = new MceWriter(NewScope());
        mce.UseIgnorable("p14", P14);
        string part = Write(w =>
        {
            w.WriteStartElement("r");
            mce.WriteRootDeclarations(w, new NamespaceDeclarations());
            mce.WriteIgnorable(w, P14, Element("p14", "x", P14, "1"));
            w.WriteEndElement();
        });

        Assert.AreEqual("<r xmlns:mc=\"" + Mc + "\" xmlns:p14=\"" + P14 + "\" mc:Ignorable=\"p14\"><p14:x a=\"1\" /></r>", part);
        Assert.AreEqual("r", ProcessedNames(part));
        Assert.AreEqual("r p14:x", ProcessedNames(part, P14));
    }

    [TestMethod]
    public void WriteIgnorable_RefusesANamespaceThatIsNotInIgnorable_AndNewBlocksRefuseBadPrefixes()
    {
        var mce = new MceWriter(NewScope());
        _ = Write(w =>
        {
            w.WriteStartElement("r");
            Assert.Throws<InvalidOperationException>(() => mce.WriteIgnorable(w, P14, _ => { }));
            Assert.Throws<ArgumentException>(() => MceWriter.WriteNewAlternateContent(w, "a:b", P14, _ => { }));
            Assert.Throws<ArgumentException>(() => MceWriter.WriteNewAlternateContent(w, "xml", P14, _ => { }));
            Assert.Throws<ArgumentException>(() => MceWriter.WriteNewAlternateContent(w, "p14", string.Empty, _ => { }));
            w.WriteEndElement();
        });
    }

    // ---- reading back what is written ----

    [TestMethod]
    public void EditedBlock_ReadBack_ShowsTheNewContentOfTheSameChoice()
    {
        string part = Write(w =>
        {
            w.WriteStartElement("r");
            new MceWriter(NewScope()).WriteEditedAlternateContent(
                w, Record(Block, 0), AlternateContentWritePolicy.Keep, Element("v3", "c", V3, "2"));
            w.WriteEndElement();
        });

        (List<AlternateContentRecord> records, _, _) = Read(part, V3);
        Assert.AreEqual(0, records.Single().SelectedChoice);
        Assert.AreEqual("r v3:c", ProcessedNames(part, V3));
        Assert.AreEqual("r v2:c", ProcessedNames(part, V2));
        Assert.AreEqual("r c", ProcessedNames(part));
    }

    private static string ProcessedNames(string xml, params string[] understood)
    {
        using OperationScope scope = NewScope();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var options = new MceOptions { Understood = UnderstoodNamespaces.Default.With(understood) };
        using var reader = new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), options, sink: null, scope, PartName);
        var names = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                names.Add(reader.Name);
            }
        }

        return string.Join(' ', names);
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private sealed class CapturingSink : IMcePreservationSink
    {
        public List<AlternateContentRecord> Records { get; } = [];

        public List<string> Elements { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Elements.Add(rawXml);
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Records.Add(record);
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
        }
    }
}
