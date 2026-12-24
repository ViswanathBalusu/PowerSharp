// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PowerSharp.Export.Web;

/// <summary>Writes tables and the data of charts: a pipe table, else an HTML table, else a line for each row (FR-WEB-239, SR-WEB-022).</summary>
internal static class MarkdownTableWriter
{
    /// <summary>Tells whether the cells of a flavor are HTML: a reader does not look for Markdown in an HTML table.</summary>
    public static bool HasHtmlCells(MarkdownFeatureSet features)
    {
        return !features.Tables && features.InlineHtml;
    }

    public static void Write(MarkdownWriter writer, MarkdownFeatureSet features, MarkdownTableShape table)
    {
        int columns = table.Rows.Count == 0 ? 0 : table.Rows.Max(static row => row.Count);
        if (columns == 0)
        {
            return;
        }

        if (features.Tables)
        {
            writer.WriteBlock(Pipes(table, columns));
        }
        else if (features.InlineHtml)
        {
            writer.WriteBlock(Html(table, columns));
        }
        else
        {
            foreach (IReadOnlyList<string> row in table.Rows)
            {
                writer.WriteBlock(writer.Escaper.EscapeLineStart(string.Join(" | ", row).Trim(' ')));
            }
        }
    }

    private static string Pipes(MarkdownTableShape table, int columns)
    {
        var text = new StringBuilder();
        for (int i = 0; i < table.Rows.Count; i++)
        {
            _ = i == 0 ? text : text.Append('\n');
            _ = text.Append('|');
            for (int column = 0; column < columns; column++)
            {
                _ = text.Append(' ').Append(column < table.Rows[i].Count ? table.Rows[i][column] : string.Empty).Append(" |");
            }

            if (i != 0)
            {
                continue;
            }

            _ = text.Append("\n|");
            for (int column = 0; column < columns; column++)
            {
                _ = text.Append((column < table.Alignments.Count ? table.Alignments[column] : "left") switch
                {
                    "center" => " :---: |",
                    "right" => " ---: |",
                    _ => " :--- |",
                });
            }
        }

        return text.ToString();
    }

    private static string Html(MarkdownTableShape table, int columns)
    {
        var text = new StringBuilder("<table>");
        for (int i = 0; i < table.Rows.Count; i++)
        {
            string tag = i == 0 ? "th>" : "td>";
            _ = text.Append("\n<tr>");
            for (int column = 0; column < columns; column++)
            {
                _ = text.Append('<').Append(tag).Append(column < table.Rows[i].Count ? table.Rows[i][column] : string.Empty).Append("</").Append(tag);
            }

            _ = text.Append("</tr>");
        }

        return text.Append("\n</table>").ToString();
    }
}
