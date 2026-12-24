// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Conformance.Charts;

/// <summary>Decks with one chart for the scenarios of T16.03.01 and T16.17.08, and what a saved one has in its chart and in its workbook.</summary>
internal static class ChartScenarios
{
    public static Presentation New(ChartType type, NewChartData data)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes.AddChart(type, new Rect2D(Length.FromPoints(0), Length.FromPoints(0), Length.FromPoints(400), Length.FromPoints(300)), data);
        return presentation;
    }

    public static Chart ChartOf(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single().Chart;
    }

    public static Cell Cell(ChartWorkbook workbook, string reference)
    {
        return workbook.GetCell("Sheet1!" + reference);
    }

    public static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    public static XElement Row(XElement sheet, int number)
    {
        return sheet.Descendants(sheet.Name.Namespace + "row").Single(row => (int?)row.Attribute("r") == number);
    }

    /// <summary>Reads the chart part, which is found by its root element.</summary>
    public static XElement ReadChart(byte[] file)
    {
        using var package = new ZipArchive(new MemoryStream(file));
        return package.Entries.Where(static entry => entry.FullName.StartsWith("ppt/charts/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
            .Select(Read).Single(static root => root.Name.LocalName == "chartSpace");
    }

    public static XElement ReadSheet(byte[] file)
    {
        using var package = new ZipArchive(new MemoryStream(file));
        using Stream workbook = package.Entries.Single(static entry => entry.FullName.EndsWith(".xlsx", StringComparison.Ordinal)).Open();
        using var copy = new MemoryStream();
        workbook.CopyTo(copy);
        using var sheets = new ZipArchive(copy);
        return Read(sheets.GetEntry("xl/worksheets/sheet1.xml")!);
    }

    private static XElement Read(ZipArchiveEntry entry)
    {
        using Stream part = entry.Open();
        return XElement.Load(part);
    }

    /// <summary>
    /// Gets a copy for the schema that [MS-ODRAWXML] prints, which differs from what PowerPoint writes and accepts in four places (spec 16 sections 5.11 and 5.12, corpus/charts/observations/chartex-requires).
    /// These, and only these, get the form of the schema; everything else is checked as it is.
    /// </summary>
    public static byte[] ToPrintedSchema(byte[] file)
    {
        XNamespace cx = "http://schemas.microsoft.com/office/drawing/2014/chartex";
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in package.Entries.Where(static entry => entry.FullName.StartsWith("ppt/charts/chartEx", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)).ToArray())
            {
                using Stream part = entry.Open();
                var root = XElement.Load(part);
                foreach (XElement element in root.Descendants().Where(element => element.Name == cx + "axisId" || element.Name == cx + "binSize" || element.Name == cx + "binCount"))
                {
                    XAttribute value = element.Attribute("val")!;
                    element.Value = value.Value;
                    value.Remove();
                }

                foreach (XAttribute update in root.Descendants(cx + "externalData").Attributes(cx + "autoUpdate").ToArray())
                {
                    update.Parent!.SetAttributeValue("autoUpdate", update.Value);
                    update.Remove();
                }

                part.SetLength(0);
                root.Save(part);
            }
        }

        return stream.ToArray();
    }

    /// <summary>Changes the first sheet of the workbook in a saved deck, for what only another application writes.</summary>
    public static byte[] EditSheet(byte[] file, Action<XElement> edit)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        using (Stream workbook = package.Entries.Single(static entry => entry.FullName.EndsWith(".xlsx", StringComparison.Ordinal)).Open())
        using (var sheets = new ZipArchive(workbook, ZipArchiveMode.Update))
        using (Stream part = sheets.GetEntry("xl/worksheets/sheet1.xml")!.Open())
        {
            var sheet = XElement.Load(part);
            edit(sheet);
            part.SetLength(0);
            sheet.Save(part);
        }

        return stream.ToArray();
    }

    /// <summary>Makes a saved deck one whose chart has literal names, categories and values and no workbook, as other applications write it.</summary>
    public static byte[] MakeLiteral(byte[] file)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in package.Entries.Where(static entry => entry.FullName.StartsWith("ppt/charts/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)).ToArray())
            {
                using Stream part = entry.Open();
                var root = XElement.Load(part);
                if (root.Name.LocalName != "chartSpace")
                {
                    continue;
                }

                XNamespace ns = root.Name.Namespace;
                foreach (XElement reference in root.Descendants().Where(static element => element.Name.LocalName is "strRef" or "numRef").ToArray())
                {
                    XElement cache = reference.Elements().Single(static element => element.Name.LocalName.EndsWith("Cache", StringComparison.Ordinal));
                    reference.ReplaceWith(reference.Parent!.Name == ns + "tx" ? new XElement(ns + "v", cache.Element(ns + "pt")!.Value) : new XElement(ns + (reference.Name.LocalName[..3] + "Lit"), cache.Elements()));
                }

                root.Element(ns + "externalData")!.Remove();
                part.SetLength(0);
                root.Save(part);
            }
        }

        return stream.ToArray();
    }

    /// <summary>Gets index and order of each series, then each cache or literal of the chart as a line: what it is, its formula, the number of its points and, by level, index and value.</summary>
    public static IEnumerable<string> Caches(XElement chart)
    {
        XNamespace ns = chart.Name.Namespace;
        foreach (XElement series in chart.Descendants(ns + "ser"))
        {
            yield return $"ser {(string?)series.Element(ns + "idx")?.Attribute("val")} order {(string?)series.Element(ns + "order")?.Attribute("val")}";
        }

        IEnumerable<XElement> references = chart.Descendants().Where(static element => element.Name.LocalName is "strRef" or "numRef" or "strLit" or "numLit" or "multiLvlStrRef" or "strDim" or "numDim" or "txData");
        foreach (XElement reference in references)
        {
            string formula = reference.Element(ns + "f")?.Value ?? "-";
            string what = (string?)reference.Attribute("type") ?? reference.Parent!.Name.LocalName;
            XElement? cache = reference.Name.LocalName.EndsWith("Lit", StringComparison.Ordinal) ? reference : reference.Elements().FirstOrDefault(static element => element.Name.LocalName.EndsWith("Cache", StringComparison.Ordinal));
            string count = (string?)cache?.Element(ns + "ptCount")?.Attribute("val") ?? (string?)reference.Element(ns + "lvl")?.Attribute("ptCount") ?? "-";
            string code = (string?)cache?.Element(ns + "formatCode") ?? (string?)reference.Element(ns + "lvl")?.Attribute("formatCode") ?? "-";
            IEnumerable<XElement> levels = (cache ?? reference).Elements(ns + "lvl").DefaultIfEmpty(cache ?? reference);
            string points = reference.Name.LocalName == "txData" ? reference.Element(ns + "v")?.Value ?? "-" : string.Join(" | ", levels.Select(level => string.Join(' ', level.Elements(ns + "pt").Select(static point => (string?)point.Attribute("idx") + "=" + point.Value))));
            yield return string.Create(CultureInfo.InvariantCulture, $"{what} {formula} {count} {code}: {points}");
        }
    }

    /// <summary>Gets the cells of the first sheet of a saved deck as lines: the row, then each cell with its formula and its value.</summary>
    public static IEnumerable<string> Cells(Presentation presentation)
    {
        Worksheet sheet = ChartOf(presentation).Data.GetWorkbook().Worksheets[0];
        if (sheet.UsedRange is not { } used)
        {
            yield break;
        }

        for (int row = used.Start.Row; row <= used.End.Row; row++)
        {
            yield return string.Join(" | ", Enumerable.Range(used.Start.Column, used.End.Column - used.Start.Column + 1).Select(column => Text(sheet[row, column])));
        }

        static string Text(Cell cell)
        {
            string value = cell.Value.Kind switch
            {
                CellValueKind.Empty => "_",
                CellValueKind.Text => cell.Value.Text!,
                CellValueKind.Number => cell.Value.Number.ToString(CultureInfo.InvariantCulture),
                CellValueKind.Boolean => cell.Value.Boolean ? "TRUE" : "FALSE",
                _ => cell.Value.Error.ToString(),
            };
            return cell.Formula is { } formula ? "=" + formula + " " + value : value;
        }
    }
}
