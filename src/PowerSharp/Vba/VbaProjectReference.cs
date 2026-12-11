// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba;

/// <summary>
/// A reference to another VBA project (<c>REFERENCEPROJECT</c>, [MS-OVBA] 2.3.4.2.2.6).
/// </summary>
public sealed class VbaProjectReference : VbaReference
{
    private string _libIdAbsolute;
    private string _libIdRelative;

    internal VbaProjectReference(string name, string libIdAbsolute, string libIdRelative)
        : base(name)
    {
        _libIdAbsolute = libIdAbsolute;
        _libIdRelative = libIdRelative;
    }

    /// <summary>
    /// Gets or sets the absolute identifier of the referenced project: <c>*\</c>, a kind letter from A to D and
    /// the path, for example <c>*\CC:\Docs\Other.pptm</c> ([MS-OVBA] 2.1.1.12).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not follow the ProjectReference grammar.</exception>
    public string LibIdAbsolute
    {
        get => _libIdAbsolute;
        set
        {
            ThrowIfMalformed(value, nameof(value));
            if (!string.Equals(value, _libIdAbsolute, StringComparison.Ordinal))
            {
                _libIdAbsolute = value;
                MarkEdited();
            }
        }
    }

    /// <summary>
    /// Gets or sets the identifier of the referenced project relative to this project, in the same form as
    /// <see cref="LibIdAbsolute"/>, for example <c>*\COther.pptm</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not follow the ProjectReference grammar.</exception>
    public string LibIdRelative
    {
        get => _libIdRelative;
        set
        {
            ThrowIfMalformed(value, nameof(value));
            if (!string.Equals(value, _libIdRelative, StringComparison.Ordinal))
            {
                _libIdRelative = value;
                MarkEdited();
            }
        }
    }

    /// <summary>Throws <see cref="ArgumentException"/> unless <paramref name="projectReference"/> is a ProjectReference.</summary>
    /// <param name="projectReference">The identifier.</param>
    /// <param name="parameterName">The parameter name for the exception.</param>
    internal static void ThrowIfMalformed(string projectReference, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(projectReference, parameterName);
        if (!VbaLibId.IsProjectReference(projectReference))
        {
            throw new ArgumentException(
                "The project identifier does not have the form *\\ (kind letter A to D) (path) ([MS-OVBA] 2.1.1.12).",
                parameterName);
        }
    }
}
