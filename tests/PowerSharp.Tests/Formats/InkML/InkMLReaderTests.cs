// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.InkML;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.InkML;

/// <summary>
/// Tests of <see cref="InkMLReader"/> (T15.12.02, FR-MED-181, SR-MED-071): the definitions of an InkML part, the resolution of references and contexts,
/// preservation of unknown elements, and the failure modes. The documents are written by the test, and every expected value is what the document says
/// or what the W3C InkML Recommendation prescribes for it, not what the reader returned.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-181")]
[Requirement("SR-MED-071")]
public sealed class InkMLReaderTests
{
    private const string Ns = "http://www.w3.org/2003/InkML";
    private const string Part = "/ppt/ink/ink1.xml";

    private static string Wrap(string body, string extraNamespaces = "")
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<ink xmlns=\"" + Ns + "\"" + extraNamespaces + ">" + body + "</ink>";
    }

    private static (InkDocument? Document, CollectingDiagnosticsSink Sink) Read(string xml, InkMLLimits? limits = null, ResourceLimits? resourceLimits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(resourceLimits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        InkDocument? document = InkMLReader.Read(stream, scope, Part, limits);
        return (document, sink);
    }

    private static InkDocument ReadValid(string xml, InkMLLimits? limits = null)
    {
        (InkDocument? document, CollectingDiagnosticsSink sink) = Read(xml, limits);
        Assert.IsNotNull(document);
        Assert.AreEqual(0, sink.Count);
        return document;
    }

    // Compares a sequence with the expected values, written as one string separated by spaces (numbers in invariant form).
    private static void AssertSeq<T>(string expected, IEnumerable<T> actual)
    {
        Assert.AreEqual(expected, string.Join(' ', actual.Select(item => Convert.ToString(item, System.Globalization.CultureInfo.InvariantCulture))));
    }

    private static InkTraceElement Trace(InkDocument document, string id)
    {
        InkTraceElement? trace = document.Find<InkTraceElement>(id);
        Assert.IsNotNull(trace, "trace " + id);
        return trace;
    }

    private static double Width(InkBrushDefinition brush)
    {
        InkBrushProperty? width = brush.FindProperty("width");
        Assert.IsNotNull(width);
        Assert.IsNotNull(width.NumericValue);
        return width.NumericValue.Value;
    }

    // ---- a document as Microsoft 365 writes it

    private const string OfficeLike =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>\n"
        + "<inkml:ink xmlns:inkml=\"http://www.w3.org/2003/InkML\" xmlns:msink=\"http://schemas.microsoft.com/ink/2010/inkml\" xmlns:emma=\"http://www.w3.org/2003/04/emma\" documentID=\"doc-1\">\n"
        + "  <inkml:definitions>\n"
        + "    <inkml:context xml:id=\"ctx0\">\n"
        + "      <inkml:inkSource xml:id=\"inkSrc0\">\n"
        + "        <inkml:traceFormat>\n"
        + "          <inkml:channel name=\"X\" type=\"integer\" max=\"32767\" units=\"cm\"/>\n"
        + "          <inkml:channel name=\"Y\" type=\"integer\" max=\"32767\" units=\"cm\"/>\n"
        + "          <inkml:channel name=\"F\" type=\"integer\" max=\"1023\" units=\"dev\"/>\n"
        + "        </inkml:traceFormat>\n"
        + "        <inkml:channelProperties>\n"
        + "          <inkml:channelProperty channel=\"X\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>\n"
        + "          <inkml:channelProperty channel=\"Y\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>\n"
        + "          <inkml:channelProperty channel=\"F\" name=\"resolution\" value=\"1\" units=\"1/dev\"/>\n"
        + "        </inkml:channelProperties>\n"
        + "      </inkml:inkSource>\n"
        + "      <inkml:timestamp xml:id=\"ts0\" timeString=\"2024-05-01T10:00:00.000\"/>\n"
        + "    </inkml:context>\n"
        + "    <inkml:brush xml:id=\"br0\">\n"
        + "      <inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/>\n"
        + "      <inkml:brushProperty name=\"height\" value=\"0.05\" units=\"cm\"/>\n"
        + "      <inkml:brushProperty name=\"color\" value=\"#E71224\"/>\n"
        + "      <inkml:brushProperty name=\"transparency\" value=\"128\"/>\n"
        + "    </inkml:brush>\n"
        + "  </inkml:definitions>\n"
        + "  <inkml:traceGroup xml:id=\"g1\">\n"
        + "    <inkml:annotationXML><emma:emma version=\"1.0\"><emma:interpretation id=\"i1\"/></emma:emma></inkml:annotationXML>\n"
        + "    <inkml:trace xml:id=\"t1\" contextRef=\"#ctx0\" brushRef=\"#br0\" timeOffset=\"100\" duration=\"250\">10 20 300, 11 21 310, 12 22 320</inkml:trace>\n"
        + "    <inkml:trace xml:id=\"t2\" contextRef=\"#ctx0\" brushRef=\"#br0\">1 2 3</inkml:trace>\n"
        + "  </inkml:traceGroup>\n"
        + "</inkml:ink>";

    [TestMethod]
    public void OfficeDocument_ReadsContextInkSourceBrushGroupAndTraces()
    {
        InkDocument document = ReadValid(OfficeLike);

        Assert.AreEqual("doc-1", document.DocumentId);
        Assert.AreEqual(2, document.Nodes.Count);
        Assert.IsInstanceOfType<InkDefinitions>(document.Nodes[0]);
        Assert.IsInstanceOfType<InkTraceGroup>(document.Nodes[1]);
        Assert.AreEqual(0, document.UnresolvedReferences);
        Assert.HasCount(2, document.Traces);
        Assert.AreEqual("t1", document.Traces[0].Id);
        Assert.AreEqual("t2", document.Traces[1].Id);

        InkTraceElement first = document.Traces[0];
        Assert.AreEqual("10 20 300, 11 21 310, 12 22 320", first.Data);
        Assert.AreEqual(100d, first.TimeOffset);
        Assert.AreEqual(250d, first.Duration);
        Assert.AreEqual(InkTraceType.PenDown, first.Type);
        Assert.AreEqual("ctx0", first.Context.Id);
        Assert.AreEqual("br0", first.Brush.Id);

        Assert.IsNull(first.Context.TraceFormat);
        InkSource? source = first.Context.EffectiveInkSource;
        Assert.IsNotNull(source);
        Assert.AreEqual("inkSrc0", source.Id);
        Assert.IsNotNull(source.TraceFormat);
        AssertSeq("X Y F", source.TraceFormat.Channels.Select(c => c.Name));
        InkChannel x = source.TraceFormat.Channels[0];
        Assert.AreEqual(InkChannelType.Integer, x.Type);
        Assert.AreEqual(32767d, x.Max);
        Assert.IsNull(x.Min);
        Assert.AreEqual("cm", x.Units);
        Assert.AreEqual(1023d, source.TraceFormat.FindChannel("F")!.Max);
        Assert.AreSame(source.TraceFormat, first.Context.EffectiveTraceFormat, "a context without a trace format of its own uses that of its ink source");

        InkChannelProperty? resolution = source.FindChannelProperty("X", "resolution");
        Assert.IsNotNull(resolution);
        Assert.AreEqual(1000d, resolution.NumericValue);
        Assert.AreEqual("1/cm", resolution.Units);
        Assert.AreEqual(1d, source.FindChannelProperty("F", "resolution")!.NumericValue);
        Assert.IsNull(source.FindChannelProperty("F", "threshold"));
        Assert.AreEqual("2024-05-01T10:00:00.000", first.Context.EffectiveTimestamp!.TimeString);

        Assert.AreEqual(0.05, Width(first.Brush));
        Assert.AreEqual("cm", first.Brush.FindProperty("width")!.Units);
        InkBrushProperty color = first.Brush.FindProperty("color")!;
        Assert.AreEqual("#E71224", color.Value);
        Assert.IsNull(color.NumericValue);
        Assert.AreEqual(128d, first.Brush.FindProperty("transparency")!.NumericValue);
        Assert.AreEqual(1, document.Brushes.Count);

        Assert.AreSame(document.Find<InkContext>("ctx0"), document.Contexts[0]);
        Assert.IsNull(document.Find<InkContext>("br0"), "an identifier of another kind finds nothing");
        Assert.IsNull(document.Find<InkContext>("nope"));
    }

    [TestMethod]
    public void OfficeDocument_KeepsTheAnnotationXmlWithItsNamespaces()
    {
        InkDocument document = ReadValid(OfficeLike);

        var group = (InkTraceGroup)document.Nodes[1];
        Assert.AreEqual("g1", group.Id);
        Assert.HasCount(3, group.Items);
        var annotation = (InkAnnotation)group.Items[0];
        Assert.AreEqual(InkAnnotationKind.Xml, annotation.Kind);
        CollectionAssert.Contains(annotation.Namespaces.ToList(), new PreservedNamespace("emma", "http://www.w3.org/2003/04/emma"));
        CollectionAssert.Contains(annotation.Namespaces.ToList(), new PreservedNamespace("msink", "http://schemas.microsoft.com/ink/2010/inkml"));
        CollectionAssert.Contains(annotation.Namespaces.ToList(), new PreservedNamespace("inkml", Ns));

        // The inner XML is well-formed with the kept declarations and holds the interpretation.
        var wrapper = XElement.Parse("<w xmlns:emma=\"http://www.w3.org/2003/04/emma\">" + annotation.Content + "</w>");
        XElement interpretation = wrapper.Descendants(XName.Get("interpretation", "http://www.w3.org/2003/04/emma")).Single();
        Assert.AreEqual("i1", (string?)interpretation.Attribute("id"));
        Assert.AreEqual("1.0", (string?)wrapper.Elements().Single().Attribute("version"));
    }

    [TestMethod]
    public void EmptyInk_HasNoNodes()
    {
        InkDocument document = ReadValid("<?xml version=\"1.0\"?><ink xmlns=\"" + Ns + "\"/>");

        Assert.IsNull(document.DocumentId);
        Assert.HasCount(0, document.Nodes);
        Assert.HasCount(0, document.Traces);
        Assert.HasCount(0, document.Brushes);
        Assert.HasCount(0, document.Contexts);
    }

    // ---- trace formats and channels

    [TestMethod]
    public void TraceFormat_ReadsChannelAttributesAndIntermittentChannels()
    {
        InkDocument document = ReadValid(Wrap(
            "<traceFormat xml:id=\"tf\">"
            + "<channel xml:id=\"cx\" name=\"X\" type=\"decimal\" min=\"-1.5\" max=\"2e3\" orientation=\"-ve\" units=\"mm\"/>"
            + "<channel name=\"T\" type=\"double\" units=\"ms\" respectTo=\"#ts0\"/>"
            + "<intermittentChannels><channel name=\"B\" type=\"boolean\" default=\"T\"/><channel name=\"F\" type=\"integer\" default=\"0\"/></intermittentChannels>"
            + "</traceFormat>"));

        InkTraceFormat format = document.Find<InkTraceFormat>("tf")!;
        Assert.HasCount(4, format.Channels);
        InkChannel x = format.Channels[0];
        Assert.AreEqual("cx", x.Id);
        Assert.AreEqual("X", x.Name);
        Assert.AreEqual(InkChannelType.Decimal, x.Type);
        Assert.AreEqual(-1.5, x.Min);
        Assert.AreEqual(2000d, x.Max);
        Assert.AreEqual(InkChannelOrientation.Negative, x.Orientation);
        Assert.AreEqual("mm", x.Units);
        Assert.IsFalse(x.IsIntermittent);
        InkChannel time = format.Channels[1];
        Assert.AreEqual(InkChannelType.Double, time.Type);
        Assert.AreEqual("#ts0", time.RespectTo);
        Assert.AreEqual(InkChannelOrientation.Positive, time.Orientation);
        Assert.IsTrue(format.Channels[2].IsIntermittent);
        Assert.AreEqual(InkChannelType.Boolean, format.Channels[2].Type);
        Assert.AreEqual(1d, format.Channels[2].Default);
        Assert.AreEqual(0d, format.Channels[3].Default);
        Assert.AreSame(format.Channels[3], format.FindChannel("F"));
        Assert.IsNull(format.FindChannel("f"), "channel names are case sensitive");
    }

    [TestMethod]
    public void TraceFormat_ReadsInvalidAttributeValuesAsTheirDefaults()
    {
        InkDocument document = ReadValid(Wrap("<traceFormat xml:id=\"tf\"><channel name=\"Y\" type=\"weird\" min=\"abc\" max=\"NaN\" orientation=\"sideways\"/><channel/></traceFormat>"));

        InkTraceFormat format = document.Find<InkTraceFormat>("tf")!;
        InkChannel y = format.Channels[0];
        Assert.AreEqual(InkChannelType.Decimal, y.Type);
        Assert.IsNull(y.Min);
        Assert.IsNull(y.Max);
        Assert.AreEqual(InkChannelOrientation.Positive, y.Orientation);
        Assert.AreEqual(string.Empty, format.Channels[1].Name);
    }

    [TestMethod]
    public void DefaultTraceFormat_IsXAndYDecimal_AndNamedByItsReservedReference()
    {
        InkDocument document = ReadValid(Wrap("<context xml:id=\"c\" traceFormatRef=\"#DefaultTraceFormat\"/><trace contextRef=\"#c\">1 2</trace>"));

        InkTraceFormat format = document.Traces[0].Context.EffectiveTraceFormat;
        AssertSeq("X Y", format.Channels.Select(c => c.Name));
        Assert.IsTrue(format.Channels.All(c => c.Type == InkChannelType.Decimal && !c.IsIntermittent));
        Assert.AreEqual(0, document.UnresolvedReferences);
    }

    // ---- canvases and transforms

    [TestMethod]
    public void Canvas_TakesItsTraceFormatFromTheChildBeforeTheReference()
    {
        InkDocument document = ReadValid(Wrap(
            "<definitions>"
            + "<traceFormat xml:id=\"tfRef\"><channel name=\"A\"/></traceFormat>"
            + "<canvas xml:id=\"cvChild\" traceFormatRef=\"#tfRef\"><traceFormat><channel name=\"X\" units=\"mm\"/><channel name=\"Y\" units=\"mm\"/></traceFormat></canvas>"
            + "<canvas xml:id=\"cvRef\" traceFormatRef=\"#tfRef\"/>"
            + "<canvas xml:id=\"cvNone\"/>"
            + "<context xml:id=\"c\" canvasRef=\"#cvChild\"/>"
            + "</definitions>"
            + "<trace contextRef=\"#c\">1 2</trace>"));

        InkCanvas child = document.Find<InkCanvas>("cvChild")!;
        AssertSeq("X Y", child.EffectiveTraceFormat.Channels.Select(c => c.Name));
        Assert.AreEqual("mm", child.EffectiveTraceFormat.Channels[0].Units);
        AssertSeq("A", document.Find<InkCanvas>("cvRef")!.EffectiveTraceFormat.Channels.Select(c => c.Name));
        InkCanvas none = document.Find<InkCanvas>("cvNone")!;
        Assert.AreSame(InkTraceFormat.Default, none.EffectiveTraceFormat);
        Assert.AreSame(child, document.Traces[0].Context.EffectiveCanvas);
    }

    [TestMethod]
    public void DefaultCanvas_IsXAndYInEm()
    {
        InkDocument document = ReadValid(Wrap("<trace>1 2</trace>"));

        InkCanvas canvas = document.Traces[0].Context.EffectiveCanvas;
        Assert.AreSame(InkCanvas.Default, canvas);
        AssertSeq("X Y", canvas.EffectiveTraceFormat.Channels.Select(c => c.Name));
        Assert.IsTrue(canvas.EffectiveTraceFormat.Channels.All(c => c.Units == "em"));
        Assert.IsNull(document.Traces[0].Context.EffectiveCanvasTransform);
    }

    [TestMethod]
    public void CanvasTransform_ReadsForwardAndInverseAffineMappings()
    {
        InkDocument document = ReadValid(Wrap(
            "<definitions><canvasTransform xml:id=\"ct1\" invertible=\"true\">"
            + "<mapping xml:id=\"fwd\" type=\"affine\"><bind source=\"X\" target=\"X\" column=\"1\"/><bind source=\"Y\" column=\"2\"/><affine>2 0 10, 0 3 20</affine></mapping>"
            + "<mapping type=\"affine\"><affine>0.5 0 -5, 0 0.25 -6.6</affine></mapping>"
            + "<mapping type=\"identity\"/>"
            + "</canvasTransform><context xml:id=\"c\" canvasTransformRef=\"#ct1\"/></definitions><trace contextRef=\"#c\">1 2</trace>"));

        InkCanvasTransform transform = document.Find<InkCanvasTransform>("ct1")!;
        Assert.IsTrue(transform.Invertible);
        Assert.HasCount(2, transform.Mappings);
        InkMapping forward = transform.Forward!;
        Assert.AreEqual("fwd", forward.Id);
        Assert.AreEqual(InkMappingType.Affine, forward.Type);
        Assert.IsNotNull(forward.Affine);
        Assert.IsFalse(forward.Affine.IsBoolean);
        Assert.HasCount(2, forward.Affine.Rows);
        AssertSeq("2 0 10", forward.Affine.Rows[0]);
        AssertSeq("0 3 20", forward.Affine.Rows[1]);
        Assert.HasCount(2, forward.Binds);
        Assert.AreEqual(new InkBind("X", "X", 1, null), forward.Binds[0]);
        Assert.AreEqual(new InkBind("Y", null, 2, null), forward.Binds[1]);
        AssertSeq("0.5 0 -5", transform.Inverse!.Affine!.Rows[0]);
        AssertSeq("0 0.25 -6.6", transform.Inverse.Affine.Rows[1]);
        Assert.AreSame(transform, document.Traces[0].Context.EffectiveCanvasTransform);
    }

    [TestMethod]
    public void CanvasTransform_WithoutInvertibleIsNotInvertible()
    {
        InkDocument document = ReadValid(Wrap("<canvasTransform xml:id=\"ct\"><mapping type=\"identity\"/></canvasTransform>"));

        InkCanvasTransform transform = document.Find<InkCanvasTransform>("ct")!;
        Assert.IsFalse(transform.Invertible);
        Assert.AreEqual(InkMappingType.Identity, transform.Forward!.Type);
        Assert.IsNull(transform.Inverse);
    }

    [TestMethod]
    public void Mapping_ReadsTablesProductsAndFormulas()
    {
        InkDocument document = ReadValid(Wrap(
            "<definitions>"
            + "<mapping xml:id=\"tbl\" type=\"table\"><bind source=\"X\" column=\"1\"/><table xml:id=\"tt\" interpolation=\"floor\" apply=\"relative\">0 0, 1 10,\n 2 20</table></mapping>"
            + "<mapping xml:id=\"bool\" type=\"table\"><table>T F, F T</table></mapping>"
            + "<mapping xml:id=\"mixed\" type=\"table\"><table>T 1, F 2</table></mapping>"
            + "<mapping xml:id=\"ragged\" type=\"affine\"><affine>1 2 3, 4 5</affine></mapping>"
            + "<mapping xml:id=\"bad\" type=\"affine\"><affine>1 two 3</affine></mapping>"
            + "<mapping xml:id=\"prod\" type=\"product\" mappingRef=\"#tbl\"><mapping xml:id=\"p1\" type=\"identity\"/><mapping xml:id=\"p2\" type=\"unknown\"/></mapping>"
            + "<mapping xml:id=\"mml\" type=\"mathml\"><bind target=\"X\" variable=\"x\"/><m:math xmlns:m=\"http://www.w3.org/1998/Math/MathML\"><m:ci>x</m:ci></m:math></mapping>"
            + "</definitions>"));

        InkMapping table = document.Find<InkMapping>("tbl")!;
        Assert.AreEqual(InkMappingType.Table, table.Type);
        Assert.IsNotNull(table.Table);
        Assert.AreEqual("tt", table.Table.Id);
        Assert.AreEqual("floor", table.Table.Interpolation);
        Assert.IsTrue(table.Table.IsRelative);
        Assert.HasCount(3, table.Table.Rows);
        AssertSeq("2 20", table.Table.Rows[2]);

        InkMatrix boolean = document.Find<InkMapping>("bool")!.Table!;
        Assert.IsTrue(boolean.IsBoolean);
        Assert.IsFalse(boolean.IsRelative);
        Assert.IsNull(boolean.Interpolation);
        AssertSeq("1 0", boolean.Rows[0]);
        AssertSeq("0 1", boolean.Rows[1]);

        Assert.IsNull(document.Find<InkMapping>("mixed")!.Table, "booleans and numbers do not mix in a table");
        Assert.IsNull(document.Find<InkMapping>("ragged")!.Affine, "rows of different lengths");
        Assert.IsNull(document.Find<InkMapping>("bad")!.Affine, "an entry that is not a number");

        InkMapping product = document.Find<InkMapping>("prod")!;
        Assert.AreEqual("#tbl", product.MappingRef);
        Assert.AreEqual(2, product.Children.Count);
        Assert.AreEqual(InkMappingType.Identity, product.Children[0].Type);
        Assert.AreEqual(InkMappingType.Unknown, product.Children[1].Type);
        Assert.AreSame(product.Children[1], document.Find<InkMapping>("p2"));

        InkMapping formula = document.Find<InkMapping>("mml")!;
        Assert.AreEqual(InkMappingType.MathMl, formula.Type);
        Assert.AreEqual(new InkBind(null, "X", null, "x"), formula.Binds[0]);
        var math = XElement.Parse(formula.MathMl!);
        Assert.AreEqual(XName.Get("math", "http://www.w3.org/1998/Math/MathML"), math.Name);
        Assert.AreEqual("x", math.Elements().Single().Value);
    }

    [TestMethod]
    public void ChannelMapping_IsReadWithTheChannel()
    {
        InkDocument document = ReadValid(Wrap("<traceFormat xml:id=\"tf\"><channel name=\"X\"><mapping type=\"identity\"/></channel><channel name=\"Y\"/></traceFormat>"));

        InkTraceFormat format = document.Find<InkTraceFormat>("tf")!;
        Assert.AreEqual(InkMappingType.Identity, format.Channels[0].Mapping!.Type);
        Assert.IsNull(format.Channels[1].Mapping);
    }

    // ---- brushes

    [TestMethod]
    public void Brush_RefinesTheBrushItNames_AndOwnPropertiesReplaceInPlace()
    {
        InkDocument document = ReadValid(Wrap(
            "<definitions>"
            + "<brush xml:id=\"b2\" brushRef=\"#b1\"><brushProperty name=\"color\" value=\"#00FF00\"/><brushProperty name=\"tip\" value=\"rectangle\"/></brush>"
            + "<brush xml:id=\"b1\"><brushProperty name=\"width\" value=\"1\" units=\"cm\"/><brushProperty name=\"color\" value=\"#FF0000\"/></brush>"
            + "<brush xml:id=\"b0\" brushRef=\"#DefaultBrush\"/>"
            + "</definitions>"));

        InkBrushDefinition b2 = document.Find<InkBrushDefinition>("b2")!;
        Assert.AreEqual("#b1", b2.BrushRef);
        AssertSeq("color tip", b2.Properties.Select(p => p.Name));
        AssertSeq("width color tip", b2.EffectiveProperties.Select(p => p.Name));
        Assert.AreEqual("#00FF00", b2.FindProperty("color")!.Value);
        Assert.AreEqual("rectangle", b2.FindProperty("tip")!.Value);
        Assert.AreEqual(1d, b2.FindProperty("width")!.NumericValue);
        Assert.IsNull(b2.FindProperty("Width"), "property names are case sensitive");
        Assert.HasCount(0, document.Find<InkBrushDefinition>("b0")!.EffectiveProperties);
        AssertSeq("b2 b1 b0", document.Brushes.Select(b => b.Id));
        Assert.AreEqual(0, document.UnresolvedReferences);
    }

    [TestMethod]
    public void Brush_KeepsAnnotationsAndUnknownChildren()
    {
        InkDocument document = ReadValid(Wrap(
            "<brush xml:id=\"b\">"
            + "<brushProperty name=\"width\" value=\"2\"><annotation type=\"note\">thin</annotation></brushProperty>"
            + "<annotation type=\"label\" encoding=\"en\">Red pen</annotation>"
            + "<annotationXML type=\"meta\" href=\"http://example.test/x\"/>"
            + "<x:effect xmlns:x=\"urn:test\" kind=\"galaxy\"/>"
            + "</brush>"));

        InkBrushDefinition brush = document.Find<InkBrushDefinition>("b")!;
        InkAnnotation onProperty = brush.Properties[0].Annotations.Single();
        Assert.AreEqual(InkAnnotationKind.Text, onProperty.Kind);
        Assert.AreEqual("note", onProperty.Type);
        Assert.AreEqual("thin", onProperty.Content);
        Assert.HasCount(2, brush.Annotations);
        Assert.AreEqual("label", brush.Annotations[0].Type);
        Assert.AreEqual("en", brush.Annotations[0].Encoding);
        Assert.AreEqual("Red pen", brush.Annotations[0].Content);
        Assert.AreEqual(InkAnnotationKind.Xml, brush.Annotations[1].Kind);
        Assert.AreEqual("http://example.test/x", brush.Annotations[1].Href);
        Assert.AreEqual(string.Empty, brush.Annotations[1].Content);
        InkUnknownElement unknown = brush.Other.Single();
        Assert.AreEqual("urn:test", unknown.NamespaceUri);
        Assert.AreEqual("effect", unknown.LocalName);
        Assert.AreEqual("galaxy", (string?)XElement.Parse(unknown.Xml).Attribute("kind"));
    }

    // ---- contexts

    private const string ContextDocument =
        "<definitions>"
        + "<brush xml:id=\"bA\"><brushProperty name=\"width\" value=\"1\"/></brush>"
        + "<brush xml:id=\"bB\"><brushProperty name=\"width\" value=\"2\"/></brush>"
        + "<brush xml:id=\"bC\"><brushProperty name=\"width\" value=\"3\"/></brush>"
        + "<traceFormat xml:id=\"tfXYF\"><channel name=\"X\"/><channel name=\"Y\"/><channel name=\"F\"/></traceFormat>"
        + "<context xml:id=\"base\" brushRef=\"#bA\" traceFormatRef=\"#tfXYF\"/>"
        + "<context xml:id=\"derived\" contextRef=\"#base\" brushRef=\"#bB\"/>"
        + "<context xml:id=\"inline\" contextRef=\"#base\" brushRef=\"#bB\"><brush xml:id=\"bI\"><brushProperty name=\"width\" value=\"9\"/></brush></context>"
        + "</definitions>"
        + "<trace xml:id=\"t0\">1 2</trace>"
        + "<brush xml:id=\"bTop\"><brushProperty name=\"width\" value=\"7\"/></brush>"
        + "<trace xml:id=\"t1\">1 2</trace>"
        + "<context xml:id=\"topCtx\" contextRef=\"#base\"/>"
        + "<trace xml:id=\"t2\">1 2</trace>"
        + "<context xml:id=\"partial\" canvasRef=\"#DefaultCanvas\"/>"
        + "<trace xml:id=\"t3\">1</trace>"
        + "<traceGroup contextRef=\"#derived\" brushRef=\"#bC\">"
        + "<trace xml:id=\"t4\"/><trace xml:id=\"t5\" brushRef=\"#bA\"/><trace xml:id=\"t6\" contextRef=\"#inline\"/>"
        + "</traceGroup>"
        + "<traceGroup contextRef=\"#derived\"><trace xml:id=\"t7\"/><traceGroup><trace xml:id=\"t8\"/></traceGroup></traceGroup>";

    [TestMethod]
    public void Context_TracesWithoutReferencesUseTheDefaultContext()
    {
        InkDocument document = ReadValid(Wrap(ContextDocument));

        InkTraceElement t0 = Trace(document, "t0");
        Assert.AreSame(InkContext.Default, t0.Context);
        Assert.AreSame(InkBrushDefinition.Default, t0.Brush);
        Assert.AreSame(InkTraceFormat.Default, t0.Context.EffectiveTraceFormat);
        Assert.AreEqual("DefaultBrush", t0.Brush.Id);
        Assert.HasCount(0, t0.Brush.EffectiveProperties);
    }

    [TestMethod]
    public void Context_ATopLevelBrushReplacesTheBrushOfTheCurrentContextForWhatFollows()
    {
        InkDocument document = ReadValid(Wrap(ContextDocument));

        InkTraceElement t1 = Trace(document, "t1");
        Assert.AreEqual(7d, Width(t1.Brush));
        Assert.AreEqual("bTop", t1.Brush.Id);
        Assert.IsNull(t1.Context.Id, "the context the brush made has no identifier");
        Assert.AreSame(InkTraceFormat.Default, t1.Context.EffectiveTraceFormat);
    }

    [TestMethod]
    public void Context_ATopLevelContextBecomesCurrent_AndItsContextRefBeatsTheCurrentContext()
    {
        InkDocument document = ReadValid(Wrap(ContextDocument));

        InkTraceElement t2 = Trace(document, "t2");
        Assert.AreEqual("topCtx", t2.Context.Id);
        Assert.AreEqual(1d, Width(t2.Brush), "bA from base, not bTop from the current context");
        Assert.AreEqual(3, t2.Context.EffectiveTraceFormat.Channels.Count);

        // A context that says little falls back on the context that was current where it stood.
        InkTraceElement t3 = Trace(document, "t3");
        Assert.AreEqual("partial", t3.Context.Id);
        Assert.AreEqual(1d, Width(t3.Brush));
        Assert.AreEqual(3, t3.Context.EffectiveTraceFormat.Channels.Count);
    }

    [TestMethod]
    public void Context_ChildBeatsSpecificReferenceBeatsContextRef()
    {
        InkDocument document = ReadValid(Wrap(ContextDocument));

        Assert.AreEqual(1d, Width(document.Find<InkContext>("base")!.EffectiveBrush));
        InkContext derived = document.Find<InkContext>("derived")!;
        Assert.AreEqual(2d, Width(derived.EffectiveBrush), "brushRef beats contextRef");
        Assert.AreEqual(3, derived.EffectiveTraceFormat.Channels.Count, "what the context does not say comes from contextRef");
        InkContext inline = document.Find<InkContext>("inline")!;
        Assert.AreEqual(9d, Width(inline.EffectiveBrush), "a brush child beats brushRef");
        Assert.AreEqual("bI", inline.EffectiveBrush.Id);
        Assert.AreSame(inline.Brush, document.Find<InkBrushDefinition>("bI"));
    }

    [TestMethod]
    public void Context_TracesInGroupsInheritContextAndBrush()
    {
        InkDocument document = ReadValid(Wrap(ContextDocument));

        InkTraceElement t4 = Trace(document, "t4");
        Assert.AreEqual("derived", t4.Context.Id);
        Assert.AreEqual(3d, Width(t4.Brush), "the group's brushRef");
        Assert.AreEqual(1d, Width(Trace(document, "t5").Brush), "the trace's own brushRef beats the group's");
        InkTraceElement t6 = Trace(document, "t6");
        Assert.AreEqual("inline", t6.Context.Id, "the trace's own contextRef beats the group's");
        Assert.AreEqual(3d, Width(t6.Brush), "the group's explicit brush still applies");

        InkTraceElement t7 = Trace(document, "t7");
        Assert.AreEqual("derived", t7.Context.Id);
        Assert.AreEqual(2d, Width(t7.Brush), "no brushRef in the group: the brush of its context");
        InkTraceElement t8 = Trace(document, "t8");
        Assert.AreEqual("derived", t8.Context.Id, "a nested group inherits from the enclosing one");
        Assert.AreEqual(2d, Width(t8.Brush));

        AssertSeq("t0 t1 t2 t3 t4 t5 t6 t7 t8", document.Traces.Select(t => t.Id));
        Assert.AreEqual(0, document.UnresolvedReferences);
    }

    [TestMethod]
    public void Context_ReferencesMayNameElementsThatComeLater()
    {
        InkDocument document = ReadValid(Wrap(
            "<trace xml:id=\"t\" contextRef=\"#late\" brushRef=\"#lateBrush\">1 2</trace>"
            + "<context xml:id=\"late\" brushRef=\"#lateBrush\" traceFormatRef=\"#lateFormat\"/>"
            + "<brush xml:id=\"lateBrush\"><brushProperty name=\"width\" value=\"4\"/></brush>"
            + "<traceFormat xml:id=\"lateFormat\"><channel name=\"X\"/></traceFormat>"));

        InkTraceElement trace = Trace(document, "t");
        Assert.AreEqual("late", trace.Context.Id);
        Assert.AreEqual(4d, Width(trace.Brush));
        Assert.AreEqual(1, trace.Context.EffectiveTraceFormat.Channels.Count);
        Assert.AreEqual(0, document.UnresolvedReferences);
    }

    [TestMethod]
    public void References_ThatNameNothingFallBackToTheDefaultsAndAreCounted()
    {
        InkDocument document = ReadValid(Wrap("<definitions><brush xml:id=\"b\"/></definitions><trace xml:id=\"t\" contextRef=\"#nope\" brushRef=\"b\">1 2</trace>"));

        InkTraceElement trace = Trace(document, "t");
        Assert.AreSame(InkContext.Default, trace.Context);
        Assert.AreSame(InkBrushDefinition.Default, trace.Brush);
        Assert.AreEqual(2, document.UnresolvedReferences, "#nope names nothing and b is not of the form #id");
    }

    [TestMethod]
    public void References_OfAnotherKindAreUnresolved()
    {
        InkDocument document = ReadValid(Wrap("<definitions><brush xml:id=\"b\"/></definitions><trace xml:id=\"t\" contextRef=\"#b\">1</trace>"));

        Assert.AreSame(InkContext.Default, Trace(document, "t").Context);
        Assert.AreEqual(1, document.UnresolvedReferences);
    }

    [TestMethod]
    public void References_ThatMakeCyclesAreBrokenAndCounted()
    {
        InkDocument document = ReadValid(Wrap(
            "<definitions>"
            + "<brush xml:id=\"ba\" brushRef=\"#bb\"><brushProperty name=\"width\" value=\"1\"/></brush>"
            + "<brush xml:id=\"bb\" brushRef=\"#ba\"><brushProperty name=\"width\" value=\"2\"/></brush>"
            + "<context xml:id=\"ca\" contextRef=\"#cb\"/><context xml:id=\"cb\" contextRef=\"#ca\" brushRef=\"#bb\"/>"
            + "<context xml:id=\"self\" contextRef=\"#self\"/>"
            + "</definitions><trace xml:id=\"t\" contextRef=\"#ca\">1</trace>"));

        Assert.IsGreaterThanOrEqualTo(3, document.UnresolvedReferences);
        Assert.AreEqual(2d, Width(document.Find<InkContext>("cb")!.EffectiveBrush));
        Assert.IsNotNull(document.Find<InkBrushDefinition>("ba")!.FindProperty("width"));
        Assert.AreEqual("ca", Trace(document, "t").Context.Id);
    }

    [TestMethod]
    public void DuplicateIds_TheFirstElementIsTheOneAReferenceNames()
    {
        InkDocument document = ReadValid(Wrap(
            "<brush xml:id=\"dup\"><brushProperty name=\"width\" value=\"1\"/></brush>"
            + "<brush xml:id=\"dup\"><brushProperty name=\"width\" value=\"2\"/></brush>"
            + "<trace contextRef=\"#x\" brushRef=\"#dup\">1</trace>"));

        Assert.AreEqual(1d, Width(document.Traces[0].Brush));
        Assert.HasCount(2, document.Brushes);
    }

    [TestMethod]
    public void ContextChildren_AreAllRead_AndASecondOneIsKeptAsUnknown()
    {
        InkDocument document = ReadValid(Wrap(
            "<context xml:id=\"c\" inkSourceRef=\"#srcRef\" timestampRef=\"#tsRef\" canvasTransformRef=\"#ctRef\">"
            + "<canvas xml:id=\"cv\"/><canvas xml:id=\"cv2\"/>"
            + "<canvasTransform xml:id=\"ct\"/><traceFormat xml:id=\"tf\"><channel name=\"X\"/></traceFormat>"
            + "<inkSource xml:id=\"src\" manufacturer=\"Acme\" model=\"P1\" serialNo=\"42\" specificationRef=\"#spec\" description=\"a pen\">"
            + "<traceFormat><channel name=\"X\"/></traceFormat><sampleRate uniform=\"true\" value=\"133\"/><latency value=\"10\"/>"
            + "<channelProperties><channelProperty channel=\"X\" name=\"resolution\" value=\"abc\"/></channelProperties></inkSource>"
            + "<brush xml:id=\"br\"/>"
            + "<timestamp xml:id=\"ts\" time=\"1714557600000\" timeOffset=\"5.5\" timestampRef=\"#other\"/>"
            + "</context>"
            + "<inkSource xml:id=\"srcRef\"/><timestamp xml:id=\"tsRef\"/><canvasTransform xml:id=\"ctRef\"/>"
            + "<trace contextRef=\"#c\">1 2</trace>"));

        InkContext context = document.Find<InkContext>("c")!;
        Assert.AreEqual("#srcRef", context.InkSourceRef);
        Assert.AreEqual("#tsRef", context.TimestampRef);
        Assert.AreEqual("#ctRef", context.CanvasTransformRef);
        Assert.AreEqual("cv", context.Canvas!.Id);
        Assert.AreEqual("ct", context.CanvasTransform!.Id);
        Assert.AreEqual("tf", context.TraceFormat!.Id);
        Assert.AreEqual("br", context.Brush!.Id);
        InkSource source = context.InkSource!;
        Assert.AreEqual("Acme", source.Manufacturer);
        Assert.AreEqual("P1", source.Model);
        Assert.AreEqual("42", source.SerialNo);
        Assert.AreEqual("#spec", source.SpecificationRef);
        Assert.AreEqual("a pen", source.Description);
        Assert.AreEqual(2, source.Other.Count);
        Assert.AreEqual("sampleRate", source.Other[0].LocalName);
        Assert.AreEqual("latency", source.Other[1].LocalName);
        Assert.AreEqual(Ns, source.Other[0].NamespaceUri);
        Assert.AreEqual("133", (string?)XElement.Parse(source.Other[0].Xml).Attribute("value"));
        InkChannelProperty property = source.ChannelProperties.Single();
        Assert.AreEqual("abc", property.Value);
        Assert.IsNull(property.NumericValue);
        InkTimestamp timestamp = context.Timestamp!;
        Assert.AreEqual(1714557600000d, timestamp.Time);
        Assert.AreEqual(5.5, timestamp.TimeOffset);
        Assert.AreEqual("#other", timestamp.TimestampRef);
        Assert.IsNull(document.Find<InkTimestamp>("tsRef")!.Time);
        Assert.AreEqual(0d, document.Find<InkTimestamp>("tsRef")!.TimeOffset);

        // Children win over references.
        Assert.AreSame(context.InkSource, context.EffectiveInkSource);
        Assert.AreSame(context.CanvasTransform, context.EffectiveCanvasTransform);
        Assert.AreSame(context.Timestamp, context.EffectiveTimestamp);
        Assert.AreEqual("cv", context.EffectiveCanvas.Id);

        // The second canvas is not a member of the content model: kept as written.
        InkUnknownElement extra = context.Other.Single();
        Assert.AreEqual("canvas", extra.LocalName);
        Assert.AreEqual("cv2", (string?)XElement.Parse(extra.Xml).Attribute(XName.Get("id", "http://www.w3.org/XML/1998/namespace")));
        Assert.IsNull(document.Find<InkCanvas>("cv2"));
    }

    // ---- traces and groups

    [TestMethod]
    public void Trace_ReadsItsAttributes_AndReadsBadNumbersAsAbsent()
    {
        InkDocument document = ReadValid(Wrap(
            "<trace xml:id=\"a\" type=\"penUp\" continuation=\"middle\" priorRef=\"#z\" timeOffset=\" 12.5 \" duration=\"bad\">1 2</trace>"
            + "<trace xml:id=\"b\" type=\"indeterminate\" continuation=\"begin\" timeOffset=\"-3\" duration=\"1e2\"/>"
            + "<trace xml:id=\"c\" type=\"other\" continuation=\"end\"/>"
            + "<trace xml:id=\"d\"/>"));

        InkTraceElement a = Trace(document, "a");
        Assert.AreEqual(InkTraceType.PenUp, a.Type);
        Assert.AreEqual(InkTraceContinuation.Middle, a.Continuation);
        Assert.AreEqual("#z", a.PriorRef);
        Assert.AreEqual(12.5, a.TimeOffset);
        Assert.IsNull(a.Duration);
        InkTraceElement b = Trace(document, "b");
        Assert.AreEqual(InkTraceType.Indeterminate, b.Type);
        Assert.AreEqual(InkTraceContinuation.Begin, b.Continuation);
        Assert.AreEqual(-3d, b.TimeOffset);
        Assert.AreEqual(100d, b.Duration);
        Assert.AreEqual(string.Empty, b.Data);
        Assert.AreEqual(InkTraceType.PenDown, Trace(document, "c").Type);
        Assert.AreEqual(InkTraceContinuation.End, Trace(document, "c").Continuation);
        InkTraceElement d = Trace(document, "d");
        Assert.AreEqual(InkTraceContinuation.None, d.Continuation);
        Assert.IsNull(d.TimeOffset);
        Assert.IsNull(d.Duration);
    }

    [TestMethod]
    public void Trace_DataIsTheTextAndCdataOfTheElementAsWritten()
    {
        InkDocument document = ReadValid(Wrap(
            "<trace xml:id=\"a\">1 2<![CDATA[, 3 4]]> </trace>"
            + "<trace xml:id=\"b\">5 6<x>ignored</x>, 7 8</trace>"
            + "<trace xml:id=\"c\">\n  !10 20 '1 2 &amp; &#x41;\n</trace>"));

        Assert.AreEqual("1 2, 3 4 ", Trace(document, "a").Data);
        Assert.AreEqual("5 6, 7 8", Trace(document, "b").Data);
        Assert.AreEqual("\n  !10 20 '1 2 & A\n", Trace(document, "c").Data);
    }

    [TestMethod]
    public void TracesInDefinitions_AreFoundByIdButAreNotDrawn()
    {
        InkDocument document = ReadValid(Wrap(
            "<definitions><trace xml:id=\"def\">1 2</trace><traceGroup xml:id=\"dg\"><trace xml:id=\"inDef\">3 4</trace></traceGroup></definitions>"
            + "<traceView xml:id=\"v\" traceDataRef=\"#def\" from=\"0\" to=\"1:2\"/><trace xml:id=\"shown\">5 6</trace>"));

        Assert.AreEqual("1 2", Trace(document, "def").Data);
        Assert.AreEqual("3 4", Trace(document, "inDef").Data);
        AssertSeq("shown", document.Traces.Select(t => t.Id));
        InkTraceView view = document.Find<InkTraceView>("v")!;
        Assert.AreEqual("#def", view.TraceDataRef);
        Assert.AreEqual("0", view.From);
        Assert.AreEqual("1:2", view.To);
        Assert.AreSame(InkContext.Default, Trace(document, "def").Context);
    }

    [TestMethod]
    public void NodesKeepDocumentOrder_AnnotationsAtTheTopLevelIncluded()
    {
        InkDocument document = ReadValid(Wrap(
            "<annotation type=\"title\">My ink</annotation><trace>1</trace><definitions/><annotationXML type=\"x\"><a xmlns=\"urn:a\"/></annotationXML><traceGroup/>"));

        AssertSeq("InkAnnotation InkTraceElement InkDefinitions InkAnnotation InkTraceGroup", document.Nodes.Select(n => n.GetType().Name));

        Assert.AreEqual("My ink", ((InkAnnotation)document.Nodes[0]).Content);
        Assert.HasCount(0, ((InkDefinitions)document.Nodes[2]).Items);
        var xml = (InkAnnotation)document.Nodes[3];
        Assert.AreEqual("x", xml.Type);
        Assert.AreEqual("urn:a", XElement.Parse("<w>" + xml.Content + "</w>").Elements().Single().Name.NamespaceName);
        Assert.HasCount(0, ((InkTraceGroup)document.Nodes[4]).Items);
    }

    // ---- unknown elements

    [TestMethod]
    public void UnknownElements_AreKeptAsWrittenInDocumentOrder()
    {
        InkDocument document = ReadValid(Wrap(
            "<m:settings xmlns:m=\"urn:msink\" a=\"1\"><m:inner>text</m:inner></m:settings>"
            + "<newThing x=\"y\"/>"
            + "<definitions><o:custom xmlns:o=\"urn:other\"/><brush xml:id=\"b\"/></definitions>"
            + "<traceGroup><o:note xmlns:o=\"urn:other\">n</o:note><context xml:id=\"notAllowed\"/></traceGroup>",
            " xmlns:p=\"urn:declared-on-root\""));

        Assert.AreEqual(4, document.Nodes.Count);
        var settings = (InkUnknownElement)document.Nodes[0];
        Assert.AreEqual("urn:msink", settings.NamespaceUri);
        Assert.AreEqual("settings", settings.LocalName);
        var settingsXml = XElement.Parse(settings.Xml);
        Assert.AreEqual("1", (string?)settingsXml.Attribute("a"));
        Assert.AreEqual("text", settingsXml.Element(XName.Get("inner", "urn:msink"))!.Value);
        CollectionAssert.Contains(settings.Namespaces.ToList(), new PreservedNamespace("p", "urn:declared-on-root"));
        CollectionAssert.Contains(settings.Namespaces.ToList(), new PreservedNamespace(string.Empty, Ns));

        var newThing = (InkUnknownElement)document.Nodes[1];
        Assert.AreEqual(Ns, newThing.NamespaceUri);
        Assert.AreEqual("newThing", newThing.LocalName);

        var definitions = (InkDefinitions)document.Nodes[2];
        Assert.IsInstanceOfType<InkUnknownElement>(definitions.Items[0]);
        Assert.IsInstanceOfType<InkBrushDefinition>(definitions.Items[1]);

        var group = (InkTraceGroup)document.Nodes[3];
        Assert.HasCount(2, group.Items);
        Assert.AreEqual("note", ((InkUnknownElement)group.Items[0]).LocalName);
        var notAllowed = (InkUnknownElement)group.Items[1];
        Assert.AreEqual("context", notAllowed.LocalName, "a context may not stand in a trace group");
        Assert.HasCount(0, document.Contexts);
        Assert.IsNull(document.Find<InkContext>("notAllowed"));
    }

    // ---- failure

    private static CollectingDiagnosticsSink AssertInvalid(string xml, InkMLLimits? limits = null)
    {
        (InkDocument? document, CollectingDiagnosticsSink sink) = Read(xml, limits);
        Assert.IsNull(document);
        Assert.AreEqual(1, sink.Diagnostics.Count(d => d.Code.Value == "PS1509"), "PS1509 is reported once");
        Assert.AreEqual(Part, sink.Diagnostics.First(d => d.Code.Value == "PS1509").Location!.PartName);
        return sink;
    }
    [TestMethod]
    public void MalformedXml_ReportsPs1509WithThePosition()
    {
        CollectingDiagnosticsSink sink = AssertInvalid("<ink xmlns=\"" + Ns + "\">\n<trace>1 2</oops>\n</ink>");

        Assert.AreEqual(2, sink.Diagnostics.Single(d => d.Code.Value == "PS1509").Location!.Line);
    }

    [TestMethod]
    public void TruncatedXml_ReportsPs1509()
    {
        _ = AssertInvalid("<ink xmlns=\"" + Ns + "\"><trace>1 2</trace>");
    }

    [TestMethod]
    public void RootThatIsNotInk_ReportsPs1509()
    {
        _ = AssertInvalid("<notInk xmlns=\"" + Ns + "\"/>");
        _ = AssertInvalid("<ink xmlns=\"urn:other\"/>");
        _ = AssertInvalid("<ink/>");
    }

    [TestMethod]
    public void DocumentTypeDeclaration_IsNotRead()
    {
        _ = AssertInvalid("<!DOCTYPE ink [<!ENTITY e \"x\">]><ink xmlns=\"" + Ns + "\"><trace>&e;</trace></ink>");
    }

    [TestMethod]
    public void EmptyInput_ReportsPs1509()
    {
        _ = AssertInvalid(string.Empty);
    }

    [TestMethod]
    public void MoreTracesThanTheLimit_ReportsPs1509_AndTracesAtTheLimitAreRead()
    {
        static string TraceList(int n)
        {
            return string.Concat(Enumerable.Repeat("<trace>1 2</trace>", n));
        }

        var limits = new InkMLLimits { MaxTraces = 3 };

        Assert.HasCount(3, ReadValid(Wrap(TraceList(3)), limits).Traces);
        _ = AssertInvalid(Wrap(TraceList(4)), limits);
        _ = AssertInvalid(Wrap("<traceGroup>" + TraceList(2) + "</traceGroup><definitions>" + TraceList(2) + "</definitions>"), limits);
    }

    [TestMethod]
    public void DefaultTraceLimit_Is100000()
    {
        Assert.AreEqual(100_000, InkMLLimits.Default.MaxTraces);
        Assert.AreEqual(InkMLLimits.DefaultMaxTraces, new InkMLLimits().MaxTraces);
    }

    [TestMethod]
    public void MoreNodesThanTheLimit_ReportsPs1509()
    {
        var limits = new InkMLLimits { MaxNodes = 5 };

        Assert.HasCount(2, ReadValid(Wrap("<trace/><trace/><annotation/><brush/><x:u xmlns:x=\"urn:x\"/>"), limits).Nodes.OfType<InkTraceElement>().ToList());
        _ = AssertInvalid(Wrap("<trace/><trace/><annotation/><brush/><x:u xmlns:x=\"urn:x\"/><trace/>"), limits);
    }

    [TestMethod]
    public void MoreChannelsThanTheLimit_ReportsPs1509()
    {
        var limits = new InkMLLimits { MaxChannelsPerTraceFormat = 2 };

        Assert.HasCount(2, ReadValid(Wrap("<traceFormat xml:id=\"t\"><channel name=\"X\"/><channel name=\"Y\"/></traceFormat>"), limits).Find<InkTraceFormat>("t")!.Channels);
        _ = AssertInvalid(Wrap("<traceFormat><channel name=\"X\"/><channel name=\"Y\"/><intermittentChannels><channel name=\"F\"/></intermittentChannels></traceFormat>"), limits);
    }

    [TestMethod]
    public void MoreMappingValuesThanTheLimit_ReportsPs1509()
    {
        var limits = new InkMLLimits { MaxMappingValues = 4 };

        Assert.IsNotNull(ReadValid(Wrap("<mapping xml:id=\"m\"><table>1 2, 3 4</table></mapping>"), limits).Find<InkMapping>("m")!.Table);
        _ = AssertInvalid(Wrap("<mapping><table>1 2, 3 4</table></mapping><mapping><affine>1 2 3</affine></mapping>"), limits);
    }

    [TestMethod]
    public void DeepNesting_BeyondTheXmlDepthLimit_ReportsPs1509AfterPs0511()
    {
        string nested = string.Concat(Enumerable.Repeat("<traceGroup>", 12)) + "<trace>1</trace>" + string.Concat(Enumerable.Repeat("</traceGroup>", 12));

        (InkDocument? document, CollectingDiagnosticsSink sink) = Read(Wrap(nested), resourceLimits: ResourceLimits.Server with { MaxXmlDepth = 6 });

        Assert.IsNull(document);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(1, sink.Diagnostics.Count(d => d.Code.Value == "PS1509"));
        Assert.IsNotNull(Read(Wrap(nested)).Document, "within the default depth limit the same document reads");
    }

    // An element with a prefix that XML reserves, where unknown elements are kept: in the document, a brush and a context (found by the inkml fuzz target).
    [TestMethod]
    [DataRow("<xmlns:x/>")]
    [DataRow("<definitions><brush><xmlns:x/></brush></definitions>")]
    [DataRow("<definitions><context><xmlns:x/></context></definitions>")]
    public void ElementWithTheXmlnsPrefix_ReportsPs1509(string body)
    {
        (InkDocument? document, CollectingDiagnosticsSink sink) = Read(Wrap(body));

        Assert.IsNull(document);
        Assert.AreEqual("PS1509", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void XmlPartOverItsByteLimit_ReportsPs1509()
    {
        string body = "<trace>" + new string('1', 5_000) + "</trace>";

        (InkDocument? document, CollectingDiagnosticsSink sink) = Read(Wrap(body), resourceLimits: ResourceLimits.Server with { MaxXmlPartBytes = 1_000 });

        Assert.IsNull(document);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(1, sink.Diagnostics.Count(d => d.Code.Value == "PS1509"));
    }

    [TestMethod]
    public void Read_RejectsNullArguments()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var stream = new MemoryStream();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => InkMLReader.Read(null!, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => InkMLReader.Read(stream, null!));
    }

    [TestMethod]
    public void Read_HonoursCancellation()
    {
        using var cts = new CancellationTokenSource();
        var sink = new CollectingDiagnosticsSink();
        string body = string.Concat(Enumerable.Repeat("<trace>1 2</trace>", 20_000));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cts.Token);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Wrap(body)));
        cts.Cancel();

        _ = Assert.Throws<OperationCanceledException>(() => InkMLReader.Read(stream, scope, Part));
    }

    [TestMethod]
    public void LargeDocument_Reads100000TracesWithinTheDefaultLimit()
    {
        string body = "<context xml:id=\"c\"/><brush xml:id=\"b\"/>" + string.Concat(Enumerable.Repeat("<trace contextRef=\"#c\" brushRef=\"#b\">1 2, 3 4</trace>", 100_000));

        InkDocument document = ReadValid(Wrap(body));

        Assert.HasCount(100_000, document.Traces);
        Assert.AreSame(document.Find<InkContext>("c"), document.Traces[99_999].Context);
    }
}
