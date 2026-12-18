// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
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
/// Tests of the value forms, the Strict namespace and the preservation of the DrawingML text mapping (<see cref="TextValueForms"/>, <see cref="TextPreservation"/>, T11.02.08,
/// SR-TXT-160 to SR-TXT-167). The documents and the expected values are written by hand from spec 11 section 5.6 and the simple types of ECMA-376 Part 1 section 20.1.10 and 21.1.10:
/// a percentage of 92.5 % is the integer 92500 (1/1,000 percent) or the string <c>92.5%</c>, and the model holds it as 92,500 units of 1/100,000.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-160")]
[Requirement("SR-TXT-161")]
[Requirement("SR-TXT-162")]
[Requirement("SR-TXT-163")]
[Requirement("SR-TXT-164")]
[Requirement("SR-TXT-165")]
[Requirement("SR-TXT-166")]
[Requirement("SR-TXT-167")]
public sealed class TextValueFormTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    // 92.5 % in units of 1/100,000.
    private const int NinetyTwoAndAHalf = 92_500;

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static RelationshipHyperlinkHost NewHost()
    {
        return new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(TextReadHarness.PartName)));
    }

    private static TextBody Read(string body, ConformanceClass conformance, out TextBodyReadResult details, out RecordingDiagnosticsSink sink)
    {
        using TextReadHarness harness = new(body, conformance);
        TextBody result = TextBodyReader.Read(harness.Context, harness.Reader, NewHost(), out details, harness.Recorder);
        harness.Finish();
        sink = harness.Sink;
        return result;
    }

    // Writes the body as a:txBody inside a part root that binds a to the DrawingML namespace of the class, and returns the whole part.
    private static string WritePart(TextBody body, TextBodyReadResult? details, OoxmlConformance conformance, RecordingDiagnosticsSink sink)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, TextReadHarness.PartName);
        using (var writer = new PptxXmlWriter(stream, scope, TextReadHarness.PartName, conformance))
        {
            TextBodyWriter.Plan(emitter, body);
            var namespaces = new NamespaceOrder("a", TextValueForms.DrawingMlNamespace(conformance));
            TextBodyWriter.RegisterNamespaces(namespaces, body);
            emitter.StartRoot(writer, "txBody", namespaces);
            TextBodyWriter.Write(writer, scope, TextReadHarness.PartName, "a", body, NewHost(), emitter, details);
            writer.EndElement();
            writer.Complete();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The content of the inner a:txBody that the writer wrote, without namespace declarations.
    private static string Inner(string part)
    {
        int start = part.IndexOf("<a:txBody", part.IndexOf("<a:txBody", StringComparison.Ordinal) + 1, StringComparison.Ordinal);
        int end = part.LastIndexOf("</a:txBody>", StringComparison.Ordinal);
        end = part.LastIndexOf("</a:txBody>", end - 1, StringComparison.Ordinal);
        return TextPropertiesWriteHarness.WithoutDeclarations(part[start..(end + "</a:txBody>".Length)]);
    }

    private static string RoundTrip(string body, ConformanceClass read, OoxmlConformance write, out RecordingDiagnosticsSink readSink, out RecordingDiagnosticsSink writeSink)
    {
        TextBody model = Read(body, read, out TextBodyReadResult details, out readSink);
        writeSink = new RecordingDiagnosticsSink();
        return WritePart(model, details, write, writeSink);
    }

    private static string PercentBody(string value)
    {
        return "<a:txBody><a:bodyPr><a:normAutofit fontScale=\"" + value + "\"/></a:bodyPr><a:lstStyle/><a:p><a:pPr><a:lnSpc><a:spcPct val=\"" + value
            + "\"/></a:lnSpc><a:buSzPct val=\"" + value + "\"/></a:pPr><a:r><a:rPr baseline=\"" + value + "\"/><a:t>x</a:t></a:r></a:p></a:txBody>";
    }

    // ---- SR-TXT-160: percentages ----------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(ConformanceClass.Transitional, "92500")]
    [DataRow(ConformanceClass.Transitional, "92.5%")]
    [DataRow(ConformanceClass.Strict, "92500")]
    [DataRow(ConformanceClass.Strict, "92.5%")]
    public void Percentage_ReadsIntegerAndPercentStringInBothClasses(ConformanceClass conformance, string value)
    {
        TextBody body = Read(PercentBody(value), conformance, out _, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(NinetyTwoAndAHalf, ((Autofit.Normal)body.Properties.Autofit!).FontScale!.Value.Units);
        Paragraph paragraph = body.Paragraphs[0];
        Assert.AreEqual(NinetyTwoAndAHalf, paragraph.Properties.LineSpacing!.Value.Percent.Units);
        Assert.AreEqual(NinetyTwoAndAHalf, ((BulletSize.Percent)paragraph.Properties.BulletSize!).Value.Units);
        Assert.AreEqual(NinetyTwoAndAHalf, ((Run)paragraph.Items[0]).Properties.Baseline!.Value.Units);

        // Either form is a value in either class: nothing is clamped or refused (the other form of the class is at most noted, below a warning).
        sink.AssertNone(DiagnosticSeverity.Warning);
        sink.AssertNone("PS1103");
    }

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional, "92500")]
    [DataRow(OoxmlConformance.Strict, "92.5%")]
    public void Percentage_WritesIntegerInTransitionalAndPercentStringInStrict(OoxmlConformance conformance, string expected)
    {
        var body = new TextBody();
        body.Properties.Autofit = new Autofit.Normal(new Ratio(NinetyTwoAndAHalf));
        Paragraph paragraph = body.Paragraphs[0];
        paragraph.Properties.LineSpacing = TextSpacing.FromPercent(new Ratio(NinetyTwoAndAHalf));
        paragraph.Properties.BulletSize = new BulletSize.Percent(new Ratio(NinetyTwoAndAHalf));
        var run = new Run("x");
        run.Properties.Baseline = new Ratio(NinetyTwoAndAHalf);
        paragraph.InsertItem(0, run);
        var sink = new RecordingDiagnosticsSink();

        string written = Inner(WritePart(body, null, conformance, sink));

        string v = "\"" + expected + "\"";
        Assert.AreEqual(
            "<a:txBody><a:bodyPr><a:normAutofit fontScale=" + v + " /></a:bodyPr><a:lstStyle /><a:p><a:pPr><a:lnSpc><a:spcPct val=" + v + " /></a:lnSpc><a:buSzPct val=" + v
                + " /></a:pPr><a:r><a:rPr baseline=" + v + " /><a:t>x</a:t></a:r></a:p></a:txBody>",
            written);
        sink.AssertNone();
    }

    [TestMethod]
    [DataRow("92500")]
    [DataRow("92.5%")]
    public void Percentage_EitherFormReadInTransitionalIsWrittenInTheFormOfTheClass(string value)
    {
        string transitional = Inner(RoundTrip(PercentBody(value), ConformanceClass.Transitional, OoxmlConformance.Transitional, out _, out RecordingDiagnosticsSink sink));
        string strict = Inner(RoundTrip(PercentBody(value), ConformanceClass.Transitional, OoxmlConformance.Strict, out _, out _));

        Assert.AreEqual(4, Occurrences(transitional, "\"92500\""), transitional);
        Assert.AreEqual(0, Occurrences(transitional, "%"), transitional);
        Assert.AreEqual(4, Occurrences(strict, "\"92.5%\""), strict);
        sink.AssertNone();
    }

    // ---- SR-TXT-161: Strict namespace -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void DrawingMlNamespace_IsTheNamespaceOfTheClass()
    {
        Assert.AreEqual(TextReadHarness.AStrict, TextValueForms.DrawingMlNamespace(OoxmlConformance.Strict));
        Assert.AreEqual(TextReadHarness.A, TextValueForms.DrawingMlNamespace(OoxmlConformance.Transitional));
        Assert.AreEqual(TextReadHarness.A, TextValueForms.DrawingMlNamespace(OoxmlConformance.Ecma376First));
    }

    [TestMethod]
    public void StrictNamespace_ReadsWithTheSameMappingAndWritesBack()
    {
        string part = RoundTrip(PercentBody("92.5%"), ConformanceClass.Strict, OoxmlConformance.Strict, out RecordingDiagnosticsSink readSink, out RecordingDiagnosticsSink writeSink);

        Assert.Contains("xmlns:a=\"" + TextReadHarness.AStrict + "\"", part);
        Assert.DoesNotContain(TextReadHarness.A, part);
        Assert.AreEqual(4, Occurrences(part, "\"92.5%\""), part);
        readSink.AssertNone(DiagnosticSeverity.Warning);
        writeSink.AssertNone();

        // The part that was written reads again in the Strict class with the same values.
        string inner = part[part.IndexOf("<a:txBody", part.IndexOf("<a:txBody", StringComparison.Ordinal) + 1, StringComparison.Ordinal)..part.LastIndexOf("</a:txBody>", StringComparison.Ordinal)];
        TextBody again = Read(TextPropertiesWriteHarness.WithoutDeclarations(inner), ConformanceClass.Strict, out _, out RecordingDiagnosticsSink againSink);
        Assert.AreEqual(NinetyTwoAndAHalf, ((Autofit.Normal)again.Properties.Autofit!).FontScale!.Value.Units);
        Assert.AreEqual(NinetyTwoAndAHalf, ((Run)again.Paragraphs[0].Items[0]).Properties.Baseline!.Value.Units);
        againSink.AssertNone(DiagnosticSeverity.Warning);
    }

    // ---- SR-TXT-162: clamped values ------------------------------------------------------------------------------------------------

    private const string ClampedBody =
        "<a:txBody><a:bodyPr numCol=\"20\"><a:normAutofit fontScale=\"250000\"/></a:bodyPr><a:lstStyle/>"
        + "<a:p><a:pPr marL=\"60000000\" lvl=\"12\"><a:spcBef><a:spcPts val=\"200000\"/></a:spcBef><a:buSzPct val=\"10000\"/><a:buAutoNum type=\"arabicPeriod\" startAt=\"0\"/></a:pPr>"
        + "<a:r><a:rPr sz=\"50\"/><a:t>x</a:t></a:r></a:p></a:txBody>";

    [TestMethod]
    public void ClampedValue_IsClampedInTheModelWithPs1103()
    {
        TextBody body = Read(ClampedBody, ConformanceClass.Transitional, out _, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(16, body.Properties.ColumnCount);
        Assert.AreEqual(100_000, ((Autofit.Normal)body.Properties.Autofit!).FontScale!.Value.Units);
        ParagraphProperties properties = body.Paragraphs[0].Properties;
        Assert.AreEqual(51_206_400L, properties.MarginLeft!.Value.Emu);
        Assert.AreEqual(8, properties.Level);
        Assert.AreEqual(158_400L, properties.SpaceBefore!.Value.Points.ToCentipoints());
        Assert.AreEqual(25_000, ((BulletSize.Percent)properties.BulletSize!).Value.Units);
        Assert.AreEqual(1, ((Bullet.AutoNumber)properties.Bullet!).StartAt);
        Assert.AreEqual(100L, ((Run)body.Paragraphs[0].Items[0]).Properties.Size!.Value.ToCentipoints());
        Assert.IsNotEmpty(sink.With("PS1103"));
        Assert.HasCount(1, sink.With("PS1102"));
    }

    [TestMethod]
    public void ClampedValue_UneditedWritesTheOriginalToken()
    {
        string written = Inner(RoundTrip(ClampedBody, ConformanceClass.Transitional, OoxmlConformance.Transitional, out _, out RecordingDiagnosticsSink sink));

        Assert.AreEqual(
            "<a:txBody><a:bodyPr numCol=\"20\"><a:normAutofit fontScale=\"250000\" /></a:bodyPr><a:lstStyle />"
                + "<a:p><a:pPr marL=\"60000000\" lvl=\"12\"><a:spcBef><a:spcPts val=\"200000\" /></a:spcBef><a:buSzPct val=\"10000\" /><a:buAutoNum type=\"arabicPeriod\" startAt=\"0\" /></a:pPr>"
                + "<a:r><a:rPr sz=\"50\" /><a:t>x</a:t></a:r></a:p></a:txBody>",
            written);
        sink.AssertNone();
    }

    [TestMethod]
    public void ClampedValue_EditedWritesTheModelValue()
    {
        TextBody body = Read(ClampedBody, ConformanceClass.Transitional, out TextBodyReadResult details, out _);
        body.Properties.ColumnCount = 3;
        body.Paragraphs[0].Properties.Level = 2;
        ((Run)body.Paragraphs[0].Items[0]).Properties.Size = Length.FromCentipoints(1800);
        var sink = new RecordingDiagnosticsSink();

        string written = Inner(WritePart(body, details, OoxmlConformance.Transitional, sink));

        Assert.Contains("<a:bodyPr numCol=\"3\">", written);
        Assert.Contains("lvl=\"2\"", written);
        Assert.Contains("<a:rPr sz=\"1800\" />", written);

        // The values that were not edited still write their tokens.
        Assert.Contains("marL=\"60000000\"", written);
        Assert.Contains("fontScale=\"250000\"", written);
    }

    [TestMethod]
    public void ClampedPercentage_KeepsItsFormInTheClassItIsWrittenFor()
    {
        const string Body = "<a:txBody><a:bodyPr><a:normAutofit fontScale=\"250%\"/></a:bodyPr><a:lstStyle/><a:p/></a:txBody>";

        string strict = Inner(RoundTrip(Body, ConformanceClass.Transitional, OoxmlConformance.Strict, out _, out _));
        string transitional = Inner(RoundTrip(Body, ConformanceClass.Transitional, OoxmlConformance.Transitional, out _, out _));

        // As written in the file in Strict; as the integer it denotes, unclamped, in Transitional.
        Assert.Contains("fontScale=\"250%\"", strict);
        Assert.Contains("fontScale=\"250000\"", transitional);
    }

    [TestMethod]
    public void ValueInRange_HasNoOriginalToken()
    {
        string written = Inner(RoundTrip(
            "<a:txBody><a:bodyPr numCol=\"02\"/><a:lstStyle/><a:p/></a:txBody>", ConformanceClass.Transitional, OoxmlConformance.Transitional, out RecordingDiagnosticsSink readSink, out _));

        // A value that needed no clamp is written from the model, canonically.
        Assert.Contains("<a:bodyPr numCol=\"2\" />", written);
        readSink.AssertNone("PS1103");
    }

    // ---- SR-TXT-163, SR-TXT-164: unknown attributes and children at every text element ----------------------------------------------

    [TestMethod]
    [DataRow(ConformanceClass.Transitional, OoxmlConformance.Transitional)]
    [DataRow(ConformanceClass.Strict, OoxmlConformance.Strict)]
    public void UnknownAttributeAndChild_ArePreservedAtEveryTextElement(ConformanceClass read, OoxmlConformance write)
    {
        const string Body =
            "<a:txBody x:foo=\"1\">"
            + "<a:bodyPr wrap=\"none\" x:foo=\"1\"><x:bar /></a:bodyPr>"
            + "<a:lstStyle x:foo=\"1\"><x:bar /></a:lstStyle>"
            + "<x:bar />"
            + "<a:p x:foo=\"1\">"
            + "<a:pPr algn=\"ctr\" x:foo=\"1\"><x:bar /><a:defRPr b=\"1\" x:foo=\"1\"><x:bar /></a:defRPr></a:pPr>"
            + "<x:bar />"
            + "<a:r x:foo=\"1\"><x:bar /><a:rPr lang=\"en-US\" x:foo=\"1\"><x:bar /></a:rPr><a:t>x</a:t></a:r>"
            + "<a:br x:foo=\"1\"><x:bar /><a:rPr x:foo=\"1\" /></a:br>"
            + "<a:fld id=\"{01234567-89AB-CDEF-0123-456789ABCDEF}\" type=\"slidenum\" x:foo=\"1\"><x:bar /><a:rPr x:foo=\"1\" /><a:t>1</a:t></a:fld>"
            + "<a:endParaRPr x:foo=\"1\"><x:bar /></a:endParaRPr>"
            + "</a:p>"
            + "</a:txBody>";

        string written = Inner(RoundTrip(Body, read, write, out RecordingDiagnosticsSink readSink, out RecordingDiagnosticsSink writeSink));

        Assert.AreEqual(Body, written);

        // The markup-compatibility reader notes content in a namespace that is neither understood nor ignorable (PS0653, PS2110) and keeps it; the text readers report nothing.
        string[] others = [.. readSink.AtOrAbove(DiagnosticSeverity.Warning).Select(d => d.Code.ToString()).Where(code => code is not ("PS0653" or "PS2110"))];
        Assert.IsEmpty(others, string.Join(", ", others));
        writeSink.AssertNone();
    }

    // ---- SR-TXT-165: mc:AlternateContent inside a:p -----------------------------------------------------------------------------------

    // A block whose choice needs a namespace that is not understood, so the fallback is selected: a run and a break.
    private static readonly string s_fallbackBlock =
        "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice Requires=\"x\"><a:r><a:t>choice</a:t></a:r></mc:Choice>"
        + "<mc:Fallback><a:r><a:t>fallback</a:t></a:r><a:br /></mc:Fallback></mc:AlternateContent>";

    // A block whose choice needs DrawingML, which is understood, so the choice is selected.
    private static readonly string s_choiceBlock =
        "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice Requires=\"a\"><a:r><a:t>choice</a:t></a:r></mc:Choice>"
        + "<mc:Fallback><a:r><a:t>fallback</a:t></a:r></mc:Fallback></mc:AlternateContent>";

    private static string InParagraph(string block)
    {
        return "<a:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:t>a</a:t></a:r>" + block + "<a:r><a:t>z</a:t></a:r></a:p></a:txBody>";
    }

    private static string Texts(Paragraph paragraph)
    {
        return string.Join('|', paragraph.Items.Select(item => item switch
        {
            Run run => run.Text,
            LineBreak => "br",
            _ => "?",
        }));
    }

    [TestMethod]
    public void AlternateContentInParagraph_SelectedBranchIsMapped()
    {
        TextBody fallback = Read(InParagraph(s_fallbackBlock), ConformanceClass.Transitional, out _, out _);
        TextBody choice = Read(InParagraph(s_choiceBlock), ConformanceClass.Transitional, out _, out _);

        Assert.AreEqual("a|fallback|br|z", Texts(fallback.Paragraphs[0]));
        Assert.AreEqual("a|choice|z", Texts(choice.Paragraphs[0]));
    }

    [TestMethod]
    public void AlternateContentInParagraph_UneditedIsWrittenOnceWithEveryBranch()
    {
        string fallback = Inner(RoundTrip(InParagraph(s_fallbackBlock), ConformanceClass.Transitional, OoxmlConformance.Transitional, out _, out RecordingDiagnosticsSink fallbackSink));
        string choice = Inner(RoundTrip(InParagraph(s_choiceBlock), ConformanceClass.Transitional, OoxmlConformance.Transitional, out _, out RecordingDiagnosticsSink choiceSink));

        Assert.AreEqual(TextPropertiesWriteHarness.WithoutDeclarations(InParagraph(s_fallbackBlock)), fallback);
        Assert.AreEqual(TextPropertiesWriteHarness.WithoutDeclarations(InParagraph(s_choiceBlock)), choice);
        fallbackSink.AssertNone();
        choiceSink.AssertNone();
    }

    [TestMethod]
    public void AlternateContentInParagraph_EditedFallbackContentIsWrittenWithoutTheBlock()
    {
        TextBody body = Read(InParagraph(s_fallbackBlock), ConformanceClass.Transitional, out TextBodyReadResult details, out _);
        ((Run)body.Paragraphs[0].Items[1]).Text = "edited";
        var sink = new RecordingDiagnosticsSink();

        string written = Inner(WritePart(body, details, OoxmlConformance.Transitional, sink));

        // Spec 21 section 6.3 step 6: content that came from the fallback is written alone; the choice that described other content is dropped.
        Assert.AreEqual("<a:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:t>a</a:t></a:r><a:r><a:t>edited</a:t></a:r><a:br /><a:r><a:t>z</a:t></a:r></a:p></a:txBody>", written);
        Assert.HasCount(1, sink.With("PS2112"));
    }

    [TestMethod]
    public void AlternateContentInParagraph_EditedChoiceContentKeepsTheChoiceAndDropsTheFallback()
    {
        TextBody body = Read(InParagraph(s_choiceBlock), ConformanceClass.Transitional, out TextBodyReadResult details, out _);
        ((Run)body.Paragraphs[0].Items[1]).Text = "edited";
        var sink = new RecordingDiagnosticsSink();

        string written = Inner(WritePart(body, details, OoxmlConformance.Transitional, sink));

        Assert.AreEqual(
            "<a:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:t>a</a:t></a:r><mc:AlternateContent><mc:Choice Requires=\"a\"><a:r><a:t>edited</a:t></a:r></mc:Choice>"
                + "</mc:AlternateContent><a:r><a:t>z</a:t></a:r></a:p></a:txBody>",
            written);
        Assert.HasCount(1, sink.With("PS2112"));
    }

    [TestMethod]
    public void AlternateContentInParagraph_RemovedContentDropsTheBlock()
    {
        TextBody body = Read(InParagraph(s_choiceBlock), ConformanceClass.Transitional, out TextBodyReadResult details, out _);
        body.Paragraphs[0].RemoveItemAt(1);
        var sink = new RecordingDiagnosticsSink();

        string written = Inner(WritePart(body, details, OoxmlConformance.Transitional, sink));

        Assert.AreEqual("<a:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:t>a</a:t></a:r><a:r><a:t>z</a:t></a:r></a:p></a:txBody>", written);
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
