// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// One entry of the <see cref="MacroRuleTable"/>: an identifier, a category, a severity, the texts that describe it and the patterns the
/// scanner applies (FR-VBA-169). The patterns are data inside the library; the entry is documented in <c>docs/vba/macro-rules.md</c>.
/// </summary>
public sealed class MacroRule
{
    private const string IdPrefix = "VBAR";
    private const int IdDigits = 3;

    internal MacroRule(
        string id,
        MacroCategory category,
        MacroSeverity severity,
        string title,
        string explanation,
        IReadOnlyList<MacroPattern> patterns,
        IReadOnlyList<VbaModuleKind>? moduleKinds = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(explanation);
        ArgumentNullException.ThrowIfNull(patterns);
        if (!TryParseNumber(id, out int number))
        {
            throw new ArgumentException("A rule identifier is VBAR followed by at least three digits, such as VBAR001.", nameof(id));
        }

        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category), category, "The category is not defined.");
        }

        if (!Enum.IsDefined(severity))
        {
            throw new ArgumentOutOfRangeException(nameof(severity), severity, "The severity is not defined.");
        }

        if (patterns.Count == 0)
        {
            throw new ArgumentException("A rule needs at least one pattern.", nameof(patterns));
        }

        Id = id;
        Number = number;
        Category = category;
        Severity = severity;
        Title = title;
        Explanation = explanation;
        Patterns = [.. patterns];
        ModuleKinds = moduleKinds is null ? [] : [.. moduleKinds];
    }

    /// <summary>Gets the identifier of the rule: <c>VBAR</c> and at least three digits, such as <c>VBAR001</c>. An identifier is never reused.</summary>
    public string Id { get; }

    /// <summary>Gets the category of the rule.</summary>
    public MacroCategory Category { get; }

    /// <summary>Gets the severity of the rule.</summary>
    public MacroSeverity Severity { get; }

    /// <summary>Gets the title of the rule, a few words.</summary>
    public string Title { get; }

    /// <summary>Gets the short explanation that every finding of the rule carries.</summary>
    public string Explanation { get; }

    /// <summary>
    /// Gets the module kinds the rule applies to, or an empty list when it applies to every module. An event handler rule applies to
    /// document and class modules only.
    /// </summary>
    public IReadOnlyList<VbaModuleKind> ModuleKinds { get; }

    /// <summary>Gets the numeric part of <see cref="Id"/>, which orders the table.</summary>
    internal int Number { get; }

    /// <summary>Gets the patterns of the rule.</summary>
    internal IReadOnlyList<MacroPattern> Patterns { get; }

    /// <summary>Returns whether the rule applies to modules of <paramref name="kind"/>.</summary>
    /// <param name="kind">The module kind.</param>
    /// <returns><see langword="true"/> when the rule applies.</returns>
    internal bool AppliesTo(VbaModuleKind kind)
    {
        if (ModuleKinds.Count == 0)
        {
            return true;
        }

        for (int i = 0; i < ModuleKinds.Count; i++)
        {
            if (ModuleKinds[i] == kind)
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Id + " " + Title;
    }

    private static bool TryParseNumber(string id, out int number)
    {
        number = 0;
        if (id.Length < IdPrefix.Length + IdDigits || id.Length > IdPrefix.Length + 9
            || !id.StartsWith(IdPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = IdPrefix.Length; i < id.Length; i++)
        {
            char c = id[i];
            if (c is < '0' or > '9')
            {
                return false;
            }

            number = (number * 10) + (c - '0');
        }

        return number > 0;
    }
}
