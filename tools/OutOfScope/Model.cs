namespace PowerSharp.OutOfScope;

/// <summary>One alternative a caller can use instead of an out-of-scope capability.</summary>
/// <param name="Id">Short identifier, for example <c>html5</c>.</param>
/// <param name="Text">The alternative in one phrase; used verbatim in exceptions and operation errors.</param>
/// <param name="Chapter">Two-digit number of the spec chapter that specifies it, or <see langword="null"/>.</param>
internal sealed record RegisterAlternative(string Id, string Text, string? Chapter);

/// <summary>What happens when an out-of-scope item is requested.</summary>
/// <param name="Summary">The behaviour as the page shows it (Markdown).</param>
/// <param name="Exception">The exception for API callers, or <see langword="null"/>.</param>
/// <param name="OperationErrorCode">The <c>PSA</c> code operations and tools return, or <see langword="null"/>.</param>
internal sealed record RegisterBehaviour(string Summary, string? Exception, string? OperationErrorCode);

/// <summary>One row of the out-of-scope register (spec 37 section 3.4).</summary>
/// <param name="Id">Stable kebab-case identifier.</param>
/// <param name="Item">Display name.</param>
/// <param name="Kind">One of <c>format</c>, <c>feature</c>, <c>api</c>, <c>resource</c> or <c>nonGoal</c>.</param>
/// <param name="InventoryEvidence">Where the inventory shows the capability (Markdown).</param>
/// <param name="Reason">Why PowerSharp does not provide it (Markdown).</param>
/// <param name="Alternatives">What callers use instead.</param>
/// <param name="AlternativeNote">Prose for the Alternative column when there are no alternatives.</param>
/// <param name="Behaviour">The behaviour when requested.</param>
/// <param name="RequestKeys">Lowercase identifiers dispatch looks the item up by.</param>
/// <param name="Requirements">Requirement IDs that define the behaviour.</param>
internal sealed record RegisterItem(
    string Id,
    string Item,
    string Kind,
    IReadOnlyList<string> InventoryEvidence,
    string Reason,
    IReadOnlyList<RegisterAlternative> Alternatives,
    string? AlternativeNote,
    RegisterBehaviour Behaviour,
    IReadOnlyList<string> RequestKeys,
    IReadOnlyList<string> Requirements);

/// <summary>The out-of-scope register.</summary>
/// <param name="Notice">The non-affiliation notice of FR-CMP-027.</param>
/// <param name="Items">The items in file order.</param>
internal sealed record Register(string Notice, IReadOnlyList<RegisterItem> Items);

/// <summary>A generated file: a path relative to the repository root and its bytes.</summary>
/// <param name="Path">Path relative to the repository root, with forward slashes.</param>
/// <param name="Content">UTF-8 bytes without a byte order mark, LF line endings.</param>
internal sealed record GeneratedFile(string Path, byte[] Content);

/// <summary>The outcome of a generator run.</summary>
/// <param name="Findings">Findings in deterministic order; any finding means no output is valid.</param>
/// <param name="Register">The parsed register, or <see langword="null"/> when reading or validation failed.</param>
/// <param name="Files">The generated files (empty when there are findings).</param>
internal sealed record GenerationResult(IReadOnlyList<Finding> Findings, Register? Register, IReadOnlyList<GeneratedFile> Files);

/// <summary>One finding of the generator, tied to a repository file.</summary>
/// <param name="Code">Stable rule code, for example <c>OS010</c>.</param>
/// <param name="File">Path relative to the repository root, with forward slashes.</param>
/// <param name="Message">Human-readable description.</param>
internal sealed record Finding(string Code, string File, string Message)
{
    /// <summary>Formats the finding as <c>file: error CODE: message</c>.</summary>
    /// <returns>The formatted finding.</returns>
    public override string ToString()
    {
        return FormattableString.Invariant($"{File}: error {Code}: {Message}");
    }
}
