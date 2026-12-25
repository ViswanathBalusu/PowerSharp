// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet.Import;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Workbooks whose chart was made by the library: the chart and the workbook of a chart of a slide, put together as they are in a workbook.</summary>
internal static class ChartWorkbooks
{
    private const string Prefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private static readonly XNamespace s_main = SheetPackages.Main;
    private static readonly PackageReadOptions s_read = new();

    /// <summary>A slide with a chart of a type and the workbook with the same chart on its first worksheet.</summary>
    internal static (byte[] Deck, byte[] Workbook) Of(ChartType type)
    {
        using var host = new ImportHost();
        _ = host.Shapes.AddChart(type, new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(400), Length.FromPoints(300)));
        byte[] deck = host.Save();
        return (deck, FromDeck(deck));
    }

    /// <summary>The names of the entries and the relationship of the chart part of a deck with one chart.</summary>
    internal static string ChartPart(byte[] deck)
    {
        return ImportHost.Names(deck, "ppt/charts/chart").Single();
    }

    private static byte[] FromDeck(byte[] deck)
    {
        string chart = ChartPart(deck);
        bool isExtended = chart.Contains("chartEx", StringComparison.Ordinal);
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var stream = new MemoryStream(ImportHost.Bytes(deck, ImportHost.Names(deck, "ppt/embeddings/").Single()), writable: false);
        using var package = OpcPackage.Open(stream, s_read, scope);
        OpcPart sheet = package.GetPart(PartName.Parse("/xl/worksheets/sheet1.xml"))!;
        OpcPart drawing = Add(package, "/xl/drawings/drawing1.xml", DrawingPackages.DrawingType, null);
        string drawingId = sheet.Relationships.AddInternal(Prefix + "drawing", drawing.Name).Id;
        OpcPart part = Add(package, isExtended ? "/xl/charts/chartEx1.xml" : "/xl/charts/chart1.xml", isExtended ? DrawingPackages.ExtendedChartType : DrawingPackages.ChartType, WithoutData(ImportHost.Part(deck, chart)));
        string chartId = drawing.Relationships.AddInternal(isExtended ? "http://schemas.microsoft.com/office/2014/relationships/chartEx" : Prefix + "chart", part.Name).Id;
        foreach (XElement link in ImportHost.Part(deck, chart.Replace("charts/", "charts/_rels/", StringComparison.Ordinal) + ".rels").Elements())
        {
            string kind = ((string)link.Attribute("Type")!).Split('/')[^1];
            if (kind is not ("chartStyle" or "chartColorStyle"))
            {
                continue;
            }

            OpcPart copy = package.AddPart(PartName.Parse(kind == "chartStyle" ? "/xl/charts/style1.xml" : "/xl/charts/colors1.xml"), kind == "chartStyle" ? "application/vnd.ms-office.chartstyle+xml" : "application/vnd.ms-office.chartcolorstyle+xml");
            using (Stream output = copy.OpenWrite())
            {
                output.Write(ImportHost.Bytes(deck, "ppt/charts/" + ((string)link.Attribute("Target")!).Split('/')[^1]));
            }

            _ = part.Relationships.AddInternal((string)link.Attribute("Type")!, copy.Name, (string)link.Attribute("Id")!);
        }

        string uri = isExtended ? "http://schemas.microsoft.com/office/drawing/2014/chartex" : "http://schemas.openxmlformats.org/drawingml/2006/chart";
        string prefix = isExtended ? "cx" : "c";
        Write(drawing, XElement.Parse("<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\""
            + SheetPackages.Relationships + "\">" + DrawingPackages.TwoCells(5, 1, 12, 20)
            + "<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\"2\" name=\"Chart 1\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm>"
            + "<a:graphic><a:graphicData uri=\"" + uri + "\"><" + prefix + ":chart xmlns:" + prefix + "=\"" + uri + "\" r:id=\"" + chartId + "\"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>"));
        XElement content;
        using (Stream input = sheet.OpenRead())
        {
            content = XElement.Load(input);
        }

        var element = new XElement(s_main + "drawing", new XAttribute(XName.Get("id", SheetPackages.Relationships), drawingId));
        if (content.Element(s_main + "tableParts") is { } tables)
        {
            tables.AddBeforeSelf(element);
        }
        else
        {
            content.Add(element);
        }

        Write(sheet, content);
        using var result = new MemoryStream();
        package.Save(result, new PackageWriteOptions(), null, scope);
        return result.ToArray();
    }

    /// <summary>The chart without its reference to a workbook.</summary>
    internal static XElement WithoutData(XElement chart)
    {
        chart.Descendants().Where(static element => element.Name.LocalName == "externalData").Remove();
        return chart;
    }

    private static OpcPart Add(OpcPackage package, string name, string type, XElement? content)
    {
        OpcPart part = package.AddPart(PartName.Parse(name), type);
        if (content is not null)
        {
            Write(part, content);
        }

        return part;
    }

    private static void Write(OpcPart part, XElement content)
    {
        using Stream output = part.OpenWrite();
        content.Save(output, System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    /// <summary>The text of a file of an archive that is a file of a presentation: the workbook of the chart.</summary>
    internal static byte[] Embedded(byte[] deck)
    {
        return ImportHost.Bytes(deck, ImportHost.Names(deck, "ppt/embeddings/").Single());
    }

    /// <summary>Changes a part of a zip archive.</summary>
    internal static byte[] Edit(byte[] package, string name, Func<string, string> edit)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(name)!;
            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(edit(text));
        }

        return stream.ToArray();
    }
}
