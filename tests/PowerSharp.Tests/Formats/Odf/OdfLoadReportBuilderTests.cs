// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of <see cref="OdfLoadReportBuilder"/> (T23.18.05, FR-ODP-417, IR-ODP-004): every approximation of a load is an entry of
/// <see cref="Presentation.LoadReport"/> with its code, its feature and the reference of the element, whatever number of elements has it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-417")]
[Requirement("IR-ODP-004")]
public sealed class OdfLoadReportBuilderTests
{
    private const string Box = " svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"3cm\"";
    private const string Paragraph = "<text:p>text</text:p>";

    private static Presentation Load(string shapes, string automatic = "", string styles = "")
    {
        return Presentation.Load(new MemoryStream(OdpPresentationLoaderTests.Package(shapes, automatic, styles)));
    }

    private static string Graphic(string name, string properties)
    {
        return "<style:style style:name=\"" + name + "\" style:family=\"graphic\"><style:graphic-properties " + properties + "/></style:style>";
    }

    [TestMethod]
    [DataRow("<draw:measure svg:x1=\"1cm\" svg:y1=\"1cm\" svg:x2=\"5cm\" svg:y2=\"1cm\"/>", "", "", "PS2331", "shape.measure", ConversionLossKind.Flattened, DisplayName = "measure")]
    [DataRow("<draw:caption" + Box + " draw:style-name=\"s\" draw:caption-point-x=\"-1cm\" draw:caption-point-y=\"5cm\">" + Paragraph + "</draw:caption>", "draw:caption-type=\"angled-line\"", "", "PS2331", "shape.caption", ConversionLossKind.Flattened, DisplayName = "caption")]
    [DataRow("<draw:rect" + Box + " draw:style-name=\"s\"/>", "draw:fill=\"hatch\" draw:fill-hatch-name=\"h\"", "<draw:hatch draw:name=\"h\" draw:style=\"double\" draw:color=\"#ff0000\" draw:distance=\"1mm\"/>", "PS2315", "fill.hatch", ConversionLossKind.Approximated, DisplayName = "hatch")]
    [DataRow("<draw:rect draw:transform=\"skewX(0.3) translate(2cm 2cm)\" svg:width=\"4cm\" svg:height=\"3cm\"/>", "", "", "PS2317", "shape.skew", ConversionLossKind.Dropped, DisplayName = "skew")]
    [DataRow("<dr3d:scene" + Box + "/>", "", "", "PS2330", "shape.scene3d", ConversionLossKind.Approximated, DisplayName = "scene")]
    [DataRow("<draw:control" + Box + " draw:control=\"c1\"/>", "", "", "PS2332", "shape.control", ConversionLossKind.Approximated, DisplayName = "control")]
    [DataRow("<draw:rect" + Box + " draw:style-name=\"s\"/>", "draw:fill=\"gradient\" draw:fill-gradient-name=\"g\" draw:gradient-step-count=\"4\"", "<draw:gradient draw:name=\"g\" draw:style=\"ellipsoid\" draw:start-color=\"#ff0000\" draw:end-color=\"#0000ff\" draw:angle=\"300\"/>", "PS2314", "fill.gradient", ConversionLossKind.Approximated, DisplayName = "stepped gradient")]
    [DataRow("<draw:custom-shape" + Box + "><draw:enhanced-geometry svg:viewBox=\"0 0 100 100\" draw:type=\"non-primitive\" draw:path-stretchpoint-x=\"50\" draw:enhanced-path=\"M 0 0 L 100 0 100 100 0 100 Z N\"/></draw:custom-shape>", "", "", "PS2339", "shape.stretch", ConversionLossKind.Approximated, DisplayName = "stretch points")]
    [DataRow("<draw:custom-shape" + Box + ">" + Paragraph + "<draw:enhanced-geometry svg:viewBox=\"0 0 21600 21600\" draw:type=\"fontwork-plain-text\" draw:text-path=\"true\" draw:text-path-mode=\"path\" draw:enhanced-path=\"M 0 0 L 21600 0 N M 0 21600 L 21600 21600 N\"/></draw:custom-shape>", "", "", "PS2325", "fontwork.mode", ConversionLossKind.Approximated, DisplayName = "fontwork mode")]
    [DataRow("<draw:line svg:x1=\"1cm\" svg:y1=\"1cm\" svg:x2=\"5cm\" svg:y2=\"1cm\">" + Paragraph + "</draw:line>", "", "", "PS2325", "line.text", ConversionLossKind.Approximated, DisplayName = "text of a line")]
    public void Load_ApproximatedFeature_IsReportedWithTheShape(string shape, string graphic, string styles, string code, string feature, ConversionLossKind kind)
    {
        using Presentation presentation = Load(shape, graphic.Length > 0 ? Graphic("s", graphic) : string.Empty, styles);

        ConversionReport report = presentation.LoadReport.Conversion!;
        Assert.AreEqual(DocumentFormat.Odp, report.SourceFormat);
        ConversionLoss loss = report.Losses.Single(loss => loss.Code == code);
        Assert.AreEqual(feature, loss.Feature);
        Assert.AreEqual(kind, loss.Kind);
        Shape expected = presentation.Slides[0].Shapes.Shapes[0];
        Assert.AreEqual(PowerSharp.AgentInterface.ElementRef.Of(expected), loss.Target);
        Assert.IsNotEmpty(loss.Action);
    }

