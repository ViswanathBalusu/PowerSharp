// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>A presentation with an empty slide that gets what a test imports.</summary>
internal sealed class ImportHost : IDisposable
{
    internal static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    internal ImportHost()
    {
        Presentation = Presentation.Create();
        while (Presentation.Slides.Count == 0)
        {
            _ = Presentation.Slides.Add(Presentation.Masters[0].Layouts[0]);
        }

        Slide = Presentation.Slides[0];
        foreach (Shape shape in Shapes.ToList())
        {
            _ = Shapes.Remove(shape);
        }
    }

    internal Presentation Presentation { get; }

    internal Slide Slide { get; }

    internal ShapeCollection Shapes => Slide.Shapes.Shapes;

    internal Table Table(Workbook workbook, string range, WorkbookTableImportOptions? options = null)
    {
        return WorkbookImporter.ImportTable(Shapes, workbook, range, options).Table;
    }

    /// <summary>The bytes of the presentation as pptx.</summary>
    internal byte[] Save()
    {
        using var output = new MemoryStream();
        Presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    /// <summary>The graphic frame of the slide as it is saved.</summary>
    internal XElement SavedFrame()
    {
        return Part(Save(), "ppt/slides/slide1.xml").Descendants().Single(static element => element.Name.LocalName == "graphicFrame");
    }

    /// <summary>Imports one cell, <c>A1</c>, and gives its saved <c>a:tc</c>.</summary>
    internal static XElement Cell(Workbook workbook, WorkbookTableImportOptions? options = null)
    {
        using var host = new ImportHost();
        _ = host.Table(workbook, "A1", options);
        return host.SavedFrame().Descendants(A + "tc").Single();
    }

    internal static XElement Part(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using Stream stream = zip.GetEntry(name)!.Open();
        return XElement.Load(stream, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    internal static string[] Names(byte[] package, string prefix)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        return [.. zip.Entries.Select(static entry => entry.FullName).Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }

    internal static byte[] Bytes(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using Stream stream = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    public void Dispose()
    {
        Presentation.Dispose();
    }
}
