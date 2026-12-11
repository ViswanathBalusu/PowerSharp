// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba;

/// <summary>
/// A reference to a registered Automation type library (<c>REFERENCEREGISTERED</c>, [MS-OVBA] 2.3.4.2.2.5).
/// </summary>
public sealed class VbaRegisteredReference : VbaReference
{
    private string _libId;
    private uint _majorVersion;
    private uint _minorVersion;
    private uint _lcid;

    internal VbaRegisteredReference(string name, string libId)
        : base(name)
    {
        _libId = libId;
        ReadParts(libId);
    }

    /// <summary>
    /// Gets or sets the identifier of the type library, <c>*\G{guid}#major.minor#lcid#path#name</c>
    /// ([MS-OVBA] 2.1.1.8). Setting it updates <see cref="MajorVersion"/>, <see cref="MinorVersion"/> and
    /// <see cref="Lcid"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not follow the LibidReference grammar (FR-VBA-083).</exception>
    public string LibId
    {
        get => _libId;
        set
        {
            ThrowIfMalformed(value, nameof(value));
            if (!string.Equals(value, _libId, StringComparison.Ordinal))
            {
                _libId = value;
                ReadParts(value);
                MarkEdited();
            }
        }
    }

    /// <summary>Gets the major version of the type library, read from <see cref="LibId"/> (0 when it is not parseable).</summary>
    public uint MajorVersion => _majorVersion;

    /// <summary>Gets the minor version of the type library, read from <see cref="LibId"/> (0 when it is not parseable).</summary>
    public uint MinorVersion => _minorVersion;

    /// <summary>Gets the locale identifier of the type library, read from <see cref="LibId"/> (0 when it is not parseable).</summary>
    public uint Lcid => _lcid;

    /// <summary>Throws <see cref="ArgumentException"/> unless <paramref name="libId"/> is a LibidReference.</summary>
    /// <param name="libId">The identifier.</param>
    /// <param name="parameterName">The parameter name for the exception.</param>
    internal static void ThrowIfMalformed(string libId, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(libId, parameterName);
        if (!VbaLibId.TryParseLibidReference(libId, out _, out _, out _))
        {
            throw new ArgumentException(
                "The type library identifier does not have the form *\\G{guid}#major.minor#lcid#path#name ([MS-OVBA] 2.1.1.8).",
                parameterName);
        }
    }

    private void ReadParts(string libId)
    {
        if (!VbaLibId.TryParseLibidReference(libId, out _majorVersion, out _minorVersion, out _lcid))
        {
            // A loaded project may carry an identifier this grammar rejects; it is kept as stored.
            _majorVersion = 0;
            _minorVersion = 0;
            _lcid = 0;
        }
    }
}
