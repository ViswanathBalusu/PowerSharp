using System.Text;

namespace PowerSharp.SpecTool;

/// <summary>One row of a Markdown pipe table.</summary>
/// <param name="Line">1-based line number.</param>
/// <param name="Cells">Trimmed cell texts, with <c>\|</c> unescaped.</param>
internal sealed record TableRow(int Line, IReadOnlyList<string> Cells);

/// <summary>A Markdown pipe table and the level-2 section it sits in.</summary>
/// <param name="Section">Text of the enclosing <c>## </c> heading, or empty before the first one.</param>
/// <param name="Header">The header row.</param>
/// <param name="Rows">Data rows (the delimiter row under the header is skipped).</param>
internal sealed record MarkdownTable(string Section, TableRow Header, IReadOnlyList<TableRow> Rows);

/// <summary>Line-oriented Markdown helpers: file reading, fenced code blocks and pipe tables.</summary>
internal static class MarkdownText
{
    /// <summary>Reads a UTF-8 file as lines without line terminators (CRLF and LF both accepted).</summary>
    /// <param name="path">File path.</param>
    /// <returns>The lines; a final newline does not produce an extra empty line.</returns>
    public static string[] ReadLines(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text[1..];
        }

        text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (text.EndsWith('\n'))
        {
            text = text[..^1];
        }

        return text.Length == 0 ? [] : text.Split('\n');
    }

    /// <summary>Returns whether the line opens or closes a fenced code block.</summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> for <c>```</c> and <c>~~~</c> fences.</returns>
    public static bool IsFence(string line)
    {
        string trimmed = line.TrimStart();
        return trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal);
    }

    /// <summary>Returns the ATX heading level of the line (1–6), or 0 when it is not a heading.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The heading level.</returns>
    public static int HeadingLevel(string line)
    {
        int level = 0;
        while (level < line.Length && line[level] == '#')
        {
            level++;
        }

        if (level is 0 or > 6 || level >= line.Length || line[level] != ' ')
        {
            return 0;
        }

        return level;
    }

    /// <summary>Returns whether the line is a pipe-table row (starts with <c>|</c> in column 0).</summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> for table rows.</returns>
    public static bool IsTableLine(string line)
    {
        return line.StartsWith('|');
    }

    /// <summary>Splits a pipe-table row into trimmed cells. <c>\|</c> is an escaped pipe inside a cell.</summary>
    /// <param name="line">The row text.</param>
    /// <returns>The cells.</returns>
    public static IReadOnlyList<string> SplitRow(string line)
    {
        string text = line.Trim();
        if (text.StartsWith('|'))
        {
            text = text[1..];
        }

        if (text.EndsWith('|') && !text.EndsWith("\\|", StringComparison.Ordinal))
        {
            text = text[..^1];
        }

        List<string> cells = [];
        StringBuilder current = new();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && text[i + 1] == '|')
            {
                current.Append('|');
                i++;
            }
            else if (c == '|')
            {
                cells.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        cells.Add(current.ToString().Trim());
        return cells;
    }

    /// <summary>Returns whether the cells form a table delimiter row such as <c>|---|:--:|</c>.</summary>
    /// <param name="cells">Row cells.</param>
    /// <returns><see langword="true"/> for delimiter rows.</returns>
    public static bool IsDelimiterRow(IReadOnlyList<string> cells)
    {
        if (cells.Count == 0)
        {
            return false;
        }

        foreach (string cell in cells)
        {
            string core = cell.Trim(':');
            if (core.Length == 0 || core.Any(c => c != '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Extracts every pipe table outside fenced code blocks, tagged with its <c>## </c> section.</summary>
    /// <param name="lines">Document lines.</param>
    /// <returns>The tables in document order.</returns>
    public static IReadOnlyList<MarkdownTable> ReadTables(IReadOnlyList<string> lines)
    {
        List<MarkdownTable> tables = [];
        string section = string.Empty;
        bool inFence = false;
        int i = 0;
        while (i < lines.Count)
        {
            string line = lines[i];
            if (IsFence(line))
            {
                inFence = !inFence;
                i++;
                continue;
            }

            if (inFence)
            {
                i++;
                continue;
            }

            int level = HeadingLevel(line);
            if (level == 1)
            {
                section = string.Empty;
            }
            else if (level == 2)
            {
                section = line[3..].Trim();
            }

            if (!IsTableLine(line))
            {
                i++;
                continue;
            }

            TableRow header = new(i + 1, SplitRow(line));
            List<TableRow> rows = [];
            bool first = true;
            i++;
            while (i < lines.Count && IsTableLine(lines[i]))
            {
                IReadOnlyList<string> cells = SplitRow(lines[i]);
                if (!(first && IsDelimiterRow(cells)))
                {
                    rows.Add(new TableRow(i + 1, cells));
                }

                first = false;
                i++;
            }

            tables.Add(new MarkdownTable(section, header, rows));
        }

        return tables;
    }
}
