// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp;

/// <summary>
/// An effective (inherited and resolved) value together with where it came from: the <see cref="SourceLevel"/> of the
/// chain that supplied it and the model node that declared it (spec 01 section 6.3, FR-ARC-030).
/// </summary>
/// <typeparam name="T">The type of the value, for example <c>Length</c> or a whole fill.</typeparam>
/// <remarks>
/// <para>
/// Effective values are immutable snapshots returned by the <c>GetEffective…()</c> methods of the model. Changing the model
/// never changes a snapshot already returned; read the effective value again to see the change. Writing to a snapshot is
/// not possible, so a caller cannot write into an inherited level by accident: set the declared property of the element
/// instead.
/// </para>
/// <para>
/// The library creates effective values; <see langword="default"/> of this type is not a resolved value.
/// </para>
/// </remarks>
public readonly struct EffectiveValue<T> : IEquatable<EffectiveValue<T>>
{
    /// <summary>Initializes an effective value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="source">The level that supplied the value.</param>
    /// <param name="sourceNode">The node that declared the value, or <see langword="null"/> when no node did.</param>
    internal EffectiveValue(T value, SourceLevel source, ModelNode? sourceNode)
    {
        Value = value;
        Source = source;
        SourceNode = sourceNode;
    }

    /// <summary>Gets the effective value.</summary>
    public T Value { get; }

    /// <summary>Gets the level of the inheritance chain that supplied <see cref="Value"/>.</summary>
    public SourceLevel Source { get; }

    /// <summary>
    /// Gets the model node that declared <see cref="Value"/>: the element itself, a layout or master placeholder, a style
    /// part and so on. It is <see langword="null"/> for <see cref="SourceLevel.BuiltInDefault"/> and for levels whose data
    /// is not held by a model node.
    /// </summary>
    public ModelNode? SourceNode { get; }

    /// <summary>Returns whether two effective values have equal values, the same level and the same source node.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> when the values are equal.</returns>
    public static bool operator ==(EffectiveValue<T> left, EffectiveValue<T> right)
    {
        return left.Equals(right);
    }

    /// <summary>Returns whether two effective values differ in value, level or source node.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns><see langword="true"/> when the values differ.</returns>
    public static bool operator !=(EffectiveValue<T> left, EffectiveValue<T> right)
    {
        return !left.Equals(right);
    }

    /// <summary>
    /// Returns whether <paramref name="other"/> has an equal <see cref="Value"/> (default equality of
    /// <typeparamref name="T"/>), the same <see cref="Source"/> and the same <see cref="SourceNode"/> (reference identity).
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns><see langword="true"/> when the values are equal.</returns>
    public bool Equals(EffectiveValue<T> other)
    {
        return Source == other.Source
            && ReferenceEquals(SourceNode, other.SourceNode)
            && EqualityComparer<T>.Default.Equals(Value, other.Value);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is EffectiveValue<T> other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Value, Source, SourceNode);
    }

    /// <summary>
    /// Returns the value and its level, for example <c>18 (Master)</c>. Numbers are formatted with the invariant culture.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        string value = Value switch
        {
            null => "null",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => Value.ToString() ?? string.Empty,
        };

        return value + " (" + SourceLevelName(Source) + ")";
    }

    // Enum.ToString is reflection-free on NativeAOT but allocates and depends on metadata; the names are part of the
    // stable vocabulary of explanations, so they are spelled out.
    private static string SourceLevelName(SourceLevel level)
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
            _ => ((int)level).ToString(CultureInfo.InvariantCulture),
        };
    }
}
