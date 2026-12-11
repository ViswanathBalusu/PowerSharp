namespace PowerSharp.CorpusTool;

/// <summary>One finding of the corpus tool, tied to a repository file and line.</summary>
/// <param name="Code">Stable rule code, for example <c>MAN002</c>.</param>
/// <param name="File">Path relative to the repository root, with forward slashes.</param>
/// <param name="Line">1-based line number, or 0 when the finding concerns the whole file.</param>
/// <param name="Message">Human-readable description.</param>
internal sealed record Finding(string Code, string File, int Line, string Message)
{
    /// <summary>Formats the finding as <c>file(line): error CODE: message</c>.</summary>
    /// <returns>The formatted finding.</returns>
    public override string ToString()
    {
        string location = Line > 0 ? FormattableString.Invariant($"{File}({Line})") : File;
        return FormattableString.Invariant($"{location}: error {Code}: {Message}");
    }
}

/// <summary>Collects findings and returns them in a deterministic order.</summary>
internal sealed class FindingBag
{
    private readonly List<Finding> _items = [];

    /// <summary>Gets the number of findings.</summary>
    public int Count => _items.Count;

    /// <summary>Adds a finding.</summary>
    /// <param name="code">Rule code.</param>
    /// <param name="file">Repository-relative file.</param>
    /// <param name="line">1-based line, or 0.</param>
    /// <param name="message">Description.</param>
    public void Add(string code, string file, int line, string message)
    {
        _items.Add(new Finding(code, file, line, message));
    }

    /// <summary>Returns the findings sorted by file, line, code and message (ordinal).</summary>
    /// <returns>The sorted findings.</returns>
    public IReadOnlyList<Finding> Sorted()
    {
        return [.. _items
            .OrderBy(f => f.File, StringComparer.Ordinal)
            .ThenBy(f => f.Line)
            .ThenBy(f => f.Code, StringComparer.Ordinal)
            .ThenBy(f => f.Message, StringComparer.Ordinal)];
    }
}
