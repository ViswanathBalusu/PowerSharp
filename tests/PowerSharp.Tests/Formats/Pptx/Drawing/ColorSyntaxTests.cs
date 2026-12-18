// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Drawing;

/// <summary>
/// Tests that the color reader decodes percentages with the value syntax of the package (<see cref="PptxReadContext.ValueSyntax"/>, T04.07.04, SR-CORE-041,
/// SR-CORE-070). The expected values are worked out from ECMA-376 Part 1 section 20.1.10.40 and ISO/IEC 29500-1 (Strict) section 20.1.10.40: Transitional writes an
/// integer count of 1/1,000 percent (<c>75000</c> is 75 percent), Strict writes the percent sign (<c>75%</c>), and both are 75,000 units of 1/100,000. The 1st edition of
/// ECMA-376 (2006) has integers only.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CORE-041")]
[Requirement("SR-CORE-070")]
public sealed class ColorSyntaxTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string Pml = "http://schemas.openxmlformats.org/presentationml/2006/main";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;

        public Harness(string color, ConformanceClass conformance)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Context = new PptxReadContext(_scope, conformance: conformance);

            // The namespace of the document follows the class, as the packages do; the reader presents the names as Transitional either way.
            string ns = conformance == ConformanceClass.Strict ? AStrict : A;
            string xml = "<a:root xmlns:a=\"" + ns + "\"><a:solidFill>" + color + "</a:solidFill></a:root>";
            Reader = Context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
            _ = Reader.Read();
            do
            {
                _ = Reader.Read();
            }
            while (Reader.NodeType != XmlNodeType.Element);

            Values = new PptxValueReader(Context, Reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxReadContext Context { get; }

        public PptxPartReader Reader { get; }

        public PptxValueReader Values { get; }

        public ColorSpec Read()
        {
            ColorSpec? spec = DrawingColorReader.ReadChoice(Reader, Values);
            Assert.IsNotNull(spec);
            return spec;
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static ColorSpec Read(string color, ConformanceClass conformance, out RecordingDiagnosticsSink sink)
    {
        using Harness h = new(color, conformance);
        ColorSpec spec = h.Read();
        sink = h.Sink;
        return spec;
    }

    // ---- the context carries the syntax -----------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(ConformanceClass.Transitional, OoxmlValueSyntax.Transitional)]
    [DataRow(ConformanceClass.Strict, OoxmlValueSyntax.Strict)]
    public void Context_CarriesTheValueSyntaxOfItsConformanceClass(ConformanceClass conformance, OoxmlValueSyntax syntax)
    {
        using Harness h = new("<a:srgbClr val=\"000000\"/>", conformance);
        Assert.AreEqual(syntax, h.Context.ValueSyntax);
        Assert.AreEqual(syntax, h.Values.Syntax);
    }

    [TestMethod]
    public void Context_ByDefaultIsTransitional()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        Assert.AreEqual(ConformanceClass.Transitional, context.Conformance);
        Assert.AreEqual(OoxmlValueSyntax.Transitional, context.ValueSyntax);
    }

    [TestMethod]
    public void Context_WithAClassThatIsNotDefined_IsRefused()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PptxReadContext(scope, conformance: (ConformanceClass)7));
    }

    // ---- the same color in each syntax ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SameColor_InTransitionalAndStrict_IsEqual()
    {
        ColorSpec transitional = Read("<a:srgbClr val=\"336699\"><a:lumMod val=\"75000\"/><a:alphaOff val=\"-12500\"/></a:srgbClr>", ConformanceClass.Transitional, out RecordingDiagnosticsSink sinkT);
        ColorSpec strict = Read("<a:srgbClr val=\"336699\"><a:lumMod val=\"75%\"/><a:alphaOff val=\"-12.5%\"/></a:srgbClr>", ConformanceClass.Strict, out RecordingDiagnosticsSink sinkS);

        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000), new ColorTransform(ColorTransformKind.AlphaOffset, -12_500) },
            transitional.Transforms.ToArray());
        Assert.AreEqual(transitional, strict);
        sinkT.AssertNone();
        sinkS.AssertNone();
    }

    [TestMethod]
    public void Transitional_ReadsTheIntegerFormAndAlsoThePercentSignForm()
    {
        ColorSpec integer = Read("<a:srgbClr val=\"FF0000\"><a:lumMod val=\"75000\"/></a:srgbClr>", ConformanceClass.Transitional, out RecordingDiagnosticsSink sinkInteger);
        ColorSpec percent = Read("<a:srgbClr val=\"FF0000\"><a:lumMod val=\"75%\"/></a:srgbClr>", ConformanceClass.Transitional, out RecordingDiagnosticsSink sinkPercent);
        Assert.AreEqual(75_000, integer.Transforms.Single().Value);
        Assert.AreEqual(integer, percent);
        sinkInteger.AssertNone();
        sinkPercent.AssertNone();
    }

    [TestMethod]
    public void Strict_ReadsThePercentSignFormWithoutANote()
    {
        ColorSpec spec = Read("<a:scrgbClr r=\"100%\" g=\"50%\" b=\"0%\"><a:tint val=\"40%\"/></a:scrgbClr>", ConformanceClass.Strict, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(ColorKind.ScRgb, spec.Kind);
        Assert.AreEqual(100_000, spec.ScRgb.R.Units);
        Assert.AreEqual(50_000, spec.ScRgb.G.Units);
        Assert.AreEqual(0, spec.ScRgb.B.Units);
        Assert.AreEqual(40_000, spec.Transforms.Single().Value);
        sink.AssertNone();
    }

    // ---- integers in a Strict package are non-canonical (PS0412) ----------------------------------------------------------------------

    [TestMethod]
    public void Strict_ReadsIntegerValuesAndNotesThemAsNonCanonical()
    {
        using Harness h = new("<a:scrgbClr r=\"100000\" g=\"50000\" b=\"0\"><a:tint val=\"40000\"/><a:tint val=\"20000\"/></a:scrgbClr>", ConformanceClass.Strict);
        ColorSpec spec = h.Read();

        // The values are those of the integer form, so the same as the Transitional file would give.
        Assert.AreEqual(100_000, spec.ScRgb.R.Units);
        Assert.AreEqual(50_000, spec.ScRgb.G.Units);
        Assert.AreEqual(0, spec.ScRgb.B.Units);
        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.Tint, 40_000), new ColorTransform(ColorTransformKind.Tint, 20_000) },
            spec.Transforms.ToArray());

        // One note for each attribute name in the part (FR-DIA-042): r, g, b and val.
        h.Sink.AssertCount("PS0412", 4);
        h.Sink.AssertCount(4);
        Assert.AreEqual(
            DiagnosticSeverity.Info,
            h.Sink.With("PS0412")[0].Severity);
        Assert.AreEqual(SlidePart, h.Sink.With("PS0412")[0].Location!.PartName);
    }

    [TestMethod]
    public void Strict_IntegerNote_NamesTheElementAndAttribute()
    {
        using Harness h = new("<a:srgbClr val=\"336699\"><a:lumMod val=\"75000\"/></a:srgbClr>", ConformanceClass.Strict);
        _ = h.Read();
        Diagnostic note = h.Sink.Only("PS0412");
        Assert.AreEqual("a:root/a:solidFill/a:srgbClr/a:lumMod/@val", note.Location!.XmlPath);
    }

    [TestMethod]
    public void Strict_ReadsHslAndEveryTransformFamilyWithTheStrictSyntax()
    {
        // Percentages of the hsl color and of the transforms of the percentage types; angles have no percent form.
        using Harness h = new(
            "<a:hslClr hue=\"600000\" sat=\"50%\" lum=\"25000\"><a:alpha val=\"80%\"/><a:alphaOff val=\"-10%\"/><a:alphaMod val=\"120%\"/><a:hue val=\"5400000\"/><a:satMod val=\"90000\"/></a:hslClr>",
            ConformanceClass.Strict);
        ColorSpec spec = h.Read();
        Assert.AreEqual(50_000, spec.Hsl.Saturation.Units);
        Assert.AreEqual(25_000, spec.Hsl.Luminance.Units);
        CollectionAssert.AreEqual(
            new[]
            {
                new ColorTransform(ColorTransformKind.Alpha, 80_000),
                new ColorTransform(ColorTransformKind.AlphaOffset, -10_000),
                new ColorTransform(ColorTransformKind.AlphaModulation, 120_000),
                new ColorTransform(ColorTransformKind.Hue, 5_400_000),
                new ColorTransform(ColorTransformKind.SaturationModulation, 90_000),
            },
            spec.Transforms.ToArray());

        // The integers are the lum of the color (25000) and the val of a:satMod; a:hue is an angle and a:alpha, a:alphaOff and a:alphaMod have the percent sign.
        // The note is once per attribute name: lum and val.
        h.Sink.AssertCount("PS0412", 2);
    }

    // ---- the 1st edition reads as Transitional ----------------------------------------------------------------------------------------

    [TestMethod]
    public void FirstEditionPackage_IsDetectedAsTransitionalAndReadWithTheTransitionalSyntax()
    {
        // ECMA-376 1st edition (2006) has the namespaces of the Transitional class of the later editions and no conformance attribute (FR-PKG-308), so detection
        // gives Transitional; its percentages are integers and its preset color tokens are a subset of the 2016 enumeration.
        OoxmlConformance detected = ConformanceDetector.Classify(Pml, null);
        Assert.AreEqual(OoxmlConformance.Transitional, detected);
        ConformanceClass conformance = ConformanceDetector.ToClass(detected);

        ColorSpec spec = Read(
            "<a:prstClr val=\"darkBlue\"><a:lumMod val=\"75000\"/><a:alpha val=\"50000\"/></a:prstClr>",
            conformance,
            out RecordingDiagnosticsSink sink);
        Assert.AreEqual(ColorKind.Preset, spec.Kind);
        Assert.AreEqual(PresetColor.DarkBlue, spec.Preset);
        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000), new ColorTransform(ColorTransformKind.Alpha, 50_000) },
            spec.Transforms.ToArray());
        sink.AssertNone();
    }

    [TestMethod]
    public void FirstEditionClassToWrite_IsReadWithTheTransitionalSyntax()
    {
        // Ecma376First is a class to write, not one that is detected; its values are those of the Transitional syntax.
        ConformanceClass conformance = ConformanceDetector.ToClass(OoxmlConformance.Ecma376First);
        using Harness h = new("<a:srgbClr val=\"FF0000\"><a:satMod val=\"150000\"/></a:srgbClr>", conformance);
        Assert.AreEqual(OoxmlValueSyntax.Transitional, h.Context.ValueSyntax);
        Assert.AreEqual(150_000, h.Read().Transforms.Single().Value);
        h.Sink.AssertNone();
    }
}
