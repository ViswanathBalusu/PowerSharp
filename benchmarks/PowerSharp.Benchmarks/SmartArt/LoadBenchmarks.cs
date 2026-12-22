// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Benchmarks.Pptx;
using PowerSharp.SmartArt;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Benchmarks.SmartArt;

/// <summary>
/// Measures the load of one SmartArt diagram of 50 nodes against the budget of NFR-SMA-001 (T18.04.06): under 3 ms and under 1 MB of allocations after warm-up on the reference
/// machine of chapter 35, for all five parts without images.
/// </summary>
/// <remarks>
/// The cost of the diagram is what the minimal deck costs more with it than without it. Two results are given: the load alone, which parses the data part only, and the load with the
/// drawing, which somebody who draws the slide asks for. The parts are written by hand from ECMA-376 part 1 clause 21.4 and [MS-ODRAWXML], never with a PowerSharp writer.
/// </remarks>
public static class LoadBenchmarks
{
    /// <summary>The number of nodes of the diagram.</summary>
    public const int NodeCount = 50;

    /// <summary>The time budget of the diagram in milliseconds (NFR-SMA-001).</summary>
    public const double BudgetMilliseconds = 3.0;

    /// <summary>The allocation budget of the diagram in bytes: 1 MB (NFR-SMA-001).</summary>
    public const long BudgetAllocatedBytes = 1024 * 1024;

    private const string Dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string Dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string ContentType = "application/vnd.openxmlformats-officedocument.drawingml.";
    private const string Namespaces = " xmlns:dgm=\"" + Dgm + "\" xmlns:dsp=\"" + Dsp + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"" + Relationships + "\"";
    private const string EmptyText = "<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></dgm:t>";

    /// <summary>Builds the minimal deck.</summary>
    /// <param name="withDiagram">Whether its slide shows the diagram.</param>
    /// <returns>The bytes of the package.</returns>
    public static byte[] CreateDeck(bool withDiagram)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        builder.ConfigureEntry = static entry => entry.Method = ZipEntrySpec.MethodDeflate;
        if (!withDiagram)
        {
            return builder.Build();
        }

        int index = 0;
        while (builder.Parts[index].PartName != MinimalPptx.SlidePartName)
        {
            index++;
        }

        OpcPart old = builder.Parts[index];
        string xml = MinimalPptx.GetPartXml(MinimalPptxVariant.Transitional, MinimalPptx.SlidePartName);
        const string Frame = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"99\" name=\"Diagram\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"6096000\" cy=\"4064000\"/></p:xfrm><a:graphic><a:graphicData uri=\"" + Dgm + "\"><dgm:relIds xmlns:dgm=\"" + Dgm
            + "\" r:dm=\"rId31\" r:lo=\"rId32\" r:qs=\"rId33\" r:cs=\"rId34\"/></a:graphicData></a:graphic></p:graphicFrame>";
        var slide = new OpcPart(old.PartName, old.ContentType, xml.Replace("</p:spTree>", Frame + "</p:spTree>", StringComparison.Ordinal));
        foreach (OpcRelationship relationship in old.Relationships)
        {
            slide.Relationships.Add(relationship);
        }

