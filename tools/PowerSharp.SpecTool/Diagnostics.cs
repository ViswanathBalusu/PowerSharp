namespace PowerSharp.SpecTool;

/// <summary>Severity of a validation finding.</summary>
internal enum Severity
{
    /// <summary>The finding fails the command.</summary>
    Error,

    /// <summary>The finding is reported but does not fail the command.</summary>
    Warning,
}

/// <summary>One validation finding tied to a repository file and line.</summary>
/// <param name="Severity">Whether the finding fails the command.</param>
/// <param name="Code">Stable rule code, for example <c>BL009</c>.</param>
/// <param name="File">Path relative to the repository root, with forward slashes.</param>
/// <param name="Line">1-based line number, or 0 when the finding concerns the whole file.</param>
/// <param name="Message">Human-readable description; may span several lines.</param>
internal sealed record Diagnostic(Severity Severity, string Code, string File, int Line, string Message)
{
    /// <summary>Formats the finding in the canonical <c>file(line): error CODE: message</c> form.</summary>
    /// <returns>The formatted finding.</returns>
    public override string ToString()
    {
        string severity = Severity == Severity.Error ? "error" : "warning";
        string location = Line > 0 ? FormattableString.Invariant($"{File}({Line})") : File;
        return FormattableString.Invariant($"{location}: {severity} {Code}: {Message}");
    }
}

/// <summary>Collects findings and returns them in a deterministic order.</summary>
internal sealed class DiagnosticBag
{
    private readonly List<Diagnostic> _items = [];

    /// <summary>Gets the findings in the order they were added.</summary>
    public IReadOnlyList<Diagnostic> Items => _items;

    /// <summary>Gets the number of error findings.</summary>
    public int ErrorCount => _items.Count(d => d.Severity == Severity.Error);

    /// <summary>Gets the number of warning findings.</summary>
    public int WarningCount => _items.Count(d => d.Severity == Severity.Warning);

    /// <summary>Adds an error finding.</summary>
    /// <param name="code">Rule code.</param>
    /// <param name="file">Repository-relative file.</param>
    /// <param name="line">1-based line, or 0.</param>
    /// <param name="message">Description.</param>
    public void Error(string code, string file, int line, string message)
    {
        _items.Add(new Diagnostic(Severity.Error, code, file, line, message));
    }

    /// <summary>Adds a warning finding.</summary>
    /// <param name="code">Rule code.</param>
    /// <param name="file">Repository-relative file.</param>
    /// <param name="line">1-based line, or 0.</param>
    /// <param name="message">Description.</param>
    public void Warning(string code, string file, int line, string message)
    {
        _items.Add(new Diagnostic(Severity.Warning, code, file, line, message));
    }

    /// <summary>Adds existing findings.</summary>
    /// <param name="items">Findings to add.</param>
    public void AddRange(IEnumerable<Diagnostic> items)
    {
        _items.AddRange(items);
    }

    /// <summary>Returns the findings sorted by file, line, code and message (ordinal).</summary>
    /// <returns>The sorted findings.</returns>
    public IReadOnlyList<Diagnostic> Sorted()
    {
        return [.. _items
            .OrderBy(d => d.File, StringComparer.Ordinal)
            .ThenBy(d => d.Line)
            .ThenBy(d => d.Code, StringComparer.Ordinal)
            .ThenBy(d => d.Message, StringComparer.Ordinal)];
    }
}
