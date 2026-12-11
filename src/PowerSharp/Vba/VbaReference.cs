// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba;

/// <summary>
/// A reference of a <see cref="VbaProject"/> to an Automation type library or another VBA project
/// ([MS-OVBA] 2.3.4.2.2). The kind is fixed by the sealed subclass: <see cref="VbaRegisteredReference"/>,
/// <see cref="VbaProjectReference"/> or <see cref="VbaControlReference"/>.
/// </summary>
[ModelHierarchy]
public abstract class VbaReference
{
    private string _name;

    private protected VbaReference(string name)
    {
        _name = name;
    }

    /// <summary>
    /// Gets or sets the reference name (<c>REFERENCENAME</c>). It may be empty for a loaded reference that has no
    /// name record, and never contains a NUL character.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value contains a NUL character.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ValidateName(value, nameof(value));
            if (!string.Equals(value, _name, StringComparison.Ordinal))
            {
                _name = value;
                MarkEdited();
            }
        }
    }

    /// <summary>Gets or sets the project that holds the reference, or <see langword="null"/> while it is detached.</summary>
    internal VbaProject? Project { get; set; }

    /// <summary>Checks a reference name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="parameterName">The parameter name for the exception.</param>
    internal static void ValidateName(string name, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(name, parameterName);
        if (name.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A reference name cannot contain a NUL character.", parameterName);
        }
    }

    /// <summary>Marks the owning project as edited, if there is one.</summary>
    private protected void MarkEdited()
    {
        Project?.MarkEdited();
    }
}
