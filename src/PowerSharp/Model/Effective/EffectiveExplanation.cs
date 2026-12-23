// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace PowerSharp;

/// <summary>What one level of an inheritance chain held for an element when its effective value was explained.</summary>
/// <remarks>The names are stable: they appear in explanations, in the JSON of agent views and in test expectations.</remarks>
public enum EffectiveStepState
{
    /// <summary>The level does not exist for the element, for example a shape without a matching layout placeholder.</summary>
    Absent = 0,

    /// <summary>The level exists but does not declare the property, so the next level decides ("inherit").</summary>
    Inherit = 1,

    /// <summary>The level declares the property; its value may itself be <see langword="null"/> where the property is optional.</summary>
    Declared = 2,

    /// <summary>The level holds a value that has no effect by the rules of the property, for example <c>a:defPPr</c> of a list style, which PowerPoint ignores.</summary>
    Ignored = 3,
}

/// <summary>
/// One level of an <see cref="EffectiveExplanation"/>: the level, the node it consulted, whether it declares the property
/// and the value it declares.
/// </summary>
public readonly record struct EffectiveExplanationStep
{
    /// <summary>Initializes a step.</summary>
    /// <param name="level">The level.</param>
    /// <param name="node">The node consulted, or <see langword="null"/>.</param>
    /// <param name="state">What the level holds.</param>
    /// <param name="value">The declared value, or <see langword="null"/> when the level does not declare one.</param>
    /// <param name="isEffective">Whether this step supplies the effective value.</param>
    internal EffectiveExplanationStep(SourceLevel level, ModelNode? node, EffectiveStepState state, object? value, bool isEffective)
    {
        Level = level;
        Node = node;
        State = state;
        Value = value;
        IsEffective = isEffective;
    }

    /// <summary>Gets the level of the chain; the last step of every explanation is <see cref="SourceLevel.BuiltInDefault"/>.</summary>
    public SourceLevel Level { get; }

    /// <summary>
    /// Gets the node the level consulted: the element itself, a layout or master placeholder, a style part and so on. It is
    /// <see langword="null"/> when the level does not exist for the element, for the built-in default and for levels whose
    /// data is not held by a model node.
    /// </summary>
    public ModelNode? Node { get; }

    /// <summary>Gets what the level holds: absent, inherit or declared. The built-in default is always declared.</summary>
    public EffectiveStepState State { get; }

    /// <summary>
    /// Gets the value the level declares, or <see langword="null"/> when <see cref="State"/> is not
    /// <see cref="EffectiveStepState.Declared"/>. A declared value may itself be <see langword="null"/>.
    /// </summary>
    public object? Value { get; }

    /// <summary>
    /// Gets a value indicating whether this step supplies the effective value: the first declared level, or the built-in
    /// default when no level declares the property. Exactly one step of an explanation is effective.
    /// </summary>
    public bool IsEffective { get; }

    /// <summary>
    /// Returns the step as one line, for example <c>Master: Placeholder 'Title 1' declares 44 (effective)</c>. Numbers are
    /// formatted with the invariant culture.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        AppendTo(text);
        return text.ToString();
    }

    internal void AppendTo(StringBuilder text)
    {
        text.Append(EffectiveText.Level(Level)).Append(':');
        if (Node is not null)
        {
            text.Append(' ').Append(Node.DiagnosticName);
        }

        switch (State)
        {
            case EffectiveStepState.Absent:
                text.Append(" absent");
                break;
            case EffectiveStepState.Inherit:
                text.Append(" inherits");
                break;
            case EffectiveStepState.Ignored:
                text.Append(" declares ").Append(EffectiveText.Value(Value)).Append(" (ignored)");
                break;
            default:
                text.Append(Level == SourceLevel.BuiltInDefault ? " " : " declares ").Append(EffectiveText.Value(Value));
                break;
        }

        if (IsEffective)
        {
            text.Append(" (effective)");
        }
    }
}

/// <summary>
/// Why an effective value is what it is: every level of the property's inheritance chain, strongest first, with what each
/// level holds for the element, followed by the built-in default (spec 01 section 6.3, FR-ARC-030, T01.06.03).
/// </summary>
/// <remarks>
/// <para>
/// The area types return explanations from their <c>Explain(property)</c> and <c>GetEffectiveExplained(property)</c>
/// methods; diagnostics, the CLI and agent views (<c>DeckView</c>, spec 38, and the explain reads of spec 11 FR-TXT-141
/// and FR-TXT-146) render them. The explanation lists every level, not only those up to the one that supplies the value,
/// so a reader can see what an override hides.
/// </para>
/// <para>
/// Explaining is pure: it reads the model, changes nothing (the presentation version stays the same) and gives the same
/// steps for the same model version. Its effective step always agrees with the cached effective value of the same version.
/// <see cref="ToString"/> is deterministic and culture-invariant.
/// </para>
/// </remarks>
public sealed class EffectiveExplanation
{
    private readonly EffectiveExplanationStep[] _steps;

