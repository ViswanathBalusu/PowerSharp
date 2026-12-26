// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Html;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Export.Web.Semantic;

/// <summary>Writes tables with their header cells and merged cells (T30.03.02, SR-WEB-003).</summary>
internal sealed class SemanticTableWriter
{
    private readonly HtmlExportSession _session;
    private readonly SemanticTextWriter _text;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    /// <param name="text">Writes the text of the cells.</param>
    public SemanticTableWriter(HtmlExportSession session, SemanticTextWriter text)
    {
        _session = session;
        _text = text;
    }

    /// <summary>Writes a table.</summary>
    public void Write(HtmlWriter writer, Table table, string reference, int pageIndex)
    {
        string caption = SemanticFigureWriter.GetLabel(table);
        _ = writer.StartElement("div").Attribute("class", "ps-table");
        if (_session.Options.SemanticLayer == HtmlSemanticLayer.Visible)
        {
            // A wide table scrolls in its own box, which a keyboard has to reach.
            _ = writer.Attribute("role", "region").Attribute("aria-label", caption.Length == 0 ? "Table" : caption).Attribute("tabindex", "0");
        }

        _ = writer.StartElement("table").Attribute("data-ref", reference);
        if (table.Options.RightToLeft)
        {
            _ = writer.Attribute("dir", "rtl");
        }

        _ = writer.NewLine();
        if (caption.Length > 0)
        {
            _ = writer.StartElement("caption").Text(caption).EndElement().NewLine();
        }

        int headerRows = CountHeaderRows(table);
        WriteRows(writer, table, "thead", 0, headerRows, pageIndex);
        WriteRows(writer, table, "tbody", headerRows, table.Rows.Count, pageIndex);
        _ = writer.EndElement().EndElement().NewLine();
    }

    // A header cell that is merged with cells below takes their rows into the header: a span ends with its group of rows.
    private static int CountHeaderRows(Table table)
    {
        if (!table.Options.FirstRow || table.Rows.Count == 0)
        {
            return 0;
        }

        int rows = 1;
        for (int row = 0; row < rows; row++)
        {
            rows = Math.Max(rows, table.Rows[row].Cells.Max(cell => IsContinuation(cell) ? 1 : row + cell.RowSpan));
        }

        return Math.Min(rows, table.Rows.Count);
    }

    private static bool IsContinuation(TableCell cell)
    {
        return cell.IsHorizontalContinuation || cell.IsVerticalContinuation;
    }

    private void WriteRows(HtmlWriter writer, Table table, string group, int first, int end, int pageIndex)
    {
        if (first >= end)
        {
            return;
        }

        _ = writer.StartElement(group).NewLine();
        for (int row = first; row < end; row++)
        {
            _ = writer.StartElement("tr");
            foreach (TableCell cell in table.Rows[row].Cells)
            {
                if (!IsContinuation(cell))
                {
                    WriteCell(writer, table, cell, isHeaderRow: group == "thead", pageIndex);
                }
            }

            _ = writer.EndElement().NewLine();
        }

        _ = writer.EndElement().NewLine();
    }

    private void WriteCell(HtmlWriter writer, Table table, TableCell cell, bool isHeaderRow, int pageIndex)
    {
        Paragraph[] paragraphs = cell.TextBody is { } body ? [.. body.Paragraphs.Where(SemanticTextWriter.HasContent)] : [];

        // An empty cell in the corner heads nothing.
        string? scope = paragraphs.Length == 0 ? null : isHeaderRow ? "col" : table.Options.FirstColumn && cell.ColumnIndex == 0 ? "row" : null;
        _ = writer.StartElement(scope is null ? "td" : "th");
        if (scope is not null)
        {
            _ = writer.Attribute("scope", scope);
        }

        WriteSpan(writer, "colspan", cell.ColumnSpan);
        WriteSpan(writer, "rowspan", cell.RowSpan);
        if (ElementRef.TryOf(cell, out ElementRef? reference))
        {
            _ = writer.Attribute("data-ref", reference.ToString());
        }

        if (paragraphs.Length == 1 && !paragraphs[0].GetEffective().Bullet.IsVisible)
        {
            _text.WriteAttributes(writer, paragraphs[0], withReference: false);
            _text.WriteContent(writer, paragraphs[0], pageIndex, isTitle: scope is not null);
        }
        else
        {
            _text.WriteParagraphs(writer, paragraphs, pageIndex);
        }

        _ = writer.EndElement();
    }

    private static void WriteSpan(HtmlWriter writer, string name, int count)
    {
        if (count > 1)
        {
            _ = writer.Attribute(name, count.ToString(CultureInfo.InvariantCulture));
        }
    }
}
