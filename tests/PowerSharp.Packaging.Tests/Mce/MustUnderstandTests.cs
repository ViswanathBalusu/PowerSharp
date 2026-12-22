// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Mce;

/// <summary>
/// Tests of <c>mc:MustUnderstand</c> and of content in namespaces that are neither understood nor ignorable in
/// <see cref="MceXmlReader"/> (T06.03.04): the load fails with PS0651 unless the recovery option treats the namespace as ignorable, and
/// elements and attributes that markup compatibility does not allow the reader to skip follow <see cref="NonIgnorableUnknownPolicy"/>
/// (PS0653). The documents follow the Circles examples of ECMA-376-3:2015, read by a consumer that understands version 1 only.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-234")]
[Requirement("FR-PKG-239")]
[Requirement("FR-PKG-262")]
public sealed class MustUnderstandTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string V1 = "http://schemas.openxmlformats.org/Circles/v1";
    private const string V2 = "http://schemas.openxmlformats.org/Circles/v2";
    private const string V3 = "http://schemas.openxmlformats.org/Circles/v3";
    private const string Declarations = "xmlns=\"" + V1 + "\" xmlns:mc=\"" + Mc + "\" xmlns:v2=\"" + V2 + "\" xmlns:v3=\"" + V3 + "\"";

    private static MceOptions Version1(NonIgnorableUnknownPolicy policy = NonIgnorableUnknownPolicy.PreserveWithWarning, bool recover = false)
    {
        return new MceOptions
        {
            Understood = UnderstoodNamespaces.Default.With(V1),
            NonIgnorableUnknown = policy,
            TreatMustUnderstandAsIgnorable = recover,
        };
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink sink)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static MceXmlReader Create(string xml, OperationScope scope, MceOptions options, IMcePreservationSink? sink = null)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        return new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), options, sink, scope, PartName);
    }

    // The processed view, one line per element and end tag: depth, name and the shown attributes in order.
    private static List<string> View(MceXmlReader reader)
    {
        var lines = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                var line = new StringBuilder();
                line.Append(reader.Depth).Append(' ').Append(reader.Name);
                for (int i = 0; i < reader.AttributeCount; i++)
                {
                    reader.MoveToAttribute(i);
                    if (!reader.Name.StartsWith("xmlns", StringComparison.Ordinal))
                    {
                        line.Append(' ').Append(reader.Name).Append('=').Append(reader.Value);
                    }
                }

                _ = reader.MoveToElement();
                lines.Add(line.ToString());
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                lines.Add(reader.Depth + " /" + reader.Name);
            }
        }

        return lines;
    }

    [TestMethod]
    public void ExtensionList_WithTheOption_IsPassedThroughWithItsAttributesAndNestedContent()
    {
        // ECMA-376-3 clause 9: in an application-defined extension element nothing is ignored, unwrapped, selected or examined, and MCE markup stays.
        const string Xml = "<circle " + Declarations + " mc:Ignorable=\"v2\" xmlns:x=\"urn:foreign\">"
            + "<extLst mc:MustUnderstand=\"x\"><x:a/><ext uri=\"{1}\" v2:b=\"1\"><v2:c/><mc:AlternateContent><mc:Choice Requires=\"v2\"><d/></mc:Choice></mc:AlternateContent>"
            + "<extLst><ext uri=\"{2}\"><x:e/></ext></extLst><v2:f/></ext></extLst>"
            + "<ext><v2:hidden/></ext></circle>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        MceOptions options = Version1(NonIgnorableUnknownPolicy.Error) with { ExtensionListsAreApplicationDefined = true };
        using MceXmlReader reader = Create(Xml, scope, options);

        // Behind the list markup compatibility applies again: the ignorable child of the last element is left out.
        AssertItems(
            View(reader),
            "0 circle",
            "1 extLst mc:MustUnderstand=x",
            "2 x:a",
            "2 ext uri={1} v2:b=1",
            "3 v2:c",
            "3 mc:AlternateContent",
            "4 mc:Choice Requires=v2",
            "5 d",
            "4 /mc:Choice",
            "3 /mc:AlternateContent",
            "3 extLst",
            "4 ext uri={2}",
            "5 x:e",
            "4 /ext",
            "3 /extLst",
            "3 v2:f",
            "2 /ext",
            "1 /extLst",
            "1 ext",
            "1 /ext",
            "0 /circle");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void ForeignElement_InAnElementExtOutsideAnExtensionList_IsReported()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(
            "<circle " + Declarations + " xmlns:x=\"urn:foreign\"><extLst/><ext><x:a/></ext></circle>",
            scope,
            Version1() with { ExtensionListsAreApplicationDefined = true });

        _ = View(reader);

        AssertItems(Codes(sink), "PS0653 Warning");
    }

    private static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Severity).ToArray();
    }

    // ---- MustUnderstand ----

    [TestMethod]
    public void MustUnderstand_ANamespaceThatIsNotUnderstood_FailsTheLoad()
    {
        // In the manner of ECMA-376-3:2015 for mc:MustUnderstand: a version 1 consumer cannot read what requires version 2.
        string xml =
            "<Circles " + Declarations + " mc:Ignorable=\"v2\">\n"
            + "  <Circle mc:MustUnderstand=\"v2\" Center=\"0,0\" v2:Opacity=\"0.5\"/>"
            + "</Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1());

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => View(reader));

        Assert.AreEqual("PS0651", exception.Code.Value);
        StringAssert.Contains(exception.Message, V2, StringComparison.Ordinal);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        Assert.AreEqual(2, exception.Location?.Line);
        Diagnostic diagnostic = diagnostics.Diagnostics.Single();
        Assert.AreEqual("PS0651", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        StringAssert.Contains(diagnostic.Message, V2, StringComparison.Ordinal);
        Assert.AreEqual(2, diagnostic.Location?.Line);
    }

    [TestMethod]
    public void MustUnderstand_ANamespaceThatIsUnderstood_PassesAndIsNotShown()
    {
        string xml = "<Circles " + Declarations + "><Circle mc:MustUnderstand=\"v2\" Center=\"0,0\" v2:Opacity=\"0.5\"/></Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        var options = new MceOptions { Understood = UnderstoodNamespaces.Default.With(V1, V2) };
        using MceXmlReader reader = Create(xml, scope, options);

        AssertItems(View(reader), "0 Circles", "1 Circle Center=0,0 v2:Opacity=0.5", "0 /Circles");
        Assert.AreEqual(0, diagnostics.Diagnostics.Count);
        Assert.AreEqual("v2", reader.PartContext.MustUnderstand.Single().Key);
    }

    [TestMethod]
    public void MustUnderstand_ANamespaceOfTheDefaultSet_Passes()
    {
        const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" mc:MustUnderstand=\"p\"/>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, new MceOptions());

        AssertItems(View(reader), "0 p:sld");
        Assert.AreEqual(0, diagnostics.Diagnostics.Count);
    }

    [TestMethod]
    public void MustUnderstand_TheMceAndXmlNamespaces_AreAlwaysUnderstood()
    {
        string xml = "<Circles " + Declarations + " mc:MustUnderstand=\"mc xml\"/>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1());

        AssertItems(View(reader), "0 Circles");
        Assert.AreEqual(0, diagnostics.Diagnostics.Count);
    }

    [TestMethod]
    public void MustUnderstand_NamesTheFirstNamespaceThatIsNotUnderstood()
    {
        string xml = "<Circles " + Declarations + " mc:MustUnderstand=\"v2 v3\"/>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope, new MceOptions { Understood = UnderstoodNamespaces.Default.With(V1, V2) });

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => View(reader));

        StringAssert.Contains(exception.Message, V3, StringComparison.Ordinal);
        Assert.IsFalse(exception.Message.Contains(V2, StringComparison.Ordinal));
    }

    [TestMethod]
    public void MustUnderstand_OnAnIgnorableNamespace_TakesPrecedenceOverIgnorable()
    {
        string xml = "<Circles " + Declarations + " mc:Ignorable=\"v2\"><v2:Note mc:MustUnderstand=\"v2\"/></Circles>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope, Version1());

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => View(reader));

        Assert.AreEqual("PS0651", exception.Code.Value);
    }

    [TestMethod]
    public void MustUnderstand_OnAnIgnoredElement_IsCheckedBeforeTheElementIsLeftOut()
    {
        string xml = "<Circles " + Declarations + " mc:Ignorable=\"v2\"><v2:Note mc:MustUnderstand=\"v3\"/></Circles>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope, Version1());

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => View(reader));

        StringAssert.Contains(exception.Message, V3, StringComparison.Ordinal);
    }

    [TestMethod]
    public void MustUnderstand_InsideIgnoredContent_IsNotLookedAt()
    {
        string xml = "<Circles " + Declarations + " mc:Ignorable=\"v2\"><v2:Note><Inner mc:MustUnderstand=\"v3\"/></v2:Note><Circle/></Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1());

        AssertItems(View(reader), "0 Circles", "1 Circle", "0 /Circles");
        Assert.AreEqual(0, diagnostics.Diagnostics.Count);
    }

    [TestMethod]
    public void MustUnderstand_AppliesToTheElementThatCarriesItOnly()
    {
        string xml = "<Circles " + Declarations + "><A mc:MustUnderstand=\"mc\"><B/></A><C/></Circles>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope, Version1());

        AssertItems(View(reader), "0 Circles", "1 A", "2 B", "1 /A", "1 C", "0 /Circles");
        Assert.IsTrue(reader.Contexts.CurrentMustUnderstand.IsEmpty);
    }

    [TestMethod]
    public void MustUnderstand_AnUndeclaredPrefix_IsReportedByPs0650AndDoesNotFail()
    {
        string xml = "<Circles " + Declarations + " mc:MustUnderstand=\"v9\"/>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1());

        AssertItems(View(reader), "0 Circles");
        AssertItems(Codes(diagnostics), "PS0650 Warning");
    }

    [TestMethod]
    public void MustUnderstand_AQualifiedName_IsNotAPrefix()
    {
        // mc:MustUnderstand lists prefixes; a token that is not one is reported by PS0650 and the load goes on.
        string xml = "<Circles " + Declarations + " mc:MustUnderstand=\"a:b\"/>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1());

        AssertItems(View(reader), "0 Circles");
        AssertItems(Codes(diagnostics), "PS0650 Warning");
    }

    // ---- Recovery ----

    [TestMethod]
    public void Recovery_TreatsTheNamespaceAsIgnorableWithAWarning()
    {
        string xml =
            "<Circles " + Declarations + ">\n"
            + "<v2:Circle mc:MustUnderstand=\"v2\" Center=\"0,0\"><v2:Child/></v2:Circle>"
            + "<Circle Center=\"1,1\"/>"
            + "</Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        var sink = new RecordingSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(recover: true), sink);

        AssertItems(View(reader), "0 Circles", "1 Circle Center=1,1", "0 /Circles");

        Diagnostic diagnostic = diagnostics.Diagnostics.Single();
        Assert.AreEqual("PS0651", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        StringAssert.Contains(diagnostic.Message, V2, StringComparison.Ordinal);
        Assert.AreEqual(2, diagnostic.Location?.Line);
        Assert.AreEqual(1, sink.Calls.Count);
        StringAssert.StartsWith(sink.Calls[0], "element 0 <v2:Circle ", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Recovery_TheNamespaceIsIgnorableInTheScopeOfTheElementOnly()
    {
        string xml =
            "<Circles " + Declarations + ">"
            + "<Circle mc:MustUnderstand=\"v2\" v2:Opacity=\"0.5\" Color=\"Blue\"><v2:Glow/><Shape/></Circle>"
            + "<Circle v2:Opacity=\"1\"/>"
            + "</Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        var sink = new RecordingSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(recover: true), sink);

        AssertItems(
            View(reader),
            "0 Circles",
            "1 Circle Color=Blue",
            "2 Shape",
            "1 /Circle",
            "1 Circle v2:Opacity=1",
            "0 /Circles");

        // The attribute and the child inside the element were left out; the one after it was not, and is unknown and not ignorable.
        AssertItems(sink.Calls, "attribute " + V2 + " Opacity v2 0.5", "element 0 <v2:Glow xmlns:v2=\"" + V2 + "\" />");
        AssertItems(Codes(diagnostics), "PS0651 Warning", "PS0653 Warning");
    }

    [TestMethod]
    public void Recovery_ANamespaceThatIsUnderstood_RaisesNothing()
    {
        string xml = "<Circles " + Declarations + " mc:MustUnderstand=\"mc\"/>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(recover: true));

        AssertItems(View(reader), "0 Circles");
        Assert.AreEqual(0, diagnostics.Diagnostics.Count);
    }

    [TestMethod]
    public void Recovery_EveryNamespaceThatIsNotUnderstoodIsReported()
    {
        string xml = "<Circles " + Declarations + " mc:MustUnderstand=\"v2 v3\"><v3:A/><v2:B/></Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(recover: true));

        AssertItems(View(reader), "0 Circles", "0 /Circles");
        AssertItems(Codes(diagnostics), "PS0651 Warning", "PS0651 Warning");
    }

    // ---- Unknown namespaces that are not ignorable ----

    [TestMethod]
    public void NonIgnorableUnknown_ByDefault_IsKeptAndReportedOncePerNamespace()
    {
        string xml =
            "<Circles " + Declarations + ">\n"
            + "<v2:Circle/><v2:Circle/><v3:Circle/><v2:Circle/>"
            + "</Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        var sink = new RecordingSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(), sink);

        AssertItems(
            View(reader),
            "0 Circles",
            "1 v2:Circle",
            "1 v2:Circle",
            "1 v3:Circle",
            "1 v2:Circle",
            "0 /Circles");
        Assert.AreEqual(0, sink.Calls.Count);
        AssertItems(Codes(diagnostics), "PS0653 Warning", "PS0653 Warning");
        StringAssert.Contains(diagnostics.Diagnostics[0].Message, V2, StringComparison.Ordinal);
        StringAssert.Contains(diagnostics.Diagnostics[1].Message, V3, StringComparison.Ordinal);
        Assert.AreEqual(2, diagnostics.Diagnostics[0].Location?.Line);
        Assert.AreEqual(PartName, diagnostics.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    public void NonIgnorableUnknown_AnAttribute_IsKeptAndReported()
    {
        string xml = "<Circles " + Declarations + "><Circle v2:Opacity=\"0.5\" Color=\"Blue\"/><Circle v2:Opacity=\"1\"/></Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1());

        AssertItems(View(reader), "0 Circles", "1 Circle v2:Opacity=0.5 Color=Blue", "1 Circle v2:Opacity=1", "0 /Circles");
        Diagnostic diagnostic = diagnostics.Diagnostics.Single();
        Assert.AreEqual("PS0653", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        StringAssert.Contains(diagnostic.Message, "attribute", StringComparison.Ordinal);
    }

    [TestMethod]
    public void NonIgnorableUnknown_AfterTheAttributesWereChecked_TheReaderIsOnTheElement()
    {
        string xml = "<Circles " + Declarations + "><Circle v2:Opacity=\"0.5\" Color=\"Blue\"/></Circles>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope, Version1());

        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());

        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("Circle", reader.Name);
        Assert.AreEqual(2, reader.AttributeCount);
        Assert.AreEqual("Blue", reader.GetAttribute("Color"));
        Assert.AreEqual("0.5", reader.GetAttribute("Opacity", V2));
    }

    [TestMethod]
    public void NonIgnorableUnknown_Error_FailsAtAnElement()
    {
        string xml = "<Circles " + Declarations + ">\n<v2:Circle/></Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(NonIgnorableUnknownPolicy.Error));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => View(reader));

        Assert.AreEqual("PS0653", exception.Code.Value);
        StringAssert.Contains(exception.Message, V2, StringComparison.Ordinal);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        Assert.AreEqual(2, exception.Location?.Line);
        Diagnostic diagnostic = diagnostics.Diagnostics.Single();
        Assert.AreEqual("PS0653", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
    }

    [TestMethod]
    public void NonIgnorableUnknown_Error_FailsAtAnAttribute()
    {
        string xml = "<Circles " + Declarations + "><Circle v3:Opacity=\"0.5\"/></Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(NonIgnorableUnknownPolicy.Error));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => View(reader));

        Assert.AreEqual("PS0653", exception.Code.Value);
        StringAssert.Contains(exception.Message, V3, StringComparison.Ordinal);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostics.Diagnostics.Single().Severity);
    }

    [TestMethod]
    [DataRow(NonIgnorableUnknownPolicy.PreserveWithWarning)]
    [DataRow(NonIgnorableUnknownPolicy.Error)]
    public void NonIgnorableUnknown_IgnorableContent_FollowsIgnorableNotThePolicy(NonIgnorableUnknownPolicy policy)
    {
        string xml = "<Circles " + Declarations + " mc:Ignorable=\"v2\"><v2:Note/><Circle v2:Opacity=\"1\"/></Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(policy));

        AssertItems(View(reader), "0 Circles", "1 Circle", "0 /Circles");
        Assert.AreEqual(0, diagnostics.Diagnostics.Count);
    }

    [TestMethod]
    [DataRow(NonIgnorableUnknownPolicy.PreserveWithWarning)]
    [DataRow(NonIgnorableUnknownPolicy.Error)]
    public void NonIgnorableUnknown_UnderstoodAndStructuralNames_AreNeverUnknown(NonIgnorableUnknownPolicy policy)
    {
        string xml =
            "<Circles " + Declarations + " xml:lang=\"en\" xml:space=\"preserve\" mc:Ignorable=\"v2\">"
            + "<Circle Color=\"Blue\"/>"
            + "</Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1(policy));

        _ = View(reader);

        Assert.AreEqual(0, diagnostics.Diagnostics.Count);
    }

    [TestMethod]
    public void NonIgnorableUnknown_IgnorableInAnAncestorOnly_ReachesItsDescendants()
    {
        string xml =
            "<Circles " + Declarations + ">"
            + "<Group mc:Ignorable=\"v2\"><v2:Note/><Circle v2:Opacity=\"1\"/></Group>"
            + "<v2:After/>"
            + "</Circles>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, Version1());

        AssertItems(View(reader), "0 Circles", "1 Group", "2 Circle", "1 /Group", "1 v2:After", "0 /Circles");
        Diagnostic diagnostic = diagnostics.Diagnostics.Single();
        Assert.AreEqual("PS0653", diagnostic.Code.Value);
        StringAssert.Contains(diagnostic.Message, "element", StringComparison.Ordinal);
    }

    [TestMethod]
    public void NonIgnorableUnknown_ADefaultReader_UsesTheDefaultSet()
    {
        // The reader without options understands the default set: the presentation namespace is kept silently and a Circles one is not.
        const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:c=\"" + V1 + "\"><c:Circle/></p:sld>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, new MceOptions());

        AssertItems(View(reader), "0 p:sld", "1 c:Circle", "0 /p:sld");
        AssertItems(Codes(diagnostics), "PS0653 Warning");
    }

    // ---- Options and construction ----

    [TestMethod]
    public void Options_Defaults()
    {
        var options = new MceOptions();

        Assert.AreSame(UnderstoodNamespaces.Default, options.Understood);
        Assert.AreEqual(NonIgnorableUnknownPolicy.PreserveWithWarning, options.NonIgnorableUnknown);
        Assert.IsFalse(options.TreatMustUnderstandAsIgnorable);
    }

    [TestMethod]
    public void Constructor_RejectsMissingArgumentsAndBadOptions()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var inner = XmlReader.Create(new StringReader("<r/>"));

        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new MceXmlReader(null!, new MceOptions(), null, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new MceXmlReader(inner, null!, null, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new MceXmlReader(inner, new MceOptions(), null, null!));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new MceXmlReader(inner, new MceOptions { Understood = null! }, null, scope));
        Assert.ThrowsExactly<ArgumentException>(
            () => _ = new MceXmlReader(inner, new MceOptions { NonIgnorableUnknown = (NonIgnorableUnknownPolicy)7 }, null, scope));
    }

    [TestMethod]
    public void PublicConstructor_DeliversIgnoredContentToTheSink()
    {
        string xml = "<Circles " + Declarations + " mc:Ignorable=\"v2\"><v2:Note/></Circles>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope, Version1(), sink);

        AssertItems(View(reader), "0 Circles", "0 /Circles");
        Assert.AreEqual(1, sink.Calls.Count);
        StringAssert.StartsWith(sink.Calls[0], "element 0 <v2:Note", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Constructor_WithoutAPartName_LeavesTheLocationUnnamed()
    {
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = new MceXmlReader(
            XmlReader.Create(new StringReader("<Circles " + Declarations + " mc:MustUnderstand=\"v2\"/>"), settings),
            Version1(),
            sink: null,
            scope);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => View(reader));

        Assert.IsNull(exception.Location?.PartName);
    }

    // Records what the reader delivers, one line per call.
    private sealed class RecordingSink : IMcePreservationSink
    {
        public List<string> Calls { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Calls.Add("element " + childIndex + " " + rawXml);
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
            Calls.Add("attribute " + namespaceUri + " " + localName + " " + prefix + " " + value);
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Calls.Add("alternate " + childIndex + " " + record.SelectedChoice);
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
            Calls.Add("wrapper " + childIndex + " " + rawStartTag);
        }
    }
}
