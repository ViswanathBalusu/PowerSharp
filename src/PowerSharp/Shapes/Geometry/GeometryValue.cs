// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// An operand of a guide formula, a path point or a handle limit: a signed integer literal or the name of a guide (spec 09
/// section 3.5, <c>ST_AdjCoordinate</c> and <c>ST_AdjAngle</c>, ECMA-376 Part 1 section 20.1.9.11).
/// </summary>
/// <remarks>
/// <para>
/// The name is that of a built-in guide (spec 09 section 6.6), an adjust value or an earlier guide; resolving it is the work of the
/// evaluator, so a value holds any well-formed name. The text form is the file form: the literal as invariant decimal digits with a
/// minus sign when negative, or the name. <see cref="ToString()"/> does not depend on the culture. The default value is the literal 0.
/// </para>
/// <para>
/// Literals read from formulas are limited to +/-<see cref="MaxLiteralMagnitude"/> (the range of the preset tables of
/// tools/GeometryGen); <see cref="Of(long)"/> accepts any <see cref="long"/> and a validation step reports the ones the file format cannot hold.
/// </para>
/// </remarks>
public readonly record struct GeometryValue
{
    /// <summary>The largest magnitude of a literal that formula text may hold, 2^40; the preset tables use the same limit.</summary>
    public const long MaxLiteralMagnitude = 1L << 40;

    private GeometryValue(long literal, string? guideName)
    {
        Literal = literal;
        GuideName = guideName;
    }

    /// <summary>Gets the literal, or 0 when the value is a guide reference.</summary>
    public long Literal { get; }

    /// <summary>Gets the name of the referenced guide, or <see langword="null"/> when the value is a literal.</summary>
    public string? GuideName { get; }

    /// <summary>Gets a value that tells whether the value is a literal; the default value is the literal 0.</summary>
    public bool IsLiteral => GuideName is null;

    /// <summary>Gets a value that tells whether the value references a guide by name.</summary>
    public bool IsGuide => GuideName is not null;

    /// <summary>Creates a literal value.</summary>
    /// <param name="literal">The literal.</param>
    /// <returns>The value.</returns>
    public static GeometryValue Of(long literal)
    {
        return new GeometryValue(literal, null);
    }

    /// <summary>Creates a reference to a guide by name.</summary>
    /// <param name="name">The guide name: one or more printable ASCII characters (<c>!</c> to <c>~</c>), which is what the formula text holds between spaces.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or has a character that a formula operand cannot hold, such as a space.</exception>
    public static GeometryValue Guide(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0)
        {
            throw new ArgumentException("A guide name must not be empty.", nameof(name));
        }

        int bad = FindInvalidNameCharacter(name);
        if (bad >= 0)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A guide name holds printable ASCII characters only; the character at index {bad} is not one."),
                nameof(name));
        }

        return new GeometryValue(0, name);
    }

    /// <summary>Writes the value as the file does: the literal in invariant decimal digits, or the guide name.</summary>
    /// <returns>The text of the value.</returns>
    public override string ToString()
    {
        return GuideName ?? Literal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Reads one operand token: a signed integer literal (<c>-5400000</c>, <c>+3</c>) or a guide name.</summary>
    /// <param name="token">The token, without separators.</param>
    /// <param name="value">The operand when the token is well formed.</param>
    /// <param name="reason">The reason when it is not.</param>
    /// <returns><see langword="true"/> when the token is a literal in range or a valid name.</returns>
    internal static bool TryParseOperand(ReadOnlySpan<char> token, out GeometryValue value, [NotNullWhen(false)] out string? reason)
    {
        value = default;
        if (token.IsEmpty)
        {
            reason = "an operand is empty";
            return false;
        }

        if (IsInteger(token))
        {
            if (!long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long literal) || literal is < -MaxLiteralMagnitude or > MaxLiteralMagnitude)
            {
                reason = "the literal is out of range (at most 2^40 in magnitude)";
                return false;
            }

            value = new GeometryValue(literal, null);
            reason = null;
            return true;
        }

        int bad = FindInvalidNameCharacter(token);
        if (bad >= 0)
        {
            reason = "the guide name has a character other than printable ASCII";
            return false;
        }

        value = new GeometryValue(0, token.ToString());
        reason = null;
        return true;
    }

    // An optional sign and at least one ASCII digit: the shape of ST_Coordinate text. Anything else, such as 3cd4, is a name.
    private static bool IsInteger(ReadOnlySpan<char> token)
    {
        int start = token[0] is '-' or '+' ? 1 : 0;
        if (start == token.Length)
        {
            return false;
        }

        for (int i = start; i < token.Length; i++)
        {
            if (!char.IsAsciiDigit(token[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static int FindInvalidNameCharacter(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] is < '!' or > '~')
            {
                return i;
            }
        }

        return -1;
    }
}
