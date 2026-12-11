// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Provenance.Jumbf;

/// <summary>
/// JUMBF content type UUIDs (the <c>TYPE</c> field of a description box) defined by ISO/IEC 19566-5 for the box
/// kinds this library reads and writes. The values are standard UUIDs; on the wire they are 16 bytes in textual
/// (big-endian) order.
/// </summary>
public static class JumbfContentTypes
{
    /// <summary>Content type of a superbox whose content box is a CBOR box.</summary>
    public static readonly Guid Cbor = new("63626F72-0011-0010-8000-00AA00389B71");

    /// <summary>Content type of a superbox whose content box is a JSON box.</summary>
    public static readonly Guid Json = new("6A736F6E-0011-0010-8000-00AA00389B71");

    /// <summary>Content type of a superbox that embeds a file (a <c>bfdb</c> box followed by a <c>bidb</c> box).</summary>
    public static readonly Guid EmbeddedFile = new("40CB0C32-BB8A-489D-A70B-2AD6F47F4369");
}
