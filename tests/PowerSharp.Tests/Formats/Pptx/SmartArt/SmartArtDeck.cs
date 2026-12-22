// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>A deck whose first slide shows a SmartArt diagram, written by hand from ECMA-376 part 1 clause 21.4 and [MS-ODRAWXML].</summary>
internal sealed class SmartArtDeck
{
    public const string Dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    public const string Dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram";
    public const string DrawingRelationship = "http://schemas.microsoft.com/office/2007/relationships/diagramDrawing";
    public const string Link = "<dgm:extLst><a:ext uri=\"" + Dsp + "\"><dsp:dataModelExt relId=\"rId35\" minVer=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\"/></a:ext></dgm:extLst>";
    /// <summary>The transition points of <see cref="Connection"/>.</summary>
    public const string Transitions = "<dgm:pt modelId=\"3\" type=\"parTrans\" cxnId=\"2\"/><dgm:pt modelId=\"4\" type=\"sibTrans\" cxnId=\"2\"/>";

    /// <summary>The connection that puts the node 1 below the document point 0.</summary>
    public const string Connection = "<dgm:cxn modelId=\"2\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\" parTransId=\"3\" sibTransId=\"4\"/>";
    public const string Ids = "r:dm=\"rId31\" r:lo=\"rId32\" r:qs=\"rId33\" r:cs=\"rId34\"";

    private const string Namespaces = " xmlns:dgm=\"" + Dgm + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:dsp=\"" + Dsp + "\" xmlns:x=\"urn:test:x\"";
    private const string Type = "application/vnd.openxmlformats-officedocument.drawingml.";

    private readonly CollectingDiagnosticsSink _sink = new();

    public string RelIds { get; set; } = Ids;

    /// <summary>Gets what the load reported.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics => _sink.Diagnostics;

    /// <summary>Gets the SmartArt codes that the load reported, separated by spaces.</summary>
    public string SmartArtCodes => string.Join(' ', Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Where(static code => code.StartsWith("PS18", StringComparison.Ordinal)));

    /// <summary>Gets or sets the content of <c>dgm:dataModel</c>.</summary>
    public string Data { get; set; } = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"/>" + Transitions + "</dgm:ptLst><dgm:cxnLst>" + Connection + "</dgm:cxnLst>" + Link;

    public string? DataXml { get; set; }

    /// <summary>Gets or sets the content of <c>dgm:layoutDef</c>.</summary>
    public string LayoutContent { get; set; } = string.Empty;

    public string DataType { get; set; } = Type + "diagramData+xml";

    /// <summary>Gets or sets the children of <c>dsp:spTree</c> after its header.</summary>
    public string Shapes { get; set; } = "<dsp:sp modelId=\"5\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/></dsp:sp>";

    public string? DrawingXml { get; set; }

    /// <summary>Gets or sets the number of drawing relationships of the slide.</summary>
    public int Drawings { get; set; } = 1;

    /// <summary>Gets or sets more shapes of the slide.</summary>
    public string MoreShapes { get; set; } = string.Empty;

    /// <summary>Gets or sets what adds relationships to the parts.</summary>
    public Action<BuilderPart, BuilderPart>? Relate { get; set; }

    /// <summary>Gets or sets what adds parts to the package and relationships to the slide.</summary>
    public Action<OpcBuilder, BuilderPart>? MoreParts { get; set; }

    public static string Frame(string relIds, int id = 7)
    {
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"" + id + "\" name=\"Diagram\" descr=\"alt\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></p:xfrm><a:graphic><a:graphicData uri=\"" + Dgm + "\">"
            + "<dgm:relIds xmlns:dgm=\"" + Dgm + "\" " + relIds + "/></a:graphicData></a:graphic>"
            + "<p:extLst><p:ext uri=\"{BBBBBBBB-0000-0000-0000-000000000001}\"><x:frame/></p:ext></p:extLst></p:graphicFrame>";
    }

