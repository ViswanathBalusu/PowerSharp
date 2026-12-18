// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Formats.Pptx.Omml.OmmlReadHarness;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// Tests of the preservation, the clamping and the Strict namespace of the Office Math reader (<see cref="MathPreservation"/>, T19.02.05). The documents are written by hand
/// from the content models of ECMA-376-1 section 22.1.2 and the ranges of <c>ST_Integer2</c> (<c>m:argSz</c>, -2 to 2) and <c>ST_Integer255</c> (<c>m:alnAt</c>, 1 to 255); the
/// expected anchors count the known children of a node as the anchors of spec 01 section 6.4 do, and the expected output of the round trip is the literal XML.
/// Unknown content uses the namespace <c>x</c> (which markup compatibility reports as PS0653 because it is neither understood nor ignorable) and the unknown element names of
/// the math namespace.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-011")]
[Requirement("SR-MTH-056")]
[Requirement("SR-MTH-057")]
[Requirement("FR-MTH-012")]
public sealed class MathPreservationTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string StrictDeclarations = " xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + MStrict + "\" xmlns:a=\"" + A + "\" xmlns:x=\"" + X + "\"";

    // Checks the payloads of a node, in the order of its list, as "Kind prefix:name at anchor".
    private static void AssertKept(ModelNode node, params ReadOnlySpan<string> expected)
    {
        string[] actual = node.Preserved.Select(static payload => payload.Kind + " " + payload.Prefix + ":" + payload.LocalName + " at " + payload.Anchor).ToArray();
        Assert.AreEqual(string.Join("\n", expected.ToArray()), string.Join("\n", actual));
    }

    // ---- unknown elements --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RunChildren_AreKeptAmongTheKnownChildren()
    {
        MathRun run = ReadNode<MathRun>(
            "<m:r><m:first/><m:rPr><m:sty m:val=\"b\"/></m:rPr><m:second/><a:rPr b=\"1\"/><x:third a=\"1\"/><m:t>a</m:t><m:fourth/></m:r>",
            out RecordingDiagnosticsSink sink);

        AssertKept(run, "Element m:first at BeforeChild(0)",
                "Element m:second at BeforeChild(1)",
                "Element x:third at BeforeChild(2)",
                "Element m:fourth at AfterChild(2)");
        sink.AssertCodesInAnyOrder("PS0653", "PS1901", "PS1901", "PS1901", "PS1901");
        Assert.AreEqual("a", run.Text);
        Assert.AreEqual(MathStyle.Bold, run.Properties.Style);
        Assert.IsTrue(run.DrawingProperties!.Bold);
        StringAssert.Contains(run.Preserved[2].Text, "a=\"1\"");
    }

    [TestMethod]
    public void RunChildren_KeepWordContentAndUnknownContentInDocumentOrder()
    {
        MathRun run = ReadNode<MathRun>("<m:r><w:rPr/><m:before/><w:tab/><m:t>a</m:t><w:br/><m:after/></m:r>", out _);

        AssertKept(run, "Element w:rPr at BeforeChild(1)",
                "Element m:before at BeforeChild(2)",
                "Element w:tab at BeforeChild(2)",
                "Element w:br at AfterChild(2)",
                "Element m:after at AfterChild(2)");
    }

    [TestMethod]
    public void RunPropertyChildren_AreKeptBeforeTheNextProperty()
    {
        MathRun run = ReadNode<MathRun>(
            "<m:r><m:rPr><m:first/><m:sty m:val=\"b\"/><m:second/><m:aln/><x:third/></m:rPr><m:t>a</m:t></m:r>",
            out RecordingDiagnosticsSink sink);

        AssertKept(run.Properties, "Element m:first at BeforeChild(0)", "Element m:second at BeforeChild(1)", "Element x:third at BeforeChild(2)");
        Assert.IsEmpty(run.Preserved);
        Assert.AreEqual(MathStyle.Bold, run.Properties.Style);
        Assert.IsTrue(run.Properties.AlignmentPoint);
        sink.AssertCodesInAnyOrder("PS0653", "PS1901", "PS1901", "PS1901");
    }

    [TestMethod]
    public void StructurePropertyChildren_AreKeptAtPartLevelInDocumentOrder()
    {
        MathAccent accent = ReadNode<MathAccent>(
            "<m:acc><m:accPr><m:first/><m:chr m:val=\"x\"/><x:second/><m:ctrlPr><a:rPr i=\"1\"/></m:ctrlPr></m:accPr>" + Arg("e", "a") + "</m:acc>",
            out RecordingDiagnosticsSink sink);

        AssertKept(accent, "Element m:first at PartLevel", "Element x:second at PartLevel");
        Assert.AreEqual("x", accent.Character);
        Assert.IsTrue(accent.ControlProperties!.Italic);
        sink.AssertCodesInAnyOrder("PS0653", "PS1901", "PS1901");
    }

    [TestMethod]
    public void ControlPropertyChildren_AreKeptAtPartLevelNextToTheWordContent()
    {
        MathFraction fraction = ReadNode<MathFraction>(
            "<m:f><m:fPr><m:ctrlPr><w:rPr/><m:first/><w:moveFrom/><a:rPr i=\"1\"/></m:ctrlPr></m:fPr>" + Arg("num", "1") + Arg("den", "2") + "</m:f>",
            out _);

        AssertKept(fraction.ControlProperties!, "Element w:rPr at PartLevel", "Element m:first at PartLevel", "Element w:moveFrom at PartLevel");
        Assert.IsTrue(fraction.ControlProperties!.Italic);
    }

    [TestMethod]
    public void ArgumentAndParagraphPropertyChildren_AreKeptAtPartLevel()
    {
        InlineItem item = Read(
            "<m:oMathPara><m:oMathParaPr><m:first/><m:jc m:val=\"left\"/></m:oMathParaPr><m:oMath><m:sSup><m:e><m:argPr><m:second/><m:argSz m:val=\"1\"/></m:argPr><m:r><m:t>a</m:t></m:r></m:e>"
            + Arg("sup", "2") + "</m:sSup></m:oMath></m:oMathPara>",
            out RecordingDiagnosticsSink sink);

        var paragraph = (MathParagraph)((MathItem)item).Content;
        AssertKept(paragraph, "Element m:first at PartLevel");
        Assert.AreEqual(MathJustification.Left, paragraph.Justification);
        var script = (MathSuperscript)paragraph.Zones[0].Nodes[0];
        AssertKept(script.Base, "Element m:second at PartLevel");
        Assert.AreEqual(1, script.Base.ArgumentSize);
        Assert.AreEqual("a", TextOf(script.Base));
        sink.AssertCodesInAnyOrder("PS1901", "PS1901");
    }

    [TestMethod]
    public void StructureChildren_StayBeforeTheNextArgument()
    {
        MathFraction fraction = ReadNode<MathFraction>("<m:f><m:first/>" + Arg("num", "1") + "<m:second/><m:third/>" + Arg("den", "2") + "<m:fourth/></m:f>", out _);

        AssertKept(fraction, "Element m:first at BeforeChild(0)",
                "Element m:second at BeforeChild(1)",
                "Element m:third at BeforeChild(1)",
                "Element m:fourth at BeforeChild(2)");
    }

    [TestMethod]
    public void MatrixContent_IsAnchoredToTheCellsOfTheFinalGrid()
    {
        // Two rows of two cells; the first row is padded after the unknown element, so the grid is known only at the end.
        MathMatrix matrix = ReadNode<MathMatrix>(
            "<m:m><m:mPr><m:mcs><m:mc><m:inMc/><m:mcPr><m:count m:val=\"2\"/><m:inMcPr/></m:mcPr></m:mc><m:inMcs/></m:mcs></m:mPr><m:first/>"
            + "<m:mr>" + Arg("e", "a") + "<m:inRow/>" + Arg("e", "b") + "</m:mr><m:between/>"
            + "<m:mr><m:atStart/>" + Arg("e", "c") + Arg("e", "d") + "</m:mr><m:last/></m:m>",
            out RecordingDiagnosticsSink sink);

        Assert.AreEqual(2, matrix.RowCount);
        Assert.AreEqual(2, matrix.ColumnCount);
        AssertKept(matrix, // The column properties are read first and keep their order; the rest is placed once the grid is final.
                "Element m:inMc at PartLevel",
                "Element m:inMcPr at PartLevel",
                "Element m:inMcs at PartLevel",
                "Element m:first at BeforeChild(0)",
                "Element m:inRow at AfterChild(0)",
                "Element m:between at BeforeChild(2)",
                "Element m:atStart at BeforeChild(2)",
                "Element m:last at BeforeChild(4)");
        sink.AssertCodesInAnyOrder("PS1901", "PS1901", "PS1901", "PS1901", "PS1901", "PS1901", "PS1901", "PS1901");
    }

    [TestMethod]
    public void UnknownElement_ReportsOncePerNameAndKeepsTheWholeElement()
    {
        MathZone zone = ReadZone("<m:r><m:t>a</m:t><m:same/><m:same/></m:r><m:same><m:deep k=\"v\"/></m:same>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1901");
        var kept = (PreservedMathNode)zone.Nodes[1];
        StringAssert.Contains(kept.Payload.Text, "<m:deep");
        StringAssert.Contains(kept.Payload.Text, "k=\"v\"");
        Assert.AreEqual(M, kept.Payload.NamespaceUri);
        Assert.HasCount(2, ((MathRun)zone.Nodes[0]).Preserved);
    }

    // ---- unknown attributes -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RunAttributes_AreKeptAtTheAttributesAnchor()
    {
        MathRun run = ReadNode<MathRun>("<m:r first=\"1\" x:second=\"2\" m:third=\"3\" xml:space=\"preserve\"><m:t>a</m:t></m:r>", out RecordingDiagnosticsSink sink);

        AssertKept(run, "Attribute :first at Attributes",
                "Attribute x:second at Attributes",
                "Attribute m:third at Attributes",
                "Attribute xml:space at Attributes");
        Assert.AreEqual("1|2|3|preserve", string.Join("|", run.Preserved.Select(static payload => payload.Text)));
        Assert.AreEqual(X, run.Preserved[1].NamespaceUri);
        Assert.AreEqual(4, sink.Codes.Count(static code => code == "PS1901"));
    }

    [TestMethod]
    public void ContainerStructureArgumentAndPropertyAttributes_AreKeptOnTheirNodes()
    {
        InlineItem item = Read(
            "<m:oMathPara p=\"1\"><m:oMath z=\"2\"><m:f f=\"3\"><m:num n=\"4\"><m:r><m:rPr r=\"5\"/><m:t>a</m:t></m:r></m:num>" + Arg("den", "b") + "</m:f></m:oMath></m:oMathPara>",
            out RecordingDiagnosticsSink sink);

        var paragraph = (MathParagraph)((MathItem)item).Content;
        MathZone zone = paragraph.Zones[0];
        var fraction = (MathFraction)zone.Nodes[0];
        var run = (MathRun)fraction.Numerator.Nodes[0];
        AssertKept(paragraph, "Attribute :p at Attributes");
        AssertKept(zone, "Attribute :z at Attributes");
        AssertKept(fraction, "Attribute :f at Attributes");
        AssertKept(fraction.Numerator, "Attribute :n at Attributes");
        AssertKept(run.Properties, "Attribute :r at Attributes");
        Assert.IsEmpty(run.Preserved);
        sink.AssertCodesInAnyOrder("PS1901", "PS1901", "PS1901", "PS1901", "PS1901");
    }

    [TestMethod]
    public void AttributesOfPropertyElements_AreReportedAndNotMistakenForTheValue()
    {
        MathAccent accent = ReadNode<MathAccent>("<m:acc><m:accPr extra=\"1\"><m:chr m:val=\"x\" other=\"2\"/></m:accPr>" + Arg("e", "a") + "</m:acc>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual("x", accent.Character);
        Assert.IsEmpty(accent.Preserved);
        sink.AssertCodes("PS1901", "PS1901");
    }

    [TestMethod]
    public void KnownAttributesAndNamespaceDeclarations_AreNotReported()
    {
        MathZone zone = ReadZone("<m:r xmlns:q=\"urn:test:q\"><m:rPr><m:brk m:alnAt=\"2\"/><m:sty m:val=\"b\"/></m:rPr><m:t xml:space=\"preserve\"> a </m:t></m:r>", out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        var run = (MathRun)zone.Nodes[0];
        Assert.IsEmpty(run.Preserved);
        Assert.IsEmpty(run.Properties.Preserved);
        Assert.AreEqual(" a ", run.Text);
    }

    // ---- clamping ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("7", 2)]
    [DataRow("3", 2)]
    [DataRow("-3", -2)]
    [DataRow("-100", -2)]
    public void ArgumentSize_OutsideTheRange_IsClampedWithPS1907AndKeepsTheToken(string token, int expected)
    {
        MathFraction fraction = ReadNode<MathFraction>(
            "<m:f><m:num><m:argPr><m:argSz m:val=\"" + token + "\"/></m:argPr><m:r><m:t>1</m:t></m:r></m:num>" + Arg("den", "2") + "</m:f>",
            out RecordingDiagnosticsSink sink);

        Assert.AreEqual(expected, fraction.Numerator.ArgumentSize);
        Assert.AreEqual(token, fraction.Numerator.ArgumentSizeToken);
        sink.AssertCodes("PS1907");
        sink.AssertSeverity("PS1907", DiagnosticSeverity.Warning);
    }

    [TestMethod]
    [DataRow("-2", -2)]
    [DataRow("0", 0)]
    [DataRow("2", 2)]
    public void ArgumentSize_InsideTheRange_HasNoToken(string token, int expected)
    {
        MathFraction fraction = ReadNode<MathFraction>("<m:f><m:num><m:argPr><m:argSz m:val=\"" + token + "\"/></m:argPr></m:num>" + Arg("den", "2") + "</m:f>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(expected, fraction.Numerator.ArgumentSize);
        Assert.IsNull(fraction.Numerator.ArgumentSizeToken);
        sink.AssertNone();
    }

    [TestMethod]
    public void ArgumentSizeToken_StaysWhileUneditedAndFollowsTheClone()
    {
        MathFraction fraction = ReadNode<MathFraction>("<m:f><m:num><m:argPr><m:argSz m:val=\"9\"/></m:argPr></m:num>" + Arg("den", "2") + "</m:f>", out _);
        MathArgument numerator = fraction.Numerator;

        // Assigning the clamped value is not an edit.
        numerator.ArgumentSize = 2;
        Assert.AreEqual("9", numerator.ArgumentSizeToken);
        MathFraction copy = fraction.Clone();
        Assert.AreEqual("9", copy.Numerator.ArgumentSizeToken);
        Assert.AreEqual(2, copy.Numerator.ArgumentSize);

        // Another value is: the token no longer stands for the size.
        numerator.ArgumentSize = 1;
        Assert.AreEqual(1, numerator.ArgumentSize);
        Assert.IsNull(numerator.ArgumentSizeToken);
        Assert.AreEqual("9", copy.Numerator.ArgumentSizeToken);
    }

    [TestMethod]
    [DataRow("300", 255)]
    [DataRow("256", 255)]
    [DataRow("0", 1)]
    [DataRow("-4", 1)]
    public void AlignAt_OutsideTheRange_IsClampedWithPS1907AndKeepsTheToken(string token, int expected)
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:brk m:alnAt=\"" + token + "\"/></m:rPr><m:t>a</m:t></m:r>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(expected, run.Properties.Break!.AlignAt);
        Assert.AreEqual(token, run.Properties.Break.OriginalAlignAtToken);
        sink.AssertCodes("PS1907");
        sink.AssertSeverity("PS1907", DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void AlignAt_OfABox_IsClampedLikeThatOfARun()
    {
        MathBox box = ReadNode<MathBox>("<m:box><m:boxPr><m:brk m:alnAt=\"1000\"/></m:boxPr>" + Arg("e", "a") + "</m:box>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(255, box.Break!.AlignAt);
        Assert.AreEqual("1000", box.Break.OriginalAlignAtToken);
        sink.AssertCodes("PS1907");
    }

    [TestMethod]
    [DataRow("1", 1)]
    [DataRow("255", 255)]
    [DataRow("17", 17)]
    public void AlignAt_InsideTheRange_HasNoToken(string token, int expected)
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:brk m:alnAt=\"" + token + "\"/></m:rPr><m:t>a</m:t></m:r>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(expected, run.Properties.Break!.AlignAt);
        Assert.IsNull(run.Properties.Break.OriginalAlignAtToken);
        sink.AssertNone();
    }

    [TestMethod]
    public void AlignAt_ClampedBreak_EqualsOneBuiltWithTheClampedNumber_AndTheCloneKeepsTheToken()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:brk m:alnAt=\"300\"/></m:rPr><m:t>a</m:t></m:r>", out _);
        MathBreak read = run.Properties.Break!;

        Assert.AreEqual(new MathBreak(255), read);
        Assert.AreEqual(new MathBreak(255).GetHashCode(), read.GetHashCode());
        Assert.AreNotEqual(new MathBreak(254), read);
        var copy = (MathRun)run.Clone();
        Assert.AreEqual("300", copy.Properties.Break!.OriginalAlignAtToken);

        // A break that replaces it with another number has no token.
        run.Properties.Break = new MathBreak(7);
        Assert.IsNull(run.Properties.Break.OriginalAlignAtToken);
    }

    [TestMethod]
    public void MalformedValues_DeclareNothingAndKeepNoToken()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:brk m:alnAt=\"many\"/></m:rPr><m:t>a</m:t></m:r>", out RecordingDiagnosticsSink sink);
        Assert.IsNull(run.Properties.Break!.AlignAt);
        Assert.IsNull(run.Properties.Break.OriginalAlignAtToken);
        sink.AssertCodes("PS1907");

        MathFraction fraction = ReadNode<MathFraction>("<m:f><m:num><m:argPr><m:argSz m:val=\"big\"/></m:argPr></m:num>" + Arg("den", "2") + "</m:f>", out sink);
        Assert.IsNull(fraction.Numerator.ArgumentSize);
        Assert.IsNull(fraction.Numerator.ArgumentSizeToken);
        sink.AssertCodes("PS1907");
    }

    // ---- Strict -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void StrictMath_KeepsUnknownContentAndClampsWithTheToken()
    {
        InlineItem item = Read(
            "<m:oMathPara s=\"1\"><m:oMath><m:f><m:fPr><m:unknownProperty/></m:fPr><m:num><m:argPr><m:argSz m:val=\"5\"/></m:argPr><m:r><m:rPr><m:brk m:alnAt=\"400\"/><m:other/></m:rPr><m:unknownChild/><m:t>1</m:t></m:r></m:num>"
            + Arg("den", "2") + "<m:unknownStructure/></m:f></m:oMath></m:oMathPara>",
            out RecordingDiagnosticsSink sink,
            StrictDeclarations);

        var paragraph = (MathParagraph)((MathItem)item).Content;
        var fraction = (MathFraction)paragraph.Zones[0].Nodes[0];
        var run = (MathRun)fraction.Numerator.Nodes[0];
        Assert.AreEqual(2, fraction.Numerator.ArgumentSize);
        Assert.AreEqual("5", fraction.Numerator.ArgumentSizeToken);
        Assert.AreEqual(255, run.Properties.Break!.AlignAt);
        Assert.AreEqual("400", run.Properties.Break.OriginalAlignAtToken);
        AssertKept(paragraph, "Attribute :s at Attributes");
        AssertKept(fraction, "Element m:unknownProperty at PartLevel", "Element m:unknownStructure at BeforeChild(2)");
        AssertKept(run, "Element m:unknownChild at BeforeChild(1)");
        AssertKept(run.Properties, "Element m:other at BeforeChild(1)");
        StringAssert.Contains(run.Preserved[0].Text, "unknownChild");
        sink.AssertCodesInAnyOrder("PS1901", "PS1901", "PS1901", "PS1901", "PS1901", "PS1907", "PS1907");
    }

    // ---- round trip through the emitter -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void KeptContent_IsWrittenBackByTheEmitterAtItsPositions()
    {
        MathRun run = ReadNode<MathRun>(
            "<m:r first=\"1\" x:second=\"2\"><m:before a=\"b\"/><m:rPr><m:atProperties/><m:sty m:val=\"b\"/></m:rPr><x:between><x:child/></x:between><a:rPr b=\"1\"/><m:t>a</m:t><m:after/></m:r>",
            out _);

        var emitter = new PreservedXmlEmitter(new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink())));
        var stream = new MemoryStream();
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink())))
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            _ = emitter.Plan(run);
            _ = emitter.Plan(run.Properties);
            var order = new NamespaceOrder("p", P);
            _ = order.Use("m", M);
            emitter.StartRoot(writer, "sld", order);
            XmlWriter xml = writer.Writer;
            xml.WriteStartElement("m", "r", M);
            _ = emitter.WriteAttributes(xml, run);
            _ = emitter.WriteGap(xml, run, 0);
            xml.WriteStartElement("m", "rPr", M);
            _ = emitter.WriteGap(xml, run.Properties, 0);
            xml.WriteStartElement("m", "sty", M);
            xml.WriteAttributeString("m", "val", M, "b");
            xml.WriteEndElement();
            _ = emitter.WriteGap(xml, run.Properties, 1);
            xml.WriteEndElement();
            _ = emitter.WriteGap(xml, run, 1);
            xml.WriteStartElement("a", "rPr", A);
            xml.WriteAttributeString("b", "1");
            xml.WriteEndElement();
            _ = emitter.WriteGap(xml, run, 2);
            xml.WriteElementString("m", "t", M, "a");
            _ = emitter.WriteGap(xml, run, 3);
            xml.WriteEndElement();
            writer.EndElement();
            writer.Complete();
        }

        string output = new UTF8Encoding(false).GetString(stream.ToArray()).TrimStart('\uFEFF');
        XElement written = XDocument.Parse(output).Root!.Elements().Single();
        XNamespace m = M;
        XNamespace x = X;
        XNamespace a = A;
        Assert.AreEqual(m + "r", written.Name);
        Assert.AreEqual("1", (string?)written.Attribute("first"));
        Assert.AreEqual("2", (string?)written.Attribute(x + "second"));
        CollectionAssert.AreEqual(
            new[] { m + "before", m + "rPr", x + "between", a + "rPr", m + "t", m + "after" },
            written.Elements().Select(static element => element.Name).ToArray());
        Assert.AreEqual("b", (string?)written.Element(m + "before")!.Attribute("a"));
        CollectionAssert.AreEqual(new[] { m + "atProperties", m + "sty" }, written.Element(m + "rPr")!.Elements().Select(static element => element.Name).ToArray());
        Assert.AreEqual(x + "child", written.Element(x + "between")!.Elements().Single().Name);
    }
}
