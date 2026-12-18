// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Export.Svg;

/// <summary>
/// The validation of what a callback sets (spec 29 FR-SVG-087) and its translation into the attributes of the element, shared by the shape and
/// the text-span context: class tokens are <c>^[A-Za-z_][A-Za-z0-9_-]*$</c>, data names are <c>^[a-z][a-z0-9-]*$</c> and are written as
/// <c>data-&lt;name&gt;</c>, and an ARIA label is any text. Invalid values throw <see cref="ArgumentException"/> at the call.
/// </summary>
internal static class SvgCallbackValues
{
    /// <summary>Checks a class token.</summary>
    /// <param name="className">The token.</param>
    /// <param name="parameterName">The name of the parameter that holds it, for the exception.</param>
    /// <exception cref="ArgumentNullException"><paramref name="className"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="className"/> is not a class token of FR-SVG-087.</exception>
    public static void ValidateClass(string className, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(className, parameterName);
        if (className.Length == 0 || !(IsAsciiLetter(className[0]) || className[0] == '_'))
        {
            throw new ArgumentException("A class token starts with a letter or '_' and holds letters, digits, '_' and '-' only.", parameterName);
        }

        foreach (char c in className.AsSpan(1))
        {
            if (!(IsAsciiLetter(c) || IsAsciiDigit(c) || c is '_' or '-'))
            {
                throw new ArgumentException("A class token starts with a letter or '_' and holds letters, digits, '_' and '-' only.", parameterName);
            }
        }
    }

    /// <summary>Checks the name of a data attribute, without the <c>data-</c> prefix.</summary>
    /// <param name="name">The name.</param>
    /// <param name="parameterName">The name of the parameter that holds it, for the exception.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a data name of FR-SVG-087, or is <c>ref</c>, whose attribute <c>data-ref</c> the exporter writes (FR-SVG-015).</exception>
    public static void ValidateDataName(string name, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(name, parameterName);
        if (name.Length == 0 || name[0] is < 'a' or > 'z')
        {
            throw new ArgumentException("A data name starts with a lower-case letter and holds lower-case letters, digits and '-' only.", parameterName);
        }

        foreach (char c in name.AsSpan(1))
        {
            if (!(c is >= 'a' and <= 'z' || IsAsciiDigit(c) || c == '-'))
            {
                throw new ArgumentException("A data name starts with a lower-case letter and holds lower-case letters, digits and '-' only.", parameterName);
            }
        }

        if (name == "ref")
        {
            throw new ArgumentException("The attribute data-ref is written by the exporter and holds the ref of the element.", parameterName);
        }
    }

    /// <summary>Adds a class token to the <c>class</c> attribute of an element, after the tokens that are there; a token that is already there is not added again.</summary>
    /// <param name="group">The element's attributes.</param>
    /// <param name="className">The token; valid.</param>
    public static void AddClass(SvgShapeGroup group, string className)
    {
        ValidateClass(className, nameof(className));
        string? current = FindAttribute(group, "class");
        if (current is null)
        {
            group.SetAttribute("class", className);
            return;
        }

        foreach (Range range in current.AsSpan().Split(' '))
        {
            if (current.AsSpan(range).SequenceEqual(className))
            {
                return;
            }
        }

        group.SetAttribute("class", current + " " + className);
    }

    /// <summary>Sets a <c>data-*</c> attribute of an element, replacing a value that an earlier call set.</summary>
    /// <param name="group">The element's attributes.</param>
    /// <param name="name">The data name, without the prefix.</param>
    /// <param name="value">The value, any text.</param>
    public static void SetData(SvgShapeGroup group, string name, string value)
    {
        ValidateDataName(name, nameof(name));
        ArgumentNullException.ThrowIfNull(value);
        group.SetAttribute("data-" + name, value);
    }

    private static string? FindAttribute(SvgShapeGroup group, string name)
    {
        foreach (KeyValuePair<string, string> attribute in group.Attributes)
        {
            if (string.Equals(attribute.Key, name, StringComparison.Ordinal))
            {
                return attribute.Value;
            }
        }

        return null;
    }

    private static bool IsAsciiLetter(char c)
    {
        return c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');
    }

    private static bool IsAsciiDigit(char c)
    {
        return c is >= '0' and <= '9';
    }
}
