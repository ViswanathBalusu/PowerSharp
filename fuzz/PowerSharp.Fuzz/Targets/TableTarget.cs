// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The table reader (T13.14.03, TR-TBL-011): the input replaces the <c>a:tbl</c> element of a slide with one table, so that a mutation works on the grid, the
/// spans and the merge flags. A load that refuses the deck ends the run with a <see cref="PowerSharpException"/>, which the oracle accepts. A table that loads
/// has a cell for every grid position, is saved, and loads again with the same grid.
/// </summary>
internal sealed class TableTarget : TablePartTarget
{
    public override string Name => "tables";

    public override IReadOnlyList<string> Dictionary { get; } =
        ["<a:tbl>", "<a:tblGrid>", "<a:gridCol w=\"", "<a:tr h=\"", "<a:tc", "gridSpan=\"", "rowSpan=\"", "hMerge=\"1\"", "vMerge=\"1\"", "<a:tcPr>", "<a:lnL w=\"", "<a:txBody>"];

    protected override string PartName => "ppt/slides/slide1.xml";

    protected override string Element => "a:tbl";

    protected override string Sample =>
        """
        <a:tbl><a:tblPr firstRow="1" bandRow="1"/><a:tblGrid><a:gridCol w="1000000"/><a:gridCol w="1000000"/></a:tblGrid><a:tr h="370840"><a:tc gridSpan="3" rowSpan="2"><a:txBody><a:bodyPr/><a:p><a:r><a:t>x</a:t></a:r></a:p></a:txBody><a:tcPr marL="0"><a:lnL w="12700"><a:noFill/></a:lnL></a:tcPr></a:tc><a:tc hMerge="1"/></a:tr><a:tr h="-1"><a:tc vMerge="1"/></a:tr></a:tbl>
        """;
}

/// <summary>
/// The table styles part reader (T13.14.03, TR-TBL-011): the input replaces the <c>a:tblStyleLst</c> element of <c>ppt/tableStyles.xml</c> in a deck with one
/// table. The oracle is that of <see cref="TableTarget"/>.
/// </summary>
internal sealed class TableStylesTarget : TablePartTarget
{
    public override string Name => "table-styles";

    public override IReadOnlyList<string> Dictionary { get; } =
        ["<a:tblStyleLst def=\"", "<a:tblStyle styleId=\"", "styleName=\"", "<a:wholeTbl>", "<a:band1H>", "<a:firstRow>", "<a:tcStyle>", "<a:tcTxStyle ", "<a:tcBdr>", "<a:fill>", "<a:srgbClr val=\""];

    protected override string PartName => "ppt/tableStyles.xml";

    protected override string Element => "a:tblStyleLst";

    protected override string Sample =>
        """
        <a:tblStyleLst xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" def="{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}"><a:tblStyle styleId="{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}" styleName="s"><a:wholeTbl><a:tcTxStyle b="on"><a:schemeClr val="dk1"/></a:tcTxStyle><a:tcStyle><a:tcBdr><a:left><a:ln w="12700"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></a:left></a:tcBdr><a:fill><a:solidFill><a:schemeClr val="accent1"/></a:solidFill></a:fill></a:tcStyle></a:wholeTbl><a:band1H><a:tcStyle><a:tcBdr/></a:tcStyle></a:band1H></a:tblStyle></a:tblStyleLst>
        """;
}

/// <summary>What the two table targets share: the deck, the replacement of one element of one part, and the oracle.</summary>
internal abstract class TablePartTarget : IFuzzTarget
{

    private static readonly byte[] s_deck = BuildDeck();

    public abstract string Name { get; }

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => [Encoding.UTF8.GetBytes(ElementOf(s_deck)), Encoding.UTF8.GetBytes(Sample)];

    public abstract IReadOnlyList<string> Dictionary { get; }

    public bool CheckDeterminism => true;

    protected abstract string PartName { get; }

    protected abstract string Element { get; }

    // A second seed, with what the element of the built deck does not have.
    protected abstract string Sample { get; }

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] deck = Replace(input);
        var options = new LoadOptions { Limits = scope.Limits, TimeProvider = scope.TimeProvider };
        using var presentation = Presentation.Load(new MemoryStream(deck, writable: false), options);
        string first = Describe(presentation);
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var again = Presentation.Load(saved, options);
        string second = Describe(again);
        if (first != second)
        {
            throw new InvalidOperationException("The saved tables differ from the loaded ones: " + first + " then " + second);
        }

        return new FuzzRunResult(1, TextInput.Ok, ZipFuzz.HashOf(first));
    }

    private static string Describe(Presentation presentation)
    {
        var text = new StringBuilder();
        foreach (Table table in presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<Table>())
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"[{table.Rows.Count}x{table.Columns.Count}]");
            for (int r = 0; r < table.Rows.Count; r++)
            {
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    TableCell cell = table[r, c];
                    _ = text.Append(CultureInfo.InvariantCulture, $"{cell.RowSpan},{cell.ColumnSpan};");
                }
            }
        }

        return text.ToString();
    }

    private static byte[] BuildDeck()
    {
        using var presentation = Presentation.Create();
        var table = new Table([new Length(1_000_000), new Length(1_000_000)], [new Length(370_840), new Length(370_840)]);
        presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.Add(table);
        table.SetText(0, 0, "a");
        _ = table.MergeCells(new TableRange(1, 0, 1, 2));
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private string ElementOf(byte[] deck)
    {
        using var archive = new ZipArchive(new MemoryStream(deck, writable: false), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(PartName)!.Open(), Encoding.UTF8);
        string xml = reader.ReadToEnd();
        (int start, int end) = Bounds(xml);
        return xml[start..end];
    }

    private (int Start, int End) Bounds(string xml)
    {
        int start = xml.IndexOf("<" + Element, StringComparison.Ordinal);
        int close = xml.IndexOf("</" + Element + ">", StringComparison.Ordinal);
        return (start, close >= 0 ? close + Element.Length + 3 : xml.IndexOf("/>", start, StringComparison.Ordinal) + 2);
    }

    private byte[] Replace(ReadOnlySpan<byte> input)
    {
        var result = new MemoryStream();
        result.Write(s_deck);
        using (var archive = new ZipArchive(result, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry(PartName)!;
            string xml;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                xml = reader.ReadToEnd();
            }

            (int start, int end) = Bounds(xml);
            entry.Delete();
            ZipArchiveEntry replaced = archive.CreateEntry(PartName);
            replaced.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using Stream part = replaced.Open();
            part.Write(Encoding.UTF8.GetBytes(xml[..start]));
            part.Write(input);
            part.Write(Encoding.UTF8.GetBytes(xml[end..]));
        }

        return result.ToArray();
    }
}
