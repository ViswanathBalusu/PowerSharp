// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>A deck whose first slide shows a chart, written by hand from ECMA-376 part 1 clause 21.2 and [MS-ODRAWXML].</summary>
internal sealed class ChartDeck
{
    public const string C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    public const string C14 = "http://schemas.microsoft.com/office/drawing/2007/8/2/chart";
    public const string Cx = "http://schemas.microsoft.com/office/drawing/2014/chartex";
    public const string Cx1 = "http://schemas.microsoft.com/office/drawing/2015/9/8/chartex";
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    public const string ChartType = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";
    public const string ChartExType = "application/vnd.ms-office.chartex+xml";
    public const string ChartExRelationship = "http://schemas.microsoft.com/office/2014/relationships/chartEx";
    public const string Bounds = "<p:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></p:xfrm>";

    /// <summary>A category axis 1 and a value axis 2 that cross each other.</summary>
    public const string Axes = "<c:catAx><c:axId val=\"1\"/><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:catAx><c:valAx><c:axId val=\"2\"/><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx>";
    public const string AxisIds = "<c:axId val=\"1\"/><c:axId val=\"2\"/>";
    public const string Series = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/></c:ser>";

    private readonly CollectingDiagnosticsSink _sink = new();

    /// <summary>Gets or sets the content of <c>c:plotArea</c>.</summary>
    public string PlotArea { get; set; } = "<c:layout/><c:barChart><c:barDir val=\"col\"/>" + Series + AxisIds + "</c:barChart>" + Axes;

    /// <summary>Gets or sets the content of <c>c:chartSpace</c>, or <see langword="null"/> for a chart with <see cref="PlotArea"/>.</summary>
    public string? Space { get; set; }

    /// <summary>Gets or sets the whole chart part.</summary>
    public string? Xml { get; set; }

    public string Type { get; set; } = ChartType;

    public string Relationship { get; set; } = RepairDeck.R + "/chart";

    /// <summary>Gets or sets the target of the relationship of the frame.</summary>
    public string Target { get; set; } = "../charts/chart1.xml";

    /// <summary>Gets or sets the shapes of the slide.</summary>
    public string Shapes { get; set; } = Frame();

    public string? AppVersion { get; set; }

    /// <summary>Gets or sets the theme part of the first master, or <see langword="null"/> for the smallest one, whose styles draw nothing.</summary>
    public string? Theme { get; set; }

    /// <summary>Gets or sets what adds parts to the package, and relationships to the slide and the chart part.</summary>
    public Action<OpcBuilder, BuilderPart, BuilderPart>? More { get; set; }

    public IReadOnlyList<Diagnostic> Diagnostics => _sink.Diagnostics;

    /// <summary>Gets the chart codes that were reported, separated by spaces.</summary>
    public string Codes => string.Join(' ', Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Where(static code => code.StartsWith("PS16", StringComparison.Ordinal)));

    public static string Frame(int id = 7, string relationship = "rId40")
    {
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"" + id + "\" name=\"Chart\" descr=\"alt\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + Bounds + "<a:graphic><a:graphicData uri=\"" + C + "\"><c:chart xmlns:c=\"" + C + "\" r:id=\"" + relationship + "\"/></a:graphicData></a:graphic></p:graphicFrame>";
    }

    public static string ExtendedFrame(int id = 7)
    {
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"" + id + "\" name=\"Chart\" descr=\"alt\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + Bounds + "<a:graphic><a:graphicData uri=\"" + Cx + "\"><cx:chart xmlns:cx=\"" + Cx + "\" r:id=\"rId40\"/></a:graphicData></a:graphic></p:graphicFrame>";
    }

    public static string Block(string fallback, string prefix = "cx1", string namespaceUri = Cx1)
    {
        return "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice xmlns:" + prefix + "=\"" + namespaceUri + "\" Requires=\"" + prefix + "\">" + ExtendedFrame() + "</mc:Choice><mc:Fallback>" + fallback + "</mc:Fallback></mc:AlternateContent>";
    }

