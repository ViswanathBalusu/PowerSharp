// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Reporting;

/// <summary>
/// One finding of any check of a deck in one common shape (spec 40 FR-ENH-180), so that one writer serves lint, inspection, security and conformance
/// results. <see cref="FindingAdapters"/> makes it from the findings of each check.
/// </summary>
/// <remarks>
/// A finding is immutable. Control characters, bidirectional formatting characters and unpaired surrogates in <see cref="Message"/> and
/// <see cref="PartNames"/> are kept as visible <c>\uXXXX</c> escapes, and the texts of <see cref="Properties"/> are also truncated, because all three can
/// hold text of the file.
/// </remarks>
public sealed class Finding
{
    /// <summary>Creates a finding.</summary>
    /// <param name="ruleId">The rule: a code of the code catalog such as <c>PSL3801</c>, or a name for a check without a code.</param>
    /// <param name="level">How serious the finding is.</param>
    /// <param name="message">What is wrong, as one English sentence or more.</param>
    /// <param name="refs">The refs of the elements concerned, the main one first, or <see langword="null"/> for none.</param>
    /// <param name="partNames">The names of the package parts concerned, the main one first, or <see langword="null"/> for none.</param>
    /// <param name="properties">What was measured, with a different name for each value, or <see langword="null"/> for none.</param>
    /// <param name="suggestedOps">The operations that fix the problem as one batch in this order, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="ruleId"/> or <paramref name="message"/> is <see langword="null"/>, empty or white space; a list has a <see langword="null"/> entry; or two
    /// properties have the same name.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a member of <see cref="DiagnosticSeverity"/>.</exception>
    public Finding(
        string ruleId,
        DiagnosticSeverity level,
        string message,
        IEnumerable<ElementRef>? refs = null,
        IEnumerable<string>? partNames = null,
        IEnumerable<LintValue>? properties = null,
        IEnumerable<DeckOperation>? suggestedOps = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!Enum.IsDefined(level))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The value is not a member of DiagnosticSeverity.");
        }

        RuleId = ruleId;
        Level = level;
        Message = MessageText.Escape(message);
        Refs = Copy(refs, nameof(refs));
        PartNames = Array.AsReadOnly(Array.ConvertAll([.. Copy(partNames, nameof(partNames))], static name => MessageText.Escape(name)));
        Properties = Copy(properties, nameof(properties));
        SuggestedOps = Copy(suggestedOps, nameof(suggestedOps));

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (LintValue property in Properties)
        {
            if (!names.Add(property.Name))
            {
                throw new ArgumentException("The property '" + property.Name + "' is given twice.", nameof(properties));
            }
        }
    }

    /// <summary>Gets the rule: a code that <see cref="PowerSharp.Diagnostics.CodeCatalog"/> explains, or a name for a check without a code.</summary>
    public string RuleId { get; }

    /// <summary>Gets how serious the finding is.</summary>
    public DiagnosticSeverity Level { get; }

    /// <summary>Gets what is wrong, in English.</summary>
    public string Message { get; }

    /// <summary>Gets the refs of the elements concerned; empty for a finding that the model cannot place.</summary>
    public IReadOnlyList<ElementRef> Refs { get; }

    /// <summary>Gets the names of the package parts concerned, for example <c>/ppt/slides/slide3.xml</c>; empty when they are not known.</summary>
    public IReadOnlyList<string> PartNames { get; }

    /// <summary>Gets what was measured, each value with its own name.</summary>
    public IReadOnlyList<LintValue> Properties { get; }

    /// <summary>Gets the operations that fix the problem when they are applied as one batch in this order; empty when there is no mechanical fix.</summary>
    public IReadOnlyList<DeckOperation> SuggestedOps { get; }

    /// <summary>Returns the finding as one line, for example <c>PSL3801 Warning slide:257: Slide has no title.</c></summary>
    /// <returns>The line.</returns>
    public override string ToString()
    {
        string where = Refs.Count > 0 ? " " + Refs[0].ToString() : PartNames.Count > 0 ? " " + PartNames[0] : string.Empty;
        return RuleId + " " + Level.ToString() + where + ": " + Message;
    }

    private static ReadOnlyCollection<T> Copy<T>(IEnumerable<T>? items, string name)
        where T : class
    {
        T[] copy = items is null ? [] : [.. items];
        for (int i = 0; i < copy.Length; i++)
        {
            if (copy[i] is null)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The entry at index {i} is null."), name);
            }
        }

        return Array.AsReadOnly(copy);
    }
}