    [TestMethod]
    public void Load_FeatureOfSeveralShapes_IsCountedAndNamesTheFirst()
    {
        const string Measure = "<draw:measure svg:x1=\"1cm\" svg:y1=\"1cm\" svg:x2=\"5cm\" svg:y2=\"1cm\"/>";
        using Presentation presentation = Load(Measure + "<draw:rect" + Box + "/>" + Measure);

        ConversionLoss loss = presentation.LoadReport.Conversion!.Losses.Single(static loss => loss.Code == "PS2331");
        Assert.AreEqual(2, loss.Occurrences);
        Assert.AreEqual(PowerSharp.AgentInterface.ElementRef.Of(presentation.Slides[0].Shapes.Shapes[0]), loss.Target);
    }

    [TestMethod]
    public void Load_ShapeInAGroup_IsNamedItself()
    {
        using Presentation presentation = Load("<draw:g><draw:rect" + Box + "/><dr3d:scene" + Box + "/></draw:g>");

        ConversionLoss loss = presentation.LoadReport.Conversion!.Losses.Single(static loss => loss.Code == "PS2330");
        var group = (GroupShape)presentation.Slides[0].Shapes.Shapes[0];
        Assert.AreEqual(PowerSharp.AgentInterface.ElementRef.Of(group.Shapes[1]), loss.Target);
    }

    [TestMethod]
    public void Load_TransitionThatIsNotKnown_IsReportedWithTheSlide()
    {
        using Presentation presentation = Load(string.Empty);
        Assert.IsEmpty(presentation.LoadReport.Conversion!.Losses);

        byte[] package = OdpPresentationLoaderTests.Package(automatic: "<style:style style:name=\"dp\" style:family=\"drawing-page\"><style:drawing-page-properties smil:type=\"nonsense\" smil:subtype=\"none\"/></style:style>");
        package = Replace(package, "draw:name=\"First\"", "draw:name=\"First\" draw:style-name=\"dp\"");
        using var second = Presentation.Load(new MemoryStream(package));

        ConversionLoss loss = second.LoadReport.Conversion!.Losses.Single(static loss => loss.Code == "PS2323");
        Assert.AreEqual(PowerSharp.AgentInterface.ElementRef.Of(second.Slides[0]), loss.Target);
    }

    [TestMethod]
    public void Load_ChartWithoutAReader_IsReportedAsAPicture()
    {
        byte[] package = OdpPresentationLoaderTests.Package(
            shapes: Media.OdfPackageRun.Frame("<draw:object xlink:href=\"./Object 1\"/>"),
            files: [("Object 1/", [], "application/vnd.oasis.opendocument.chart"), ("Object 1/content.xml", "<x/>"u8.ToArray(), "text/xml")]);
        using var presentation = Presentation.Load(new MemoryStream(package));

        ConversionLoss loss = presentation.LoadReport.Conversion!.Losses.Single(static loss => loss.Code == "PS2318");
        Assert.AreEqual(LossSeverity.Major, loss.Severity);
    }

    private static byte[] Replace(byte[] package, string from, string to)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            System.IO.Compression.ZipArchiveEntry entry = archive.GetEntry("content.xml")!;
            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("content.xml").Open());
            writer.Write(text.Replace(from, to, StringComparison.Ordinal));
        }

        return stream.ToArray();
    }
}
