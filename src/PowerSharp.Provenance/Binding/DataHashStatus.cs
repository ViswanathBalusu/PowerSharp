// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Provenance.Binding;

/// <summary>The outcome of checking an asset against a <c>c2pa.hash.data</c> assertion.</summary>
public enum DataHashStatus
{
    /// <summary>The hash of the asset without the exclusion ranges equals the hash in the assertion.</summary>
    Valid = 0,

    /// <summary>The hashes differ: the asset was changed outside the excluded ranges.</summary>
    HashMismatch = 1,

    /// <summary>The assertion names no hash algorithm or one that C2PA does not allow for data hashes.</summary>
    UnsupportedAlgorithm = 2,

    /// <summary>The exclusion ranges are out of order, overlap or reach beyond the end of the asset.</summary>
    InvalidExclusions = 3,
}
