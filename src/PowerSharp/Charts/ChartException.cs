// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Charts;

/// <summary>
/// The base of the exceptions of the chart model (spec 16 section 8.2, IR-CHM-004). They are thrown only for caller errors; every other problem in
/// a loaded chart is a diagnostic (FR-CHM-906).
/// </summary>
/// <remarks>
/// <para>
/// The exception carries the registered code of the failure (<see cref="PowerSharpException.Code"/>) and, when there is one, the chart element the
/// failure is about as text (<see cref="ElementReference"/>), for example <c>/c:chartSpace/c:chart/c:plotArea/c:barChart/c:ser[2]</c> or the element
/// reference of the agent interface. The cell exceptions of the workbook model derive from <see cref="Spreadsheet.ChartWorkbookException"/> and carry the cell
/// instead. Text that comes from a document must be passed through <see cref="MessageText.Sanitize(string?)"/> by the code that builds a message; this
/// class does that for the element reference it is given.
/// </para>
/// </remarks>
public class ChartException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure. It must not be <c>default</c>.</param>
    /// <param name="message">The message, on one line.</param>
    /// <param name="elementReference">The chart element the failure is about, or <see langword="null"/> when there is none.</param>
    /// <param name="location">Where in the source the failure was found, or <see langword="null"/>.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public ChartException(DiagnosticCode code, string message, string? elementReference = null, DiagnosticLocation? location = null, Exception? innerException = null)
        : base(code, WithElement(message, elementReference), location, innerException)
    {
        ElementReference = elementReference;
    }

    /// <summary>Gets the chart element that the failure is about, or <see langword="null"/> when there is none.</summary>
    public string? ElementReference { get; }

    /// <summary>Appends the element to a message when there is one.</summary>
    private protected static string WithElement(string message, string? elementReference)
    {
        ArgumentNullException.ThrowIfNull(message);
        return string.IsNullOrEmpty(elementReference)
            ? message
            : message + " (element " + MessageText.Sanitize(elementReference) + ")";
    }
}

/// <summary>
/// The rule of spec 16 section 6.5 that a combination of chart types or groups violates (FR-CHM-240).
/// </summary>
public enum ChartCombinationRule
{
    /// <summary>A 3D group must be the only group of its plot area (R1).</summary>
    Mixed2DAnd3D = 0,

    /// <summary>The axes of the groups cannot be combined: pie-family groups and radar groups stay alone or with their own kind, scatter series need an axis group without category-based groups (R4, R5, R7).</summary>
    AxesNotCombinable = 1,

    /// <summary>The group types cannot be combined: bubble and surface groups are alone, a stock group pairs only with one bar group (R3, R6).</summary>
    TypeNotCombinable = 2,

    /// <summary>A chart has at most two axis groups and at most one group of a kind per axis group (R7).</summary>
    TooManyAxisGroups = 3,

    /// <summary>An extended chart holds only extended series of one layout; the only pairing allowed is a clustered column with a Pareto line (R2).</summary>
    ExtendedNotCombinable = 4,
}

/// <summary>
/// The exception thrown when an editing operation would combine chart types or groups against the rules of spec 16 section 6.5 (FR-CHM-240). It
/// replaces the inventoried <c>CannotCombine2DAnd3DChartsException</c> and <c>AxesCompositionNotCombinableException</c>. The chart is left unchanged.
/// It carries the code PSA1603 (<c>CombinationNotAllowed</c>).
/// </summary>
public sealed class ChartCombinationException : ChartException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="rule">The rule that the operation violates.</param>
    /// <param name="requested">The chart type that the operation asked for.</param>
    /// <param name="conflicting">The kind of the group that the requested type conflicts with, or <see langword="null"/> when the rule names no group.</param>
    /// <param name="elementReference">The chart element the operation was applied to, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/>, <paramref name="requested"/> or <paramref name="conflicting"/> is not a member of its enumeration.</exception>
    public ChartCombinationException(ChartCombinationRule rule, ChartType requested, ChartGroupKind? conflicting = null, string? elementReference = null)
        : base(ChartDiagnostics.CombinationNotAllowedCode, BuildMessage(rule, requested, conflicting), elementReference)
    {
        Rule = rule;
        Requested = requested;
        Conflicting = conflicting;
    }

    /// <summary>Gets the rule that the operation violates.</summary>
    public ChartCombinationRule Rule { get; }

    /// <summary>Gets the chart type that the operation asked for.</summary>
    public ChartType Requested { get; }

    /// <summary>Gets the kind of the group that the requested type conflicts with, or <see langword="null"/> when the rule names no group.</summary>
    public ChartGroupKind? Conflicting { get; }

    private static string BuildMessage(ChartCombinationRule rule, ChartType requested, ChartGroupKind? conflicting)
    {
        if (!Enum.IsDefined(rule))
        {
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "The value is not a member of ChartCombinationRule.");
        }

        if (!Enum.IsDefined(requested))
        {
            throw new ArgumentOutOfRangeException(nameof(requested), requested, "The value is not a member of ChartType.");
        }

        if (conflicting is { } kind && !Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(conflicting), conflicting, "The value is not a member of ChartGroupKind.");
        }

        string reason = rule switch
        {
            ChartCombinationRule.Mixed2DAnd3D => "a 3D group cannot share its plot area with another group",
            ChartCombinationRule.AxesNotCombinable => "the axes of the groups cannot be combined",
            ChartCombinationRule.TypeNotCombinable => "the group types cannot be combined",
            ChartCombinationRule.TooManyAxisGroups => "a chart has at most two axis groups and one group of a kind per axis group",
            _ => "an extended chart holds only extended series of one layout",
        };

        string subject = "The chart type " + requested.ToString() + " cannot be combined (" + rule.ToString() + "): " + reason;
        return conflicting is { } group ? subject + "; conflicting group " + group.ToString() + "." : subject + ".";
    }
}