    /// <summary>The picture that Office writes for programs without extended charts.</summary>
    public static string PictureFallback()
    {
        return "<p:pic><p:nvPicPr><p:cNvPr id=\"7\" name=\"Chart\" descr=\"alt\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId41\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
    }

    /// <summary>A deck with an extended chart in a block with a picture.</summary>
    public static ChartDeck Extended(string layout = "waterfall", string title = "", string? shapes = null)
    {
        return new ChartDeck
        {
            Type = ChartExType,
            Relationship = ChartExRelationship,
            Target = "../charts/chartEx1.xml",
            Shapes = shapes ?? Block(PictureFallback()),
            Xml = "<cx:chartSpace xmlns:cx=\"" + Cx + "\" xmlns:a=\"" + RepairDeck.A + "\"><cx:chartData/><cx:chart>" + title + "<cx:plotArea><cx:plotAreaRegion><cx:series layoutId=\"" + layout
                + "\"/></cx:plotAreaRegion></cx:plotArea></cx:chart></cx:chartSpace>",
            More = static (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/media/image1.png", "image/png", Objects.ObjectDecks.Png.ToArray());
                _ = slide.AddRelationship(RepairDeck.R + "/image", "../media/image1.png", id: "rId41");
            },
        };
    }

    public byte[] Build()
    {
        string slide = "<p:sld xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + Shapes + "</p:spTree></p:cSld></p:sld>";
        OpcBuilder builder = (Theme is null ? new RepairDeck() : new RepairDeck().With(RepairDeck.Theme1, Theme)).With(RepairDeck.Slide1, slide).Build();
        BuilderPart page = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1);
        _ = page.AddRelationship(Relationship, Target, id: "rId40");
        string xml = Xml ?? "<c:chartSpace xmlns:c=\"" + C + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"urn:test:x\">"
            + (Space ?? "<c:chart><c:plotArea>" + PlotArea + "</c:plotArea></c:chart>") + "</c:chartSpace>";
        var chart = new BuilderPart("/ppt/charts/" + Target[(Target.LastIndexOf('/') + 1)..], Type, xml);
        if (!Target.Contains("missing", StringComparison.Ordinal))
        {
            _ = builder.AddPart(chart);
        }

        if (AppVersion is not null)
        {
            _ = builder.AddPart(
                "/docProps/app.xml",
                "application/vnd.openxmlformats-officedocument.extended-properties+xml",
                "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><AppVersion>" + AppVersion + "</AppVersion></Properties>");
            _ = builder.AddPackageRelationship(RepairDeck.R + "/extended-properties", "docProps/app.xml");
        }

        More?.Invoke(builder, page, chart);
        return builder.Build();
    }

    public Presentation Load(LoadOptions? options = null)
    {
        return PageRoundTrip.Load(Build(), (options ?? new LoadOptions()) with { Diagnostics = new DiagnosticsOptions { Sink = _sink } });
    }

    /// <summary>Loads the deck and reads the chart.</summary>
    public Chart LoadChart(LoadOptions? options = null)
    {
        return FrameOf(Load(options)).Chart;
    }

    public static ChartFrame FrameOf(Presentation presentation, int index = 0)
    {
        return presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>().ElementAt(index);
    }

    public static byte[] Save(Presentation presentation, SaveOptions? options = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, options ?? new SaveOptions());
        return output.ToArray();
    }

    /// <summary>Gets the names of the parts of a folder.</summary>
    public static string Parts(byte[] package, string folder)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        return string.Join(' ', zip.Entries.Select(static entry => entry.FullName).Where(name => name.StartsWith(folder, StringComparison.Ordinal) && !name.Contains("_rels", StringComparison.Ordinal))
            .Select(name => name[folder.Length..]).Order(StringComparer.Ordinal));
    }

    public static byte[] Bytes(byte[] package, string part)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using Stream content = zip.GetEntry(part)!.Open();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    public static string Text(byte[] package, string part)
    {
        return Encoding.UTF8.GetString(Bytes(package, part));
    }

    public static XElement Slide(byte[] package)
    {
        return XElement.Parse(Text(package, "ppt/slides/slide1.xml"));
    }
}
