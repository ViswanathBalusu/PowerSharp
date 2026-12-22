// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the reader and writer of text bodies, paragraphs and inline items (<see cref="TextBodyReader"/>, <see cref="TextBodyWriter"/>, T11.02.07, SR-TXT-120 to SR-TXT-131).
/// The documents and the expected texts are written by hand from <c>CT_TextBody</c>, <c>CT_TextParagraph</c>, <c>CT_RegularTextRun</c>, <c>CT_TextLineBreak</c> and
/// <c>CT_TextField</c> of ECMA-376 Part 1 section 21.1.2 and from spec 11 section 5.4; the framework writer gives the short form <c>&lt;a:x /&gt;</c> for an empty element.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-120")]
[Requirement("SR-TXT-121")]
[Requirement("SR-TXT-122")]
[Requirement("SR-TXT-123")]
[Requirement("SR-TXT-124")]
[Requirement("SR-TXT-125")]
[Requirement("SR-TXT-126")]
[Requirement("SR-TXT-127")]
[Requirement("SR-TXT-128")]
[Requirement("SR-TXT-129")]
[Requirement("SR-TXT-130")]
[Requirement("SR-TXT-131")]
public sealed class TextBodyMappingTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    private const string Math = "<a14:m xmlns:a14=\"" + A14 + "\"><m:oMathPara xmlns:m=\"" + M + "\"><m:oMath><m:r><m:t>x=1</m:t></m:r></m:oMath></m:oMathPara></a14:m>";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static RelationshipHyperlinkHost NewHost()
    {
        return new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(TextReadHarness.PartName)));
    }

    // Reads a body element (a:txBody, or p:txBody with its declaration) inside the part of the harness.
    private static TextBody Read(string body, out TextBodyReadResult details, out RecordingDiagnosticsSink sink, ResourceLimits? limits = null, bool withRecorder = true)
    {
        using TextReadHarness harness = new(body, limits: limits);
        TextBody result = TextBodyReader.Read(harness.Context, harness.Reader, NewHost(), out details, withRecorder ? harness.Recorder : null);
        harness.Finish();
        sink = harness.Sink;
        return result;
    }

    private static TextBody Read(string body)
    {
        TextBody result = Read(body, out _, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return result;
    }

    // Writes the body as p:txBody inside a part root that declares a and p, and returns the content of the root without namespace declarations.
    private static string Write(TextBody body, TextBodyReadResult? details = null, bool withEmitter = true, string elementPrefix = "p")
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, TextPropertiesWriteHarness.PartName);
        using (var writer = new PptxXmlWriter(stream, scope, TextPropertiesWriteHarness.PartName))
        {
            TextBodyWriter.Plan(emitter, body);
            var namespaces = new NamespaceOrder("a", TextPropertiesWriteHarness.A);
            _ = namespaces.Use("p", P);
            TextBodyWriter.RegisterNamespaces(namespaces, body);
            emitter.StartRoot(writer, "txBody", namespaces);
            TextBodyWriter.Write(writer, scope, TextPropertiesWriteHarness.PartName, elementPrefix, body, NewHost(), withEmitter ? emitter : null, details);
            writer.EndElement();
            writer.Complete();
        }

        sink.AssertNone();
        string part = Encoding.UTF8.GetString(stream.ToArray());
        int start = part.IndexOf('>', part.IndexOf("<a:txBody", StringComparison.Ordinal)) + 1;
        int end = part.LastIndexOf("</a:txBody>", StringComparison.Ordinal);
        return TextPropertiesWriteHarness.WithoutDeclarations(part[start..end]);
    }

    private static string RoundTrip(string body)
    {
        TextBody read = Read(body, out TextBodyReadResult details, out _);
        return Write(read, details);
    }

    private static string Describe(InlineItem item)
    {
        return item switch
        {
            Run run => "r:" + run.Text,
            LineBreak => "br",
            TextField field => "fld:" + field.CachedText,
            MathItem => "m",
            PreservedInline preserved => "x:" + preserved.Payload.LocalName,
            _ => "?",
        };
    }

    private static string Items(Paragraph paragraph)
    {
        return string.Join('|', paragraph.Items.Select(Describe));
    }

    // ---- body -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PresentationMlBody_MapsParagraphsInOrder()
    {
        TextBody body = Read("<p:txBody xmlns:p=\"" + P + "\"><a:bodyPr wrap=\"none\"/><a:lstStyle/><a:p><a:r><a:t>one</a:t></a:r></a:p><a:p><a:r><a:t>two</a:t></a:r></a:p></p:txBody>");

        Assert.AreEqual(2, body.Paragraphs.Count);
        Assert.AreEqual("r:one", Items(body.Paragraphs[0]));
        Assert.AreEqual("r:two", Items(body.Paragraphs[1]));
        Assert.AreEqual(TextWrapping.None, body.Properties.Wrap);
        Assert.IsFalse(body.IsLayoutDirty);
        Assert.IsNull(body.Owner);
    }

    [TestMethod]
    public void EmptyListStyle_IsAlwaysWritten()
    {
        string withList = RoundTrip("<a:txBody><a:bodyPr/><a:lstStyle/><a:p/></a:txBody>");
        string withoutList = RoundTrip("<a:txBody><a:bodyPr/><a:p/></a:txBody>");

        Assert.AreEqual("<p:txBody><a:bodyPr /><a:lstStyle /><a:p /></p:txBody>", withList);
        Assert.AreEqual(withList, withoutList);
    }

    [TestMethod]
    public void ListStyleContent_WithoutMapper_IsWrittenBack()
    {
        const string ListStyle = "<a:lstStyle><a:lvl1pPr marL=\"0\"><a:defRPr sz=\"2000\"/></a:lvl1pPr></a:lstStyle>";

        string written = RoundTrip("<a:txBody><a:bodyPr/>" + ListStyle + "<a:p/></a:txBody>");

        Assert.AreEqual("<p:txBody><a:bodyPr />" + ListStyle.Replace("/>", " />", StringComparison.Ordinal) + "<a:p /></p:txBody>", written);
    }

    [TestMethod]
    public void MissingBodyPr_IsRepairedWithPs1101()
    {
        TextBody body = Read("<a:txBody><a:p/></a:txBody>", out TextBodyReadResult details, out RecordingDiagnosticsSink sink);

        _ = sink.Only("PS1101");
        Assert.AreEqual("<p:txBody><a:bodyPr /><a:lstStyle /><a:p /></p:txBody>", Write(body, details));
    }

    [TestMethod]
    public void BodyWithoutParagraph_GetsOneEmptyParagraphWithPs1101()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:lstStyle/></a:txBody>", out TextBodyReadResult details, out RecordingDiagnosticsSink sink);

        _ = sink.Only("PS1101");
        Assert.AreEqual(1, body.Paragraphs.Count);
        Assert.AreEqual(0, body.Paragraphs[0].Items.Count);
        Assert.AreEqual("<p:txBody><a:bodyPr /><a:lstStyle /><a:p /></p:txBody>", Write(body, details));
    }

    [TestMethod]
    public void EmptyBodyElement_IsRepairedTwice()
    {
        TextBody body = Read("<a:txBody/>", out _, out RecordingDiagnosticsSink sink);

        sink.AssertCount("PS1101", 2);
        Assert.AreEqual(1, body.Paragraphs.Count);
    }

    [TestMethod]
    public void DrawingMlBody_IsWrittenWithItsName()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p/></a:txBody>");

        Assert.AreEqual("<a:txBody><a:bodyPr /><a:lstStyle /><a:p /></a:txBody>", Write(body, elementPrefix: "a"));
    }

    // ---- paragraphs -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EmptyParagraphPropertiesAndEnd_PresentInSource_AreWrittenBack()
    {
        string written = RoundTrip("<a:txBody><a:bodyPr/><a:p><a:pPr/><a:endParaRPr/></a:p><a:p/></a:txBody>");

        Assert.AreEqual("<p:txBody><a:bodyPr /><a:lstStyle /><a:p><a:pPr /><a:endParaRPr /></a:p><a:p /></p:txBody>", written);
    }

    [TestMethod]
    public void DeclaredParagraphPropertiesAndEnd_AreWritten_UndeclaredAreNot()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p/></a:txBody>");
        Paragraph declared = body.AddParagraph("x");
        declared.Properties.Alignment = TextAlignment.Center;
        declared.EndProperties.Size = Length.FromPoints(12);
        declared.Runs.Single().Properties.Bold = true;

        string written = Write(body);

        Assert.AreEqual(
            "<p:txBody><a:bodyPr /><a:lstStyle /><a:p />"
            + "<a:p><a:pPr algn=\"ctr\" /><a:r><a:rPr b=\"1\" /><a:t>x</a:t></a:r><a:endParaRPr sz=\"1200\" /></a:p></p:txBody>",
            written);
    }

    [TestMethod]
    public void EndParagraphProperties_MapToEndProperties()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:pPr lvl=\"2\"/><a:endParaRPr lang=\"de-DE\" sz=\"1400\"/></a:p></a:txBody>");

        Paragraph paragraph = body.Paragraphs[0];
        Assert.AreEqual(2, paragraph.Level);
        Assert.AreEqual("de-DE", paragraph.EndProperties.Language);
        Assert.AreEqual(Length.FromPoints(14), paragraph.EndProperties.Size);
    }

    [TestMethod]
    public void DuplicateParagraphProperties_SecondIsDroppedWithPs1103()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:pPr algn=\"r\"/><a:pPr algn=\"ctr\"/></a:p></a:txBody>", out _, out RecordingDiagnosticsSink sink);

        _ = sink.Only("PS1103");
        Assert.AreEqual(TextAlignment.Right, body.Paragraphs[0].Properties.Alignment);
    }

    // ---- inline items -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void InlineItems_KeepDocumentOrder_BothWays()
    {
        const string Paragraph = "<a:p><a:r><a:t>a</a:t></a:r><a:br/><a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"slidenum\"><a:t>7</a:t></a:fld>"
            + Math + "<x:inline/><a:r><a:t>b</a:t></a:r></a:p>";

        TextBody body = Read("<a:txBody><a:bodyPr/>" + Paragraph + "</a:txBody>", out TextBodyReadResult details, out RecordingDiagnosticsSink sink);
        string written = Write(body, details);

        // a14 joins the understood set at M2 (chapter 06), so the markup-compatibility reader reports a14:m and the unknown x:inline as kept content.
        sink.AssertCodesInAnyOrder("PS0653", "PS2110", "PS0653");
        Assert.AreEqual("r:a|br|fld:7|m|x:inline|r:b", Items(body.Paragraphs[0]));
        Assert.AreEqual(
            "<p:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:t>a</a:t></a:r><a:br /><a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"slidenum\"><a:t>7</a:t></a:fld>"
            + TextPropertiesWriteHarness.WithoutDeclarations(Math) + "<x:inline /><a:r><a:t>b</a:t></a:r></a:p></p:txBody>",
            written);
    }

    [TestMethod]
    public void RunWithoutText_ReadsAsEmptyWithPs1103()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:r><a:rPr b=\"1\"/></a:r></a:p></a:txBody>", out TextBodyReadResult details, out RecordingDiagnosticsSink sink);

        _ = sink.Only("PS1103");
        Run run = body.Paragraphs[0].Runs.Single();
        Assert.AreEqual(string.Empty, run.Text);
        Assert.AreEqual(true, run.Properties.Bold);
        Assert.AreEqual("<p:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:rPr b=\"1\" /><a:t /></a:r></a:p></p:txBody>", Write(body, details));
    }

    [TestMethod]
    public void LineBreak_KeepsItsRunProperties()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:br><a:rPr sz=\"3200\"/></a:br></a:p></a:txBody>");

        var lineBreak = (LineBreak)body.Paragraphs[0].Items.Single();
        Assert.AreEqual(Length.FromPoints(32), lineBreak.Properties.Size);
    }

    // ---- text -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("  leading")]
    [DataRow("trailing  ")]
    [DataRow("re  peated   spaces")]
    [DataRow("\ttab\tand tab\t")]
    [DataRow("   ")]
    [DataRow("\t")]
    public void WhiteSpace_IsKeptExactly_AndWrittenWithoutXmlSpace(string text)
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></a:txBody>", out TextBodyReadResult details, out RecordingDiagnosticsSink sink);
        string written = Write(body, details);

        sink.AssertNone();
        Assert.AreEqual(text, body.Paragraphs[0].Runs.Single().Text);
        Assert.AreEqual("<p:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></p:txBody>", written);
        Assert.IsFalse(written.Contains("xml:space", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WhiteSpace_IsKept_WhateverXmlSpaceSays()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:r><a:t xml:space=\"default\">  a  </a:t></a:r><a:r><a:t xml:space=\"preserve\"> b </a:t></a:r></a:p></a:txBody>");

        Assert.AreEqual("r:  a  |r: b ", Items(body.Paragraphs[0]));
    }

    [TestMethod]
    public void Text_IsEscaped_ForAmpersandAndAngleBracketsOnly()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:r><a:t>a &amp; b &lt; c &gt; d \"q\" 'e'</a:t></a:r></a:p></a:txBody>");

        Assert.AreEqual("a & b < c > d \"q\" 'e'", body.Paragraphs[0].Runs.Single().Text);
        StringAssert.Contains(Write(body), "<a:t>a &amp; b &lt; c &gt; d \"q\" 'e'</a:t>");
    }

    [TestMethod]
    public void LineBreakCharacters_InText_BecomeLineBreaksWithPs1105()
    {
        TextBody body = Read(
            "<a:txBody><a:bodyPr/><a:p><a:r><a:rPr b=\"1\"/><a:t>one&#13;&#10;two&#10;three&#13;four\u2028five\u2029six</a:t></a:r></a:p></a:txBody>",
            out TextBodyReadResult details,
            out RecordingDiagnosticsSink sink);

        _ = sink.Only("PS1105");
        Paragraph paragraph = body.Paragraphs[0];
        Assert.AreEqual("r:one|br|r:two|br|r:three|br|r:four|br|r:five|br|r:six", Items(paragraph));
        foreach (InlineItem item in paragraph.Items)
        {
            RunProperties properties = item is Run run ? run.Properties : ((LineBreak)item).Properties;
            Assert.AreEqual(true, properties.Bold);
        }

        StringAssert.Contains(
            Write(body, details),
            "<a:r><a:rPr b=\"1\" /><a:t>one</a:t></a:r><a:br><a:rPr b=\"1\" /></a:br><a:r><a:rPr b=\"1\" /><a:t>two</a:t></a:r>");
    }

    [TestMethod]
    public void CrLfAtTheEnds_AddNoEmptyRunsBehindTheFirst()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:r><a:t>&#13;&#10;mid&#13;&#10;</a:t></a:r></a:p></a:txBody>", out _, out RecordingDiagnosticsSink sink);

        _ = sink.Only("PS1105");
        Assert.AreEqual("r:|br|r:mid|br", Items(body.Paragraphs[0]));
    }

    [TestMethod]
    public void TextLongerThanTheLimit_FailsTheLoad()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxTextLength = 5 };

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read("<a:txBody><a:bodyPr/><a:p><a:r><a:t>abc</a:t></a:r></a:p><a:p><a:r><a:t>def</a:t></a:r></a:p></a:txBody>", out _, out _, limits));
    }

    // ---- fields -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Field_MapsIdTypePropertiesAndCachedText()
    {
        const string Field = "<a:fld id=\"{a1b2c3d4-0000-4000-8000-00000000abcd}\" type=\"datetime1\"><a:rPr lang=\"en-US\"/><a:pPr algn=\"ctr\"/><a:t>12/18/2026</a:t></a:fld>";

        TextBody body = Read("<a:txBody><a:bodyPr/><a:p>" + Field + "</a:p></a:txBody>", out TextBodyReadResult details, out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        var field = (TextField)body.Paragraphs[0].Items.Single();
        Assert.AreEqual(new Guid("a1b2c3d4-0000-4000-8000-00000000abcd"), field.Id);
        Assert.AreEqual(1, field.Type.DateTimeFormatNumber);
        Assert.AreEqual("en-US", field.Properties.Language);
        Assert.AreEqual(TextAlignment.Center, field.ParagraphProperties!.Alignment);
        Assert.AreEqual("12/18/2026", field.CachedText);
        Assert.AreEqual(
            "<p:txBody><a:bodyPr /><a:lstStyle /><a:p><a:fld id=\"{A1B2C3D4-0000-4000-8000-00000000ABCD}\" type=\"datetime1\"><a:rPr lang=\"en-US\" /><a:pPr algn=\"ctr\" />"
            + "<a:t>12/18/2026</a:t></a:fld></a:p></p:txBody>",
            Write(body, details));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" id=\"\"")]
    [DataRow(" id=\"not-a-guid\"")]
    [DataRow(" id=\"11111111-2222-3333-4444-555555555555\"")]
    [DataRow(" id=\"{11111111-2222-3333-4444-55555555555}\"")]
    public void FieldWithMissingOrMalformedId_HasNoIdYetWithPs1107(string id)
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:fld" + id + " type=\"slidenum\"><a:t>3</a:t></a:fld></a:p></a:txBody>", out _, out RecordingDiagnosticsSink sink);

        _ = sink.Only("PS1107");
        var field = (TextField)body.Paragraphs[0].Items.Single();
        Assert.IsFalse(field.HasId);
        Assert.AreEqual(FieldKind.SlideNumber, field.Type.Kind);
        Assert.AreEqual("3", field.CachedText);
    }

    [TestMethod]
    public void FieldWithoutType_HasTheEmptyToken_AndIsWrittenWithoutType()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:fld id=\"{11111111-2222-3333-4444-555555555555}\"/></a:p></a:txBody>", out TextBodyReadResult details, out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        var field = (TextField)body.Paragraphs[0].Items.Single();
        Assert.AreEqual(string.Empty, field.Type.Token);
        Assert.AreEqual(FieldKind.Unknown, field.Type.Kind);
        Assert.AreEqual(
            "<p:txBody><a:bodyPr /><a:lstStyle /><a:p><a:fld id=\"{11111111-2222-3333-4444-555555555555}\" /></a:p></p:txBody>",
            Write(body, details));
    }

    [TestMethod]
    public void FieldWithEmptyTextInSource_KeepsItsText()
    {
        string written = RoundTrip("<a:txBody><a:bodyPr/><a:p><a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"footer\"><a:t></a:t></a:fld></a:p></a:txBody>");

        StringAssert.Contains(written, "<a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"footer\"><a:t /></a:fld>");
    }

    [TestMethod]
    public void FieldTextWithLineBreak_KeepsTheFirstLineAndBreaksAfterTheField()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"footer\"><a:t>a&#10;b</a:t></a:fld></a:p></a:txBody>", out _, out RecordingDiagnosticsSink sink);

        _ = sink.Only("PS1105");
        Assert.AreEqual("fld:a|br|r:b", Items(body.Paragraphs[0]));
    }

    // ---- math -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Math_IsKeptAsMathItem_AndRoundTrips()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:r><a:t>f: </a:t></a:r>" + Math + "</a:p></a:txBody>", out TextBodyReadResult details, out RecordingDiagnosticsSink sink);

        // a14 joins the understood set at M2 (chapter 06); until then the markup-compatibility reader reports a14:m as kept content.
        sink.AssertCodesInAnyOrder("PS0653", "PS2110");
        var math = (MathItem)body.Paragraphs[0].Items[1];
        Assert.IsNotNull(math.Xml);
        Assert.AreEqual(A14, math.Xml.NamespaceUri);
        Assert.AreEqual(0, body.Paragraphs[0].PreservedOrNull?.Count ?? 0);
        string expected = "<p:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:t>f: </a:t></a:r>" + TextPropertiesWriteHarness.WithoutDeclarations(Math) + "</a:p></p:txBody>";
        Assert.AreEqual(expected, Write(body, details));
        Assert.AreEqual(expected, Write(body, details, withEmitter: false));
    }

    [TestMethod]
    public void Math_WithoutRecorder_IsStillMapped()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p>" + Math + "<x:dropped/></a:p></a:txBody>", out _, out _, withRecorder: false);

        Assert.AreEqual("m", Items(body.Paragraphs[0]));
        StringAssert.Contains(((MathItem)body.Paragraphs[0].Items[0]).Xml!.Text, "<m:t>x=1</m:t>");
    }

    // ---- preservation -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void UnknownAttributesAndChildren_AreKeptAtTheirPlaces()
    {
        const string Body = "<a:txBody x:b=\"1\"><a:bodyPr/><x:beforeFirst/><a:p x:p=\"2\"><a:r x:r=\"3\"><a:rPr/><x:inRun/><a:t>a</a:t><x:afterText/></a:r>"
            + "<a:br><x:inBreak/></a:br></a:p><x:between/><a:p/><x:last/></a:txBody>";

        string written = RoundTrip(Body);

        Assert.AreEqual(
            "<p:txBody x:b=\"1\"><a:bodyPr /><a:lstStyle /><x:beforeFirst /><a:p x:p=\"2\"><a:r x:r=\"3\"><a:rPr /><x:inRun /><a:t>a</a:t><x:afterText /></a:r>"
            + "<a:br><x:inBreak /></a:br></a:p><x:between /><a:p /><x:last /></p:txBody>",
            written);
    }


    [TestMethod]
    public void EmptyDefaultRunProperties_OfAParagraphAndAField_AreWrittenBackAlsoFromAClone()
    {
        const string Field = "<a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"slidenum\"><a:pPr><a:defRPr/></a:pPr><a:t>1</a:t></a:fld>";
        const string Body = "<a:txBody><a:bodyPr/><a:p><a:pPr><a:defRPr/></a:pPr>" + Field + "</a:p></a:txBody>";
        const string Paragraph = "<a:p><a:pPr><a:defRPr /></a:pPr><a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"slidenum\"><a:pPr><a:defRPr /></a:pPr><a:t>1</a:t></a:fld></a:p>";
        TextBody body = Read(Body, out TextBodyReadResult details, out _);

        Assert.AreEqual("<p:txBody><a:bodyPr /><a:lstStyle />" + Paragraph + "</p:txBody>", Write(body, details));

        // A clone has no read result of its own, so its a:pPr is there only because of the a:defRPr in it.
        TextBody copy = body.Clone();
        Assert.Contains("<a:p><a:pPr><a:defRPr /></a:pPr><a:fld ", Write(copy));
        Assert.Contains("<a:pPr><a:defRPr /></a:pPr><a:t>1</a:t>", Write(copy));
    }

    [TestMethod]
    public void WritingParagraphsWithoutDefaultRunProperties_DoesNotCreateThem()
    {
        TextBody body = Read("<a:txBody><a:bodyPr/><a:p><a:pPr algn=\"ctr\"/></a:p><a:p/></a:txBody>", out TextBodyReadResult details, out _);

        Assert.AreEqual("<p:txBody><a:bodyPr /><a:lstStyle /><a:p><a:pPr algn=\"ctr\" /></a:p><a:p /></p:txBody>", Write(body, details));
        Assert.IsNull(body.Paragraphs[0].Properties.DefaultRunPropertiesOrNull);
        Assert.IsNull(body.Paragraphs[1].Properties.DefaultRunPropertiesOrNull);
    }

    [TestMethod]
    public void Write_IsDeterministic()
    {
        const string Body = "<a:txBody><a:bodyPr/><a:p><a:pPr algn=\"ctr\"/><a:r><a:rPr lang=\"en-US\"/><a:t>a</a:t></a:r><a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"slidenum\"><a:t>1</a:t></a:fld></a:p></a:txBody>";
        TextBody body = Read(Body, out TextBodyReadResult details, out _);

        Assert.AreEqual(Write(body, details), Write(body, details));
        Assert.AreEqual(Write(body, details), RoundTrip(Body));
    }
}