    public byte[] Build()
    {
        string slide = "<p:sld xmlns:p=\"" + RepairDeck.P + "\"" + Namespaces + "><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + Frame(RelIds) + MoreShapes + "</p:spTree></p:cSld></p:sld>";
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Slide1, slide).Build();
        BuilderPart page = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1);
        _ = page.AddRelationship(RepairDeck.R + "/diagramData", "../diagrams/data1.xml", id: "rId31");
        _ = page.AddRelationship(RepairDeck.R + "/diagramLayout", "../diagrams/layout1.xml", id: "rId32");
        _ = page.AddRelationship(RepairDeck.R + "/diagramQuickStyle", "../diagrams/quickStyle1.xml", id: "rId33");
        _ = page.AddRelationship(RepairDeck.R + "/diagramColors", "../diagrams/colors1.xml", id: "rId34");
        var data = new BuilderPart("/ppt/diagrams/data1.xml", DataType, DataXml ?? "<dgm:dataModel" + Namespaces + ">" + Data + "</dgm:dataModel>");
        var drawing = new BuilderPart(
            "/ppt/diagrams/drawing1.xml",
            "application/vnd.ms-office.drawingml.diagramDrawing+xml",
            DrawingXml ?? "<dsp:drawing" + Namespaces + "><dsp:spTree><dsp:nvGrpSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr><dsp:grpSpPr/>" + Shapes + "</dsp:spTree></dsp:drawing>");
        Relate?.Invoke(data, drawing);
        _ = builder.AddPart(data);
        _ = builder.AddPart("/ppt/diagrams/layout1.xml", Type + "diagramLayout+xml", "<dgm:layoutDef" + Namespaces + ">" + LayoutContent + "</dgm:layoutDef>");
        _ = builder.AddPart("/ppt/diagrams/quickStyle1.xml", Type + "diagramStyle+xml", "<dgm:styleDef" + Namespaces + "/>");
        _ = builder.AddPart("/ppt/diagrams/colors1.xml", Type + "diagramColors+xml", "<dgm:colorsDef" + Namespaces + "/>");
        if (Drawings > 0)
        {
            _ = builder.AddPart(drawing);
            for (int i = 0; i < Drawings; i++)
            {
                _ = page.AddRelationship(DrawingRelationship, "../diagrams/drawing1.xml", id: "rId" + (35 + i));
            }
        }

        _ = builder.AddPart("/ppt/media/image1.png", "image/png", Png(1));
        MoreParts?.Invoke(builder, page);
        return builder.Build();
    }

    public Presentation Load(LoadOptions? options = null)
    {
        return PageRoundTrip.Load(Build(), (options ?? new LoadOptions()) with { Diagnostics = new DiagnosticsOptions { Sink = _sink } });
    }

    /// <summary>Loads the deck, which must give a diagram.</summary>
    /// <param name="presentation">The presentation, which the caller disposes.</param>
    public SmartArtDiagram LoadDiagram(out Presentation presentation)
    {
        presentation = Load();
        return FrameOf(presentation).Diagram;
    }

    /// <summary>
    /// Loads the deck and gives the data model as the reader makes it, below the repair of spec 18 section 8.2, for the tests of the reader and of the
    /// invariants, whose models are deliberately incomplete. The diagram has the definitions of the loaded one and belongs to no frame of the presentation.
    /// </summary>
    /// <param name="presentation">The presentation, which the caller disposes.</param>
    public SmartArtDiagram LoadAsRead(out Presentation presentation)
    {
        SmartArtDiagram loaded = LoadDiagram(out presentation);
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;
        diagram.Definitions = loaded.Definitions;
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        using var part = new MemoryStream(Encoding.UTF8.GetBytes(DataXml ?? "<dgm:dataModel" + Namespaces + ">" + Data + "</dgm:dataModel>"));
        using PptxPartReader reader = context.OpenStream(part, "/ppt/diagrams/data1.xml");
        var targets = new HyperlinkTargets.NoTargets();
        var content = new DiagramContentReader(context, reader, new DiagramContentReader.Holder(), targets, targets);
        Assert.IsTrue(content.ReadRoot(DataModelReader.Dgm, "dataModel", () => Assert.IsNull(DataModelReader.Read(content, diagram.Data))));
        return diagram;
    }

    public static SmartArtFrame FrameOf(Presentation presentation)
    {
        return (SmartArtFrame)presentation.Slides[0].Shapes.Shapes[0];
    }

    public static Presentation Reload(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return PageRoundTrip.Load(output.ToArray());
    }

    /// <summary>Gets the signature and header of a PNG that is one pixel high.</summary>
    /// <param name="width">The width, by which the tests tell images apart.</param>
    public static byte[] Png(byte width)
    {
        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, width, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
        ];
    }
}