    /// <summary>Initializes an explanation.</summary>
    /// <param name="property">The name of the property.</param>
    /// <param name="steps">The steps, ending with the built-in default; exactly one is effective.</param>
    /// <param name="effectiveStepIndex">The index of the effective step.</param>
    internal EffectiveExplanation(string property, EffectiveExplanationStep[] steps, int effectiveStepIndex)
    {
        Property = property;
        _steps = steps;
        EffectiveStepIndex = effectiveStepIndex;
        Steps = new ReadOnlyCollection<EffectiveExplanationStep>(steps);
    }

    /// <summary>Gets the name of the property, as the owning chapter declares it (for example <c>size</c>).</summary>
    public string Property { get; }

    /// <summary>Gets the effective value: the value of the effective step.</summary>
    public object? Value => _steps[EffectiveStepIndex].Value;

    /// <summary>Gets the level that supplied the effective value.</summary>
    public SourceLevel Source => _steps[EffectiveStepIndex].Level;

    /// <summary>Gets the node that declared the effective value, or <see langword="null"/> when no node did.</summary>
    public ModelNode? SourceNode => _steps[EffectiveStepIndex].Node;

    /// <summary>Gets the levels of the chain in the order they are consulted, strongest first, ending with the built-in default.</summary>
    public IReadOnlyList<EffectiveExplanationStep> Steps { get; }

    /// <summary>Gets the index in <see cref="Steps"/> of the step that supplies the effective value.</summary>
    public int EffectiveStepIndex { get; }

    /// <summary>
    /// Returns the explanation as text: a first line with the property, the effective value and its level, then one
    /// numbered line per step. Lines end with a line feed, numbers use the invariant culture, and the same model gives the
    /// same text.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        EffectiveExplanationStep effective = _steps[EffectiveStepIndex];
        text.Append(Property).Append(" = ").Append(EffectiveText.Value(effective.Value))
            .Append(" (").Append(EffectiveText.Level(effective.Level));
        if (effective.Node is not null)
        {
            text.Append(", ").Append(effective.Node.DiagnosticName);
        }

        text.Append(')');
        for (int i = 0; i < _steps.Length; i++)
        {
            text.Append('\n').Append("  ").Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(". ");
            _steps[i].AppendTo(text);
        }

        return text.ToString();
    }
}

/// <summary>The stable, culture-invariant text forms of effective values and source levels used by explanations.</summary>
internal static class EffectiveText
{
    /// <summary>
    /// Returns the text of a value: <c>null</c>, <c>true</c> or <c>false</c>, the invariant-culture form of a formattable
    /// value (numbers, units, enumerations), otherwise the value's own text.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string Value(object? value)
    {
        return value switch
        {
            null => "null",
            bool flag => flag ? "true" : "false",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty,
        };
    }

    /// <summary>Returns the stable name of a level, the same as its member name.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The name.</returns>
    /// <remarks>
    /// <see cref="Enum.ToString()"/> allocates and depends on metadata; the names are part of the stable vocabulary of
    /// explanations, so they are spelled out.
    /// </remarks>
    public static string Level(SourceLevel level)
    {
        return level switch
        {
            SourceLevel.Declared => "Declared",
            SourceLevel.ListStyle => "ListStyle",
            SourceLevel.Placeholder => "Placeholder",
            SourceLevel.Layout => "Layout",
            SourceLevel.Master => "Master",
            SourceLevel.ShapeStyle => "ShapeStyle",
            SourceLevel.MasterTextStyle => "MasterTextStyle",
            SourceLevel.PresentationDefault => "PresentationDefault",
            SourceLevel.Theme => "Theme",
            SourceLevel.BuiltInDefault => "BuiltInDefault",
            SourceLevel.PresentationPoint => "PresentationPoint",
            SourceLevel.ColorsDefinition => "ColorsDefinition",
            SourceLevel.QuickStyle => "QuickStyle",
            SourceLevel.Inherited => "Inherited",
            SourceLevel.Automatic => "Automatic",
            _ => ((int)level).ToString(CultureInfo.InvariantCulture),
        };
    }
}
