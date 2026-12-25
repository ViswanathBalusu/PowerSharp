// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf;

/// <summary>The levels of a PAdES baseline signature (ETSI EN 319 142-1). Each one has what the ones before it have.</summary>
public enum PadesLevel
{
    /// <summary>B-B: the signature with the certificate of the signer.</summary>
    BB,

    /// <summary>B-T: a time-stamp shows that the signature existed at that time.</summary>
    BT,

    /// <summary>B-LT: the file has the certificates and revocation data that validation needs.</summary>
    BLT,

    /// <summary>B-LTA: a time-stamp over the whole document, which can be renewed before its algorithms become weak.</summary>
    BLTA,
}
