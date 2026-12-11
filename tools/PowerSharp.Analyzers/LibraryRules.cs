// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.CodeAnalysis;

namespace PowerSharp.Analyzers;

/// <summary>
/// The diagnostic descriptors of the PowerSharp rules for library code that are not API checklist items: culture
/// independence (FR-CORE-300) and regular expression safety (NFR-NFR-173). Like <see cref="ApiRules"/> every rule is an
/// error by default; the help link points at the library-code section of docs/api/review-guide.md.
/// </summary>
internal static class LibraryRules
{
    /// <summary>The category of every rule in this class.</summary>
    public const string Category = "PowerSharp.Library";

    // The repository URL is the placeholder of eng/Packaging.props (PowerSharpRepositoryUrl); replace both together.
    private const string GuideUrl = "https://github.com/REPLACE-WITH-OWNER/PowerSharp/blob/main/docs/api/review-guide.md#library-code-rules-psr006-and-psr007";

    /// <summary>PSR006: a number formatted or parsed with the host culture (FR-CORE-300, TR-CORE-016).</summary>
    public static readonly DiagnosticDescriptor CultureSensitiveFormatting = Create(
        "PSR006",
        "Number formatting and parsing must be culture-invariant",
        "{0} formats or parses a number with the current culture; use InvariantFormat or OoxmlValues, or pass CultureInfo.InvariantCulture (FR-CORE-300)",
        "FR-CORE-300: readers and writers format and parse numbers only through InvariantFormat or OoxmlValues. The rule reports ToString, TryFormat, Parse and TryParse on numeric types, Convert.ToString and Convert.To<Number>(string), string.Format and StringBuilder.AppendFormat with numeric arguments, and interpolated strings with numeric holes, unless the call passes CultureInfo.InvariantCulture, NumberFormatInfo.InvariantInfo or DateTimeFormatInfo.InvariantInfo. Hexadecimal formats of integers and Convert with an explicit base do not consult the culture and are accepted. A justified exception is a local pragma with the reason.");

    /// <summary>PSR007: a <c>Regex</c> created or evaluated without a match timeout (NFR-NFR-173).</summary>
    public static readonly DiagnosticDescriptor RegexWithoutTimeout = Create(
        "PSR007",
        "Regex must have a match timeout",
        "{0} has no match timeout; pass a finite TimeSpan (200 ms by default) and RegexOptions.NonBacktracking where the semantics allow it (NFR-NFR-173)",
        "NFR-NFR-173: regular expressions evaluated on untrusted input or patterns use a timeout (default 200 ms) and RegexOptions.NonBacktracking where the semantics allow it. Library code treats every document and every pattern as untrusted, so the rule reports each Regex constructor, static Regex method and [GeneratedRegex] attribute without a finite timeout; Regex.InfiniteMatchTimeout counts as none. A justified exception is a local pragma with the reason.");

    private static DiagnosticDescriptor Create(string id, string title, string messageFormat, string description)
    {
        return new DiagnosticDescriptor(
            id,
            title,
            messageFormat,
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: description,
            helpLinkUri: GuideUrl);
    }
}
