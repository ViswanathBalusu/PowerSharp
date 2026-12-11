// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba;

/// <summary>
/// A reference to an OLE control library (<c>REFERENCECONTROL</c>, [MS-OVBA] 2.3.4.2.2.3): a twiddled and an
/// extended type library identifier, the original type library and a cookie. References of this kind come from a
/// loaded project and are preserved.
/// </summary>
public sealed class VbaControlReference : VbaReference
{
    private string _libIdTwiddled;
    private string _libIdExtended;

    internal VbaControlReference(string name, string libIdTwiddled, string libIdExtended, Guid originalTypeLib, uint cookie)
        : base(name)
    {
        _libIdTwiddled = libIdTwiddled;
        _libIdExtended = libIdExtended;
        OriginalTypeLib = originalTypeLib;
        Cookie = cookie;
    }

    /// <summary>
    /// Gets or sets the twiddled type library identifier, normally <c>*\G{00000000-0000-0000-0000-000000000000}#0.0#0##</c>
    /// ([MS-OVBA] 2.1.1.8).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not follow the LibidReference grammar.</exception>
    public string LibIdTwiddled
    {
        get => _libIdTwiddled;
        set
        {
            VbaRegisteredReference.ThrowIfMalformed(value, nameof(value));
            if (!string.Equals(value, _libIdTwiddled, StringComparison.Ordinal))
            {
                _libIdTwiddled = value;
                MarkEdited();
            }
        }
    }

    /// <summary>Gets or sets the extended type library identifier ([MS-OVBA] 2.1.1.8).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not follow the LibidReference grammar.</exception>
    public string LibIdExtended
    {
        get => _libIdExtended;
        set
        {
            VbaRegisteredReference.ThrowIfMalformed(value, nameof(value));
            if (!string.Equals(value, _libIdExtended, StringComparison.Ordinal))
            {
                _libIdExtended = value;
                MarkEdited();
            }
        }
    }

    /// <summary>Gets the GUID of the type library the control library was generated from (<c>OriginalTypeLib</c>).</summary>
    public Guid OriginalTypeLib { get; }

    /// <summary>Gets the cookie of the control reference.</summary>
    public uint Cookie { get; }
}
