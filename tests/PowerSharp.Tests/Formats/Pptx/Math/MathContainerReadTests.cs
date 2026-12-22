// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// Tests of the reader of the Office Math containers and arguments (<see cref="MathReader"/>, <see cref="OnOffValue"/>, T19.02.01). The documents are written by hand
/// from <c>CT_OMathPara</c>, <c>CT_OMathParaPr</c>, <c>CT_OMath</c>, <c>CT_OMathArg</c>, <c>CT_OMathArgPr</c>, <c>CT_CtrlPr</c> and <c>CT_OnOff</c> of ECMA-376-1 section
/// 22.1.2 and from spec 19 section 5.1; the expected values come from those definitions, not from the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-001")]
[Requirement("SR-MTH-002")]
[Requirement("SR-MTH-003")]
[Requirement("SR-MTH-009")]
[Requirement("SR-MTH-037")]
public sealed class MathContainerReadTests
{
    private const string PartPath = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    private const string MStrict = "http://purl.oclc.org/ooxml/officeDocument/math";
    private const string X = "urn:test:x";
    private const string Declarations = " xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + M + "\" xmlns:a=\"" + A + "\" xmlns:x=\"" + X + "\"";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static RelationshipHyperlinkHost NewHost()
    {
        return new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(PartPath)));
    }

    private static PreservedPayload Payload(string content, string declarations = Declarations, IEnumerable<PreservedNamespace>? outside = null)
    {
        string text = "<a14:m" + declarations + ">" + content + "</a14:m>";
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), A14, "m", text, "a14", outside);
    }

    // Reads an a14:m element with the given content through the payload entry of the reader.
    private static InlineItem Read(string content, out RecordingDiagnosticsSink sink, string declarations = Declarations, IEnumerable<PreservedNamespace>? outside = null)
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        return MathReader.Read(context, Payload(content, declarations, outside), NewHost(), PartPath);
    }

    private static MathItem ReadMath(string content)
    {
        InlineItem item = Read(content, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.IsInstanceOfType<MathItem>(item);
        return (MathItem)item;
    }

    // Runs a test on a reader positioned on the root element of a part made of the fragment, which declares the math, DrawingML and test namespaces.
    private static void OnElement(string fragment, Action<MathReadState> test, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope, mceOptions: MathReader.WithMathNamespaces(PptxUnderstoodNamespaces.MceOptions));
        int nameEnd = fragment.IndexOfAny([' ', '/', '>']);
        string xml = fragment[..nameEnd] + Declarations + fragment[nameEnd..];
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartPath, ownsStream: true);
        while (reader.Read() && reader.NodeType != XmlNodeType.Element)
        {
        }

        test(new MathReadState(context, reader, NewHost()));
    }

    private static MathArgument ReadArgument(string fragment, out RecordingDiagnosticsSink sink)
    {
        MathArgument argument = new MathStructuresHarness().Argument;
        OnElement(fragment, state => MathReader.ReadArgument(state, argument), out sink);
        return argument;
    }

    private static string Names(IReadOnlyList<MathNode> nodes)
    {
        return string.Join("|", nodes.Select(static node => node is PreservedMathNode preserved ? preserved.Payload.LocalName : node.GetType().Name));
    }

    // ---- a14:m ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void DisplayMath_ReadsIntoAMathItemWithAParagraph()
    {
        MathItem item = ReadMath(
            "<m:oMathPara><m:oMathParaPr><m:jc m:val=\"left\"/></m:oMathParaPr>"
            + "<m:oMath><m:r><m:t>a</m:t></m:r></m:oMath><m:oMath><m:r><m:t>b</m:t></m:r><m:f><m:num/><m:den/></m:f></m:oMath></m:oMathPara>");

        Assert.IsTrue(item.IsDisplay);
        var paragraph = (MathParagraph)item.Content;
        Assert.AreEqual(MathJustification.Left, paragraph.Justification);
        Assert.HasCount(2, paragraph.Zones);
        Assert.AreEqual("MathRun", Names(paragraph.Zones[0].Nodes));
        Assert.AreEqual("MathRun|MathFraction", Names(paragraph.Zones[1].Nodes));
        Assert.AreEqual("a", ((MathRun)paragraph.Zones[0].Nodes[0]).Text);

        // The element as read stays on the item for the writer.
        Assert.IsNotNull(item.Xml);
        StringAssert.StartsWith(item.Xml.Text, "<a14:m");
    }

    [TestMethod]
    public void InlineMath_ReadsIntoAMathItemWithAZone_NodesInDocumentOrder()
    {
        MathItem item = ReadMath("<m:oMath><m:sSup><m:e/><m:sup/></m:sSup><m:r><m:t>+</m:t></m:r><m:nary><m:sub/><m:sup/><m:e/></m:nary><m:d><m:e/></m:d></m:oMath>");

        Assert.IsFalse(item.IsDisplay);
        var zone = (MathZone)item.Content;
        Assert.AreEqual("MathSuperscript|MathRun|MathNary|MathDelimiter", Names(zone.Nodes));
        Assert.AreSame(zone, zone.Nodes[0].Parent);
        Assert.AreSame(item, zone.Parent);
    }

    [TestMethod]
    public void WhiteSpaceAroundTheMathChild_DoesNotCount()
    {
        MathItem item = ReadMath("\n  <m:oMath>\n    <m:r><m:t>x</m:t></m:r>\n  </m:oMath>\n");

        Assert.AreEqual("MathRun", Names(((MathZone)item.Content).Nodes));
    }

    [TestMethod]
    [DataRow("", DisplayName = "empty")]
    [DataRow("<a:r><a:t>x</a:t></a:r>", DisplayName = "a DrawingML run")]
    [DataRow("<m:oMath/><m:oMath/>", DisplayName = "two zones")]
    [DataRow("<m:oMathPara><m:oMath/></m:oMathPara><m:oMath/>", DisplayName = "a paragraph and a zone")]
    [DataRow("<m:r><m:t>x</m:t></m:r>", DisplayName = "a run without a zone")]
    [DataRow("text<m:oMath/>", DisplayName = "text before the zone")]
    [DataRow("<m:oMathParaPr/>", DisplayName = "a math element that is not a container")]
    public void OtherContent_IsKeptAsPreservedInline(string content)
    {
        PreservedPayload payload = Payload(content);
        var sink = new RecordingDiagnosticsSink();
        InlineItem item;
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)))
        {
            item = MathReader.Read(new PptxReadContext(scope), payload, NewHost(), PartPath);
        }

        Assert.IsInstanceOfType<PreservedInline>(item);
        Assert.AreSame(payload, ((PreservedInline)item).Payload);
        sink.AssertCodes("PS1901");
        sink.AssertSeverity("PS1901", DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void EmptyA14M_WithoutContent_IsKeptAsPreservedInline()
    {
        var payload = PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), A14, "m", "<a14:m xmlns:a14=\"" + A14 + "\"/>", "a14");
        var sink = new RecordingDiagnosticsSink();
        InlineItem item;
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)))
        {
            item = MathReader.Read(new PptxReadContext(scope), payload, NewHost(), PartPath);
        }

        Assert.IsInstanceOfType<PreservedInline>(item);
        sink.AssertCodes("PS1901");
    }

    [TestMethod]
    public void NamespacesDeclaredOutsideThePayload_AreInScope()
    {
        // The text relies on m and a14 being declared further out, as a recorder lists them.
        PreservedNamespace[] outside = [new("a14", A14), new("m", M)];

        InlineItem item = Read("<m:oMath><m:r><m:t>x</m:t></m:r></m:oMath>", out RecordingDiagnosticsSink sink, declarations: string.Empty, outside: outside);

        sink.AssertNone();
        Assert.AreEqual("MathRun", Names(((MathZone)((MathItem)item).Content).Nodes));
    }

    [TestMethod]
    public void IgnorablePrefixesWhereThePayloadWasRead_StayIgnorable()
    {
        PreservedNamespace[] outside = [new("a14", A14), new("m", M), new("w14", "urn:test:w14")];
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            A14,
            "m",
            "<a14:m><m:oMath><w14:extra/><m:r><m:t>x</m:t></m:r></m:oMath></a14:m>",
            "a14",
            outside,
            new PreservedMceContext(ignorable: ["w14"]));
        var sink = new RecordingDiagnosticsSink();
        InlineItem item;
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)))
        {
            item = MathReader.Read(new PptxReadContext(scope), payload, NewHost(), PartPath);
        }

        // The ignorable element is left out of the processed view, so it is not a node. It stays in the element that the item keeps, but an edit of the equation loses it, which is reported.
        _ = sink.Only("PS1901");
        Assert.AreEqual("MathRun", Names(((MathZone)((MathItem)item).Content).Nodes));
    }

    [TestMethod]
    [Requirement("SR-MTH-057")]
    public void StrictMathNamespace_Reads()
    {
        string declarations = " xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + MStrict + "\"";

        InlineItem item = Read(
            "<m:oMathPara><m:oMathParaPr><m:jc m:val=\"right\"/></m:oMathParaPr><m:oMath><m:r><m:t>x</m:t></m:r></m:oMath></m:oMathPara>",
            out RecordingDiagnosticsSink sink,
            declarations);

        sink.AssertNone();
        var paragraph = (MathParagraph)((MathItem)item).Content;
        Assert.AreEqual(MathJustification.Right, paragraph.Justification);
        Assert.AreEqual("MathRun", Names(paragraph.Zones[0].Nodes));
    }

    [TestMethod]
    [Requirement("FR-MTH-230")]
    public void MoreNodesThanTheLimit_IsKeptAsPreservedInlineWithPS1904()
    {
        var content = new StringBuilder("<m:oMath>");
        for (int i = 0; i <= 100_000; i++)
        {
            content.Append("<m:r/>");
        }

        content.Append("</m:oMath>");

        InlineItem item = Read(content.ToString(), out RecordingDiagnosticsSink sink);

        Assert.IsInstanceOfType<PreservedInline>(item);
        sink.AssertCodes("PS1904");
        sink.AssertSeverity("PS1904", DiagnosticSeverity.Error);
    }

    [TestMethod]
    [Requirement("FR-MTH-230")]
    public void AsManyNodesAsTheLimit_AreRead()
    {
        var content = new StringBuilder("<m:oMath>");
        for (int i = 0; i < 100_000; i++)
        {
            content.Append("<m:r/>");
        }

        content.Append("</m:oMath>");

        MathItem item = ReadMath(content.ToString());

        Assert.HasCount(100_000, ((MathZone)item.Content).Nodes);
    }

    [TestMethod]
    public void ReadContent_LeavesTheReaderOnTheEndTag()
    {
        OnElement(
            "<a14:m><m:oMath><m:r/></m:oMath></a14:m>",
            state =>
            {
                MathContent? content = MathReader.ReadContent(state.Context, state.Reader, state.Host, out MathReadOutcome outcome);

                Assert.AreEqual(MathReadOutcome.Math, outcome);
                Assert.IsInstanceOfType<MathZone>(content);
                Assert.AreEqual(XmlNodeType.EndElement, state.Reader.NodeType);
                Assert.AreEqual("m", state.Reader.LocalName);
            },
            out RecordingDiagnosticsSink sink);

        sink.AssertNone();
    }

    // ---- m:oMathPara ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("left", MathJustification.Left)]
    [DataRow("right", MathJustification.Right)]
    [DataRow("center", MathJustification.Center)]
    [DataRow("centerGroup", MathJustification.CenterGroup)]
    public void Justification_ReadsEveryToken(string token, MathJustification expected)
    {
        MathItem item = ReadMath("<m:oMathPara><m:oMathParaPr><m:jc m:val=\"" + token + "\"/></m:oMathParaPr><m:oMath/></m:oMathPara>");

        var paragraph = (MathParagraph)item.Content;
        Assert.AreEqual(expected, paragraph.Justification);
        Assert.AreEqual(expected, paragraph.EffectiveJustification);
    }

    [TestMethod]
    public void Justification_Absent_IsUndeclared_AndEffectivelyCenterGroup()
    {
        MathItem item = ReadMath("<m:oMathPara><m:oMathParaPr/><m:oMath/></m:oMathPara>");

        var paragraph = (MathParagraph)item.Content;
        Assert.IsNull(paragraph.Justification);
        Assert.AreEqual(MathJustification.CenterGroup, paragraph.EffectiveJustification);
    }

    [TestMethod]
    public void Justification_UnknownToken_IsKeptWithPS1907()
    {
        InlineItem item = Read("<m:oMathPara><m:oMathParaPr><m:jc m:val=\"inside\"/></m:oMathParaPr><m:oMath/></m:oMathPara>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        var paragraph = (MathParagraph)((MathItem)item).Content;
        Assert.AreEqual(MathJustification.Unknown, paragraph.Justification);
        Assert.AreEqual(MathJustification.CenterGroup, paragraph.EffectiveJustification);
        Assert.AreEqual("inside", paragraph.JustificationToken);
    }

    [TestMethod]
    [DataRow("<m:jc/>", DisplayName = "no m:val")]
    [DataRow("<m:jc m:val=\"\"/>", DisplayName = "empty m:val")]
    [DataRow("<m:jc val=\"left\"/>", DisplayName = "unqualified val")]
    public void Justification_WithoutAValue_IsUndeclaredWithPS1907(string jc)
    {
        InlineItem item = Read("<m:oMathPara><m:oMathParaPr>" + jc + "</m:oMathParaPr><m:oMath/></m:oMathPara>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.IsNull(((MathParagraph)((MathItem)item).Content).Justification);
    }

    [TestMethod]
    public void DuplicatePropertiesAndJustification_FirstWins_WithPS1907()
    {
        InlineItem item = Read(
            "<m:oMathPara><m:oMathParaPr><m:jc m:val=\"left\"/><m:jc m:val=\"right\"/></m:oMathParaPr>"
            + "<m:oMathParaPr><m:jc m:val=\"center\"/></m:oMathParaPr><m:oMath/></m:oMathPara>",
            out RecordingDiagnosticsSink sink);

        sink.AssertCodesInAnyOrder("PS1907", "PS1907");
        Assert.AreEqual(MathJustification.Left, ((MathParagraph)((MathItem)item).Content).Justification);
    }

    [TestMethod]
    public void ParagraphWithoutZone_KeepsOneEmptyZoneWithPS1907()
    {
        InlineItem item = Read("<m:oMathPara><m:oMathParaPr><m:jc m:val=\"center\"/></m:oMathParaPr></m:oMathPara>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        var paragraph = (MathParagraph)((MathItem)item).Content;
        Assert.HasCount(1, paragraph.Zones);
        Assert.IsEmpty(paragraph.Zones[0].Nodes);
        Assert.AreEqual(MathJustification.Center, paragraph.Justification);
    }

    [TestMethod]
    public void UnknownChildOfTheParagraph_IsKeptAtItsPositionAmongTheZones()
    {
        InlineItem item = Read(
            "<m:oMathPara><m:oMath><m:r/></m:oMath><a:between/><m:oMath><m:r/></m:oMath><m:oMath/></m:oMathPara>",
            out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1901");
        var paragraph = (MathParagraph)((MathItem)item).Content;
        Assert.HasCount(3, paragraph.Zones);
        PreservedPayload kept = paragraph.Preserved.Single();
        Assert.AreEqual("between", kept.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept.Anchor);
    }

    // ---- m:oMath ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-MTH-012")]
    public void UnknownElementInAZone_IsAPreservedNodeAtItsPosition_WithPS1901()
    {
        InlineItem item = Read("<m:oMath><m:r/><x:unknown a=\"1\"><x:child/></x:unknown><m:foo/><m:r/></m:oMath>", out RecordingDiagnosticsSink sink);

        // One PS1901 for each unknown element name; the markup-compatibility reader of the element reports the namespace that is neither understood nor ignorable.
        sink.AssertCodesInAnyOrder("PS0653", "PS1901", "PS1901");
        var zone = (MathZone)((MathItem)item).Content;
        Assert.AreEqual("MathRun|unknown|foo|MathRun", Names(zone.Nodes));
        var unknown = (PreservedMathNode)zone.Nodes[1];
        Assert.AreEqual(X, unknown.Payload.NamespaceUri);
        StringAssert.Contains(unknown.Payload.Text, "x:child");
    }

    [TestMethod]
    public void EveryRunAndStructureOfSection22_1_2_IsReadIntoItsModelType()
    {
        (string Xml, string Type)[] nodes =
        [
            ("<m:acc><m:e/></m:acc>", "MathAccent"),
            ("<m:bar><m:e/></m:bar>", "MathBar"),
            ("<m:borderBox><m:e/></m:borderBox>", "MathBorderBox"),
            ("<m:box><m:e/></m:box>", "MathBox"),
            ("<m:d><m:e/></m:d>", "MathDelimiter"),
            ("<m:eqArr><m:e/></m:eqArr>", "MathEquationArray"),
            ("<m:f><m:num/><m:den/></m:f>", "MathFraction"),
            ("<m:func><m:fName/><m:e/></m:func>", "MathFunction"),
            ("<m:groupChr><m:e/></m:groupChr>", "MathGroupCharacter"),
            ("<m:limLow><m:e/><m:lim/></m:limLow>", "MathLowerLimit"),
            ("<m:limUpp><m:e/><m:lim/></m:limUpp>", "MathUpperLimit"),
            ("<m:m><m:mr><m:e/></m:mr></m:m>", "MathMatrix"),
            ("<m:nary><m:sub/><m:sup/><m:e/></m:nary>", "MathNary"),
            ("<m:phant><m:e/></m:phant>", "MathPhantom"),
            ("<m:r/>", "MathRun"),
            ("<m:rad><m:deg/><m:e/></m:rad>", "MathRadical"),
            ("<m:sPre><m:sub/><m:sup/><m:e/></m:sPre>", "MathPreSubSuperscript"),
            ("<m:sSub><m:e/><m:sub/></m:sSub>", "MathSubscript"),
            ("<m:sSubSup><m:e/><m:sub/><m:sup/></m:sSubSup>", "MathSubSuperscript"),
            ("<m:sSup><m:e/><m:sup/></m:sSup>", "MathSuperscript"),
        ];

        MathItem item = ReadMath("<m:oMath>" + string.Concat(nodes.Select(static node => node.Xml)) + "</m:oMath>");

        Assert.AreEqual(string.Join("|", nodes.Select(static node => node.Type)), Names(((MathZone)item.Content).Nodes));
    }

    // ---- arguments --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("e")]
    [DataRow("num")]
    [DataRow("den")]
    [DataRow("fName")]
    [DataRow("lim")]
    [DataRow("sub")]
    [DataRow("sup")]
    [DataRow("deg")]
    public void Argument_ReadsSizeNodesAndControlProperties(string name)
    {
        MathArgument argument = ReadArgument(
            "<m:" + name + "><m:argPr><m:argSz m:val=\"-1\"/></m:argPr><m:r><m:t>1</m:t></m:r><m:f><m:num/><m:den/></m:f>"
            + "<m:ctrlPr><a:rPr lang=\"en-US\" i=\"1\"><a:latin typeface=\"Cambria Math\"/></a:rPr></m:ctrlPr></m:" + name + ">",
            out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.AreEqual(-1, argument.ArgumentSize);
        Assert.AreEqual("MathRun|MathFraction", Names(argument.Nodes));
        RunProperties control = argument.ControlProperties;
        Assert.AreEqual("en-US", control.Language);
        Assert.IsTrue(control.Italic);
        Assert.AreEqual("Cambria Math", control.Latin?.Typeface);
    }

    [TestMethod]
    public void Argument_Empty_DeclaresNothing()
    {
        MathArgument argument = ReadArgument("<m:e/>", out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.IsNull(argument.ArgumentSize);
        Assert.AreEqual(0, argument.EffectiveArgumentSize);
        Assert.IsEmpty(argument.Nodes);
        Assert.IsNull(argument.ControlPropertiesOrNull);
    }

    [TestMethod]
    [DataRow("-2", -2)]
    [DataRow("2", 2)]
    [DataRow("0", 0)]
    [DataRow(" 1 ", 1)]
    [DataRow("+1", 1)]
    public void ArgumentSize_ReadsTheRange(string value, int expected)
    {
        MathArgument argument = ReadArgument("<m:e><m:argPr><m:argSz m:val=\"" + value + "\"/></m:argPr></m:e>", out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.AreEqual(expected, argument.ArgumentSize);
    }

    [TestMethod]
    [Requirement("SR-MTH-056")]
    [DataRow("3", 2)]
    [DataRow("-7", -2)]
    [DataRow("99999999999999999999", 2)]
    public void ArgumentSize_OutsideTheRange_IsClampedWithPS1907(string value, int expected)
    {
        MathArgument argument = ReadArgument("<m:e><m:argPr><m:argSz m:val=\"" + value + "\"/></m:argPr></m:e>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(expected, argument.ArgumentSize);
    }

    [TestMethod]
    [DataRow("<m:argSz/>", DisplayName = "no m:val")]
    [DataRow("<m:argSz m:val=\"\"/>", DisplayName = "empty")]
    [DataRow("<m:argSz m:val=\"big\"/>", DisplayName = "not a number")]
    [DataRow("<m:argSz m:val=\"1.5\"/>", DisplayName = "fraction")]
    public void ArgumentSize_WithoutAValidValue_IsUndeclaredWithPS1907(string size)
    {
        MathArgument argument = ReadArgument("<m:e><m:argPr>" + size + "</m:argPr></m:e>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.IsNull(argument.ArgumentSize);
    }

    [TestMethod]
    public void Argument_DuplicatePropertyElements_FirstWins_WithPS1907()
    {
        MathArgument argument = ReadArgument(
            "<m:e><m:argPr><m:argSz m:val=\"1\"/><m:argSz m:val=\"2\"/></m:argPr><m:argPr><m:argSz m:val=\"-1\"/></m:argPr>"
            + "<m:ctrlPr><a:rPr b=\"1\"/><a:rPr i=\"1\"/></m:ctrlPr><m:ctrlPr><a:rPr sz=\"1200\"/></m:ctrlPr></m:e>",
            out RecordingDiagnosticsSink sink);

        // argSz, argPr, a:rPr and ctrlPr: one report for each element name.
        sink.AssertCount("PS1907", 4);
        Assert.AreEqual(1, argument.ArgumentSize);
        Assert.IsTrue(argument.ControlProperties.Bold);
        Assert.IsNull(argument.ControlProperties.Italic);
        Assert.IsNull(argument.ControlProperties.Size);
    }

    [TestMethod]
    public void Argument_UnknownChild_IsAPreservedNode()
    {
        MathArgument argument = ReadArgument("<m:e><a:mark/><m:r/></m:e>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1901");
        Assert.AreEqual("mark|MathRun", Names(argument.Nodes));
    }

    [TestMethod]
    [Requirement("FR-MTH-008")]
    public void Argument_BeyondTheNestingLimit_IsNotRead_AndTheLimitIsFlagged()
    {
        MathArgument? argument = null;
        bool exceeded = false;
        int depth = 0;
        OnElement(
            "<m:e><m:f/><m:f/></m:e>",
            state =>
            {
                while (state.TryEnterStructure())
                {
                    depth++;
                }

                argument = new MathStructuresHarness().Argument;
                MathReader.ReadArgument(state, argument);
                exceeded = state.Exceeded;
                Assert.AreEqual(XmlNodeType.EndElement, state.Reader.NodeType);
            },
            out RecordingDiagnosticsSink sink);

        Assert.AreEqual(64, depth);
        Assert.IsTrue(exceeded);
        Assert.IsEmpty(argument!.Nodes);
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-MTH-008")]
    public void Argument_OneLevelBelowTheNestingLimit_IsRead()
    {
        MathArgument? argument = null;
        OnElement(
            "<m:e><m:f><m:num/><m:den/></m:f></m:e>",
            state =>
            {
                for (int i = 0; i < 63; i++)
                {
                    Assert.IsTrue(state.TryEnterStructure());
                }

                argument = new MathStructuresHarness().Argument;
                MathReader.ReadArgument(state, argument);
                Assert.IsFalse(state.Exceeded);
            },
            out _);

        Assert.HasCount(1, argument!.Nodes);
    }

    // ---- ST_OnOff ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("on", true)]
    [DataRow("off", false)]
    [DataRow("true", true)]
    [DataRow("false", false)]
    [DataRow("1", true)]
    [DataRow("0", false)]
    [DataRow(" off ", false)]
    public void OnOff_ReadsTheSixValues(string value, bool expected)
    {
        bool read = false;
        OnElement("<m:degHide m:val=\"" + value + "\"/>", state => read = OnOffValue.Read(state), out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.AreEqual(expected, read);
        Assert.IsTrue(OnOffValue.TryParse(value, out bool parsed));
        Assert.AreEqual(expected, parsed);
    }

    [TestMethod]
    public void OnOff_WithoutValue_IsOn()
    {
        bool read = false;
        OnElement("<m:degHide/>", state => read = OnOffValue.Read(state), out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.IsTrue(read);
    }

    [TestMethod]
    [DataRow("yes")]
    [DataRow("On")]
    [DataRow("TRUE")]
    [DataRow("")]
    [DataRow("2")]
    public void OnOff_InvalidValue_IsOnWithPS1907(string value)
    {
        bool read = false;
        OnElement("<m:grow m:val=\"" + value + "\"/>", state => read = OnOffValue.Read(state), out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.IsTrue(read);
        Assert.IsFalse(OnOffValue.TryParse(value, out bool parsed));
        Assert.IsTrue(parsed);
    }

    [TestMethod]
    public void OnOff_StrictPackage_ReadsOnAndOffWithoutAReport()
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope, mceOptions: MathReader.WithMathNamespaces(PptxUnderstoodNamespaces.MceOptions), conformance: ConformanceClass.Strict);
        string xml = "<m:noBreak xmlns:m=\"" + MStrict + "\" m:val=\"off\"/>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartPath, ownsStream: true);
        _ = reader.Read();

        Assert.IsFalse(OnOffValue.Read(new MathReadState(context, reader, NewHost())));
        sink.AssertNone();
    }

    [TestMethod]
    public void OnOff_WritersWriteOneOrZero()
    {
        Assert.AreEqual("1", OnOffValue.ToToken(true));
        Assert.AreEqual("0", OnOffValue.ToToken(false));
    }

    /// <summary>A structure whose argument the tests read into, as the structure readers of T19.02.02 and T19.02.03 will.</summary>
    private sealed class MathStructuresHarness
    {
        public MathStructuresHarness()
        {
            Structure = new MathBar();
            Argument = Structure.Base;
        }

        public MathBar Structure { get; }

        public MathArgument Argument { get; }
    }
}
