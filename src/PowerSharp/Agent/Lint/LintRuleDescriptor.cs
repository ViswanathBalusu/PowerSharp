// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>What a lint rule is run on.</summary>
/// <remarks>The values are stable: new targets are only ever appended.</remarks>
public enum LintRuleTarget
{
    /// <summary>The rule runs once and looks at the whole deck, for example for duplicate slide titles.</summary>
    Deck = 0,

    /// <summary>The rule runs once per slide, hidden slides included, and looks at that slide and its notes.</summary>
    Slide = 1,
}

/// <summary>
/// What a lint rule declares about itself (spec 38 section 7, FR-AIX-161): its code, what it runs on, its thresholds, whether it needs
/// layout and whether it runs unless it is enabled.
/// </summary>
/// <remarks>
/// The name, default severity, message template, remediation and help address come from the code registry through <see cref="Info"/>, so
/// that a rule and its catalog entry cannot disagree. A descriptor is immutable.
/// </remarks>
public sealed class LintRuleDescriptor
{
    private readonly LintThreshold[] _thresholds;

    /// <summary>Creates a descriptor.</summary>
    /// <param name="id">The code of the rule, <c>PSL</c> and four digits, registered as an active lint rule in the code registry.</param>
    /// <param name="target">What the rule runs on.</param>
    /// <param name="thresholds">The thresholds of the rule, with different names, or <see langword="null"/> for none.</param>
    /// <param name="requiresLayout">
    /// Whether the rule needs layout measurements. Without a module that provides them (<see cref="ILintRuleModule.ProvidesLayout"/>) the
    /// linter skips the rule and says so in a note.
    /// </param>
    /// <param name="enabledByDefault">Whether the rule runs unless the options disable it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is not the code of an active lint rule, or <paramref name="thresholds"/> contains <see langword="null"/> or
    /// the same name twice.
    /// </exception>
    public LintRuleDescriptor(
        string id,
        LintRuleTarget target,
        IReadOnlyList<LintThreshold>? thresholds = null,
        bool requiresLayout = false,
        bool enabledByDefault = true)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!IsRuleId(id, out DiagnosticCode code) || !CodeCatalog.TryGet(code, out CodeInfo? info) || info.IsRetired)
        {
            throw new ArgumentException("The code '" + MessageText.Sanitize(id) + "' is not an active lint rule of the code registry.", nameof(id));
        }

        if (target is not (LintRuleTarget.Deck or LintRuleTarget.Slide))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "The target is not a defined value.");
        }

        _thresholds = thresholds is null ? [] : [.. thresholds];
        for (int i = 0; i < _thresholds.Length; i++)
        {
            if (_thresholds[i] is not { } threshold)
            {
                throw new ArgumentException("The thresholds must not contain null.", nameof(thresholds));
            }

            if (IndexOfThreshold(threshold.Name) < i)
            {
                throw new ArgumentException("The threshold '" + threshold.Name + "' is declared twice.", nameof(thresholds));
            }
        }

        Id = id;
        Info = info;
        Target = target;
        Thresholds = _thresholds.AsReadOnly();
        RequiresLayout = requiresLayout;
        EnabledByDefault = enabledByDefault;
    }

    /// <summary>Gets the code of the rule, for example <c>PSL3801</c>.</summary>
    public string Id { get; }

    /// <summary>Gets the catalog entry of the code: name, message template, remediation and help address.</summary>
    public CodeInfo Info { get; }

    /// <summary>Gets the severity of the rule's findings unless the options override it, as the code registry has it.</summary>
    public DiagnosticSeverity DefaultSeverity => Info.Severity ?? DiagnosticSeverity.Warning;

    /// <summary>Gets what the rule runs on.</summary>
    public LintRuleTarget Target { get; }

    /// <summary>Gets the thresholds of the rule, in declaration order.</summary>
    public IReadOnlyList<LintThreshold> Thresholds { get; }

    /// <summary>Gets a value indicating whether the rule needs layout measurements.</summary>
    public bool RequiresLayout { get; }

    /// <summary>Gets a value indicating whether the rule runs unless the options disable it.</summary>
    public bool EnabledByDefault { get; }

    /// <summary>Returns the code.</summary>
    /// <returns>The value of <see cref="Id"/>.</returns>
    public override string ToString()
    {
        return Id;
    }

    /// <summary>Tells whether a text has the form of a lint rule code: <c>PSL</c> and four digits.</summary>
    /// <param name="id">The text.</param>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    internal static bool IsRuleId(string? id, out DiagnosticCode code)
    {
        return DiagnosticCode.TryParse(id, null, out code) && code.Kind == DiagnosticCodeKind.LintRule;
    }

    /// <summary>Returns the position of a threshold in <see cref="Thresholds"/>.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The position, or -1 when the rule does not declare the threshold.</returns>
    internal int IndexOfThreshold(string name)
    {
        return Array.FindIndex(_thresholds, threshold => string.Equals(threshold.Name, name, StringComparison.Ordinal));
    }
}