        _ = slide.AddRelationship(Relationships + "/diagramData", "../diagrams/data1.xml", id: "rId31");
        _ = slide.AddRelationship(Relationships + "/diagramLayout", "../diagrams/layout1.xml", id: "rId32");
        _ = slide.AddRelationship(Relationships + "/diagramQuickStyle", "../diagrams/quickStyle1.xml", id: "rId33");
        _ = slide.AddRelationship(Relationships + "/diagramColors", "../diagrams/colors1.xml", id: "rId34");
        _ = slide.AddRelationship("http://schemas.microsoft.com/office/2007/relationships/diagramDrawing", "../diagrams/drawing1.xml", id: "rId35");
        builder.Parts[index] = slide;
        _ = builder.AddPart("/ppt/diagrams/data1.xml", ContentType + "diagramData+xml", CreateData());
        _ = builder.AddPart("/ppt/diagrams/layout1.xml", ContentType + "diagramLayout+xml", "<dgm:layoutDef" + Namespaces + " uniqueId=\"urn:test:layout\"><dgm:layoutNode name=\"root\"/></dgm:layoutDef>");
        _ = builder.AddPart("/ppt/diagrams/quickStyle1.xml", ContentType + "diagramStyle+xml", "<dgm:styleDef" + Namespaces + " uniqueId=\"urn:test:style\"/>");
        _ = builder.AddPart("/ppt/diagrams/colors1.xml", ContentType + "diagramColors+xml", "<dgm:colorsDef" + Namespaces + " uniqueId=\"urn:test:colors\"/>");
        _ = builder.AddPart("/ppt/diagrams/drawing1.xml", "application/vnd.ms-office.drawingml.diagramDrawing+xml", CreateDrawing());
        return builder.Build();
    }

    /// <summary>Loads a deck once and disposes the presentation.</summary>
    /// <param name="deck">The deck.</param>
    /// <param name="shapes">The number of drawing shapes that the first diagram must have, or 0 to leave the drawing unread.</param>
    /// <exception cref="InvalidOperationException">The diagram is not the one of <see cref="CreateDeck"/>.</exception>
    public static void Load(byte[] deck, int shapes)
    {
        ArgumentNullException.ThrowIfNull(deck);
        using var presentation = Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptx });
        if (shapes > 0 && (presentation.Slides[0].Shapes.Shapes[^1] as SmartArtFrame)?.Diagram.Drawing?.Shapes.Count != shapes)
        {
            throw new InvalidOperationException("The deck loaded without the diagram of the benchmark.");
        }
    }

    /// <summary>Times and counts the allocations of loading the diagram.</summary>
    /// <param name="warmup">The loads of each kind that are not measured.</param>
    /// <param name="iterations">The measured loads of each kind; the median of them is the result.</param>
    /// <returns>What the diagram costs, without and with its drawing.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static DiagramLoadResult Measure(int warmup = 200, int iterations = 101)
    {
        byte[] plain = CreateDeck(withDiagram: false);
        byte[] diagram = CreateDeck(withDiagram: true);
        Load(diagram, NodeCount);
        (double plainTime, long plainBytes) = PptxBenchmarkSupport.Time(_ => Load(plain, 0), warmup, iterations);
        (double time, long bytes) = PptxBenchmarkSupport.Time(_ => Load(diagram, 0), warmup, iterations);
        (double drawnTime, long drawnBytes) = PptxBenchmarkSupport.Time(_ => Load(diagram, NodeCount), warmup, iterations);
        return new DiagramLoadResult(time - plainTime, bytes - plainBytes, drawnTime - plainTime, drawnBytes - plainBytes);
    }

    // The points that PowerPoint writes for a list: each node with two transition points and two presentation points.
    private static string CreateData()
    {
        var points = new StringBuilder("<dgm:pt modelId=\"" + Id(0, 0) + "\" type=\"doc\"><dgm:prSet loTypeId=\"urn:test:layout\"/><dgm:spPr/>" + EmptyText + "</dgm:pt>");
        var connections = new StringBuilder();
        _ = points.Append("<dgm:pt modelId=\"" + Id(9, 0) + "\" type=\"pres\"><dgm:prSet presAssocID=\"" + Id(0, 0) + "\" presName=\"root\" presStyleCnt=\"0\"/><dgm:spPr/></dgm:pt>");
        for (int i = 1; i <= NodeCount; i++)
        {
            _ = points.Append("<dgm:pt modelId=\"" + Id(1, i) + "\"><dgm:prSet phldrT=\"[Text]\"/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" dirty=\"0\"/><a:t>Node number ")
                .Append(CultureInfo.InvariantCulture, $"{i}").Append("</a:t></a:r></a:p></dgm:t></dgm:pt>")
                .Append("<dgm:pt modelId=\"" + Id(2, i) + "\" type=\"parTrans\" cxnId=\"" + Id(4, i) + "\"><dgm:prSet/><dgm:spPr/>" + EmptyText + "</dgm:pt>")
                .Append("<dgm:pt modelId=\"" + Id(3, i) + "\" type=\"sibTrans\" cxnId=\"" + Id(4, i) + "\"><dgm:prSet/><dgm:spPr/>" + EmptyText + "</dgm:pt>")
                .Append("<dgm:pt modelId=\"" + Id(5, i) + "\" type=\"pres\"><dgm:prSet presAssocID=\"" + Id(1, i) + "\" presName=\"node\" presStyleLbl=\"node1\" presStyleIdx=\"0\" presStyleCnt=\"50\"/><dgm:spPr/></dgm:pt>")
                .Append("<dgm:pt modelId=\"" + Id(6, i) + "\" type=\"pres\"><dgm:prSet presAssocID=\"" + Id(3, i) + "\" presName=\"space\" presStyleCnt=\"0\"/><dgm:spPr/></dgm:pt>");
            _ = connections.Append("<dgm:cxn modelId=\"" + Id(4, i) + "\" srcId=\"" + Id(0, 0) + "\" destId=\"" + Id(1, i) + "\" srcOrd=\"")
                .Append(CultureInfo.InvariantCulture, $"{i - 1}").Append("\" destOrd=\"0\" parTransId=\"" + Id(2, i) + "\" sibTransId=\"" + Id(3, i) + "\"/>")
                .Append("<dgm:cxn modelId=\"" + Id(7, i) + "\" type=\"presOf\" srcId=\"" + Id(1, i) + "\" destId=\"" + Id(5, i) + "\" srcOrd=\"0\" destOrd=\"0\" presId=\"urn:test:layout\"/>")
                .Append("<dgm:cxn modelId=\"" + Id(8, i) + "\" type=\"presParOf\" srcId=\"" + Id(9, 0) + "\" destId=\"" + Id(5, i) + "\" srcOrd=\"0\" destOrd=\"0\" presId=\"urn:test:layout\"/>");
        }

        return "<dgm:dataModel" + Namespaces + "><dgm:ptLst>" + points + "</dgm:ptLst><dgm:cxnLst>" + connections + "</dgm:cxnLst><dgm:bg/><dgm:whole/><dgm:extLst><a:ext uri=\"" + Dsp
            + "\"><dsp:dataModelExt relId=\"rId35\" minVer=\"" + Dgm + "\"/></a:ext></dgm:extLst></dgm:dataModel>";
    }

    private static string CreateDrawing()
    {
        var shapes = new StringBuilder();
        for (int i = 1; i <= NodeCount; i++)
        {
            _ = shapes.Append("<dsp:sp modelId=\"" + Id(5, i) + "\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm>"
                + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></dsp:spPr><dsp:style><a:lnRef idx=\"2\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:lnRef><a:fillRef idx=\"1\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:fillRef>"
                + "<a:effectRef idx=\"0\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:effectRef><a:fontRef idx=\"minor\"/></dsp:style><dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" sz=\"1200\"/><a:t>Node</a:t></a:r></a:p>"
                + "</dsp:txBody></dsp:sp>");
        }

        return "<dsp:drawing" + Namespaces + "><dsp:spTree><dsp:nvGrpSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr><dsp:grpSpPr/>" + shapes + "</dsp:spTree></dsp:drawing>";
    }

    private static string Id(int kind, int number)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{{{number:X8}-0000-4000-8000-{kind:X12}}}");
    }
}

/// <summary>The result of <see cref="LoadBenchmarks.Measure"/>: what the diagram adds to the load of the minimal deck.</summary>
/// <param name="Milliseconds">The median time without the drawing.</param>
/// <param name="AllocatedBytes">The median number of bytes allocated without the drawing.</param>
/// <param name="WithDrawingMilliseconds">The median time when the drawing is read as well.</param>
/// <param name="WithDrawingAllocatedBytes">The median number of bytes allocated when the drawing is read as well.</param>
public readonly record struct DiagramLoadResult(double Milliseconds, long AllocatedBytes, double WithDrawingMilliseconds, long WithDrawingAllocatedBytes)
{
    /// <summary>Gets a value indicating whether the load of the diagram is within both budgets of NFR-SMA-001.</summary>
    public bool WithinBudget => Milliseconds < LoadBenchmarks.BudgetMilliseconds && AllocatedBytes < LoadBenchmarks.BudgetAllocatedBytes;
}
