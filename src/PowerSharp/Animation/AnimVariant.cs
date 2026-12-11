// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>
/// A typed value of an animation (<c>CT_TLAnimVariant</c>, spec 20 section 3.5, FR-ANI-064, SR-ANI-064): exactly one of a boolean
/// (<see cref="BoolVariant"/>), an integer (<see cref="IntVariant"/>), a floating-point number (<see cref="FloatVariant"/>), a
/// string (<see cref="StringVariant"/>) or a color (<see cref="ColorVariant"/>). It is the value of a keyframe (<c>p:val</c>), of a
/// set behavior (<c>p:to</c>) and the progress of an effect behavior (<c>p:progress</c>).
/// </summary>
/// <remarks>
/// The kinds are the five choices of the schema, so only the model of this library derives from this type. Every kind is an
/// immutable record with value equality. A string that holds a number is a formula when the attribute is numeric (spec 20 section
/// 6.6); the variant does not interpret it.
/// </remarks>
[ModelHierarchy]
public abstract record AnimVariant
{
    private protected AnimVariant()
    {
    }
}

/// <summary>A boolean value (<c>p:boolVal@val</c>).</summary>
/// <param name="Value">The value.</param>
public sealed record BoolVariant(bool Value) : AnimVariant;

/// <summary>An integer value (<c>p:intVal@val</c>).</summary>
/// <param name="Value">The value.</param>
public sealed record IntVariant(int Value) : AnimVariant;

/// <summary>A floating-point value (<c>p:fltVal@val</c>); NaN and the infinities are values of the schema type and are kept.</summary>
/// <param name="Value">The value.</param>
public sealed record FloatVariant(float Value) : AnimVariant;

/// <summary>A string value (<c>p:strVal@val</c>), kept as written; numeric strings are formulas where the attribute is numeric (spec 20 section 6.6).</summary>
public sealed record StringVariant : AnimVariant
{
    /// <summary>Initializes a string value.</summary>
    /// <param name="value">The text, which may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public StringVariant(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    /// <summary>Gets the text.</summary>
    public string Value { get; }
}

/// <summary>A color value (<c>p:clrVal</c>), kept as the file declares it, before it is resolved against a theme.</summary>
public sealed record ColorVariant : AnimVariant
{
    /// <summary>Initializes a color value.</summary>
    /// <param name="value">The color.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public ColorVariant(ColorSpec value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    /// <summary>Gets the color.</summary>
    public ColorSpec Value { get; }
}
