// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Tests.Formats.Odf.Tables;

/// <summary>Tables written by hand in a frame of 12 cm by 6 cm.</summary>
internal static class OdfTableRun
{
    public const string Sizes =
        "<style:style style:name=\"co1\" style:family=\"table-column\"><style:table-column-properties style:column-width=\"3cm\"/></style:style>"
        + "<style:style style:name=\"co2\" style:family=\"table-column\"><style:table-column-properties style:column-width=\"6cm\"/></style:style>"
        + "<style:style style:name=\"ro1\" style:family=\"table-row\"><style:table-row-properties style:row-height=\"2cm\"/></style:style>"
        + "<style:style style:name=\"ro2\" style:family=\"table-row\"><style:table-row-properties style:min-row-height=\"4cm\"/></style:style>";

    public static string Frame(string content, string attributes = "", string size = "svg:width=\"12cm\" svg:height=\"6cm\"")
    {
        return "<draw:frame svg:x=\"1cm\" svg:y=\"2cm\" " + size + "><table:table " + attributes + ">" + content + "</table:table></draw:frame>";
    }

    public static string Cell(string text, string attributes = "")
    {
        return "<table:table-cell " + attributes + "><text:p>" + text + "</text:p></table:table-cell>";
    }

    public static string CellStyle(string name, string properties)
    {
        return "<style:style style:name=\"" + name + "\" style:family=\"table-cell\">" + properties + "</style:style>";
    }

    public static Table Read(OdfReadRun run, string shape, string automatic = "", string styles = "")
    {
        Shape read = run.ReadShapes(shape, Sizes + automatic, styles).Shapes.Shapes[0];
        Assert.IsInstanceOfType<Table>(read);
        return (Table)read;
    }

    public static Rgb24 Rgb(string hex)
    {
        return ColorSpec.FromHex(hex).Srgb;
    }

    /// <summary>The text of every cell, rows apart with a slash; a covered cell is a star.</summary>
    public static string Texts(Table table)
    {
        return string.Join(" / ", Enumerable.Range(0, table.Rows.Count).Select(row => string.Join("|", Enumerable.Range(0, table.Columns.Count).Select(c =>
            table[row, c].IsHorizontalContinuation || table[row, c].IsVerticalContinuation
                ? "*"
                : string.Join("+", table[row, c].TextBody?.Paragraphs.Select(static p => string.Concat(p.Runs.Select(static r => r.Text))) ?? [])))));
    }
}
