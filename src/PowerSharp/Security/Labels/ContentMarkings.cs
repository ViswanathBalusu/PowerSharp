// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Security;

/// <summary>
/// The content markings that a sensitivity label asks for: the bits of the <c>contentBits</c> attribute of <c>clbl:label</c> (spec 32
/// section 3.3, FR-SEC-181, FR-SEC-185).
/// </summary>
/// <remarks>
/// The markings are metadata only. Setting one never adds a header, a footer or a watermark to a slide and never encrypts the document
/// (FR-SEC-185).
/// </remarks>
[Flags]
public enum ContentMarkings
{
    /// <summary>The label asks for no marking.</summary>
    None = 0,

    /// <summary>The label asks for a header marking (bit 0).</summary>
    Header = 1,

    /// <summary>The label asks for a footer marking (bit 1).</summary>
    Footer = 2,

    /// <summary>The label asks for a watermark marking (bit 2).</summary>
    Watermark = 4,

    /// <summary>The label asks for encryption (bit 3).</summary>
    Encryption = 8,
}
