// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
/// Tests of <c>mc:AlternateContent</c> in <see cref="MceXmlReader"/> (T06.03.03): the first <c>mc:Choice</c> whose <c>Requires</c>
/// namespaces are all understood is shown, else the <c>mc:Fallback</c>, else nothing; malformed blocks are reported with PS0652; nested
/// blocks in a selected branch are processed in the branch's scope. The first tests follow the Circles example of ECMA-376-3:2015 section
/// 10.2.1, read by consumers that understand versions 1, 2 and 3.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-235")]
[Requirement("FR-PKG-237")]
[Requirement("FR-PKG-238")]
public sealed class AlternateContentTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string V1 = "http://schemas.openxmlformats.org/Circles/v1";
    private const string V2 = "http://schemas.openxmlformats.org/Circles/v2";
    private const string V3 = "http://schemas.openxmlformats.org/Circles/v3";
    private const string V4 = "urn:circles:v4";
    private const string Declarations =
        "xmlns=\"" + V1 + "\" xmlns:mc=\"" + Mc + "\" xmlns:v1=\"" + V1 + "\" xmlns:v2=\"" + V2 + "\" xmlns:v3=\"" + V3 + "\"";

    private const string InvalidAlternateContent = "PS0652";
    private const string UndeclaredPrefix = "PS0650";

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
    }

    private static XmlReader CreateInner(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        return XmlReader.Create(new StringReader(xml), settings);
    }

    private static MceXmlReader Create(string xml, OperationScope scope, IMcePreservationSink? sink, params string[] understood)
    {
        return Create(CreateInner(xml), scope, sink, understood);
    }

    private static MceXmlReader Create(XmlReader inner, OperationScope scope, IMcePreservationSink? sink, params string[] understood)
    {
        return new MceXmlReader(inner, scope, new HashSet<string>(understood, StringComparer.Ordinal).Contains, sink, PartName);
    }

    // The processed view, one line per element, end tag and text: depth, name and the shown attributes in order.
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
            else if (reader.NodeType == XmlNodeType.Text)
            {
                lines.Add(reader.Depth + " '" + reader.Value + "'");
            }
        }

        return lines;
    }

    private static List<string> ViewOf(string xml, CollectingDiagnosticsSink? diagnostics, params string[] understood)
    {
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, sink: null, understood);
        return View(reader);
    }

    private static string[] Codes(CollectingDiagnosticsSink diagnostics)
    {
        return diagnostics.Diagnostics.Select(static d => d.Code.Value).ToArray();
    }

    private static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // ---- ECMA-376-3 example ----

    private const string EcmaCircles =
        "<Circles " + Declarations + " mc:Ignorable=\"v2 v3\">"
        + "<mc:AlternateContent>"
        + "<mc:Choice Requires=\"v3\"><v3:Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" Opacity=\"0.5\" Luminance=\"20\"/></mc:Choice>"
        + "<mc:Choice Requires=\"v2\"><v2:Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" Opacity=\"0.5\"/></mc:Choice>"
        + "<mc:Fallback><Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\"/></mc:Fallback>"
        + "</mc:AlternateContent>"
        + "</Circles>";

    [TestMethod]
    public void EcmaExample_Version1Consumer_SelectsTheFallback()
    {
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(EcmaCircles, diagnostics, V1), "0 Circles", "1 Circle Center=0,0 Radius=20 Color=Blue", "0 /Circles");
        Assert.IsEmpty(diagnostics.Diagnostics);
    }

    [TestMethod]
    public void EcmaExample_Version2Consumer_SelectsTheSecondChoice()
    {
        AssertItems(
            ViewOf(EcmaCircles, null, V1, V2),
            "0 Circles",
            "1 v2:Circle Center=0,0 Radius=20 Color=Blue Opacity=0.5",
            "0 /Circles");
    }

    [TestMethod]
    public void EcmaExample_Version3Consumer_SelectsTheFirstChoice()
    {
        AssertItems(
            ViewOf(EcmaCircles, null, V1, V2, V3),
            "0 Circles",
            "1 v3:Circle Center=0,0 Radius=20 Color=Blue Opacity=0.5 Luminance=20",
            "0 /Circles");
    }

    [TestMethod]
    public void BranchElements_HaveTheAttributesOfTheInputOnly()
    {
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(EcmaCircles, scope, sink: null, V1, V2);
        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());

        Assert.AreEqual("v2:Circle", reader.Name);
        Assert.AreEqual(V2, reader.NamespaceURI);
        Assert.AreEqual(4, reader.AttributeCount);
        Assert.AreEqual(V2, reader.LookupNamespace("v2"));
        Assert.AreEqual(V3, reader.LookupNamespace("v3"));
        Assert.AreEqual(V1, reader.LookupNamespace(string.Empty));
    }

    // ---- Selection ----

    [TestMethod]
    public void MultipleChoices_TheFirstUnderstoodOneIsSelected()
    {
        string xml =
            "<r " + Declarations + "><before/><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v3\"><a/></mc:Choice>"
            + "<mc:Choice Requires=\"v2\"><b/>text<c k=\"1\"/></mc:Choice>"
            + "<mc:Choice Requires=\"v1\"><d/></mc:Choice>"
            + "<mc:Fallback><e/></mc:Fallback>"
            + "</mc:AlternateContent><after/></r>";

        AssertItems(ViewOf(xml, null, V1, V2), "0 r", "1 before", "1 b", "1 'text'", "1 c k=1", "1 after", "0 /r");
    }

    [TestMethod]
    [DataRow(new[] { V1, V2 }, "1 two")]
    [DataRow(new[] { V1, V3 }, "1 one")]
    [DataRow(new[] { V1, V2, V3 }, "1 both")]
    public void MultiPrefixRequires_NeedsEveryNamespace(string[] understood, string shown)
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v2&#9;v3\"><both/></mc:Choice>"
            + "<mc:Choice Requires=\" v2 \"><two/></mc:Choice>"
            + "<mc:Fallback><one/></mc:Fallback>"
            + "</mc:AlternateContent></r>";

        AssertItems(ViewOf(xml, null, understood), "0 r", shown, "0 /r");
    }

    [TestMethod]
    public void RequiresPrefixDeclaredOnTheChoice_ResolvesThere()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v4\" xmlns:v4=\"" + V4 + "\"><four/></mc:Choice>"
            + "<mc:Fallback><one/></mc:Fallback>"
            + "</mc:AlternateContent></r>";

        AssertItems(ViewOf(xml, null, V1, V4), "0 r", "1 four", "0 /r");
        AssertItems(ViewOf(xml, null, V1), "0 r", "1 one", "0 /r");
    }

    [TestMethod]
    public void MceAndXmlNamespaces_AreAlwaysUnderstoodInRequires()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"mc xml\"><a/></mc:Choice><mc:Fallback><b/></mc:Fallback>"
            + "</mc:AlternateContent></r>";

        AssertItems(ViewOf(xml, null), "0 r", "1 a", "0 /r");
    }

    [TestMethod]
    public void MissingFallback_ShowsNothing()
    {
        string xml =
            "<r " + Declarations + "><a/><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v2\"><b/></mc:Choice><mc:Choice Requires=\"v3\"><c/></mc:Choice>"
            + "</mc:AlternateContent><d/></r>";
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, diagnostics, V1), "0 r", "1 a", "1 d", "0 /r");
        Assert.IsEmpty(diagnostics.Diagnostics);
    }

    [TestMethod]
    public void UnselectedBranches_AreNotProcessed()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v2\"><a mc:Ignorable=\"zz\" mc:ProcessContent=\"yy:q\"/></mc:Choice>"
            + "<mc:Fallback><f/></mc:Fallback>"
            + "<mc:Fallback><g mc:Ignorable=\"ww\"/></mc:Fallback>"
            + "</mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        AssertItems(View(reader), "0 r", "1 f", "0 /r");

        // Only the second mc:Fallback is reported; the undeclared prefixes in the branches that were not selected are not.
        AssertItems(Codes(diagnostics), InvalidAlternateContent);
        Assert.IsEmpty(reader.PartContext.Ignorable);
    }

    // ---- Malformed blocks ----

    [TestMethod]
    public void FallbackFirst_IsReportedAndNotSelected()
    {
        string xml =
            "<r " + Declarations + ">\n<mc:AlternateContent>\n"
            + "<mc:Fallback><f/></mc:Fallback>\n"
            + "<mc:Choice Requires=\"v2\"><c/></mc:Choice>\n"
            + "</mc:AlternateContent></r>";
        var notUnderstood = new CollectingDiagnosticsSink();
        var understood = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, notUnderstood, V1), "0 r", "0 /r");
        AssertItems(ViewOf(xml, understood, V1, V2), "0 r", "1 c", "0 /r");

        AssertItems(Codes(notUnderstood), InvalidAlternateContent);
        Diagnostic diagnostic = notUnderstood.Diagnostics[0];
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
        Assert.AreEqual(3, diagnostic.Location?.Line);
        Assert.AreEqual(2, diagnostic.Location?.Column);
        Assert.Contains("mc:Fallback comes before an mc:Choice", diagnostic.Message);
        AssertItems(Codes(understood), InvalidAlternateContent);
    }

    [TestMethod]
    public void ChoiceWithoutRequires_IsReportedAndSkipped()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice><x/></mc:Choice>"
            + "<mc:Choice Requires=\" &#10; \"><y/></mc:Choice>"
            + "<mc:Choice Requires=\"v1\"><z/></mc:Choice>"
            + "</mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, diagnostics, V1), "0 r", "1 z", "0 /r");
        AssertItems(Codes(diagnostics), InvalidAlternateContent, InvalidAlternateContent);
        Assert.IsTrue(diagnostics.Diagnostics.All(static d => d.Message.Contains("no Requires value", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("<mc:AlternateContent/>")]
    [DataRow("<mc:AlternateContent> <!--c--> </mc:AlternateContent>")]
    public void EmptyBlock_IsReported(string block)
    {
        string xml = "<r " + Declarations + "><a/>" + block + "<b/></r>";
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, diagnostics, V1), "0 r", "1 a", "1 b", "0 /r");
        AssertItems(Codes(diagnostics), InvalidAlternateContent);
        Assert.Contains("no mc:Choice and no mc:Fallback", diagnostics.Diagnostics[0].Message);
    }

    [TestMethod]
    public void SecondFallback_IsReportedAndTheFirstIsSelected()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v2\"><c/></mc:Choice><mc:Fallback><f1/></mc:Fallback><mc:Fallback><f2/></mc:Fallback>"
            + "</mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, diagnostics, V1), "0 r", "1 f1", "0 /r");
        AssertItems(Codes(diagnostics), InvalidAlternateContent);
        Assert.Contains("more than one mc:Fallback", diagnostics.Diagnostics[0].Message);
    }

    [TestMethod]
    public void OtherChildElements_AreReportedAndNeverSelected()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<v1:x/><mc:Other><y/></mc:Other><mc:Choice Requires=\"v2\"/><mc:Fallback><f/></mc:Fallback>"
            + "</mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, diagnostics, V1), "0 r", "1 f", "0 /r");
        AssertItems(Codes(diagnostics), InvalidAlternateContent, InvalidAlternateContent);
    }

    [TestMethod]
    public void FallbackWithoutChoice_IsReportedAndSelected()
    {
        string xml = "<r " + Declarations + "><mc:AlternateContent><mc:Fallback><f/></mc:Fallback></mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, diagnostics, V1), "0 r", "1 f", "0 /r");
        AssertItems(Codes(diagnostics), InvalidAlternateContent);
        Assert.Contains("no mc:Choice", diagnostics.Diagnostics[0].Message);
    }

    [TestMethod]
    public void TextOfTheBlock_IsReportedAndNotShown()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>stray<mc:Choice Requires=\"v1\"><a/>kept</mc:Choice></mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, diagnostics, V1), "0 r", "1 a", "1 'kept'", "0 /r");
        AssertItems(Codes(diagnostics), InvalidAlternateContent);
    }

    [TestMethod]
    public void UndeclaredRequiresPrefix_IsReportedAndTheChoiceIsNotSelected()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v1 nope\"><a/></mc:Choice><mc:Choice Requires=\"v1:x\"><b/></mc:Choice><mc:Fallback><f/></mc:Fallback>"
            + "</mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();

        AssertItems(ViewOf(xml, diagnostics, V1), "0 r", "1 f", "0 /r");
        AssertItems(Codes(diagnostics), UndeclaredPrefix, UndeclaredPrefix);
    }

    // ---- Nested blocks and the branch's scope ----

    [TestMethod]
    [DataRow(new[] { V1, V2, V3 }, "2 deep3")]
    [DataRow(new[] { V1, V2, V3, V4 }, "2 deep4")]
    [DataRow(new[] { V1, V2 }, "2 deepF")]
    public void NestedBlockInsideASelectedBranch_IsProcessedInTheBranchScope(string[] understood, string deep)
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v2\" xmlns:v4=\"" + V4 + "\">"
            + "<v2:a><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v4\"><deep4/></mc:Choice>"
            + "<mc:Choice Requires=\"v3\"><deep3/></mc:Choice>"
            + "<mc:Fallback><deepF/></mc:Fallback>"
            + "</mc:AlternateContent></v2:a>"
            + "<b/>"
            + "</mc:Choice>"
            + "<mc:Fallback><f/></mc:Fallback>"
            + "</mc:AlternateContent><c/></r>";

        AssertItems(ViewOf(xml, null, understood), "0 r", "1 v2:a", deep, "1 /v2:a", "1 b", "1 c", "0 /r");
    }

    [TestMethod]
    public void NestedBlockAsAChildOfTheBranch_IsLiftedToo()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent><mc:Choice Requires=\"v1\">"
            + "<mc:AlternateContent><mc:Choice Requires=\"v2\"><x/></mc:Choice><mc:Fallback><y/><z/></mc:Fallback></mc:AlternateContent>"
            + "<w/>"
            + "</mc:Choice></mc:AlternateContent></r>";

        AssertItems(ViewOf(xml, null, V1), "0 r", "1 y", "1 z", "1 w", "0 /r");
    }

    [TestMethod]
    public void MceAttributesOfTheBlockAndTheBranch_ApplyToTheBranchOnly()
    {
        string xml =
            "<r " + Declarations + "><a/>"
            + "<mc:AlternateContent mc:Ignorable=\"v2\"><mc:Choice Requires=\"v1\" mc:Ignorable=\"v3\">"
            + "<v3:x/><b v2:k=\"1\" v3:m=\"2\"/><v2:y/>"
            + "</mc:Choice></mc:AlternateContent>"
            + "<c v3:m=\"3\"/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 a", "1 b", "1 c v3:m=3", "0 /r");
        AssertItems(
            sink.Calls,
            "alternate 1 0",
            "element 1 <v3:x xmlns:v3=\"" + V3 + "\" />",
            "attribute " + V2 + " k v2 1",
            "attribute " + V3 + " m v3 2",
            "element 2 <v2:y xmlns:v2=\"" + V2 + "\" />");
    }

    [TestMethod]
    public void PrefixesDeclaredOutsideTheBlock_ResolveInTheBranch()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent><mc:Choice Requires=\"v1\">"
            + "<a mc:Ignorable=\"v3\" mc:ProcessContent=\"w v2:*\"/>"
            + "</mc:Choice></mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        AssertItems(View(reader), "0 r", "1 a", "0 /r");

        Assert.IsEmpty(diagnostics.Diagnostics);
        AssertItems(reader.PartContext.Ignorable.Select(static p => p.Key + "=" + p.Value), "v3=" + V3);
        AssertItems(reader.PartContext.ProcessContent.Select(static p => p.Key + "=" + p.Value), "w=" + V1, "v2:*=" + V2);
    }

    [TestMethod]
    public void XmlLangAndSpaceInScope_ReachTheBranch()
    {
        string xml =
            "<r " + Declarations + " xml:lang=\"en-US\" xml:space=\"preserve\"><mc:AlternateContent><mc:Choice Requires=\"v1\">"
            + "<a/> <b xml:lang=\"de-DE\"/>"
            + "</mc:Choice></mc:AlternateContent><c/></r>";
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("a", reader.Name);
        Assert.AreEqual("en-US", reader.XmlLang);
        Assert.AreEqual(XmlSpace.Preserve, reader.XmlSpace);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.SignificantWhitespace, reader.NodeType);
        Assert.AreEqual(" ", reader.Value);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("b", reader.Name);
        Assert.AreEqual("de-DE", reader.XmlLang);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("c", reader.Name);
        Assert.AreEqual("en-US", reader.XmlLang);
    }

    [TestMethod]
    public void IgnoredContentAfterTheBlock_CountsTheLiftedChildren()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\"><a/>"
            + "<mc:AlternateContent><mc:Choice Requires=\"v1\"><b/><c/></mc:Choice></mc:AlternateContent>"
            + "<v2:x/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 a", "1 b", "1 c", "0 /r");
        AssertItems(sink.Calls, "alternate 1 0", "element 3 <v2:x xmlns:v2=\"" + V2 + "\" />");
    }

    // ---- The reader of a branch ----

    [TestMethod]
    public void LineInfoInsideTheBranch_IsThatOfTheInput()
    {
        string xml =
            "<r " + Declarations + ">\n<mc:AlternateContent>\n<mc:Choice Requires=\"v1\">\n<a/>\n  <b mc:Ignorable=\"zz\"/></mc:Choice>"
            + "</mc:AlternateContent></r>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        NextElement(reader);
        NextElement(reader);
        Assert.AreEqual("a", reader.Name);
        Assert.IsTrue(reader.HasLineInfo());
        Assert.AreEqual(4, reader.LineNumber);
        Assert.AreEqual(2, reader.LinePosition);
        AssertItems(View(reader), "1 b", "0 /r");

        AssertItems(Codes(diagnostics), UndeclaredPrefix);
        Assert.AreEqual(5, diagnostics.Diagnostics[0].Location?.Line);
        Assert.AreEqual(4, diagnostics.Diagnostics[0].Location?.Column);
    }

    [TestMethod]
    public void NamesInTheBranch_ComeFromTheNameTableOfTheWrappedReader()
    {
        string xml = "<r " + Declarations + "><mc:AlternateContent><mc:Choice Requires=\"v1\"><leaf/></mc:Choice></mc:AlternateContent></r>";
        using OperationScope scope = NewScope();
        XmlReader inner = CreateInner(xml);
        XmlNameTable table = inner.NameTable;
        using MceXmlReader reader = Create(inner, scope, sink: null, V1);

        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());

        Assert.AreEqual("leaf", reader.LocalName);
        Assert.AreSame(table, reader.NameTable);
        Assert.AreSame(table.Get("leaf"), reader.LocalName);
        Assert.AreSame(table.Get(V1), reader.NamespaceURI);
    }

    [TestMethod]
    public void OuterXmlAndSkip_SeeTheProcessedView()
    {
        string xml =
            "<r " + Declarations + "><p k=\"1\"><mc:AlternateContent><mc:Choice Requires=\"v1\"><a><b/></a></mc:Choice>"
            + "<mc:Fallback><f/></mc:Fallback></mc:AlternateContent></p><q/></r>";
        using OperationScope scope = NewScope();
        using MceXmlReader outer = Create(xml, scope, sink: null, V1);
        Assert.IsTrue(outer.Read());

        Assert.AreEqual(
            "<r " + Declarations + "><p k=\"1\"><a><b /></a></p><q /></r>",
            outer.ReadOuterXml());

        using MceXmlReader skipping = Create(xml, scope, sink: null, V1);
        Assert.IsTrue(skipping.Read());
        Assert.IsTrue(skipping.Read());
        Assert.AreEqual("p", skipping.Name);
        skipping.Skip();
        Assert.AreEqual("q", skipping.Name);
        Assert.AreEqual(1, skipping.Depth);
        Assert.AreEqual(2, skipping.Contexts.Depth);
    }

    [TestMethod]
    public void Dispose_InsideABranch_DisposesTheWrappedReader()
    {
        string xml = "<r " + Declarations + "><mc:AlternateContent><mc:Choice Requires=\"v1\"><a/></mc:Choice></mc:AlternateContent></r>";
        using OperationScope scope = NewScope();
        XmlReader inner = CreateInner(xml);
        MceXmlReader reader = Create(inner, scope, sink: null, V1);
        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("a", reader.Name);

        reader.Dispose();

        Assert.AreEqual(ReadState.Closed, inner.ReadState);
    }

    // ---- Limits ----

    [TestMethod]
    public void DepthInsideABranchThatIsNotSelected_CountsAgainstMaxXmlDepth()
    {
        var diagnostics = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(diagnostics, limits);
        string xml = "<r " + Declarations + "><mc:AlternateContent><mc:Choice Requires=\"v2\"><a/></mc:Choice></mc:AlternateContent></r>";
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => View(reader));

        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
        Assert.AreEqual(3L, exception.ConfiguredValue);
        Assert.AreEqual(4L, exception.ObservedValue);
        AssertItems(Codes(diagnostics), "PS0511");
    }

    [TestMethod]
    public void NestedBlocks_CountAgainstMaxAlternateContentDepth()
    {
        static string Nest(int levels)
        {
            return levels == 0
                ? "<leaf/>"
                : "<mc:AlternateContent><mc:Choice Requires=\"v3\"/><mc:Fallback>" + Nest(levels - 1) + "</mc:Fallback></mc:AlternateContent>";
        }

        ResourceLimits limits = ResourceLimits.Server with { MaxAlternateContentDepth = 2 };

        using (OperationScope scope = NewScope(limits: limits))
        using (MceXmlReader reader = Create("<r " + Declarations + ">" + Nest(2) + "</r>", scope, sink: null, V1))
        {
            AssertItems(View(reader), "0 r", "1 leaf", "0 /r");
        }

        var diagnostics = new CollectingDiagnosticsSink();
        using (OperationScope scope = NewScope(diagnostics, limits))
        using (MceXmlReader reader = Create("<r " + Declarations + ">" + Nest(3) + "</r>", scope, sink: null, V1))
        {
            ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => View(reader));

            Assert.AreEqual(LimitIds.MaxAlternateContentDepth, exception.LimitId);
            Assert.AreEqual(2L, exception.ConfiguredValue);
            Assert.AreEqual(3L, exception.ObservedValue);
            AssertItems(Codes(diagnostics), "PS0511");
        }
    }

    // ---- Over the safe reader ----

    [TestMethod]
    [DataRow(false, "p:pic", 0, 4)]
    [DataRow(true, "p:sp", 1, 3)]
    public void OverTheSafeReader_SelectsByTheUnderstoodSet(bool understandsA14, string shown, int attributes, int line)
    {
        string xml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<p:sld xmlns:p=\"urn:p\" xmlns:mc=\"" + Mc + "\" xmlns:a14=\"urn:a14\" mc:Ignorable=\"a14\"><p:cSld>"
            + "<mc:AlternateContent>\r\n<mc:Choice Requires=\"a14\"><p:sp a14:x=\"1\"/></mc:Choice>\r\n"
            + "<mc:Fallback><p:pic/></mc:Fallback></mc:AlternateContent>"
            + "</p:cSld></p:sld>";
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using var reader = new MceXmlReader(
            SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, PartName),
            scope,
            namespaceUri => namespaceUri == "urn:p" || (understandsA14 && namespaceUri == "urn:a14"),
            sink: null,
            PartName);

        NextElement(reader);
        NextElement(reader);
        NextElement(reader);
        Assert.AreEqual(shown, reader.Name);
        Assert.AreEqual(2, reader.Depth);
        Assert.AreEqual(attributes, reader.AttributeCount);
        Assert.AreEqual(line, reader.LineNumber);
        AssertItems(View(reader), "1 /p:cSld", "0 /p:sld");
        Assert.IsEmpty(diagnostics.Diagnostics);
    }

    // ---- Names that XML reserves ----

    [TestMethod]
    public void BlockWithAnElementOfTheReservedPrefix_FailsAsACorruptDocumentWithPs0610()
    {
        // <xmlns:y/> is a name that the XML reader accepts and that the writer which copies the block refuses.
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        string xml = "<r " + Declarations + ">\n<mc:AlternateContent><mc:Choice Requires=\"v2\">\n<xmlns:y/></mc:Choice><mc:Fallback/></mc:AlternateContent></r>";
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => View(reader));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        Assert.AreEqual(3, exception.Location?.Line);
        Assert.AreEqual(2, exception.Location?.Column);
        Assert.IsNotNull(exception.InnerException, "The refusal of the writer is kept as the cause.");
        Diagnostic diagnostic = diagnostics.Diagnostics.Single();
        Assert.AreEqual("PS0610", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
    }

    // Reads to the next element of the processed view.
    private static void NextElement(MceXmlReader reader)
    {
        do
        {
            Assert.IsTrue(reader.Read());
        }
        while (reader.NodeType != XmlNodeType.Element);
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
