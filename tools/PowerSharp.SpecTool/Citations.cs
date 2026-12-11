using System.Text.RegularExpressions;

namespace PowerSharp.SpecTool;

/// <summary>A citation of an external standard found in a spec document (<c>ECMA-…</c>, <c>ISO …</c>, <c>ISO/IEC …</c>, <c>ISO/CIE …</c> or <c>[MS-…]</c>).</summary>
/// <param name="Line">1-based line of the citation.</param>
/// <param name="Text">The citation without any section suffix, for example <c>ECMA-376-1:2016</c>.</param>
/// <param name="Tail">The rest of the line from the start of the citation, so a section suffix such as <c> §20.1.2.3.14</c> is included.</param>
internal sealed record Citation(int Line, string Text, string Tail);

/// <summary>The citation keys of the standards index (<c>docs/standards/README.md</c>).</summary>
internal sealed class StandardsIndex
{
    private readonly string[] _keys;

    /// <summary>Initializes a new instance of the <see cref="StandardsIndex"/> class.</summary>
    /// <param name="keys">Accepted citation spellings.</param>
    public StandardsIndex(IEnumerable<string> keys)
    {
        _keys = [.. keys.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Gets the accepted citation spellings in ordinal order.</summary>
    public IReadOnlyList<string> Keys => _keys;

    /// <summary>
    /// Reads the backticked tokens of the first column of every table whose first header cell is <c>Key(s)</c>.
    /// Other tables, such as the literature list, carry no keys.
    /// </summary>
    /// <param name="path">Path of the index.</param>
    /// <returns>The index.</returns>
    public static StandardsIndex Read(string path)
    {
        List<string> keys = [];
        foreach (MarkdownTable table in MarkdownText.ReadTables(MarkdownText.ReadLines(path)))
        {
            if (!string.Equals(table.Header.Cells[0], "Key(s)", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (TableRow row in table.Rows)
            {
                foreach (Match key in Citations.BacktickedToken().Matches(row.Cells[0]))
                {
                    keys.Add(key.Groups["token"].Value.Trim());
                }
            }
        }

        return new StandardsIndex(keys.Where(k => k.Length > 0));
    }

    /// <summary>
    /// Returns whether the citation starts with a key. A key must end at a boundary: the next character may not
    /// be a letter or digit, and <c>-</c>, <c>.</c>, <c>/</c> or <c>_</c> followed by a digit continues the citation
    /// into another number (so key <c>ISO 32000</c> does not accept <c>ISO 32000-3</c>, and <c>ECMA-376</c> does
    /// not accept <c>ECMA-376-5</c>). A <c>:</c> edition suffix does not: key <c>ISO/IEC 29500</c> accepts
    /// <c>ISO/IEC 29500:2016</c>.
    /// </summary>
    /// <param name="tail">The text from the start of the citation to the end of the line.</param>
    /// <returns><see langword="true"/> when a key matches.</returns>
    public bool Matches(string tail)
    {
        foreach (string key in _keys)
        {
            if (tail.StartsWith(key, StringComparison.Ordinal) && EndsAtBoundary(tail, key.Length))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EndsAtBoundary(string text, int end)
    {
        if (end >= text.Length)
        {
            return true;
        }

        char next = text[end];
        if (char.IsLetterOrDigit(next))
        {
            return false;
        }

        bool continues = next is '-' or '.' or '/' or '_';
        return !(continues && end + 1 < text.Length && char.IsAsciiDigit(text[end + 1]));
    }
}

/// <summary>Finds citations of external standards in the spec and checks them against the standards index (<c>spec validate</c>, T00.04.02).</summary>
internal static partial class Citations
{
    /// <summary>Checks every citation in <c>docs/spec/**/*.md</c> (chapters, README and ADRs) against the standards index.</summary>
    /// <param name="layout">Repository layout.</param>
    /// <param name="diagnostics">Receives <c>CIT001</c> and <c>CIT002</c> findings.</param>
    public static void Check(RepositoryLayout layout, DiagnosticBag diagnostics)
    {
        string indexFile = layout.Relative(layout.StandardsIndexPath);
        if (!File.Exists(layout.StandardsIndexPath))
        {
            diagnostics.Error("CIT002", indexFile, 0, "the standards index is missing; spec citations cannot be checked");
            return;
        }

        var index = StandardsIndex.Read(layout.StandardsIndexPath);
        if (index.Keys.Count == 0)
        {
            diagnostics.Error("CIT002", indexFile, 0, "the standards index has no table with a 'Key(s)' column and backticked keys");
            return;
        }

        if (!Directory.Exists(layout.SpecDirectory))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFiles(layout.SpecDirectory, "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = layout.Relative(path);
            foreach (Citation citation in Extract(MarkdownText.ReadLines(path)))
            {
                if (!index.Matches(citation.Tail))
                {
                    diagnostics.Error("CIT001", relative, citation.Line, FormattableString.Invariant(
                        $"citation '{citation.Text}' matches no key in {indexFile}; add the standard to the index or correct the citation"));
                }
            }
        }
    }

    /// <summary>
    /// Extracts the citations of standards from Markdown lines. Fenced code blocks are skipped. Non-breaking
    /// spaces count as spaces. A citation is not preceded by a letter or digit.
    /// </summary>
    /// <param name="lines">Document lines.</param>
    /// <returns>The citations in document order.</returns>
    public static IReadOnlyList<Citation> Extract(IReadOnlyList<string> lines)
    {
        List<Citation> citations = [];
        bool inFence = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (MarkdownText.IsFence(line))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                continue;
            }

            string text = line.Replace(' ', ' ');
            foreach (Match match in CitationPattern().Matches(text))
            {
                citations.Add(new Citation(i + 1, match.Value, text[match.Index..]));
            }
        }

        return citations;
    }

    [GeneratedRegex("`(?<token>[^`]+)`")]
    internal static partial Regex BacktickedToken();

    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:ECMA-\d+(?:-\d+)?(?::\d{4})?|(?:ISO/IEC|ISO/CIE|ISO) \d+(?:-\d+)*(?::\d{4})?|\[MS-[A-Za-z0-9]+\])")]
    private static partial Regex CitationPattern();
}
