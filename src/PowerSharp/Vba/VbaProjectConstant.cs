// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba;

/// <summary>
/// A conditional compilation constant of a VBA project (<c>PROJECTCONSTANTS</c>, [MS-OVBA] 2.3.4.2.1.9),
/// for example <c>Win64 = 1</c>.
/// </summary>
public sealed class VbaProjectConstant
{
    /// <summary>Initializes a new instance of the <see cref="VbaProjectConstant"/> class.</summary>
    /// <param name="name">The constant name.</param>
    /// <param name="value">The constant value as it appears in the project, without interpretation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    public VbaProjectConstant(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        Name = name;
        Value = value;
    }

    /// <summary>Gets the constant name.</summary>
    public string Name { get; }

    /// <summary>Gets the constant value as written in the project.</summary>
    public string Value { get; }
}
